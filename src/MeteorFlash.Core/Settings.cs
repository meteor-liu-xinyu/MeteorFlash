using System.Text.Json;
using System.Text.Json.Serialization;
using MeteorFlash.Core.Security;

namespace MeteorFlash.Core;

public sealed class ServiceConfig
{
    public string Id { get; set; } = "";
    public bool Enabled { get; set; }
    /// <summary>
    /// 是否已添加到服务设置列表。内置服务被「移除」时只置为 false，保留凭据与额度配置以便重新添加；
    /// 旧版本配置没有此字段，默认 true（升级后已有服务全部继续显示）。
    /// </summary>
    public bool Added { get; set; } = true;
    /// <summary>用户自建的自定义服务（OpenAI Chat Completions 兼容接口）。</summary>
    public bool IsCustom { get; set; }
    /// <summary>自定义服务的显示名称；内置服务为空，按 Id 取 ServiceCatalog 中的名称。</summary>
    public string Name { get; set; } = "";
    /// <summary>凭据一：API Key / Access Key ID / App ID（按服务而定）。</summary>
    [JsonConverter(typeof(ProtectedStringConverter))]
    public string ApiKey { get; set; } = "";
    /// <summary>凭据二：Secret Key / 密钥 / API Key（按服务而定）。</summary>
    [JsonConverter(typeof(ProtectedStringConverter))]
    public string SecretKey { get; set; } = "";
    public string BaseUrl { get; set; } = "";
    public string Model { get; set; } = "";
    public string SystemPrompt { get; set; } = "";
    /// <summary>每期免费额度上限（字符）：-1 未设置（用官方文档默认值），0 不限制，正数为上限。</summary>
    public int QuotaLimit { get; set; } = -1;
    /// <summary>本期已用字符数（本地累计，用于避免超出免费额度产生费用）。</summary>
    public int QuotaUsed { get; set; }
    /// <summary>用量所属周期（月度 yyyy-MM / 每日 yyyy-MM-dd），跨期自动清零。</summary>
    public string QuotaPeriodKey { get; set; } = "";

    public ServiceConfig Clone() => (ServiceConfig)MemberwiseClone();
}

public sealed class AppSettings
{
    /// <summary>2：服务列表支持「添加 / 移除」管理（ServiceConfig.Added）。</summary>
    public const int CurrentSchemaVersion = 2;
    public int SchemaVersion { get; set; } = CurrentSchemaVersion;

    // 翻译快捷键：有选中文本则划词翻译，没有则呼出面板（RegisterHotKey 字符串形式，见 HotkeySpec）
    public string Hotkey { get; set; } = "Ctrl+Alt+D";

    // 旧版本双热键字段，仅用于读取迁移；保存时不再写出
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? HotkeySelection { get; set; }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? HotkeyPanel { get; set; }

    // 主题：system / dark / light
    public string Theme { get; set; } = "system";
    public double PanelWidth { get; set; } = 350;
    public double FontSize { get; set; } = 16;
    // 面板半透明度（30–100，100 为不透明；按 5% 一档）
    public int PanelOpacity { get; set; } = 100;
    public int SettingsOpacity { get; set; } = 100;

    /// <summary>把不透明度钳制到 30–100 并取整到最近的 5%。</summary>
    public static int SnapOpacity(int value)
    {
        value = Math.Clamp(value, 30, 100);
        return Math.Clamp((int)Math.Round(value / 5.0, MidpointRounding.AwayFromZero) * 5, 30, 100);
    }

    public string SourceLanguage { get; set; } = Lang.Auto;
    public string TargetLanguage { get; set; } = "zh_cn";
    // 第二目标语言：源语言为自动检测、且检测到的语言等于目标语言时改用它作目标
    public string SecondTargetLanguage { get; set; } = "en";
    public string LastSourceText { get; set; } = "";

