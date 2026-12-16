using System.Drawing.Drawing2D;
using System.Windows.Forms;
using MeteorFlash.App.Interop;
using MeteorFlash.App.Theme;

namespace MeteorFlash.App.Views;

/// <summary>语言选择下拉（自绘列表，轻量弹窗）。</summary>
public sealed class LangPopup : Form
{
    private readonly List<(string Code, string Name)> _items;
    private string _selected;
    private int _hover = -1;
    private int _scroll;
    private const int ItemH = 30;
    private const int MaxVisible = 9;
    private float S => DeviceDpi / 96f;

    public event Action<string>? Picked;

    public LangPopup(IEnumerable<(string Code, string Name)> items, string selected, int widthLogical = 176)
    {
        _items = items.ToList();
        _selected = selected;
        FormBorderStyle = FormBorderStyle.None;
        ShowInTaskbar = false;
        TopMost = true;
        StartPosition = FormStartPosition.Manual;
        DoubleBuffered = true;
        SetStyle(ControlStyles.OptimizedDoubleBuffer | ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint, true);
        BackColor = ThemeManager.Current.Card1;
        int visible = Math.Min(_items.Count, MaxVisible);
        Size = new Size((int)Math.Round(widthLogical * S), (int)Math.Round((visible * ItemH + 8) * S));
        int sel = _items.FindIndex(x => x.Code == selected);
        if (sel >= visible) _scroll = sel - visible + 1;
    }

    protected override CreateParams CreateParams
    {
        get
        {
            var cp = base.CreateParams;
            cp.ClassStyle |= NativeMethods.CS_DROPSHADOW;
            return cp;
        }
    }

    public void ShowAt(Point screenPoint)
    {
        var screen = Screen.FromPoint(screenPoint);
        var wa = screen.WorkingArea;
        int x = Math.Max(wa.Left, Math.Min(screenPoint.X, wa.Right - Width));
        int y = screenPoint.Y;
        if (y + Height > wa.Bottom) y = screenPoint.Y - Height;
        y = Math.Max(wa.Top, Math.Min(y, wa.Bottom - Height));
        Location = new Point(x, y);
        Show();
        Activate();
    }

    private int VisibleCount => Math.Max(1, (int)Math.Round((Height / S - 8) / ItemH));

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        Draw.SetupGraphics(g);
        var p = ThemeManager.Current;
        float s = S;
        g.ScaleTransform(s, s);
        g.Clear(p.Card1);
        float w = Width / s;

        var visible = VisibleCount;
        for (int i = 0; i < visible; i++)
        {
            int idx = i + _scroll;
            if (idx >= _items.Count) break;
            float y = 4 + i * ItemH;
            bool hover = idx == _hover;
            bool cur = _items[idx].Code == _selected;
            if (hover) Draw.Fill(g, p.Hover, 4, y, w - 8, ItemH, 6);
            if (cur) Draw.LangDot(g, _items[idx].Code, 18, y + ItemH / 2f);
            Draw.Text(g, _items[idx].Name, 14, cur ? p.Fg : (hover ? p.Fg : p.Dim), 30, y + 7.5f, cur);
            if (cur)
            {
                using var pen = new Pen(p.Primary, 1.6f) { StartCap = LineCap.Round, EndCap = LineCap.Round };
                g.DrawLines(pen, new[]
                {
                    new PointF(w - 24, y + ItemH / 2f),
                    new PointF(w - 20, y + ItemH / 2f + 4),
                    new PointF(w - 13, y + ItemH / 2f - 4),
                });
            }
        }
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        int i = (int)((e.Y / S - 4) / ItemH);
        if (i < 0 || i >= VisibleCount) i = -1;
        if (i >= 0 && i + _scroll >= _items.Count) i = -1;
        if (i != _hover)
        {
            _hover = i;
            Invalidate();
        }
    }

    protected override void OnMouseLeave(EventArgs e)
    {
        base.OnMouseLeave(e);
        _hover = -1;
        Invalidate();
    }

    protected override void OnMouseClick(MouseEventArgs e)
    {
        base.OnMouseClick(e);
        int i = (int)((e.Y / S - 4) / ItemH);
        int idx = i + _scroll;
        if (i >= 0 && i < VisibleCount && idx >= 0 && idx < _items.Count)
        {
            var code = _items[idx].Code;
            Picked?.Invoke(code);
            Close();
        }
    }

    protected override void OnMouseWheel(MouseEventArgs e)
    {
        base.OnMouseWheel(e);
        int max = Math.Max(0, _items.Count - VisibleCount);
        int next = Math.Clamp(_scroll - Math.Sign(e.Delta), 0, max);
        if (next != _scroll)
        {
            _scroll = next;
            _hover = -1;
            Invalidate();
        }
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        if (e.KeyCode == Keys.Escape) { Close(); return; }
        int cur = _hover >= 0 ? _hover + _scroll : _items.FindIndex(x => x.Code == _selected);
        if (e.KeyCode == Keys.Down) cur = Math.Min(_items.Count - 1, cur + 1);
        else if (e.KeyCode == Keys.Up) cur = Math.Max(0, cur - 1);
        else if (e.KeyCode == Keys.Enter && cur >= 0 && cur < _items.Count)
        {
            var code = _items[cur].Code;
            Picked?.Invoke(code);
            Close();
            return;
        }
        else return;

        _hover = cur - _scroll;
        var vis = VisibleCount;
        if (cur < _scroll) _scroll = cur;
        else if (cur >= _scroll + vis) _scroll = cur - vis + 1;
        _hover = cur - _scroll;
        Invalidate();
    }

    protected override void OnDeactivate(EventArgs e)
    {
        base.OnDeactivate(e);
        if (!IsDisposed && Visible) Close();
    }
}
