using System.Drawing.Drawing2D;
using System.Runtime.InteropServices;
using System.Text.RegularExpressions;
using System.Windows.Forms;
using MeteorFlash.App.Interop;
using MeteorFlash.App.Theme;
using MeteorFlash.Core;
using MeteorFlash.Core.Translation;

namespace MeteorFlash.App.Views;

/// <summary>pot 风格的自绘翻译面板（WinForms，单窗体常驻隐藏复用）。</summary>
public sealed partial class PanelForm : Form
{
    private readonly IPanelHost _host;
    private readonly TextBox _input;
    private readonly System.Windows.Forms.Timer _deactivateTimer;
    private readonly System.Windows.Forms.Timer _animTimer;
    private readonly System.Windows.Forms.Timer _dynamicTimer;
    private readonly System.Windows.Forms.Timer _moveSaveTimer;

    private readonly List<ServiceResult> _results = new();
    private readonly HashSet<string> _collapsed = new();
    private readonly List<CardLayout> _cards = new();
    private readonly List<Hit> _hits = new();

    private string _sourceLang = Lang.Auto;
    private string _targetLang = "zh_cn";
    private bool _pinned;
    private bool _suppressAutoHide;
    private bool _inputMode = true;
    private bool _sourceVisible = true;
    private bool _langVisible = true;
    private bool _suppressDynamic;
    private bool _suppressPosSave;
    private int _savedX = int.MinValue, _savedY = int.MinValue;
    private string _hover = "";
    private float _scrollY;
    private float _contentH;
    private float _viewH;
    private float _inputH = 52;
    private float _sourceCardH = 104;
    private float _langBarY = 148;
    private float _cardsStartY = 193;
    private float _footerCy = 115;
    private bool _layoutValid;
    private bool _inLayout;
    private bool _suppressLayout;
    private CancellationTokenSource? _cts;
    private long _requestSeq;
    private LangPopup? _langPopup;
    private Point? _lastAnchor;
    private Graphics? _measureG;
    private float _animPhase;
    private const float BaseWidth = 350;
    private const float TopBarH = 35;
    private const float Edge = 8;
    private const float CardHeaderH = 30;

    private float S => DeviceDpi <= 0 ? 1f : DeviceDpi / 96f;
    private float W => (float)Math.Clamp(_host.Settings.PanelWidth, 320, 560);

    private sealed class CardLayout
    {
        public ServiceResult Result = null!;
        public float Y, H, BodyH, FooterH;
        public bool Collapsed;
        public List<string> Lines = new();
        public List<string> DictLines = new();
    }

    private readonly record struct Hit(RectangleF R, string Action);

    private sealed class PanelTextBox : TextBox
    {
        public PanelTextBox()
        {
            BorderStyle = BorderStyle.None;
            Multiline = true;
            AcceptsReturn = true;
            ScrollBars = ScrollBars.None;
            WordWrap = true;
            ShortcutsEnabled = true;
            AutoSize = false;
            TabStop = true;
        }
    }

    public PanelForm(IPanelHost host)
    {
        _host = host;
        var s = host.Settings;
        _sourceLang = Lang.Normalize(s.SourceLanguage);
        _targetLang = Lang.Normalize(s.TargetLanguage);
        _pinned = s.Pinned;

        FormBorderStyle = FormBorderStyle.None;
        ShowInTaskbar = false;
        TopMost = true;
        StartPosition = FormStartPosition.Manual;
        KeyPreview = true;
        DoubleBuffered = true;
        BackColor = ThemeManager.Current.Bg;
        SetStyle(ControlStyles.OptimizedDoubleBuffer | ControlStyles.AllPaintingInWmPaint
                 | ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);
        Text = "MeteorFlash";
        ClientSize = new Size((int)(BaseWidth * S), (int)(400 * S));

        _input = new PanelTextBox();
        Controls.Add(_input);
        _input.TextChanged += (_, _) => OnInputChanged();
        _input.KeyDown += OnInputKeyDown;
        _input.MouseWheel += (_, e) => ScrollBy(-e.Delta);

        _deactivateTimer = new System.Windows.Forms.Timer { Interval = 150 };
        _deactivateTimer.Tick += OnDeactivateTick;
        _animTimer = new System.Windows.Forms.Timer { Interval = 110 };
        _animTimer.Tick += (_, _) =>
        {
            _animPhase = (_animPhase + 34) % 360;
            Invalidate();
        };
        _dynamicTimer = new System.Windows.Forms.Timer { Interval = 800 };
        _dynamicTimer.Tick += OnDynamicTick;
        _moveSaveTimer = new System.Windows.Forms.Timer { Interval = 450 };
        _moveSaveTimer.Tick += (_, _) => SavePanelPosition();
        LocationChanged += (_, _) =>
        {
            if (_suppressPosSave || !IsHandleCreated) return;
            if (!Visible || !_host.Settings.RememberPosition) return;
            _moveSaveTimer.Stop();
            _moveSaveTimer.Start();
        };

        Deactivate += (_, _) =>
        {
            if (_pinned || _suppressAutoHide) return;
            _deactivateTimer.Stop();
            _deactivateTimer.Start();
        };
        KeyDown += OnFormKeyDown;
        MouseWheel += (_, e) => ScrollBy(-e.Delta);
        MouseMove += OnFormMouseMove;
        MouseLeave += (_, _) => { Cursor = Cursors.Default; if (_hover.Length > 0) { _hover = ""; Invalidate(); } };
        MouseDown += OnFormMouseDown;
        DpiChanged += (_, _) =>
        {
            DisposeMeasureGraphics();
            ApplyTheme();
            _layoutValid = false;
            Relayout();
        };

        ApplyTheme();
    }

    // ---------------- 主题 / 配置 ----------------

