using System.Drawing.Drawing2D;
using System.Reflection;
using System.Windows.Forms;
using MeteorFlash.App.Interop;
using MeteorFlash.App.Services;
using MeteorFlash.App.Theme;
using MeteorFlash.Core;
using MeteorFlash.Core.Translation;

namespace MeteorFlash.App.Views;

/// <summary>设置窗：pot 风格左侧导航 + 右侧卡片式设置行。</summary>
public sealed class ConfigForm : Form
{
    private readonly IPanelHost _host;
    private readonly string[] _navKeys = { "general", "services", "selection", "offline", "hotkeys", "about" };
    private readonly string[] _navNames = { "常规设置", "服务设置", "划词助手", "离线翻译", "快捷键设置", "关于" };

    private const float SidebarW = 208f;
    private const float HeaderH = 48f;
    private const float NavTop = 108f;
    private const float NavItemH = 44f;
    private const float NavGap = 6f;
    private const float NavX = 12f;
    private const int BaseW = 880;
    private const int BaseH = 640;

    private string _page = "general";
    // 服务设置二级页：非空时显示该服务的凭据 / 额度配置页
    private string? _detailServiceId;
    // 服务管理二级页："builtin" 内置服务 / "custom" 自定义服务
    private string? _managerKind;
    private int _hoverNav = -1;
    private bool _hoverClose;
    private bool _layouting;
    private float _layoutDpi;
    private bool _downloading;

    private readonly ScrollHost _pageHost;
    private readonly PageWheelFilter _wheelFilter;
    private int _scrollOffset;
    private readonly System.Windows.Forms.Timer _saveTimer;
    private bool _dirty;
    private readonly List<Control> _cards = new();
    private AboutView? _about;
    private Image? _logo;

    // 直接编辑线上配置：每次修改去抖后立即保存并应用
    private AppSettings _draft = new();
    private InputField? _excludeField, _idleField;
    private HotkeyField? _hotkeyField;
    private Label? _dictStatus;
    private PillButton? _downloadBtn;
    private CancellationTokenSource? _downloadCts;

    private float S => DeviceDpi <= 0 ? 1f : DeviceDpi / 96f;

    public ConfigForm(IPanelHost host)
    {
        _host = host;
        _logo = LoadLogo();
        FormBorderStyle = FormBorderStyle.None;
        StartPosition = FormStartPosition.CenterScreen;
        ShowInTaskbar = true;
        DoubleBuffered = true;
        SetStyle(ControlStyles.OptimizedDoubleBuffer | ControlStyles.AllPaintingInWmPaint |
                 ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);
        BackColor = ThemeManager.Current.Bg;
        Text = "MeteorFlash 设置";
        var appIcon = LoadAppIcon();
        if (appIcon != null) Icon = appIcon;
        MinimumSize = new Size((int)Math.Round(760 * S), (int)Math.Round(540 * S));
        ClientSize = new Size((int)Math.Round(BaseW * S), (int)Math.Round(BaseH * S));

        _pageHost = new ScrollHost
        {
            BackColor = ThemeManager.Current.Bg,
        };
        _wheelFilter = new PageWheelFilter(this);
        _pageHost.OffsetChanged += offset =>
        {
            _scrollOffset = offset;
            PositionCards();
            _pageHost.Invalidate();
        };
        _pageHost.Resize += (_, _) => LayoutPage();

        // 构造期先把控件建好再挂起布局，避免 Controls.Add 触发 OnLayout 时字段为空
        SuspendLayout();
        Controls.Add(_pageHost);
        ResumeLayout(false);

        CopyDraft();
        _saveTimer = new System.Windows.Forms.Timer { Interval = 350 };
        _saveTimer.Tick += (_, _) => { _saveTimer.Stop(); Flush(); };

        FormClosing += (_, e) =>
        {
            if (e.CloseReason == CloseReason.UserClosing)
            {
                e.Cancel = true;
                HideSettings();
            }
            else
            {
                Flush();
            }
        };
        DpiChanged += (_, _) =>
        {
            _layoutDpi = DeviceDpi;
            MinimumSize = new Size((int)Math.Round(760 * S), (int)Math.Round(540 * S));
            ApplyChrome();
            ShowPage(_page, _detailServiceId, _managerKind);
            LayoutChrome();
        };

        LayoutChrome();
        ShowPage(_page);
    }

    /// <summary>任务栏 / Alt+Tab 用的窗口图标：与托盘一致的 app.ico（避免显示 WinForms 默认图标）。</summary>
    private static Icon? LoadAppIcon()
    {
        try
        {
            var asm = typeof(ConfigForm).Assembly;
            var name = asm.GetManifestResourceNames().FirstOrDefault(n => n.EndsWith("app.ico", StringComparison.OrdinalIgnoreCase));
            if (name != null)
            {
                using var st = asm.GetManifestResourceStream(name);
                if (st != null) return new Icon(st);
            }
        }
        catch { }
        try { return Icon.ExtractAssociatedIcon(Environment.ProcessPath!); }
        catch { return null; }
    }

    private static Image? LoadLogo()
    {
        try
        {
            var asm = typeof(ConfigForm).Assembly;
            var name = asm.GetManifestResourceNames().FirstOrDefault(n => n.EndsWith("app.ico", StringComparison.OrdinalIgnoreCase));
            if (name != null)
            {
                using var st = asm.GetManifestResourceStream(name);
                if (st != null)
                {
                    using var icon = new Icon(st, new Size(256, 256));
                    return icon.ToBitmap();
                }
            }
        }
        catch { }
        try { return Icon.ExtractAssociatedIcon(Environment.ProcessPath!)?.ToBitmap(); }
        catch { return null; }
    }

    protected override void OnLoad(EventArgs e)
    {
        base.OnLoad(e);
        if (Math.Abs(_layoutDpi - DeviceDpi) > 0.5f)
        {
            _layoutDpi = DeviceDpi;
            float s = S;
            MinimumSize = new Size((int)Math.Round(760 * s), (int)Math.Round(540 * s));
            ClientSize = new Size((int)Math.Round(BaseW * s), (int)Math.Round(BaseH * s));
            ApplyChrome();
            ShowPage(_page, _detailServiceId, _managerKind);
            LayoutChrome();
        }
    }

    // ---------------- 草稿 ----------------

    /// <summary>直接复用线上配置对象（即时保存），无需副本与回滚。</summary>
    private void CopyDraft() => _draft = _host.Settings;

    /// <summary>标记有改动：350ms 去抖后落盘并应用到面板/托盘/热键等。</summary>
    private void MarkChanged()
    {
        _dirty = true;
        _saveTimer.Stop();
        _saveTimer.Start();
    }

