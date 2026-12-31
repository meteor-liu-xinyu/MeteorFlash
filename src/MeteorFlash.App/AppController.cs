using System.IO.Pipes;
using System.Text;
using System.Windows.Forms;
using Microsoft.Win32;
using MeteorFlash.App.Services;
using MeteorFlash.App.Views;
using MeteorFlash.Core;
using MeteorFlash.Core.Translation;

namespace MeteorFlash.App;

public sealed class AppController : ApplicationContext, IPanelHost
{
    public SettingsStore Store { get; }
    public AppSettings Settings => Store.Current;
    public TranslationCoordinator Coordinator { get; }
    public PanelForm Panel { get; }
    public ToolbarForm Toolbar { get; }
    public SelectionAssistant Selection { get; }
    public HotkeyManager Hotkeys { get; }
    public TrayService Tray { get; }
    private ConfigForm? _config;
    private CancellationTokenSource? _pipeCts;
    private bool _exiting;
    private string _hotkeyError = "";

    public AppController()
    {
        Store = new SettingsStore();
        Coordinator = new TranslationCoordinator(ResolveModelsDir(), ResolveHostPath(), null, Store.Current.OfflineIdleMinutes)
        {
            // 官方 API 的额度用量变化后立即落盘，避免异常退出导致用量统计丢失
            QuotaChanged = () => Store.Save(),
        };

        Panel = new PanelForm(this);
        Panel.Preload();
        Toolbar = new ToolbarForm();
        Selection = new SelectionAssistant(Toolbar, () => Settings)
        {
            Enabled = Settings.SelectionAssistantEnabled,
        };
        Selection.TranslateRequested += text => Panel.ShowForText(text, Cursor.Position, translate: true);

        Hotkeys = new HotkeyManager();
        Hotkeys.Pressed += OnHotkey;
        RegisterHotkeys();

        Tray = new TrayService(this);
        if (_hotkeyError.Length > 0)
            Tray.ShowBalloon("MeteorFlash", _hotkeyError);

        Selection.Start();
        ApplyAutoStart(Settings.AutoStart);
        StartPipeServer();
        Log.Info("MeteorFlash 已启动");
    }

    /// <summary>开发期兼容：从仓库目录向上查找模型与离线工作进程。</summary>
    private static string? ResolveHostPath()
    {
        var local = Path.Combine(AppContext.BaseDirectory, Core.Offline.OfflineProtocol.HostExeName);
        if (File.Exists(local)) return local;
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        for (int i = 0; i < 7 && dir != null; i++, dir = dir.Parent)
        {
            foreach (var cfg in new[] { "Release", "Debug" })
            {
                var p = Path.Combine(dir.FullName, "src", "MeteorFlash.OfflineHost", "bin", cfg, "net10.0", Core.Offline.OfflineProtocol.HostExeName);
                if (File.Exists(p)) return p;
            }
        }
        return null;
    }

