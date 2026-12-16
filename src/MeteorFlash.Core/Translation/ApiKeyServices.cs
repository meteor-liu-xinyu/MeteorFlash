using System.Diagnostics;
using System.Globalization;
using System.Net.Http.Headers;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace MeteorFlash.Core.Translation;

/// <summary>带 API Key 的官方翻译接口的通用辅助。</summary>
internal static class ApiKeyUtil
{
    public static string Md5Hex(string input) =>
        Convert.ToHexString(MD5.HashData(Encoding.UTF8.GetBytes(input))).ToLowerInvariant();

    public static string Sha256Hex(byte[] data) =>
        Convert.ToHexString(SHA256.HashData(data)).ToLowerInvariant();

    public static string HmacSha256Hex(byte[] key, string data) =>
        Convert.ToHexString(HMACSHA256.HashData(key, Encoding.UTF8.GetBytes(data))).ToLowerInvariant();

    public static string TextOf(JsonElement el) => el.ValueKind switch
    {
        JsonValueKind.String => el.GetString() ?? "",
        JsonValueKind.Null or JsonValueKind.Undefined => "",
        _ => el.GetRawText(),
    };
}

/// <summary>百度翻译通用 API（需 App ID + 密钥；免费额度：标准版 5 万字符/月，个人认证后 100 万字符/月）。</summary>
public sealed class BaiduService : ITranslationService
{
    private const string Url = "https://fanyi-api.baidu.com/api/trans/vip/translate";
    public string Id => ServiceCatalog.Baidu;
    public string Name => "百度翻译";

    private static readonly Dictionary<string, string> Map = new()
    {
        ["zh_cn"] = "zh", ["zh_tw"] = "cht", ["en"] = "en", ["ja"] = "jp", ["ko"] = "kor",
        ["fr"] = "fra", ["es"] = "spa", ["ru"] = "ru", ["de"] = "de", ["it"] = "it", ["tr"] = "tr",
        ["pt_pt"] = "pt", ["pt_br"] = "pot", ["vi"] = "vie", ["id"] = "id", ["th"] = "th",
        ["ms"] = "may", ["ar"] = "ar", ["hi"] = "hi", ["nl"] = "nl", ["pl"] = "pl", ["uk"] = "ukr",
    };

    /// <summary>百度翻译签名：MD5(appId + q + salt + 密钥)，小写十六进制。</summary>
    internal static string Sign(string appId, string text, string salt, string secret) =>
        ApiKeyUtil.Md5Hex(appId + text + salt + secret);

    private static string Hint(string code) => code switch
    {
        "52001" => "请求超时，请重试",
        "52002" => "系统错误，请重试",
        "52003" => "未授权用户：APP ID 不正确或未开通服务",
        "54000" => "必填参数为空",
        "54001" => "签名错误：密钥不正确",
        "54003" => "访问频率受限",
        "54004" => "账户余额不足",
        "54005" => "长文本请求过于频繁",
        "58000" => "客户端 IP 不在白名单中（请检查百度翻译控制台的 IP 白名单设置）",
        "58001" => "译文语言方向不支持",
        "58002" => "服务当前已关闭",
        "90107" => "认证未通过或未生效",
        _ => "",
    };

