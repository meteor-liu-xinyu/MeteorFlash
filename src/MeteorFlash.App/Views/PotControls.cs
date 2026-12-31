using System.Drawing.Drawing2D;
using System.Windows.Forms;
using MeteorFlash.App.Interop;
using MeteorFlash.App.Services;
using MeteorFlash.App.Theme;

namespace MeteorFlash.App.Views;

internal static class DpiUtil
{
    public static float S(Control c) => c.DeviceDpi <= 0 ? 1f : c.DeviceDpi / 96f;
}

internal static class ColorUtil
{
    public static Color Mix(Color a, Color b, float t)
    {
        t = Math.Max(0f, Math.Min(1f, t));
        return Color.FromArgb(
            (int)Math.Round(a.A + (b.A - a.A) * t),
            (int)Math.Round(a.R + (b.R - a.R) * t),
            (int)Math.Round(a.G + (b.G - a.G) * t),
            (int)Math.Round(a.B + (b.B - a.B) * t));
    }
}

/// <summary>pot 风格的圆角卡片容器（Card + CardBody）。</summary>
internal sealed class CardPanel : Panel
{
    public int Radius { get; set; } = 14;
    public Color FillColor { get; set; } = Color.Empty;

    public CardPanel()
    {
        DoubleBuffered = true;
        SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint |
                 ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
        BackColor = ThemeManager.Current.Bg;
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        Draw.SetupGraphics(g);
        float s = DpiUtil.S(this);
        g.Clear(BackColor);
        g.ScaleTransform(s, s);
        var c = FillColor.IsEmpty ? ThemeManager.Current.Card1 : FillColor;
        Draw.Fill(g, c, 0, 0, Width / s, Height / s, Radius);
    }
}

/// <summary>pot / NextUI 风格开关。</summary>
internal sealed class ToggleSwitch : Control
{
    private bool _checked;
    private bool _hover;

    public event EventHandler? CheckedChanged;

    public bool Checked
    {
        get => _checked;
        set
        {
            if (_checked == value) return;
            _checked = value;
            Invalidate();
        }
    }

    public ToggleSwitch()
    {
        DoubleBuffered = true;
        SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint |
                 ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw |
                 ControlStyles.Selectable, true);
        TabStop = false;
        Cursor = Cursors.Hand;
        BackColor = ThemeManager.Current.Card1;
        Size = new Size(44, 24);
    }

    protected override void OnMouseEnter(EventArgs e) { base.OnMouseEnter(e); _hover = true; Invalidate(); }
    protected override void OnMouseLeave(EventArgs e) { base.OnMouseLeave(e); _hover = false; Invalidate(); }

    protected override void OnClick(EventArgs e)
    {
        base.OnClick(e);
        _checked = !_checked;
        Invalidate();
        CheckedChanged?.Invoke(this, EventArgs.Empty);
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        if (e.KeyCode == Keys.Space)
        {
            _checked = !_checked;
            Invalidate();
            CheckedChanged?.Invoke(this, EventArgs.Empty);
            e.Handled = true;
        }
        base.OnKeyDown(e);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        Draw.SetupGraphics(g);
        float s = DpiUtil.S(this);
        var p = ThemeManager.Current;
        g.Clear(BackColor);
        g.ScaleTransform(s, s);
        float w = Width / s, h = Height / s;
        float r = h / 2f;
        Color track = _checked
            ? (_hover ? ColorUtil.Mix(p.Primary, Color.White, 0.12f) : p.Primary)
            : (_hover ? ColorUtil.Mix(p.PillBorder, Color.White, 0.12f) : p.PillBorder);
        Draw.Fill(g, track, 0, 0, w, h, r);
        float d = h - 6f;
        float x = _checked ? w - d - 3f : 3f;
        using var b = new SolidBrush(Color.FromArgb(255, 250, 250, 250));
        g.FillEllipse(b, x, 3f, d, d);
    }
}

/// <summary>pot / NextUI 风格圆角按钮（primary / flat / bordered / ghost / danger）。</summary>
internal sealed class PillButton : Control
{
    public enum Kind { Primary, Flat, Bordered, Ghost, Danger }

    public Kind Variant { get; set; } = Kind.Flat;
    public float FontPx { get; set; } = 14f;
    public bool Bold { get; set; }

    private bool _hover, _down;

    public PillButton()
    {
        DoubleBuffered = true;
        SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint |
                 ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw |
                 ControlStyles.Selectable, true);
        TabStop = false;
        Cursor = Cursors.Hand;
        BackColor = ThemeManager.Current.Bg;
        Size = new Size(96, 38);
    }

    protected override void OnMouseEnter(EventArgs e) { base.OnMouseEnter(e); _hover = true; Invalidate(); }
    protected override void OnMouseLeave(EventArgs e) { base.OnMouseLeave(e); _hover = false; _down = false; Invalidate(); }
    protected override void OnMouseDown(MouseEventArgs e) { base.OnMouseDown(e); _down = true; Invalidate(); }
    protected override void OnMouseUp(MouseEventArgs e) { base.OnMouseUp(e); _down = false; Invalidate(); }
    protected override void OnEnabledChanged(EventArgs e) { base.OnEnabledChanged(e); Invalidate(); }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        Draw.SetupGraphics(g);
        float s = DpiUtil.S(this);
        var p = ThemeManager.Current;
        g.Clear(BackColor);
        g.ScaleTransform(s, s);
        float w = Width / s, h = Height / s;
        const float r = 12f;
        bool en = Enabled;

        Color fill, border, text;
        switch (Variant)
        {
            case Kind.Primary:
                fill = p.Primary; border = Color.Empty; text = p.PrimaryFg;
                if (!en) { fill = ColorUtil.Mix(p.Primary, p.Bg, 0.55f); text = ColorUtil.Mix(p.PrimaryFg, p.Bg, 0.4f); }
                else if (_down) fill = ColorUtil.Mix(p.Primary, Color.Black, 0.12f);
                else if (_hover) fill = ColorUtil.Mix(p.Primary, Color.White, 0.12f);
                break;
            case Kind.Flat:
                fill = _hover ? ColorUtil.Mix(p.Card2, Color.White, 0.06f) : p.Card2;
                border = Color.Empty; text = en ? p.Fg : p.Dim;
                if (_down) fill = ColorUtil.Mix(p.Card2, Color.Black, 0.15f);
                break;
            case Kind.Bordered:
                fill = _hover ? p.Hover : Color.Empty;
                border = p.PillBorder; text = en ? p.Fg : p.Dim;
                break;
            case Kind.Danger:
                fill = _hover ? ColorUtil.Mix(p.Error, p.Bg, 0.85f) : Color.Empty;
                border = p.PillBorder; text = en ? p.Error : p.Dim;
                break;
            default: // Ghost
                fill = _hover ? p.Hover : Color.Empty;
                border = Color.Empty; text = en ? p.Fg : p.Dim;
                break;
        }

        if (!fill.IsEmpty) Draw.Fill(g, fill, 0, 0, w, h, r);
        if (!border.IsEmpty) Draw.Outline(g, border, 0.5f, 0.5f, w - 1f, h - 1f, r, 1f);
        Draw.TextC(g, Text ?? "", FontPx, text, w / 2f, h / 2f, w, h, Bold);
    }
}

