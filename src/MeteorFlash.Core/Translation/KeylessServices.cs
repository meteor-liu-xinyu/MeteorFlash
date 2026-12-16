using System.Diagnostics;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;

namespace MeteorFlash.Core.Translation;

/// <summary>火山翻译（社区免配置接口，无 key）。</summary>
public sealed class VolcengineService : ITranslationService
{
    private const string Url = "https://translate.volcengine.com/crx/translate/v1/";
    public string Id => ServiceCatalog.Volcengine;
    public string Name => "火山翻译";

    private static readonly Dictionary<string, string> Map = new()
    {
        ["zh_cn"] = "zh", ["zh_tw"] = "zh", ["en"] = "en", ["ja"] = "ja", ["ko"] = "ko",
        ["fr"] = "fr", ["de"] = "de", ["es"] = "es", ["ru"] = "ru", ["it"] = "it",
        ["pt_pt"] = "pt", ["pt_br"] = "pt", ["tr"] = "tr", ["vi"] = "vi", ["id"] = "id",
        ["th"] = "th", ["ms"] = "ms", ["ar"] = "ar", ["hi"] = "hi", ["nl"] = "nl", ["pl"] = "pl",
    };

    public async Task<ServiceResult> TranslateAsync(TranslationContext ctx, CancellationToken ct)
    {
        var sw = Stopwatch.StartNew();
        if (!Map.TryGetValue(ctx.From, out var from) || !Map.TryGetValue(ctx.To, out var to))
            return ServiceUtil.Fail(ctx, $"火山翻译不支持该语言对（{Lang.Name(ctx.From)} → {Lang.Name(ctx.To)}）", sw);

        try
        {
            var body = JsonSerializer.Serialize(new { source_language = from, target_language = to, text = ctx.Text });
            using var req = new HttpRequestMessage(HttpMethod.Post, Url)
            {
                Content = new StringContent(body, Encoding.UTF8, "application/json"),
            };
            using var resp = await ctx.Http.SendAsync(req, HttpCompletionOption.ResponseContentRead, ct).ConfigureAwait(false);
            var txt = await resp.Content.ReadAsStringAsync(ct).ConfigureAwait(false);
            if (!resp.IsSuccessStatusCode)
                return ServiceUtil.Fail(ctx, $"HTTP {(int)resp.StatusCode}: {ServiceUtil.Short(txt)}", sw);

            using var doc = JsonDocument.Parse(txt);
            if (doc.RootElement.TryGetProperty("translation", out var tr) && tr.ValueKind == JsonValueKind.String)
            {
                var s = tr.GetString() ?? "";
                if (s.Length > 0) return ServiceUtil.Ok(ctx, s, sw);
            }
            return ServiceUtil.Fail(ctx, "响应缺少 translation 字段: " + ServiceUtil.Short(txt), sw);
        }
        catch (OperationCanceledException) { throw; }
        catch (Exception ex)
        {
            return ServiceUtil.Fail(ctx, ex.Message, sw);
        }
    }
}

/// <summary>腾讯翻译君（微信小程序接口，社区插件方案）。</summary>
public sealed class TencentService : ITranslationService
{
    private const string Url = "https://wxapp.translator.qq.com/api/translate";
    private const string Ua = "Mozilla/5.0 (iPhone; CPU iPhone OS 16_3_1 like Mac OS X) AppleWebKit/605.1.15 (KHTML, like Gecko) Mobile/15E148 MicroMessenger/8.0.32(0x18002035) NetType/WIFI Language/zh_TW";
    public string Id => ServiceCatalog.Tencent;
    public string Name => "腾讯翻译君";

    private static readonly Dictionary<string, string> Map = new()
    {
        ["zh_cn"] = "zh", ["zh_tw"] = "zh-TW", ["en"] = "en", ["ja"] = "ja", ["ko"] = "ko",
        ["fr"] = "fr", ["es"] = "es", ["ru"] = "ru", ["de"] = "de", ["it"] = "it",
        ["tr"] = "tr", ["pt_pt"] = "pt", ["pt_br"] = "pt", ["vi"] = "vi", ["id"] = "id",
        ["th"] = "th", ["ms"] = "ms", ["ar"] = "ar", ["hi"] = "hi",
    };