    // 动态翻译：面板输入停顿后自动翻译
    public bool DynamicTranslate { get; set; }
    // 本地翻译缓存：仅当前进程内存（LRU + TTL），退出即清空
    public bool EnableTranslationCache { get; set; } = true;
    // 精简显示：划词/取词结果不显示原文输入区；隐藏语言栏
    public bool HideSource { get; set; }
    public bool HideLanguageBar { get; set; }
    // 记住上次窗口位置（拖动后保存，下次打开沿用；关闭时跟随鼠标）
    public bool RememberPosition { get; set; }
    public int? LastPanelX { get; set; }
    public int? LastPanelY { get; set; }

    public bool Pinned { get; set; }
    public bool HideAfterCopy { get; set; } = true;

    public bool SelectionAssistantEnabled { get; set; } = true;
    public bool SelectionTriggerDrag { get; set; } = true;
    public bool SelectionTriggerDoubleClick { get; set; } = true;
    /// <summary>
    /// 取词兼容模式（默认关闭）：安全读取不到选区时，允许受控模拟一次 Ctrl+C 并备份/还原剪贴板。
    /// 仅对通过了 SelectionGuard 的前台窗口生效，失败时不会触发截图等敏感程序。
    /// </summary>
    public bool SelectionCompatibilityMode { get; set; }
    /// <summary>
    /// PDF 阅读器优先使用受控 Ctrl+C 取词（默认开启）。部分阅读器读取 LaTeX PDF 时
    /// UI Automation TextPattern 的选区文本会偏移，剪贴板复制才是实际选中的内容。
    /// </summary>
    public bool SelectionPreferClipboardForPdf { get; set; } = true;
    public string[] SelectionExcludeProcesses { get; set; } =
    {
        "MeteorFlash", "MeteorFlash.App", "keepass", "1Password", "Bitwarden", "KeePassXC"
    };

    public int OfflineIdleMinutes { get; set; } = 3;
    public bool OfflineAlwaysOn { get; set; }
    /// <summary>离线整句翻译束宽：1 贪心（最快），2 / 4 为 beam search（质量优先）。</summary>
    public int OfflineBeamSize { get; set; } = 1;

    public static int NormalizeBeamSize(int value) =>
        value >= 4 ? 4 : value >= 2 ? 2 : 1;

    public bool AutoStart { get; set; }

    public List<ServiceConfig> Services { get; set; } = new();

    /// <summary>补齐缺失的内置服务并去掉未知项。</summary>
    public void EnsureDefaults()
    {
        foreach (var def in ServiceCatalog.Defaults)
        {
            var existing = Services.FirstOrDefault(s => s.Id == def.Id);
            if (existing == null)
            {
                // 克隆默认项：Defaults 是静态模板，不能让某个配置文件的修改污染其它实例
                Services.Add(def.Clone());
            }
            else if (string.IsNullOrEmpty(existing.BaseUrl) && !string.IsNullOrEmpty(def.BaseUrl))
            {
                existing.BaseUrl = def.BaseUrl;
                if (string.IsNullOrEmpty(existing.Model)) existing.Model = def.Model;
            }
        }
    }

    public ServiceConfig? Find(string id) => Services.FirstOrDefault(s => string.Equals(s.Id, id, StringComparison.OrdinalIgnoreCase));

    /// <summary>已添加（显示在服务设置列表）的服务。</summary>
    public IEnumerable<ServiceConfig> AddedServices() => Services.Where(s => s.Added);
}

public static class ServiceCatalog
{
    public const string Local = "local";
    public const string OpenAi = "openai";
    public const string Volcengine = "volcengine";
    public const string Tencent = "tencent";
    public const string Caiyun = "caiyun";
    public const string Papago = "papago";
    public const string VolcMt = "volc_mt";
    public const string Niutrans = "niutrans";
    public const string Baidu = "baidu";
    public const string CustomIdPrefix = "custom_";

    public const string DefaultOpenAiPrompt =
        "You are a professional translation engine. Translate the user's text into the requested target language. Output only the translation, without explanations or quotes.";