    public async Task<ServiceResult> TranslateAsync(TranslationContext ctx, CancellationToken ct)
    {
        var sw = Stopwatch.StartNew();
        var appId = ctx.Config.ApiKey.Trim();
        var secret = ctx.Config.SecretKey.Trim();
        if (appId.Length == 0 || secret.Length == 0)
            return ServiceUtil.Fail(ctx, "未配置百度翻译的 APP ID 或密钥，请在 设置 → 服务设置 中填写", sw);
        if (!Map.TryGetValue(ctx.From, out var from) || !Map.TryGetValue(ctx.To, out var to))
            return ServiceUtil.Fail(ctx, $"百度翻译不支持该语言对（{Lang.Name(ctx.From)} → {Lang.Name(ctx.To)}）", sw);

        try
        {
            var salt = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds().ToString(CultureInfo.InvariantCulture);
            var form = new FormUrlEncodedContent(new Dictionary<string, string>
            {
                ["q"] = ctx.Text,
                ["from"] = from,
                ["to"] = to,
                ["appid"] = appId,
                ["salt"] = salt,
                ["sign"] = Sign(appId, ctx.Text, salt, secret),
            });
            using var req = new HttpRequestMessage(HttpMethod.Post, Url) { Content = form };
            using var resp = await ctx.Http.SendAsync(req, HttpCompletionOption.ResponseContentRead, ct).ConfigureAwait(false);
            var txt = await resp.Content.ReadAsStringAsync(ct).ConfigureAwait(false);
            if (!resp.IsSuccessStatusCode)
                return ServiceUtil.Fail(ctx, $"HTTP {(int)resp.StatusCode}: {ServiceUtil.Short(txt)}", sw);

            using var doc = JsonDocument.Parse(txt);
            var root = doc.RootElement;
            if (root.TryGetProperty("error_code", out var ec) && ApiKeyUtil.TextOf(ec).Length > 0)
            {
                var code = ApiKeyUtil.TextOf(ec);
                var msg = root.TryGetProperty("error_msg", out var em) ? ApiKeyUtil.TextOf(em) : "";
                var hint = Hint(code);
                return ServiceUtil.Fail(ctx, $"百度翻译错误 {code}：{(hint.Length > 0 ? hint : msg)}", sw);
            }

            if (root.TryGetProperty("trans_result", out var arr) && arr.ValueKind == JsonValueKind.Array)
            {
                var sb = new StringBuilder();
                foreach (var item in arr.EnumerateArray())
                {
                    if (item.TryGetProperty("dst", out var dst) && dst.ValueKind == JsonValueKind.String)
                    {
                        if (sb.Length > 0) sb.Append('\n');
                        sb.Append(dst.GetString());
                    }
                }
                if (sb.Length > 0) return ServiceUtil.Ok(ctx, sb.ToString(), sw);
            }
            return ServiceUtil.Fail(ctx, "响应缺少 trans_result: " + ServiceUtil.Short(txt), sw);
        }
        catch (OperationCanceledException) { throw; }
        catch (Exception ex)
        {
            return ServiceUtil.Fail(ctx, ex.Message, sw);
        }
    }
}

/// <summary>小牛翻译通用文本接口 v2（需 APP ID + API Key；每日赠送 100 积分 ≈ 20 万字符）。</summary>
public sealed class NiutransService : ITranslationService
{
    private const string Url = "https://api.niutrans.com/v2/text/translate";
    public string Id => ServiceCatalog.Niutrans;
    public string Name => "小牛翻译";

    private static readonly Dictionary<string, string> Map = new()
    {
        ["zh_cn"] = "zh", ["zh_tw"] = "cht", ["en"] = "en", ["ja"] = "ja", ["ko"] = "ko",
        ["fr"] = "fr", ["es"] = "es", ["ru"] = "ru", ["de"] = "de", ["it"] = "it", ["tr"] = "tr",
        ["pt_pt"] = "pt", ["pt_br"] = "pt", ["vi"] = "vi", ["id"] = "id", ["th"] = "th",
        ["ms"] = "ms", ["ar"] = "ar", ["hi"] = "hi", ["nl"] = "nl", ["pl"] = "pl", ["uk"] = "uk",
    };

    /// <summary>
    /// 小牛权限字符串：把 apikey 与所有非空请求参数按键名 ASCII 升序拼成
    /// "k1=v1&amp;k2=v2..."，取 MD5 小写十六进制。
    /// </summary>
    internal static string BuildAuthStr(string apiKey, string appId, string from, string to, string text, string timestamp)
    {
        var parameters = new SortedDictionary<string, string>(StringComparer.Ordinal)
        {
            ["apikey"] = apiKey,
            ["appId"] = appId,
            ["from"] = from,
            ["srcText"] = text,
            ["timestamp"] = timestamp,
            ["to"] = to,
        };
        var paramStr = string.Join("&", parameters
            .Where(kv => !string.IsNullOrEmpty(kv.Value))
            .Select(kv => kv.Key + "=" + kv.Value));
        return ApiKeyUtil.Md5Hex(paramStr);
    }