/// <summary>圆角边框输入框，内部包一个无边框 TextBox。</summary>
internal sealed class InputField : Control
{
    private readonly TextBox _tb;
    private bool _focused;
    private bool _hover;

    public event EventHandler? Submitted;

    public TextBox Inner => _tb;

    [System.Diagnostics.CodeAnalysis.AllowNull]
    public override string Text
    {
        get => _tb.Text;
        set { var v = value ?? ""; if (_tb.Text != v) _tb.Text = v; }
    }

    public bool Password
    {
        get => _tb.UseSystemPasswordChar;
        set => _tb.UseSystemPasswordChar = value;
    }

    public bool ReadOnly
    {
        get => _tb.ReadOnly;
        set { _tb.ReadOnly = value; Invalidate(); }
    }

    public int MaxLength
    {
        get => _tb.MaxLength;
        set => _tb.MaxLength = value;
    }

    public InputField(string text, bool password = false)
    {
        DoubleBuffered = true;
        SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint |
                 ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
        BackColor = ThemeManager.Current.Card1;
        TabStop = false;
        Height = 40;
        var p = ThemeManager.Current;
        _tb = new TextBox
        {
            Text = text,
            BorderStyle = BorderStyle.None,
            BackColor = p.Card1,
            ForeColor = p.Fg,
            Font = new Font(Draw.UiFont, 10.5f),
            UseSystemPasswordChar = password,
        };
        _tb.Enter += (_, _) => { _focused = true; Invalidate(); };
        _tb.Leave += (_, _) => { _focused = false; Invalidate(); };
        _tb.KeyDown += (_, e) =>
        {
            if (e.KeyCode == Keys.Enter)
            {
                e.SuppressKeyPress = true;
                Submitted?.Invoke(this, EventArgs.Empty);
            }
        };
        Controls.Add(_tb);
    }

    protected override void OnHandleCreated(EventArgs e) { base.OnHandleCreated(e); PositionChild(); }
    protected override void OnResize(EventArgs e) { base.OnResize(e); PositionChild(); }
    protected override void OnFontChanged(EventArgs e) { base.OnFontChanged(e); PositionChild(); }

    private void PositionChild()
    {
        if (_tb == null) return;
        float s = DpiUtil.S(this);
        int x = (int)Math.Round(12 * s);
        int h = _tb.PreferredHeight;
        _tb.SetBounds(x, Math.Max(0, (Height - h) / 2), Math.Max(10, Width - x * 2), h);
    }

    protected override void OnMouseEnter(EventArgs e) { base.OnMouseEnter(e); _hover = true; Invalidate(); }
    protected override void OnMouseLeave(EventArgs e) { base.OnMouseLeave(e); _hover = false; Invalidate(); }
    protected override void OnMouseDown(MouseEventArgs e) { base.OnMouseDown(e); _tb.Focus(); }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        Draw.SetupGraphics(g);
        float s = DpiUtil.S(this);
        var p = ThemeManager.Current;
        g.Clear(BackColor);
        g.ScaleTransform(s, s);
        float w = Width / s, h = Height / s;
        var border = _focused ? p.Primary : (_hover ? p.Dim : p.PillBorder);
        Draw.Outline(g, border, 0.5f, 0.5f, w - 1f, h - 1f, 10f, _focused ? 1.6f : 1f);
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing) _tb?.Dispose();
        base.Dispose(disposing);
    }
}

/// <summary>pot 风格下拉选择框：左侧当前值，右侧下拉箭头，点击弹出圆角菜单。</summary>
internal sealed class SelectField : Control
{
    public sealed record Option(string Value, string Label);

    private readonly List<Option> _items = new();
    private string _value = "";
    private bool _hover;
    private PotPopupMenu? _menu;

    public event EventHandler? Changed;
    public event Action<bool>? PopupStateChanged;

    public string SelectedValue
    {
        get => _value;
        set { if (_value == value) return; _value = value ?? ""; Invalidate(); }
    }

    public string SelectedLabel => _items.FirstOrDefault(o => o.Value == _value)?.Label ?? "";

    public SelectField()
    {
        DoubleBuffered = true;
        SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint |
                 ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
        TabStop = false;
        Cursor = Cursors.Hand;
        BackColor = ThemeManager.Current.Card1;
        Height = 40;
        Width = 110;
    }

    public void SetItems(IEnumerable<Option> items, string value)
    {
        _items.Clear();
        _items.AddRange(items);
        _value = value ?? "";
        FitWidth();
        Invalidate();
    }

