using System.Windows.Media;

namespace WinStickies.App.Services;

public sealed record NoteThemeColors(
    string Key,
    string DisplayName,
    SolidColorBrush HeaderBrush,
    SolidColorBrush BodyBrush,
    SolidColorBrush CardAccentBrush,
    SolidColorBrush BorderBrush,
    SolidColorBrush HoverBorderBrush,
    SolidColorBrush ForegroundBrush,
    SolidColorBrush MutedForegroundBrush,
    SolidColorBrush BadgeBackgroundBrush,
    SolidColorBrush SwatchBrush,
    bool IsDark,
    System.Drawing.Color BodyDrawingColor,
    SolidColorBrush SourcePillBrush,
    SolidColorBrush SourcePillHoverBrush,
    SolidColorBrush SourceLinkBrush,
    SolidColorBrush SourceLinkHoverBrush);

public static class NoteThemePalette
{
    // Official Microsoft Sticky Notes (Windows 11) inspired palette.
    // Body hex values stay synchronized with html[data-theme="..."] in src/editor-web/src/styles.css.
    public static readonly IReadOnlyList<NoteThemeColors> All =
    [
        Make("yellow", "Yellow",   "#FFF2AB", "#FFF7D1", "#FFE66D", "#EEDB85", "#D8BA2E", "#242117", "#635B3A", "#F7E89C", "#FFE66D", isDark: false),
        Make("green",  "Green",    "#CBF1C4", "#E4F9E0", "#A1EF9B", "#B5E0AE", "#6EC968", "#162618", "#436146", "#C5EDC0", "#A1EF9B", isDark: false),
        Make("pink",   "Pink",     "#FFCCE5", "#FFE4F1", "#FFBBDD", "#EEB6D2", "#E086B4", "#2B1620", "#6E485B", "#FAC6DE", "#FFBBDD", isDark: false),
        Make("purple", "Purple",   "#E7CFFF", "#F2E6FF", "#D8AEFF", "#D4B9F0", "#AE78E8", "#221830", "#5C4978", "#E2C8FC", "#D8AEFF", isDark: false),
        Make("blue",   "Blue",     "#CDE9FF", "#E2F1FF", "#9EDFFF", "#B3D5EE", "#62B5EA", "#15222E", "#445E75", "#C4E3FC", "#9EDFFF", isDark: false),
        // "silver" and "charcoal" are Sticky Notes' Gray and Charcoal. "gray" keeps its key so existing notes look the same.
        Make("silver",   "Gray",     "#E1DFDD", "#EDEBE9", "#CCCCCC", "#D2D0CE", "#A8A6A4", "#201F1E", "#5C5A58", "#DCDAD8", "#CCCCCC", isDark: false),
        Make("charcoal", "Charcoal", "#6B6B6B", "#5E5E5E", "#7E7E7E", "#777777", "#9C9C9C", "#FFFFFF", "#E1DFDD", "#727272", "#7E7E7E", isDark: true,
             sourceLink: "#EADEFF", sourceLinkHover: "#F5EFFF"),
        Make("gray",     "Graphite", "#444444", "#333333", "#696969", "#4C4C4C", "#737373", "#F5F5F5", "#BDBDBD", "#4A4A4A", "#3D3D3D", isDark: true)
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
        string cardAccent,
        string border,
        string hoverBorder,
        string fg,
        string mutedFg,
        string badgeBg,
        string swatch,
        bool isDark,
        string sourceLink = "#C0AAE4",
        string sourceLinkHover = "#D5C5F0") =>
        new(
            key,
            displayName,
            BrushOf(header),
            BrushOf(body),
            BrushOf(cardAccent),
            BrushOf(border),
            BrushOf(hoverBorder),
            BrushOf(fg),
            BrushOf(mutedFg),
            BrushOf(badgeBg),
            BrushOf(swatch),
            isDark,
            DrawingColorOf(body),
            isDark ? BrushOf("#24FFFFFF") : BrushWithAlpha(header, 0xB3),
            isDark ? BrushOf("#38FFFFFF") : BrushWithAlpha(badgeBg, 0xE6),
            isDark ? BrushOf(sourceLink) : BrushOf("#5B2E91"),
            isDark ? BrushOf(sourceLinkHover) : BrushOf("#452170"));

    private static SolidColorBrush BrushOf(string hex)
    {
        var brush = (SolidColorBrush)new BrushConverter().ConvertFromString(hex)!;
        brush.Freeze();
        return brush;
    }

    private static SolidColorBrush BrushWithAlpha(string hex, byte alpha)
    {
        var color = (System.Windows.Media.Color)System.Windows.Media.ColorConverter.ConvertFromString(hex)!;
        var brush = new SolidColorBrush(System.Windows.Media.Color.FromArgb(alpha, color.R, color.G, color.B));
        brush.Freeze();
        return brush;
    }

    private static System.Drawing.Color DrawingColorOf(string hex)
    {
        var color = (System.Windows.Media.Color)System.Windows.Media.ColorConverter.ConvertFromString(hex)!;
        return System.Drawing.Color.FromArgb(255, color.R, color.G, color.B);
    }
}
