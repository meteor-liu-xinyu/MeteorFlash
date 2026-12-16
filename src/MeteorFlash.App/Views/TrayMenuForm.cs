using System.Drawing.Drawing2D;
using System.Windows.Forms;
using MeteorFlash.App.Interop;
using MeteorFlash.App.Theme;

namespace MeteorFlash.App.Views;

/// <summary>
/// 托盘右键菜单：与面板一致的 pot 风格圆角菜单（深浅主题自适应、悬停高亮、
/// 分隔线、开关项），自绘以替代系统默认的灰色 ContextMenuStrip。
/// </summary>
public sealed class TrayMenuForm : Form
{
    public sealed class Item
    {
        public string Text { get; init; } = "";
        public bool IsSeparator { get; init; }
        /// <summary>非 null 时渲染为右侧开关，取值为当前状态。</summary>
        public bool? Toggle { get; init; }
        public Action? Action { get; init; }
    }

    private const float PadX = 6f;
    private const float PadY = 6f;
    private const float ItemH = 34f;
    private const float SepH = 9f;
    // 与 DWM 的系统圆角半径（8 DIP）保持一致：否则 DWM 按 8 裁圆并描边、
    // 自绘按更大半径描边，四角会出现两条错开的圆弧线。
    private const float Radius = 8f;
    private const float TextPx = 14f;
    private const float TextLeft = 16f;

    private readonly List<Item> _items;
    private int _hover = -1;
    private float _scale = 1f;
    private bool _closing;

    public TrayMenuForm(IEnumerable<Item> items)
    {
        _items = items.ToList();
        AutoScaleMode = AutoScaleMode.None;
        FormBorderStyle = FormBorderStyle.None;
        StartPosition = FormStartPosition.Manual;
        ShowInTaskbar = false;
        TopMost = true;
        KeyPreview = true;
        DoubleBuffered = true;
        SetStyle(ControlStyles.OptimizedDoubleBuffer | ControlStyles.AllPaintingInWmPaint |
                 ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);
        BackColor = ThemeManager.Current.Card1;
    }

    protected override CreateParams CreateParams
    {
        get
        {
            var cp = base.CreateParams;
            cp.ExStyle |= NativeMethods.WS_EX_TOOLWINDOW;
            cp.ClassStyle |= NativeMethods.CS_DROPSHADOW;
            return cp;
        }
    }

    /// <summary>在光标位置附近弹出（托盘区通常在屏幕右下：菜单贴光标上方、右对齐）。</summary>
    public void ShowAt(Point cursor)
    {
        _scale = MonitorDpi(cursor) / 96f;
        float s = _scale;
        float maxText = 0f;
        bool hasToggle = _items.Any(i => i.Toggle != null);
        using (var bmp = new Bitmap(1, 1))
        using (var g = Graphics.FromImage(bmp))
        {
            Draw.SetupGraphics(g);
            foreach (var it in _items)
                if (!it.IsSeparator)
                    maxText = Math.Max(maxText, Draw.Measure(g, it.Text, TextPx).Width);
        }
        float rightNeed = hasToggle ? 46f : 16f;
        float wLogical = Math.Max(148f, TextLeft + maxText + rightNeed + 8f);
        float hLogical = PadY * 2f;
        foreach (var it in _items) hLogical += it.IsSeparator ? SepH : ItemH;

        int w = (int)Math.Ceiling(wLogical * s), h = (int)Math.Ceiling(hLogical * s);
        var wa = Screen.FromPoint(cursor).WorkingArea;
        int x = cursor.X - w + (int)Math.Round(12 * s);
        int y = cursor.Y - h - (int)Math.Round(6 * s);
        if (y < wa.Top) y = cursor.Y + (int)Math.Round(12 * s);
        x = Math.Max(wa.Left + 4, Math.Min(x, wa.Right - w - 4));
        y = Math.Max(wa.Top + 4, Math.Min(y, wa.Bottom - h - 4));
        Bounds = new Rectangle(x, y, w, h);
        _hover = -1;
        Show();
        Activate();
    }

    internal void SetHoverForTest(int index)
    {
        _hover = index;
        Invalidate();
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

    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
        ApplyRound();
    }

    private void ApplyRound()
    {
        if (!IsHandleCreated || Width <= 0 || Height <= 0) return;
        try
        {
            int pref = NativeMethods.DWMWCP_ROUND;
            NativeMethods.DwmSetWindowAttribute(Handle, NativeMethods.DWMWA_WINDOW_CORNER_PREFERENCE, ref pref, sizeof(int));
            // DWM 圆角会自带 1px 边框，颜色指定为与自绘描边一致的 PillBorder，避免圆角处出现第二圈线
            var bc = ThemeManager.Current.PillBorder;
            int cref = bc.R | (bc.G << 8) | (bc.B << 16);
            NativeMethods.DwmSetWindowAttribute(Handle, NativeMethods.DWMWA_BORDER_COLOR, ref cref, sizeof(int));
        }
        catch { }
        try
        {
            int r = (int)Math.Round(Radius * _scale);
            var rgn = NativeMethods.CreateRoundRectRgn(0, 0, Width + 1, Height + 1, r * 2, r * 2);
            if (rgn != IntPtr.Zero) NativeMethods.SetWindowRgn(Handle, rgn, true);
        }
        catch { }
    }