    private static string ResolveModelsDir()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        for (int i = 0; i < 7 && dir != null; i++, dir = dir.Parent)
        {
            var candidate = Path.Combine(dir.FullName, "models");
            if (Directory.Exists(candidate)) return candidate;
        }
        return Path.Combine(AppContext.BaseDirectory, "models");
    }

    // ---------------- 热键 ----------------

    private void RegisterHotkeys()
    {
        var errors = new List<string>();
        if (!Hotkeys.Register(1, Settings.Hotkey, out var e1)) errors.Add($"翻译快捷键（{Settings.Hotkey}）：{e1}");
        Hotkeys.Unregister(2); // 旧版本双热键的遗留 ID
        _hotkeyError = errors.Count > 0 ? string.Join("；", errors) : "";
        if (_hotkeyError.Length > 0) Log.Warn("热键注册失败: " + _hotkeyError);
    }

    private void OnHotkey(int id)
    {
        if (id == 1) _ = TranslateSelectionAsync();
    }

    /// <summary>统一翻译快捷键：有选中文本则划词翻译；没有则打开面板（面板已开时收起）。</summary>
    private async Task TranslateSelectionAsync()
    {
        var anchor = Cursor.Position;
        string text = "";
        try
        {
            // 热键是用户显式触发：优先使用受控 Ctrl+C 读取“实际选中内容”，避免部分应用（尤其 PDF）的 UIA 文本偏移；
            // 终端会跳过 Ctrl+C（中断信号），仍先尝试安全读取。所有路径都受截图工具/排除进程保护并还原剪贴板。
            text = await SelectionReader.ReadSelectedTextAsync(excludedProcesses: Settings.SelectionExcludeProcesses, point: anchor,
                allowCopyFallback: true, preferPdfClipboard: Settings.SelectionPreferClipboardForPdf, clipboardFirst: true);
        }
        catch (Exception ex)
        {
            Log.Warn("热键取词失败: " + ex.Message);
        }

        if (SelectionReader.IsUsableSelection(text))
        {
            Panel.ShowForText(text, anchor, translate: true);
            return;
        }

        if (Panel.Visible)
        {
            Panel.HidePanel();
        }
        else
        {
            Panel.ShowPanel(anchor);
        }
    }

    // ---------------- IPanelHost ----------------

    public void SaveSettings() => Store.Save();

    public void ApplySettingsChanges()
    {
        RegisterHotkeys();
        if (_hotkeyError.Length > 0) Tray.ShowBalloon("热键注册失败", _hotkeyError);
        Selection.Enabled = Settings.SelectionAssistantEnabled;
        if (!Settings.SelectionAssistantEnabled) Selection.HideToolbar();
        Tray.SyncAssistantChecked();
        ApplyAutoStart(Settings.AutoStart);
        Panel.ReloadSettings();
    }

    public void OpenConfig()
    {
        _config ??= new ConfigForm(this);
        _config.ShowSettings();
    }

    public void ExitApp()
    {
        if (_exiting) return;
        _exiting = true;
        try { _pipeCts?.Cancel(); } catch { }
        try { Selection.Dispose(); } catch { }
        try { Hotkeys.Dispose(); } catch { }
        try { _config?.Dispose(); } catch { }
        try { Panel.Dispose(); } catch { }
        try { Toolbar.Dispose(); } catch { }
        try { Tray.Dispose(); } catch { }
        try { Coordinator.Dispose(); } catch { }
        Store.Save();
        Log.Info("MeteorFlash 已退出");
        ExitThread();
    }

    private static void ApplyAutoStart(bool enable)
    {
        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Run", writable: true);
            if (key == null) return;
            if (enable)
            {
                var exe = Environment.ProcessPath ?? "";
                key.SetValue("MeteorFlash", $"\"{exe}\"");
                key.DeleteValue("PotMeteor", throwOnMissingValue: false); // 旧版自启项
            }
            else
            {
                key.DeleteValue("MeteorFlash", throwOnMissingValue: false);
                key.DeleteValue("PotMeteor", throwOnMissingValue: false);
            }
        }
        catch (Exception ex)
        {
            Log.Warn("设置开机自启失败: " + ex.Message);
        }
    }

    // ---------------- 单实例唤醒 ----------------

    private const string PipeName = "MeteorFlash.Activate";

    private void StartPipeServer()
    {
        _pipeCts = new CancellationTokenSource();
        var ct = _pipeCts.Token;
        _ = Task.Run(async () =>
        {
            while (!ct.IsCancellationRequested)
            {
                try
                {
                    using var server = new NamedPipeServerStream(PipeName, PipeDirection.In, 1, PipeTransmissionMode.Byte, PipeOptions.Asynchronous);
                    await server.WaitForConnectionAsync(ct).ConfigureAwait(false);
                    using var reader = new StreamReader(server, Encoding.UTF8);
                    var cmd = await reader.ReadLineAsync().ConfigureAwait(false);
                    if (string.Equals(cmd, "show", StringComparison.OrdinalIgnoreCase))
                    {
                        try
                        {
                            Panel.BeginInvoke(new Action(() => Panel.ShowPanel(Cursor.Position)));
                        }
                        catch { }
                    }
                }
                catch (OperationCanceledException) { break; }
                catch (Exception ex)
                {
                    Log.Warn("单实例管道异常: " + ex.Message);
                    try { await Task.Delay(500, ct).ConfigureAwait(false); } catch { break; }
                }
            }
        });
    }

    public static bool SignalExistingInstance()
    {
        try
        {
            using var client = new NamedPipeClientStream(".", PipeName, PipeDirection.Out);
            client.Connect(600);
            using var writer = new StreamWriter(client, new UTF8Encoding(false)) { AutoFlush = true };
            writer.WriteLine("show");
            return true;
        }
        catch
        {
            return false;
        }
    }

    public void DisposeContext() => ExitApp();
}
