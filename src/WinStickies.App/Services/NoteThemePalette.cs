using System.Windows.Media;

namespace WinStickies.App.Services;

public sealed record NoteThemeColors(
    string Key,
    string DisplayName,
    SolidColorBrush HeaderBrush,
    SolidColorBrush BodyBrush,
    SolidColorBrush BorderBrush,
    SolidColorBrush HoverBorderBrush,
    SolidColorBrush ForegroundBrush,
    SolidColorBrush MutedForegroundBrush,
    SolidColorBrush BadgeBackgroundBrush,
    SolidColorBrush SwatchBrush,
    bool IsDark);

public static class NoteThemePalette
{
    public static readonly IReadOnlyList<NoteThemeColors> All =
    [
        Make("yellow", "Amarillo", "#FFEE7A", "#FFF6A9", "#E6D253", "#C5AE25", "#222018", "#6B613E", "#F1E27A", "#F4D026", isDark: false),
        Make("blue",   "Azul",     "#BFE2FF", "#D9EEFF", "#8EC5F5", "#56A5EA", "#16222E", "#4A637B", "#B7DCFF", "#4DA3F5", isDark: false),
        Make("green",  "Verde",    "#BCECC1", "#D9F7DC", "#8ED495", "#56BA60", "#162819", "#44684B", "#B6E8BC", "#4EC05C", isDark: false),
        Make("pink",   "Rosa",     "#FFC7E0", "#FFE0EE", "#F0A0C5", "#DC6AA0", "#2D1621", "#764B60", "#F8C2DA", "#EA6BA5", isDark: false),
        Make("purple", "Morado",   "#DEC9FF", "#ECE0FF", "#BFA0F0", "#976AE0", "#231833", "#5E497D", "#D6C0FB", "#9464E5", isDark: false),
        Make("gray",   "Grafito",  "#1E1F23", "#26272B", "#3C3E45", "#5C606B", "#F0F2F5", "#A6ABB5", "#35373E", "#4A4D56", isDark: true)
    ];

    public static readonly IReadOnlyList<string> Keys = All.Select(t => t.Key).ToArray();

    public static NoteThemeColors Get(string? key)
    {
        var normalized = (key ?? "yellow").Trim().ToLowerInvariant();
        return All.FirstOrDefault(t => t.Key == normalized) ?? All[0];
    }

    private static NoteThemeColors Make(
        string key,
        string displayName,
        string header,
        string body,
        string border,
        string hoverBorder,
        string fg,
        string mutedFg,
        string badgeBg,
        string swatch,
        bool isDark) =>
        new(
            key,
            displayName,
            BrushOf(header),
            BrushOf(body),
            BrushOf(border),
            BrushOf(hoverBorder),
            BrushOf(fg),
            BrushOf(mutedFg),
            BrushOf(badgeBg),
            BrushOf(swatch),
            isDark);

    private static SolidColorBrush BrushOf(string hex)
    {
        var brush = (SolidColorBrush)new BrushConverter().ConvertFromString(hex)!;
        brush.Freeze();
        return brush;
    }
}