    public static readonly ServiceConfig[] Defaults =
    {
        new() { Id = Local, Enabled = true },
        new() { Id = Volcengine, Enabled = true },
        new() { Id = Tencent, Enabled = true },
        new() { Id = Caiyun, Enabled = true },
        new() { Id = Papago, Enabled = true },
        new() { Id = VolcMt, Enabled = false },
        new() { Id = Niutrans, Enabled = false },
        new() { Id = Baidu, Enabled = false },
        new()
        {
            Id = OpenAi, Enabled = false,
            BaseUrl = "https://api.openai.com/v1", Model = "gpt-4o-mini",
            SystemPrompt = DefaultOpenAiPrompt
        },
    };

    public static string NewCustomId() => CustomIdPrefix + Guid.NewGuid().ToString("N")[..8];

    public static bool IsCustomId(string? id) =>
        !string.IsNullOrEmpty(id) && id.StartsWith(CustomIdPrefix, StringComparison.OrdinalIgnoreCase);

    public static string DisplayName(string id) => id switch
    {
        Local => "离线翻译",
        OpenAi => "OpenAI 兼容",
        Volcengine => "火山翻译",
        Tencent => "腾讯翻译君",
        Caiyun => "彩云小译",
        Papago => "Papago",
        VolcMt => "火山引擎机器翻译",
        Niutrans => "小牛翻译",
        Baidu => "百度翻译",
        _ => id,
    };

    /// <summary>按配置取显示名称：自定义服务用用户填写的名称，内置服务用目录名称。</summary>
    public static string DisplayName(ServiceConfig cfg) =>
        cfg.IsCustom
            ? (string.IsNullOrWhiteSpace(cfg.Name) ? "自定义服务" : cfg.Name.Trim())
            : DisplayName(cfg.Id);

    /// <summary>是否已具备发起翻译所需的最少配置（未配置凭据的内置服务添回列表时保持关闭）。</summary>
    public static bool HasRequiredConfig(ServiceConfig cfg)
    {
        string baseUrl = (cfg.BaseUrl ?? "").Trim();
        string model = (cfg.Model ?? "").Trim();
        if (cfg.IsCustom) return baseUrl.Length > 0 && model.Length > 0;
        return cfg.Id switch
        {
            VolcMt or Niutrans or Baidu => (cfg.ApiKey ?? "").Trim().Length > 0 && (cfg.SecretKey ?? "").Trim().Length > 0,
            OpenAi => baseUrl.Length > 0 && model.Length > 0,
            _ => true,
        };
    }

    /// <summary>服务是否已保存过用户配置（凭据、额度、自定义接口等）；免配置服务没有可配置项。</summary>
    public static bool HasUserConfiguration(ServiceConfig cfg)
    {
        if (cfg.IsCustom) return true;
        if (cfg.Id is VolcMt or Niutrans or Baidu)
        {
            return (cfg.ApiKey ?? "").Trim().Length > 0 || (cfg.SecretKey ?? "").Trim().Length > 0 ||
                   cfg.QuotaUsed > 0 || cfg.QuotaLimit != -1;
        }
        if (cfg.Id == OpenAi)
        {
            var def = Defaults.First(d => d.Id == OpenAi);
            return (cfg.ApiKey ?? "").Trim().Length > 0 || cfg.QuotaUsed > 0 ||
                   !string.Equals((cfg.BaseUrl ?? "").Trim(), def.BaseUrl, StringComparison.OrdinalIgnoreCase) ||
                   !string.Equals((cfg.Model ?? "").Trim(), def.Model, StringComparison.OrdinalIgnoreCase) ||
                   !string.Equals(cfg.SystemPrompt ?? "", def.SystemPrompt, StringComparison.Ordinal);
        }
        return false;
    }

    public static ServiceConfig? CreateDefault(string id) =>
        Defaults.FirstOrDefault(d => d.Id == id)?.Clone();

    public static bool IsKeylessBuiltIn(string id) =>
        id is Volcengine or Tencent or Caiyun or Papago;
}

public sealed class SettingsStore
{
    private static readonly JsonSerializerOptions JsonOpts = new()
    {
        WriteIndented = true,
        Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
        DefaultIgnoreCondition = JsonIgnoreCondition.Never,
    };

    public string Path { get; }
    public AppSettings Current { get; private set; }

    public event Action<AppSettings>? Changed;

