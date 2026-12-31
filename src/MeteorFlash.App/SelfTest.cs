using System.Text;
using System.Windows.Forms;
using MeteorFlash.App.Theme;
using MeteorFlash.Core;
using MeteorFlash.Core.Translation;

namespace MeteorFlash.App;

/// <summary>命令行自检：不启动界面，直接验证在线服务与面板渲染（开发/冒烟用）。</summary>
internal static class SelfTest
{
    public static async Task<int> RunAsync(string[] args)
    {
        Console.OutputEncoding = Encoding.UTF8;
        var mode = args.Length > 1 ? args[1] : "online";
        if (mode == "online")
        {
            var store = new SettingsStore();
            using var coord = new TranslationCoordinator(Path.Combine(AppContext.BaseDirectory, "models"));
            var cfg = store.Current.Services.Where(s => s.Added && s.Enabled && s.Id != ServiceCatalog.Local && s.Id != ServiceCatalog.OpenAi).ToList();
            foreach (var text in new[] { "Hello, world!", "今天天气不错，我们去公园散步吧。" })
            {
                Console.WriteLine($"=== {text}");
                await coord.TranslateAsync(text, Lang.Auto, "zh_cn", cfg, r =>
                {
                    lock (Console.Out)
                    {
                        if (r.Status == ResultStatus.Success)
                            Console.WriteLine($"  [{r.ServiceName}] {r.ElapsedMs}ms  {r.Text.Replace('\n', ' ')}");
                        else if (r.Status == ResultStatus.Error)
                            Console.WriteLine($"  [{r.ServiceName}] FAIL  {r.Error}");
                    }
                }, CancellationToken.None);
            }
            return 0;
        }
        if (mode == "local")
        {
            var store = new SettingsStore();
            using var coord = new TranslationCoordinator(ResolveModels(), ResolveHost(), null, store.Current.OfflineIdleMinutes);
            var localCfg = new List<ServiceConfig> { new() { Id = ServiceCatalog.Local, Enabled = true } };
            foreach (var text in new[] { "The weather is nice today, let's go for a walk in the park.", "Machine translation runs offline on your computer." })
            {
                Console.WriteLine($"=== {text}");
                await coord.TranslateAsync(text, Lang.Auto, "zh_cn", localCfg, r =>
                {
                    if (r.Status == ResultStatus.Success) Console.WriteLine($"  [{r.ServiceName}] {r.ElapsedMs}ms ({r.Kind}) {r.Text}");
                    else if (r.Status == ResultStatus.Error) Console.WriteLine($"  [{r.ServiceName}] FAIL {r.Error}");
                }, CancellationToken.None);
            }
            Console.WriteLine("host=" + coord.Offline.HostExists);
            return 0;
        }
        if (mode == "local-en")
        {
            var store = new SettingsStore();
            using var coord = new TranslationCoordinator(ResolveModels(), ResolveHost(), null, store.Current.OfflineIdleMinutes);
            var localCfg = new List<ServiceConfig> { new() { Id = ServiceCatalog.Local, Enabled = true } };
            foreach (var text in new[] { "今天天气不错，我们去公园散步吧。", "离线翻译不需要网络连接。" })
            {
                Console.WriteLine($"=== {text}");
                await coord.TranslateAsync(text, Lang.Auto, "zh_cn", localCfg, r =>
                {
                    if (r.Status == ResultStatus.Success) Console.WriteLine($"  [{r.ServiceName}] {r.ElapsedMs}ms {r.Text}");
                    else if (r.Status == ResultStatus.Error) Console.WriteLine($"  [{r.ServiceName}] FAIL {r.Error}");
                }, CancellationToken.None);
            }
            return 0;
        }
        if (mode == "dict")
        {
            var dict = new Core.Dictionary.Ecdict();
            Console.WriteLine("installed=" + dict.IsInstalled + " path=" + dict.DbPath);
            if (dict.IsInstalled)
            {
                foreach (var w in new[] { "hello", "running", "world" })
                {
                    var e = dict.Lookup(w);
                    Console.WriteLine(e == null ? $"{w}: <not found>" : $"{w}: [{e.Phonetic}] {string.Join(" | ", e.Translations)}");
                }
            }
            return 0;
        }
        if (mode == "uiaread")
        {
            // 验证 UIA TextPattern 直接读取选区（不再模拟 Ctrl+C）：弹出临时文本框并选中 "world"
            Application.SetHighDpiMode(HighDpiMode.PerMonitorV2);
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            using var f = new Form
            {
                Text = "MeteorFlash UIA 取词自检",
                Width = 420, Height = 160,
                StartPosition = FormStartPosition.CenterScreen,
            };
            var tb = new TextBox
            {
                Text = "Hello world, MeteorFlash!",
                Multiline = true,
                Dock = DockStyle.Fill,
                Font = new Font("Segoe UI", 14f),
            };
            f.Controls.Add(tb);
            f.Shown += (_, _) =>
            {
                tb.Focus();
                tb.Select(6, 5); // "world"
                var text = Services.SelectionReader.ReadFromHandleForTest(tb.Handle);
                Console.WriteLine($"uiaread=[{text}] expected=[world] {(text == "world" ? "OK" : "FAIL")}");
                f.Close();
            };
            Application.Run(f);
            return 0;
        }
        if (mode == "editread")
        {
            // 验证经典 Win32 Edit 控件消息直读选区（EM_GETSEL + WM_GETTEXT，不发键/不碰剪贴板）
            Application.SetHighDpiMode(HighDpiMode.PerMonitorV2);
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            using var f = new Form
            {
                Text = "MeteorFlash Edit 取词自检",
                Width = 420, Height = 160,
                StartPosition = FormStartPosition.CenterScreen,
            };
            var tb = new TextBox
            {
                Text = "Hello world, MeteorFlash!",
                Multiline = true,
                Dock = DockStyle.Fill,
                Font = new Font("Segoe UI", 14f),
            };
            f.Controls.Add(tb);
            f.Shown += (_, _) =>
            {
                tb.Focus();
                tb.Select(6, 5); // "world"
                var text = Services.Win32SelectionReader.ReadFromHandleForTest(tb.Handle);
                Console.WriteLine($"editread=[{text}] expected=[world] {(text == "world" ? "OK" : "FAIL")}");
                f.Close();
            };
            Application.Run(f);
            return 0;
        }
        if (mode == "copyfallback")
        {
            // 验证热键 Ctrl+C 兜底链路：发送模拟 Ctrl+C → 读回选区 → 剪贴板恢复为原内容
            Application.SetHighDpiMode(HighDpiMode.PerMonitorV2);
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            const string sentinel = "MeteorFlash-clipboard-sentinel";
            const string customFormat = "MeteorFlash.Test";
            byte[] marker = { 1, 2, 3, 4 };
            string originalClip = "";
            try
            {
                originalClip = Clipboard.GetText();
                var init = new DataObject();
                init.SetData(DataFormats.UnicodeText, sentinel);
                init.SetData(customFormat, false, new MemoryStream(marker));
                Clipboard.SetDataObject(init, true);
            }
            catch { }
            using var f = new Form
            {
                Text = "MeteorFlash Ctrl+C 兜底自检",
                Width = 420, Height = 160,
                StartPosition = FormStartPosition.CenterScreen,
            };
            var tb = new TextBox
            {
                Text = "Hello world, MeteorFlash!",
                Multiline = true,
                Dock = DockStyle.Fill,
                Font = new Font("Segoe UI", 14f),
            };
            f.Controls.Add(tb);
            var timer = new System.Windows.Forms.Timer { Interval = 40 };
            Task<string>? task = null;
            f.Shown += (_, _) =>
            {
                ForceForeground(f.Handle);
                f.Activate();
                tb.Focus();
                tb.Select(6, 5); // "world"
                if (Interop.NativeMethods.GetForegroundWindow() != f.Handle)
                {
                    Console.WriteLine("copyfallback=SKIP (前台不是测试窗体，未发送按键)");
                    f.Close();
                    return;
                }
                task = Services.SelectionReader.ReadCopyFallbackForTestAsync();
                timer.Start();
            };
            timer.Tick += (_, _) =>
            {
                if (task == null || !task.IsCompleted) return;
                timer.Stop();
                string text = task.IsCompletedSuccessfully ? task.Result : "ERR:" + task.Exception?.GetBaseException().Message;
                string clip = "";
                try { clip = Clipboard.GetText(); } catch { }
                bool customOk = false;
                try
                {
                    var d = Clipboard.GetDataObject();
                    if (d != null && d.GetDataPresent(customFormat, false))
                    {
                        var raw = d.GetData(customFormat, false);
                        byte[]? bytes = raw switch
                        {
                            MemoryStream ms => ms.ToArray(),
                            byte[] b => b,
                            _ => null,
                        };
                        customOk = bytes != null && bytes.AsSpan().SequenceEqual(marker);
                    }
                }
                catch { }
                bool ok = text == "world" && clip == sentinel && customOk;
                Console.WriteLine($"copyfallback=[{text}] expected=[world] clipboardRestored=[{clip == sentinel}] customFormatKept=[{customOk}] {(ok ? "OK" : "FAIL")}");
                f.Close();
            };
            Application.Run(f);
            timer.Dispose();
            try
            {
                if (originalClip.Length > 0) Clipboard.SetText(originalClip);
                else Clipboard.Clear();
            }
            catch { }
            return 0;
        }
        if (mode == "config")
        {
            // 设置窗冒烟 + 渲染：逐页构造并截图，验证不会空引用、版式正常
            var outDir = args.Length > 2 ? args[2] : ".";
            var which = args.Length > 3 ? args[3] : "all";
            var theme = args.Length > 4 ? args[4] : "dark";
            Directory.CreateDirectory(outDir);
            Application.SetHighDpiMode(HighDpiMode.PerMonitorV2);
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);

            var store = new SettingsStore();
            store.Current.Theme = theme;
            ThemeManager.Apply(theme);
            var host = new RenderHost(store);
            using var form = new Views.ConfigForm(host);
            form.CreateControl();
            var pages = which == "all"
                ? new[] { "general", "services", "selection", "offline", "hotkeys", "about" }
                : new[] { which };
            form.Opacity = 0; // 离屏渲染：不打扰桌面，但仍走真实句柄与布局
            form.ShowInTaskbar = false;
            form.Show();
            var notches = args.Length > 5 && int.TryParse(args[5], out var n) ? n : 0;
            foreach (var page in pages)
            {
                // 支持 "service:<服务id>" 渲染服务配置二级页，"manage:builtin|custom" 渲染服务管理页
                if (page.StartsWith("service:", StringComparison.Ordinal))
                {
                    form.ShowPageInternal("services");
                    form.ShowServiceDetailForTest(page["service:".Length..]);
                }
                else if (page.StartsWith("manage:", StringComparison.Ordinal))
                {
                    form.ShowPageInternal("services");
                    form.ShowServiceManagerForTest(page["manage:".Length..]);
                }
                else
                {
                    form.ShowPageInternal(page);
                }
                Application.DoEvents();
                if (notches != 0)
                {
                    form.ScrollPageForTest(notches);
                    Application.DoEvents();
                }
                using var bmp = new Bitmap(form.Width, form.Height);
                form.DrawToBitmap(bmp, new Rectangle(0, 0, form.Width, form.Height));
                var safe = page.Replace(':', '-');
                var path = Path.Combine(outDir, $"config-{safe}-{theme}.png");
                bmp.Save(path);
                Console.WriteLine($"rendered {page} {form.Width}x{form.Height} -> {path}");
            }
            form.Hide();
            return 0;
        }
        if (mode == "tray")
        {
            // 渲染托盘右键菜单：验证 pot 风格配色、圆角、开关项
            var outPath = args.Length > 2 ? args[2] : "tray-menu.png";
            var theme = args.Length > 3 ? args[3] : "dark";
            var hoverIdx = args.Length > 4 && int.TryParse(args[4], out var hi) ? hi : -1;
            Application.SetHighDpiMode(HighDpiMode.PerMonitorV2);
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            ThemeManager.Apply(theme);
            var items = new List<Views.TrayMenuForm.Item>
            {
                new() { Text = "打开面板" },
                new() { Text = "设置" },
                new() { Text = "划词助手", Toggle = true },
                new() { IsSeparator = true },
                new() { Text = "退出" },
            };
            using var menu = new Views.TrayMenuForm(items);
            bool screenCapture = args.Length > 5 && args[5] == "screen"; // 截真实屏幕（含 DWM 圆角/边框）验证角部
            menu.Opacity = screenCapture ? 1.0 : 0.01; // 离屏渲染不打扰桌面
            menu.ShowAt(new Point(1400, 900));
            if (hoverIdx >= 0) menu.SetHoverForTest(hoverIdx);
            Application.DoEvents();
            using var bmp = new Bitmap(menu.Width, menu.Height);
            if (screenCapture)
            {
                for (int i = 0; i < 6; i++) { Application.DoEvents(); Thread.Sleep(40); }
                using var sg = Graphics.FromImage(bmp);
                sg.CopyFromScreen(menu.Location, Point.Empty, menu.Size);
            }
            else
            {
                menu.DrawToBitmap(bmp, new Rectangle(0, 0, menu.Width, menu.Height));
            }
            bmp.Save(outPath);
            Console.WriteLine($"rendered tray menu {menu.Width}x{menu.Height} @{menu.Location} -> {outPath}");
            menu.Close();
            return 0;
        }
        if (mode == "toolbar")
        {
            // 渲染划词工具条：验证尺寸/配色/图标
            var outPath = args.Length > 2 ? args[2] : "toolbar.png";
            var theme = args.Length > 3 ? args[3] : "dark";
            Application.SetHighDpiMode(HighDpiMode.PerMonitorV2);
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            ThemeManager.Apply(theme);
            using var tb = new Views.ToolbarForm();
            tb.ShowAt(new Rectangle(100, 100, 160, 22), new Point(100, 100));
            Application.DoEvents();
            using var bmp = new Bitmap(tb.Width, tb.Height);
            tb.DrawToBitmap(bmp, new Rectangle(0, 0, tb.Width, tb.Height));
            bmp.Save(outPath);
            Console.WriteLine($"rendered toolbar {tb.Width}x{tb.Height} @{(tb.Location)} -> {outPath}");
            tb.Hide();
            return 0;
        }
        if (mode == "render")
        {
            var outPath = args.Length > 2 ? args[2] : "panel.png";
            var theme = args.Length > 3 ? args[3] : "dark";
            var text = args.Length > 4 ? args[4] : "Hello World";
            Application.SetHighDpiMode(HighDpiMode.PerMonitorV2);
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);

