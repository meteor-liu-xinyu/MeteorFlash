using System.Diagnostics;
using MeteorFlash.Core.Dictionary;
using MeteorFlash.Core.Offline;

namespace MeteorFlash.Core.Translation;

/// <summary>
/// 内置离线服务：单词/短语优先查 ECDICT 词典（返回词典卡）；整句交给离线工作进程（OPUS-MT ONNX）。
/// </summary>
public sealed class LocalService : ITranslationService
{
    private readonly Ecdict _dict;
    private readonly OfflineClient _offline;

    public LocalService(Ecdict dict, OfflineClient offline)
    {
        _dict = dict;
        _offline = offline;
    }

    public string Id => ServiceCatalog.Local;
    public string Name => "离线翻译";
    public bool RequiresNetwork => false;

    public async Task<ServiceResult> TranslateAsync(TranslationContext ctx, CancellationToken ct)
    {
        var sw = Stopwatch.StartNew();
        var text = ctx.Text.Trim();

        // 1) 英 → 中：单词/短语先查离线词典
        if (ctx.From == "en" && Lang.IsChinese(ctx.To) && LanguageDetector.IsWordOrPhrase(text))
        {
            var entry = _dict.Lookup(text);
            if (entry != null)
            {
                var plain = string.Join("；", entry.Translations.Take(3));
                return new ServiceResult
                {
                    ServiceId = Id,
                    ServiceName = Name,
                    Status = ResultStatus.Success,
                    Kind = ResultKind.Dictionary,
                    Text = plain,
                    Dictionary = entry,
                    ElapsedMs = sw.ElapsedMilliseconds,
                };
            }
        }

        // 2) 整句：离线工作进程
        if (!_offline.HostExists)
            return ServiceUtil.Fail(ctx, "离线翻译引擎未安装（缺少 MeteorFlash.OfflineHost.exe）", sw);

        var dictMissing = !_dict.IsInstalled && LanguageDetector.IsWordOrPhrase(text) && ctx.From == "en";
        try
        {
            var beam = AppSettings.NormalizeBeamSize(ctx.Settings?.OfflineBeamSize ?? 1);
            var resp = await _offline.TranslateAsync(text, ctx.From, ctx.To, ct, beam).ConfigureAwait(false);
            if (resp.Type == "result" && !string.IsNullOrWhiteSpace(resp.Text))
                return ServiceUtil.Ok(ctx, resp.Text, sw);

            var msg = string.IsNullOrWhiteSpace(resp.Error) ? "离线引擎返回空结果" : resp.Error;
            if (dictMissing) msg = "离线词典未下载；" + msg;
            return ServiceUtil.Fail(ctx, msg, sw);
        }
        catch (OperationCanceledException) { throw; }
        catch (FileNotFoundException)
        {
            return ServiceUtil.Fail(ctx, "离线翻译引擎未安装", sw);
        }
        catch (Exception ex)
        {
            var msg = ex is TimeoutException ? "离线引擎启动或推理超时" : ex.Message;
            if (dictMissing) msg = "离线词典未下载（设置 → 离线 → 下载 ECDICT）；" + msg;
            return ServiceUtil.Fail(ctx, msg, sw);
        }
    }
}