    public void ApplyTheme()
    {
        var p = ThemeManager.Apply(_host.Settings.Theme);
        BackColor = p.Bg;
        Opacity = Math.Clamp(_host.Settings.PanelOpacity, 30, 100) / 100.0;
        _input.BackColor = p.Card1;
        _input.ForeColor = p.Fg;
        _input.PlaceholderText = "输入或粘贴文本…";
        _input.Font = new Font(Draw.UiFont, 13.5f, FontStyle.Regular, GraphicsUnit.Point);
        _layoutValid = false;
        Invalidate();
    }

    public void ReloadSettings()
    {
        var s = _host.Settings;
        _pinned = s.Pinned;
        _sourceLang = Lang.Normalize(s.SourceLanguage);
        _targetLang = Lang.Normalize(s.TargetLanguage);
        DisposeMeasureGraphics();
        ApplyTheme();
        Relayout();
    }

    // ---------------- 对外入口 ----------------

    public void ShowForText(string? text, Point? anchor = null, bool translate = true)
    {
        var s = _host.Settings;
        _sourceLang = Lang.Normalize(s.SourceLanguage);
        _targetLang = Lang.Normalize(s.TargetLanguage);
        if (text != null) _inputMode = false;
        if (text != null && _input.Text != text)
        {
            _dynamicTimer.Stop();
            _suppressDynamic = true;
            _suppressLayout = true; // 设置文本后下面统一 Relayout 一次，避免重复测量
            try { _input.Text = text; } finally { _suppressDynamic = false; _suppressLayout = false; }
        }
        _lastAnchor = anchor ?? Cursor.Position;

        if (string.IsNullOrWhiteSpace(_input.Text))
        {
            _results.Clear();
            _collapsed.Clear();
            _scrollY = 0;
        }

        _layoutValid = false;
        Relayout();
        if (!TryApplyRememberedPosition()) PositionNear(_lastAnchor.Value);
        if (!Visible) Show();
        Activate();
        BringToFront();
        if (_sourceVisible)
        {
            _input.Focus();
            _input.SelectionStart = _input.TextLength;
            _input.SelectionLength = 0;
        }
        else
        {
            Focus();
        }

        if (translate && !string.IsNullOrWhiteSpace(_input.Text))
        {
            // 先把面板画出来并返回消息循环，再做保存设置 / 翻译等同步准备工作，减少快捷键唤起后的首帧延迟
            var translateText = _input.Text;
            try
            {
                if (IsHandleCreated) BeginInvoke(new Action(() => { if (!IsDisposed && Visible) _ = TranslateAsync(translateText); }));
                else _ = TranslateAsync(translateText);
            }
            catch { _ = TranslateAsync(translateText); }
        }
    }

    /// <summary>启动时预创建窗口句柄，避免首次快捷键呼出时再承担句柄创建开销。</summary>
    internal void Preload()
    {
        if (!IsDisposed) _ = Handle;
    }

    public void ShowPanel(Point? anchor = null)
    {
        _inputMode = true;
        ShowForText(null, anchor, translate: !string.IsNullOrWhiteSpace(_input.Text) && _results.Count == 0);
    }

    public bool IsBusy => _results.Any(r => r.Status is ResultStatus.Running or ResultStatus.Pending);

    public void HidePanel()
    {
        SavePanelPosition(force: true);
        CancelCurrent();
        _deactivateTimer.Stop();
        _dynamicTimer.Stop();
        if (Visible) Hide();
    }

    public void ToggleVisible(Point? anchor = null)
    {
        if (Visible) HidePanel();
        else ShowPanel(anchor);
    }

    public void FocusInput()
    {
        if (Visible)
        {
            Activate();
            _input.Focus();
        }
    }

    // ---------------- 翻译流程 ----------------

    private void CancelCurrent()
    {
        // 让当前在途请求的回调失效：即使结果已经排进 UI 消息队列，也不会写回取消后的面板
        _requestSeq++;
        try { _cts?.Cancel(); } catch { }
        _cts?.Dispose();
        _cts = null;
        _animTimer.Stop();
        // 取消 / 隐藏后不保留永远停在“翻译中”的卡片
        _results.RemoveAll(r => r.Status is ResultStatus.Running or ResultStatus.Pending);
    }

    private async Task TranslateAsync(string text, string? bypassCacheServiceId = null)
    {
        text = (text ?? "").Trim();
        if (text.Length == 0)
        {
            ClearResults();
            return;
        }

        CancelCurrent();
        _dynamicTimer.Stop();
        var cts = new CancellationTokenSource();
        _cts = cts;
        var requestId = _requestSeq;

        var settings = _host.Settings;
        settings.LastSourceText = text;
        settings.SourceLanguage = _sourceLang;
        settings.TargetLanguage = _targetLang;
        _host.Store.Save();

        _results.Clear();
        _collapsed.Clear();
        _scrollY = 0;

        var configs = _host.Coordinator.EnabledServices(settings);
        if (configs.Count == 0)
        {
            _results.Add(ServiceResult.Fail("none", "未启用服务", "未启用任何翻译服务，请在「设置 → 服务」中添加并开启"));
        }
        else
        {
            foreach (var cfg in configs)
                _results.Add(ServiceResult.Running(cfg.Id, ServiceCatalog.DisplayName(cfg)));
        }

        Recompute();
        StartAnim();

        try
        {
            if (configs.Count > 0)
            {
                await _host.Coordinator.TranslateAsync(text, _sourceLang, _targetLang, configs,
                    r => OnResult(requestId, r), cts.Token, settings.SecondTargetLanguage,
                    useCache: settings.EnableTranslationCache, bypassCacheServiceId: bypassCacheServiceId,
                    settings: settings);
            }
        }
        catch (OperationCanceledException) { }
        catch (Exception ex)
        {
            Log.Error("翻译失败", ex);
        }
        finally
        {
            if (ReferenceEquals(_cts, cts))
            {
                StopAnimIfIdle();
                _cts = null;
                cts.Dispose();
            }
        }
    }

