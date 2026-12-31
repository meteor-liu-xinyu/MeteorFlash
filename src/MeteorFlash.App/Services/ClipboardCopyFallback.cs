using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Windows.Forms;
using MeteorFlash.App.Interop;
using MeteorFlash.Core;

namespace MeteorFlash.App.Services;

/// <summary>
/// 取词的最后兜底：仅当 UIA / Win32 消息都读不到选区时，才模拟一次 Ctrl+C。
/// 安全约束：
///  - 前台必须通过 SelectionGuard（截图/标注工具、无边框置顶覆盖层、用户排除进程一律不发键）；
///  - 发送前等待热键修饰键（Ctrl/Alt/Shift/Win）松开，避免变成 Ctrl+Alt+C 之类；
///  - 等待与发送之间前台切换则放弃；
///  - 剪贴板先备份，读回后立即还原（失败回退，不把用户剪贴板留在被覆盖状态）。
/// 划词助手仅在用户显式开启兼容模式时调用本类，默认关闭。
/// </summary>
public static class ClipboardCopyFallback
{
    private const int CopyWaitMs = 900;
    private const int TextWaitMs = 500;
    private const int KeysReleaseTimeoutMs = 1200;

    private static readonly HashSet<string> TerminalProcesses = new(StringComparer.OrdinalIgnoreCase)
    {
        "WindowsTerminal", "conhost", "OpenConsole", "cmd", "powershell", "pwsh",
        "mintty", "wezterm", "wezterm-gui", "alacritty", "kitty", "hyper", "Tabby",
        "putty", "MobaXterm", "SecureCRT", "bash", "wsl", "ubuntu", "debian", "kali",
    };

    /// <summary>尝试用一次 Ctrl+C 读取当前前台应用的选中文本；任何安全检查不通过或未复制到文本时返回空。</summary>
    public static string TryRead(CancellationToken ct, string[]? excludedProcesses = null, bool bypassGuardForTest = false) =>
        TryRead(ct, excludedProcesses, bypassGuardForTest, KeysReleaseTimeoutMs, CopyWaitMs, TextWaitMs, out _);

    /// <summary>
    /// 尝试用一次 Ctrl+C 读取当前前台应用的选中文本；等待时间可按调用场景收紧，并通过 copyAttempted
    /// 区分「真正发出了 Ctrl+C（只是没复制到内容）」与「因安全检查 / 终端 / 按键未松开而跳过」。
    /// 热键呼出面板对响应速度敏感，无选区时不应长时间等待剪贴板变化。
    /// </summary>
    public static string TryRead(CancellationToken ct, string[]? excludedProcesses, bool bypassGuardForTest,
        int keysReleaseTimeoutMs, int copyWaitMs, int textWaitMs, out bool copyAttempted)
    {
        copyAttempted = false;
        try
        {
            if (!bypassGuardForTest && !SelectionGuard.IsSafeForeground(excludedProcesses)) return "";

            var fg = NativeMethods.GetForegroundWindow();
            if (fg == IntPtr.Zero) return "";
            if (!bypassGuardForTest && IsOwnProcess(fg)) return "";
            // 终端里 Ctrl+C 是中断信号，不能作为取词兜底
            if (!bypassGuardForTest && IsTerminalForeground()) return "";

            if (!WaitKeysReleased(ct, keysReleaseTimeoutMs)) return "";
            // 等待按键松开期间前台可能已切换：发送前重新校验
            if (NativeMethods.GetForegroundWindow() != fg) return "";
            if (!bypassGuardForTest && !SelectionGuard.IsSafeForeground(excludedProcesses)) return "";

            ClipboardSnapshot backup;
            try { backup = CaptureClipboard(); }
            catch { return ""; } // 无法备份剪贴板就不复制，避免覆盖用户内容

            string text = "";
            bool copied = false;
            try
            {
                uint before = NativeMethods.GetClipboardSequenceNumber();
                if (SendCtrlC())
                {
                    copyAttempted = true;
                    copied = WaitClipboardChange(before, copyWaitMs, ct);
                    if (copied)
                    {
                        // 序列号变化可能早于目标应用把数据完全写入剪贴板：立即轮询文本（不先固定等待）
                        text = WaitReadClipboardText(textWaitMs, ct);
                    }
                }
            }
            finally
            {
                RestoreClipboard(backup);
            }
            return copied ? text : "";
        }
        catch (OperationCanceledException)
        {
            return "";
        }
        catch (Exception ex)
        {
            Log.Warn("热键取词复制兜底失败: " + ex.Message);
            return "";
        }
    }