            var store = IsolatedStore();
            store.Current.Theme = theme;
            // 可选第 6 参数：compact（隐藏原文+语言栏）、hideSource、hideLang、remember（记住位置 60,60）
            var opts = args.Length > 5 ? args[5] : "";
            if (opts.Contains("compact", StringComparison.OrdinalIgnoreCase))
            {
                store.Current.HideSource = true;
                store.Current.HideLanguageBar = true;
            }
            if (opts.Contains("remember", StringComparison.OrdinalIgnoreCase))
            {
                store.Current.RememberPosition = true;
                store.Current.LastPanelX = 60;
                store.Current.LastPanelY = 60;
            }
            if (opts.Contains("offline", StringComparison.OrdinalIgnoreCase))
                NetworkStatus.ProbeOverride = () => false; // 模拟断网：在线服务应显示「未联网」且不发请求
            if (opts.Contains("opacity", StringComparison.OrdinalIgnoreCase))
                store.Current.PanelOpacity = 70; // 半透明面板自检
            var host = new RenderHost(store);
            using var panel = new Views.PanelForm(host);
            panel.ShowForText(text, new Point(100, 100), translate: true);
            // 等待结果返回
            int waited = 0;
            while (waited < 8000)
            {
                Application.DoEvents();
                Thread.Sleep(100);
                waited += 100;
                if (waited >= 600 && !panel.IsBusy) break;
            }
            panel.ReloadSettings();
            using var bmp = new Bitmap(panel.Width, panel.Height);
            if (opts.Contains("screen", StringComparison.OrdinalIgnoreCase))
            {
                // 截取真实屏幕（含分层窗口透明度效果）
                using var sg = Graphics.FromImage(bmp);
                sg.CopyFromScreen(panel.Location, Point.Empty, panel.Size);
            }
            else
            {
                panel.DrawToBitmap(bmp, new Rectangle(0, 0, panel.Width, panel.Height));
            }
            bmp.Save(outPath);
            Console.WriteLine($"rendered {panel.Width}x{panel.Height} @{panel.Location} opacity={panel.Opacity:0.00} opts={opts} -> {outPath}");
            NetworkStatus.ProbeOverride = null;
            return 0;
        }
        if (mode == "dynamic")
        {
            // 动态翻译冒烟：面板打开后不按键，直接改输入文本，应自动触发翻译
            Application.SetHighDpiMode(HighDpiMode.PerMonitorV2);
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            ThemeManager.Apply("dark");
            var store = IsolatedStore();
            store.Current.DynamicTranslate = true;
            var host = new RenderHost(store);
            using var panel = new Views.PanelForm(host);
            panel.ShowPanel(new Point(200, 200));
            panel.SimulateInputForTest("Good morning, how are you today?");
            int waited = 0;
            while (waited < 6000)
            {
                Application.DoEvents();
                Thread.Sleep(100);
                waited += 100;
                if (waited >= 1200 && !panel.IsBusy) break;
            }
            Console.WriteLine("dynamic " + panel.SummaryForTest());
            panel.HidePanel();
            return 0;
        }
        Console.WriteLine("usage: MeteorFlash.App --selftest online|dict|render <out.png> [dark|light] [text]");
        return 1;
    }

    /// <summary>自检用独立配置，避免面板自动保存把测试开关写进用户真实设置。</summary>
    private static SettingsStore IsolatedStore()
    {
        var dir = Path.Combine(Path.GetTempPath(), "MeteorFlash-selftest", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        return new SettingsStore(Path.Combine(dir, "settings.json"));
    }

    /// <summary>自检/测试辅助：把窗体强行切到前台（后台进程直接 SetForegroundWindow 会被前台锁阻止）。</summary>
    private static void ForceForeground(IntPtr hwnd)
    {
        try
        {
            var fg = Interop.NativeMethods.GetForegroundWindow();
            uint fgTid = fg != IntPtr.Zero ? Interop.NativeMethods.GetWindowThreadProcessId(fg, out _) : 0;
            uint curTid = Interop.NativeMethods.GetCurrentThreadId();
            bool attached = fgTid != 0 && fgTid != curTid && Interop.NativeMethods.AttachThreadInput(curTid, fgTid, true);
            Interop.NativeMethods.BringWindowToTop(hwnd);
            Interop.NativeMethods.SetForegroundWindow(hwnd);
            if (attached) Interop.NativeMethods.AttachThreadInput(curTid, fgTid, false);
        }
        catch { }
    }

    private static string ResolveModels()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        for (int i = 0; i < 7 && dir != null; i++, dir = dir.Parent)
        {
            var p = Path.Combine(dir.FullName, "models");
            if (Directory.Exists(p)) return p;
        }
        return Path.Combine(AppContext.BaseDirectory, "models");
    }

    private static string? ResolveHost()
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

    private sealed class RenderHost : Views.IPanelHost
    {
        public SettingsStore Store { get; }
        public AppSettings Settings => Store.Current;
        public TranslationCoordinator Coordinator { get; }

        public RenderHost(SettingsStore store)
        {
            Store = store;
            Coordinator = new TranslationCoordinator(ResolveModels(), ResolveHost(), null, Store.Current.OfflineIdleMinutes);
        }

        public void SaveSettings() { }
        public void ApplySettingsChanges() { }
        public void OpenConfig() { }
        public void ExitApp() { }
    }
}