    private static string Hint(string code) => code switch
    {
        "10001" => "请求过于频繁，超出 QPS 限制",
        "10003" => "文本长度超过限制",
        "10005" => "文本编码有问题，需为 UTF-8",
        "13001" => "字符流量不足或无访问权限",
        "13002" => "API Key 为空或不正确",
        "13007" => "不支持该语言方向",
        "13008" => "请求处理超时",
        "20001" => "鉴权失败：APP ID 或 API Key 不正确",
        _ => "",
    };

    public async Task<ServiceResult> TranslateAsync(TranslationContext ctx, CancellationToken ct)
    {
        var sw = Stopwatch.StartNew();
        var appId = ctx.Config.ApiKey.Trim();
        var apiKey = ctx.Config.SecretKey.Trim();
        if (appId.Length == 0 || apiKey.Length == 0)
            return ServiceUtil.Fail(ctx, "未配置小牛翻译的 APP ID 或 API Key，请在 设置 → 服务设置 中填写", sw);
        if (!Map.TryGetValue(ctx.From, out var from) || !Map.TryGetValue(ctx.To, out var to))
            return ServiceUtil.Fail(ctx, $"小牛翻译不支持该语言对（{Lang.Name(ctx.From)} → {Lang.Name(ctx.To)}）", sw);

        try
        {
            var timestamp = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds().ToString(CultureInfo.InvariantCulture);
            var authStr = BuildAuthStr(apiKey, appId, from, to, ctx.Text, timestamp);
            var body = JsonSerializer.Serialize(new
            {
                from,
                to,
                srcText = ctx.Text,
                appId,
                timestamp,
                authStr,
            });
            using var req = new HttpRequestMessage(HttpMethod.Post, Url)
            {
                Content = new StringContent(body, Encoding.UTF8, "application/json"),
            };
            using var resp = await ctx.Http.SendAsync(req, HttpCompletionOption.ResponseContentRead, ct).ConfigureAwait(false);
            var txt = await resp.Content.ReadAsStringAsync(ct).ConfigureAwait(false);
            if (!resp.IsSuccessStatusCode)
                return ServiceUtil.Fail(ctx, $"HTTP {(int)resp.StatusCode}: {ServiceUtil.Short(txt)}", sw);

            using var doc = JsonDocument.Parse(txt);
            var root = doc.RootElement;
            if (root.TryGetProperty("tgtText", out var tt) && tt.ValueKind == JsonValueKind.String)
            {
                var s = tt.GetString() ?? "";
                if (s.Length > 0) return ServiceUtil.Ok(ctx, s, sw);
            }
            var code = root.TryGetProperty("errorCode", out var ec) ? ApiKeyUtil.TextOf(ec) : "";
            var msg = root.TryGetProperty("errorMsg", out var em) ? ApiKeyUtil.TextOf(em) : "";
            if (code.Length > 0 || msg.Length > 0)
            {
                var hint = Hint(code);
                return ServiceUtil.Fail(ctx, $"小牛翻译错误 {code}：{(hint.Length > 0 ? hint : msg)}", sw);
            }
            return ServiceUtil.Fail(ctx, "响应缺少 tgtText: " + ServiceUtil.Short(txt), sw);
        }
        catch (OperationCanceledException) { throw; }
        catch (Exception ex)
        {
            return ServiceUtil.Fail(ctx, ex.Message, sw);
        }
    }
}

/// <summary>火山引擎机器翻译（官方 API，AK/SK 签名；每月免费 200 万字符）。</summary>
public sealed class VolcMtService : ITranslationService
{
    private const string Host = "translate.volcengineapi.com";
    private const string Region = "cn-north-1";
    private const string ServiceName = "translate";
    private const string Version = "2020-06-01";
    private const string Query = "Action=TranslateText&Version=" + Version;
    private const string Url = "https://" + Host + "/?" + Query;
    private const string SignedHeaders = "content-type;host;x-content-sha256;x-date";

