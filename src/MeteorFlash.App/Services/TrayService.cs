using System.Drawing;
using System.Reflection;
using System.Windows.Forms;
using MeteorFlash.App.Views;
using MeteorFlash.Core;

namespace MeteorFlash.App.Services;

public sealed class TrayService : IDisposable
{
    private readonly NotifyIcon _icon;
    private readonly AppController _app;
    private TrayMenuForm? _menu;

    public TrayService(AppController app)
    {
        _app = app;
        _icon = new NotifyIcon
        {
            Text = "MeteorFlash 翻译",
            Icon = LoadIcon(),
            Visible = true,
        };
        // 左键：打开/切换翻译面板；右键：自定义 pot 风格菜单
        _icon.MouseClick += (_, e) =>
        {
            if (e.Button == MouseButtons.Left)
            {
                if (CloseMenu()) return;
                app.Panel.ShowPanel(Cursor.Position);
            }
            else if (e.Button == MouseButtons.Right)
            {
                ToggleMenu();
            }
        };
    }

    private bool CloseMenu()
    {
        var m = _menu;
        _menu = null;
        if (m != null && !m.IsDisposed)
        {
            try { m.Close(); } catch { }
            return true;
        }
        return false;
    }

    private void ToggleMenu()
    {
        if (CloseMenu()) return;
        var s = _app.Settings;
        var items = new List<TrayMenuForm.Item>
        {
            new() { Text = "打开面板", Action = () => _app.Panel.ShowPanel(Cursor.Position) },
            new() { Text = "设置", Action = () => _app.OpenConfig() },
            new() { Text = "划词助手", Toggle = s.SelectionAssistantEnabled, Action = ToggleAssistant },
            new() { IsSeparator = true },
            new() { Text = "退出", Action = () => _app.ExitApp() },
        };

        var menu = new TrayMenuForm(items);
        _menu = menu;
        menu.FormClosed += (_, _) =>
        {
            if (ReferenceEquals(_menu, menu)) _menu = null;
            menu.Dispose();
        };
        menu.ShowAt(Cursor.Position);
    }

    private void ToggleAssistant()
    {
        var s = _app.Settings;
        s.SelectionAssistantEnabled = !s.SelectionAssistantEnabled;
        _app.Selection.Enabled = s.SelectionAssistantEnabled;
        if (!s.SelectionAssistantEnabled) _app.Selection.HideToolbar();
        _app.SaveSettings();
    }

    public void ShowBalloon(string title, string text, ToolTipIcon icon = ToolTipIcon.Warning)
    {
        try { _icon.ShowBalloonTip(2500, title, text, icon); } catch { }
    }

    /// <summary>设置窗里可能改了「划词助手」开关；关闭残留菜单，下次打开读取最新状态。</summary>
    public void SyncAssistantChecked()
    {
        CloseMenu();
    }

    private static Icon LoadIcon()
    {
        try
        {
            var asm = Assembly.GetExecutingAssembly();
            var name = asm.GetManifestResourceNames().FirstOrDefault(n => n.EndsWith("app.ico", StringComparison.OrdinalIgnoreCase));
            if (name != null)
            {
                using var s = asm.GetManifestResourceStream(name);
                if (s != null) return new Icon(s);
            }
        }
        catch (Exception ex)
        {
            Log.Warn("加载图标失败: " + ex.Message);
        }
        return SystemIcons.Application;
    }

    public void Dispose()
    {
        CloseMenu();
        _icon.Visible = false;
        _icon.Dispose();
    }
}
