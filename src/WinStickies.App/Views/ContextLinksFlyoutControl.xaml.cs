using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using WinStickies.Core.Models;
using WinStickies.Core.Services;
using WinStickies.Interop.Context;
using MediaColor = System.Windows.Media.Color;
using MediaGeometry = System.Windows.Media.Geometry;
using WpfKeyEventArgs = System.Windows.Input.KeyEventArgs;

namespace WinStickies.App.Views;

/// <summary>
/// Fluent flyout control for viewing, removing, and adding contextual links on a sticky note
/// from the last active context, currently open desktop apps, or manual entry.
/// </summary>
public partial class ContextLinksFlyoutControl : System.Windows.Controls.UserControl
{
    private static readonly MediaGeometry AppIconGeometry = ParseFrozen("M1.5,2.5 H12.5 V11.5 H1.5 Z M1.5,5 H12.5");
    private static readonly MediaGeometry DomainIconGeometry = ParseFrozen("M7,1 A6,6 0 1 0 7,13 A6,6 0 1 0 7,1 Z M1.5,7 H12.5 M7,1 C4.8,3.2 4.8,10.8 7,13 M7,1 C9.2,3.2 9.2,10.8 7,13");
    private static readonly MediaGeometry UrlIconGeometry = ParseFrozen("M5.5,8.5 L8.5,5.5 M4.2,6.2 L2.8,7.6 A2.5,2.5 0 0 0 6.3,11.1 L7.7,9.7 M9.8,7.8 L11.2,6.4 A2.5,2.5 0 0 0 7.7,2.9 L6.3,4.3");
    private static readonly MediaGeometry FileIconGeometry = ParseFrozen("M3,1.5 H8.5 L11.5,4.5 V12.5 H3 Z M8.5,1.5 V4.5 H11.5");
    private static readonly MediaGeometry WindowTitleIconGeometry = ParseFrozen("M1.5,2.5 H12.5 V11.5 H1.5 Z M3.5,5.5 H10.5 M3.5,8.2 H8");

    private string _currentNoteId = string.Empty;

    public event EventHandler<string>? RemoveLinkRequested;
    public event EventHandler<NoteContextLink>? AddLinkRequested;
    public event EventHandler? RefreshRequested;

    public ContextLinksFlyoutControl()
    {
        InitializeComponent();
        UpdateManualPlaceholder();
    }

    public void Bind(
        StickyNote note,
        ActiveContext activeContext,
        IReadOnlyList<OpenAppInfo> openApps,
        bool isDark)
    {
        ArgumentNullException.ThrowIfNull(note);
        _currentNoteId = note.Id;

        var theme = CreatePalette(isDark);
        ApplyTheme(theme, isDark);

        LinksCountText.Text = note.ContextLinks.Count.ToString();

        // 1. Existing links
        var existingItems = note.ContextLinks
            .Select(link => new ExistingLinkItem(
                LinkId: link.Id,
                DisplayLabel: string.IsNullOrWhiteSpace(link.DisplayLabel) ? link.MatchValue : link.DisplayLabel,
                KindLabel: GetKindLabel(link.LinkType),
                TooltipText: $"{GetKindLabel(link.LinkType)}: {link.MatchValue}",
                IconGeometry: GetIconGeometry(link.LinkType),
                IconBrush: theme.IconBrush,
                PrimaryTextBrush: theme.PrimaryText,
                SecondaryTextBrush: theme.SecondaryText,
                RowBackground: theme.CardBackground,
                RowBorderBrush: theme.CardBorder))
            .ToList();

        ExistingLinksList.ItemsSource = existingItems;
        var hasLinks = existingItems.Count > 0;
        ExistingLinksScroll.Visibility = hasLinks ? Visibility.Visible : Visibility.Collapsed;
        EmptyLinksText.Visibility = hasLinks ? Visibility.Collapsed : Visibility.Visible;

        // 2. Active detected context
        var options = BuildActiveContextOptions(note, activeContext, theme);
        ContextOptionsList.ItemsSource = options;
        var hasOptions = options.Count > 0;
        ContextOptionsList.Visibility = hasOptions ? Visibility.Visible : Visibility.Collapsed;
        NoActiveContextText.Visibility = hasOptions ? Visibility.Collapsed : Visibility.Visible;

        // 3. Currently open desktop apps
        var appItems = BuildOpenAppOptions(note, openApps ?? [], theme);
        OpenAppsList.ItemsSource = appItems;
        var hasApps = appItems.Count > 0;
        OpenAppsScroll.Visibility = hasApps ? Visibility.Visible : Visibility.Collapsed;
        NoOpenAppsText.Visibility = hasApps ? Visibility.Collapsed : Visibility.Visible;
    }

