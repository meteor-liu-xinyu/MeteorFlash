using System.Runtime.InteropServices;
using System.Windows.Forms;
using MeteorFlash.App.Interop;

namespace MeteorFlash.App.Services;

public enum MouseEventKind
{
    LeftDown,
    LeftUp,
    RightDown,
    Wheel,
    Move,
}

public readonly record struct MouseHookEvent(
    MouseEventKind Kind, int X, int Y, int WheelDelta, long TimeMs, bool OwnWindow, bool Injected, bool Shift);

/// <summary>独立线程的 WH_MOUSE_LL 低级鼠标钩子（只监听不拦截）。</summary>
public sealed class MouseHook : IDisposable
{
    private readonly uint _ownPid = (uint)Environment.ProcessId;
    private NativeMethods.LowLevelMouseProc? _proc;
    private IntPtr _hook = IntPtr.Zero;
    private Thread? _thread;
    private uint _threadId;
    private bool _running;

    public event Action<MouseHookEvent>? MouseEvent;

    public bool Start()
    {
        if (_running) return true;
        var ready = new ManualResetEventSlim(false);
        bool ok = false;
        _thread = new Thread(() =>
        {
            _threadId = GetCurrentThreadId();
            _proc = HookProc;
            _hook = NativeMethods.SetWindowsHookEx(NativeMethods.WH_MOUSE_LL, _proc, NativeMethods.GetModuleHandle(null), 0);
            ok = _hook != IntPtr.Zero;
            _running = ok;
            ready.Set();
            if (!ok) return;

            while (GetMessage(out var msg, IntPtr.Zero, 0, 0) > 0)
            {
                TranslateMessage(ref msg);
                DispatchMessage(ref msg);
            }
        })
        {
            IsBackground = true,
            Name = "MeteorFlash-mouse-hook",
        };
        _thread.SetApartmentState(ApartmentState.STA);
        _thread.Start();
        ready.Wait(3000);
        return ok;
    }

    private IntPtr HookProc(int nCode, IntPtr wParam, IntPtr lParam)
    {
        if (nCode >= 0)
        {
            try
            {
                var info = Marshal.PtrToStructure<NativeMethods.MSLLHOOKSTRUCT>(lParam);
                bool injected = (info.flags & (NativeMethods.LLMHF_INJECTED | NativeMethods.LLMHF_LOWER_IL_INJECTED)) != 0;
                var msg = (int)wParam;
                MouseEventKind? kind = msg switch
                {
                    NativeMethods.WM_LBUTTONDOWN => MouseEventKind.LeftDown,
                    NativeMethods.WM_LBUTTONUP => MouseEventKind.LeftUp,
                    NativeMethods.WM_RBUTTONDOWN => MouseEventKind.RightDown,
                    NativeMethods.WM_MOUSEWHEEL => MouseEventKind.Wheel,
                    _ => null,
                };
                if (kind != null)
                {
                    bool own = IsOwnWindow(info.pt);
                    bool shift = (NativeMethods.GetAsyncKeyState(NativeMethods.VK_SHIFT) & 0x8000) != 0;
                    int delta = kind == MouseEventKind.Wheel ? (short)((info.mouseData >> 16) & 0xFFFF) : 0;
                    MouseEvent?.Invoke(new MouseHookEvent(kind.Value, info.pt.X, info.pt.Y, delta, Environment.TickCount64, own, injected, shift));
                }
            }
            catch
            {
                // 钩子回调内不能抛异常
            }
        }
        return NativeMethods.CallNextHookEx(_hook, nCode, wParam, lParam);
    }

    private bool IsOwnWindow(NativeMethods.POINT pt)
    {
        try
        {
            var hwnd = NativeMethods.WindowFromPoint(pt);
            if (hwnd == IntPtr.Zero) return false;
            var root = NativeMethods.GetAncestor(hwnd, NativeMethods.GA_ROOT);
            NativeMethods.GetWindowThreadProcessId(root == IntPtr.Zero ? hwnd : root, out var pid);
            return pid == _ownPid;
        }
        catch
        {
            return false;
        }
    }

    public void Dispose()
    {
        if (!_running && _thread == null) return;
        _running = false;
        try
        {
            if (_threadId != 0) PostThreadMessage(_threadId, 0x0012 /* WM_QUIT */, IntPtr.Zero, IntPtr.Zero);
        }
        catch { }
        try { _thread?.Join(1000); } catch { }
        try
        {
            if (_hook != IntPtr.Zero)
            {
                NativeMethods.UnhookWindowsHookEx(_hook);
                _hook = IntPtr.Zero;
            }
        }
        catch { }
        _thread = null;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct MSG
    {
        public IntPtr hwnd;
        public uint message;
        public IntPtr wParam;
        public IntPtr lParam;
        public uint time;
        public int ptX;
        public int ptY;
    }

    [DllImport("user32.dll")] private static extern int GetMessage(out MSG lpMsg, IntPtr hWnd, uint wMsgFilterMin, uint wMsgFilterMax);
    [DllImport("user32.dll")] private static extern bool TranslateMessage(ref MSG lpMsg);
    [DllImport("user32.dll")] private static extern IntPtr DispatchMessage(ref MSG lpMsg);
    [DllImport("user32.dll")] private static extern bool PostThreadMessage(uint idThread, uint msg, IntPtr wParam, IntPtr lParam);
    [DllImport("kernel32.dll")] private static extern uint GetCurrentThreadId();
}
