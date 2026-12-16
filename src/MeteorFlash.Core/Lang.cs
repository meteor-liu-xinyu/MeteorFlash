namespace MeteorFlash.Core;

/// <summary>语言代码表：沿用 pot 的代码风格，各服务自行映射。</summary>
public static class Lang
{
    public const string Auto = "auto";

    public static readonly (string Code, string Name)[] All =
    {
        (Auto, "自动检测"),
        ("zh_cn", "简体中文"),
        ("zh_tw", "繁体中文"),
        ("en", "英语"),
        ("ja", "日语"),
        ("ko", "韩语"),
        ("fr", "法语"),
        ("de", "德语"),
        ("es", "西班牙语"),
        ("ru", "俄语"),
        ("pt_pt", "葡萄牙语"),
        ("pt_br", "葡萄牙语（巴西）"),
        ("it", "意大利语"),
        ("tr", "土耳其语"),
        ("vi", "越南语"),
        ("id", "印尼语"),
        ("th", "泰语"),
        ("ms", "马来语"),
        ("ar", "阿拉伯语"),
        ("hi", "印地语"),
        ("nl", "荷兰语"),
        ("pl", "波兰语"),
        ("uk", "乌克兰语"),
    };

    private static readonly Dictionary<string, string> NameMap =
        All.ToDictionary(x => x.Code, x => x.Name, StringComparer.OrdinalIgnoreCase);

    public static string Name(string code) =>
        NameMap.TryGetValue(code, out var n) ? n : code;

    public static bool IsValid(string? code) =>
        !string.IsNullOrEmpty(code) && NameMap.ContainsKey(code);

    public static bool IsChinese(string code) =>
        code is "zh_cn" or "zh_tw";

    public static string Normalize(string? code)
    {
        if (string.IsNullOrWhiteSpace(code)) return Auto;
        var c = code.Trim().ToLowerInvariant();
        return c switch
        {
            "zh" or "zh-cn" or "zh-hans" or "zh_cn" => "zh_cn",
            "zh-tw" or "zh-hant" or "zh_tw" => "zh_tw",
            "pt" or "pt-pt" or "pt_pt" => "pt_pt",
            "pt-br" or "pt_br" => "pt_br",
            _ => c,
        };
    }

    /// <summary>把检测/源语言解析成实际用于翻译的源语言（auto → 检测；无法检测时按英语）。</summary>
    public static string ResolveSource(string from, string text)
    {
        from = Normalize(from);
        if (from != Auto) return from;
        var d = LanguageDetector.Detect(text);
        return d == Auto ? "en" : d;
    }

    /// <summary>
    /// 当目标语言与源语言相同时，改用第二目标语言（pot 的「第二目标语言」）；
    /// 未设置或与源语言仍冲突时回退为中英互译的常用目标。
    /// </summary>
    public static string ResolveTarget(string from, string to, string text, string? secondTarget = null)
    {
        to = Normalize(to);
        var src = ResolveSource(from, text);
        if (to == Auto) to = "zh_cn";
        if (to == src)
        {
            var second = Normalize(secondTarget);
            if (second != Auto && IsValid(second) && second != src) return second;
            to = IsChinese(src) ? "en" : "zh_cn";
        }
        return to;
    }
}

/// <summary>极简语言检测：按文字系统判断，足够中英日韩俄等常见场景。</summary>
public static class LanguageDetector
{
    public static string Detect(string? text)
    {
        if (string.IsNullOrWhiteSpace(text)) return Lang.Auto;
        int han = 0, kana = 0, hangul = 0, cyr = 0, thai = 0, arabic = 0, deva = 0, latin = 0, total = 0;
        foreach (var ch in text)
        {
            if (char.IsWhiteSpace(ch) || char.IsPunctuation(ch) || char.IsDigit(ch) || char.IsSymbol(ch))
                continue;
            total++;
            if (ch is >= '\u4E00' and <= '\u9FFF' || ch is >= '\u3400' and <= '\u4DBF') han++;
            else if (ch is >= '\u3040' and <= '\u30FF') kana++;
            else if (ch is >= '\uAC00' and <= '\uD7AF' || ch is >= '\u1100' and <= '\u11FF') hangul++;
            else if (ch is >= '\u0400' and <= '\u04FF') cyr++;
            else if (ch is >= '\u0E00' and <= '\u0E7F') thai++;
            else if (ch is >= '\u0600' and <= '\u06FF') arabic++;
            else if (ch is >= '\u0900' and <= '\u097F') deva++;
            else if (char.IsLetter(ch) && ch < 0x250) latin++;
        }
        if (total == 0) return Lang.Auto;
        if (kana > 0) return "ja";
        if (han > 0) return "zh_cn";
        if (hangul > 0) return "ko";
        if (cyr > latin) return "ru";
        if (thai > latin) return "th";
        if (arabic > latin) return "ar";
        if (deva > latin) return "hi";
        if (latin > 0) return "en";
        return Lang.Auto;
    }

    /// <summary>是否为「词 / 短语」：适合查离线词典而不是整句神经翻译。</summary>
    public static bool IsWordOrPhrase(string? text)
    {
        if (string.IsNullOrWhiteSpace(text)) return false;
        var t = text.Trim();
        if (t.Length > 32) return false;
        if (t.Any(char.IsDigit)) return false;

        int han = 0, other = 0, latinWords = 0, latinChars = 0;
        bool inWord = false;
        foreach (var ch in t)
        {
            if (ch is >= '\u4E00' and <= '\u9FFF')
            {
                han++;
                inWord = false;
                continue;
            }
            if (char.IsLetter(ch) && ch < 0x250)
            {
                if (!inWord) { latinWords++; inWord = true; }
                latinChars++;
                continue;
            }
            if (ch is '\'' or '-' or '\u2019')
                continue;
            if (char.IsWhiteSpace(ch) || char.IsPunctuation(ch))
            {
                inWord = false;
                continue;
            }
            other++;
            inWord = false;
        }
        if (other > 0) return false;
        if (han > 0) return han <= 4 && latinChars == 0;
        return latinChars > 0 && latinWords <= 3;
    }
}