    public async Task<ServiceResult> TranslateAsync(TranslationContext ctx, CancellationToken ct)
    {
        var sw = Stopwatch.StartNew();
        if (!Map.TryGetValue(ctx.From, out var from) || !Map.TryGetValue(ctx.To, out var to))
            return ServiceUtil.Fail(ctx, $"腾讯翻译君不支持该语言对（{Lang.Name(ctx.From)} → {Lang.Name(ctx.To)}）", sw);

        try
        {
            var url = $"{Url}?source=auto&target=auto&sourceText={Uri.EscapeDataString(ctx.Text)}" +
                      $"&platform=WeChat_APP&guid=oqdgX0SIwhvM0TmqzTHghWBvfk22" +
                      $"&candidateLangs={Uri.EscapeDataString(from + "|" + to)}";
            using var req = new HttpRequestMessage(HttpMethod.Get, url);
            req.Headers.TryAddWithoutValidation("User-Agent", Ua);
            req.Headers.Referrer = new Uri("https://servicewechat.com/wxb1070eabc6f9107e/117/page-frame.html");
            using var resp = await ctx.Http.SendAsync(req, HttpCompletionOption.ResponseContentRead, ct).ConfigureAwait(false);
            var txt = await resp.Content.ReadAsStringAsync(ct).ConfigureAwait(false);
            if (!resp.IsSuccessStatusCode)
                return ServiceUtil.Fail(ctx, $"HTTP {(int)resp.StatusCode}: {ServiceUtil.Short(txt)}", sw);

            using var doc = JsonDocument.Parse(txt);
            if (doc.RootElement.TryGetProperty("targetText", out var tr) && tr.ValueKind == JsonValueKind.String)
            {
                var s = tr.GetString() ?? "";
                if (s.Length > 0) return ServiceUtil.Ok(ctx, s, sw);
            }
            return ServiceUtil.Fail(ctx, "响应缺少 targetText: " + ServiceUtil.Short(txt), sw);
        }
        catch (OperationCanceledException) { throw; }
        catch (Exception ex)
        {
            return ServiceUtil.Fail(ctx, ex.Message, sw);
        }
    }
}

/// <summary>彩云小译（社区插件方案，偏意译，仅支持少量语种）。</summary>
public sealed class CaiyunService : ITranslationService
{
    private const string Url = "https://interpreter.cyapi.cn/v1/translator";
    public string Id => ServiceCatalog.Caiyun;
    public string Name => "彩云小译";

    private static readonly Dictionary<string, string> Map = new()
    {
        ["zh_cn"] = "zh", ["zh_tw"] = "zh", ["en"] = "en", ["ja"] = "ja", ["ko"] = "ko",
        ["fr"] = "fr", ["es"] = "es", ["ru"] = "ru",
    };

