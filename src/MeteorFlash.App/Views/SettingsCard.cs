using System.Drawing.Drawing2D;
using System.Windows.Forms;
using MeteorFlash.App.Theme;

namespace MeteorFlash.App.Views;

/// <summary>pot 风格设置卡片：左侧标题/说明，右侧控件；自动按说明换行测量高度。</summary>
internal sealed class SettingsCard : Panel
{
    private sealed class Row
    {
        public string Title = "";
        public string? Desc;
        public Control? Control;
        public Control? Free;
        public int Top;
        public int Height;
        public List<string> Lines = new();
        public bool IsFree => Free != null;
    }

    private readonly List<Row> _rows = new();
    private bool _relayouting;

    public SettingsCard()
    {
        DoubleBuffered = true;
        SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint |
                 ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
        BackColor = ThemeManager.Current.Bg;
    }

    public void AddRow(string title, string? desc, Control? control)
    {
        var row = new Row { Title = title, Desc = string.IsNullOrWhiteSpace(desc) ? null : desc, Control = control };
        if (control != null)
        {
            control.BackColor = ThemeManager.Current.Card1;
            Controls.Add(control);
        }
        _rows.Add(row);
        Relayout();
    }

    /// <summary>整行自由控件（例如状态文字、列表容器），在卡片内左右留白铺满。</summary>
    public void AddFree(Control control, int gapTop = 0, int gapBottom = 0)
    {
        control.BackColor = ThemeManager.Current.Card1;
        Controls.Add(control);
        var row = new Row { Free = control };
        if (gapTop > 0 || gapBottom > 0)
        {
            // 用上/下间距占位：挂在 Row 上（Row.Height 已包含它们）
            _freeGaps[row] = (gapTop, gapBottom);
        }
        _rows.Add(row);
        Relayout();
    }

    private readonly Dictionary<Row, (int Top, int Bottom)> _freeGaps = new();

    public bool EmptyRows => _rows.Count == 0;

    public void Relayout()
    {
        if (_relayouting) return;
        if (Width <= 0)
        {
            Height = 0;
            return;
        }
        _relayouting = true;
        try
        {
            float s = DpiUtil.S(this);
            int padX = (int)Math.Round(22 * s);
            int padTop = (int)Math.Round(10 * s);
            int padBottom = (int)Math.Round(12 * s);
            int minRow = (int)Math.Round(58 * s);
            int labelGap = (int)Math.Round(22 * s);
            int lineH = 18;
            int y = padTop;
            List<string>[] computed = new List<string>[_rows.Count];

            using (var g = CreateGraphics())
            {
                for (int i = 0; i < _rows.Count; i++)
                {
                    var row = _rows[i];
                    if (row.IsFree)
                    {
                        _freeGaps.TryGetValue(row, out var gaps);
                        y += (int)Math.Round(gaps.Top * s);
                        row.Top = y;
                        row.Height = Math.Max(0, row.Free!.Height);
                        row.Free.SetBounds(padX, y, Math.Max(10, Width - padX * 2), row.Height);
                        y += row.Height + (int)Math.Round(gaps.Bottom * s);
                        continue;
                    }

                    int ctrlW = row.Control?.Width ?? 0;
                    int labelW = Math.Max((int)Math.Round(90 * s), Width - padX * 2 - (ctrlW > 0 ? ctrlW + labelGap : 0));
                    var lines = row.Desc != null
                        ? Draw.WrapLines(g, row.Desc, 12.5f, labelW / s)
                        : new List<string>();
                    computed[i] = lines;

                    int contentLogical = 21 + (lines.Count > 0 ? 5 + lines.Count * lineH : 0);
                    int rowLogical = Math.Max(58, contentLogical + 24);
                    if (row.Control != null)
                        rowLogical = Math.Max(rowLogical, (int)Math.Ceiling(row.Control.Height / s) + 20);
                    row.Top = y;
                    row.Height = (int)Math.Round(rowLogical * s);

                    if (row.Control != null)
                    {
                        int cx = Width - padX - row.Control.Width;
                        int cy = row.Top + (row.Height - row.Control.Height) / 2;
                        row.Control.Location = new Point(cx, cy);
                    }
                    y += row.Height;
                }
            }

            for (int i = 0; i < _rows.Count; i++)
                if (computed[i] != null) _rows[i].Lines = computed[i];

            Height = y + padBottom;
            Invalidate();
        }
        finally
        {
            _relayouting = false;
        }
    }