    private void ApplyTheme(FlyoutPalette theme, bool isDark)
    {
        FlyoutSurface.Background = theme.SurfaceBackground;
        FlyoutSurface.BorderBrush = theme.SurfaceBorder;
        HeaderTitle.Foreground = theme.PrimaryText;
        HeaderIcon.Stroke = theme.IconBrush;
        LinksCountPill.Background = theme.PillBackground;
        LinksCountText.Foreground = theme.SecondaryText;
        RefreshButton.Foreground = theme.SecondaryText;
        EmptyLinksText.Foreground = theme.SecondaryText;
        SectionDivider.Background = theme.Divider;
        OpenAppsDivider.Background = theme.Divider;
        ManualDivider.Background = theme.Divider;
        ActiveSectionTitle.Foreground = theme.SecondaryText;
        OpenAppsSectionTitle.Foreground = theme.SecondaryText;
        ManualSectionTitle.Foreground = theme.SecondaryText;
        NoActiveContextText.Foreground = theme.SecondaryText;
        NoOpenAppsText.Foreground = theme.SecondaryText;

        Resources["FlyoutHoverBrush"] = FreezeBrush(isDark
            ? MediaColor.FromArgb(0x1E, 0xFF, 0xFF, 0xFF)
            : MediaColor.FromArgb(0x0E, 0x00, 0x00, 0x00));
        Resources["FlyoutPressedBrush"] = FreezeBrush(isDark
            ? MediaColor.FromArgb(0x30, 0xFF, 0xFF, 0xFF)
            : MediaColor.FromArgb(0x1A, 0x00, 0x00, 0x00));
        Resources["RemoveHoverBrush"] = FreezeBrush(isDark
            ? MediaColor.FromArgb(0x30, 0xF8, 0x71, 0x71)
            : MediaColor.FromArgb(0x1A, 0xC4, 0x2B, 0x1C));
        Resources["RemovePressedBrush"] = FreezeBrush(isDark
            ? MediaColor.FromArgb(0x48, 0xF8, 0x71, 0x71)
            : MediaColor.FromArgb(0x2E, 0xC4, 0x2B, 0x1C));
        Resources["RemoveHoverForegroundBrush"] = FreezeBrush(isDark
            ? MediaColor.FromRgb(0xFC, 0xA5, 0xA5)
            : MediaColor.FromRgb(0xC4, 0x2B, 0x1C));
        Resources["FlyoutScrollThumbBrush"] = FreezeBrush(isDark
            ? MediaColor.FromArgb(0x45, 0xFF, 0xFF, 0xFF)
            : MediaColor.FromArgb(0x38, 0x00, 0x00, 0x00));
        Resources["FlyoutScrollThumbHoverBrush"] = FreezeBrush(isDark
            ? MediaColor.FromArgb(0x70, 0xFF, 0xFF, 0xFF)
            : MediaColor.FromArgb(0x60, 0x00, 0x00, 0x00));
        Resources["FlyoutInputBgBrush"] = theme.CardBackground;
        Resources["FlyoutInputBorderBrush"] = theme.CardBorder;
        Resources["FlyoutInputFgBrush"] = theme.PrimaryText;
        Resources["FlyoutAccentBrush"] = theme.AccentBrush;
    }

    private static List<ContextOptionItem> BuildActiveContextOptions(
        StickyNote note,
        ActiveContext context,
        FlyoutPalette theme)
    {
        var items = new List<ContextOptionItem>();
        if (context is null || context.IsEmpty)
        {
            return items;
        }

        if (!string.IsNullOrWhiteSpace(context.ProcessName))
        {
            var value = context.ProcessName.Trim();
            items.Add(CreateOption(note, ContextLinkType.App, "App", value, value, value, theme));
        }

        if (!string.IsNullOrWhiteSpace(context.Domain))
        {
            var value = context.Domain.Trim();
            items.Add(CreateOption(note, ContextLinkType.Domain, "Dominio", value, value, value, theme));
        }

        if (!string.IsNullOrWhiteSpace(context.Url))
        {
            var value = context.Url.Trim();
            var label = ShortenUrl(value);
            items.Add(CreateOption(note, ContextLinkType.Url, "URL exacta", value, label, label, theme));
        }

        if (!string.IsNullOrWhiteSpace(context.FilePath))
        {
            var value = context.FilePath.Trim();
            var label = ExtractFileLabel(value);
            items.Add(CreateOption(note, ContextLinkType.FilePath, "Archivo", value, label, label, theme));
        }

        if (!string.IsNullOrWhiteSpace(context.WindowTitle))
        {
            var value = context.WindowTitle.Trim();
            var label = Truncate(value, 44);
            items.Add(CreateOption(note, ContextLinkType.WindowTitle, "Título de ventana", value, label, label, theme));
        }

        return items;
    }