    private void OnResult(long requestId, ServiceResult r)
    {
        if (IsDisposed || Disposing || requestId != Volatile.Read(ref _requestSeq)) return;
        if (InvokeRequired)
        {
            try { BeginInvoke(new Action<long, ServiceResult>(OnResult), requestId, r); } catch { }
            return;
        }
        if (requestId != _requestSeq) return;
        var idx = _results.FindIndex(x => x.ServiceId == r.ServiceId);
        if (idx >= 0) _results[idx] = r; else _results.Add(r);
        Recompute();
        StopAnimIfIdle();
    }

    private void StartAnim()
    {
        _animTimer.Stop();
        if (_results.Any(r => r.Status == ResultStatus.Running)) _animTimer.Start();
    }

    private void StopAnimIfIdle()
    {
        if (!_results.Any(r => r.Status == ResultStatus.Running)) _animTimer.Stop();
    }

    private void ClearResults()
    {
        CancelCurrent();
        _results.Clear();
        _collapsed.Clear();
        _scrollY = 0;
        Recompute();
    }

    private void RetranslateCurrent(string? bypassCacheServiceId = null)
    {
        if (!string.IsNullOrWhiteSpace(_input.Text)) _ = TranslateAsync(_input.Text, bypassCacheServiceId);
    }

    // ---------------- 测量与布局 ----------------

    private Graphics MeasureG()
    {
        if (_measureG == null)
        {
            _measureG = CreateGraphics();
            _measureG.ScaleTransform(S, S);
            Draw.SetupGraphics(_measureG);
        }
        return _measureG;
    }

    private void DisposeMeasureGraphics()
    {
        try { _measureG?.Dispose(); } catch { }
        _measureG = null;
    }

    private void OnInputChanged()
    {
        if (!IsHandleCreated) return;
        if (_suppressLayout) return;
        if (!_suppressDynamic)
        {
            _dynamicTimer.Stop();
            if (_host.Settings.DynamicTranslate && Visible && _inputMode && !_inLayout)
                _dynamicTimer.Start();
        }
        _layoutValid = false;
        Relayout();
    }

    internal void SimulateInputForTest(string text) => _input.Text = text;

    internal Task TranslateForTestAsync(string text) => TranslateAsync(text);
    internal void ExecuteActionForTest(string action) => ExecuteAction(action);
    internal long RequestSeqForTest => _requestSeq;
    internal IReadOnlyList<ServiceResult> ResultsForTest => _results;
    internal void OnResultForTest(long requestId, ServiceResult r) => OnResult(requestId, r);

    internal string SummaryForTest()
    {
        var ok = _results.Where(r => r.Status == ResultStatus.Success).ToList();
        return $"location={Location} results={_results.Count} ok={ok.Count} " +
               string.Join(" | ", ok.Take(2).Select(r => r.ServiceName + ": " + (r.Text ?? "").Replace('\n', ' ')));
    }

    private void OnDynamicTick(object? sender, EventArgs e)
    {
        _dynamicTimer.Stop();
        if (!Visible || !_host.Settings.DynamicTranslate) return;
        var text = (_input.Text ?? "").Trim();
        if (text.Length == 0)
        {
            ClearResults();
            return;
        }
        _ = TranslateAsync(text);
    }

    private void Recompute()
    {
        _layoutValid = false;
        if (IsHandleCreated) Relayout();
    }

    private static List<string> CapLines(List<string> lines, int max)
    {
        if (lines.Count <= max) return lines;
        var cut = lines.Take(max).ToList();
        cut[^1] = cut[^1].TrimEnd() + "…";
        return cut;
    }

    private float MeasureBody(Graphics g, ServiceResult r, float cardW)
    {
        switch (r.Status)
        {
            case ResultStatus.Running:
            case ResultStatus.Pending:
                return 48;
            case ResultStatus.Error:
            {
                var lines = Draw.WrapLines(g, string.IsNullOrEmpty(r.Error) ? "请求失败" : r.Error, 14, cardW - 24);
                return 12 + Math.Min(lines.Count, 6) * 20 + 10;
            }
            case ResultStatus.Offline:
            {
                var lines = Draw.WrapLines(g, string.IsNullOrEmpty(r.Error) ? "当前未联网，已跳过在线请求" : r.Error, 14, cardW - 24);
                return 12 + Math.Min(lines.Count, 3) * 20 + 10;
            }
        }

        if (r.Kind == ResultKind.Dictionary && r.Dictionary != null)
        {
            var e = r.Dictionary;
            var lines = new List<string>();
            foreach (var t in e.Translations.Take(8))
                lines.AddRange(Draw.WrapLines(g, t, 15, cardW - 24));
            if (lines.Count == 0 && !string.IsNullOrWhiteSpace(e.Definition))
            {
                foreach (var t in e.Definition.Split('\n').Take(4))
                    lines.AddRange(Draw.WrapLines(g, t, 14, cardW - 24));
            }
            lines = CapLines(lines, 10);
            return 38 + Math.Max(1, lines.Count) * 21 + 10;
        }
        else
        {
            var lines = Draw.WrapLines(g, string.IsNullOrWhiteSpace(r.Text) ? "(空)" : r.Text, 16, cardW - 24);
            var capped = CapLines(lines, 22);
            return 12 + capped.Count * 24 + 12;
        }
    }