    protected override void OnResize(EventArgs e)
    {
        base.OnResize(e);
        Relayout();
    }

    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
        Relayout();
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
        Draw.Fill(g, p.Card1, 0, 0, w, h, 14f);

        int padX = 22;
        for (int i = 0; i < _rows.Count; i++)
        {
            var row = _rows[i];
            if (row.IsFree) continue;
            int lines = row.Lines.Count;
            float contentH = 21 + (lines > 0 ? 5 + lines * 18 : 0);
            float y = row.Top / s + (row.Height / s - contentH) / 2f;
            Draw.Text(g, row.Title, 15, p.Fg, padX, y + 1, false);
            for (int k = 0; k < lines; k++)
                Draw.Text(g, row.Lines[k], 12.5f, p.Dim, padX, y + 27 + k * 18);
        }
    }
}

/// <summary>页面滚动容器：自绘细滚动条，滚轮按 72 逻辑像素/格滚动。</summary>
internal sealed class ScrollHost : Panel
{
    private int _contentHeight;
    private int _offset;

    public int ContentHeight
    {
        get => _contentHeight;
        set { _contentHeight = Math.Max(0, value); Invalidate(); }
    }

    public int Offset
    {
        get => _offset;
        set
        {
            int v = Math.Max(0, Math.Min(value, MaxOffset));
            if (_offset == v) return;
            _offset = v;
            Invalidate();
        }
    }

    public int MaxOffset => Math.Max(0, _contentHeight - ClientSize.Height);

    /// <summary>滚轮回调（已换算为滚动后的偏移量，单位物理像素）。</summary>
    public event Action<int>? OffsetChanged;

    public ScrollHost()
    {
        DoubleBuffered = true;
        SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint |
                 ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
    }

    public void ScrollByWheel(int delta)
    {
        if (MaxOffset <= 0) return;
        float s = DpiUtil.S(this);
        int step = -(int)Math.Round(delta / 120f * 72f * s);
        if (step == 0) step = delta > 0 ? -1 : 1;
        int no = Math.Clamp(_offset + step, 0, MaxOffset);
        if (no == _offset) return;
        _offset = no;
        OffsetChanged?.Invoke(no);
        Invalidate();
    }

    protected override void OnMouseWheel(MouseEventArgs e)
    {
        base.OnMouseWheel(e);
        ScrollByWheel(e.Delta);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        base.OnPaint(e);
        if (_contentHeight <= ClientSize.Height) return;
        var g = e.Graphics;
        Draw.SetupGraphics(g);
        float s = DpiUtil.S(this);
        var p = ThemeManager.Current;
        int w = ClientSize.Width, h = ClientSize.Height;
        float trackW = 5f * s;
        float x = w - 9f * s;
        float top = 10f * s, bottom = h - 10f * s;
        float trackH = Math.Max(10f, bottom - top);
        Draw.Fill(g, ColorUtil.Mix(p.Bg, p.Dim, 0.22f), x, top, trackW, trackH, trackW / 2f);
        float thumbH = Math.Max(36f * s, trackH * h / _contentHeight);
        float max = Math.Max(1, _contentHeight - h);
        float ty = top + (trackH - thumbH) * Math.Min(1f, _offset / max);
        Draw.Fill(g, ColorUtil.Mix(p.Bg, p.Dim, 0.62f), x, ty, trackW, thumbH, trackW / 2f);
    }
}

/// <summary>服务列表卡片：卡片内纵向排列若干圆角服务条目。</summary>
internal sealed class ServiceListCard : Panel
{
    private readonly List<Control> _items = new();

    public ServiceListCard()
    {
        DoubleBuffered = true;
        SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint |
                 ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
        BackColor = ThemeManager.Current.Bg;
    }

    public void AddItem(Control item)
    {
        _items.Add(item);
        Controls.Add(item);
        Relayout();
    }

    public void Relayout()
    {
        float s = DpiUtil.S(this);
        int pad = (int)Math.Round(12 * s);
        int gap = (int)Math.Round(10 * s);
        int y = pad;
        int w = Math.Max(10, Width - pad * 2);
        foreach (var it in _items)
        {
            it.SetBounds(pad, y, w, it.Height);
            y += it.Height + gap;
        }
        if (_items.Count > 0) y -= gap;
        Height = y + pad;
        Invalidate();
    }

    protected override void OnResize(EventArgs e)
    {
        base.OnResize(e);
        Relayout();
    }

    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
        Relayout();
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
        Draw.Fill(g, p.Card1, 0, 0, Width / s, Height / s, 14f);
    }
}