    private static List<ContextOptionItem> BuildOpenAppOptions(
        StickyNote note,
        IReadOnlyList<OpenAppInfo> openApps,
        FlyoutPalette theme)
    {
        var items = new List<ContextOptionItem>(openApps.Count);
        foreach (var app in openApps)
        {
            if (string.IsNullOrWhiteSpace(app.ProcessName))
            {
                continue;
            }

            var display = string.IsNullOrWhiteSpace(app.DisplayName) ? app.ProcessName : app.DisplayName;
            var subtitle = !string.IsNullOrWhiteSpace(app.WindowTitle)
                ? $"{app.ProcessName} · {Truncate(app.WindowTitle, 36)}"
                : app.ProcessName;

            items.Add(CreateOption(
                note,
                ContextLinkType.App,
                "App",
                app.ProcessName,
                display,
                subtitle,
                theme));
        }

        return items;
    }

    private static ContextOptionItem CreateOption(
        StickyNote note,
        ContextLinkType linkType,
        string kindLabel,
        string matchValue,
        string displayLabel,
        string valuePreview,
        FlyoutPalette theme)
    {
        var alreadyLinked = HasEquivalentLink(note, linkType, matchValue);
        var tooltip = alreadyLinked
            ? $"Ya vinculado ({kindLabel}): {matchValue}"
            : $"Vincular a {kindLabel}: {matchValue}";

        return new ContextOptionItem(
            LinkType: linkType,
            KindLabel: kindLabel,
            MatchValue: matchValue,
            DisplayLabel: displayLabel,
            ValuePreview: valuePreview,
            TooltipText: tooltip,
            CanAdd: !alreadyLinked,
            AddIconVisibility: alreadyLinked ? Visibility.Collapsed : Visibility.Visible,
            LinkedIconVisibility: alreadyLinked ? Visibility.Visible : Visibility.Collapsed,
            IconGeometry: GetIconGeometry(linkType),
            IconBrush: theme.IconBrush,
            PrimaryTextBrush: theme.PrimaryText,
            SecondaryTextBrush: theme.SecondaryText,
            AccentBrush: theme.AccentBrush);
    }

    private static bool HasEquivalentLink(StickyNote note, ContextLinkType linkType, string matchValue)
    {
        var normalizedTarget = NormalizeMatchValue(linkType, matchValue);
        return note.ContextLinks.Any(l =>
            l.LinkType == linkType &&
            string.Equals(NormalizeMatchValue(l.LinkType, l.MatchValue), normalizedTarget, StringComparison.OrdinalIgnoreCase));
    }

