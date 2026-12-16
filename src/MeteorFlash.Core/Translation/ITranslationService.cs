using System.Diagnostics;

namespace MeteorFlash.Core.Translation;

public sealed class TranslationContext
{
    public required string Text { get; init; }
    public required string From { get; init; }
    public required string To { get; init; }
    public required ServiceConfig Config { get; init; }
    public required HttpClient Http { get; init; }
    public AppSettings? Settings { get; init; }
}

public interface ITranslationService
{
    string Id { get; }
    string Name { get; }
    /// <summary>是否需要联网；离线服务返回 false，没网时仍会执行。</summary>
    bool RequiresNetwork => true;
    Task<ServiceResult> TranslateAsync(TranslationContext ctx, CancellationToken ct);
}

internal static class ServiceUtil
{
    public static ServiceResult Ok(TranslationContext ctx, string text, Stopwatch sw) => new()
    {
        ServiceId = ctx.Config.Id,
        ServiceName = ServiceCatalog.DisplayName(ctx.Config.Id),
        Status = ResultStatus.Success,
        Text = text,
        ElapsedMs = sw.ElapsedMilliseconds,
    };

    public static ServiceResult Fail(TranslationContext ctx, string message, Stopwatch? sw = null) =>
        ServiceResult.Fail(ctx.Config.Id, ServiceCatalog.DisplayName(ctx.Config.Id), message, sw?.ElapsedMilliseconds ?? 0);

    public static string Short(string? s, int max = 160)
    {
        if (string.IsNullOrEmpty(s)) return "";
        s = s.Replace('\r', ' ').Replace('\n', ' ').Trim();
        return s.Length <= max ? s : s[..max] + "…";
    }
}
