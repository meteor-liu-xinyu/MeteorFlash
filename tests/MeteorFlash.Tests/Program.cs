using MeteorFlash.Core;
using MeteorFlash.Core.Dictionary;
using MeteorFlash.Core.Security;
using MeteorFlash.Core.Translation;
using MeteorFlash.OfflineHost;
using MeteorFlash.App.Views;
using MeteorFlash.App.Services;
using Microsoft.Data.Sqlite;

namespace MeteorFlash.Tests;

/// <summary>无第三方测试框架的轻量测试运行器：dotnet run --project tests/MeteorFlash.Tests</summary>
internal static class Program
{
    private static int _passed;
    private static int _failed;
    private static readonly List<string> Failures = new();

    private static void Check(bool cond, string name, string? detail = null)
    {
        if (cond) { _passed++; return; }
        _failed++;
        Failures.Add(name + (detail != null ? ": " + detail : ""));
        Console.WriteLine("  FAIL " + name + (detail != null ? ": " + detail : ""));
    }

    private static void Eq<T>(T actual, T expected, string name) =>
        Check(EqualityComparer<T>.Default.Equals(actual, expected), name, $"expected={expected} actual={actual}");

    [STAThread]
    private static int Main()
    {
        Console.OutputEncoding = System.Text.Encoding.UTF8;
        TestGesture();
        TestSelectionGuard();
        TestLanguage();
        TestSettings();
        TestServiceManagement();
        TestApiKeyServices();
        TestServiceQuota();
        TestPanelForm();
        TestOpacitySlider();
        TestNetworkOfflineSkip();
        TestHotkeyParse();
        TestTokenizer();
        TestEscaping();
        TestSecretProtection();
        TestHealthAndCache();

        Console.WriteLine($"\n{_passed} passed, {_failed} failed");
        if (_failed > 0)
        {
            Console.WriteLine("Failures:");
            foreach (var f in Failures) Console.WriteLine("  - " + f);
        }
        return _failed == 0 ? 0 : 1;
    }

    private static void TestGesture()
    {
        Console.WriteLine("[GestureDetector]");
        var g = new GestureDetector { DragThreshold = 5, MinDragDurationMs = 40, DoubleClickTimeMs = 500, DoubleClickDistance = 4 };
        Eq(g.OnLeftDown(100, 100, 1000), GestureKind.None, "down");
        Eq(g.OnLeftUp(100, 100, 1020), GestureKind.None, "simple click is not drag");
        g.Reset();
        Eq(g.OnLeftDown(100, 100, 2000), GestureKind.None, "drag down");
        Eq(g.OnLeftUp(120, 100, 2060), GestureKind.DragSelect, "drag select");
        g.Reset();
        Eq(g.OnLeftDown(100, 100, 3000), GestureKind.None, "short drag down");
        Eq(g.OnLeftUp(120, 100, 3010), GestureKind.None, "short drag ignored");

        var d = new GestureDetector { DoubleClickTimeMs = 500, DoubleClickDistance = 4 };
        Eq(d.OnLeftDown(50, 50, 1000), GestureKind.None, "dbl first down");
        Eq(d.OnLeftUp(50, 50, 1040), GestureKind.None, "dbl first up");
        Eq(d.OnLeftDown(50, 51, 1100), GestureKind.DoubleClick, "double click detected");
        Eq(d.OnLeftUp(50, 51, 1140), GestureKind.None, "second up suppressed");

        var far = new GestureDetector { DoubleClickTimeMs = 500, DoubleClickDistance = 4 };
        Eq(far.OnLeftDown(50, 50, 1000), GestureKind.None, "far first down");
        Eq(far.OnLeftUp(50, 50, 1040), GestureKind.None, "far first up");
        Eq(far.OnLeftDown(80, 50, 1100), GestureKind.None, "far second down not double");

        // Shift+点击扩展选区：按点击触发，不按拖选/双击误判
        var sc = new GestureDetector { DragThreshold = 5, MinDragDurationMs = 40, DoubleClickTimeMs = 500, DoubleClickDistance = 4 };
        Eq(sc.OnLeftDown(100, 100, 1000, shift: true), GestureKind.None, "shift down");
        Eq(sc.OnLeftUp(100, 100, 1050), GestureKind.ShiftClick, "shift click extends selection");
        sc.Reset();
        Eq(sc.OnLeftDown(100, 100, 2000, shift: true), GestureKind.None, "shift drag down");
        Eq(sc.OnLeftUp(120, 100, 2060), GestureKind.DragSelect, "shift drag stays drag");

        var sd = new GestureDetector { DoubleClickTimeMs = 500, DoubleClickDistance = 4 };
        Eq(sd.OnLeftDown(50, 50, 1000), GestureKind.None, "shift dbl base down");
        Eq(sd.OnLeftUp(50, 50, 1040), GestureKind.None, "shift dbl base up");
        Eq(sd.OnLeftDown(50, 50, 1100, shift: true), GestureKind.None, "shift suppresses double click");
        Eq(sd.OnLeftUp(50, 50, 1140), GestureKind.ShiftClick, "shift click after recent click");
    }

    private static void TestSelectionGuard()
    {
        Console.WriteLine("[SelectionGuard]");
        Check(SelectionGuard.IsExcluded("Snipaste", "Qt5QWindowToolSaveBits"), "snipaste process excluded");
        Check(SelectionGuard.IsExcluded("snipaste.exe", ""), "process name with .exe excluded");
        Check(SelectionGuard.IsExcluded("ShareX", ""), "sharex excluded");
        Check(SelectionGuard.IsExcluded("SnippingTool", ""), "snipping tool excluded");
        Check(SelectionGuard.IsExcluded("ScreenClippingHost", ""), "screen clipping host excluded");
        Check(SelectionGuard.IsExcluded("pot", "ScreenClippingHostThumbnail"), "screen clipping class hint excluded");
        Check(SelectionGuard.IsExcluded("notepad", "Notepad", null) == false, "notepad allowed");
        Check(SelectionGuard.IsExcluded("WeChat", "WeChatMainWndForPC", null) == false, "chat app allowed");
        Check(SelectionGuard.IsExcluded("keepass", "", new[] { "KeePass" }), "user excluded process honored");
        Check(SelectionGuard.IsExcluded("notepad", "", new[] { "keepass", "MeteorFlash" }) == false, "user excluded list does not over-block");
        Check(SelectionGuard.IsExcluded("MeteorFlash", "", null), "own process excluded");
        Check(SelectionGuard.IsExcluded("pixpin", "", null), "pixpin excluded case-insensitive");
        Check(!SelectionGuard.IsSafeWindow(IntPtr.Zero, null), "zero foreground window fails closed");
        // PDF 阅读器识别：已知阅读器 / 窗口标题含 .pdf 的浏览器或 WPS 走剪贴板优先路径
        Check(PdfViewerDetector.IsPdfViewer("msedge", "paper.pdf - Microsoft Edge", "Chrome_WidgetWin_1"), "edge pdf detected");
        Check(PdfViewerDetector.IsPdfViewer("chrome", "paper.pdf - Google Chrome", "Chrome_WidgetWin_1"), "chrome pdf detected");
        Check(PdfViewerDetector.IsPdfViewer("wps", "paper.pdf - WPS Office", "WPSFrame"), "wps pdf detected");
        Check(PdfViewerDetector.IsPdfViewer("AcroRd32", "document - Adobe Acrobat Reader", "AcrobatSDIWindow"), "acrobat detected");
        Check(PdfViewerDetector.IsPdfViewer("SumatraPDF", "document - SumatraPDF", "SUMATRA_PDF_FRAME"), "sumatrapdf detected");
        Check(!PdfViewerDetector.IsPdfViewer("msedge", "GitHub - Microsoft Edge", "Chrome_WidgetWin_1"), "normal web page not pdf");
        Check(!PdfViewerDetector.IsPdfViewer("notepad", "notes.txt - Notepad", "Notepad"), "notepad not pdf");
        Check(ClipboardCopyFallback.IsTerminalProcess("WindowsTerminal"), "Windows Terminal detected");
        Check(ClipboardCopyFallback.IsTerminalProcess("pwsh.exe"), "pwsh detected as terminal");
        Check(!ClipboardCopyFallback.IsTerminalProcess("msedge"), "edge is not terminal");

        // 经典 Edit 控件直读的类名白名单（含 WinForms/Delphi 子类；RichEdit/ComboBox 不走该路径）
        Check(Win32SelectionReader.IsEditClassName("Edit"), "edit class exact");
        Check(Win32SelectionReader.IsEditClassName("WindowsForms10.EDIT.app.0.141b42b_r6_ad1"), "winforms textbox class");
        Check(Win32SelectionReader.IsEditClassName("TEdit"), "delphi edit class");
        Check(!Win32SelectionReader.IsEditClassName("RichEdit20W"), "richedit not treated as edit");
        Check(!Win32SelectionReader.IsEditClassName("ComboBox"), "combobox not treated as edit");
        Check(!Win32SelectionReader.IsEditClassName(""), "empty class rejected");
    }