    public void FitWidth()
    {
        using var font = new Font(Draw.UiFont, 10.5f);
        int max = 0;
        foreach (var it in _items)
            max = Math.Max(max, TextRenderer.MeasureText(it.Label, font, Size.Empty, TextFormatFlags.NoPadding).Width);
        float s = DpiUtil.S(this);
        Width = Math.Max((int)(96 * s), max + (int)(54 * s));
    }

    protected override void OnMouseEnter(EventArgs e) { base.OnMouseEnter(e); _hover = true; Invalidate(); }
    protected override void OnMouseLeave(EventArgs e) { base.OnMouseLeave(e); _hover = false; Invalidate(); }

    protected override void OnClick(EventArgs e)
    {
        base.OnClick(e);
        OpenMenu();
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        if (e.KeyCode is Keys.Space or Keys.Enter or Keys.Down)
        {
            OpenMenu();
            e.Handled = true;
        }
        base.OnKeyDown(e);
    }

    private void OpenMenu()
    {
        if (_items.Count == 0) return;
        CloseMenu();
        float s = DpiUtil.S(this);
        int itemH = (int)Math.Round(34 * s);
        int pad = (int)Math.Round(6 * s);
        int visible = Math.Min(_items.Count, 10);
        using var font = new Font(Draw.UiFont, 10.5f);
        int max = 0;
        foreach (var it in _items)
            max = Math.Max(max, TextRenderer.MeasureText(it.Label, font, Size.Empty, TextFormatFlags.NoPadding).Width);
        int w = Math.Max(Width, max + (int)(56 * s));
        int h = visible * itemH + pad * 2;

        var menu = new PotPopupMenu(_items, _value, s, opt =>
        {
            if (_value == opt.Value) return;
            _value = opt.Value;
            Invalidate();
            Changed?.Invoke(this, EventArgs.Empty);
        });

        var wa = Screen.FromControl(this).WorkingArea;
        var below = PointToScreen(new Point(0, Height + (int)(4 * s)));
        var above = PointToScreen(new Point(0, 0));
        int x = Math.Max(wa.Left, Math.Min(below.X, wa.Right - w));
        int y = below.Y;
        if (y + h > wa.Bottom) y = above.Y - h - (int)(4 * s);
        y = Math.Max(wa.Top, y);
        menu.StartPosition = FormStartPosition.Manual;
        menu.SetBounds(x, y, w, h);
        menu.FormClosed += (_, _) =>
        {
            if (ReferenceEquals(_menu, menu)) _menu = null;
            PopupStateChanged?.Invoke(false);
        };
        _menu = menu;
        PopupStateChanged?.Invoke(true);
        var owner = FindForm();
        if (owner != null) menu.Show(owner); else menu.Show();
    }

    public void CloseMenu()
    {
        var m = _menu;
        _menu = null;
        if (m != null && !m.IsDisposed) m.Close();
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        Draw.SetupGraphics(g);
        float s = DpiUtil.S(this);
        var p = ThemeManager.Current;
        g.Clear(BackColor);
        g.ScaleTransform(s, s);
        float w = Width / s, h = Height / s;
        if (_hover) Draw.Fill(g, p.Hover, 0, 0, w, h, 12f);
        Draw.Outline(g, p.PillBorder, 0.5f, 0.5f, w - 1f, h - 1f, 12f, 1f);
        Draw.Text(g, SelectedLabel, 14, p.Fg, 16, (h - 15f) / 2f);
        // 下拉箭头
        float cx = w - 18f, cy = h / 2f;
        Draw.Line(g, p.Dim, 1.4f, cx - 4.5f, cy - 1.8f, cx, cy + 2.4f, cx + 4.5f, cy - 1.8f);
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing) CloseMenu();
        base.Dispose(disposing);
    }
}

/// <summary>下拉弹出菜单（圆角、可滚动、点选即收起）。</summary>
internal sealed class PotPopupMenu : Form
{
    private readonly List<SelectField.Option> _items;
    private readonly Action<SelectField.Option> _onPick;
    private readonly float _s;
    private string _selected;
    private int _hover = -1;
    private int _top;
    private const int ItemH = 34;
    private const int Pad = 6;

    public PotPopupMenu(List<SelectField.Option> items, string selected, float scale, Action<SelectField.Option> onPick)
    {
        _items = items;
        _selected = selected ?? "";
        _s = scale <= 0 ? 1f : scale;
        _onPick = onPick;
        FormBorderStyle = FormBorderStyle.None;
        StartPosition = FormStartPosition.Manual;
        ShowInTaskbar = false;
        TopMost = true;
        KeyPreview = true;
        DoubleBuffered = true;
        SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint |
                 ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
        BackColor = ThemeManager.Current.Card1;
        var idx = _items.FindIndex(o => o.Value == _selected);
        if (idx >= 0) _hover = idx;
    }