    private void Relayout()
    {
        if (_inLayout || !IsHandleCreated) return;
        _inLayout = true;
        try
        {
            var g = MeasureG();
            var p = ThemeManager.Current;
            float w = W;
            float cardW = w - 2 * Edge;

            // 精简显示：划词/取词结果可隐藏原文输入区；语言栏可整体隐藏
            var st = _host.Settings;
            bool sourceVisible = !(st.HideSource && !_inputMode);
            bool langVisible = !st.HideLanguageBar;
            _sourceVisible = sourceVisible;
            _langVisible = langVisible;

            if (sourceVisible)
            {
                // 源文本区高度随内容增长（52–160）：用 TextRenderer 按 TextBox 实际宽度测量，避免与底栏重叠
                var text = _input.Text ?? "";
                var measureText = string.IsNullOrEmpty(text) ? " " : text;
                var inputWidthPx = Math.Max(40, (int)Math.Round((cardW - 24) * S));
                var measured = TextRenderer.MeasureText(measureText, _input.Font, new Size(inputWidthPx, int.MaxValue),
                    TextFormatFlags.WordBreak | TextFormatFlags.TextBoxControl | TextFormatFlags.NoPadding);
                float neededLogical = measured.Height / S + 10;
                _inputH = Math.Clamp(neededLogical, 52, 160);
                _sourceCardH = 12 + _inputH + 40;
                _footerCy = TopBarH + 12 + _inputH + 16;
                _langBarY = TopBarH + _sourceCardH + 9;
            }
            else
            {
                _inputH = 0;
                _sourceCardH = 0;
                _footerCy = TopBarH;
                _langBarY = TopBarH + 6;
            }
            _cardsStartY = langVisible ? _langBarY + TopBarH + 10 : _langBarY + 4;

            // 结果卡
            _cards.Clear();
            float y = _cardsStartY;
            foreach (var r in _results)
            {
                var c = new CardLayout { Result = r, Y = y, Collapsed = _collapsed.Contains(r.ServiceId) };
                if (!c.Collapsed)
                {
                    c.BodyH = MeasureBody(g, r, cardW);
                    c.FooterH = r.Status == ResultStatus.Offline ? 0 : 28;
                    if (r.Kind == ResultKind.Dictionary && r.Dictionary != null)
                    {
                        var lines = new List<string>();
                        foreach (var t in r.Dictionary.Translations.Take(8))
                            lines.AddRange(Draw.WrapLines(g, t, 15, cardW - 24));
                        if (lines.Count == 0 && !string.IsNullOrWhiteSpace(r.Dictionary.Definition))
                        {
                            foreach (var t in r.Dictionary.Definition.Split('\n').Take(4))
                                lines.AddRange(Draw.WrapLines(g, t, 14, cardW - 24));
                        }
                        c.DictLines = CapLines(lines, 10);
                    }
                    else if (r.Status is ResultStatus.Error or ResultStatus.Offline)
                    {
                        var fallback = r.Status == ResultStatus.Offline ? "当前未联网，已跳过在线请求" : "请求失败";
                        var message = string.IsNullOrEmpty(r.Error) ? fallback : r.Error;
                        c.Lines = CapLines(Draw.WrapLines(g, message, 14, cardW - 24), r.Status == ResultStatus.Offline ? 3 : 6);
                    }
                    else if (r.Status == ResultStatus.Success)
                    {
                        c.Lines = CapLines(Draw.WrapLines(g, string.IsNullOrWhiteSpace(r.Text) ? "(空)" : r.Text, 16, cardW - 24), 22);
                    }
                }
                c.H = CardHeaderH + c.BodyH + c.FooterH;
                _cards.Add(c);
                y += c.H + 10;
            }

            _contentH = _results.Count == 0 ? _cardsStartY + 110 : Math.Max(_cardsStartY + 110, y - 10 + 10);

            // 屏幕可用高度
            var anchor = _lastAnchor ?? Cursor.Position;
            var wa = Screen.FromPoint(anchor).WorkingArea;
            float maxLogicalH = Math.Clamp((wa.Height - 40) / S, 400, 780);
            _viewH = Math.Min(_contentH, maxLogicalH);
            _scrollY = Math.Clamp(_scrollY, 0, Math.Max(0, _contentH - _viewH));

            // 子控件：源文本输入框
            _input.Visible = sourceVisible;
            if (sourceVisible)
            {
                int ix = (int)Math.Round((Edge + 12) * S);
                int iy = (int)Math.Round((TopBarH + 12) * S);
                int iw = (int)Math.Round((cardW - 24) * S);
                int ih = (int)Math.Round(_inputH * S);
                _input.SetBounds(ix, iy, iw, ih);
            }

            int cw = (int)Math.Round(w * S);
            int ch = (int)Math.Round(_viewH * S);
            if (ClientSize.Width != cw || ClientSize.Height != ch)
                ClientSize = new Size(cw, ch);

            BuildHits(cardW);
            _layoutValid = true;
        }
        finally
        {
            _inLayout = false;
        }
    }