    protected override void OnShown(EventArgs e)
    {
        base.OnShown(e);
        ApplyRound();
        Activate();
        try { NativeMethods.SetForegroundWindow(Handle); } catch { }
    }

    protected override void OnDeactivate(EventArgs e)
    {
        base.OnDeactivate(e);
        CloseMenu();
    }

    private void CloseMenu()
    {
        if (_closing || IsDisposed) return;
        _closing = true;
        Close();
    }

    private int IndexAt(Point client)
    {
        if (_scale <= 0) return -1;
        float x = client.X / _scale, y = client.Y / _scale;
        float w = Width / _scale;
        if (x < PadX || x > w - PadX) return -1;
        float cy = PadY;
        for (int i = 0; i < _items.Count; i++)
        {
            float hh = _items[i].IsSeparator ? SepH : ItemH;
            if (y >= cy && y < cy + hh) return _items[i].IsSeparator ? -1 : i;
            cy += hh;
        }
        return -1;
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        int i = IndexAt(e.Location);
        if (i != _hover)
        {
            _hover = i;
            Cursor = i >= 0 ? Cursors.Hand : Cursors.Default;
            Invalidate();
        }
    }

    protected override void OnMouseLeave(EventArgs e)
    {
        base.OnMouseLeave(e);
        if (_hover != -1)
        {
            _hover = -1;
            Invalidate();
        }
    }

    protected override void OnMouseDown(MouseEventArgs e)
    {
        base.OnMouseDown(e);
        if (e.Button != MouseButtons.Left) return;
        int i = IndexAt(e.Location);
        if (i >= 0) Pick(i);
    }

    private void Pick(int index)
    {
        if (index < 0 || index >= _items.Count) return;
        var action = _items[index].Action;
        _closing = true;
        Close();
        action?.Invoke();
    }

    private int NextEnabled(int from, int dir)
    {
        int n = _items.Count;
        if (n == 0) return -1;
        int i = from;
        for (int k = 0; k < n; k++)
        {
            i = (i + dir + n) % n;
            if (!_items[i].IsSeparator) return i;
        }
        return -1;
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        if (e.KeyCode == Keys.Escape)
        {
            CloseMenu();
            e.Handled = true;
            return;
        }
        if (e.KeyCode == Keys.Enter)
        {
            if (_hover >= 0) Pick(_hover);
            e.Handled = true;
            return;
        }
        if (e.KeyCode is Keys.Down or Keys.Up)
        {
            int dir = e.KeyCode == Keys.Down ? 1 : -1;
            int next = _hover < 0 ? NextEnabled(dir > 0 ? -1 : 0, dir) : NextEnabled(_hover, dir);
            if (next >= 0)
            {
                _hover = next;
                Invalidate();
            }
            e.Handled = true;
            return;
        }
        base.OnKeyDown(e);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        Draw.SetupGraphics(g);
        float s = _scale;
        var p = ThemeManager.Current;
        g.Clear(BackColor);
        g.ScaleTransform(s, s);
        float w = Width / s, h = Height / s;
        Draw.Fill(g, p.Card1, 0, 0, w, h, Radius);
        Draw.Outline(g, p.PillBorder, 0.5f, 0.5f, w - 1f, h - 1f, Radius, 1f);

        float y = PadY;
        for (int i = 0; i < _items.Count; i++)
        {
            var it = _items[i];
            if (it.IsSeparator)
            {
                float ly = y + SepH / 2f;
                using var pen = new Pen(p.Border, 1f);
                g.DrawLine(pen, 12f, ly, w - 12f, ly);
                y += SepH;
                continue;
            }

            if (i == _hover)
                Draw.Fill(g, p.Card2, PadX, y + 1.5f, w - PadX * 2f, ItemH - 3f, 8f);
            Draw.Text(g, it.Text, TextPx, p.Fg, TextLeft, y + (ItemH - 15f) / 2f);

            if (it.Toggle != null)
            {
                bool on = it.Toggle.Value;
                const float sw = 26f, sh = 14f;
                float sx = w - PadX - 12f - sw;
                float sy = y + (ItemH - sh) / 2f;
                Draw.Fill(g, on ? p.Primary : p.PillBorder, sx, sy, sw, sh, sh / 2f);
                float kd = sh - 4f;
                float kx = on ? sx + sw - kd - 2f : sx + 2f;
                using var kb = new SolidBrush(Color.FromArgb(255, 250, 250, 250));
                g.FillEllipse(kb, kx, sy + 2f, kd, kd);
            }
            y += ItemH;
        }
    }
}