    private int VisibleCount => Math.Max(1, (int)Math.Floor((Height / _s - Pad * 2) / ItemH));

    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
        ApplyRoundRegion();
    }

    private void ApplyRoundRegion()
    {
        try
        {
            int r = (int)Math.Round(12 * _s);
            var rgn = NativeMethods.CreateRoundRectRgn(0, 0, Width + 1, Height + 1, r * 2, r * 2);
            if (rgn != IntPtr.Zero) SetWindowRgn(Handle, rgn, true);
        }
        catch { }
    }

    [System.Runtime.InteropServices.DllImport("user32.dll")]
    private static extern IntPtr SetWindowRgn(IntPtr hWnd, IntPtr hRgn, bool bRedraw);

    protected override void OnDeactivate(EventArgs e)
    {
        base.OnDeactivate(e);
        Close();
    }

    protected override void OnShown(EventArgs e)
    {
        base.OnShown(e);
        Activate();
        Focus();
        EnsureHoverVisible();
    }

    private void EnsureHoverVisible()
    {
        int maxTop = Math.Max(0, _items.Count - VisibleCount);
        if (_hover >= 0)
        {
            if (_hover < _top) _top = _hover;
            else if (_hover >= _top + VisibleCount) _top = _hover - VisibleCount + 1;
        }
        _top = Math.Max(0, Math.Min(_top, maxTop));
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        if (e.KeyCode == Keys.Escape) { Close(); e.Handled = true; return; }
        if (e.KeyCode == Keys.Enter)
        {
            if (_hover >= 0 && _hover < _items.Count) Pick(_items[_hover]);
            e.Handled = true;
            return;
        }
        if (e.KeyCode == Keys.Down || e.KeyCode == Keys.Up)
        {
            int dir = e.KeyCode == Keys.Down ? 1 : -1;
            if (_items.Count > 0) _hover = Math.Max(0, Math.Min(_items.Count - 1, (_hover < 0 ? (dir > 0 ? -1 : 0) : _hover) + dir));
            EnsureHoverVisible();
            Invalidate();
            e.Handled = true;
            return;
        }
        base.OnKeyDown(e);
    }

    protected override void OnMouseWheel(MouseEventArgs e)
    {
        base.OnMouseWheel(e);
        int maxTop = Math.Max(0, _items.Count - VisibleCount);
        _top = Math.Max(0, Math.Min(maxTop, _top - Math.Sign(e.Delta)));
        Invalidate();
    }

    private int IndexAt(Point pt)
    {
        var y = (int)Math.Floor(pt.Y / _s);
        if (y < Pad) return -1;
        int i = _top + (y - Pad) / ItemH;
        if (i < _top || i >= _items.Count || i >= _top + VisibleCount) return -1;
        return i;
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        int i = IndexAt(e.Location);
        if (i != _hover) { _hover = i; Invalidate(); }
    }

    protected override void OnMouseLeave(EventArgs e)
    {
        base.OnMouseLeave(e);
        if (_hover >= 0) { _hover = -1; Invalidate(); }
    }

    protected override void OnMouseDown(MouseEventArgs e)
    {
        base.OnMouseDown(e);
        int i = IndexAt(e.Location);
        if (i >= 0) Pick(_items[i]);
    }

    private void Pick(SelectField.Option opt)
    {
        _onPick(opt);
        Close();
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        Draw.SetupGraphics(g);
        var p = ThemeManager.Current;
        g.Clear(BackColor);
        g.ScaleTransform(_s, _s);
        float w = Width / _s, h = Height / _s;
        Draw.Fill(g, p.Card1, 0, 0, w, h, 12f);
        Draw.Outline(g, p.PillBorder, 0.5f, 0.5f, w - 1f, h - 1f, 12f, 1f);
        g.SetClip(new RectangleF(Pad - 2, Pad, w - Pad * 2 + 4, h - Pad * 2));
        int visible = VisibleCount;
        for (int n = 0; n < visible; n++)
        {
            int i = _top + n;
            if (i >= _items.Count) break;
            float y = Pad + n * ItemH;
            if (i == _hover) Draw.Fill(g, p.Card2, Pad, y + 2, w - Pad * 2, ItemH - 4, 8f);
            var opt = _items[i];
            bool sel = opt.Value == _selected;
            Draw.Text(g, opt.Label, 14, sel ? p.Primary : p.Fg, Pad + 12, y + (ItemH - 15f) / 2f);
        }
        g.ResetClip();
    }
}

/// <summary>pot 风格快捷键录入框：点击后按下组合键即设置。</summary>
internal sealed class HotkeyField : Control
{
    private bool _capturing;
    private bool _hover;
    private bool _hoverConfirm;
    private string _before = "";

    public event EventHandler? ValueChanged;

    public string Value { get; private set; } = "";

