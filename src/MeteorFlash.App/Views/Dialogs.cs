using System.Runtime.InteropServices;
using System.Windows.Forms;
using MeteorFlash.App.Interop;
using MeteorFlash.App.Theme;
using MeteorFlash.Core;

namespace MeteorFlash.App.Views;

/// <summary>明暗主题的圆角确认对话框（用于移除服务等破坏性操作）。</summary>
internal sealed class ConfirmDialog : Form
{
    private readonly string _title;
    private readonly string _message;
    private readonly string _okText;
    private readonly bool _danger;
    private readonly List<string> _lines = new();
    private PillButton? _cancel;
    private PillButton? _ok;
    private bool _hoverClose;
    private bool _built;

    private const float W = 420f;
    private const float PadX = 24f;
    private float S => DeviceDpi <= 0 ? 1f : DeviceDpi / 96f;

    private ConfirmDialog(string title, string message, string okText, bool danger)
    {
        _title = title;
        _message = message;
        _okText = okText;
        _danger = danger;
        FormBorderStyle = FormBorderStyle.None;
        StartPosition = FormStartPosition.CenterParent;
        ShowInTaskbar = false;
        KeyPreview = true;
        DoubleBuffered = true;
        SetStyle(ControlStyles.OptimizedDoubleBuffer | ControlStyles.AllPaintingInWmPaint |
                 ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);
        BackColor = ThemeManager.Current.Bg;
        Text = title;
    }

    public static bool Show(IWin32Window? owner, string title, string message, string okText = "确定", bool danger = false)
    {
        using var dlg = new ConfirmDialog(title, message, okText, danger);
        return dlg.ShowDialog(owner) == DialogResult.OK;
    }

    protected override void OnLoad(EventArgs e)
    {
        base.OnLoad(e);
        if (_built) return;
        _built = true;
        float s = S;
        using (var g = CreateGraphics())
            _lines.AddRange(Draw.WrapLines(g, _message, 13f, W - PadX * 2));
        float bodyH = 56f + _lines.Count * 20f;
        float h = bodyH + 20f + 36f + 22f;
        ClientSize = new Size((int)Math.Round(W * s), (int)Math.Round(h * s));

        _cancel = new PillButton
        {
            Text = "取消",
            Variant = PillButton.Kind.Bordered,
            FontPx = 13.5f,
            BackColor = ThemeManager.Current.Bg,
            Size = new Size((int)Math.Round(84 * s), (int)Math.Round(36 * s)),
        };
        _cancel.Click += (_, _) => { DialogResult = DialogResult.Cancel; Close(); };
        _ok = new PillButton
        {
            Text = _okText,
            Variant = _danger ? PillButton.Kind.Danger : PillButton.Kind.Primary,
            FontPx = 13.5f,
            BackColor = ThemeManager.Current.Bg,
            Size = new Size((int)Math.Round(88 * s), (int)Math.Round(36 * s)),
        };
        _ok.Click += (_, _) => { DialogResult = DialogResult.OK; Close(); };
        Controls.Add(_cancel);
        Controls.Add(_ok);
        int okX = (int)Math.Round(W * s) - (int)Math.Round(PadX * s) - _ok.Width;
        _ok.Location = new Point(okX, (int)Math.Round((h - 22f - 36f) * s));
        _cancel.Location = new Point(okX - (int)Math.Round(10 * s) - _cancel.Width, _ok.Top);
    }

    protected override void OnResize(EventArgs e)
    {
        base.OnResize(e);
        ApplyRegion();
    }

    private void ApplyRegion()
    {
        if (!IsHandleCreated || Width <= 0) return;
        try
        {
            int pref = NativeMethods.DWMWCP_ROUND;
            NativeMethods.DwmSetWindowAttribute(Handle, NativeMethods.DWMWA_WINDOW_CORNER_PREFERENCE, ref pref, sizeof(int));
            float r = 12 * S;
            var rgn = NativeMethods.CreateRoundRectRgn(0, 0, Width + 1, Height + 1, (int)(r * 2), (int)(r * 2));
            if (rgn != IntPtr.Zero) NativeMethods.SetWindowRgn(Handle, rgn, true);
        }
        catch { }
    }

