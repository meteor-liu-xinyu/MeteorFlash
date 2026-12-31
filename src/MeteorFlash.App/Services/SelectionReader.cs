using System.Drawing;
using System.Text;
using System.Windows.Automation;
using System.Windows.Forms;
using MeteorFlash.Core;

namespace MeteorFlash.App.Services;

/// <summary>
/// 取词：优先用无副作用的读取方式，读不到时按调用方授权决定是否兜底模拟 Ctrl+C。
///  - 安全读取：UI Automation TextPattern 读选区 → 经典 Win32 Edit 控件消息直读（EM_GETSEL + WM_GETTEXT）。
///    全程不模拟按键、不读写剪贴板。
///  - 兜底模拟 Ctrl+C：仅当 allowCopyFallback = true（热键触发取词、用户显式开启划词兼容模式，
///    或 PDF 阅读器下启用「PDF 优先剪贴板取词」）且前台通过 SelectionGuard 时，
///    由 ClipboardCopyFallback 备份剪贴板 → 发一次 Ctrl+C → 读回 → 还原。
///  - PDF 阅读器：部分阅读器/LaTeX PDF 的 TextPattern 选区文本会偏移，启用剪贴板兜底时优先使用剪贴板文本。
/// 前台为截图 / 标注类窗口或无边框置顶覆盖层时由 SelectionGuard 拦截，直接返回空。
/// </summary>
public static class SelectionReader
{
    public static Task<string> ReadSelectedTextAsync(CancellationToken ct = default, string[]? excludedProcesses = null,
        Point? point = null, bool allowCopyFallback = false, bool preferPdfClipboard = true, bool clipboardFirst = false)
    {
        var tcs = new TaskCompletionSource<string>(TaskCreationOptions.RunContinuationsAsynchronously);
        var thread = new Thread(() =>
        {
            try { tcs.TrySetResult(ReadCore(ct, excludedProcesses, point, allowCopyFallback, preferPdfClipboard, clipboardFirst)); }
            catch (Exception ex) { tcs.TrySetException(ex); }
        })
        {
            IsBackground = true,
            Name = "MeteorFlash-selection-reader",
        };
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        return tcs.Task.WaitAsync(ct);
    }

    private static string ReadCore(CancellationToken ct, string[]? excludedProcesses, Point? point, bool allowCopyFallback,
        bool preferPdfClipboard, bool clipboardFirst)
    {
        if (ct.IsCancellationRequested) return "";
        // 截图 / 标注窗口、无边框置顶覆盖层：不取词也不弹工具条，更不会发键
        if (!SelectionGuard.IsSafeForeground(excludedProcesses)) return "";
        try
        {
            // PDF 阅读器（尤其 LaTeX 编译的 PDF）的 UIA 选区文本可能整体偏移：
            // 此时剪贴板 Ctrl+C 才是用户实际选中的内容，允许兜底时优先走剪贴板。
            var pdf = allowCopyFallback && preferPdfClipboard && PdfViewerDetector.IsPdfViewerForeground();
            bool copyAttempted = false;
            if (allowCopyFallback && (clipboardFirst || pdf))
            {
                // 热键路径：普通应用有选区时 Ctrl+C 很快改变剪贴板；无选区时序列号不变。
                // 缩短普通应用的等待（PDF 阅读器可能较慢，仍保留完整等待），避免无选区时约 0.9s 才弹出面板。
                int copyWaitMs = pdf ? 900 : (clipboardFirst ? 180 : 900);
                int textWaitMs = pdf ? 500 : (clipboardFirst ? 350 : 500);
                var pdfCopied = Normalize(ClipboardCopyFallback.TryRead(ct, excludedProcesses, false,
                    1200, copyWaitMs, textWaitMs, out bool copySent));
                copyAttempted = copySent;
                if (pdfCopied.Length > 0) return pdfCopied;
                if (pdf)
                {
                    // PDF 阅读器的 UIA 选区已知可能返回错误偏移，宁可本次不取词也不回退到错误文本
                    Log.Warn("PDF 剪贴板取词为空，跳过 UI Automation 回退");
                    return "";
                }
            }
            // 剪贴板优先路径已确认没有复制到内容时，只做轻量的祖先 / 焦点读取，不再向下遍历子树，
            // 否则无选区场景的热键呼出仍会被 UI Automation 遍历拖慢。
            var text = Normalize(ReadSelectionText(point, ct, deepSearch: !copyAttempted));
            if (text.Length > 0) return text;
            if (!allowCopyFallback) return "";
            var copied = ClipboardCopyFallback.TryRead(ct, excludedProcesses);
            return Normalize(copied);
        }
        catch (OperationCanceledException)
        {
            return "";
        }
        catch
        {
            return "";
        }
    }

    /// <summary>安全读取：优先 UIA（与鼠标位置一致的文本区），取不到退回前台焦点；再尝试经典 Edit 消息直读。</summary>
    private static string ReadSelectionText(Point? point, CancellationToken ct, bool deepSearch = true)
    {
        var viaUia = ReadViaUia(point, ct, deepSearch);
        if (!string.IsNullOrWhiteSpace(viaUia)) return viaUia;
        try { return Win32SelectionReader.TryRead(point, ct); }
        catch { return ""; }
    }