    public SettingsStore(string? path = null)
    {
        var dir = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
        var root = System.IO.Path.Combine(dir, "MeteorFlash");
        Directory.CreateDirectory(root);
        Path = path ?? System.IO.Path.Combine(root, "settings.json");
        var migrated = path == null && MigrateLegacy(root);
        Current = Load();
        Current.EnsureDefaults();
        // 迁移旧目录、补齐内置服务，并把历史明文凭据落盘为 DPAPI 密文
        if (migrated || File.Exists(Path)) Save();
    }

    /// <summary>旧版 pot-meteor 的配置在首次启动新版时复制过来（热键 / 主题 / 服务开关等不丢）。</summary>
    private static bool MigrateLegacy(string root)
    {
        try
        {
            var target = System.IO.Path.Combine(root, "settings.json");
            if (File.Exists(target)) return false;
            var legacy = System.IO.Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "pot-meteor", "settings.json");
            if (!File.Exists(legacy)) return false;
            File.Copy(legacy, target);
            Log.Info("已迁移旧配置: " + legacy);
            return true;
        }
        catch (Exception ex)
        {
            Log.Warn("迁移旧配置失败: " + ex.Message);
            return false;
        }
    }

    private AppSettings Load()
    {
        try
        {
            if (File.Exists(Path))
            {
                var json = File.ReadAllText(Path);
                var s = JsonSerializer.Deserialize<AppSettings>(json, JsonOpts);
                if (s != null)
                {
                    // 旧版 settings.json 的 HotkeySelection 迁移为统一 Hotkey
                    if (!string.IsNullOrWhiteSpace(s.HotkeySelection)) s.Hotkey = s.HotkeySelection!;
                    s.HotkeySelection = null;
                    s.HotkeyPanel = null;
                    // 不透明度统一为 5% 一档
                    s.PanelOpacity = AppSettings.SnapOpacity(s.PanelOpacity);
                    s.SettingsOpacity = AppSettings.SnapOpacity(s.SettingsOpacity);
                    s.OfflineBeamSize = AppSettings.NormalizeBeamSize(s.OfflineBeamSize);
                    // v1 → v2：服务列表改为可管理（添加 / 移除）。历史配置里的服务全部视为已添加，
                    // 保持升级后服务列表与旧版完全一致；自定义服务本身即已添加。
                    if (s.SchemaVersion < AppSettings.CurrentSchemaVersion)
                    {
                        // 旧版没有 Added 字段：现有条目一律视为已添加（反序列化默认值也是 true，此处显式兜底）
                        foreach (var svc in s.Services) svc.Added = true;
                        s.SchemaVersion = AppSettings.CurrentSchemaVersion;
                    }
                    // 旧版进程名迁移（划词排除列表）
                    if (s.SelectionExcludeProcesses is { Length: > 0 })
                        s.SelectionExcludeProcesses = s.SelectionExcludeProcesses
                            .Select(p => p switch
                            {
                                "pot-meteor" => "MeteorFlash",
                                "PotMeteor.App" => "MeteorFlash.App",
                                _ => p,
                            })
                            .ToArray();
                    return s;
                }
            }
        }
        catch (Exception ex)
        {
            Log.Warn("读取设置失败，使用默认值: " + ex.Message);
            try { File.Copy(Path, Path + ".broken", overwrite: true); } catch { }
        }
        return new AppSettings();
    }

    /// <summary>配置读写共用锁：用量回调可能在后台线程触发保存，界面增删服务列表时需持有同一把锁。</summary>
    public object SyncRoot { get; } = new();

    public void Save()
    {
        lock (SyncRoot)
        {
            try
            {
                // 用量统计会在翻译完成后从后台线程触发保存，统一走锁与独立临时文件避免互相覆盖
                var tmp = Path + "." + Environment.ProcessId + ".tmp";
                File.WriteAllText(tmp, JsonSerializer.Serialize(Current, JsonOpts));
                File.Move(tmp, Path, overwrite: true);
                Changed?.Invoke(Current);
            }
            catch (Exception ex)
            {
                Log.Error("保存设置失败", ex);
            }
        }
    }
}