    private bool IsCloseHit(float lx, float ly) => lx >= W - 40f && lx <= W - 12f && ly >= 10f && ly <= 38f;

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        float s = S;
        bool hit = IsCloseHit(e.X / s, e.Y / s);
        if (hit != _hoverClose) { _hoverClose = hit; Invalidate(); }
        Cursor = hit ? Cursors.Hand : Cursors.Default;
    }

    protected override void OnMouseLeave(EventArgs e)
    {
        base.OnMouseLeave(e);
        if (_hoverClose) { _hoverClose = false; Invalidate(); }
    }

    protected override void OnMouseDown(MouseEventArgs e)
    {
        base.OnMouseDown(e);
        if (e.Button != MouseButtons.Left) return;
        float s = S;
        if (IsCloseHit(e.X / s, e.Y / s))
        {
            DialogResult = DialogResult.Cancel;
            Close();
        }
        else
        {
            ReleaseCapture();
            SendMessage(Handle, 0xA1, (IntPtr)2, IntPtr.Zero);
        }
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        if (e.KeyCode == Keys.Escape)
        {
            DialogResult = DialogResult.Cancel;
            Close();
            e.Handled = true;
            return;
        }
        base.OnKeyDown(e);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        Draw.SetupGraphics(g);
        float s = S;
        var p = ThemeManager.Current;
        g.Clear(p.Bg);
        g.ScaleTransform(s, s);
        float w = ClientSize.Width / s;
        Draw.Text(g, _title, 16f, p.Fg, PadX, 20f, true);
        for (int i = 0; i < _lines.Count; i++)
            Draw.Text(g, _lines[i], 13f, p.Dim, PadX, 56f + i * 20f);
        Draw.CloseBtn(g, p.Bg, p.Muted, w - 26f, 24f, _hoverClose);
    }

    [DllImport("user32.dll")]
    private static extern bool ReleaseCapture();

    [DllImport("user32.dll")]
    private static extern IntPtr SendMessage(IntPtr hWnd, int msg, IntPtr wParam, IntPtr lParam);
}

/// <summary>添加自定义服务对话框：名称 / BaseUrl / API Key / 模型，校验通过后返回新的 ServiceConfig。</summary>
internal sealed class CustomServiceDialog : Form
{
    private readonly HashSet<string> _existingNames;
    private readonly InputField _name;
    private readonly InputField _baseUrl;
    private readonly InputField _apiKey;
    private readonly InputField _model;
    private readonly Label _error;
    private readonly SettingsCard _card;
    private PillButton? _cancel;
    private PillButton? _ok;
    private bool _hoverClose;
    private bool _built;

    public ServiceConfig? Result { get; private set; }

    private const float W = 620f;
    private const float PadX = 24f;
    private const float CardTop = 70f;
    private float S => DeviceDpi <= 0 ? 1f : DeviceDpi / 96f;

    public CustomServiceDialog(IEnumerable<string> existingNames)
    {
        _existingNames = new HashSet<string>(existingNames ?? Array.Empty<string>(), StringComparer.OrdinalIgnoreCase);
        FormBorderStyle = FormBorderStyle.None;
        StartPosition = FormStartPosition.CenterParent;
        ShowInTaskbar = false;
        KeyPreview = true;
        DoubleBuffered = true;
        SetStyle(ControlStyles.OptimizedDoubleBuffer | ControlStyles.AllPaintingInWmPaint |
                 ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);
        BackColor = ThemeManager.Current.Bg;
        Text = "添加自定义服务";

        var p = ThemeManager.Current;
        _card = new SettingsCard { BackColor = p.Bg };
        _name = MakeInput("", 40);
        _baseUrl = MakeInput("", 300);
        _apiKey = MakeInput("", 300, password: true);
        _model = MakeInput("gpt-4o-mini", 80);
        _error = new Label
        {
            AutoSize = false,
            BackColor = p.Bg,
            ForeColor = p.Error,
            Font = new Font(Draw.UiFont, 9.5f),
            UseMnemonic = false,
            Text = "",
        };
        foreach (var f in new[] { _name, _baseUrl, _apiKey, _model })
            f.Submitted += (_, _) => TryAccept();
    }