    public HotkeyField(string value)
    {
        Value = value ?? "";
        DoubleBuffered = true;
        SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint |
                 ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw |
                 ControlStyles.Selectable, true);
        TabStop = true;
        BackColor = ThemeManager.Current.Card1;
        Size = new Size(280, 54);
    }

    public void SetValue(string value)
    {
        Value = value ?? "";
        Invalidate();
    }

    private RectangleF ConfirmRect(float w, float h) => new(w - 10f - 52f, (h - 28f) / 2f, 52f, 28f);

    protected override bool IsInputKey(Keys keyData) => true;

    protected override void OnMouseEnter(EventArgs e)
    {
        base.OnMouseEnter(e);
        _hover = true;
        UpdateHover(Point.Empty);
        Invalidate();
    }

    protected override void OnMouseLeave(EventArgs e)
    {
        base.OnMouseLeave(e);
        _hover = false;
        _hoverConfirm = false;
        Cursor = Cursors.Default;
        Invalidate();
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        UpdateHover(e.Location);
    }

    private void UpdateHover(Point p)
    {
        float s = DpiUtil.S(this);
        var rc = ConfirmRect(Width / s, Height / s);
        bool over = rc.Contains(p.X / s, p.Y / s);
        bool hc = over && !string.IsNullOrEmpty(Value);
        if (hc != _hoverConfirm)
        {
            _hoverConfirm = hc;
            Cursor = hc ? Cursors.Hand : Cursors.IBeam;
            Invalidate();
        }
    }

    protected override void OnMouseDown(MouseEventArgs e)
    {
        base.OnMouseDown(e);
        if (e.Button != MouseButtons.Left) return;
        float s = DpiUtil.S(this);
        if (!string.IsNullOrEmpty(Value) && ConfirmRect(Width / s, Height / s).Contains(e.X / s, e.Y / s))
        {
            _capturing = false;
            Invalidate();
            return;
        }
        BeginCapture();
    }

    private void BeginCapture()
    {
        if (_capturing) return;
        _before = Value;
        _capturing = true;
        Focus();
        Invalidate();
    }

    protected override void OnEnter(EventArgs e) { base.OnEnter(e); Invalidate(); }

    protected override void OnLostFocus(EventArgs e)
    {
        base.OnLostFocus(e);
        if (_capturing)
        {
            if (string.IsNullOrEmpty(Value)) Value = _before;
            _capturing = false;
            Invalidate();
        }
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        var key = e.KeyCode & Keys.KeyCode;
        if (!_capturing)
        {
            if (key is Keys.Space or Keys.Enter) BeginCapture();
            base.OnKeyDown(e);
            return;
        }

        if (key is Keys.ControlKey or Keys.LControlKey or Keys.RControlKey or
            Keys.ShiftKey or Keys.LShiftKey or Keys.RShiftKey or
            Keys.Menu or Keys.LMenu or Keys.RMenu or Keys.LWin or Keys.RWin)
        {
            e.Handled = true;
            return;
        }

        if (key == Keys.Escape)
        {
            Value = _before;
            _capturing = false;
            Invalidate();
            e.Handled = true;
            return;
        }

        if (key is Keys.Back or Keys.Delete)
        {
            Value = "";
            _before = "";
            _capturing = false;
            Invalidate();
            ValueChanged?.Invoke(this, EventArgs.Empty);
            e.Handled = true;
            return;
        }

        uint mods = 0;
        var mk = ModifierKeys;
        if ((mk & Keys.Alt) != 0) mods |= 1;
        if ((mk & Keys.Control) != 0) mods |= 2;
        if ((mk & Keys.Shift) != 0) mods |= 4;
        if ((mk & Keys.LWin) != 0 || (mk & Keys.RWin) != 0) mods |= 8;

        uint vk = (uint)key;
        if (vk != 0)
        {
            var text = HotkeySpec.Format(mods, vk);
            if (HotkeySpec.TryParse(text, out _, out _))
            {
                Value = text;
                _before = text;
                _capturing = false;
                Invalidate();
                ValueChanged?.Invoke(this, EventArgs.Empty);
            }
        }
        e.Handled = true;
        e.SuppressKeyPress = true;
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        Draw.SetupGraphics(g);
        float s = DpiUtil.S(this);
        var p = ThemeManager.Current;
        g.Clear(BackColor);
        g.ScaleTransform(s, s);
        float w = Width / s, h = Height / s;
        if (_hover && !_capturing) Draw.Fill(g, ColorUtil.Mix(BackColor, Color.White, 0.04f), 0, 0, w, h, 12f);
        var border = _capturing ? p.Primary : (_hover ? p.Dim : p.PillBorder);
        Draw.Outline(g, border, 0.5f, 0.5f, w - 1f, h - 1f, 12f, _capturing ? 1.6f : 1f);

        bool has = !string.IsNullOrEmpty(Value);
        if (!has && !_capturing)
        {
            Draw.Text(g, "按下按键设置快捷键", 14, p.Dim, 16, (h - 15f) / 2f);
            return;
        }

        Draw.Text(g, "按下按键设置快捷键", 10.5f, p.Dim, 16, 9f);
        if (has)
        {
            float maxW = w - 32f - 64f;
            var shown = Value;
            // 过长时截断（组合键一般很短，这里只是兜底）
            if (shown.Length > 22) shown = shown[..22] + "…";
            if (string.IsNullOrEmpty(shown)) shown = "…";
            Draw.Text(g, shown, 15, p.Fg, 16, h - 28f);
        }

        if (has)
        {
            var rc = ConfirmRect(w, h);
            if (_hoverConfirm) Draw.Fill(g, p.Hover, rc.X, rc.Y, rc.Width, rc.Height, 9f);
            else Draw.Fill(g, p.Card2, rc.X, rc.Y, rc.Width, rc.Height, 9f);
            Draw.TextC(g, "确定", 12.5f, p.Fg, rc.X + rc.Width / 2f, rc.Y + rc.Height / 2f, rc.Width, rc.Height);
        }
    }
}

/// <summary>服务列表中的单项卡片（bg-content2 圆角条目）。</summary>
internal sealed class ServiceItemPanel : Panel
{
    private readonly string _name;
    private readonly string _desc;
    private readonly bool _clickable;
    private bool _hover;

    public ToggleSwitch Switch { get; }

    /// <summary>点击条目（开关以外区域）时触发，用于进入服务配置二级页。</summary>
    public event EventHandler? Activated;

