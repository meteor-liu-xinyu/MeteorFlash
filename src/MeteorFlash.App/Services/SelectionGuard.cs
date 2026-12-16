using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;
using MeteorFlash.App.Interop;

namespace MeteorFlash.App.Services;

/// <summary>
/// 划词取词安全门：取词与划词手势前确认前台窗口不是截图 / 标注类工具或悬浮覆盖层。
/// 取词已改为 UI Automation 直接读选区（不再发送任何按键 / 触碰剪贴板），
/// 此门用于避免在截图选区、贴图编辑器中误响应拖选/双击而弹出划词工具条。
/// 用户配置的排除进程列表也在此生效。
/// </summary>
public static class SelectionGuard
{
    private const int GWL_STYLE = -16;
    private const int GWL_EXSTYLE = -20;
    private const uint WS_CAPTION = 0x00C00000; // WS_BORDER | WS_DLGFRAME
    private const uint WS_EX_TOPMOST = 0x00000008;

    // 内置排除的截图 / 标注 / 录屏工具进程名（不含 .exe，比较时忽略大小写）
    private static readonly string[] BuiltinExcludedProcesses =
    {
        "Snipaste", "PixPin", "ShareX", "Greenshot", "Snagit", "SnagIt32", "FastStoneCapture", "PicPick",
        "flameshot", "lightscreen", "SnippingTool", "ScreenClippingHost", "ScreenSketch", "jshot",
        "WinSnap", "ScreenshotCaptor", "Screenshot",
        "MeteorFlash", "MeteorFlash.App",
    };

    // 类名特征：进程名匹配不到时的兜底
    private static readonly string[] BuiltinExcludedClassHints =
    {
        "Snipaste", "ScreenClippingHost", "SnippingTool", "ScreenSketch", "PixPin",
    };

    private static readonly HashSet<string> BuiltinExcludedSet =
        new(BuiltinExcludedProcesses.Select(Normalize), StringComparer.OrdinalIgnoreCase);

    /// <summary>前台窗口是否可以安全取词；查询失败或没有前台窗口时按不安全处理。</summary>
    public static bool IsSafeForeground(string[]? excludedProcesses = null)
    {
        try
        {
            return IsSafeWindow(NativeMethods.GetForegroundWindow(), excludedProcesses);
        }
        catch
        {
            return false; // 无法确认安全时不取词，也不触发模拟复制兜底
        }
    }

    public static bool IsSafeWindow(IntPtr hwnd, string[]? excludedProcesses = null)
    {
        if (hwnd == IntPtr.Zero) return false;
        try
        {
            var root = NativeMethods.GetAncestor(hwnd, NativeMethods.GA_ROOT);
            if (root != IntPtr.Zero) hwnd = root;
        }
        catch { }

        string proc = "";
        try
        {
            NativeMethods.GetWindowThreadProcessId(hwnd, out var pid);
            if (pid != 0)
            {
                using var p = Process.GetProcessById((int)pid);
                proc = p.ProcessName;
            }
        }
        catch { }

        var cls = ClassName(hwnd);
        if (IsExcluded(proc, cls, excludedProcesses)) return false;

        // 无标题栏 + 置顶：截图选区 / 编辑器、贴图与标注覆盖层的典型特征
        try
        {
            long style = GetWindowLongPtr(hwnd, GWL_STYLE).ToInt64();
            long ex = GetWindowLongPtr(hwnd, GWL_EXSTYLE).ToInt64();
            bool hasCaption = ((uint)style & WS_CAPTION) == WS_CAPTION;
            bool topmost = ((uint)ex & WS_EX_TOPMOST) != 0;
            if (!hasCaption && topmost) return false;
        }
        catch { }

        return true;
    }

    /// <summary>进程名 / 类名是否在排除名单（内置截图工具 + 用户配置的排除进程）中。</summary>
    public static bool IsExcluded(string? processName, string? className, string[]? excludedProcesses = null)
    {
        var proc = Normalize(processName ?? "");
        var cls = className ?? "";
        if (proc.Length > 0 && BuiltinExcludedSet.Contains(proc)) return true;
        foreach (var hint in BuiltinExcludedClassHints)
            if (cls.Contains(hint, StringComparison.OrdinalIgnoreCase)) return true;
        if (excludedProcesses != null)
        {
            foreach (var raw in excludedProcesses)
            {
                var n = Normalize(raw);
                if (n.Length == 0) continue;
                if (proc.Length > 0 && string.Equals(proc, n, StringComparison.OrdinalIgnoreCase)) return true;
                if (string.Equals(cls, n, StringComparison.OrdinalIgnoreCase)) return true;
            }
        }
        return false;
    }

    private static string Normalize(string s)
    {
        s = (s ?? "").Trim();
        if (s.EndsWith(".exe", StringComparison.OrdinalIgnoreCase)) s = s[..^4];
        return s;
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

    [DllImport("user32.dll", EntryPoint = "GetWindowLongPtrW", SetLastError = true)]
    private static extern IntPtr GetWindowLongPtr(IntPtr hWnd, int nIndex);
}