    private InputField MakeInput(string text, int maxLength, bool password = false)
    {
        return new InputField(text, password)
        {
            Width = (int)Math.Round(300 * S),
            Height = (int)Math.Round(42 * S),
            MaxLength = maxLength,
            BackColor = ThemeManager.Current.Card1,
        };
    }

    protected override void OnLoad(EventArgs e)
    {
        base.OnLoad(e);
        if (_built) return;
        _built = true;
        float s = S;
        foreach (var f in new[] { _name, _baseUrl, _apiKey, _model })
        {
            f.Width = (int)Math.Round(300 * s);
            f.Height = (int)Math.Round(42 * s);
        }
        float cardW = W - PadX * 2f;
        _card.Width = (int)Math.Round(cardW * s);
        _card.Left = (int)Math.Round(PadX * s);
        _card.Top = (int)Math.Round(CardTop * s);
        _card.AddRow("显示名称", "在服务列表中显示的名称。", _name);
        _card.AddRow("接口地址（BaseUrl）", "如 https://api.deepseek.com/v1，会自动补全 /chat/completions。", _baseUrl);
        _card.AddRow("API Key", "可选（Ollama 本地接口可留空），DPAPI 加密保存。", _apiKey);
        _card.AddRow("模型", "如 deepseek-chat、gpt-4o-mini。", _model);
        int cardH = _card.Height;
        _error.Bounds = new Rectangle(_card.Left + (int)Math.Round(4 * s), _card.Bottom + (int)Math.Round(6 * s),
            _card.Width - (int)Math.Round(8 * s), (int)Math.Round(22 * s));

        float buttonsTop = CardTop + cardH / s + 6f + 22f + 16f;
        float h = buttonsTop + 36f + 22f;
        ClientSize = new Size((int)Math.Round(W * s), (int)Math.Round(h * s));

        _cancel = new PillButton
        {
            Text = "取消",
            Variant = PillButton.Kind.Bordered,
            FontPx = 13.5f,
            BackColor = ThemeManager.Current.Bg,
            Size = new Size((int)Math.Round(84 * s), (int)Math.Round(36 * s)),
        };
        _cancel.Click += (_, _) => { DialogResult = DialogResult.Cancel; Close(); };
        _ok = new PillButton
        {
            Text = "添加",
            Variant = PillButton.Kind.Primary,
            FontPx = 13.5f,
            BackColor = ThemeManager.Current.Bg,
            Size = new Size((int)Math.Round(92 * s), (int)Math.Round(36 * s)),
        };
        _ok.Click += (_, _) => TryAccept();
        Controls.Add(_card);
        Controls.Add(_error);
        Controls.Add(_cancel);
        Controls.Add(_ok);
        _ok.Location = new Point((int)Math.Round(W * s) - (int)Math.Round(PadX * s) - _ok.Width,
            (int)Math.Round(buttonsTop * s));
        _cancel.Location = new Point(_ok.Left - (int)Math.Round(10 * s) - _cancel.Width, _ok.Top);
    }

    protected override void OnShown(EventArgs e)
    {
        base.OnShown(e);
        Activate();
        _name.Inner.Focus();
    }

    protected override void OnResize(EventArgs e)
    {
        base.OnResize(e);
        ApplyRegion();
    }