    public ServiceItemPanel(string name, string desc, bool enabled, bool clickable = false)
    {
        _name = name;
        _desc = desc;
        _clickable = clickable;
        if (clickable) Cursor = Cursors.Hand;
        DoubleBuffered = true;
        SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint |
                 ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
        BackColor = ThemeManager.Current.Card1;
        Switch = new ToggleSwitch
        {
            Checked = enabled,
            BackColor = ThemeManager.Current.Card2,
            Size = new Size(44, 24),
        };
        Controls.Add(Switch);
        ApplyScale();
    }

    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
        ApplyScale();
    }

    protected override void OnDpiChangedAfterParent(EventArgs e)
    {
        base.OnDpiChangedAfterParent(e);
        ApplyScale();
    }

    private void ApplyScale()
    {
        float s = DpiUtil.S(this);
        int h = (int)Math.Round(64 * s);
        if (Height != h) Height = h;
        var sz = new Size((int)Math.Round(44 * s), (int)Math.Round(24 * s));
        if (Switch.Size != sz) Switch.Size = sz;
        LayoutSwitch();
    }

    protected override void OnResize(EventArgs e)
    {
        base.OnResize(e);
        LayoutSwitch();
    }

    protected override void OnMouseEnter(EventArgs e)
    {
        base.OnMouseEnter(e);
        if (!_clickable) return;
        _hover = true;
        Invalidate();
    }

    protected override void OnMouseLeave(EventArgs e)
    {
        base.OnMouseLeave(e);
        if (!_clickable) return;
        _hover = false;
        Invalidate();
    }

    protected override void OnMouseClick(MouseEventArgs e)
    {
        base.OnMouseClick(e);
        if (!_clickable || e.Button != MouseButtons.Left) return;
        // 开关是子控件，点击它不会进入这里，只切换开关本身
        Activated?.Invoke(this, EventArgs.Empty);
    }

    private void LayoutSwitch()
    {
        if (Switch == null) return;
        float s = DpiUtil.S(this);
        Switch.Location = new Point(Width - (int)Math.Round(18 * s) - Switch.Width,
            (Height - Switch.Height) / 2);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        Draw.SetupGraphics(g);
        float s = DpiUtil.S(this);
        var p = ThemeManager.Current;
        g.Clear(BackColor);
        if (Width <= 0 || Height <= 0) return;
        g.ScaleTransform(s, s);
        float w = Width / s, h = Height / s;
        Draw.Fill(g, _hover ? ColorUtil.Mix(p.Card2, p.Hover, 0.5f) : p.Card2, 0, 0, w, h, 12f);
        Draw.ServiceBadge(g, _name, 30f, h / 2f, 28f);
        Draw.Text(g, _name, 15, p.Fg, 54, h / 2f - 18);
        Draw.Text(g, _desc, 12, p.Dim, 54, h / 2f + 3);
        if (_clickable)
        {
            // 右箭头提示可进入配置页（位于开关左侧）
            float cx = Switch.Left / s - 14f;
            Draw.Line(g, p.Dim, 1.6f, cx - 2.2f, h / 2f - 5f, cx + 2.4f, h / 2f, cx - 2.2f, h / 2f + 5f);
        }
    }
}

/// <summary>服务管理列表条目：名称 / 说明 + 右侧添加或移除按钮；可选点击整行进入配置。</summary>
internal sealed class ServiceManagePanel : Panel
{
    private readonly string _name;
    private readonly string _desc;
    private readonly bool _clickable;
    private bool _hover;

    public PillButton ActionButton { get; }

    /// <summary>点击条目（按钮以外区域）时触发。</summary>
    public event EventHandler? Activated;
    /// <summary>点击右侧添加 / 移除按钮时触发。</summary>
    public event EventHandler? ActionClicked;

    public ServiceManagePanel(string name, string desc, string actionText, PillButton.Kind actionKind, bool clickable = false)
    {
        _name = name;
        _desc = desc;
        _clickable = clickable;
        if (clickable) Cursor = Cursors.Hand;
        DoubleBuffered = true;
        SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint |
                 ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
        BackColor = ThemeManager.Current.Card1;
        ActionButton = new PillButton
        {
            Text = actionText,
            Variant = actionKind,
            FontPx = 13f,
            BackColor = ThemeManager.Current.Card2,
            Size = new Size(72, 32),
        };
        ActionButton.Click += (_, _) => ActionClicked?.Invoke(this, EventArgs.Empty);
        Controls.Add(ActionButton);
        ApplyScale();
    }

    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
        ApplyScale();
    }

    protected override void OnDpiChangedAfterParent(EventArgs e)
    {
        base.OnDpiChangedAfterParent(e);
        ApplyScale();
    }

    private void ApplyScale()
    {
        float s = DpiUtil.S(this);
        int h = (int)Math.Round(64 * s);
        if (Height != h) Height = h;
        var sz = new Size((int)Math.Round(72 * s), (int)Math.Round(32 * s));
        if (ActionButton.Size != sz) ActionButton.Size = sz;
        LayoutAction();
    }

    protected override void OnResize(EventArgs e)
    {
        base.OnResize(e);
        LayoutAction();
    }

    private void LayoutAction()
    {
        if (ActionButton == null) return;
        float s = DpiUtil.S(this);
        ActionButton.Location = new Point(Width - (int)Math.Round(14 * s) - ActionButton.Width,
            (Height - ActionButton.Height) / 2);
    }

    protected override void OnMouseEnter(EventArgs e)
    {
        base.OnMouseEnter(e);
        if (!_clickable) return;
        _hover = true;
        Invalidate();
    }

    protected override void OnMouseLeave(EventArgs e)
    {
        base.OnMouseLeave(e);
        if (!_clickable) return;
        _hover = false;
        Invalidate();
    }

    protected override void OnMouseClick(MouseEventArgs e)
    {
        base.OnMouseClick(e);
        if (!_clickable || e.Button != MouseButtons.Left) return;
        // 按钮是子控件，点击它不会进入这里
        Activated?.Invoke(this, EventArgs.Empty);
    }

    private static string Fit(Graphics g, string s, float px, float maxW)
    {
        if (string.IsNullOrEmpty(s) || maxW <= 0) return s ?? "";
        if (Draw.Measure(g, s, px).Width <= maxW) return s;
        for (int n = s.Length - 1; n > 0; n--)
        {
            var t = s[..n] + "…";
            if (Draw.Measure(g, t, px).Width <= maxW) return t;
        }
        return "…";
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        Draw.SetupGraphics(g);
        float s = DpiUtil.S(this);
        var p = ThemeManager.Current;
        g.Clear(BackColor);
        if (Width <= 0 || Height <= 0) return;
        g.ScaleTransform(s, s);
        float w = Width / s, h = Height / s;
        Draw.Fill(g, _hover ? ColorUtil.Mix(p.Card2, p.Hover, 0.5f) : p.Card2, 0, 0, w, h, 12f);
        Draw.ServiceBadge(g, _name, 30f, h / 2f, 28f);
        float textMax = Math.Max(40f, ActionButton.Left / s - 54f - 12f);
        Draw.Text(g, Fit(g, _name, 15, textMax), 15, p.Fg, 54, h / 2f - 18);
        Draw.Text(g, Fit(g, _desc, 12, textMax), 12, p.Dim, 54, h / 2f + 3);
        if (_clickable)
        {
            float cx = ActionButton.Left / s - 14f;
            Draw.Line(g, p.Dim, 1.6f, cx - 2.2f, h / 2f - 5f, cx + 2.4f, h / 2f, cx - 2.2f, h / 2f + 5f);
        }
    }
}