    private void BuildHits(float cardW)
    {
        _hits.Clear();
        float w = W;
        // 顶栏
        _hits.Add(new Hit(new RectangleF(8, 2, 32, 30), "pin"));
        _hits.Add(new Hit(new RectangleF(w - 38, 2, 34, 30), "close"));
        // 源卡底栏
        if (_sourceVisible)
        {
            _hits.Add(new Hit(new RectangleF(14, _footerCy - 14, 26, 28), "copySource"));
            _hits.Add(new Hit(new RectangleF(44, _footerCy - 14, 28, 28), "stripNewline"));
            _hits.Add(new Hit(new RectangleF(120, _footerCy - 16, 100, 32), "lang-src"));
            _hits.Add(new Hit(new RectangleF(w - 48, _footerCy - 16, 36, 32), "translate"));
        }
        // 语言栏
        if (_langVisible)
        {
            _hits.Add(new Hit(new RectangleF(Edge, _langBarY, w / 2 - 22, TopBarH), "lang-src"));
            _hits.Add(new Hit(new RectangleF(w / 2 - 16, _langBarY + 2, 32, TopBarH - 4), "swap"));
            _hits.Add(new Hit(new RectangleF(w / 2 + 16, _langBarY, w / 2 - 16 - Edge, TopBarH), "lang-tgt"));
        }

        // 卡片（视口坐标）
        foreach (var c in _cards)
        {
            float cy = c.Y - _scrollY;
            if (cy + c.H < _cardsStartY - 4 || cy > _viewH + 4) continue;
            _hits.Add(new Hit(new RectangleF(Edge, cy, cardW, CardHeaderH), "collapse:" + c.Result.ServiceId));
            if (!c.Collapsed)
            {
                float fy = cy + c.H - 15;
                if (c.Result.Status is ResultStatus.Success or ResultStatus.Error)
                {
                    _hits.Add(new Hit(new RectangleF(Edge + 6, fy - 14, 28, 28), "copy:" + c.Result.ServiceId));
                    _hits.Add(new Hit(new RectangleF(Edge + 36, fy - 14, 28, 28), "retry:" + c.Result.ServiceId));
                }
            }
        }
    }

    private void ScrollBy(int delta)
    {
        float max = Math.Max(0, _contentH - _viewH);
        if (max <= 0) return;
        float step = delta > 0 ? 70 : -70;
        float next = Math.Clamp(_scrollY - step, 0, max);
        if (Math.Abs(next - _scrollY) < 0.5f) return;
        _scrollY = next;
        BuildHits(W - 2 * Edge);
        Invalidate();
    }

    private void PositionNear(Point anchor)
    {
        var screen = Screen.FromPoint(anchor);
        var wa = screen.WorkingArea;
        int w = Width, h = Height;
        int ox = (int)(12 * S), oy = (int)(16 * S);
        int x = anchor.X + ox;
        int y = anchor.Y + oy;
        if (x + w > wa.Right) x = anchor.X - w - ox;
        if (y + h > wa.Bottom) y = anchor.Y - h - oy;
        x = Math.Clamp(x, wa.Left, Math.Max(wa.Left, wa.Right - w));
        y = Math.Clamp(y, wa.Top, Math.Max(wa.Top, wa.Bottom - h));
        MoveSilently(x, y);
    }

    private void MoveSilently(int x, int y)
    {
        _suppressPosSave = true;
        try
        {
            if (Left != x || Top != y) Location = new Point(x, y);
        }
        finally
        {
            _suppressPosSave = false;
        }
        _savedX = x;
        _savedY = y;
    }

    /// <summary>记住上次位置：上次位置仍在某个屏幕工作区内可见时直接沿用。</summary>
    private bool TryApplyRememberedPosition()
    {
        var s = _host.Settings;
        if (!s.RememberPosition || s.LastPanelX is not int x || s.LastPanelY is not int y) return false;
        int w = Math.Max(Width, 100), h = Math.Max(Height, 80);
        var rect = new Rectangle(x, y, w, h);
        foreach (var sc in Screen.AllScreens)
        {
            var wa = sc.WorkingArea;
            var inter = Rectangle.Intersect(wa, rect);
            if (inter.Width < 60 || inter.Height < 40) continue;
            int nx = Math.Clamp(x, wa.Left, Math.Max(wa.Left, wa.Right - w));
            int ny = Math.Clamp(y, wa.Top, Math.Max(wa.Top, wa.Bottom - h));
            MoveSilently(nx, ny);
            return true;
        }
        return false;
    }

    private void SavePanelPosition(bool force = false)
    {
        _moveSaveTimer.Stop();
        var s = _host.Settings;
        if (!s.RememberPosition || !Visible) return;
        if (!force && Left == _savedX && Top == _savedY) return;
        _savedX = Left;
        _savedY = Top;
        s.LastPanelX = Left;
        s.LastPanelY = Top;
        _host.SaveSettings();
    }

    private void ClampToScreen()
    {
        var screen = Screen.FromControl(this);
        var wa = screen.WorkingArea;
        int x = Math.Clamp(Left, wa.Left, Math.Max(wa.Left, wa.Right - Width));
        int y = Math.Clamp(Top, wa.Top, Math.Max(wa.Top, wa.Bottom - Height));
        if (x != Left || y != Top) MoveSilently(x, y);
    }

    // ---------------- 输入与键鼠 ----------------

    private void OnInputKeyDown(object? sender, KeyEventArgs e)
    {
        if (e.KeyCode == Keys.Enter && e.Control)
        {
            e.SuppressKeyPress = true;
            RetranslateCurrent();
        }
        else if (e.KeyCode == Keys.Escape)
        {
            e.SuppressKeyPress = true;
            HidePanel();
        }
    }

    private void OnFormKeyDown(object? sender, KeyEventArgs e)
    {
        if (e.KeyCode == Keys.Escape)
        {
            e.SuppressKeyPress = true;
            HidePanel();
        }
        else if (e.KeyCode == Keys.Enter && e.Control)
        {
            e.SuppressKeyPress = true;
            RetranslateCurrent();
        }
    }

    private string HitAt(float x, float y)
    {
        for (int i = _hits.Count - 1; i >= 0; i--)
        {
            if (_hits[i].R.Contains(x, y)) return _hits[i].Action;
        }
        return "";
    }

    private void OnFormMouseMove(object? sender, MouseEventArgs e)
    {
        float s = S;
        float lx = e.X / s, ly = e.Y / s;
        var hit = HitAt(lx, ly);
        if (hit != _hover)
        {
            _hover = hit;
            Invalidate();
        }
        // 顶栏空白处可拖动窗口，给个移动光标提示
        var want = hit.Length > 0 ? Cursors.Hand
            : (ly < TopBarH && lx < W) ? Cursors.SizeAll
            : Cursors.Default;
        if (Cursor != want) Cursor = want;
    }

