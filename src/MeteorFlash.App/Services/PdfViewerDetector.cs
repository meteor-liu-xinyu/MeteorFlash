using System.Diagnostics;
using System.Text;
using MeteorFlash.App.Interop;

namespace MeteorFlash.App.Services;

/// <summary>
/// 判断前台窗口是否为 PDF 阅读场景，用于绕开部分阅读器（尤其是 LaTeX 编译的 PDF）
/// 在 UI Automation TextPattern 中返回偏移选区文本的问题：此时直接采用受控 Ctrl+C 的剪贴板文本。
/// </summary>
public static class PdfViewerDetector
{
    // 常见 PDF 阅读器进程名（不含 .exe）。Adobe / SumatraPDF / Foxit / PDF-XChange / Nitro / PDFgear / UPDF 等
    private static readonly HashSet<string> KnownPdfProcesses = new(StringComparer.OrdinalIgnoreCase)
    {
        "Acrobat", "AcroRd32", "AcrobatReader", "AcrobatInfo",
        "SumatraPDF", "SumatraPDFReader",
        "FoxitReader", "FoxitPDFReader", "FoxitPDFReader64", "FoxitPDFEditor", "FoxitPDFEditor64",
        "PDFXEdit", "PDFXCview", "PDFXEditPortable", "PDFXChangeEditor",
        "NitroPDF", "nitro_pdf", "NitroPDFReader", "PDFgear", "UPDF", "PDFReader",
        "WPSPDF", "wpspdf",
    };

    // 进程名没匹配到时的类名 / 标题兜底
    private static readonly string[] ClassHints =
    {
        "AcrobatSDIWindow", "SUMATRA", "Foxit", "PDFXEdit", "WPSPDF", "KPDF",
    };

    public static bool IsPdfViewerForeground()
    {
        try { return IsPdfViewerWindow(NativeMethods.GetForegroundWindow()); }
        catch { return false; }
    }

    public static bool IsPdfViewerWindow(IntPtr hwnd)
    {
        if (hwnd == IntPtr.Zero) return false;
        try
        {
            var root = NativeMethods.GetAncestor(hwnd, NativeMethods.GA_ROOT);
            if (root != IntPtr.Zero) hwnd = root;
            string proc = "";
            try
            {
                NativeMethods.GetWindowThreadProcessId(hwnd, out uint pid);
                if (pid != 0)
                {
                    using var p = Process.GetProcessById((int)pid);
                    proc = p.ProcessName;
                }
            }
            catch { }
            return IsPdfViewer(proc, WindowTitle(hwnd), ClassName(hwnd));
        }
        catch { return false; }
    }

    /// <summary>纯判断逻辑（便于单元测试）。窗口标题包含 .pdf 时可覆盖浏览器、WPS 等内嵌 PDF 阅读器。</summary>
    internal static bool IsPdfViewer(string? processName, string? windowTitle, string? className)
    {
        var proc = (processName ?? "").Trim();
        if (proc.EndsWith(".exe", StringComparison.OrdinalIgnoreCase)) proc = proc[..^4];
        if (proc.Length > 0 && KnownPdfProcesses.Contains(proc)) return true;
        var cls = className ?? "";
        foreach (var hint in ClassHints)
            if (cls.Contains(hint, StringComparison.OrdinalIgnoreCase)) return true;
        return !string.IsNullOrEmpty(windowTitle) &&
               windowTitle.Contains(".pdf", StringComparison.OrdinalIgnoreCase);
    }

    private static string WindowTitle(IntPtr hwnd)
    {
        try
        {
            var sb = new StringBuilder(512);
            NativeMethods.GetWindowText(hwnd, sb, sb.Capacity);
            return sb.ToString();
        }
        catch { return ""; }
    }

    private static string ClassName(IntPtr hwnd)
    {
        try
        {
            var sb = new StringBuilder(256);
            NativeMethods.GetClassName(hwnd, sb, sb.Capacity);
            return sb.ToString();
        }
        catch { return ""; }
    }
}