    private void ApplyRegion()
    {
        if (!IsHandleCreated || Width <= 0) return;
        try
        {
            int pref = NativeMethods.DWMWCP_ROUND;
            NativeMethods.DwmSetWindowAttribute(Handle, NativeMethods.DWMWA_WINDOW_CORNER_PREFERENCE, ref pref, sizeof(int));
            float r = 12 * S;
            var rgn = NativeMethods.CreateRoundRectRgn(0, 0, Width + 1, Height + 1, (int)(r * 2), (int)(r * 2));
            if (rgn != IntPtr.Zero) NativeMethods.SetWindowRgn(Handle, rgn, true);
        }
        catch { }
    }

    private void ShowError(string message, Control? focus = null)
    {
        _error.Text = message;
        if (focus != null)
        {
            if (focus is InputField f) f.Inner.Focus();
            else focus.Focus();
        }
    }

    private void TryAccept()
    {
        var name = _name.Text.Trim();
        if (name.Length == 0) { ShowError("请填写显示名称。", _name); return; }
        if (_existingNames.Contains(name)) { ShowError("已存在同名的自定义服务。", _name); return; }
        var url = _baseUrl.Text.Trim();
        if (!Uri.TryCreate(url, UriKind.Absolute, out var uri) ||
            (uri.Scheme != Uri.UriSchemeHttp && uri.Scheme != Uri.UriSchemeHttps))
        {
            ShowError("接口地址需为 http:// 或 https:// 开头的完整 URL。", _baseUrl);
            return;
        }
        var model = _model.Text.Trim();
        if (model.Length == 0) { ShowError("请填写模型名称。", _model); return; }

        Result = new ServiceConfig
        {
            Id = ServiceCatalog.NewCustomId(),
            IsCustom = true,
            Name = name,
            BaseUrl = url,
            ApiKey = _apiKey.Text.Trim(),
            Model = model,
            SystemPrompt = ServiceCatalog.DefaultOpenAiPrompt,
            Added = true,
            Enabled = true,
        };
        DialogResult = DialogResult.OK;
        Close();
    }

    private bool IsCloseHit(float lx, float ly) => lx >= W - 40f && lx <= W - 12f && ly >= 10f && ly <= 38f;

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        float s = S;
        bool hit = IsCloseHit(e.X / s, e.Y / s);
        if (hit != _hoverClose) { _hoverClose = hit; Invalidate(); }
        Cursor = hit ? Cursors.Hand : Cursors.Default;
    }

    protected override void OnMouseLeave(EventArgs e)
    {
        base.OnMouseLeave(e);
        if (_hoverClose) { _hoverClose = false; Invalidate(); }
    }

    protected override void OnMouseDown(MouseEventArgs e)
    {
        base.OnMouseDown(e);
        if (e.Button != MouseButtons.Left) return;
        float s = S;
        if (IsCloseHit(e.X / s, e.Y / s))
        {
            DialogResult = DialogResult.Cancel;
            Close();
        }
        else
        {
            ReleaseCapture();
            SendMessage(Handle, 0xA1, (IntPtr)2, IntPtr.Zero);
        }
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        if (e.KeyCode == Keys.Escape)
        {
            DialogResult = DialogResult.Cancel;
            Close();
            e.Handled = true;
            return;
        }
        base.OnKeyDown(e);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        Draw.SetupGraphics(g);
        float s = S;
        var p = ThemeManager.Current;
        g.Clear(p.Bg);
        g.ScaleTransform(s, s);
        float w = ClientSize.Width / s;
        Draw.Text(g, "添加自定义服务", 17f, p.Fg, PadX, 16f, true);
        Draw.Text(g, "OpenAI Chat Completions 兼容接口，保存后会加入服务列表。", 12f, p.Dim, PadX, 46f);
        Draw.CloseBtn(g, p.Bg, p.Muted, w - 26f, 24f, _hoverClose);
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            _card?.Dispose();
            _error?.Dispose();
        }
        base.Dispose(disposing);
    }

    [DllImport("user32.dll")]
    private static extern bool ReleaseCapture();

    [DllImport("user32.dll")]
    private static extern IntPtr SendMessage(IntPtr hWnd, int msg, IntPtr wParam, IntPtr lParam);
}