    private static void TestLanguage()
    {
        Console.WriteLine("[Language]");
        Eq(LanguageDetector.Detect("Hello world"), "en", "detect en");
        Eq(LanguageDetector.Detect("今天天气不错"), "zh_cn", "detect zh");
        Eq(LanguageDetector.Detect("こんにちは"), "ja", "detect ja");
        Eq(LanguageDetector.Detect("안녕하세요"), "ko", "detect ko");
        Eq(LanguageDetector.Detect("Привет мир"), "ru", "detect ru");
        Eq(LanguageDetector.Detect("123 !!"), Lang.Auto, "detect none");

        Eq(LanguageDetector.IsWordOrPhrase("hello"), true, "word hello");
        Eq(LanguageDetector.IsWordOrPhrase("running"), true, "word running");
        Eq(LanguageDetector.IsWordOrPhrase("hello world"), true, "phrase 2 words");
        Eq(LanguageDetector.IsWordOrPhrase("one two three four"), false, "4 words false");
        Eq(LanguageDetector.IsWordOrPhrase("你好"), true, "cjk 2");
        Eq(LanguageDetector.IsWordOrPhrase("你好世界啊"), false, "cjk 5 false");
        Eq(LanguageDetector.IsWordOrPhrase("This is a whole sentence."), false, "sentence false");
        Eq(LanguageDetector.IsWordOrPhrase("hello123"), false, "digits false");

        Eq(Lang.ResolveTarget(Lang.Auto, "zh_cn", "你好"), "en", "zh -> en when target zh");
        Eq(Lang.ResolveTarget(Lang.Auto, "zh_cn", "Hello"), "zh_cn", "en -> zh when target zh");
        Eq(Lang.ResolveTarget("en", "zh_cn", "Hello"), "zh_cn", "explicit en->zh");
        Eq(Lang.ResolveTarget(Lang.Auto, "zh_cn", "你好", "ja"), "ja", "second target used on same-language");
        Eq(Lang.ResolveTarget(Lang.Auto, "zh_cn", "Hello", "ja"), "zh_cn", "second target ignored when target differs");
        Eq(Lang.ResolveTarget(Lang.Auto, "zh_cn", "你好", "zh_cn"), "en", "second target conflicting falls back");
        Eq(Lang.ResolveTarget(Lang.Auto, "zh_cn", "你好", "auto"), "en", "second target auto falls back");
    }

    private static void TestSettings()
    {
        Console.WriteLine("[Settings]");
        var tmp = Path.Combine(Path.GetTempPath(), "MeteorFlash-test-" + Guid.NewGuid().ToString("N"), "settings.json");
        Directory.CreateDirectory(Path.GetDirectoryName(tmp)!);
        var store = new SettingsStore(tmp);
        store.Current.EnsureDefaults();
        Check(store.Current.Services.Any(s => s.Id == ServiceCatalog.Local && s.Enabled), "default local enabled");
        Check(store.Current.Services.Any(s => s.Id == ServiceCatalog.Volcengine && s.Enabled), "default volcengine enabled");
        foreach (var id in new[] { ServiceCatalog.VolcMt, ServiceCatalog.Niutrans, ServiceCatalog.Baidu })
            Check(store.Current.Services.Any(s => s.Id == id && !s.Enabled), "default key service disabled: " + id);
        for (int i = 0; i < 20; i++) Check(store.Current.Services.Any(s => s.Id == ServiceCatalog.Papago), "papago present " + i);
        store.Current.Hotkey = "Ctrl+Shift+X";
        store.Current.TargetLanguage = "ja";
        store.Current.SecondTargetLanguage = "ko";
        store.Current.DynamicTranslate = true;
        store.Current.EnableTranslationCache = false;
        store.Current.OfflineBeamSize = 3;
        store.Current.SelectionCompatibilityMode = true;
        store.Current.SelectionPreferClipboardForPdf = false;
        store.Current.HideSource = true;
        store.Current.HideLanguageBar = true;
        store.Current.RememberPosition = true;
        store.Current.LastPanelX = 321;
        store.Current.LastPanelY = 123;
        Check(store.Current.PanelOpacity == 100 && store.Current.SettingsOpacity == 100, "opacity defaults opaque");
        Check(AppSettings.SnapOpacity(72) == 70 && AppSettings.SnapOpacity(73) == 75 &&
              AppSettings.SnapOpacity(10) == 30 && AppSettings.SnapOpacity(120) == 100,
            "opacity snaps to 5% steps");
        store.Current.PanelOpacity = 75;
        store.Current.SettingsOpacity = 90;
        store.Save();
        var store2 = new SettingsStore(tmp);
        Eq(store2.Current.Hotkey, "Ctrl+Shift+X", "persist hotkey");
        Eq(store2.Current.TargetLanguage, "ja", "persist target");
        Eq(store2.Current.SecondTargetLanguage, "ko", "persist second target");
        Check(store2.Current.DynamicTranslate && store2.Current.HideSource && store2.Current.HideLanguageBar,
            "persist dynamic/compact flags");
        Check(!store2.Current.EnableTranslationCache, "persist cache toggle");
        Eq(store2.Current.OfflineBeamSize, 2, "beam size normalized to 2");
        Check(store2.Current.SelectionCompatibilityMode, "persist selection compatibility mode");
        Check(!store2.Current.SelectionPreferClipboardForPdf, "persist pdf clipboard preference");
        Check(store2.Current.RememberPosition && store2.Current.LastPanelX == 321 && store2.Current.LastPanelY == 123,
            "persist panel position");
        Check(store2.Current.PanelOpacity == 75 && store2.Current.SettingsOpacity == 90, "persist panel opacity");

        // 旧配置中的非 5% 整数值读取时归整
        File.WriteAllText(tmp, "{\"PanelOpacity\":72,\"SettingsOpacity\":88}");
        var storeSnap = new SettingsStore(tmp);
        Check(storeSnap.Current.PanelOpacity == 70 && storeSnap.Current.SettingsOpacity == 90, "snap legacy opacity on load");
        Directory.Delete(Path.GetDirectoryName(tmp)!, true);

        // 旧版双热键配置迁移为统一 Hotkey
        var tmpHotkey = Path.Combine(Path.GetTempPath(), "MeteorFlash-test-" + Guid.NewGuid().ToString("N"), "settings.json");
        Directory.CreateDirectory(Path.GetDirectoryName(tmpHotkey)!);
        File.WriteAllText(tmpHotkey, "{\"HotkeySelection\":\"Ctrl+Alt+Q\",\"HotkeyPanel\":\"Ctrl+Alt+A\"}");
        var store3 = new SettingsStore(tmpHotkey);
        Eq(store3.Current.Hotkey, "Ctrl+Alt+Q", "migrate legacy hotkey");
        Check(store3.Current.HotkeySelection == null && store3.Current.HotkeyPanel == null, "legacy hotkey cleared");
        store3.Save();
        Check(!File.ReadAllText(tmpHotkey).Contains("HotkeySelection") && !File.ReadAllText(tmpHotkey).Contains("HotkeyPanel"), "legacy hotkey not persisted");
        Directory.Delete(Path.GetDirectoryName(tmpHotkey)!, true);

    }