    public string Id => ServiceCatalog.VolcMt;
    public string Name => "火山引擎机器翻译";

    private static readonly Dictionary<string, string> Map = new()
    {
        ["zh_cn"] = "zh", ["zh_tw"] = "zh-Hant", ["en"] = "en", ["ja"] = "ja", ["ko"] = "ko",
        ["fr"] = "fr", ["es"] = "es", ["ru"] = "ru", ["de"] = "de", ["it"] = "it", ["tr"] = "tr",
        ["pt_pt"] = "pt", ["pt_br"] = "pt", ["vi"] = "vi", ["id"] = "id", ["th"] = "th",
        ["ms"] = "ms", ["ar"] = "ar", ["hi"] = "hi", ["nl"] = "nl", ["pl"] = "pl", ["uk"] = "uk",
    };

    /// <summary>
    /// 火山引擎 OpenAPI V4 签名（HMAC-SHA256）。返回 Authorization 头，同时输出 X-Date 与 X-Content-Sha256。
    /// 参与签名的头：content-type;host;x-content-sha256;x-date，按 ASCII 升序。
    /// </summary>
    internal static string BuildAuthorization(
        string accessKey, string secretKey, DateTime utcNow, string body,
        out string xDate, out string bodyHash)
    {
        xDate = utcNow.ToUniversalTime().ToString("yyyyMMdd'T'HHmmss'Z'", CultureInfo.InvariantCulture);
        var date = xDate[..8];
        var bodyBytes = Encoding.UTF8.GetBytes(body);
        bodyHash = ApiKeyUtil.Sha256Hex(bodyBytes);

        var canonicalHeaders =
            "content-type:application/json\n" +
            "host:" + Host + "\n" +
            "x-content-sha256:" + bodyHash + "\n" +
            "x-date:" + xDate + "\n";
        var canonicalRequest =
            "POST\n" + "/\n" + Query + "\n" + canonicalHeaders + "\n" + SignedHeaders + "\n" + bodyHash;
        var hashedCanonicalRequest = ApiKeyUtil.Sha256Hex(Encoding.UTF8.GetBytes(canonicalRequest));

        var scope = $"{date}/{Region}/{ServiceName}/request";
        var stringToSign = "HMAC-SHA256\n" + xDate + "\n" + scope + "\n" + hashedCanonicalRequest;

        var kDate = HMACSHA256.HashData(Encoding.UTF8.GetBytes(secretKey), Encoding.UTF8.GetBytes(date));
        var kRegion = HMACSHA256.HashData(kDate, Encoding.UTF8.GetBytes(Region));
        var kService = HMACSHA256.HashData(kRegion, Encoding.UTF8.GetBytes(ServiceName));
        var kSigning = HMACSHA256.HashData(kService, Encoding.UTF8.GetBytes("request"));
        var signature = ApiKeyUtil.HmacSha256Hex(kSigning, stringToSign);

        return $"HMAC-SHA256 Credential={accessKey}/{scope}, SignedHeaders={SignedHeaders}, Signature={signature}";
    }

    private static string Hint(string code) => code switch
    {
        "-400" => "请求参数错误",
        "-403" => "账号状态异常或未开通机器翻译服务：请确认已完成实名认证，并在火山引擎控制台「机器翻译」页面开通服务；若已开通仍报错，请稍等几分钟或联系火山引擎客服同步账号状态",
        "-415" => "不支持的语向",
        "-429" => "请求过于频繁",
        "-500" => "翻译服务内部错误",
        "InvalidAccessKey" => "Access Key ID 无效或不存在",
        "SignatureDoesNotMatch" => "Secret Access Key 不正确",
        _ => "",
    };

