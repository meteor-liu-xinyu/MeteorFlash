using System.Net;
using MeteorFlash.Core.Dictionary;
using MeteorFlash.Core.Offline;

namespace MeteorFlash.Core.Translation;

/// <summary>翻译协调器：按启用的服务并发请求，逐个回调结果，单服务失败互不影响。</summary>
public sealed class TranslationCoordinator : IDisposable
{
    private readonly HttpClient _http;
    private readonly Dictionary<string, ITranslationService> _services = new(StringComparer.OrdinalIgnoreCase);

    public Ecdict Dictionary { get; }
    public OfflineClient Offline { get; }
    public ServiceHealthMonitor Health { get; }
    public TranslationCache Cache { get; }

    /// <summary>额度用量变化（预扣 / 失败退回）时回调，宿主用于立即落盘配置。</summary>
    public Action? QuotaChanged { get; set; }

    public TranslationCoordinator(string modelsDirectory, string? hostPath = null, string? dictDirectory = null, int idleMinutes = 3,
        ServiceHealthMonitor? health = null, TranslationCache? cache = null)
    {
        Health = health ?? new ServiceHealthMonitor();
        Cache = cache ?? new TranslationCache();
        var handler = new SocketsHttpHandler
        {
            AutomaticDecompression = DecompressionMethods.All,
            AllowAutoRedirect = true,
            PooledConnectionLifetime = TimeSpan.FromMinutes(5),
            MaxConnectionsPerServer = 8,
        };
        _http = new HttpClient(handler) { Timeout = Timeout.InfiniteTimeSpan };
        _http.DefaultRequestHeaders.UserAgent.ParseAdd(
            "Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/120.0.0.0 Safari/537.36");

        Dictionary = new Ecdict(dictDirectory);
        Offline = new OfflineClient(modelsDirectory, hostPath, idleMinutes);

        Register(new LocalService(Dictionary, Offline));
        Register(new VolcengineService());
        Register(new TencentService());
        Register(new CaiyunService());
        Register(new PapagoService());
        Register(new VolcMtService());
        Register(new NiutransService());
        Register(new BaiduService());
        Register(new OpenAiCompatibleService());
    }

    public void Register(ITranslationService service) => _services[service.Id] = service;

    /// <summary>取得配置对应的服务实例；自定义服务按需注册 OpenAI 兼容实例。</summary>
    private ITranslationService? ResolveService(ServiceConfig cfg)
    {
        if (_services.TryGetValue(cfg.Id, out var svc)) return svc;
        if (cfg.IsCustom || ServiceCatalog.IsCustomId(cfg.Id))
        {
            svc = new OpenAiCompatibleService(cfg.Id, ServiceCatalog.DisplayName(cfg));
            _services[cfg.Id] = svc;
            return svc;
        }
        return null;
    }

    public IReadOnlyList<ServiceConfig> EnabledServices(AppSettings settings)
    {
        var list = new List<ServiceConfig>();
        foreach (var s in settings.Services)
        {
            if (!s.Added || !s.Enabled) continue;
            if (ResolveService(s) == null) continue;
            list.Add(s);
        }
        return list;
    }