    private static void TestServiceManagement()
    {
        Console.WriteLine("[ServiceManagement]");
        var dir = Path.Combine(Path.GetTempPath(), "MeteorFlash-test-manage-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        try
        {
            // 1) 历史版本（无 Added / SchemaVersion 1 / 缺字段）升级：已有服务全部视为已添加，凭据保留
            var legacy = Path.Combine(dir, "legacy.json");
            File.WriteAllText(legacy,
                "{\"SchemaVersion\":1,\"Services\":[" +
                "{\"Id\":\"volcengine\",\"Enabled\":true}," +
                "{\"Id\":\"baidu\",\"Enabled\":true,\"ApiKey\":\"legacy-app\",\"SecretKey\":\"legacy-sec\",\"QuotaUsed\":42}," +
                "{\"Id\":\"openai\",\"Enabled\":false,\"BaseUrl\":\"https://example.com/v1\",\"Model\":\"my-model\"}]}");
            var st = new SettingsStore(legacy);
            Eq(st.Current.SchemaVersion, AppSettings.CurrentSchemaVersion, "legacy schema upgraded");
            Check(st.Current.Services.All(s => s.Added), "legacy services all added");
            Eq(st.Current.Find(ServiceCatalog.Baidu)!.ApiKey, "legacy-app", "legacy credential kept");
            Eq(st.Current.Find(ServiceCatalog.Baidu)!.QuotaUsed, 42, "legacy quota kept");
            Eq(st.Current.Find(ServiceCatalog.OpenAi)!.Model, "my-model", "legacy openai config kept");
            Check(st.Current.Find(ServiceCatalog.Papago) != null && st.Current.Find(ServiceCatalog.Papago)!.Added,
                "missing builtin added with added=true");

            // 2) 移除内置服务：软移除不丢配置，重载后也不会被 EnsureDefaults 复活
            var pap = st.Current.Find(ServiceCatalog.Papago)!;
            pap.Added = false;
            pap.Enabled = false;
            st.Save();
            var st2 = new SettingsStore(legacy);
            Check(!st2.Current.Find(ServiceCatalog.Papago)!.Added, "removed builtin stays removed after reload");
            Check(st2.Current.AddedServices().All(s => s.Id != ServiceCatalog.Papago), "added services excludes removed");

            // 3) 新版本首次生成默认配置：全部内置服务均已添加
            var freshPath = Path.Combine(dir, "fresh.json");
            var fresh = new SettingsStore(freshPath);
            fresh.Save();
            var fresh2 = new SettingsStore(freshPath);
            Eq(fresh2.Current.SchemaVersion, AppSettings.CurrentSchemaVersion, "fresh schema version");
            foreach (var def in ServiceCatalog.Defaults)
                Check(fresh2.Current.Find(def.Id)!.Added, "fresh default added: " + def.Id);

            // 4) 默认项是克隆：单个配置修改不污染静态模板 / 其它实例
            var d1 = ServiceCatalog.CreateDefault(ServiceCatalog.Volcengine)!;
            var d2 = ServiceCatalog.CreateDefault(ServiceCatalog.Volcengine)!;
            Check(!ReferenceEquals(d1, d2), "default clone creates new instance");
            d1.BaseUrl = "mutated";
            Eq(d2.BaseUrl, "", "default clone isolated");

            // 5) 自定义服务：字段持久化、显示名称、标识识别
            var custom = new ServiceConfig
            {
                Id = ServiceCatalog.NewCustomId(), IsCustom = true, Name = "我的 DeepSeek",
                BaseUrl = "https://api.deepseek.com/v1", ApiKey = "sk-test", Model = "deepseek-chat",
                SystemPrompt = "custom prompt", Added = true, Enabled = true,
            };
            Check(ServiceCatalog.IsCustomId(custom.Id), "custom id prefix");
            Eq(ServiceCatalog.DisplayName(custom), "我的 DeepSeek", "custom display name");
            fresh2.Current.Services.Add(custom);
            fresh2.Save();
            var fresh3 = new SettingsStore(freshPath);
            var c2 = fresh3.Current.Find(custom.Id);
            Check(c2 != null && c2.IsCustom && c2.Name == "我的 DeepSeek" && c2.BaseUrl == "https://api.deepseek.com/v1"
                  && c2.ApiKey == "sk-test" && c2.Model == "deepseek-chat" && c2.SystemPrompt == "custom prompt",
                "custom service persisted");
            Check(c2 != null && c2.Added && c2.Enabled, "custom service added/enabled persisted");

            // 5.1) 移除确认判定：已启用或已保存配置的服务才需要确认
            Check(!ServiceCatalog.HasUserConfiguration(new ServiceConfig { Id = ServiceCatalog.Papago }),
                "keyless service has no user config");
            Check(ServiceCatalog.HasUserConfiguration(new ServiceConfig { Id = ServiceCatalog.Baidu, ApiKey = "a" }),
                "keyed service with credential counts configured");
            Check(ServiceCatalog.HasUserConfiguration(new ServiceConfig { Id = ServiceCatalog.Baidu, QuotaLimit = 0 }),
                "keyed service with custom quota counts configured");
            Check(!ServiceCatalog.HasUserConfiguration(ServiceCatalog.CreateDefault(ServiceCatalog.OpenAi)!),
                "default openai config has no user config");
            var openAiEdited = ServiceCatalog.CreateDefault(ServiceCatalog.OpenAi)!;
            openAiEdited.ApiKey = "sk-x";
            Check(ServiceCatalog.HasUserConfiguration(openAiEdited), "openai with key counts configured");
            Check(ServiceCatalog.HasUserConfiguration(custom), "custom service counts configured");

            // 6) 协调器：仅 Added && Enabled 的服务参与翻译；自定义服务按需解析
            var settings = new AppSettings();
            settings.EnsureDefaults();
            foreach (var s in settings.Services) { s.Enabled = false; s.Added = true; }
            var volc = settings.Find(ServiceCatalog.Volcengine)!;
            volc.Enabled = true;
            volc.Added = false;
            settings.Services.Add(new ServiceConfig
            {
                Id = ServiceCatalog.NewCustomId(), IsCustom = true, Name = "X", BaseUrl = "https://x.test/v1",
                Model = "m", Added = true, Enabled = true,
            });
            using var coord = new TranslationCoordinator(Path.Combine(dir, "models"), null, dir, 1);
            var enabled = coord.EnabledServices(settings);
            Check(enabled.All(s => s.Added), "enabled services are added");
            Check(enabled.All(s => s.Id != ServiceCatalog.Volcengine), "removed service not enabled");
            Check(enabled.Any(s => s.IsCustom && s.Name == "X"), "custom service resolved by coordinator");
        }
        finally
        {
            try { Directory.Delete(dir, true); } catch { }
        }
    }

    private static void TestApiKeyServices()
    {
        Console.WriteLine("[ApiKeyServices]");
        // 百度翻译官方文档示例：appid + q + salt + 密钥 的 MD5
        Eq(BaiduService.Sign("2015063000000001", "apple", "1435660288", "12345678"),
            "f89f9594663708c1605f3d736d01d2d4", "baidu sign md5");

        // 小牛翻译：按键名 ASCII 升序拼接（apikey/appId/from/srcText/timestamp/to）后 MD5
        Eq(NiutransService.BuildAuthStr(
                "a3a5c0e35bd5382fd85e9efb30c6d218", "YcW1740708102939", "zh", "en",
                "欢迎使用我们的翻译系统。", "1689564909"),
            "3b116d5dc2eb50b0de4ff043b4bddd1d", "niutrans authStr md5");

        // 火山引擎 V4 签名（固定时间 + body 回归）
        const string body = "{\"TargetLanguage\":\"zh\",\"TextList\":[\"hello\"]}";
        var auth = VolcMtService.BuildAuthorization("AKTEST", "SKTEST",
            new DateTime(2026, 12, 15, 6, 0, 0, DateTimeKind.Utc), body, out var xDate, out var bodyHash);
        Eq(xDate, "20261215T060000Z", "volc x-date format");
        Eq(bodyHash, "5b531d1f4a82214c5a0af857be50e3c162e19dbc2ba1ef04a591f5432ed3dc15", "volc body hash");
        Eq(auth,
            "HMAC-SHA256 Credential=AKTEST/20261215/cn-north-1/translate/request, " +
            "SignedHeaders=content-type;host;x-content-sha256;x-date, " +
            "Signature=41db062e7f86b4d0d6e4e9ccc08f64648ef7f10dec6046d557f51ce119add34c",
            "volc authorization header");

        // 未配置凭据时快速失败，不发请求
        using var http = new HttpClient();
        var cases = new (ITranslationService Svc, string Id)[]
        {
            (new BaiduService(), ServiceCatalog.Baidu),
            (new NiutransService(), ServiceCatalog.Niutrans),
            (new VolcMtService(), ServiceCatalog.VolcMt),
        };
        foreach (var c in cases)
        {
            var ctx = new TranslationContext
            {
                Text = "hello", From = "en", To = "zh_cn",
                Config = new ServiceConfig { Id = c.Id },
                Http = http,
            };
            var r = c.Svc.TranslateAsync(ctx, CancellationToken.None).GetAwaiter().GetResult();
            Check(r.Status == ResultStatus.Error && r.Error.Contains("未配置"),
                c.Id + " missing credentials fails fast", r.Error);
            Eq(r.ServiceName, ServiceCatalog.DisplayName(c.Id), c.Id + " display name");
        }

        // 凭据字段（含 SecretKey）持久化
        var tmp = Path.Combine(Path.GetTempPath(), "MeteorFlash-test-keys-" + Guid.NewGuid().ToString("N"), "settings.json");
        Directory.CreateDirectory(Path.GetDirectoryName(tmp)!);
        try
        {
            var st = new SettingsStore(tmp);
            var baidu = st.Current.Find(ServiceCatalog.Baidu)!;
            baidu.ApiKey = "app-123";
            baidu.SecretKey = "sec-456";
            baidu.Enabled = true;
            var volc = st.Current.Find(ServiceCatalog.VolcMt)!;
            volc.ApiKey = "AKLTtest";
            volc.SecretKey = "SKtest";
            st.Save();
            var st2 = new SettingsStore(tmp);
            Eq(st2.Current.Find(ServiceCatalog.Baidu)!.ApiKey, "app-123", "persist baidu appid");
            Eq(st2.Current.Find(ServiceCatalog.Baidu)!.SecretKey, "sec-456", "persist baidu secret");
            Check(st2.Current.Find(ServiceCatalog.Baidu)!.Enabled, "persist baidu enabled");
            Eq(st2.Current.Find(ServiceCatalog.VolcMt)!.ApiKey, "AKLTtest", "persist volc ak");
            Eq(st2.Current.Find(ServiceCatalog.VolcMt)!.SecretKey, "SKtest", "persist volc sk");
        }
        finally
        {
            try { Directory.Delete(Path.GetDirectoryName(tmp)!, true); } catch { }
        }
    }

    private static void TestServiceQuota()
    {
        Console.WriteLine("[ServiceQuota]");
        Eq(ServiceQuota.PeriodOf(ServiceCatalog.VolcMt), QuotaPeriod.Monthly, "volc quota monthly");
        Eq(ServiceQuota.PeriodOf(ServiceCatalog.Baidu), QuotaPeriod.Monthly, "baidu quota monthly");
        Eq(ServiceQuota.PeriodOf(ServiceCatalog.Niutrans), QuotaPeriod.Daily, "niutrans quota daily");
        Eq(ServiceQuota.PeriodOf(ServiceCatalog.OpenAi), QuotaPeriod.None, "openai not quota tracked");

        var volc = new ServiceConfig { Id = ServiceCatalog.VolcMt };
        Eq(ServiceQuota.EffectiveLimit(volc), 2_000_000, "volc default limit");
        volc.QuotaLimit = 0;
        Eq(ServiceQuota.EffectiveLimit(volc), 0, "quota limit 0 means unlimited");
        volc.QuotaLimit = 1234;
        Eq(ServiceQuota.EffectiveLimit(volc), 1234, "custom quota limit");
        Eq(ServiceQuota.EffectiveLimit(new ServiceConfig { Id = ServiceCatalog.Niutrans }), 200_000, "niutrans default limit");
        Eq(ServiceQuota.EffectiveLimit(new ServiceConfig { Id = ServiceCatalog.Baidu }), 50_000, "baidu default limit");

        Eq(ServiceQuota.CountChars("你好 world"), 8, "count chars cjk+latin");
        Eq(ServiceQuota.CountChars("a😀b"), 3, "count runes surrogate pair once");

        // 预扣 / 超限拒绝 / 退回
        var cfg = new ServiceConfig { Id = ServiceCatalog.VolcMt, QuotaLimit = 10 };
        var day = new DateTimeOffset(2026, 12, 15, 10, 0, 0, TimeSpan.FromHours(8));
        Check(ServiceQuota.TryReserve(cfg, 6, day, out _), "reserve within quota");
        Eq(cfg.QuotaUsed, 6, "used after reserve");
        Check(!ServiceQuota.TryReserve(cfg, 5, day, out var err), "reject over quota");
        Eq(cfg.QuotaUsed, 6, "reject does not change used");
        Check(err.Contains("本月") && err.Contains("10") && err.Contains("已用 6"), "quota error message readable", err);
        ServiceQuota.Refund(cfg, 6);
        Eq(cfg.QuotaUsed, 0, "refund restores used");

        // 月度 / 每日周期切换自动清零
        var niu = new ServiceConfig { Id = ServiceCatalog.Niutrans, QuotaLimit = 5 };
        Check(ServiceQuota.TryReserve(niu, 5, day, out _), "daily reserve ok");
        Check(!ServiceQuota.TryReserve(niu, 5, day.AddHours(1), out _), "daily same day still capped");
        Check(ServiceQuota.TryReserve(niu, 5, day.AddDays(1), out _), "daily resets next day");
        Eq(niu.QuotaUsed, 5, "daily used reset then added");
        Eq(niu.QuotaPeriodKey, "2026-12-16", "daily period key");

        var monthly = new ServiceConfig { Id = ServiceCatalog.VolcMt, QuotaLimit = 10 };
        Check(ServiceQuota.TryReserve(monthly, 10, day, out _), "monthly reserve ok");
        Check(!ServiceQuota.TryReserve(monthly, 1, day.AddDays(5), out _), "monthly same month capped");
        // 用月中时间避免 UTC 运行器上 +08:00 的 1 月 1 日 0 点折算回上一年 12 月
        Check(ServiceQuota.TryReserve(monthly, 1, new DateTimeOffset(2027, 1, 2, 10, 0, 0, TimeSpan.FromHours(8)), out _), "monthly resets next month");
        Eq(monthly.QuotaUsed, 1, "monthly used reset then added");

        // 额度设为 0 时不拦截（仍统计用量）
        var unlimited = new ServiceConfig { Id = ServiceCatalog.Baidu, QuotaLimit = 0 };
        Check(ServiceQuota.TryReserve(unlimited, 999_999, day, out _), "unlimited never blocks");
        Eq(unlimited.QuotaUsed, 999_999, "unlimited still tracks used");

        // 协调器集成：成功计入、失败退回、超限不发请求、本地落盘
        var dir = Path.Combine(Path.GetTempPath(), "MeteorFlash-test-quota-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        try
        {
            NetworkStatus.ProbeOverride = () => true;
            using var coord = new TranslationCoordinator(Path.Combine(dir, "models"), null, dir, 1);
            int quotaChanged = 0;
            coord.QuotaChanged = () => quotaChanged++;
            int niuCalls = 0, baiduCalls = 0;
            coord.Register(new QuotaFakeService(ServiceCatalog.Niutrans, ctx =>
            {
                niuCalls++;
                return new ServiceResult
                {
                    ServiceId = ctx.Config.Id, ServiceName = "小牛翻译",
                    Status = ResultStatus.Success, Text = "译文", ElapsedMs = 1,
                };
            }));
            coord.Register(new QuotaFakeService(ServiceCatalog.Baidu, ctx =>
            {
                baiduCalls++;
                return ServiceResult.Fail(ctx.Config.Id, "百度翻译", "模拟失败");
            }));

            var niuCfg = new ServiceConfig { Id = ServiceCatalog.Niutrans, Enabled = true, QuotaLimit = 5 };
            var updates = new List<ServiceResult>();
            coord.TranslateAsync("hello", "en", "zh_cn", new[] { niuCfg }, r => updates.Add(r), CancellationToken.None)
                .GetAwaiter().GetResult();
            Check(updates.Any(r => r.Status == ResultStatus.Success), "quota service success passes");
            Eq(niuCfg.QuotaUsed, 5, "success consumes quota");
            Check(quotaChanged >= 1, "quota changed callback on reserve");

            updates.Clear();
            var before = quotaChanged;
            coord.TranslateAsync("hi", "en", "zh_cn", new[] { niuCfg }, r => updates.Add(r), CancellationToken.None)
                .GetAwaiter().GetResult();
            Eq(niuCalls, 1, "over-quota skips service request");
            Check(updates.Any(r => r.Status == ResultStatus.Error && r.Error.Contains("上限")),
                "over-quota produces error result", updates.LastOrDefault()?.Error ?? "null");
            Eq(niuCfg.QuotaUsed, 5, "over-quota no extra usage");
            Eq(quotaChanged, before, "over-quota no extra save");

            var baiduCfg = new ServiceConfig { Id = ServiceCatalog.Baidu, Enabled = true, QuotaLimit = 100 };
            updates.Clear();
            coord.TranslateAsync("test", "en", "zh_cn", new[] { baiduCfg }, r => updates.Add(r), CancellationToken.None)
                .GetAwaiter().GetResult();
            Eq(baiduCalls, 1, "failing service called once");
            Eq(baiduCfg.QuotaUsed, 0, "failed request refunds quota");
            Check(quotaChanged > before, "refund triggers save callback");

            // 持久化额度字段
            var tmp = Path.Combine(dir, "settings.json");
            var store = new SettingsStore(tmp);
            var b = store.Current.Find(ServiceCatalog.Baidu)!;
            b.QuotaLimit = 120_000;
            b.QuotaUsed = 4_321;
            b.QuotaPeriodKey = "2026-12";
            store.Save();
            var store2 = new SettingsStore(tmp);
            var b2 = store2.Current.Find(ServiceCatalog.Baidu)!;
            Eq(b2.QuotaLimit, 120_000, "persist quota limit");
            Eq(b2.QuotaUsed, 4_321, "persist quota used");
            Eq(b2.QuotaPeriodKey, "2026-12", "persist quota period key");
            // 旧配置缺省级默认（-1 表示用文档默认值）
            var v = store2.Current.Find(ServiceCatalog.VolcMt)!;
            Check(v.QuotaLimit == -1 && ServiceQuota.EffectiveLimit(v) == 2_000_000, "legacy config uses default quota");
        }
        finally
        {
            NetworkStatus.ProbeOverride = null;
            try { Directory.Delete(dir, true); } catch { }
        }
    }

    private sealed class QuotaFakeService : ITranslationService
    {
        private readonly Func<TranslationContext, ServiceResult> _fn;
        public QuotaFakeService(string id, Func<TranslationContext, ServiceResult> fn)
        {
            Id = id;
            _fn = fn;
        }
        public string Id { get; }
        public string Name => ServiceCatalog.DisplayName(Id);
        public Task<ServiceResult> TranslateAsync(TranslationContext ctx, CancellationToken ct) =>
            Task.FromResult(_fn(ctx));
    }

    private static void TestPanelForm()
    {
        Console.WriteLine("[PanelForm]");
        var prevCtx = SynchronizationContext.Current;
        SynchronizationContext.SetSynchronizationContext(null);
        var dir = Path.Combine(Path.GetTempPath(), "MeteorFlash-test-panel-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        try
        {
            var store = new SettingsStore(Path.Combine(dir, "settings.json"));
            foreach (var s in store.Current.Services) s.Enabled = false;
            var volc = store.Current.Find(ServiceCatalog.Volcengine)!;
            volc.Enabled = true;

            // 1) 交换语言后，非空输入必须重新发起翻译；旧请求代次的回调不能覆盖新结果
            using (var coord = new TranslationCoordinator(Path.Combine(dir, "models"), null, dir, 1))
            {
                int calls = 0;
                coord.Register(new QuotaFakeService(ServiceCatalog.Volcengine, ctx =>
                {
                    Interlocked.Increment(ref calls);
                    return new ServiceResult
                    {
                        ServiceId = ctx.Config.Id,
                        ServiceName = ServiceCatalog.DisplayName(ctx.Config.Id),
                        Status = ResultStatus.Success,
                        Text = "译文",
                        ElapsedMs = 1,
                    };
                }));
                var host = new PanelHost(store, coord);
                using var panel = new PanelForm(host);
                SynchronizationContext.SetSynchronizationContext(null); // 避免 WinForms 同步上下文在无消息循环的测试里挂住续体
                panel.SimulateInputForTest("hello");
                panel.ExecuteActionForTest("swap");
                WaitUntil(() => Volatile.Read(ref calls) >= 1, 2000);
                Check(Volatile.Read(ref calls) >= 1, "swap retranslates non-empty input", "calls=" + calls);
                Check(store.Current.SourceLanguage == "zh_cn" && store.Current.TargetLanguage == "en",
                    "swap updates source/target languages",
                    store.Current.SourceLanguage + "->" + store.Current.TargetLanguage);
                Check(panel.ResultsForTest.Any(r => r.Status == ResultStatus.Success),
                    "swap produces success result");

                var seq = panel.RequestSeqForTest;
                panel.OnResultForTest(seq - 1, new ServiceResult
                {
                    ServiceId = ServiceCatalog.Volcengine,
                    ServiceName = ServiceCatalog.DisplayName(ServiceCatalog.Volcengine),
                    Status = ResultStatus.Success,
                    Text = "旧结果",
                    ElapsedMs = 1,
                });
                Check(panel.ResultsForTest.All(r => r.Text != "旧结果"), "stale result ignored");
                panel.OnResultForTest(seq, new ServiceResult
                {
                    ServiceId = ServiceCatalog.Volcengine,
                    ServiceName = ServiceCatalog.DisplayName(ServiceCatalog.Volcengine),
                    Status = ResultStatus.Success,
                    Text = "当前结果",
                    ElapsedMs = 1,
                });
                Check(panel.ResultsForTest.Any(r => r.Text == "当前结果"), "current result applied");
            }

            // 2) 翻译中隐藏 / 取消后不能留下永远“翻译中”的卡片，迟到结果也不再写回
            using (var coord = new TranslationCoordinator(Path.Combine(dir, "models"), null, dir, 1))
            {
                var gate = new TaskCompletionSource<ServiceResult>(TaskCreationOptions.RunContinuationsAsynchronously);
                coord.Register(new AsyncFakeService(ServiceCatalog.Volcengine, async (ctx, ct) =>
                {
                    await gate.Task.WaitAsync(ct).ConfigureAwait(false);
                    return new ServiceResult
                    {
                        ServiceId = ctx.Config.Id,
                        ServiceName = ServiceCatalog.DisplayName(ctx.Config.Id),
                        Status = ResultStatus.Success,
                        Text = "迟到译文",
                        ElapsedMs = 1,
                    };
                }));
                var host = new PanelHost(store, coord);
                using var panel = new PanelForm(host);
                SynchronizationContext.SetSynchronizationContext(null);
                panel.SimulateInputForTest("hello");
                var pending = panel.TranslateForTestAsync("hello");
                Check(panel.IsBusy, "panel busy while translation pending");
                panel.HidePanel();
                Check(!panel.IsBusy, "cancel clears running cards");
                Check(panel.ResultsForTest.Count == 0, "cancel removes pending results");
                gate.TrySetResult(new ServiceResult());
                WaitUntil(() => pending.IsCompleted, 2000);
                Check(pending.IsCompleted, "cancelled translation task completes");
                Check(panel.ResultsForTest.All(r => r.Text != "迟到译文"), "late result after cancel ignored");
            }
        }
        finally
        {
            SynchronizationContext.SetSynchronizationContext(prevCtx);
            try { Directory.Delete(dir, true); } catch { }
        }
    }

    private static void WaitUntil(Func<bool> condition, int timeoutMs)
    {
        var sw = System.Diagnostics.Stopwatch.StartNew();
        while (!condition() && sw.ElapsedMilliseconds < timeoutMs)
            Thread.Sleep(10);
    }

    private static void TestOpacitySlider()
    {
        Console.WriteLine("[SliderField]");
        using var sl = new MeteorFlash.App.Views.SliderField { Minimum = 30, Maximum = 100, Step = 5, Value = 72 };
        Eq(sl.Value, 70, "slider snaps 72 -> 70");
        sl.Value = 73;
        Eq(sl.Value, 75, "slider snaps 73 -> 75");
        sl.Value = 100;
        Eq(sl.Value, 100, "slider keeps max 100");
        sl.Value = 29;
        Eq(sl.Value, 30, "slider clamps min 30");
        sl.Value = 77;
        Eq(sl.Value, 75, "slider snaps 77 -> 75");
    }

    private static void TestHotkeyParse()
    {
        Console.WriteLine("[Hotkey]");
        Check(HotkeySpec.TryParse("Ctrl+Alt+D", out var spec, out _), "parse Ctrl+Alt+D");
        Check(spec.Modifiers != 0 && spec.Vk == 'D', "spec modifiers/vk");
        Check(!HotkeySpec.TryParse("Ctrl+", out _, out _), "reject Ctrl+");
        Check(!HotkeySpec.TryParse("Ctrl+Alt+Ctrl", out _, out _), "reject duplicate key");
        Check(!HotkeySpec.TryParse("D", out _, out _), "reject modifier-less key");
        Check(HotkeySpec.TryParse("Alt+Shift+F2", out var spec2, out _), "parse F2");
        Check(HotkeySpec.Format(spec2.Modifiers, spec2.Vk) == "Alt+Shift+F2", "format roundtrip", HotkeySpec.Format(spec2.Modifiers, spec2.Vk));
    }

    private static void TestTokenizer()
    {
        Console.WriteLine("[Tokenizer]");
        var tok = FindUp("models", "en-zh", "tokenizer.json");
        if (tok == null)
        {
            Console.WriteLine("  (skip: models/en-zh/tokenizer.json 不存在)");
            return;
        }
        var t = new UnigramTokenizer(tok);
        var ids = t.Encode("Hello, world!", new[] { t.PieceId(">>cmn_Hans<<") });
        Eq(ids[0], (long)t.PieceId(">>cmn_Hans<<"), "prefix target lang id");
        Eq(ids[^1], (long)t.EosId, "ends with eos");
        Check(ids.Count >= 4, "tokens produced", "count=" + ids.Count);
        var dec = t.Decode(ids.Where(i => i != t.EosId && i != t.PieceId(">>cmn_Hans<<")).Select(i => (int)i));
        Eq(dec, "Hello, world!", "roundtrip decode");
    }

    private static void TestEscaping()
    {
        Console.WriteLine("[Ecdict]");
        var dir = Path.Combine(Path.GetTempPath(), "MeteorFlash-dict-test-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        try
        {
            using (var conn = new SqliteConnection($"Data Source={Path.Combine(dir, "stardict.db")}"))
            {
                conn.Open();
                using (var cmd = conn.CreateCommand())
                {
                    cmd.CommandText = @"CREATE TABLE stardict(
                        id INTEGER PRIMARY KEY AUTOINCREMENT, word VARCHAR(64) COLLATE NOCASE NOT NULL UNIQUE,
                        sw VARCHAR(64), phonetic VARCHAR(64), definition TEXT, translation TEXT, pos VARCHAR(16),
                        collins INTEGER DEFAULT(0), oxford INTEGER DEFAULT(0), tag VARCHAR(64), bnc INTEGER, frq INTEGER,
                        exchange TEXT, detail TEXT, audio TEXT)";
                    cmd.ExecuteNonQuery();
                }
                using (var cmd = conn.CreateCommand())
                {
                    cmd.CommandText = "INSERT INTO stardict(word,sw,phonetic,definition,translation,exchange) VALUES(@w,@s,@p,@d,@t,@e)";
                    void Add(string w, string p, string d, string t, string e)
                    {
                        cmd.Parameters.Clear();
                        cmd.Parameters.AddWithValue("@w", w);
                        cmd.Parameters.AddWithValue("@s", "");
                        cmd.Parameters.AddWithValue("@p", p);
                        cmd.Parameters.AddWithValue("@d", d);
                        cmd.Parameters.AddWithValue("@t", t);
                        cmd.Parameters.AddWithValue("@e", e);
                        cmd.ExecuteNonQuery();
                    }
                    Add("hello", "həˈləʊ", "", "int. 喂；哈罗\\n n. 表示问候", "");
                    Add("run", "rʌn", "move fast", "v. 跑；运行\\n n. 奔跑", "p:running/i:running/3:runs");
                    // 填充使文件超过 1MB 安装阈值
                    for (int i = 0; i < 120; i++)
                        Add("pad" + i, "", "", new string('x', 9000), "");
                }
            }
            Console.WriteLine("  mock db size=" + new FileInfo(Path.Combine(dir, "stardict.db")).Length);
            var dict = new Ecdict(dir);
            Check(dict.IsInstalled, "mock db installed");
            var e = dict.Lookup("Hello");
            Check(e != null && e.Word == "hello", "lookup case-insensitive");
            Check(e != null && e.Translations.Count == 2, "translation newline split", e == null ? "" : string.Join("|", e.Translations));
            Check(e != null && e.Phonetic == "həˈləʊ", "phonetic");
            var e2 = dict.Lookup("running");
            Check(e2 != null && e2.Word == "run", "inflection fallback via suffix rules", e2 == null ? "" : e2.Word);
            Check(dict.Lookup("definitely-not-a-word") == null, "unknown returns null");
        }
        finally
        {
            try { Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools(); } catch { }
            try { Directory.Delete(dir, true); } catch { }
        }
    }

    private static void TestSecretProtection()
    {
        Console.WriteLine("[SecretProtection]");
        var secret = "sk-test-secret-value";
        var protectedValue = SecretProtector.Protect(secret);
        Check(protectedValue.StartsWith(SecretProtector.Prefix, StringComparison.Ordinal), "protected value has dpapi prefix");
        Check(!protectedValue.Contains(secret, StringComparison.Ordinal), "ciphertext does not contain plaintext");
        Eq(SecretProtector.Unprotect(protectedValue), secret, "dpapi roundtrip");
        Eq(SecretProtector.Unprotect("legacy-plain"), "legacy-plain", "legacy plaintext accepted");
        Eq(SecretProtector.Protect(""), "", "empty secret stays empty");
        Check(SecretProtector.Protect(protectedValue) == protectedValue, "already protected value not double encrypted");

        var tmp = Path.Combine(Path.GetTempPath(), "MeteorFlash-test-secret-" + Guid.NewGuid().ToString("N"), "settings.json");
        Directory.CreateDirectory(Path.GetDirectoryName(tmp)!);
        try
        {
            var st = new SettingsStore(tmp);
            var baidu = st.Current.Find(ServiceCatalog.Baidu)!;
            baidu.ApiKey = "app-123-secret";
            baidu.SecretKey = "sec-456-secret";
            var openai = st.Current.Find(ServiceCatalog.OpenAi)!;
            openai.ApiKey = "sk-openai-secret";
            st.Save();
            var raw = File.ReadAllText(tmp);
            Check(raw.Contains(SecretProtector.Prefix, StringComparison.Ordinal), "settings file contains encrypted fields");
            Check(!raw.Contains("app-123-secret", StringComparison.Ordinal), "settings file no plaintext app id");
            Check(!raw.Contains("sec-456-secret", StringComparison.Ordinal), "settings file no plaintext secret");
            Check(!raw.Contains("sk-openai-secret", StringComparison.Ordinal), "settings file no plaintext openai key");

            var st2 = new SettingsStore(tmp);
            Eq(st2.Current.Find(ServiceCatalog.Baidu)!.ApiKey, "app-123-secret", "decrypt app id");
            Eq(st2.Current.Find(ServiceCatalog.Baidu)!.SecretKey, "sec-456-secret", "decrypt secret");
            Eq(st2.Current.Find(ServiceCatalog.OpenAi)!.ApiKey, "sk-openai-secret", "decrypt openai key");

            // 旧版明文配置：读取时兼容，构造时自动落盘为密文
            var legacyPath = Path.Combine(Path.GetDirectoryName(tmp)!, "legacy.json");
            File.WriteAllText(legacyPath,
                "{\"Services\":[{\"Id\":\"baidu\",\"ApiKey\":\"legacy-app-id\",\"SecretKey\":\"legacy-secret-key\",\"Enabled\":true}]}");
            var legacy = new SettingsStore(legacyPath);
            Eq(legacy.Current.Find(ServiceCatalog.Baidu)!.ApiKey, "legacy-app-id", "legacy plaintext app id readable");
            Eq(legacy.Current.Find(ServiceCatalog.Baidu)!.SecretKey, "legacy-secret-key", "legacy plaintext secret readable");
            var legacyRaw = File.ReadAllText(legacyPath);
            Check(!legacyRaw.Contains("legacy-app-id", StringComparison.Ordinal) &&
                  !legacyRaw.Contains("legacy-secret-key", StringComparison.Ordinal),
                "legacy plaintext migrated to ciphertext on load");
            Check(legacyRaw.Contains(SecretProtector.Prefix, StringComparison.Ordinal), "legacy file rewritten with dpapi");
        }
        finally
        {
            try { Directory.Delete(Path.GetDirectoryName(tmp)!, true); } catch { }
        }
    }

    private static void TestHealthAndCache()
    {
        Console.WriteLine("[HealthAndCache]");
        var now = new DateTimeOffset(2026, 12, 17, 10, 0, 0, TimeSpan.Zero);
        var health = new ServiceHealthMonitor(() => now)
        {
            FailureThreshold = 3,
            BaseCooldown = TimeSpan.FromSeconds(60),
            MaxCooldown = TimeSpan.FromMinutes(5),
        };
        Check(health.TryAcquire("svc", out _), "health initially closed");
        health.RecordFailure("svc", "e1");
        health.RecordFailure("svc", "e2");
        Check(health.TryAcquire("svc", out _), "below threshold still allowed");
        health.RecordFailure("svc", "e3");
        Check(!health.TryAcquire("svc", out var retryAfter), "circuit opens at threshold");
        Check(retryAfter.TotalSeconds > 0 && retryAfter.TotalSeconds <= 60, "open circuit reports remaining cooldown");
        Eq(health.GetSnapshot("svc").State, ServiceHealthState.Open, "snapshot shows open");
        now = now.AddSeconds(61);
        Check(health.TryAcquire("svc", out _), "half-open probe allowed after cooldown");
        Eq(health.GetSnapshot("svc").State, ServiceHealthState.HalfOpen, "snapshot shows half-open");
        health.RecordFailure("svc", "e4");
        Check(!health.TryAcquire("svc", out retryAfter), "failed probe reopens circuit");
        Check(retryAfter.TotalSeconds > 60 && retryAfter.TotalSeconds <= 120, "failed probe backs off");
        now = now.AddSeconds(121);
        Check(health.TryAcquire("svc", out _), "probe allowed after backoff");
        health.RecordSuccess("svc");
        Eq(health.GetSnapshot("svc").State, ServiceHealthState.Closed, "success closes circuit");
        Eq(health.GetSnapshot("svc").Failures, 0, "success resets failure count");
        health.RecordFailure("svc", "again");
        Check(health.TryAcquire("svc", out _), "consecutive opens reset after success");
        HealthResetCheck(health);

        // LRU + TTL + 配置指纹
        var cacheNow = new DateTimeOffset(2026, 12, 17, 10, 0, 0, TimeSpan.Zero);
        var cache = new TranslationCache(() => cacheNow) { Capacity = 2, Ttl = TimeSpan.FromMinutes(15) };
        var cfgA = new ServiceConfig { Id = ServiceCatalog.OpenAi, Model = "model-a", BaseUrl = "https://a.example/v1" };
        var cfgB = new ServiceConfig { Id = ServiceCatalog.OpenAi, Model = "model-b", BaseUrl = "https://a.example/v1" };
        var keyA = TranslationCache.BuildKey(ServiceCatalog.OpenAi, "en", "zh_cn", cfgA, "Hello world");
        Eq(keyA, TranslationCache.BuildKey(ServiceCatalog.OpenAi, "en", "zh_cn", cfgA, "  Hello world \r\n"), "cache key normalizes whitespace");
        Check(keyA != TranslationCache.BuildKey(ServiceCatalog.OpenAi, "en", "zh_cn", cfgB, "Hello world"), "cache key includes model");
        Check(keyA != TranslationCache.BuildKey(ServiceCatalog.OpenAi, "en", "zh_cn", cfgA, "Hello world", "beam=4"), "cache key includes variant");
        var ok = new ServiceResult
        {
            ServiceId = ServiceCatalog.OpenAi, ServiceName = "OpenAI 兼容",
            Status = ResultStatus.Success, Text = "你好世界", ElapsedMs = 12,
        };
        cache.Set(keyA, ok);
        Check(cache.TryGet(keyA, out var hit) && hit != null, "cache hit");
        Check(hit != null && hit.FromCache && hit.ElapsedMs == 0 && hit.Text == "你好世界", "cache hit marks FromCache and keeps text");
        Check(ReferenceEquals(hit, ok) == false, "cache returns a copy");
        Eq(cache.Count, 1, "cache count");
        var keyB = TranslationCache.BuildKey(ServiceCatalog.OpenAi, "en", "zh_cn", cfgB, "Hello world");
        var keyC = TranslationCache.BuildKey(ServiceCatalog.OpenAi, "en", "zh_cn", cfgA, "Another");
        cache.Set(keyB, ok);
        cache.Set(keyC, ok);
        Eq(cache.Count, 2, "cache capacity enforced");
        Check(!cache.TryGet(keyA, out _), "least recently used entry evicted");
        cacheNow = cacheNow.AddMinutes(16);
        Check(!cache.TryGet(keyC, out _), "cache entry expires after ttl");

        // 协调器集成：缓存命中不再调用服务；熔断后短路跳过；手动重置与绕过缓存
        var dir = Path.Combine(Path.GetTempPath(), "MeteorFlash-test-health-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        try
        {
            NetworkStatus.ProbeOverride = () => true;
            var clock = new DateTimeOffset(2026, 12, 17, 10, 0, 0, TimeSpan.Zero);
            var monitor = new ServiceHealthMonitor(() => clock) { FailureThreshold = 2, BaseCooldown = TimeSpan.FromSeconds(60) };
            using var coord = new TranslationCoordinator(Path.Combine(dir, "models"), null, dir, 1, monitor,
                new TranslationCache(() => clock));
            int okCalls = 0;
            coord.Register(new QuotaFakeService("fake-cache", ctx =>
            {
                Interlocked.Increment(ref okCalls);
                return new ServiceResult
                {
                    ServiceId = ctx.Config.Id, ServiceName = "fake-cache",
                    Status = ResultStatus.Success, Text = "译文" + okCalls, ElapsedMs = 3,
                };
            }));
            var cacheCfg = new List<ServiceConfig> { new() { Id = "fake-cache", Enabled = true } };
            var updates = new List<ServiceResult>();
            coord.TranslateAsync("hello", "en", "zh_cn", cacheCfg, r => updates.Add(r), CancellationToken.None).GetAwaiter().GetResult();
            Eq(okCalls, 1, "first translation calls service");
            Check(updates.LastOrDefault()?.FromCache == false, "first result not from cache");
            updates.Clear();
            coord.TranslateAsync("hello", "en", "zh_cn", cacheCfg, r => updates.Add(r), CancellationToken.None).GetAwaiter().GetResult();
            Eq(okCalls, 1, "second identical translation served from cache");
            Check(updates.LastOrDefault() is { FromCache: true, Status: ResultStatus.Success }, "cache hit result success");
            updates.Clear();
            coord.TranslateAsync("hello", "en", "zh_cn", cacheCfg, r => updates.Add(r), CancellationToken.None,
                bypassCacheServiceId: "fake-cache").GetAwaiter().GetResult();
            Eq(okCalls, 2, "bypass cache forces fresh request");
            Check(updates.LastOrDefault() is { FromCache: false }, "bypass result not from cache");
            updates.Clear();
            coord.TranslateAsync("hello", "en", "zh_cn", cacheCfg, r => updates.Add(r), CancellationToken.None,
                useCache: false).GetAwaiter().GetResult();
            Eq(okCalls, 3, "useCache false forces fresh request");

            bool fail = true;
            int flakyCalls = 0;
            coord.Register(new QuotaFakeService("fake-flaky", ctx =>
            {
                Interlocked.Increment(ref flakyCalls);
                return fail
                    ? ServiceResult.Fail(ctx.Config.Id, "fake-flaky", "模拟失败")
                    : new ServiceResult
                    {
                        ServiceId = ctx.Config.Id, ServiceName = "fake-flaky",
                        Status = ResultStatus.Success, Text = "恢复", ElapsedMs = 1,
                    };
            }));
            var flakyCfg = new List<ServiceConfig> { new() { Id = "fake-flaky", Enabled = true } };
            for (int i = 0; i < 2; i++)
            {
                updates.Clear();
                coord.TranslateAsync("fail-" + i, "en", "zh_cn", flakyCfg, r => updates.Add(r), CancellationToken.None).GetAwaiter().GetResult();
                Check(updates.LastOrDefault()?.Status == ResultStatus.Error, "flaky failure reported " + i);
            }
            Eq(flakyCalls, 2, "two failures reach service");
            Eq(coord.Health.GetSnapshot("fake-flaky").State, ServiceHealthState.Open, "coordinator opens circuit");
            updates.Clear();
            coord.TranslateAsync("fail-3", "en", "zh_cn", flakyCfg, r => updates.Add(r), CancellationToken.None).GetAwaiter().GetResult();
            Eq(flakyCalls, 2, "open circuit skips service request");
            Check(updates.LastOrDefault() is { Status: ResultStatus.Error } &&
                  updates.Last().Error.Contains("暂时跳过", StringComparison.Ordinal), "circuit skip result explains state");
            clock = clock.AddSeconds(61);
            fail = false;
            updates.Clear();
            coord.TranslateAsync("recover", "en", "zh_cn", flakyCfg, r => updates.Add(r), CancellationToken.None).GetAwaiter().GetResult();
            Eq(flakyCalls, 3, "half-open request probes service");
            Check(updates.LastOrDefault() is { Status: ResultStatus.Success }, "probe success delivered");
            Eq(coord.Health.GetSnapshot("fake-flaky").State, ServiceHealthState.Closed, "successful probe closes circuit");
            coord.ResetHealth("fake-flaky");
            Eq(coord.Health.GetSnapshot("fake-flaky").State, ServiceHealthState.Closed, "manual reset closes circuit");
        }
        finally
        {
            NetworkStatus.ProbeOverride = null;
            try { Directory.Delete(dir, true); } catch { }
        }
    }

    private static void HealthResetCheck(ServiceHealthMonitor health)
    {
        health.RecordFailure("svc", "e1");
        health.RecordFailure("svc", "e2");
        health.RecordFailure("svc", "e3");
        health.Reset("svc");
        Check(health.TryAcquire("svc", out _), "manual reset clears open circuit");
    }

    private static void TestNetworkOfflineSkip()
    {
        Console.WriteLine("[NetworkStatus]");
        var dir = Path.Combine(Path.GetTempPath(), "MeteorFlash-test-net-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        try
        {
            NetworkStatus.ProbeOverride = () => false;
            using (var coord = new TranslationCoordinator(Path.Combine(dir, "models"), null, dir, 1))
            {
                int onlineCalls = 0, localCalls = 0;
                coord.Register(new FakeService("fake-online", () => onlineCalls++, requiresNetwork: true));
                coord.Register(new FakeService("fake-local", () => localCalls++, requiresNetwork: false));
                var cfg = new List<ServiceConfig>
                {
                    new() { Id = "fake-online", Enabled = true },
                    new() { Id = "fake-local", Enabled = true },
                };
                var updates = new List<ServiceResult>();
                coord.TranslateAsync("hello", "en", "zh_cn", cfg, r => updates.Add(r), CancellationToken.None).GetAwaiter().GetResult();

                Eq(onlineCalls, 0, "offline skips online service request");
                Eq(localCalls, 1, "offline still runs local service");
                var online = updates.LastOrDefault(r => r.ServiceId == "fake-online");
                Check(online != null && online.Status == ResultStatus.Offline, "offline online-service marked Offline",
                    online == null ? "null" : online.Status.ToString());
                var local = updates.LastOrDefault(r => r.ServiceId == "fake-local");
                Check(local != null && local.Status == ResultStatus.Success, "offline local-service succeeds");
            }

            NetworkStatus.ProbeOverride = () => true;
            using (var coord = new TranslationCoordinator(Path.Combine(dir, "models"), null, dir, 1))
            {
                int calls = 0;
                coord.Register(new FakeService("fake-online", () => calls++, requiresNetwork: true));
                var cfg = new List<ServiceConfig> { new() { Id = "fake-online", Enabled = true } };
                var updates = new List<ServiceResult>();
                coord.TranslateAsync("hello", "en", "zh_cn", cfg, r => updates.Add(r), CancellationToken.None).GetAwaiter().GetResult();
                Eq(calls, 1, "online invokes online service");
                Check(updates.Any(r => r.Status == ResultStatus.Success), "online service success propagated");
            }

            NetworkStatus.ProbeOverride = null;
            NetworkStatus.Invalidate();
            var real = NetworkStatus.IsOnline; // 真实检测不应抛异常
            Check(real || !real, "real network probe completes");
        }
        finally
        {
            NetworkStatus.ProbeOverride = null;
            try { Directory.Delete(dir, true); } catch { }
        }
    }

    private sealed class FakeService : ITranslationService
    {
        private readonly Action _onCall;
        public FakeService(string id, Action onCall, bool requiresNetwork)
        {
            Id = id;
            _onCall = onCall;
            RequiresNetwork = requiresNetwork;
        }
        public string Id { get; }
        public string Name => Id;
        public bool RequiresNetwork { get; }
        public Task<ServiceResult> TranslateAsync(TranslationContext ctx, CancellationToken ct)
        {
            _onCall();
            return Task.FromResult(new ServiceResult
            {
                ServiceId = Id,
                ServiceName = Name,
                Status = ResultStatus.Success,
                Text = "mock:" + ctx.Text,
                ElapsedMs = 1,
            });
        }
    }

    private sealed class AsyncFakeService : ITranslationService
    {
        private readonly Func<TranslationContext, CancellationToken, Task<ServiceResult>> _fn;
        public AsyncFakeService(string id, Func<TranslationContext, CancellationToken, Task<ServiceResult>> fn)
        {
            Id = id;
            _fn = fn;
        }
        public string Id { get; }
        public string Name => ServiceCatalog.DisplayName(Id);
        public Task<ServiceResult> TranslateAsync(TranslationContext ctx, CancellationToken ct) => _fn(ctx, ct);
    }

    private sealed class PanelHost : IPanelHost
    {
        public PanelHost(SettingsStore store, TranslationCoordinator coordinator)
        {
            Store = store;
            Coordinator = coordinator;
        }
        public SettingsStore Store { get; }
        public AppSettings Settings => Store.Current;
        public TranslationCoordinator Coordinator { get; }
        public void SaveSettings() => Store.Save();
        public void ApplySettingsChanges() { }
        public void OpenConfig() { }
        public void ExitApp() { }
    }

    private static string? FindUp(params string[] parts)
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        for (int i = 0; i < 7 && dir != null; i++, dir = dir.Parent)
        {
            var p = Path.Combine(new[] { dir.FullName }.Concat(parts).ToArray());
            if (File.Exists(p)) return p;
        }
        return null;
    }
}