    public async Task<ServiceResult> TranslateAsync(TranslationContext ctx, CancellationToken ct)
    {
        var sw = Stopwatch.StartNew();
        var accessKey = ctx.Config.ApiKey.Trim();
        var secretKey = ctx.Config.SecretKey.Trim();
        if (accessKey.Length == 0 || secretKey.Length == 0)
            return ServiceUtil.Fail(ctx, "未配置火山引擎的 Access Key ID 或 Secret Access Key，请在 设置 → 服务设置 中填写", sw);
        if (!Map.TryGetValue(ctx.To, out var to))
            return ServiceUtil.Fail(ctx, $"火山引擎机器翻译不支持该语言对（{Lang.Name(ctx.From)} → {Lang.Name(ctx.To)}）", sw);

        try
        {
            var body = JsonSerializer.Serialize(new
            {
                TargetLanguage = to,
                TextList = new[] { ctx.Text },
            });
            var auth = BuildAuthorization(accessKey, secretKey, DateTime.UtcNow, body, out var xDate, out var bodyHash);

            using var req = new HttpRequestMessage(HttpMethod.Post, Url)
            {
                Content = new ByteArrayContent(Encoding.UTF8.GetBytes(body)),
            };
            req.Content.Headers.ContentType = new MediaTypeHeaderValue("application/json");
            req.Headers.TryAddWithoutValidation("X-Date", xDate);
            req.Headers.TryAddWithoutValidation("X-Content-Sha256", bodyHash);
            req.Headers.TryAddWithoutValidation("Authorization", auth);

            using var resp = await ctx.Http.SendAsync(req, HttpCompletionOption.ResponseContentRead, ct).ConfigureAwait(false);
            var txt = await resp.Content.ReadAsStringAsync(ct).ConfigureAwait(false);

            JsonDocument? doc = null;
            try { doc = JsonDocument.Parse(txt); } catch (JsonException) { }
            if (doc == null)
            {
                if (!resp.IsSuccessStatusCode)
                    return ServiceUtil.Fail(ctx, $"HTTP {(int)resp.StatusCode}: {ServiceUtil.Short(txt)}", sw);
                return ServiceUtil.Fail(ctx, "响应不是有效 JSON: " + ServiceUtil.Short(txt), sw);
            }
            using (doc)
            {
                var root = doc.RootElement;
                if (root.TryGetProperty("ResponseMetadata", out var meta) && meta.ValueKind == JsonValueKind.Object &&
                    meta.TryGetProperty("Error", out var err) && err.ValueKind == JsonValueKind.Object)
                {
                    var code = err.TryGetProperty("Code", out var c) ? ApiKeyUtil.TextOf(c) : "";
                    var msg = err.TryGetProperty("Message", out var m) ? ApiKeyUtil.TextOf(m) : "";
                    if (code.Length == 0 && msg.Length == 0) code = ((int)resp.StatusCode).ToString(CultureInfo.InvariantCulture);
                    var hint = Hint(code);
                    return ServiceUtil.Fail(ctx, $"火山引擎错误 {code}：{(hint.Length > 0 ? hint : msg)}", sw);
                }
                if (!resp.IsSuccessStatusCode)
                    return ServiceUtil.Fail(ctx, $"HTTP {(int)resp.StatusCode}: {ServiceUtil.Short(txt)}", sw);

                var result = root;
                if (root.TryGetProperty("Result", out var r) && r.ValueKind == JsonValueKind.Object) result = r;
                if (result.TryGetProperty("TranslationList", out var list) && list.ValueKind == JsonValueKind.Array)
                {
                    var sb = new StringBuilder();
                    foreach (var item in list.EnumerateArray())
                    {
                        if (item.TryGetProperty("Translation", out var tr) && tr.ValueKind == JsonValueKind.String)
                        {
                            if (sb.Length > 0) sb.Append('\n');
                            sb.Append(tr.GetString());
                        }
                    }
                    if (sb.Length > 0) return ServiceUtil.Ok(ctx, sb.ToString(), sw);
                }
                return ServiceUtil.Fail(ctx, "响应缺少 TranslationList: " + ServiceUtil.Short(txt), sw);
            }
        }
        catch (OperationCanceledException) { throw; }
        catch (Exception ex)
        {
            return ServiceUtil.Fail(ctx, ex.Message, sw);
        }
    }
}