    private void OnFormMouseDown(object? sender, MouseEventArgs e)
    {
        if (e.Button != MouseButtons.Left) return;
        float s = S;
        float lx = e.X / s, ly = e.Y / s;
        var action = HitAt(lx, ly);
        if (action.Length > 0)
        {
            ExecuteAction(action);
            return;
        }
        // 顶部标题栏空白区域：交给系统进入拖动窗口流程
        if (ly < TopBarH && lx < W)
        {
            _deactivateTimer.Stop();
            NativeMethods.ReleaseCapture();
            NativeMethods.SendMessage(Handle, NativeMethods.WM_NCLBUTTONDOWN, (IntPtr)NativeMethods.HTCAPTION, IntPtr.Zero);
        }
    }

    private void ExecuteAction(string action)
    {
        if (action == "pin")
        {
            _pinned = !_pinned;
            _host.Settings.Pinned = _pinned;
            _host.SaveSettings();
            Invalidate();
        }
        else if (action == "close")
        {
            HidePanel();
        }
        else if (action == "copySource")
        {
            CopyToClipboard(_input.Text);
        }
        else if (action == "stripNewline")
        {
            // 与 pot 的「删除换行」一致：去掉行尾连字符换行，再把连续空白（含换行）合并为空格
            var stripped = Regex.Replace(Regex.Replace(_input.Text, @"-\s+", ""), @"\s+", " ").Trim();
            if (stripped != _input.Text)
            {
                _dynamicTimer.Stop();
                _suppressDynamic = true;
                try
                {
                    _input.Text = stripped;
                    _input.SelectionStart = _input.TextLength;
                    _input.SelectionLength = 0;
                }
                finally { _suppressDynamic = false; }
            }
            if (!string.IsNullOrWhiteSpace(_input.Text)) RetranslateCurrent();
            _input.Focus();
        }
        else if (action == "translate")
        {
            RetranslateCurrent();
        }
        else if (action == "swap")
        {
            var effective = Lang.ResolveSource(_sourceLang, _input.Text);
            var newSource = _targetLang;
            var newTarget = _sourceLang == Lang.Auto ? effective : _sourceLang;
            if (newTarget == newSource) newTarget = Lang.IsChinese(newSource) ? "en" : "zh_cn";
            _sourceLang = newSource;
            _targetLang = newTarget;
            _host.Settings.SourceLanguage = _sourceLang;
            _host.Settings.TargetLanguage = _targetLang;
            _host.SaveSettings();
            Recompute();
            if (!string.IsNullOrWhiteSpace(_input.Text)) RetranslateCurrent();
        }
        else if (action == "lang-src")
        {
            OpenLangPopup(target: false);
        }
        else if (action == "lang-tgt")
        {
            OpenLangPopup(target: true);
        }
        else if (action.StartsWith("collapse:", StringComparison.Ordinal))
        {
            var id = action["collapse:".Length..];
            if (!_collapsed.Remove(id)) _collapsed.Add(id);
            Recompute();
        }
        else if (action.StartsWith("copy:", StringComparison.Ordinal))
        {
            var id = action["copy:".Length..];
            var r = _results.FirstOrDefault(x => x.ServiceId == id);
            if (r != null)
            {
                string text = r.Kind == ResultKind.Dictionary && r.Dictionary != null
                    ? DictionaryToText(r.Dictionary)
                    : r.Text;
                CopyToClipboard(text);
                if (_host.Settings.HideAfterCopy) HidePanel();
            }
        }
        else if (action.StartsWith("retry:", StringComparison.Ordinal))
        {
            var id = action["retry:".Length..];
            _host.Coordinator.ResetHealth(id); // 手动重试立即解除该服务的熔断
            RetranslateCurrent(id);            // 并绕过缓存，向该服务重新请求
        }
    }

    private static string DictionaryToText(DictionaryEntry e)
    {
        var lines = new List<string> { e.Word + (string.IsNullOrWhiteSpace(e.Phonetic) ? "" : $" [{e.Phonetic}]") };
        lines.AddRange(e.Translations);
        return string.Join("\n", lines);
    }

    private void CopyToClipboard(string? text)
    {
        if (string.IsNullOrEmpty(text)) return;
        try
        {
            Clipboard.SetText(text);
        }
        catch (Exception ex)
        {
            Log.Warn("复制失败: " + ex.Message);
        }
    }

    private void OpenLangPopup(bool target)
    {
        if (_langPopup is { Visible: true }) return;
        var items = target
            ? Lang.All.Where(x => x.Code != Lang.Auto)
            : Lang.All;
        var current = target ? _targetLang : _sourceLang;
        var popup = new LangPopup(items, current, Math.Min(190, (int)W - 60));
        _langPopup = popup;
        _suppressAutoHide = true;
        bool picked = false;

        popup.Picked += code =>
        {
            picked = true;
            if (target)
            {
                _targetLang = code;
                _host.Settings.TargetLanguage = code;
            }
            else
            {
                _sourceLang = code;
                _host.Settings.SourceLanguage = code;
            }
            _host.SaveSettings();
            Recompute();
            RetranslateCurrent();
        };

        popup.FormClosed += (_, _) =>
        {
            if (ReferenceEquals(_langPopup, popup)) _langPopup = null;
            _suppressAutoHide = false;
            if (IsDisposed) return;
            if (picked)
            {
                BeginInvoke(new Action(() => { if (Visible) { Activate(); _input.Focus(); } }));
            }
            else if (!_pinned)
            {
                HidePanel();
            }
        };

        float logicalX = target ? W / 2 + 16 : Edge;
        float logicalW = target ? W / 2 - 16 - Edge : W / 2 - 22;
        var pt = PointToScreen(new Point(
            (int)Math.Round(logicalX * S),
            (int)Math.Round((_langBarY + TopBarH + 4) * S)));
        popup.ShowAt(pt);
    }

