using Microsoft.Win32;

namespace MeteorFlash.App.Theme;

public sealed class Palette
{
    public Color Bg { get; init; }
    public Color Fg { get; init; }
    public Color Card1 { get; init; }
    public Color Card2 { get; init; }
    public Color Muted { get; init; }
    public Color Dim { get; init; }
    public Color Primary { get; init; }
    public Color PrimaryFg { get; init; }
    public Color PillBorder { get; init; }
    public Color Hover { get; init; }
    public Color Border { get; init; }
    public Color Error { get; init; }
    public Color InputBg { get; init; }
    public bool IsDark { get; init; }

    public static Palette Dark { get; } = new()
    {
        IsDark = true,
        Bg = Hex("#202020"),
        Fg = Hex("#E7E7E7"),
        Card1 = Hex("#282828"),
        Card2 = Hex("#303030"),
        Muted = Hex("#7A7A7A"),
        Dim = Hex("#A7A7A7"),
        Primary = Hex("#49CEE9"),
        PrimaryFg = Hex("#181818"),
        PillBorder = Hex("#4A4A4A"),
        Hover = Hex("#3A3A3A"),
        Border = Hex("#3C3C3C"),
        Error = Hex("#F07B7B"),
        InputBg = Hex("#282828"),
    };

    public static Palette Light { get; } = new()
    {
        IsDark = false,
        Bg = Hex("#F5F5F7"),
        Fg = Hex("#1F1F1F"),
        Card1 = Hex("#FFFFFF"),
        Card2 = Hex("#ECECEF"),
        Muted = Hex("#8E8E93"),
        Dim = Hex("#6B6B70"),
        Primary = Hex("#2BB8D6"),
        PrimaryFg = Hex("#FFFFFF"),
        PillBorder = Hex("#D4D4D8"),
        Hover = Hex("#E2E2E6"),
        Border = Hex("#DADAE0"),
        Error = Hex("#D64545"),
        InputBg = Hex("#FFFFFF"),
    };

    private static Color Hex(string s) => ColorTranslator.FromHtml(s);
}

public static class ThemeManager
{
    public static Palette Current { get; private set; } = Palette.Dark;

    /// <summary>根据设置（system/dark/light）刷新当前调色板。</summary>
    public static Palette Apply(string theme)
    {
        bool dark = theme switch
        {
            "dark" => true,
            "light" => false,
            _ => !IsSystemLight(),
        };
        Current = dark ? Palette.Dark : Palette.Light;
        return Current;
    }

    private static bool IsSystemLight()
    {
        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(
                @"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize");
            var v = key?.GetValue("AppsUseLightTheme");
            return v is int i && i != 0;
        }
        catch
        {
            return false;
        }
    }
}