    internal static string TryReadForTest(CancellationToken ct) => TryRead(ct, null, bypassGuardForTest: true);

    private static bool IsOwnProcess(IntPtr hwnd)
    {
        try
        {
            NativeMethods.GetWindowThreadProcessId(hwnd, out uint pid);
            return pid == (uint)Environment.ProcessId;
        }
        catch
        {
            return false;
        }
    }

    /// <summary>等待物理按键松开（热键触发时修饰键与主键可能仍被按住，立即发 Ctrl+C 可能被解释成别的组合键）。超时则放弃。</summary>
    private static bool WaitKeysReleased(CancellationToken ct, int timeoutMs)
    {
        var sw = Stopwatch.StartNew();
        while (true)
        {
            ct.ThrowIfCancellationRequested();
            bool held = false;
            for (int vk = 0x08; vk <= 0xFE; vk++)
            {
                if ((NativeMethods.GetAsyncKeyState((byte)vk) & 0x8000) != 0) { held = true; break; }
            }
            if (!held) return true;
            if (sw.ElapsedMilliseconds >= timeoutMs) return false;
            try { Thread.Sleep(15); } catch { return false; }
        }
    }

    public static bool IsTerminalProcess(string? processName)
    {
        var name = (processName ?? "").Trim();
        if (name.EndsWith(".exe", StringComparison.OrdinalIgnoreCase)) name = name[..^4];
        return name.Length > 0 && TerminalProcesses.Contains(name);
    }

    public static bool IsTerminalForeground()
    {
        try
        {
            var hwnd = NativeMethods.GetForegroundWindow();
            if (hwnd == IntPtr.Zero) return false;
            NativeMethods.GetWindowThreadProcessId(hwnd, out uint pid);
            if (pid == 0) return false;
            using var p = Process.GetProcessById((int)pid);
            return IsTerminalProcess(p.ProcessName);
        }
        catch { return false; }
    }

    private static bool SendCtrlC()
    {
        ushort scanCtrl = (ushort)NativeMethods.MapVirtualKey(NativeMethods.VK_CONTROL, 0);
        ushort scanC = (ushort)NativeMethods.MapVirtualKey(NativeMethods.VK_C, 0);
        var inputs = new[]
        {
            Key(NativeMethods.VK_CONTROL, scanCtrl, 0),
            Key(NativeMethods.VK_C, scanC, 0),
            Key(NativeMethods.VK_C, scanC, NativeMethods.KEYEVENTF_KEYUP),
            Key(NativeMethods.VK_CONTROL, scanCtrl, NativeMethods.KEYEVENTF_KEYUP),
        };
        uint sent = NativeMethods.SendInput((uint)inputs.Length, inputs, Marshal.SizeOf<NativeMethods.INPUT>());
        return sent == inputs.Length;
    }

    private static NativeMethods.INPUT Key(byte vk, ushort scan, uint flags) => new()
    {
        type = NativeMethods.INPUT_KEYBOARD,
        U = new NativeMethods.INPUTUNION
        {
            ki = new NativeMethods.KEYBDINPUT { wVk = vk, wScan = scan, dwFlags = flags, time = 0, dwExtraInfo = IntPtr.Zero },
        },
    };