    private void OnDeactivateTick(object? sender, EventArgs e)
    {
        _deactivateTimer.Stop();
        if (_suppressAutoHide || _pinned) return;
        if (!ContainsFocus && !Focused) HidePanel();
    }

    // ---------------- 绘制 ----------------

    protected override void OnPaint(PaintEventArgs e)
    {
        if (!_layoutValid) Relayout();
        var g = e.Graphics;
        Draw.SetupGraphics(g);
        var p = ThemeManager.Current;
        float s = S;
        g.ScaleTransform(s, s);
        float w = W;
        float cardW = w - 2 * Edge;

        g.Clear(p.Bg);

        // 顶栏
        Draw.PinIcon(g, p.Muted, 24, 16.5f, _pinned);
        Draw.CloseBtn(g, p.Bg, p.Muted, w - 20, 17, _hover == "close");

        // 源文本卡底
        if (_sourceVisible)
        {
            Draw.Fill(g, p.Card1, Edge, TopBarH, cardW, _sourceCardH, 10);
            Draw.CopyIcon(g, _hover == "copySource" ? p.Fg : p.Dim, 27, _footerCy);
            Draw.RemoveNewlineIcon(g, _hover == "stripNewline" ? p.Fg : p.Dim, 58, _footerCy);

            // 源语言胶囊
            float px = 139, pw = 64, ph = 26, py = _footerCy - 13;
            if (w < 350) px = 128;
            if (w > 380) px = w - 211;
            Draw.Outline(g, p.PillBorder, px, py, pw, ph, 13, 1f);
            Draw.LangDot(g, _sourceLang, px + 13, _footerCy);
            Draw.TextC(g, _sourceLang == Lang.Auto ? "自动" : ShortLang(Lang.Name(_sourceLang)), 14, p.Fg, px + 40, _footerCy - 0.3f, pw - 22, ph);

            // 翻译按钮：与 app 图标同款圆角块，文A 为蓝色；底色/描边跟随主题（深色块 / 浅色块）
            float bx = w - 44, by = _footerCy - 16;
            bool th = _hover == "translate";
            Color tbg, tbd, tfg;
            if (p.IsDark)
            {
                tbg = th ? Color.FromArgb(0x3B, 0x3B, 0x3B) : Color.FromArgb(0x2B, 0x2B, 0x2B);
                tbd = th ? Color.FromArgb(0x5E, 0x5E, 0x5E) : Color.FromArgb(0x45, 0x45, 0x45);
                tfg = th ? Lighten(p.Primary) : p.Primary;
            }
            else
            {
                tbg = th ? Color.FromArgb(0xEC, 0xEC, 0xEF) : Color.White;
                tbd = th ? Color.FromArgb(0xB8, 0xB8, 0xBF) : Color.FromArgb(0xD4, 0xD4, 0xD8);
                tfg = th ? ColorUtil.Mix(p.Primary, Color.Black, 0.06f) : ColorUtil.Mix(p.Primary, Color.Black, 0.16f);
            }
            Draw.Fill(g, tbg, bx + 0.5f, by + 0.5f, 31, 31, 7.5f);
            Draw.Outline(g, tbd, bx + 0.5f, by + 0.5f, 31, 31, 7.5f, 1f);
            Draw.TextC(g, "文", 10f, tfg, bx + 12.6f, by + 12.2f, 12f, 12f, true, Draw.UiFont);
            Draw.TextC(g, "A", 12.5f, tfg, bx + 19.8f, by + 20.0f, 12f, 14f, true, Draw.LatinFont);
        }

        // 语言栏
        if (_langVisible)
        {
            Draw.Fill(g, p.Card2, Edge, _langBarY, cardW, TopBarH, 10);
            Draw.LangDot(g, _sourceLang, 22, _langBarY + 17.5f);
            Draw.Text(g, _sourceLang == Lang.Auto ? "自动检测" : Lang.Name(_sourceLang), 15.5f, p.Fg, 32, _langBarY + 8.5f);
            Draw.SwapIcon(g, p.Fg, w / 2f, _langBarY + 17.5f);
            Draw.TextR(g, Lang.Name(_targetLang), 15.5f, p.Fg, w - Edge - 8, _langBarY + 8.5f);
        }

        // 结果卡
        var clip = new RectangleF(0, _cardsStartY - 4, w, Math.Max(0, _viewH - _cardsStartY + 4));
        if (clip.Height > 0)
        {
            var state = g.Save();
            g.SetClip(clip);
            foreach (var c in _cards)
                DrawCard(g, c, p, cardW);
            g.Restore(state);
        }

        // 滚动条
        if (_contentH > _viewH + 1)
        {
            float trackTop = _cardsStartY;
            float trackH = _viewH - _cardsStartY - 4;
            float thumbH = Math.Max(24, trackH * (_viewH / _contentH));
            float maxScroll = Math.Max(1, _contentH - _viewH);
            float thumbY = trackTop + (trackH - thumbH) * (_scrollY / maxScroll);
            Draw.Fill(g, p.PillBorder, w - 6, trackTop, 3, trackH, 1.5f);
            Draw.Fill(g, p.Dim, w - 6, thumbY, 3, thumbH, 1.5f);
        }

        // 空状态提示
        if (_results.Count == 0)
        {
            string hint = !_sourceVisible ? "已隐藏原文，可在设置中关闭「隐藏原文」" : "按 Ctrl+Enter 或点击右下角「文A」按钮";
            Draw.TextC(g, hint, 13, p.Muted, w / 2f, _cardsStartY + 28, cardW - 20, 24);
        }
    }