    public async Task TranslateAsync(
        string text,
        string from,
        string to,
        IEnumerable<ServiceConfig> configs,
        Action<ServiceResult> onUpdate,
        CancellationToken ct,
        string? secondTarget = null,
        bool useCache = true,
        string? bypassCacheServiceId = null,
        AppSettings? settings = null)
    {
        if (string.IsNullOrWhiteSpace(text)) return;
        var effFrom = Lang.ResolveSource(from, text);
        var effTo = Lang.ResolveTarget(from, to, text, secondTarget);

        var online = NetworkStatus.IsOnline;
        var tasks = new List<Task>();
        bool reservedAny = false;
        foreach (var cfg in configs)
        {
            var svc = ResolveService(cfg);
            if (svc == null) continue;

            // 离线服务的解码质量也会改变结果，纳入缓存键避免切换 beam 后命中旧译文
            var cacheVariant = svc.RequiresNetwork ? "" : "beam=" + AppSettings.NormalizeBeamSize(settings?.OfflineBeamSize ?? 1);
            var cacheKey = TranslationCache.BuildKey(cfg.Id, effFrom, effTo, cfg, text, cacheVariant);
            var bypassCache = string.Equals(cfg.Id, bypassCacheServiceId, StringComparison.OrdinalIgnoreCase);
            if (useCache && !bypassCache && Cache.TryGet(cacheKey, out var cached) && cached != null)
            {
                onUpdate(cached);
                continue;
            }

            if (!online && svc.RequiresNetwork)
            {
                // 没联网就不发请求：直接标记为「未联网」跳过，不产生网络错误
                onUpdate(ServiceResult.Offline(cfg.Id, ServiceCatalog.DisplayName(cfg)));
                continue;
            }

            // 在线服务熔断：连续失败后短路跳过，避免每次翻译都白等超时；冷却后自动放行探测请求
            if (svc.RequiresNetwork && !Health.TryAcquire(cfg.Id, out var retryAfter))
            {
                var seconds = Math.Max(1, (int)Math.Ceiling(retryAfter.TotalSeconds));
                onUpdate(ServiceResult.Fail(cfg.Id, ServiceCatalog.DisplayName(cfg),
                    $"暂时跳过：连续失败，约 {seconds} 秒后自动重试（点重试可立即恢复）"));
                continue;
            }

            // 官方 API 服务按本机累计用量拦截超限请求，避免超出免费额度产生费用
            int reserved = 0;
            if (ServiceQuota.IsTracking(cfg))
            {
                reserved = ServiceQuota.CountChars(text);
                if (!ServiceQuota.TryReserve(cfg, reserved, DateTimeOffset.Now, out var quotaError))
                {
                    onUpdate(ServiceResult.Fail(cfg.Id, ServiceCatalog.DisplayName(cfg), quotaError));
                    continue;
                }
                reservedAny = true;
            }

            onUpdate(ServiceResult.Running(cfg.Id, ServiceCatalog.DisplayName(cfg)));
            tasks.Add(RunOneAsync(svc, cfg, text, effFrom, effTo, onUpdate, ct, reserved, cacheKey, useCache, settings));
        }
        if (reservedAny) QuotaChanged?.Invoke();
        await Task.WhenAll(tasks).ConfigureAwait(false);
    }

    private async Task RunOneAsync(
        ITranslationService svc, ServiceConfig cfg, string text, string from, string to,
        Action<ServiceResult> onUpdate, CancellationToken ct, int reservedChars, string cacheKey, bool useCache,
        AppSettings? settings)
    {
        var timeoutSeconds = cfg.Id == ServiceCatalog.OpenAi || cfg.IsCustom ? 60 : 20;
        using var cts = CancellationTokenSource.CreateLinkedTokenSource(ct);
        cts.CancelAfter(TimeSpan.FromSeconds(timeoutSeconds));
        ServiceResult? result = null;
        bool success = false;
        try
        {
            var ctx = new TranslationContext
            {
                Text = text,
                From = from,
                To = to,
                Config = cfg,
                Http = _http,
                Settings = settings,
            };
            result = await svc.TranslateAsync(ctx, cts.Token).ConfigureAwait(false);
            success = result.Status == ResultStatus.Success;
        }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested)
        {
            result = ServiceResult.Fail(cfg.Id, ServiceCatalog.DisplayName(cfg), $"请求超时（{timeoutSeconds}s）", timeoutSeconds * 1000);
        }
        catch (OperationCanceledException)
        {
            result = null; // 整批取消，不回调；预扣字符在 finally 退回
        }
        catch (Exception ex)
        {
            result = ServiceResult.Fail(cfg.Id, ServiceCatalog.DisplayName(cfg), ex.Message);
        }
        finally
        {
            if (reservedChars > 0 && !success)
            {
                ServiceQuota.Refund(cfg, reservedChars);
                QuotaChanged?.Invoke();
            }
        }
        if (result != null && !ct.IsCancellationRequested)
        {
            if (svc.RequiresNetwork)
            {
                if (result.Status == ResultStatus.Success) Health.RecordSuccess(cfg.Id);
                else if (result.Status == ResultStatus.Error) Health.RecordFailure(cfg.Id, result.Error);
            }
            if (useCache && result.Status == ResultStatus.Success)
                Cache.Set(cacheKey, result);
            onUpdate(result);
        }
    }

    /// <summary>手动重试某服务时解除其熔断状态。</summary>
    public void ResetHealth(string serviceId) => Health.Reset(serviceId);

    public void Dispose()
    {
        _http.Dispose();
        Offline.DisposeAsync().AsTask().GetAwaiter().GetResult();
    }
}