/// <summary>关于页：居中 Logo + 标题 + 版本 + 信息。</summary>
internal sealed class AboutView : Control
{
    private readonly Image? _logo;
    private readonly string _version;
    private readonly string _desc;
    private readonly string _license;
    private readonly string[] _paths;

    public AboutView(Image? logo, string version, string desc, string license, string[] paths)
    {
        _logo = logo;
        _version = version;
        _desc = desc;
        _license = license;
        _paths = paths;
        DoubleBuffered = true;
        SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint |
                 ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
        BackColor = ThemeManager.Current.Bg;
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        Draw.SetupGraphics(g);
        float s = DpiUtil.S(this);
        var p = ThemeManager.Current;
        g.Clear(BackColor);
        g.ScaleTransform(s, s);
        float w = Width / s, h = Height / s;
        float cx = w / 2f;

        // Logo
        float logoSize = 88f;
        float ly = 26f;
        if (_logo != null)
        {
            using var path = Draw.RoundRect(cx - logoSize / 2, ly, logoSize, logoSize, 20f);
            var state = g.Save();
            g.SetClip(path);
            g.DrawImage(_logo, cx - logoSize / 2, ly, logoSize, logoSize);
            g.Restore(state);
        }
        else
        {
            Draw.Fill(g, p.Primary, cx - logoSize / 2, ly, logoSize, logoSize, 20f);
            Draw.TextC(g, "文", 46, p.PrimaryFg, cx, ly + logoSize / 2, logoSize, logoSize, true);
        }

        Draw.TextC(g, "MeteorFlash", 24, p.Fg, cx, ly + logoSize + 26, 320, 32, true, Draw.LatinFont);
        Draw.TextC(g, _version, 12, p.Dim, cx, ly + logoSize + 54, 200, 18);

        using (var pen = new Pen(p.Border, 1))
            g.DrawLine(pen, cx - 160, ly + logoSize + 74, cx + 160, ly + logoSize + 74);

        float y = ly + logoSize + 92;
        Draw.TextC(g, _desc, 13, p.Dim, cx, y, w - 60, 20);
        y += 24;
        Draw.TextC(g, _license, 12, p.Dim, cx, y, w - 60, 18);
        y += 30;
        using (var pen = new Pen(p.Border, 1))
            g.DrawLine(pen, cx - 160, y - 8, cx + 160, y - 8);
        y += 10;
        foreach (var line in _paths)
        {
            Draw.TextC(g, line, 11.5f, p.Dim, cx, y, w - 60, 18);
            y += 22;
        }
    }
}

/// <summary>侧栏导航图标（pot 风格线性/面性小图标）。</summary>
internal static class NavIcons
{
    public static void Paint(Graphics g, int index, float cx, float cy, float size, Color c)
    {
        float u = size / 24f;
        float x = cx - size / 2f, y = cy - size / 2f;
        using var pen = new Pen(c, 1.7f * u) { StartCap = LineCap.Round, EndCap = LineCap.Round, LineJoin = LineJoin.Round };
        using var b = new SolidBrush(c);
        switch (index)
        {
            case 0: // 常规：2x2 方块
                {
                    float sq = 8f * u, gap = 3.5f * u;
                    using var p1 = Draw.RoundRect(x + 2 * u, y + 2 * u, sq, sq, 2.2f * u);
                    using var p2 = Draw.RoundRect(x + 2 * u + sq + gap, y + 2 * u, sq, sq, 2.2f * u);
                    using var p3 = Draw.RoundRect(x + 2 * u, y + 2 * u + sq + gap, sq, sq, 2.2f * u);
                    using var p4 = Draw.RoundRect(x + 2 * u + sq + gap, y + 2 * u + sq + gap, sq, sq, 2.2f * u);
                    g.FillPath(b, p1); g.FillPath(b, p2); g.FillPath(b, p3); g.FillPath(b, p4);
                    break;
                }
            case 1: // 服务：地球
                g.DrawEllipse(pen, x + 2 * u, y + 2 * u, 20 * u, 20 * u);
                g.DrawEllipse(pen, x + 8.5f * u, y + 2 * u, 7 * u, 20 * u);
                g.DrawLine(pen, x + 2 * u, y + 12 * u, x + 22 * u, y + 12 * u);
                break;
            case 2: // 划词助手：光标箭头
                {
                    var pts = new[]
                    {
                        new PointF(x + 6 * u, y + 3 * u), new PointF(x + 6 * u, y + 18.5f * u),
                        new PointF(x + 10f * u, y + 14.6f * u), new PointF(x + 12.8f * u, y + 21 * u),
                        new PointF(x + 15.4f * u, y + 19.8f * u), new PointF(x + 12.6f * u, y + 13.6f * u),
                        new PointF(x + 18 * u, y + 13.4f * u),
                    };
                    g.FillPolygon(b, pts);
                    break;
                }
            case 3: // 离线翻译：下载箭头 + 托盘
                Draw.Line(g, c, 1.8f * u, cx, y + 3 * u, cx, y + 14 * u);
                Draw.Line(g, c, 1.8f * u, cx - 4.5f * u, y + 9.5f * u, cx, y + 14 * u, cx + 4.5f * u, y + 9.5f * u);
                Draw.Line(g, c, 1.8f * u, x + 4 * u, y + 18.5f * u, x + 20 * u, y + 18.5f * u);
                break;
            case 4: // 热键：键盘
                using (var path = Draw.RoundRect(x + 2 * u, y + 5 * u, 20 * u, 14 * u, 3f * u))
                    g.DrawPath(pen, path);
                for (int r = 0; r < 2; r++)
                    for (int k = 0; k < 4; k++)
                        g.FillEllipse(b, x + (5.6f + k * 3.8f) * u, y + (9f + r * 4.6f) * u, 1.9f * u, 1.9f * u);
                break;
            default: // 关于：i 圆
                g.DrawEllipse(pen, x + 2 * u, y + 2 * u, 20 * u, 20 * u);
                g.FillEllipse(b, cx - 1.4f * u, y + 6.2f * u, 2.8f * u, 2.8f * u);
                g.DrawLine(pen, cx, y + 11f * u, cx, y + 17 * u);
                break;
        }
    }
}