    private void DrawCard(Graphics g, CardLayout c, Palette p, float cardW)
    {
        var r = c.Result;
        float x = Edge;
        float y = c.Y - _scrollY;
        if (y > _viewH + 4 || y + c.H < _cardsStartY - 4) return;

        // 头部
        Draw.Fill(g, p.Card2, x, y, cardW, CardHeaderH, 10, 10, 0, 0);
        Draw.ServiceBadge(g, r.ServiceName, x + 18, y + 15);
        bool latin = r.ServiceId is ServiceCatalog.OpenAi or ServiceCatalog.Papago || ServiceCatalog.IsCustomId(r.ServiceId);
        Draw.Text(g, r.ServiceName, 14, p.Fg, x + 32, y + 8f, false, latin ? Draw.LatinFont : Draw.UiFont);

        string status = r.Status switch
        {
            ResultStatus.Running => "翻译中",
            ResultStatus.Error => "失败",
            ResultStatus.Offline => "未联网",
            ResultStatus.Success => r.FromCache ? "缓存"
                : r.ElapsedMs >= 1000 ? $"{r.ElapsedMs / 1000.0:0.0}s" : $"{r.ElapsedMs}ms",
            _ => "",
        };
        if (status.Length > 0)
            Draw.TextR(g, status, 12, r.Status == ResultStatus.Error ? p.Error : p.Muted, x + cardW - 28, y + 9.5f);
        Draw.DoubleChevron(g, p.Dim, x + cardW - 15, y + 15, c.Collapsed);

        if (c.Collapsed) return;

        // 主体
        Draw.Fill(g, p.Card1, x, y + CardHeaderH, cardW, c.BodyH, 0, 0, 10, 10);
        float by = y + CardHeaderH;

        if (r.Status is ResultStatus.Running or ResultStatus.Pending)
        {
            Draw.Spinner(g, p.Primary, x + 22, by + 24, _animPhase);
            Draw.Text(g, "翻译中…", 14, p.Muted, x + 38, by + 15.5f);
        }
        else if (r.Status is ResultStatus.Error or ResultStatus.Offline)
        {
            float ty = by + 12;
            var color = r.Status == ResultStatus.Error ? p.Error : p.Muted;
            foreach (var line in c.Lines)
            {
                Draw.Text(g, line, 14, color, x + 12, ty);
                ty += 20;
            }
        }
        else if (r.Kind == ResultKind.Dictionary && r.Dictionary != null)
        {
            var e2 = r.Dictionary;
            bool wordLatin = e2.Word.All(ch => ch < 0x250);
            Draw.Text(g, e2.Word, 18, p.Fg, x + 12, by + 9, true, wordLatin ? Draw.LatinFont : Draw.UiFont);
            if (!string.IsNullOrWhiteSpace(e2.Phonetic))
            {
                var ww = Draw.Measure(g, e2.Word, 18, true, wordLatin ? Draw.LatinFont : Draw.UiFont).Width;
                Draw.Text(g, "/" + e2.Phonetic.Trim('/') + "/", 13, p.Muted, x + 12 + ww + 8, by + 14, false, Draw.LatinFont);
            }
            float ty = by + 38;
            foreach (var line in c.DictLines)
            {
                Draw.Text(g, line, 15, p.Fg, x + 12, ty);
                ty += 21;
            }
        }
        else
        {
            float ty = by + 12;
            foreach (var line in c.Lines)
            {
                Draw.Text(g, line, 16, p.Fg, x + 12, ty);
                ty += 24;
            }
        }

        // 底栏
        if (c.FooterH > 0 && r.Status is ResultStatus.Success or ResultStatus.Error)
        {
            float fy = y + c.H - 15;
            Draw.CopyIcon(g, _hover == "copy:" + r.ServiceId ? p.Fg : p.Dim, x + 20, fy);
            Draw.RetryIcon(g, _hover == "retry:" + r.ServiceId ? p.Fg : p.Dim, x + 50, fy);
        }
    }

    private static string ShortLang(string name)
    {
        if (name.Length <= 4) return name;
        return name switch
        {
            "简体中文" => "简中",
            "繁体中文" => "繁中",
            "葡萄牙语（巴西）" => "葡语",
            "西班牙语" => "西语",
            "阿拉伯语" => "阿语",
            "意大利语" => "意语",
            "乌克兰语" => "乌语",
            "土耳其语" => "土语",
            "印度尼西亚语" => "印尼",
            _ => name[..2],
        };
    }

    private static Color Lighten(Color c) => Color.FromArgb(
        Math.Min(255, c.R + 22), Math.Min(255, c.G + 20), Math.Min(255, c.B + 16));

    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
        ApplyRoundedRegion();
    }

    protected override void OnResize(EventArgs e)
    {
        base.OnResize(e);
        ApplyRoundedRegion();
        if (!_inLayout && IsHandleCreated && _layoutValid) ClampToScreen();
    }

    private void ApplyRoundedRegion()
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
            float r = 10 * S;
            int dia = (int)Math.Round(r * 2);
            var rgn = NativeMethods.CreateRoundRectRgn(0, 0, Width + 1, Height + 1, dia, dia);
            NativeMethods.SetWindowRgn(Handle, rgn, true);
        }
        catch { }
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            CancelCurrent();
            _deactivateTimer.Dispose();
            _animTimer.Dispose();
            _dynamicTimer.Dispose();
            _moveSaveTimer.Dispose();
            DisposeMeasureGraphics();
        }
        base.Dispose(disposing);
    }
}
