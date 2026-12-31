using System.Diagnostics;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;

namespace MeteorFlash.Core.Translation;

/// <summary>OpenAI 兼容的 Chat Completions 服务（支持 SSE 流式；Ollama / DeepSeek / OneAPI 等均可）。</summary>
public sealed class OpenAiCompatibleService : ITranslationService
{
    private readonly string _id;
    private readonly string _name;

    /// <summary>内置的 OpenAI 兼容服务；自定义服务传入各自的 Id 与显示名称。</summary>
    public OpenAiCompatibleService(string? id = null, string? name = null)
    {
        _id = string.IsNullOrWhiteSpace(id) ? ServiceCatalog.OpenAi : id;
        _name = string.IsNullOrWhiteSpace(name) ? "OpenAI 兼容" : name;
    }

    public string Id => _id;
    public string Name => _name;

    public async Task<ServiceResult> TranslateAsync(TranslationContext ctx, CancellationToken ct)
    {
        var sw = Stopwatch.StartNew();
        var cfg = ctx.Config;
        if (string.IsNullOrWhiteSpace(cfg.BaseUrl))
            return ServiceUtil.Fail(ctx, "未配置 BaseUrl", sw);

        var endpoint = cfg.BaseUrl.TrimEnd('/');
        if (!endpoint.EndsWith("/chat/completions", StringComparison.OrdinalIgnoreCase))
            endpoint += "/chat/completions";

        var system = string.IsNullOrWhiteSpace(cfg.SystemPrompt)
            ? "You are a professional translation engine. Output only the translation."
            : cfg.SystemPrompt;
        var user = $"Translate the following {Lang.Name(ctx.From)} text into {Lang.Name(ctx.To)}:\n\n{ctx.Text}";

        var payload = JsonSerializer.Serialize(new
        {
            model = string.IsNullOrWhiteSpace(cfg.Model) ? "gpt-4o-mini" : cfg.Model,
            stream = true,
            temperature = 0.2,
            messages = new[]
            {
                new { role = "system", content = system },
                new { role = "user", content = user },
            },
        });

        try
        {
            using var req = new HttpRequestMessage(HttpMethod.Post, endpoint)
            {
                Content = new StringContent(payload, Encoding.UTF8, "application/json"),
            };
            if (!string.IsNullOrWhiteSpace(cfg.ApiKey))
                req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", cfg.ApiKey.Trim());
            req.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("text/event-stream"));

            using var resp = await ctx.Http.SendAsync(req, HttpCompletionOption.ResponseHeadersRead, ct).ConfigureAwait(false);
            if (!resp.IsSuccessStatusCode)
            {
                var err = await resp.Content.ReadAsStringAsync(ct).ConfigureAwait(false);
                return ServiceUtil.Fail(ctx, $"HTTP {(int)resp.StatusCode}: {ServiceUtil.Short(err)}", sw);
            }

            var ctype = resp.Content.Headers.ContentType?.MediaType ?? "";
            var sb = new StringBuilder();

            if (ctype.Contains("event-stream", StringComparison.OrdinalIgnoreCase))
            {
                await using var stream = await resp.Content.ReadAsStreamAsync(ct).ConfigureAwait(false);
                using var reader = new StreamReader(stream, Encoding.UTF8);
                while (true)
                {
                    var line = await reader.ReadLineAsync(ct).ConfigureAwait(false);
                    if (line == null) break;
                    if (line.Length == 0 || !line.StartsWith("data:", StringComparison.Ordinal)) continue;
                    var data = line[5..].Trim();
                    if (data == "[DONE]") break;
                    try
                    {
                        using var doc = JsonDocument.Parse(data);
                        if (doc.RootElement.TryGetProperty("choices", out var choices) && choices.GetArrayLength() > 0)
                        {
                            var delta = choices[0].GetProperty("delta");
                            if (delta.TryGetProperty("content", out var content) && content.ValueKind == JsonValueKind.String)
                                sb.Append(content.GetString());
                        }
                    }
                    catch (JsonException)
                    {
                        // 忽略不完整/心跳行
                    }
                }
            }
            else
            {
                var txt = await resp.Content.ReadAsStringAsync(ct).ConfigureAwait(false);
                using var doc = JsonDocument.Parse(txt);
                if (doc.RootElement.TryGetProperty("choices", out var choices) && choices.GetArrayLength() > 0)
                {
                    var msg = choices[0].GetProperty("message");
                    if (msg.TryGetProperty("content", out var content) && content.ValueKind == JsonValueKind.String)
                        sb.Append(content.GetString());
                }
                else
                {
                    return ServiceUtil.Fail(ctx, "响应缺少 choices: " + ServiceUtil.Short(txt), sw);
                }
            }

            var result = sb.ToString().Trim();
            if (result.Length == 0) return ServiceUtil.Fail(ctx, "模型返回空内容", sw);
            return ServiceUtil.Ok(ctx, result, sw);
        }
        catch (OperationCanceledException) { throw; }
        catch (Exception ex)
        {
            return ServiceUtil.Fail(ctx, ex.Message, sw);
        }
    }
}