/// <summary>pot / NextUI 风格滑块（圆角轨道 + 圆形滑块 + 右侧百分比文字），仅支持水平拖动。</summary>
internal sealed class SliderField : Control
{
    private int _min = 30, _max = 100, _val = 100, _step = 1;
    private bool _drag, _hover;

    public event EventHandler? ValueChanged;

    public int Minimum
    {
        get => _min;
        set { _min = value; if (_val < _min) Value = _min; Invalidate(); }
    }

    public int Maximum
    {
        get => _max;
        set { _max = Math.Max(value, _min + 1); if (_val > _max) Value = _max; Invalidate(); }
    }

    /// <summary>调节步长（如 5 表示只取 30/35/…/100）。</summary>
    public int Step
    {
        get => _step;
        set
        {
            _step = Math.Max(1, value);
            Value = Snap(_val);
        }
    }

    public int Value
    {
        get => _val;
        set
        {
            int v = Snap(value);
            if (v == _val) return;
            _val = v;
            Invalidate();
            ValueChanged?.Invoke(this, EventArgs.Empty);
        }
    }

    private int Snap(int v)
    {
        v = Math.Clamp(v, _min, _max);
        if (_step <= 1) return v;
        int offset = (int)Math.Round((v - _min) / (double)_step, MidpointRounding.AwayFromZero);
        int snapped = _min + offset * _step;
        if (snapped > _max) snapped = _min + ((_max - _min) / _step) * _step;
        return Math.Clamp(snapped, _min, _max);
    }

    public SliderField()
    {
        DoubleBuffered = true;
        SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint |
                 ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw |
                 ControlStyles.Selectable, true);
        TabStop = true;
        Cursor = Cursors.Hand;
        BackColor = ThemeManager.Current.Card1;
        Size = new Size(260, 42);
    }

    private const float TrackH = 6f;
    private const float KnobR = 8f;
    private const float LabelW = 48f;

    /// <summary>轨道区域（逻辑像素）：右侧预留百分比文字宽度。</summary>
    private float TrackWidth(float w) => Math.Max(KnobR * 2f, w - LabelW - KnobR);

    private float ValueToX(float w)
    {
        float t = (float)(_val - _min) / Math.Max(1, _max - _min);
        return KnobR + t * (TrackWidth(w) - KnobR * 2f);
    }

    private void SetFromX(float x, float w)
    {
        float track = TrackWidth(w);
        float t = Math.Clamp((x - KnobR) / Math.Max(1f, track - KnobR * 2f), 0f, 1f);
        Value = (int)Math.Round(_min + t * (_max - _min));
    }

    protected override void OnMouseEnter(EventArgs e) { base.OnMouseEnter(e); _hover = true; Invalidate(); }
    protected override void OnMouseLeave(EventArgs e) { base.OnMouseLeave(e); _hover = false; Invalidate(); }
    protected override void OnMouseDown(MouseEventArgs e)
    {
        base.OnMouseDown(e);
        if (e.Button != MouseButtons.Left) return;
        Focus();
        _drag = true;
        Capture = true;
        float s = DpiUtil.S(this);
        SetFromX(e.X / s, Width / s);
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        if (!_drag) return;
        float s = DpiUtil.S(this);
        SetFromX(e.X / s, Width / s);
    }

    protected override void OnMouseUp(MouseEventArgs e)
    {
        base.OnMouseUp(e);
        if (!_drag) return;
        _drag = false;
        Capture = false;
        Invalidate();
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        int page = Math.Max(10, _step);
        switch (e.KeyCode)
        {
            case Keys.Left or Keys.Down: Value -= _step; e.Handled = true; break;
            case Keys.Right or Keys.Up: Value += _step; e.Handled = true; break;
            case Keys.PageDown: Value -= page; e.Handled = true; break;
            case Keys.PageUp: Value += page; e.Handled = true; break;
            case Keys.Home: Value = _min; e.Handled = true; break;
            case Keys.End: Value = _max; e.Handled = true; break;
            default: base.OnKeyDown(e); break;
        }
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        Draw.SetupGraphics(g);
        float s = DpiUtil.S(this);
        var p = ThemeManager.Current;
        g.Clear(BackColor);
        g.ScaleTransform(s, s);
        float w = Width / s, h = Height / s;
        float track = TrackWidth(w);
        float cy = h / 2f;
        float x = ValueToX(w);

        Draw.Fill(g, p.PillBorder, 0, cy - TrackH / 2f, track, TrackH, TrackH / 2f);
        if (x > 0)
            Draw.Fill(g, _drag || _hover ? ColorUtil.Mix(p.Primary, Color.White, 0.12f) : p.Primary,
                0, cy - TrackH / 2f, Math.Max(TrackH, x), TrackH, TrackH / 2f);

        // 滑块
        using (var b = new SolidBrush(Color.FromArgb(255, 250, 250, 250)))
            g.FillEllipse(b, x - KnobR, cy - KnobR, KnobR * 2f, KnobR * 2f);
        Draw.Outline(g, p.Primary, x - KnobR, cy - KnobR, KnobR * 2f, KnobR * 2f, KnobR, 2f);

        // 百分比数值
        Draw.TextC(g, _val + "%", 13f, _hover || _drag ? p.Fg : p.Dim,
            w - LabelW / 2f, cy, LabelW, h);
    }
}