    private static bool WaitClipboardChange(uint before, int timeoutMs, CancellationToken ct)
    {
        var sw = Stopwatch.StartNew();
        while (sw.ElapsedMilliseconds < timeoutMs)
        {
            ct.ThrowIfCancellationRequested();
            if (NativeMethods.GetClipboardSequenceNumber() != before) return true;
            try { Thread.Sleep(12); } catch { break; }
        }
        return NativeMethods.GetClipboardSequenceNumber() != before;
    }

    /// <summary>剪贴板快照：枚举并取出全部现有格式的数据（原始 OLE 数据对象在剪贴板被替换后不可靠，必须克隆出内容）。</summary>
    private sealed record ClipboardSnapshot(List<(string Format, object Data)> Entries);

    /// <summary>剪贴板被复制方占用/延迟渲染时轮询读取 Unicode 文本；超过等待时间仍为空则返回空。</summary>
    private static string WaitReadClipboardText(int timeoutMs, CancellationToken ct)
    {
        var sw = Stopwatch.StartNew();
        while (true)
        {
            ct.ThrowIfCancellationRequested();
            try
            {
                if (Clipboard.ContainsText(TextDataFormat.UnicodeText))
                {
                    var text = Clipboard.GetText(TextDataFormat.UnicodeText);
                    if (!string.IsNullOrEmpty(text)) return text;
                }
            }
            catch (ExternalException) { }
            if (sw.ElapsedMilliseconds >= timeoutMs) return "";
            try { Thread.Sleep(15); } catch { return ""; }
        }
    }

    private static ClipboardSnapshot CaptureClipboard()
    {
        for (int i = 0; ; i++)
        {
            try
            {
                var entries = new List<(string, object)>();
                var data = Clipboard.GetDataObject();
                if (data != null)
                {
                    foreach (var fmt in data.GetFormats(false))
                    {
                        if (string.IsNullOrEmpty(fmt)) continue;
                        object? val = null;
                        try { val = data.GetData(fmt, false); } catch { continue; }
                        val = CloneForRestore(val);
                        if (val != null) entries.Add((fmt, val));
                    }
                }
                return new ClipboardSnapshot(entries);
            }
            catch (ExternalException) when (i < 4) { Thread.Sleep(20); }
        }
    }

    /// <summary>
    /// 放进新 DataObject 前先把可流式读取的数据复制出来：剪贴板被替换后，
    /// 原 DataObject / 流可能失效或读到半截内容；字节数组与字符串本身不可变，直接复用。
    /// </summary>
    private static object? CloneForRestore(object? val)
    {
        try
        {
            switch (val)
            {
                case null:
                    return null;
                case byte[] bytes:
                    return bytes.ToArray();
                case MemoryStream ms:
                    return new MemoryStream(ms.ToArray(), writable: false);
                case Stream s:
                    if (s.CanSeek) s.Position = 0;
                    using (var copy = new MemoryStream())
                    {
                        s.CopyTo(copy);
                        return new MemoryStream(copy.ToArray(), writable: false);
                    }
                default:
                    return val;
            }
        }
        catch
        {
            return null; // 单个格式读取失败时跳过，不拖垮整个快照
        }
    }

    private static void RestoreClipboard(ClipboardSnapshot snap)
    {
        for (int i = 0; ; i++)
        {
            try
            {
                if (snap.Entries.Count == 0)
                {
                    Clipboard.Clear();
                    return;
                }
                var data = new DataObject();
                var failed = new List<string>();
                foreach (var (fmt, val) in snap.Entries)
                {
                    try { data.SetData(fmt, false, val); }
                    catch (Exception ex) { failed.Add(fmt + "（" + ex.GetType().Name + "）"); }
                }
                Clipboard.SetDataObject(data, true, 2, 20);
                if (failed.Count > 0)
                    Log.Warn("还原剪贴板时跳过了部分格式: " + string.Join(", ", failed));
                return;
            }
            catch (ExternalException) when (i < 4) { Thread.Sleep(25); }
            catch (Exception ex)
            {
                Log.Warn("还原剪贴板失败: " + ex.Message);
                return;
            }
        }
    }
}
