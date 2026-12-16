using System.Drawing.Drawing2D;
using System.Windows.Forms;
using MeteorFlash.App.Interop;
using MeteorFlash.App.Theme;

namespace MeteorFlash.App.Views;

/// <summary>
/// 划词助手：32×32 深色圆角单按钮工具条（WS_EX_NOACTIVATE，不抢焦点），
/// 外观参照 Manggo 的竖排小胶囊——深底、细描边、白色「文A」图标；
/// 位置贴在选中文本的右下角（拿不到选区包围盒时回退到鼠标释放点右下）。
/// </summary>
public sealed class ToolbarForm : Form
{
    private const float W = 32f;
    private const float H = 32f;
    private const float R = 8f;

    private bool _hover;
    private float _scale = 1f;
    private Rectangle? _selRect;
    private Point _fallback;
    private readonly System.Windows.Forms.Timer _autoHide;

    public event Action? Clicked;

    public ToolbarForm()
    {
        AutoScaleMode = AutoScaleMode.None;
        FormBorderStyle = FormBorderStyle.None;
        ShowInTaskbar = false;
        TopMost = true;
        StartPosition = FormStartPosition.Manual;
        DoubleBuffered = true;
        SetStyle(ControlStyles.OptimizedDoubleBuffer | ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);
        BackColor = ThemeManager.Current.Bg;
        Size = new Size((int)(W * _scale), (int)(H * _scale));
        _autoHide = new System.Windows.Forms.Timer { Interval = 5000 };
        _autoHide.Tick += (_, _) => { _autoHide.Stop(); Hide(); };
    }

    protected override bool ShowWithoutActivation => true;

    protected override CreateParams CreateParams
    {
        get
        {
            var cp = base.CreateParams;
            cp.ExStyle |= NativeMethods.WS_EX_NOACTIVATE | NativeMethods.WS_EX_TOOLWINDOW | NativeMethods.WS_EX_TOPMOST;
            cp.ClassStyle |= NativeMethods.CS_DROPSHADOW;
            return cp;
        }
    }

    /// <summary>在选区的右下角显示；selRect 为 null 时用鼠标位置 fallback 估算。</summary>
    public void ShowAt(Rectangle? selRect, Point fallback)
    {
        _selRect = selRect;
        _fallback = fallback;
        _hover = false;
        Place();
        Show();
        NativeMethods.ShowWindow(Handle, NativeMethods.SW_SHOWNOACTIVATE);
        _autoHide.Stop();
        _autoHide.Start();
        Invalidate();
    }

    private void Place()
    {
        // 以目标位置所在显示器的真实 DPI 计算缩放（不依赖窗体当前句柄 DPI，避免跨屏错位）
        var probe = _selRect is Rectangle r0 ? new Point(r0.Right, r0.Bottom) : _fallback;
        _scale = MonitorDpi(probe) / 96f;
        float s = _scale;
        int w = (int)Math.Round(W * s), h = (int)Math.Round(H * s);
        Size = new Size(w, h);

        var screen = Screen.FromPoint(probe);
        var wa = screen.WorkingArea;
        int x, y;
        if (_selRect is Rectangle r)
        {
            int gx = (int)Math.Round(8 * s), gy = (int)Math.Round(5 * s);
            // 默认：选区右下角
            x = r.Right + gx;
            y = r.Bottom + gy;
            // 右边放不下 → 放选区左下；下边放不下 → 放选区上方
            if (x + w > wa.Right) x = r.Left - w - gx;
            if (y + h > wa.Bottom) y = r.Top - h - gy;
            if (x < wa.Left) x = Math.Clamp(r.Right + gx, wa.Left, Math.Max(wa.Left, wa.Right - w));
            if (y < wa.Top) y = Math.Clamp(r.Bottom + gy, wa.Top, Math.Max(wa.Top, wa.Bottom - h));
        }
        else
        {
            int gx = (int)Math.Round(10 * s), gy = (int)Math.Round(14 * s);
            x = _fallback.X + gx;
            y = _fallback.Y + gy;
            if (x + w > wa.Right) x = _fallback.X - w - (int)Math.Round(6 * s);
            if (y + h > wa.Bottom) y = _fallback.Y - h - (int)Math.Round(8 * s);
        }
        x = Math.Max(wa.Left, Math.Min(x, wa.Right - w));
        y = Math.Max(wa.Top, Math.Min(y, wa.Bottom - h));
        Location = new Point(x, y);
        ApplyRegion();
    }

