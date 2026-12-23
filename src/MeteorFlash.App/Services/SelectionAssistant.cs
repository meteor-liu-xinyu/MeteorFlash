using System.Windows.Forms;
using MeteorFlash.App.Views;
using MeteorFlash.Core;

namespace MeteorFlash.App.Services;

/// <summary>划词助手状态机：手势 → 取词 → 显示工具条 → 点击后请求翻译。</summary>
public sealed class SelectionAssistant : IDisposable
{
    // 专用的隐藏消息控件：不依赖 PanelForm 是否已显示过（否则首次开面板前句柄未创建，钩子事件全被丢弃）
    private readonly Control _ui;
    private readonly ToolbarForm _toolbar;
    private readonly Func<AppSettings> _settings;
    private readonly MouseHook _hook;
    private readonly GestureDetector _gesture = new();
    private readonly System.Windows.Forms.Timer _pendingTimer;

    private int _triggerX, _triggerY;
    private string _pendingText = "";
    private string _lastText = "";
    private long _lastTriggerShownTick;
    private CancellationTokenSource? _readCts;
    private bool _disposed;

    public bool Enabled { get; set; } = true;

    public event Action<string>? TranslateRequested;

    public SelectionAssistant(ToolbarForm toolbar, Func<AppSettings> settings)
    {
        _toolbar = toolbar;
        _settings = settings;
        _ui = new Control();
        _ = _ui.Handle;
        _hook = new MouseHook();
        _hook.MouseEvent += OnHookEvent;

        _pendingTimer = new System.Windows.Forms.Timer { Interval = 70 };
        _pendingTimer.Tick += OnPendingTick;

        _toolbar.Clicked += OnToolbarClicked;
    }

    public void Start()
    {
        // 用系统双击参数
        var size = SystemInformation.DoubleClickSize;
        _gesture.DoubleClickTimeMs = SystemInformation.DoubleClickTime;
        _gesture.DoubleClickDistance = Math.Max(size.Width, size.Height);
        if (!_hook.Start())
            Log.Warn("鼠标钩子启动失败，划词助手不可用");
    }

    private void OnHookEvent(MouseHookEvent ev)
    {
        if (_disposed || _ui.IsDisposed || !_ui.IsHandleCreated) return;
        try { _ui.BeginInvoke(new Action(() => HandleMouse(ev))); }
        catch { }
    }

    private void HandleMouse(MouseHookEvent ev)
    {
        if (_toolbar.Visible)
        {
            bool isDown = ev.Kind is MouseEventKind.LeftDown or MouseEventKind.RightDown;
            if (ev.Kind == MouseEventKind.Wheel)
            {
                HideToolbar();
                return;
            }
            if (isDown)
            {
                var bounds = _toolbar.Bounds;
                if (bounds.Contains(ev.X, ev.Y)) return; // 点击工具条本身
                HideToolbar();
                // 不 return：这次点击可能是新的选词起点
            }
        }

        if (!Enabled || ev.OwnWindow || ev.Injected) return;

        var s = _settings();
        // 截图 / 标注类窗口或无边框置顶覆盖层上不响应划词手势
        if (!SelectionGuard.IsSafeForeground(s.SelectionExcludeProcesses)) return;
        switch (ev.Kind)
        {
            case MouseEventKind.LeftDown:
            {
                var g = _gesture.OnLeftDown(ev.X, ev.Y, ev.TimeMs, ev.Shift);
                if (g == GestureKind.DoubleClick && s.SelectionTriggerDoubleClick)
                    TriggerPick(ev.X, ev.Y);
                break;
            }
            case MouseEventKind.LeftUp:
            {
                var g = _gesture.OnLeftUp(ev.X, ev.Y, ev.TimeMs);
                // Shift+点击会扩展/修改已有选区，沿用「拖选」开关触发取词
                if (g is GestureKind.DragSelect or GestureKind.ShiftClick && s.SelectionTriggerDrag)
                    TriggerPick(ev.X, ev.Y);
                break;
            }
        }
    }

    private void TriggerPick(int x, int y)
    {
        _triggerX = x;
        _triggerY = y;
        _pendingTimer.Stop();
        _readCts?.Cancel();
        _readCts?.Dispose();
        _readCts = null;
        _pendingTimer.Start();
    }

    private void OnPendingTick(object? sender, EventArgs e)
    {
        _pendingTimer.Stop();
        // 70ms 后前台可能已从截图选区变成截图编辑器：再次校验，避免向截图工具发取词按键
        if (!SelectionGuard.IsSafeForeground(_settings().SelectionExcludeProcesses)) return;
        _readCts?.Cancel();
        _readCts?.Dispose();
        // 兼容模式下 Ctrl+C 兜底需要额外的等待时间（复制 + 读回 + 还原剪贴板）
        var timeoutMs = _settings().SelectionCompatibilityMode ? 2500 : 900;
        var cts = new CancellationTokenSource(TimeSpan.FromMilliseconds(timeoutMs));
        _readCts = cts;
        int x = _triggerX, y = _triggerY;

        _ = Task.Run(async () =>
        {
            // 与取词并行：向 UI Automation 要选区包围盒（拿不到就回退鼠标坐标）
            var boundsTask = SelectionBounds.TryGetAsync(550);
            string text;
            try
            {
                // 默认只走无副作用的安全读取（UIA TextPattern / Win32 Edit 消息）；
                // 用户显式开启兼容模式后，安全读取失败时才允许受控 Ctrl+C 兜底（仍受 SelectionGuard 与排除进程约束）
                var settings = _settings();
                var allowClipboard = settings.SelectionCompatibilityMode ||
                    (settings.SelectionPreferClipboardForPdf && PdfViewerDetector.IsPdfViewerForeground());
                text = await SelectionReader.ReadSelectedTextAsync(cts.Token, settings.SelectionExcludeProcesses,
                    new System.Drawing.Point(x, y), allowCopyFallback: allowClipboard,
                    preferPdfClipboard: settings.SelectionPreferClipboardForPdf).ConfigureAwait(false);
            }
            catch { text = ""; }
            Rectangle? selRect = null;
            try { selRect = await boundsTask.ConfigureAwait(false); } catch { }
            if (cts.IsCancellationRequested) return;
            try
            {
                _ui.BeginInvoke(new Action(() => OnSelectionRead(text, x, y, selRect)));
            }
            catch { }
        });
    }

    private void OnSelectionRead(string text, int x, int y, Rectangle? selRect)
    {
        if (!SelectionReader.IsUsableSelection(text)) return;
        var now = Environment.TickCount64;
        // 相同文本短时间内不重复弹（双击/拖选交叠时）
        if (text == _lastText && now - _lastTriggerShownTick < 2500) return;
        _lastText = text;
        _lastTriggerShownTick = now;
        _pendingText = text;
        _toolbar.ShowAt(selRect, new Point(x, y));
    }

    private void OnToolbarClicked()
    {
        var text = _pendingText;
        if (!SelectionReader.IsUsableSelection(text)) return;
        _gesture.Reset();
        TranslateRequested?.Invoke(text);
    }

    public void HideToolbar() => _toolbar.HideToolbar();

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        _pendingTimer.Stop();
        _pendingTimer.Dispose();
        _readCts?.Cancel();
        _readCts?.Dispose();
        _toolbar.Clicked -= OnToolbarClicked;
        _hook.MouseEvent -= OnHookEvent;
        _hook.Dispose();
        try { _ui.Dispose(); } catch { }
    }
}