    private static string ReadViaUia(Point? point, CancellationToken ct, bool deepSearch = true)
    {
        var text = "";
        if (point is Point p)
        {
            AutomationElement? under = null;
            try { under = AutomationElement.FromPoint(new System.Windows.Point(p.X, p.Y)); } catch { }
            if (under != null) text = ReadFromElement(under, ct, deepSearch);
            if (text.Length > 0) return text;
        }

        AutomationElement? focused = null;
        try { focused = AutomationElement.FocusedElement; } catch { }
        return ReadFromElement(focused, ct, deepSearch);
    }

    internal static string ReadFromHandleForTest(IntPtr hwnd)
    {
        try
        {
            var el = AutomationElement.FromHandle(hwnd);
            return Normalize(ReadFromElement(el, CancellationToken.None));
        }
        catch (Exception ex) { return "ERR:" + ex.Message; }
    }

    /// <summary>测试钩子：走完整 Ctrl+C 兜底链路（绕过 SelectionGuard / 自身进程拦截，其余逻辑与线上一致）。</summary>
    internal static Task<string> ReadCopyFallbackForTestAsync(CancellationToken ct = default)
    {
        var tcs = new TaskCompletionSource<string>(TaskCreationOptions.RunContinuationsAsynchronously);
        var thread = new Thread(() =>
        {
            try { tcs.TrySetResult(Normalize(ClipboardCopyFallback.TryReadForTest(ct))); }
            catch (Exception ex) { tcs.TrySetException(ex); }
        })
        {
            IsBackground = true,
            Name = "MeteorFlash-copy-fallback-test",
        };
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        return tcs.Task.WaitAsync(ct);
    }

    internal static string ReadFromElementForTest(AutomationElement? el) => Normalize(ReadFromElement(el, CancellationToken.None));

    private static string ReadFromElement(AutomationElement? start, CancellationToken ct, bool deepSearch = true)
    {
        if (start == null) return "";

        // 1) 自身及祖先（最多 6 层）
        AutomationElement? el = start;
        for (int depth = 0; depth < 6 && el != null; depth++)
        {
            ct.ThrowIfCancellationRequested();
            var text = TryReadTextPattern(el, ct);
            if (text.Length > 0) return text;

            AutomationElement? parent = null;
            try { parent = TreeWalker.ControlViewWalker.GetParent(el); } catch { break; }
            el = parent;
        }

        // 2) 命中容器（如 Pane）而 TextPattern 实际在子文档/子文本上：有界向下查找，控制成本
        return deepSearch ? ReadFromDescendants(start, ct, maxDepth: 3, maxNodes: 24) : "";
    }

    private static string TryReadTextPattern(AutomationElement el, CancellationToken ct)
    {
        bool has;
        try { has = el.TryGetCurrentPattern(TextPattern.Pattern, out _); }
        catch { return ""; }
        if (!has) return "";
        try
        {
            if (el.GetCurrentPattern(TextPattern.Pattern) is not TextPattern pattern) return "";
            var ranges = pattern.GetSelection();
            if (ranges == null || ranges.Length == 0) return "";
            var sb = new StringBuilder();
            foreach (var range in ranges)
            {
                ct.ThrowIfCancellationRequested();
                string part;
                try { part = range.GetText(5001); } catch { continue; }
                if (string.IsNullOrEmpty(part)) continue;
                if (sb.Length > 0) sb.Append('\n');
                sb.Append(part);
                if (sb.Length > 5000) break;
            }
            return sb.ToString();
        }
        catch
        {
            // 该元素 TextPattern 读取失败，由调用方继续尝试其它元素
            return "";
        }
    }

    private static string ReadFromDescendants(AutomationElement start, CancellationToken ct, int maxDepth, int maxNodes)
    {
        try
        {
            var queue = new Queue<(AutomationElement El, int Depth)>();
            queue.Enqueue((start, 0));
            int visited = 0;
            while (queue.Count > 0 && visited < maxNodes)
            {
                ct.ThrowIfCancellationRequested();
                var (el, depth) = queue.Dequeue();
                visited++;
                if (depth > 0)
                {
                    var text = TryReadTextPattern(el, ct);
                    if (text.Length > 0) return text;
                }
                if (depth >= maxDepth) continue;
                var child = TreeWalker.ControlViewWalker.GetFirstChild(el);
                int siblings = 0;
                while (child != null && siblings < maxNodes && visited + queue.Count < maxNodes)
                {
                    queue.Enqueue((child, depth + 1));
                    siblings++;
                    child = TreeWalker.ControlViewWalker.GetNextSibling(child);
                }
            }
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch { }
        return "";
    }

    private static string Normalize(string s)
    {
        // 去掉首尾空白与尾部换行（不少应用的选区包含行尾换行）
        return s.Replace("\r\n", "\n").Replace('\r', '\n').Trim('\n', '\r', ' ', '\t');
    }

    /// <summary>选中文本过滤：1–5000 字、非纯标点/空白。</summary>
    public static bool IsUsableSelection(string? text)
    {
        if (string.IsNullOrWhiteSpace(text)) return false;
        var t = text.Trim();
        if (t.Length == 0 || t.Length > 5000) return false;
        return t.Any(char.IsLetterOrDigit);
    }
}
