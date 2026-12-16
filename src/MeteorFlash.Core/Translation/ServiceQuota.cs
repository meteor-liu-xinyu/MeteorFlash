using System.Globalization;

namespace MeteorFlash.Core.Translation;

public enum QuotaPeriod
{
    None,
    Daily,
    Monthly,
}

/// <summary>
/// 官方 API 翻译服务的本机免费额度限制：按自然月 / 自然日累计输入字符数，
/// 达到上限后拒绝发送请求，避免超出免费额度产生费用。数据随设置保存在本机。
/// </summary>
public static class ServiceQuota
{
    public static QuotaPeriod PeriodOf(string serviceId) => serviceId switch
    {
        ServiceCatalog.Niutrans => QuotaPeriod.Daily,
        ServiceCatalog.VolcMt or ServiceCatalog.Baidu => QuotaPeriod.Monthly,
        _ => QuotaPeriod.None,
    };

    public static string PeriodName(string serviceId) => PeriodOf(serviceId) switch
    {
        QuotaPeriod.Daily => "今日",
        QuotaPeriod.Monthly => "本月",
        _ => "本期",
    };

    public static string ResetNote(string serviceId) => PeriodOf(serviceId) switch
    {
        QuotaPeriod.Daily => "每日 0 点（本地时间）重置。",
        QuotaPeriod.Monthly => "每月 1 日（本地时间）重置。",
        _ => "",
    };

    /// <summary>官方文档中的免费额度（字符）；0 表示无内置额度。</summary>
    public static int DefaultLimit(string serviceId) => serviceId switch
    {
        ServiceCatalog.VolcMt => 2_000_000,   // 每月前 200 万字符免费（超出 49 元 / 百万字符）
        ServiceCatalog.Niutrans => 200_000,   // 每日赠送 100 积分 ≈ 20 万字符
        ServiceCatalog.Baidu => 50_000,       // 标准版 5 万字符 / 月（个人认证高级版 100 万 / 月）
        _ => 0,
    };

    public static string PeriodKey(string serviceId, DateTimeOffset now)
    {
        var local = now.ToLocalTime();
        return PeriodOf(serviceId) switch
        {
            QuotaPeriod.Daily => local.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
            QuotaPeriod.Monthly => local.ToString("yyyy-MM", CultureInfo.InvariantCulture),
            _ => "",
        };
    }

    /// <summary>生效上限：QuotaLimit &lt; 0 未设置（用内置默认），0 不限制，正数为上限字符数。</summary>
    public static int EffectiveLimit(ServiceConfig cfg)
    {
        if (PeriodOf(cfg.Id) == QuotaPeriod.None) return 0;
        return cfg.QuotaLimit < 0 ? DefaultLimit(cfg.Id) : cfg.QuotaLimit;
    }

    public static bool IsTracking(ServiceConfig cfg) => PeriodOf(cfg.Id) != QuotaPeriod.None;

    /// <summary>跨周期时清零用量并切换周期标识。</summary>
    public static void Refresh(ServiceConfig cfg, DateTimeOffset now)
    {
        if (!IsTracking(cfg)) return;
        var key = PeriodKey(cfg.Id, now);
        if (cfg.QuotaPeriodKey == key) return;
        cfg.QuotaPeriodKey = key;
        cfg.QuotaUsed = 0;
    }

    /// <summary>按官方计费口径计字符：每个汉字 / 字母 / 数字 / 符号 / 空格（含代理对字符）计 1。</summary>
    public static int CountChars(string text)
    {
        if (string.IsNullOrEmpty(text)) return 0;
        int n = 0;
        foreach (var _ in text.EnumerateRunes()) n++;
        return n;
    }

    /// <summary>发送前预扣字符；超限时返回 false 且不改变用量。</summary>
    public static bool TryReserve(ServiceConfig cfg, int chars, DateTimeOffset now, out string error)
    {
        error = "";
        lock (cfg)
        {
            Refresh(cfg, now);
            int limit = EffectiveLimit(cfg);
            if (limit > 0 && (long)cfg.QuotaUsed + chars > limit)
            {
                error = $"已达{PeriodName(cfg.Id)}免费额度上限（{limit:N0} 字符，已用 {cfg.QuotaUsed:N0}），已跳过以免产生费用";
                return false;
            }
            cfg.QuotaUsed = (int)Math.Min(int.MaxValue, (long)cfg.QuotaUsed + chars);
            return true;
        }
    }

    /// <summary>请求失败或取消时退回预扣字符。</summary>
    public static void Refund(ServiceConfig cfg, int chars)
    {
        if (chars <= 0) return;
        lock (cfg)
        {
            cfg.QuotaUsed = Math.Max(0, cfg.QuotaUsed - chars);
        }
    }
}