    /// <summary>立即保存并应用挂起的改动。</summary>
    private void Flush()
    {
        _saveTimer.Stop();
        if (!_dirty) return;
        _dirty = false;
        try
        {
            _host.SaveSettings();
            _host.ApplySettingsChanges();
        }
        catch (Exception ex)
        {
            Log.Warn("应用设置失败: " + ex.Message);
        }
    }

    private void HideSettings()
    {
        Flush();
        Hide();
    }

    private void ApplyChrome()
    {
        var p = ThemeManager.Current;
        BackColor = p.Bg;
        _pageHost.BackColor = p.Bg;
        Opacity = Math.Clamp(_draft.SettingsOpacity, 30, 100) / 100.0;
        Invalidate();
    }

    // ---------------- 窗口与控件布局 ----------------

    private void LayoutChrome()
    {
        if (_layouting || _pageHost == null) return;
        if (ClientSize.Width <= 0 || ClientSize.Height <= 0) return;
        _layouting = true;
        try
        {
            float s = S;
            int sidebar = (int)Math.Round(SidebarW * s);
            int header = (int)Math.Round(HeaderH * s);
            _pageHost.Bounds = new Rectangle(sidebar, header,
                Math.Max(10, ClientSize.Width - sidebar),
                Math.Max(10, ClientSize.Height - header));
            LayoutPage();
        }
        finally
        {
            _layouting = false;
        }
    }

    private void LayoutPage()
    {
        if (_pageHost == null) return;
        float s = S;
        if (_about != null)
        {
            _scrollOffset = 0;
            _pageHost.ContentHeight = 0;
            _pageHost.Offset = 0;
            _about.Bounds = new Rectangle(0, 0, _pageHost.ClientSize.Width, Math.Max(10, _pageHost.ClientSize.Height));
            return;
        }
        int reserve = SystemInformation.VerticalScrollBarWidth + (int)Math.Round(4 * s);
        int vw = Math.Max(120, _pageHost.ClientSize.Width - reserve);
        int x = (int)Math.Round(24 * s);
        int w = Math.Max((int)Math.Round(240 * s), vw - x * 2);
        int y = (int)Math.Round(18 * s);
        int gap = (int)Math.Round(14 * s);
        foreach (var c in _cards)
        {
            if (c.IsDisposed) continue;
            if (c.Width != w) c.Width = w;
            c.Left = x;
            y += c.Height + gap;
        }
        int contentH = Math.Max(0, y - gap + (int)Math.Round(20 * s));
        _pageHost.ContentHeight = contentH;
        int max = Math.Max(0, contentH - _pageHost.ClientSize.Height);
        if (_scrollOffset > max) _scrollOffset = max;
        if (_scrollOffset < 0) _scrollOffset = 0;
        _pageHost.Offset = _scrollOffset;
        PositionCards();
        _pageHost.Invalidate();
    }

    private void PositionCards()
    {
        float s = S;
        int y = (int)Math.Round(18 * s) - _scrollOffset;
        int gap = (int)Math.Round(14 * s);
        foreach (var c in _cards)
        {
            if (c.IsDisposed) continue;
            c.Top = y;
            y += c.Height + gap;
        }
    }

    protected override void OnLayout(LayoutEventArgs levent)
    {
        base.OnLayout(levent);
        LayoutChrome();
    }

    protected override void OnResize(EventArgs e)
    {
        base.OnResize(e);
        ApplyRegion();
        LayoutChrome();
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        Draw.SetupGraphics(g);
        var p = ThemeManager.Current;
        float s = S;
        float w = ClientSize.Width / s, h = ClientSize.Height / s;
        g.Clear(p.Bg);
        g.ScaleTransform(s, s);

        // 侧栏
        Draw.Fill(g, p.Card1, 0, 0, SidebarW, h, 0);
        // Logo
        float logo = 64f;
        float lx = (SidebarW - logo) / 2f, ly = 22f;
        if (_logo != null)
        {
            using var path = Draw.RoundRect(lx, ly, logo, logo, 16f);
            var state = g.Save();
            g.SetClip(path);
            g.DrawImage(_logo, lx, ly, logo, logo);
            g.Restore(state);
        }
        else
        {
            Draw.Fill(g, p.Primary, lx, ly, logo, logo, 16f);
            Draw.TextC(g, "文", 32, p.PrimaryFg, lx + logo / 2f, ly + logo / 2f, logo, logo, true);
        }

        // 导航
        for (int i = 0; i < _navNames.Length; i++)
        {
            float ny = NavTop + i * (NavItemH + NavGap);
            bool cur = _navKeys[i] == _page;
            if (cur)
                Draw.Fill(g, p.Hover, NavX, ny, SidebarW - NavX * 2, NavItemH, 12f);
            else if (_hoverNav == i)
                Draw.Fill(g, ColorUtil.Mix(p.Card1, p.Hover, 0.55f), NavX, ny, SidebarW - NavX * 2, NavItemH, 12f);
            NavIcons.Paint(g, i, NavX + 26f, ny + NavItemH / 2f, 19f, cur ? p.Fg : p.Dim);
            Draw.Text(g, _navNames[i], 14.5f, cur ? p.Fg : p.Dim, NavX + 52f, ny + (NavItemH - 19f) / 2f, cur);
        }

        // 标题栏（二级配置页附带服务名 / 服务管理页附带分类）
        int idx = Array.IndexOf(_navKeys, _page);
        string title = idx >= 0 ? _navNames[idx] : "";
        if (idx >= 0 && _detailServiceId != null)
        {
            var detailCfg = _draft.Find(_detailServiceId);
            if (detailCfg?.IsCustom == true)
                title += " / 自定义服务 / " + ServiceCatalog.DisplayName(detailCfg);
            else
                title += " / " + (detailCfg != null ? ServiceCatalog.DisplayName(detailCfg) : ServiceCatalog.DisplayName(_detailServiceId));
        }
        else if (idx >= 0 && _managerKind != null)
        {
            title += " / 服务管理 / " + (_managerKind == "builtin" ? "内置服务" : "自定义服务");
        }
        Draw.Text(g, title, 17f, p.Fg, SidebarW + 24f, (HeaderH - 22f) / 2f, true);

        // 分隔线
        using (var pen = new Pen(p.Border, 1f))
            g.DrawLine(pen, SidebarW, HeaderH - 0.5f, w, HeaderH - 0.5f);

        // 右上角关闭按钮
        Draw.CloseBtn(g, p.Bg, p.Muted, w - 28f, 24f, _hoverClose);
    }