    private static int MonitorDpi(Point pt)
    {
        try
        {
            var hmon = NativeMethods.MonitorFromPoint(new NativeMethods.POINT { X = pt.X, Y = pt.Y }, NativeMethods.MONITOR_DEFAULTTONEAREST);
            if (hmon != IntPtr.Zero &&
                NativeMethods.GetDpiForMonitor(hmon, NativeMethods.MDT_EFFECTIVE_DPI, out uint dpiX, out _) == 0 && dpiX >= 48)
                return (int)dpiX;
        }
        catch { }
        return 96;
    }

    protected override void OnResize(EventArgs e)
    {
        base.OnResize(e);
        ApplyRegion();
    }

    private void ApplyRegion()
    {
        if (!IsHandleCreated || Width <= 0 || Height <= 0) return;
        try
        {
            int pref = NativeMethods.DWMWCP_ROUND;
            NativeMethods.DwmSetWindowAttribute(Handle, NativeMethods.DWMWA_WINDOW_CORNER_PREFERENCE, ref pref, sizeof(int));
        }
        catch { }
        try
        {
            float r = R * _scale;
            int dia = (int)Math.Round(r * 2);
            var rgn = NativeMethods.CreateRoundRectRgn(0, 0, Width + 1, Height + 1, dia, dia);
            NativeMethods.SetWindowRgn(Handle, rgn, true);
        }
        catch { }
    }

    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
        ApplyRegion();
    }

    protected override void WndProc(ref Message m)
    {
        if (m.Msg == NativeMethods.WM_MOUSEACTIVATE)
        {
            m.Result = (IntPtr)NativeMethods.MA_NOACTIVATE;
            return;
        }
        base.WndProc(ref m);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        Draw.SetupGraphics(g);
        var p = ThemeManager.Current;
        float s = _scale;
        g.Clear(BackColor);
        g.ScaleTransform(s, s);

        // 底：Manggo 式深色小胶囊
        Color bg, border, fg;
        if (p.IsDark)
        {
            bg = _hover ? Color.FromArgb(0x3B, 0x3B, 0x3B) : Color.FromArgb(0x2B, 0x2B, 0x2B);
            border = _hover ? Color.FromArgb(0x5E, 0x5E, 0x5E) : Color.FromArgb(0x45, 0x45, 0x45);
            fg = _hover ? Color.White : Color.FromArgb(0xF2, 0xF2, 0xF2);
        }
        else
        {
            bg = _hover ? Color.FromArgb(0xEC, 0xEC, 0xEF) : Color.White;
            border = _hover ? Color.FromArgb(0xB8, 0xB8, 0xBF) : Color.FromArgb(0xD4, 0xD4, 0xD8);
            fg = Color.FromArgb(0x1F, 0x1F, 0x1F);
        }
        Draw.Fill(g, bg, 0.5f, 0.5f, W - 1, H - 1, R - 0.5f);
        Draw.Outline(g, border, 0.5f, 0.5f, W - 1, H - 1, R - 0.5f, 1f);

        // 图标：白色「文A」
        Draw.TextC(g, "文", 10f, fg, 12.6f, 12.2f, 12f, 12f, true, Draw.UiFont);
        Draw.TextC(g, "A", 12.5f, fg, 19.8f, 20.0f, 12f, 14f, true, Draw.LatinFont);
    }

    protected override void OnMouseEnter(EventArgs e)
    {
        base.OnMouseEnter(e);
        _hover = true;
        Invalidate();
    }

    protected override void OnMouseLeave(EventArgs e)
    {
        base.OnMouseLeave(e);
        _hover = false;
        Invalidate();
    }

    protected override void OnMouseClick(MouseEventArgs e)
    {
        base.OnMouseClick(e);
        if (e.Button == MouseButtons.Left)
        {
            _autoHide.Stop();
            Hide();
            Clicked?.Invoke();
        }
    }

    public void HideToolbar()
    {
        _autoHide.Stop();
        if (Visible) Hide();
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing) _autoHide.Dispose();
        base.Dispose(disposing);
    }
}