    public async Task<ServiceResult> TranslateAsync(TranslationContext ctx, CancellationToken ct)
    {
        var sw = Stopwatch.StartNew();
        if (!Map.TryGetValue(ctx.From, out var from) || !Map.TryGetValue(ctx.To, out var to))
            return ServiceUtil.Fail(ctx, $"彩云小译不支持该语言对（{Lang.Name(ctx.From)} → {Lang.Name(ctx.To)}）", sw);

        try
        {
            var body = JsonSerializer.Serialize(new
            {
                source = ctx.Text,
                detect = true,
                os_type = "ios",
                device_id = "F1F902F7-1780-4C88-848D-71F35D88A602",
                trans_type = $"{from}2{to}",
                media = "text",
                request_id = Environment.TickCount64 % 1000000000,
                user_id = "",
                dict = true,
            });
            using var req = new HttpRequestMessage(HttpMethod.Post, Url)
            {
                Content = new StringContent(body, Encoding.UTF8, "application/json"),
            };
            req.Headers.TryAddWithoutValidation("x-authorization", "token ssdj273ksdiwi923bsd9");
            req.Headers.TryAddWithoutValidation("user-agent", "caiyunInterpreter/5 CFNetwork/1404.0.5 Darwin/22.3.0");
            using var resp = await ctx.Http.SendAsync(req, HttpCompletionOption.ResponseContentRead, ct).ConfigureAwait(false);
            var txt = await resp.Content.ReadAsStringAsync(ct).ConfigureAwait(false);
            if (!resp.IsSuccessStatusCode)
                return ServiceUtil.Fail(ctx, $"HTTP {(int)resp.StatusCode}: {ServiceUtil.Short(txt)}", sw);

            using var doc = JsonDocument.Parse(txt);
            if (doc.RootElement.TryGetProperty("target", out var tr) && tr.ValueKind == JsonValueKind.String)
            {
                var s = tr.GetString() ?? "";
                if (s.Length > 0) return ServiceUtil.Ok(ctx, s, sw);
            }
            return ServiceUtil.Fail(ctx, "响应缺少 target: " + ServiceUtil.Short(txt), sw);
        }
        catch (OperationCanceledException) { throw; }
        catch (Exception ex)
        {
            return ServiceUtil.Fail(ctx, ex.Message, sw);
        }
    }
}

/// <summary>Naver Papago（社区插件方案，韩语/小语种强项）。</summary>
public sealed class PapagoService : ITranslationService
{
    private const string Url = "https://papago.naver.com/api/text/translation";
    public string Id => ServiceCatalog.Papago;
    public string Name => "Papago";

    private static readonly Dictionary<string, string> Map = new()
    {
        ["zh_cn"] = "zh-CN", ["zh_tw"] = "zh-TW", ["en"] = "en", ["ja"] = "ja", ["ko"] = "ko",
        ["fr"] = "fr", ["de"] = "de", ["es"] = "es", ["ru"] = "ru", ["it"] = "it",
        ["pt_pt"] = "pt", ["pt_br"] = "pt", ["th"] = "th", ["vi"] = "vi", ["id"] = "id", ["hi"] = "hi",
    };

    public async Task<ServiceResult> TranslateAsync(TranslationContext ctx, CancellationToken ct)
    {
        var sw = Stopwatch.StartNew();
        if (!Map.TryGetValue(ctx.From, out var from) || !Map.TryGetValue(ctx.To, out var to))
            return ServiceUtil.Fail(ctx, $"Papago 不支持该语言对（{Lang.Name(ctx.From)} → {Lang.Name(ctx.To)}）", sw);

        try
        {
            var form = new FormUrlEncodedContent(new Dictionary<string, string>
            {
                ["source"] = from,
                ["target"] = to,
                ["text"] = ctx.Text,
                ["dict"] = "false",
                ["useGlossary"] = "false",
                ["honorific"] = "false",
            });
            using var req = new HttpRequestMessage(HttpMethod.Post, Url) { Content = form };
            req.Content.Headers.ContentType = new MediaTypeHeaderValue("application/x-www-form-urlencoded") { CharSet = "UTF-8" };
            using var resp = await ctx.Http.SendAsync(req, HttpCompletionOption.ResponseContentRead, ct).ConfigureAwait(false);
            var txt = await resp.Content.ReadAsStringAsync(ct).ConfigureAwait(false);
            if (!resp.IsSuccessStatusCode)
                return ServiceUtil.Fail(ctx, $"HTTP {(int)resp.StatusCode}: {ServiceUtil.Short(txt)}", sw);

            using var doc = JsonDocument.Parse(txt);
            if (doc.RootElement.TryGetProperty("translatedText", out var tr) && tr.ValueKind == JsonValueKind.String)
            {
                var s = tr.GetString() ?? "";
                if (s.Length > 0) return ServiceUtil.Ok(ctx, s, sw);
            }
            return ServiceUtil.Fail(ctx, "响应缺少 translatedText: " + ServiceUtil.Short(txt), sw);
        }
        catch (OperationCanceledException) { throw; }
        catch (Exception ex)
        {
            return ServiceUtil.Fail(ctx, ex.Message, sw);
        }
    }
}