    // ---------------- 鼠标交互 ----------------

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

    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
        ApplyRegion();
        Application.AddMessageFilter(_wheelFilter);
    }

    protected override void OnHandleDestroyed(EventArgs e)
    {
        Application.RemoveMessageFilter(_wheelFilter);
        base.OnHandleDestroyed(e);
    }

    /// <summary>鼠标位于设置页内容区时把滚轮转到自绘滚动容器（焦点在输入框/热键框时同样生效）。</summary>
    private sealed class PageWheelFilter : IMessageFilter
    {
        private readonly ConfigForm _form;
        public PageWheelFilter(ConfigForm form) => _form = form;

        public bool PreFilterMessage(ref Message m)
        {
            if (m.Msg != 0x020A) return false; // WM_MOUSEWHEEL
            if (!_form.Visible || Form.ActiveForm != _form) return false;
            long lp = (long)m.LParam;
            int sx = unchecked((short)(lp & 0xFFFF));
            int sy = unchecked((short)((lp >> 16) & 0xFFFF));
            var pt = _form._pageHost.PointToClient(new Point(sx, sy));
            if (!_form._pageHost.ClientRectangle.Contains(pt)) return false;
            if (_form._pageHost.MaxOffset <= 0) return false;
            _form._pageHost.ScrollByWheel((short)((long)m.WParam >> 16));
            return true;
        }
    }

    private int NavIndexAt(float lx, float ly)
    {
        if (lx < NavX || lx > SidebarW - NavX || ly < NavTop) return -1;
        for (int i = 0; i < _navNames.Length; i++)
        {
            float ny = NavTop + i * (NavItemH + NavGap);
            if (ly >= ny && ly <= ny + NavItemH) return i;
        }
        return -1;
    }

    private bool IsCloseHit(float lx, float ly)
    {
        float w = ClientSize.Width / S;
        return lx >= w - 42f && lx <= w - 14f && ly >= 10f && ly <= 38f;
    }

    private bool IsDragAt(float lx, float ly, int nav)
    {
        if (lx < SidebarW && nav < 0) return true;
        float w = ClientSize.Width / S;
        return ly < HeaderH - 4f && lx >= SidebarW && lx < w - 48f;
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        float s = S;
        float lx = e.X / s, ly = e.Y / s;
        int i = NavIndexAt(lx, ly);
        bool hc = IsCloseHit(lx, ly);
        if (i != _hoverNav || hc != _hoverClose)
        {
            _hoverNav = i;
            _hoverClose = hc;
            Invalidate();
        }
        Cursor = (i >= 0 || hc) ? Cursors.Hand : (IsDragAt(lx, ly, i) ? Cursors.SizeAll : Cursors.Default);
    }

    protected override void OnMouseLeave(EventArgs e)
    {
        base.OnMouseLeave(e);
        if (_hoverNav != -1 || _hoverClose)
        {
            _hoverNav = -1;
            _hoverClose = false;
            Invalidate();
        }
        Cursor = Cursors.Default;
    }

    protected override void OnMouseDown(MouseEventArgs e)
    {
        base.OnMouseDown(e);
        if (e.Button != MouseButtons.Left) return;
        float s = S;
        float lx = e.X / s, ly = e.Y / s;
        if (IsCloseHit(lx, ly))
        {
            HideSettings();
            return;
        }
        int i = NavIndexAt(lx, ly);
        if (i >= 0)
        {
            // 服务设置二级页时点击「服务设置」返回列表
            if (_navKeys[i] != _page || (_navKeys[i] == "services" && (_detailServiceId != null || _managerKind != null)))
                ShowPage(_navKeys[i]);
            return;
        }
        if (IsDragAt(lx, ly, i))
        {
            ReleaseCapture();
            SendMessage(Handle, 0xA1, (IntPtr)2, IntPtr.Zero);
        }
    }

    [System.Runtime.InteropServices.DllImport("user32.dll")]
    private static extern bool ReleaseCapture();

    [System.Runtime.InteropServices.DllImport("user32.dll")]
    private static extern IntPtr SendMessage(IntPtr hWnd, int msg, IntPtr wParam, IntPtr lParam);

    // ---------------- 对外 ----------------

    public void ShowSettings()
    {
        Flush();
        CopyDraft();
        ThemeManager.Apply(_host.Settings.Theme);
        ApplyChrome();
        ShowPage(_page, _detailServiceId, _managerKind);
        Show();
        Activate();
        BringToFront();
    }

    internal void ShowPageInternal(string key) => ShowPage(key);

    internal void ShowServiceDetailForTest(string id) => ShowPage("services", id);

    internal void ShowServiceManagerForTest(string kind) => ShowPage("services", null, kind);

    internal void ScrollPageForTest(int notches) => _pageHost.ScrollByWheel(notches * 120);

    // ---------------- 页面构建 ----------------

    private void ShowPage(string key, string? detail = null, string? manager = null, bool keepScroll = false)
    {
        _page = key;
        _detailServiceId = key == "services" ? detail : null;
        _managerKind = key == "services" && detail == null ? manager : null;
        int kept = keepScroll ? _scrollOffset : 0;
        _pageHost.SuspendLayout();
        foreach (Control c in _pageHost.Controls.Cast<Control>().ToArray()) c.Dispose();
        _cards.Clear();
        _about = null;
        _excludeField = null;
        _idleField = null;
        _hotkeyField = null;
        _dictStatus = null;
        _downloadBtn = null;
        _scrollOffset = 0;
        _pageHost.Offset = 0;
        _pageHost.ContentHeight = 0;

        switch (key)
        {
            case "general": BuildGeneral(); break;
            case "services":
                if (_detailServiceId != null) BuildServiceDetail(_detailServiceId);
                else if (_managerKind == "builtin") BuildServiceManagerBuiltin();
                else if (_managerKind == "custom") BuildServiceManagerCustom();
                else BuildServices();
                break;
            case "selection": BuildSelection(); break;
            case "offline": BuildOffline(); break;
            case "hotkeys": BuildHotkeys(); break;
            case "about": BuildAbout(); break;
        }
        _pageHost.ResumeLayout(false);
        LayoutPage();
        if (keepScroll && kept > 0)
        {
            _scrollOffset = kept;
            LayoutPage();
        }
        Invalidate();
    }

    private T AddCard<T>(T card) where T : Control
    {
        card.BackColor = ThemeManager.Current.Bg;
        _cards.Add(card);
        _pageHost.Controls.Add(card);
        return card;
    }

    private SelectField MakeSelect(IEnumerable<SelectField.Option> items, string value, Action<string> onChanged)
    {
        var list = items.ToList();
        var f = new SelectField { Height = (int)Math.Round(42 * S) };
        f.SetItems(list, value);
        using (var g = CreateGraphics())
        {
            float max = 0;
            foreach (var it in list) max = Math.Max(max, Draw.Measure(g, it.Label, 14f).Width);
            f.Width = (int)Math.Round(Math.Max(96f, max + 58f) * S);
        }
        f.Changed += (_, _) => { onChanged(f.SelectedValue); MarkChanged(); };
        return f;
    }

    private ToggleSwitch MakeToggle(bool value, Action<bool> onChanged)
    {
        var t = new ToggleSwitch
        {
            Checked = value,
            Size = new Size((int)Math.Round(44 * S), (int)Math.Round(24 * S)),
            BackColor = ThemeManager.Current.Card1,
        };
        t.CheckedChanged += (_, _) => { onChanged(t.Checked); MarkChanged(); };
        return t;
    }

    private SliderField MakeSlider(int value, Action<int> onChanged)
    {
        var f = new SliderField
        {
            Minimum = 30,
            Maximum = 100,
            Step = 5,
            Value = AppSettings.SnapOpacity(value),
            Size = new Size((int)Math.Round(260 * S), (int)Math.Round(42 * S)),
        };
        f.ValueChanged += (_, _) => { onChanged(f.Value); MarkChanged(); };
        return f;
    }

    private InputField MakeInput(string value, int widthLogical, bool password = false, Action<string>? onChanged = null, int maxLength = 32767)
    {
        var f = new InputField(value, password)
        {
            Width = (int)Math.Round(widthLogical * S),
            Height = (int)Math.Round(42 * S),
            MaxLength = maxLength,
        };
        if (onChanged != null) f.Inner.TextChanged += (_, _) => { onChanged(f.Text); MarkChanged(); };
        return f;
    }

    private PillButton MakePill(string text, PillButton.Kind kind, int widthLogical, int heightLogical, EventHandler? onClick = null)
    {
        var b = new PillButton
        {
            Text = text,
            Variant = kind,
            FontPx = 13.5f,
            Size = new Size((int)Math.Round(widthLogical * S), (int)Math.Round(heightLogical * S)),
            BackColor = ThemeManager.Current.Bg,
        };
        if (onClick != null) b.Click += onClick;
        return b;
    }

    private static string[] SplitProcesses(string text) =>
        (text ?? "").Split(new[] { ',', '，', ';', '\n' }, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Distinct(StringComparer.OrdinalIgnoreCase).ToArray();

    private void BuildGeneral()
    {
        var card = AddCard(new SettingsCard());

        var theme = MakeSelect(new[]
        {
            new SelectField.Option("system", "跟随系统"),
            new SelectField.Option("dark", "深色"),
            new SelectField.Option("light", "浅色"),
        }, _draft.Theme, v =>
        {
            _draft.Theme = v;
            MarkChanged();
            if (!IsHandleCreated) return;
            // 等下拉菜单自己收起后再重建页面，避免在其 Click 回调里释放控件
            BeginInvoke(new Action(() =>
            {
                ThemeManager.Apply(_draft.Theme);
                ApplyChrome();
                ShowPage(_page, _detailServiceId, _managerKind);
            }));
        });
        card.AddRow("外观主题", "跟随系统时随 Windows 应用主题自动切换深色 / 浅色。", theme);
        card.AddRow("翻译面板不透明度", "30%–100%，每 5% 一档；半透明显示划词 / 翻译面板，100% 为不透明。",
            MakeSlider(_draft.PanelOpacity, v => _draft.PanelOpacity = v));
        card.AddRow("设置面板不透明度", "30%–100%，每 5% 一档；调整本设置窗口的半透明度，拖动即时预览。",
            MakeSlider(_draft.SettingsOpacity, v =>
            {
                _draft.SettingsOpacity = v;
                if (IsHandleCreated) Opacity = Math.Clamp(v, 30, 100) / 100.0;
            }));

        var source = MakeSelect(
            Lang.All.Select(l => new SelectField.Option(l.Code, l.Name)),
            _draft.SourceLanguage, v => _draft.SourceLanguage = v);
        card.AddRow("默认源语言", "自动检测源文本的语言。", source);

        var target = MakeSelect(
            Lang.All.Where(l => l.Code != Lang.Auto).Select(l => new SelectField.Option(l.Code, l.Name)),
            _draft.TargetLanguage, v => _draft.TargetLanguage = v);
        card.AddRow("目标语言", null, target);

        var second = MakeSelect(
            Lang.All.Where(l => l.Code != Lang.Auto).Select(l => new SelectField.Option(l.Code, l.Name)),
            _draft.SecondTargetLanguage, v => _draft.SecondTargetLanguage = v);
        card.AddRow("第二目标语言", "源语言为自动检测且与目标语言相同时，改译为该语言。", second);

        card.AddRow("动态翻译", "输入停顿约 0.8 秒后自动翻译，不必每次按 Ctrl+Enter。",
            MakeToggle(_draft.DynamicTranslate, v => _draft.DynamicTranslate = v));
        card.AddRow("本地翻译缓存",
            "当前运行期间在内存中缓存成功译文（最多 300 条、15 分钟过期），重复内容不再请求服务；退出即清空、不写磁盘。",
            MakeToggle(_draft.EnableTranslationCache, v => _draft.EnableTranslationCache = v));
        card.AddRow("隐藏原文", "精简显示：划词 / 取词结果时隐藏原文输入区；手动打开面板输入时仍显示。",
            MakeToggle(_draft.HideSource, v => _draft.HideSource = v));
        card.AddRow("隐藏语言栏", "精简显示：隐藏源语言 / 目标语言切换栏。",
            MakeToggle(_draft.HideLanguageBar, v => _draft.HideLanguageBar = v));
        card.AddRow("记住窗口位置", "记住拖动后的面板位置，下次打开沿用；关闭则跟随鼠标弹出。",
            MakeToggle(_draft.RememberPosition, v => _draft.RememberPosition = v));
        card.AddRow("复制译文后隐藏面板", null,
            MakeToggle(_draft.HideAfterCopy, v => _draft.HideAfterCopy = v));
        card.AddRow("开机自启动", "登录 Windows 后自动启动 MeteorFlash。",
            MakeToggle(_draft.AutoStart, v => _draft.AutoStart = v));
    }

    /// <summary>需要独立配置页（凭据 / 额度 / 自定义配置）的服务；其余服务只有开关。</summary>
    private static bool IsConfigurableService(ServiceConfig cfg) =>
        cfg.IsCustom || cfg.Id is ServiceCatalog.VolcMt or ServiceCatalog.Niutrans or ServiceCatalog.Baidu or ServiceCatalog.OpenAi;

    private static bool HasCredentials(ServiceConfig cfg) => ServiceCatalog.HasRequiredConfig(cfg);

    private static string BuiltinServiceDesc(string id) => id switch
    {
        ServiceCatalog.Local => "离线词典（ECDICT）+ 离线整句翻译，断网可用",
        ServiceCatalog.Volcengine => "免配置接口，国内直连，速度最快",
        ServiceCatalog.Tencent => "免配置接口（腾讯翻译君）",
        ServiceCatalog.Caiyun => "免配置接口，偏意译",
        ServiceCatalog.Papago => "免配置接口，韩语 / 小语种强项，略慢",
        ServiceCatalog.VolcMt => "火山引擎机器翻译官方 API，需 Access Key ID / Secret Access Key，每月 200 万字符免费额度",
        ServiceCatalog.Niutrans => "小牛翻译官方 API，需 APP ID / API Key，每日约 20 万字符免费额度",
        ServiceCatalog.Baidu => "百度翻译官方 API，需 APP ID / 密钥，每月 5 万字符免费额度",
        ServiceCatalog.OpenAi => "任意 OpenAI Chat Completions 兼容接口，需 BaseUrl / 模型（API Key 可选）",
        _ => "",
    };

    /// <summary>服务列表里的副标题：可配置服务显示凭据与额度状态。</summary>
    private static string ServiceRowDesc(ServiceConfig cfg, DateTimeOffset now)
    {
        if (cfg.IsCustom)
        {
            string model = string.IsNullOrWhiteSpace(cfg.Model) ? "未填写模型" : cfg.Model.Trim();
            return (HasCredentials(cfg) ? "" : "未完成配置 · ") + model + " · 点击配置";
        }
        if (ServiceQuota.IsTracking(cfg))
        {
            ServiceQuota.Refresh(cfg, now);
            int limit = ServiceQuota.EffectiveLimit(cfg);
            string quota = limit > 0
                ? $"{ServiceQuota.PeriodName(cfg.Id)}已用 {cfg.QuotaUsed:N0} / {limit:N0} 字符"
                : $"{ServiceQuota.PeriodName(cfg.Id)}已用 {cfg.QuotaUsed:N0} 字符（不限额）";
            return (HasCredentials(cfg) ? "" : "未配置凭据 · ") + quota + " · 点击配置";
        }
        if (cfg.Id == ServiceCatalog.OpenAi)
            return (HasCredentials(cfg) ? "已配置" : "未配置 BaseUrl / 模型") + " · 点击配置";
        return BuiltinServiceDesc(cfg.Id);
    }

    private static readonly string[] ServiceOrder =
    {
        ServiceCatalog.Local, ServiceCatalog.Volcengine, ServiceCatalog.Tencent, ServiceCatalog.Caiyun,
        ServiceCatalog.Papago, ServiceCatalog.VolcMt, ServiceCatalog.Niutrans, ServiceCatalog.Baidu,
        ServiceCatalog.OpenAi,
    };

    private static int ServiceOrderIndex(ServiceConfig cfg)
    {
        int i = Array.IndexOf(ServiceOrder, cfg.Id);
        return i < 0 ? int.MaxValue : i;
    }

    private void BuildServices()
    {
        var added = _draft.Services.Where(s => s.Added).OrderBy(ServiceOrderIndex).ToList();
        var now = DateTimeOffset.Now;
        if (added.Count == 0)
        {
            var empty = AddCard(new SettingsCard());
            empty.AddRow("服务列表为空", "当前没有添加到列表的服务。点击下方「内置服务」或「自定义服务」添加。", null);
        }
        else
        {
            var list = AddCard(new ServiceListCard());
            foreach (var cfg in added)
            {
                var captured = cfg;
                bool configurable = IsConfigurableService(cfg);
                var item = new ServiceItemPanel(ServiceCatalog.DisplayName(cfg), ServiceRowDesc(cfg, now), cfg.Enabled, configurable);
                item.Switch.CheckedChanged += (_, _) => { captured.Enabled = item.Switch.Checked; MarkChanged(); };
                if (configurable)
                    item.Activated += (_, _) => BeginInvoke(new Action(() => ShowPage("services", captured.Id)));
                list.AddItem(item);
            }
        }

        // 页面底部常驻入口：内置服务 / 自定义服务
        var manage = AddCard(new SettingsCard());
        var buttons = new Panel
        {
            BackColor = ThemeManager.Current.Card1,
            Size = new Size((int)Math.Round(228 * S), (int)Math.Round(36 * S)),
        };
        var builtinBtn = MakePill("内置服务", PillButton.Kind.Bordered, 108, 36,
            (_, _) => BeginInvoke(new Action(() => ShowPage("services", null, "builtin"))));
        var customBtn = MakePill("自定义服务", PillButton.Kind.Bordered, 108, 36,
            (_, _) => BeginInvoke(new Action(() => ShowPage("services", null, "custom"))));
        builtinBtn.BackColor = ThemeManager.Current.Card1;
        customBtn.BackColor = ThemeManager.Current.Card1;
        builtinBtn.Location = new Point(0, 0);
        customBtn.Location = new Point(buttons.Width - customBtn.Width, 0);
        buttons.Controls.Add(builtinBtn);
        buttons.Controls.Add(customBtn);
        manage.AddRow("服务管理", "添加或移除内置服务 / 自定义服务。", buttons);

        var note = AddCard(new SettingsCard());
        note.AddRow("服务列表说明",
            "列表只负责开关服务：免配置服务开启即用；需凭据的服务点击条目进入配置页，填写 API Key 与免费额度上限。" +
            "免配置接口来自社区公开接口，非官方承诺，可能随时失效；单个服务失败不影响其它结果，也不影响离线翻译。", null);
    }

    private void BuildServiceManagerBuiltin()
    {
        var head = AddCard(new SettingsCard());
        head.AddRow("内置服务", "MeteorFlash 预置的内置服务。添加后显示在服务列表中；移除只隐藏条目，已填写的凭据与额度记录会保留，随时可重新添加。",
            MakePill("← 返回列表", PillButton.Kind.Bordered, 104, 34,
                (_, _) => BeginInvoke(new Action(() => ShowPage("services")))));

        var list = AddCard(new ServiceListCard());
        foreach (var def in ServiceCatalog.Defaults)
        {
            string id = def.Id;
            var cfg = _draft.Services.FirstOrDefault(x => x.Id == id);
            bool added = cfg?.Added == true;
            var item = new ServiceManagePanel(
                ServiceCatalog.DisplayName(id),
                BuiltinServiceDesc(id) + (added ? " · 已添加" : ""),
                added ? "移除" : "添加",
                added ? PillButton.Kind.Bordered : PillButton.Kind.Primary);
            item.ActionClicked += (_, _) => ToggleBuiltinService(id);
            list.AddItem(item);
        }

        var note = AddCard(new SettingsCard());
        note.AddRow("说明", "已具备凭据的免配置 / 已配置服务添回列表后默认启用；未配置凭据的服务添回时保持关闭，进入条目补齐凭据后再开启。", null);
    }

    private void ToggleBuiltinService(string id)
    {
        var cfg = _draft.Services.FirstOrDefault(x => x.Id == id && !x.IsCustom);
        if (cfg == null)
        {
            cfg = ServiceCatalog.CreateDefault(id);
            if (cfg == null) return;
            cfg.Added = true;
            cfg.Enabled = HasCredentials(cfg);
            lock (_host.Store.SyncRoot) _draft.Services.Add(cfg);
            MarkChanged();
            BeginInvoke(new Action(() => ShowPage("services", null, "builtin", keepScroll: true)));
            return;
        }
        if (cfg.Added)
        {
            // 已启用或已保存过配置的服务：移除前需要确认；未启用且未配置的直接移除
            if (cfg.Enabled || ServiceCatalog.HasUserConfiguration(cfg))
            {
                string name = ServiceCatalog.DisplayName(id);
                if (!ConfirmDialog.Show(FindForm(), "移除内置服务",
                        $"「{name}」当前已启用或已保存配置。移除后将从服务列表隐藏，已填写的凭据、额度记录与其他设置都会保留，可稍后在「内置服务」中重新添加。",
                        "移除", danger: true))
                    return;
            }
            cfg.Added = false;
            cfg.Enabled = false;
        }
        else
        {
            cfg.Added = true;
            cfg.Enabled = HasCredentials(cfg);
        }
        MarkChanged();
        BeginInvoke(new Action(() => ShowPage("services", null, "builtin", keepScroll: true)));
    }

    private void BuildServiceManagerCustom()
    {
        var head = AddCard(new SettingsCard());
        head.AddRow("自定义服务", "自行添加 OpenAI Chat Completions 兼容接口（DeepSeek / 通义千问 / 硅基流动 / Ollama 等）。添加后显示在服务列表中，可在此移除。",
            MakePill("← 返回列表", PillButton.Kind.Bordered, 104, 34,
                (_, _) => BeginInvoke(new Action(() => ShowPage("services")))));

        var addCard = AddCard(new SettingsCard());
        addCard.AddRow("添加自定义服务", "填写名称、接口地址、API Key 与模型，保存后立即加入服务列表。",
            MakePill("添加自定义服务", PillButton.Kind.Primary, 132, 36,
                (_, _) => OpenCustomServiceDialog()));

        var custom = _draft.Services.Where(s => s.IsCustom).ToList();
        if (custom.Count == 0)
        {
            var empty = AddCard(new SettingsCard());
            empty.AddRow("还没有自定义服务", "点击上方「添加自定义服务」创建；创建后可点击条目修改配置。", null);
        }
        else
        {
            var list = AddCard(new ServiceListCard());
            foreach (var cfg in custom)
            {
                var captured = cfg;
                var item = new ServiceManagePanel(
                    ServiceCatalog.DisplayName(cfg),
                    CustomServiceDesc(cfg),
                    "移除",
                    PillButton.Kind.Danger,
                    clickable: true);
                item.Activated += (_, _) => BeginInvoke(new Action(() => ShowPage("services", captured.Id)));
                item.ActionClicked += (_, _) => ConfirmRemoveCustomService(captured);
                list.AddItem(item);
            }
        }
    }

    private static string CustomServiceDesc(ServiceConfig cfg)
    {
        string model = string.IsNullOrWhiteSpace(cfg.Model) ? "未填写模型" : cfg.Model.Trim();
        return (HasCredentials(cfg) ? "" : "未完成配置 · ") + model + " · " + (cfg.Enabled ? "已启用" : "已停用") + " · 点击配置";
    }

    private void OpenCustomServiceDialog()
    {
        var existing = _draft.Services.Where(s => s.IsCustom).Select(s => ServiceCatalog.DisplayName(s)).ToList();
        using var dlg = new CustomServiceDialog(existing);
        if (dlg.ShowDialog(FindForm()) != DialogResult.OK || dlg.Result == null) return;
        var cfg = dlg.Result;
        lock (_host.Store.SyncRoot) _draft.Services.Add(cfg);
        MarkChanged();
        BeginInvoke(new Action(() => ShowPage("services", null, "custom", keepScroll: true)));
    }

    private void ConfirmRemoveCustomService(ServiceConfig cfg)
    {
        string name = ServiceCatalog.DisplayName(cfg);
        if (!ConfirmDialog.Show(FindForm(), "移除自定义服务",
                $"确定移除自定义服务「{name}」吗？其接口地址、API Key、模型与系统提示词都将一并删除，无法恢复。",
                "移除", danger: true))
            return;
        bool fromDetail = _detailServiceId == cfg.Id;
        lock (_host.Store.SyncRoot) _draft.Services.Remove(cfg);
        MarkChanged();
        BeginInvoke(new Action(() => ShowPage("services", null, "custom", keepScroll: !fromDetail)));
    }

    private void BuildServiceDetail(string id)
    {
        var cfg = _draft.Services.FirstOrDefault(x => x.Id == id);
        if (cfg == null)
        {
            BuildServices();
            return;
        }
        bool custom = cfg.IsCustom;

        string intro = custom
            ? "自定义服务：OpenAI Chat Completions 兼容接口。修改后立即生效，译文由该接口返回。"
            : id switch
            {
                ServiceCatalog.VolcMt => "火山引擎机器翻译官方 API（AK/SK 签名）。按量后付费，每月前 200 万字符免费，超出 49 元 / 百万字符。需要先完成实名认证并在控制台申请开通。",
                ServiceCatalog.Niutrans => "小牛翻译官方文本 API。每日赠送 100 积分（约 20 万字符），每日 0 点重置；需在控制台开通「文本 API」获取 APPID 与 API-KEY。",
                ServiceCatalog.Baidu => "百度翻译官方通用 API。标准版 5 万字符 / 月；个人认证后高级版 100 万字符 / 月，按你的账号版本调整上限。需在开放平台开通「通用翻译」。",
                ServiceCatalog.OpenAi => "任意 OpenAI Chat Completions 兼容接口，用于把译文交给自定义模型（OpenAI / DeepSeek / 通义千问 / 智谱 / 硅基流动 / Ollama 等）。",
                _ => "",
            };

        var head = AddCard(new SettingsCard());
        head.AddRow(ServiceCatalog.DisplayName(cfg), intro,
            MakePill(custom ? "← 返回自定义" : "← 返回列表", PillButton.Kind.Bordered, custom ? 120 : 104, 34,
                (_, _) => BeginInvoke(new Action(() => ShowPage("services", null, custom ? "custom" : null)))));

        var card = AddCard(new SettingsCard());
        card.AddRow("启用此服务", "也可在服务列表直接切换开关。", MakeToggle(cfg.Enabled, v => cfg.Enabled = v));

        if (custom)
        {
            card.AddRow("显示名称", "在服务列表与翻译结果中显示的名称。",
                MakeInput(cfg.Name, 340, maxLength: 40, onChanged: v => cfg.Name = v.Trim()));
            card.AddRow("BaseUrl", "接口根地址，例如 https://api.deepseek.com/v1。",
                MakeInput(cfg.BaseUrl, 340, onChanged: v => cfg.BaseUrl = v.Trim()));
            card.AddRow("API Key", "仅保存在本机配置文件中，使用 Windows DPAPI 按当前用户加密。",
                MakeInput(cfg.ApiKey, 340, password: true, onChanged: v => cfg.ApiKey = v.Trim()));
            card.AddRow("模型", "例如 gpt-4o-mini、deepseek-chat、qwen-mt-turbo。",
                MakeInput(cfg.Model, 240, onChanged: v => cfg.Model = v.Trim()));
            card.AddRow("系统提示词", "可选；留空使用默认翻译提示词。",
                MakeInput(cfg.SystemPrompt, 340, onChanged: v => cfg.SystemPrompt = v));
        }
        else
        {
            switch (id)
            {
                case ServiceCatalog.VolcMt:
                    card.AddRow("Access Key ID", null, MakeInput(cfg.ApiKey, 340, password: true, onChanged: v => cfg.ApiKey = v.Trim()));
                    card.AddRow("Secret Access Key", "仅保存在本机配置文件中，使用 Windows DPAPI 按当前用户加密。",
                        MakeInput(cfg.SecretKey, 340, password: true, onChanged: v => cfg.SecretKey = v.Trim()));
                    break;
                case ServiceCatalog.Niutrans:
                    card.AddRow("APP ID", null, MakeInput(cfg.ApiKey, 340, password: true, onChanged: v => cfg.ApiKey = v.Trim()));
                    card.AddRow("API Key", "仅保存在本机配置文件中，使用 Windows DPAPI 按当前用户加密。",
                        MakeInput(cfg.SecretKey, 340, password: true, onChanged: v => cfg.SecretKey = v.Trim()));
                    break;
                case ServiceCatalog.Baidu:
                    card.AddRow("APP ID", null, MakeInput(cfg.ApiKey, 340, password: true, onChanged: v => cfg.ApiKey = v.Trim()));
                    card.AddRow("密钥", "仅保存在本机配置文件中，使用 Windows DPAPI 按当前用户加密。",
                        MakeInput(cfg.SecretKey, 340, password: true, onChanged: v => cfg.SecretKey = v.Trim()));
                    break;
                case ServiceCatalog.OpenAi:
                    card.AddRow("BaseUrl", "接口根地址，例如 https://api.deepseek.com/v1。",
                        MakeInput(cfg.BaseUrl, 340, onChanged: v => cfg.BaseUrl = v.Trim()));
                    card.AddRow("API Key", "仅保存在本机配置文件中，使用 Windows DPAPI 按当前用户加密。",
                        MakeInput(cfg.ApiKey, 340, password: true, onChanged: v => cfg.ApiKey = v.Trim()));
                    card.AddRow("模型", "例如 gpt-4o-mini、deepseek-chat、qwen-mt-turbo。",
                        MakeInput(cfg.Model, 240, onChanged: v => cfg.Model = v.Trim()));
                    break;
            }
        }

        if (ServiceQuota.IsTracking(cfg))
        {
            var now = DateTimeOffset.Now;
            ServiceQuota.Refresh(cfg, now);
            int limit = ServiceQuota.EffectiveLimit(cfg);
            string period = ServiceQuota.PeriodName(cfg.Id);
            var quotaCard = AddCard(new SettingsCard());
            quotaCard.AddRow($"{period}用量",
                $"{cfg.QuotaUsed:N0} / {(limit > 0 ? limit.ToString("N0") : "不限额")} 字符；{ServiceQuota.ResetNote(cfg.Id)}达到上限后本机直接跳过该服务，不发送请求，避免产生费用。",
                null);
            quotaCard.AddRow("免费额度上限（字符）",
                "按官方计费文档设置。填 0 表示不限制；留空恢复默认上限。修改后立即生效。",
                MakeInput(limit.ToString(), 160, onChanged: v =>
                {
                    var t = v.Trim();
                    if (t.Length == 0) { cfg.QuotaLimit = -1; return; }
                    if (int.TryParse(t, out var n) && n >= 0) cfg.QuotaLimit = Math.Min(n, 100_000_000);
                }));
        }

        if (custom)
        {
            var danger = AddCard(new SettingsCard());
            danger.AddRow("移除自定义服务", "从自定义服务与服务列表中删除，接口地址、API Key 与模型配置会一并删除，无法恢复。",
                MakePill("移除服务", PillButton.Kind.Danger, 96, 34, (_, _) => ConfirmRemoveCustomService(cfg)));
        }

        var note = AddCard(new SettingsCard());
        note.AddRow("说明", "凭据使用 Windows DPAPI 按当前用户加密后保存在本机 settings.json，不会上传到其它位置；换 Windows 用户或换机后需重新填写。用量为本机统计值，仅供参考。", null);
    }

    private void BuildSelection()
    {
        var card = AddCard(new SettingsCard());
        card.AddRow("启用划词助手",
            "选中或双击文本后，在选区右下角显示单按钮工具条，点击即把选中文本送入翻译面板。",
            MakeToggle(_draft.SelectionAssistantEnabled, v => _draft.SelectionAssistantEnabled = v));
        card.AddRow("鼠标拖选后弹出", null,
            MakeToggle(_draft.SelectionTriggerDrag, v => _draft.SelectionTriggerDrag = v));
        card.AddRow("双击选词后弹出", null,
            MakeToggle(_draft.SelectionTriggerDoubleClick, v => _draft.SelectionTriggerDoubleClick = v));
        card.AddRow("取词兼容模式",
            "默认关闭。某些 Electron / Qt 应用不暴露 UI Automation 选区，开启后安全读取失败时会受控模拟一次 Ctrl+C（先备份并随后还原剪贴板）；截图、标注工具、排除的进程和终端类进程不会触发 Ctrl+C。",
            MakeToggle(_draft.SelectionCompatibilityMode, v => _draft.SelectionCompatibilityMode = v));
        card.AddRow("PDF 优先使用剪贴板取词",
            "部分 PDF 阅读器（尤其是 LaTeX 编译的 PDF）的 UI Automation 选区文本会偏移。开启后在 PDF 阅读器中优先通过受控 Ctrl+C 读取实际选中内容（备份并还原剪贴板）；截图、标注工具和排除的进程仍不会触发。",
            MakeToggle(_draft.SelectionPreferClipboardForPdf, v => _draft.SelectionPreferClipboardForPdf = v));
        _excludeField = MakeInput(string.Join(", ", _draft.SelectionExcludeProcesses), 340);
        _excludeField.Inner.TextChanged += (_, _) => { _draft.SelectionExcludeProcesses = SplitProcesses(_excludeField.Text); MarkChanged(); };
        card.AddRow("排除的进程", "在这些程序中不读取选区，用逗号分隔。", _excludeField);
    }

    private void BuildOffline()
    {
        var card = AddCard(new SettingsCard());
        _downloadBtn = MakePill("下载词典", PillButton.Kind.Bordered, 96, 34, async (_, _) => await DownloadDictAsync());
        card.AddRow("ECDICT 离线词典", "206MB SQLite 词典（MIT 许可）。英 → 中单词和短语优先走词典。", _downloadBtn);
        _dictStatus = new Label
        {
            AutoSize = false,
            BackColor = ThemeManager.Current.Card1,
            ForeColor = ThemeManager.Current.Dim,
            Font = new Font(Draw.UiFont, 9.5f),
            Height = (int)Math.Round(40 * S),
            UseMnemonic = false,
        };
        card.AddFree(_dictStatus, 0, 2);
        RefreshDictStatus();

        var card2 = AddCard(new SettingsCard());
        var offlineOk = _host.Coordinator.Offline.HostExists;
        var modelsOk = _host.Coordinator.Offline.ModelsAvailable;
        var status = new Label
        {
            AutoSize = true,
            BackColor = ThemeManager.Current.Card1,
            ForeColor = offlineOk && modelsOk ? ThemeManager.Current.Fg : ThemeManager.Current.Error,
            Font = new Font(Draw.UiFont, 9.5f),
            Text = !offlineOk ? "未找到工作进程"
                : modelsOk ? "工作进程与离线模型可用"
                : "工作进程可用，但未安装离线模型（安装完整离线版可启用）",
            UseMnemonic = false,
        };
        card2.AddRow("离线神经翻译",
            "整句离线翻译运行在独立工作进程中，按需启动、空闲自动退出以节省内存；模型位于程序目录 models/ 下。轻量在线版不包含离线模型与词典，可改用完整离线版安装包。", status);
        card2.AddRow("离线引擎常驻",
            "常驻内存以换取更快的响应；关闭后按空闲时间自动退出。",
            MakeToggle(_draft.OfflineAlwaysOn, v => _draft.OfflineAlwaysOn = v));
        var beam = MakeSelect(new[]
        {
            new SelectField.Option("1", "快速（贪心）"),
            new SelectField.Option("2", "均衡（beam=2）"),
            new SelectField.Option("4", "高质量（beam=4）"),
        }, AppSettings.NormalizeBeamSize(_draft.OfflineBeamSize).ToString(),
            v => _draft.OfflineBeamSize = AppSettings.NormalizeBeamSize(int.TryParse(v, out var b) ? b : 1));
        card2.AddRow("整句翻译质量",
            "快速：贪心解码，延迟最低；均衡 / 高质量：beam search，长句质量更好但更慢。优先使用 KV-cache 合并解码器，模型缺失时自动回退。",
            beam);
        _idleField = MakeInput(_draft.OfflineIdleMinutes.ToString(), 86, maxLength: 3);
        _idleField.Inner.TextChanged += (_, _) =>
        {
            if (int.TryParse(_idleField.Text.Trim(), out var m))
            {
                _draft.OfflineIdleMinutes = Math.Clamp(m, 1, 120);
                MarkChanged();
            }
        };
        card2.AddRow("空闲退出时间（分钟）", null, _idleField);
    }

    private void RefreshDictStatus()
    {
        if (_dictStatus == null || _dictStatus.IsDisposed) return;
        if (_downloading) return;
        var dict = _host.Coordinator.Dictionary;
        _dictStatus.Text = dict.IsInstalled
            ? "已安装：" + dict.DbPath
            : "未安装。点击右侧按钮下载并解压（约 206MB）。";
        if (_downloadBtn != null && !_downloadBtn.IsDisposed)
            _downloadBtn.Text = dict.IsInstalled ? "重新下载" : "下载词典";
    }

    private async Task DownloadDictAsync()
    {
        if (_downloading) return;
        _downloading = true;
        var btn = _downloadBtn;
        var status = _dictStatus;
        if (btn != null) { btn.Enabled = false; btn.Text = "下载中…"; }
        if (status != null) status.Text = "准备下载…";
        _downloadCts = new CancellationTokenSource();
        string? notice = null;
        try
        {
            var progress = new Progress<double>(v =>
            {
                if (status != null && !status.IsDisposed)
                    status.Text = v >= 1 ? "下载完成，词典已就绪。" : $"下载/解压中… {v * 100:0}%";
            });
            await _host.Coordinator.Dictionary.DownloadAsync(progress, _downloadCts.Token);
            notice = "下载完成，词典已就绪。";
        }
        catch (OperationCanceledException)
        {
            notice = "已取消。";
        }
        catch (Exception ex)
        {
            notice = "下载失败：" + ex.Message;
            Log.Error("下载 ECDICT 失败", ex);
        }
        finally
        {
            _downloading = false;
            if (btn != null && !btn.IsDisposed)
            {
                btn.Enabled = true;
                btn.Text = _host.Coordinator.Dictionary.IsInstalled ? "重新下载" : "下载词典";
            }
            RefreshDictStatus();
            if (notice != null && status != null && !status.IsDisposed)
                status.Text = _host.Coordinator.Dictionary.IsInstalled && notice.StartsWith("下载完成", StringComparison.Ordinal)
                    ? "已安装：" + _host.Coordinator.Dictionary.DbPath
                    : notice;
        }
    }

    private void BuildHotkeys()
    {
        var card = AddCard(new SettingsCard());
        _hotkeyField = new HotkeyField(_draft.Hotkey)
        {
            Size = new Size((int)Math.Round(280 * S), (int)Math.Round(56 * S)),
            BackColor = ThemeManager.Current.Card1,
        };
        _hotkeyField.ValueChanged += (_, _) =>
        {
            var text = _hotkeyField.Value;
            if (!HotkeySpec.TryParse(text, out _, out _))
            {
                // 不允许清空：恢复为当前已保存的快捷键
                _hotkeyField.SetValue(_host.Settings.Hotkey);
                return;
            }
            _draft.Hotkey = text;
            MarkChanged();
        };
        card.AddRow("翻译",
            "有选中文本时取词翻译；没有选中文本时打开面板输入（面板已打开时收起）。",
            _hotkeyField);
        card.AddRow("使用说明",
            "点击右侧录入框后直接按下组合键即可设置并立即生效；Esc 取消。", null);
    }

    private void BuildAbout()
    {
        var asm = typeof(ConfigForm).Assembly;
        var version = asm.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion
                      ?? asm.GetName().Version?.ToString() ?? "0.0.0";
        version = version.Split('+')[0];
        _about = new AboutView(
            _logo,
            "版本 " + version,
            "Windows 专用翻译面板与划词助手。界面观感与交互致敬 pot-app/pot-desktop。",
            "许可：MIT。第三方组件：ECDICT（MIT）、OPUS-MT（Apache-2.0）、ONNX Runtime（MIT）。",
            new[]
            {
                "日志目录：" + Log.LogDirectory,
                "配置目录：" + Path.GetDirectoryName(_host.Store.Path),
            })
        {
            BackColor = ThemeManager.Current.Bg,
        };
        _pageHost.Controls.Add(_about);
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            try { _downloadCts?.Cancel(); } catch { }
            _downloadCts?.Dispose();
            _saveTimer?.Dispose();
            _logo?.Dispose();
        }
        base.Dispose(disposing);
    }
}