    private static string NormalizeMatchValue(ContextLinkType linkType, string raw)
    {
        var trimmed = (raw ?? string.Empty).Trim();
        return linkType switch
        {
            ContextLinkType.App when trimmed.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) => trimmed[..^4],
            ContextLinkType.Url => trimmed.TrimEnd('/'),
            _ => trimmed
        };
    }

    private void RefreshButton_Click(object sender, RoutedEventArgs e) =>
        RefreshRequested?.Invoke(this, EventArgs.Empty);

    private void RemoveLinkButton_Click(object sender, RoutedEventArgs e)
    {
        if (sender is System.Windows.Controls.Button { Tag: string linkId } &&
            !string.IsNullOrWhiteSpace(linkId))
        {
            RemoveLinkRequested?.Invoke(this, linkId);
        }
    }

    private void AddContextOption_Click(object sender, RoutedEventArgs e)
    {
        if (sender is System.Windows.Controls.Button { Tag: ContextOptionItem option } && option.CanAdd)
        {
            var newLink = new NoteContextLink
            {
                NoteId = _currentNoteId,
                LinkType = option.LinkType,
                MatchValue = option.MatchValue,
                DisplayLabel = option.DisplayLabel,
                CreatedAtUtc = DateTime.UtcNow
            };

            AddLinkRequested?.Invoke(this, newLink);
        }
    }

    private void ManualTypeCombo_SelectionChanged(object sender, SelectionChangedEventArgs e) =>
        UpdateManualPlaceholder();

    private void ManualValueBox_TextChanged(object sender, TextChangedEventArgs e)
    {
        if (ManualPlaceholderText is not null)
        {
            ManualPlaceholderText.Visibility = string.IsNullOrEmpty(ManualValueBox.Text)
                ? Visibility.Visible
                : Visibility.Collapsed;
        }
    }

    private void ManualValueBox_KeyDown(object sender, WpfKeyEventArgs e)
    {
        if (e.Key == Key.Enter)
        {
            SubmitManualLink();
            e.Handled = true;
        }
    }

    private void AddManualButton_Click(object sender, RoutedEventArgs e) => SubmitManualLink();

    private void SubmitManualLink()
    {
        var raw = ManualValueBox.Text?.Trim();
        if (string.IsNullOrWhiteSpace(raw))
        {
            return;
        }

        var selectedType = GetSelectedManualType();
        var matchValue = raw;
        var displayLabel = raw;

        switch (selectedType)
        {
            case ContextLinkType.App:
                if (matchValue.EndsWith(".exe", StringComparison.OrdinalIgnoreCase))
                {
                    matchValue = matchValue[..^4];
                }
                displayLabel = matchValue;
                break;

            case ContextLinkType.Domain:
                matchValue = ContextMatcher.ExtractDomain(raw) ?? raw.ToLowerInvariant();
                displayLabel = matchValue;
                break;

            case ContextLinkType.Url:
                if (!matchValue.Contains("://", StringComparison.Ordinal))
                {
                    matchValue = "https://" + matchValue;
                }
                displayLabel = ShortenUrl(matchValue);
                break;

            case ContextLinkType.FilePath:
                displayLabel = ExtractFileLabel(matchValue);
                break;

            case ContextLinkType.WindowTitle:
                displayLabel = Truncate(matchValue, 44);
                break;
        }

        var link = new NoteContextLink
        {
            NoteId = _currentNoteId,
            LinkType = selectedType,
            MatchValue = matchValue,
            DisplayLabel = displayLabel,
            CreatedAtUtc = DateTime.UtcNow
        };

        ManualValueBox.Clear();
        AddLinkRequested?.Invoke(this, link);
    }

    private ContextLinkType GetSelectedManualType()
    {
        if (ManualTypeCombo?.SelectedItem is ComboBoxItem { Tag: string tag } &&
            Enum.TryParse<ContextLinkType>(tag, out var parsed))
        {
            return parsed;
        }

        return ContextLinkType.App;
    }

    private void UpdateManualPlaceholder()
    {
        if (ManualPlaceholderText is null)
        {
            return;
        }

        ManualPlaceholderText.Text = GetSelectedManualType() switch
        {
            ContextLinkType.App => "ej. chrome, Code",
            ContextLinkType.Domain => "ej. github.com",
            ContextLinkType.Url => "https://...",
            ContextLinkType.FilePath => "Informe.docx o ruta",
            ContextLinkType.WindowTitle => "Texto del título",
            _ => "Valor..."
        };
    }

    private static string GetKindLabel(ContextLinkType linkType) => linkType switch
    {
        ContextLinkType.App => "App",
        ContextLinkType.Domain => "Dominio",
        ContextLinkType.Url => "URL exacta",
        ContextLinkType.FilePath => "Archivo",
        ContextLinkType.WindowTitle => "Título de ventana",
        _ => "Contexto"
    };

    private static MediaGeometry GetIconGeometry(ContextLinkType linkType) => linkType switch
    {
        ContextLinkType.App => AppIconGeometry,
        ContextLinkType.Domain => DomainIconGeometry,
        ContextLinkType.Url => UrlIconGeometry,
        ContextLinkType.FilePath => FileIconGeometry,
        ContextLinkType.WindowTitle => WindowTitleIconGeometry,
        _ => UrlIconGeometry
    };

    private static string ExtractFileLabel(string filePath)
    {
        var name = System.IO.Path.GetFileName(filePath);
        return string.IsNullOrWhiteSpace(name) ? filePath : name;
    }

    private static string ShortenUrl(string rawUrl)
    {
        var clean = rawUrl;
        if (clean.StartsWith("https://", StringComparison.OrdinalIgnoreCase))
        {
            clean = clean[8..];
        }
        else if (clean.StartsWith("http://", StringComparison.OrdinalIgnoreCase))
        {
            clean = clean[7..];
        }

        return Truncate(clean.TrimEnd('/'), 46);
    }

    private static string Truncate(string value, int maxLength) =>
        value.Length <= maxLength ? value : value[..(maxLength - 1)] + "…";

    private static MediaGeometry ParseFrozen(string pathData)
    {
        var geometry = MediaGeometry.Parse(pathData);
        geometry.Freeze();
        return geometry;
    }

    private static SolidColorBrush FreezeBrush(MediaColor color)
    {
        var brush = new SolidColorBrush(color);
        brush.Freeze();
        return brush;
    }

    private static FlyoutPalette CreatePalette(bool isDark) => isDark
        ? new FlyoutPalette(
            SurfaceBackground: FreezeBrush(MediaColor.FromRgb(0x2C, 0x2E, 0x34)),
            SurfaceBorder: FreezeBrush(MediaColor.FromRgb(0x43, 0x46, 0x50)),
            CardBackground: FreezeBrush(MediaColor.FromRgb(0x35, 0x38, 0x41)),
            CardBorder: FreezeBrush(MediaColor.FromRgb(0x46, 0x4A, 0x56)),
            PillBackground: FreezeBrush(MediaColor.FromRgb(0x3B, 0x3E, 0x47)),
            Divider: FreezeBrush(MediaColor.FromRgb(0x3F, 0x42, 0x4C)),
            PrimaryText: FreezeBrush(MediaColor.FromRgb(0xF3, 0xF4, 0xF6)),
            SecondaryText: FreezeBrush(MediaColor.FromRgb(0x9C, 0xA3, 0xAF)),
            IconBrush: FreezeBrush(MediaColor.FromRgb(0xB4, 0xBB, 0xC7)),
            AccentBrush: FreezeBrush(MediaColor.FromRgb(0x60, 0xCD, 0xFF)))
        : new FlyoutPalette(
            SurfaceBackground: FreezeBrush(MediaColor.FromRgb(0xFF, 0xFF, 0xFF)),
            SurfaceBorder: FreezeBrush(MediaColor.FromRgb(0xD8, 0xDC, 0xE3)),
            CardBackground: FreezeBrush(MediaColor.FromRgb(0xF6, 0xF7, 0xF9)),
            CardBorder: FreezeBrush(MediaColor.FromRgb(0xE5, 0xE7, 0xEB)),
            PillBackground: FreezeBrush(MediaColor.FromRgb(0xEC, 0xEE, 0xF2)),
            Divider: FreezeBrush(MediaColor.FromRgb(0xE5, 0xE7, 0xEB)),
            PrimaryText: FreezeBrush(MediaColor.FromRgb(0x1B, 0x1B, 0x1B)),
            SecondaryText: FreezeBrush(MediaColor.FromRgb(0x5F, 0x63, 0x68)),
            IconBrush: FreezeBrush(MediaColor.FromRgb(0x4B, 0x55, 0x63)),
            AccentBrush: FreezeBrush(MediaColor.FromRgb(0x00, 0x67, 0xC0)));

    private sealed record FlyoutPalette(
        SolidColorBrush SurfaceBackground,
        SolidColorBrush SurfaceBorder,
        SolidColorBrush CardBackground,
        SolidColorBrush CardBorder,
        SolidColorBrush PillBackground,
        SolidColorBrush Divider,
        SolidColorBrush PrimaryText,
        SolidColorBrush SecondaryText,
        SolidColorBrush IconBrush,
        SolidColorBrush AccentBrush);

    private sealed record ExistingLinkItem(
        string LinkId,
        string DisplayLabel,
        string KindLabel,
        string TooltipText,
        MediaGeometry IconGeometry,
        SolidColorBrush IconBrush,
        SolidColorBrush PrimaryTextBrush,
        SolidColorBrush SecondaryTextBrush,
        SolidColorBrush RowBackground,
        SolidColorBrush RowBorderBrush);

    private sealed record ContextOptionItem(
        ContextLinkType LinkType,
        string KindLabel,
        string MatchValue,
        string DisplayLabel,
        string ValuePreview,
        string TooltipText,
        bool CanAdd,
        Visibility AddIconVisibility,
        Visibility LinkedIconVisibility,
        MediaGeometry IconGeometry,
        SolidColorBrush IconBrush,
        SolidColorBrush PrimaryTextBrush,
        SolidColorBrush SecondaryTextBrush,
        SolidColorBrush AccentBrush);
}
