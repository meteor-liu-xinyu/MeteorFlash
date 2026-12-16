using System.Drawing;
using System.Runtime.InteropServices;
using System.Text;
using MeteorFlash.App.Interop;

namespace MeteorFlash.App.Services;

/// <summary>
/// 安全取词补充：对经典 Win32 Edit 控件用窗口消息直接读选区文本（EM_GETSEL + WM_GETTEXT）。
/// 不发送键盘输入、不读写剪贴板；只处理标准 Edit 类别（含 WinForms TextBox / Delphi TEdit 子类），
/// 密码框（ES_PASSWORD）一律拒绝。
/// </summary>
public static class Win32SelectionReader
{
    private const int MaxTextChars = 16384;
    private const int MaxSelectionChars = 5000;

    /// <summary>鼠标位置下的控件或前台焦点控件是经典 Edit 时，读其当前选区；否则返回空。</summary>
    public static string TryRead(Point? point, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var candidates = new List<IntPtr>(2);
        AddCandidate(FocusControlOfForeground(), candidates);
        if (point is Point p)
        {
            var under = FromPoint(p);
            AddCandidate(under, candidates);
        }
        foreach (var hwnd in candidates)
        {
            ct.ThrowIfCancellationRequested();
            var text = ReadFromEdit(hwnd);
            if (text.Length > 0) return text;
        }
        return "";
    }

    internal static string ReadFromHandleForTest(IntPtr hwnd) => ReadFromEdit(hwnd);

    /// <summary>类名是否为可直接发 Edit 消息的标准编辑框（不包含 RichEdit 等其它控件）。</summary>
    internal static bool IsEditClassName(string? className)
    {
        var cls = (className ?? "").Trim();
        if (cls.Length == 0) return false;
        if (cls.Equals("Edit", StringComparison.OrdinalIgnoreCase)) return true;
        if (cls.Contains(".EDIT.", StringComparison.OrdinalIgnoreCase)) return true; // WinForms TextBox
        if (cls.Equals("TEdit", StringComparison.OrdinalIgnoreCase)) return true;      // Delphi/VCL TEdit
        return false;
    }

    private static void AddCandidate(IntPtr hwnd, List<IntPtr> list)
    {
        if (hwnd == IntPtr.Zero || list.Contains(hwnd)) return;
        list.Add(hwnd);
    }

    private static IntPtr FocusControlOfForeground()
    {
        try
        {
            var fg = NativeMethods.GetForegroundWindow();
            if (fg == IntPtr.Zero) return IntPtr.Zero;
            var tid = NativeMethods.GetWindowThreadProcessId(fg, out _);
            if (tid == 0) return IntPtr.Zero;
            var gti = new NativeMethods.GUITHREADINFO { cbSize = (uint)Marshal.SizeOf<NativeMethods.GUITHREADINFO>() };
            return NativeMethods.GetGUIThreadInfo(tid, ref gti) ? gti.hwndFocus : IntPtr.Zero;
        }
        catch
        {
            return IntPtr.Zero;
        }
    }

    private static IntPtr FromPoint(Point p)
    {
        try
        {
            var hwnd = NativeMethods.WindowFromPoint(new NativeMethods.POINT { X = p.X, Y = p.Y });
            for (int i = 0; i < 4 && hwnd != IntPtr.Zero; i++)
            {
                if (IsEditClassName(ClassName(hwnd))) return hwnd;
                hwnd = NativeMethods.GetParent(hwnd);
            }
        }
        catch { }
        return IntPtr.Zero;
    }

    private static string ReadFromEdit(IntPtr hwnd)
    {
        if (hwnd == IntPtr.Zero) return "";
        try
        {
            if (!IsEditClassName(ClassName(hwnd))) return "";

            // 密码框绝不读取（即使 UIA 取不到也不能借此绕过掩码）
            long style = NativeMethods.GetWindowLongPtr(hwnd, NativeMethods.GWL_STYLE).ToInt64();
            if ((style & NativeMethods.ES_PASSWORD) != 0) return "";

            // EM_GETSEL(wParam = lParam = NULL)：低 16 位为起点、高 16 位为终点
            if (NativeMethods.SendMessageTimeout(hwnd, NativeMethods.EM_GETSEL, IntPtr.Zero, IntPtr.Zero,
                    NativeMethods.SMTO_ABORTIFHUNG, 200, out var sel) == IntPtr.Zero) return "";
            long packed = sel.ToInt64();
            int start = (int)(packed & 0xFFFF);
            int end = (int)((packed >> 16) & 0xFFFF);
            if (end <= start || end - start > MaxSelectionChars) return "";
            if (end > MaxTextChars) return "";

            if (NativeMethods.SendMessageTimeout(hwnd, NativeMethods.WM_GETTEXTLENGTH, IntPtr.Zero, IntPtr.Zero,
                    NativeMethods.SMTO_ABORTIFHUNG, 200, out var lenPtr) == IntPtr.Zero) return "";
            int len = (int)Math.Min(lenPtr.ToInt64(), (long)MaxTextChars);
            if (len < end) return "";

            var sb = new StringBuilder(len + 2);
            if (NativeMethods.SendMessageTimeout(hwnd, NativeMethods.WM_GETTEXT, (UIntPtr)(uint)(len + 1), sb,
                    NativeMethods.SMTO_ABORTIFHUNG, 200, out _) == IntPtr.Zero) return "";
            if (end > sb.Length) return "";
            return sb.ToString(start, end - start);
        }
        catch
        {
            return "";
        }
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
