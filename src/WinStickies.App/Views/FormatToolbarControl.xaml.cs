using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using MediaBrush = System.Windows.Media.Brush;
using MediaBrushes = System.Windows.Media.Brushes;
using MediaColor = System.Windows.Media.Color;
using WpfButton = System.Windows.Controls.Button;
using WpfUserControl = System.Windows.Controls.UserControl;

namespace WinStickies.App.Views;

public sealed record SelectionFormatState(
    bool Bold,
    bool Italic,
    bool Underline,
    bool Strike,
    bool Highlight,
    bool BulletList,
    bool OrderedList,
    bool TaskList,
    bool Heading1,
    bool Heading2,
    bool CodeBlock,
    string TextColor,
    bool Heading3 = false,
    bool Blockquote = false,
    bool Link = false);

public partial class FormatToolbarControl : WpfUserControl
{
    private static readonly string[] FavoriteFontFamilies =
    [
        "Segoe UI Variable Text",
        "Segoe UI",
        "Calibri",
        "Georgia",
        "Cascadia Code",
        "Consolas",
        "Arial",
        "Verdana"
    ];

    private static readonly IReadOnlyList<string> FontFamilies = LoadFontFamilies();
    private static readonly double[] FontSizes = [11, 12, 13, 14, 15, 16, 18, 20, 22, 24, 28];

    private static readonly SolidColorBrush LightActiveBg = FreezeBrush(MediaColor.FromArgb(0x2E, 0x00, 0x00, 0x00));
    private static readonly SolidColorBrush LightActiveBorder = FreezeBrush(MediaColor.FromArgb(0x33, 0x00, 0x00, 0x00));
    private static readonly SolidColorBrush DarkActiveBg = FreezeBrush(MediaColor.FromArgb(0x3D, 0xFF, 0xFF, 0xFF));
    private static readonly SolidColorBrush DarkActiveBorder = FreezeBrush(MediaColor.FromArgb(0x52, 0xFF, 0xFF, 0xFF));

    private bool _suppressEvents;
    private bool _isDark;
    private SelectionFormatState? _lastState;

    public event EventHandler<string>? FormatCommandRequested;
    public event EventHandler<(string FontFamily, double FontSize)>? TypographyChanged;
    public event EventHandler<string>? TextColorRequested;
    public event EventHandler<string>? HighlightColorRequested;
    public event EventHandler<double>? OpacityChanged;
    public event EventHandler? InsertLinkRequested;
    public event EventHandler? InsertImageRequested;

    public FormatToolbarControl()
    {
        InitializeComponent();
        FontFamilyCombo.ItemsSource = FontFamilies;
        FontSizeCombo.ItemsSource = FontSizes;
    }

    private static IReadOnlyList<string> LoadFontFamilies()
    {
        var result = new List<string>(FavoriteFontFamilies.Length + 64);
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        foreach (var fav in FavoriteFontFamilies)
        {
            if (seen.Add(fav))
            {
                result.Add(fav);
            }
        }

        var systemFonts = System.Windows.Media.Fonts.SystemFontFamilies
            .Select(f => f.Source)
            .Where(name => !string.IsNullOrWhiteSpace(name))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .OrderBy(name => name, StringComparer.CurrentCultureIgnoreCase);

        foreach (var name in systemFonts)
        {
            if (seen.Add(name))
            {
                result.Add(name);
            }
        }

        return result;
    }

    private static SolidColorBrush FreezeBrush(MediaColor color)
    {
        var brush = new SolidColorBrush(color);
        brush.Freeze();
        return brush;
    }

    public void InitializeState(string fontFamily, double fontSize, double opacity)
    {
        _suppressEvents = true;
        try
        {
            var matchedFamily = FontFamilies.FirstOrDefault(f =>
                string.Equals(f, fontFamily, StringComparison.OrdinalIgnoreCase)) ?? FontFamilies[0];
            FontFamilyCombo.SelectedItem = matchedFamily;

            var matchedSize = FontSizes.OrderBy(s => Math.Abs(s - fontSize)).First();
            FontSizeCombo.SelectedItem = matchedSize;

            var clampedOpacity = Math.Clamp(opacity, 0.35, 1.0);
            OpacitySlider.Value = clampedOpacity;
            OpacityPercentText.Text = $"{Math.Round(clampedOpacity * 100)}%";
        }
        finally
        {
            _suppressEvents = false;
        }
    }

    public void ApplyThemeBrushes(MediaBrush background, MediaBrush border, MediaBrush foreground, bool isDark = false)
    {
        _isDark = isDark;
        ToolbarBorder.Background = background;
        ToolbarBorder.BorderBrush = border;
        Foreground = isDark
            ? FreezeBrush(MediaColor.FromRgb(0xF0, 0xF2, 0xF5))
            : foreground;

        if (isDark)
        {
            var surfaceDark = FreezeBrush(MediaColor.FromRgb(0x2C, 0x2E, 0x34));
            var borderDark = FreezeBrush(MediaColor.FromRgb(0x43, 0x46, 0x50));
            var textDark = FreezeBrush(MediaColor.FromRgb(0xF0, 0xF2, 0xF5));

            Resources["FmtHoverBrush"] = FreezeBrush(MediaColor.FromArgb(0x26, 0xFF, 0xFF, 0xFF));
            Resources["FmtPressedBrush"] = FreezeBrush(MediaColor.FromArgb(0x38, 0xFF, 0xFF, 0xFF));
            Resources["FmtSeparatorBrush"] = FreezeBrush(MediaColor.FromArgb(0x2E, 0xFF, 0xFF, 0xFF));

            Resources["FmtComboBgBrush"] = surfaceDark;
            Resources["FmtComboBorderBrush"] = borderDark;
            Resources["FmtComboHoverBgBrush"] = FreezeBrush(MediaColor.FromRgb(0x35, 0x38, 0x41));
            Resources["FmtComboHoverBorderBrush"] = FreezeBrush(MediaColor.FromRgb(0x56, 0x5A, 0x66));
            Resources["FmtComboForegroundBrush"] = textDark;
            Resources["FmtComboDropdownBgBrush"] = surfaceDark;
            Resources["FmtComboDropdownBorderBrush"] = borderDark;
            Resources["FmtComboDropdownForegroundBrush"] = textDark;
            Resources["FmtComboItemHoverBrush"] = FreezeBrush(MediaColor.FromArgb(0x22, 0xFF, 0xFF, 0xFF));
            Resources["FmtComboItemSelectedBrush"] = FreezeBrush(MediaColor.FromArgb(0x44, 0x7C, 0xB7, 0xFF));

            Resources["FmtScrollThumbBrush"] = FreezeBrush(MediaColor.FromArgb(0x4D, 0xFF, 0xFF, 0xFF));
            Resources["FmtScrollThumbHoverBrush"] = FreezeBrush(MediaColor.FromArgb(0x73, 0xFF, 0xFF, 0xFF));

            Resources["FmtSliderTrackBrush"] = FreezeBrush(MediaColor.FromArgb(0x3D, 0xFF, 0xFF, 0xFF));
            Resources["FmtSliderFillBrush"] = FreezeBrush(MediaColor.FromRgb(0x7C, 0xB7, 0xFF));
            Resources["FmtSliderThumbBrush"] = FreezeBrush(MediaColor.FromRgb(0x7C, 0xB7, 0xFF));
            Resources["FmtSliderThumbBorderBrush"] = surfaceDark;

            Resources["FmtPopupBgBrush"] = surfaceDark;
            Resources["FmtPopupBorderBrush"] = borderDark;
            Resources["FmtSwatchBorderBrush"] = FreezeBrush(MediaColor.FromArgb(0x66, 0xFF, 0xFF, 0xFF));
            Resources["FmtSwatchHoverBorderBrush"] = FreezeBrush(MediaColor.FromArgb(0xCC, 0xFF, 0xFF, 0xFF));
            Resources["FmtClearSwatchBgBrush"] = FreezeBrush(MediaColor.FromRgb(0x38, 0x3B, 0x43));
        }
        else
        {
            var white = FreezeBrush(MediaColor.FromRgb(0xFF, 0xFF, 0xFF));
            var lightBorder = FreezeBrush(MediaColor.FromRgb(0xD4, 0xD8, 0xDF));
            var lightText = FreezeBrush(MediaColor.FromRgb(0x1B, 0x1B, 0x1B));

            Resources["FmtHoverBrush"] = FreezeBrush(MediaColor.FromArgb(0x1A, 0x00, 0x00, 0x00));
            Resources["FmtPressedBrush"] = FreezeBrush(MediaColor.FromArgb(0x2C, 0x00, 0x00, 0x00));
            Resources["FmtSeparatorBrush"] = FreezeBrush(MediaColor.FromArgb(0x28, 0x00, 0x00, 0x00));

            Resources["FmtComboBgBrush"] = FreezeBrush(MediaColor.FromArgb(0x88, 0xFF, 0xFF, 0xFF));
            Resources["FmtComboBorderBrush"] = FreezeBrush(MediaColor.FromArgb(0x26, 0x00, 0x00, 0x00));
            Resources["FmtComboHoverBgBrush"] = FreezeBrush(MediaColor.FromArgb(0xC8, 0xFF, 0xFF, 0xFF));
            Resources["FmtComboHoverBorderBrush"] = FreezeBrush(MediaColor.FromArgb(0x3C, 0x00, 0x00, 0x00));
            Resources["FmtComboForegroundBrush"] = foreground;
            Resources["FmtComboDropdownBgBrush"] = white;
            Resources["FmtComboDropdownBorderBrush"] = lightBorder;
            Resources["FmtComboDropdownForegroundBrush"] = lightText;
            Resources["FmtComboItemHoverBrush"] = FreezeBrush(MediaColor.FromArgb(0x12, 0x00, 0x00, 0x00));
            Resources["FmtComboItemSelectedBrush"] = FreezeBrush(MediaColor.FromArgb(0x1F, 0x00, 0x67, 0xC0));

            Resources["FmtScrollThumbBrush"] = FreezeBrush(MediaColor.FromArgb(0x3A, 0x00, 0x00, 0x00));
            Resources["FmtScrollThumbHoverBrush"] = FreezeBrush(MediaColor.FromArgb(0x5C, 0x00, 0x00, 0x00));

            Resources["FmtSliderTrackBrush"] = FreezeBrush(MediaColor.FromArgb(0x2C, 0x00, 0x00, 0x00));
            Resources["FmtSliderFillBrush"] = FreezeBrush(MediaColor.FromRgb(0x00, 0x67, 0xC0));
            Resources["FmtSliderThumbBrush"] = FreezeBrush(MediaColor.FromRgb(0x00, 0x67, 0xC0));
            Resources["FmtSliderThumbBorderBrush"] = white;

            Resources["FmtPopupBgBrush"] = white;
            Resources["FmtPopupBorderBrush"] = FreezeBrush(MediaColor.FromRgb(0xD0, 0xD5, 0xDD));
            Resources["FmtSwatchBorderBrush"] = FreezeBrush(MediaColor.FromArgb(0x4D, 0x00, 0x00, 0x00));
            Resources["FmtSwatchHoverBorderBrush"] = FreezeBrush(MediaColor.FromArgb(0xCC, 0x00, 0x00, 0x00));
            Resources["FmtClearSwatchBgBrush"] = white;
        }

        if (_lastState is not null)
        {
            UpdateSelectionState(_lastState);
        }
    }

    public void UpdateSelectionState(SelectionFormatState state)
    {
        _lastState = state;
        SetActive(BoldButton, state.Bold);
        SetActive(ItalicButton, state.Italic);
        SetActive(UnderlineButton, state.Underline);
        SetActive(StrikeButton, state.Strike);
        SetActive(HighlightMenuButton, state.Highlight);
        SetActive(BulletListButton, state.BulletList);
        SetActive(OrderedListButton, state.OrderedList);
        SetActive(TaskListButton, state.TaskList);
        SetActive(H1Button, state.Heading1);
        SetActive(H2Button, state.Heading2);
        SetActive(H3Button, state.Heading3);
        SetActive(BlockquoteButton, state.Blockquote);
        SetActive(LinkButton, state.Link);
        SetActive(CodeBlockButton, state.CodeBlock);

        if (!string.IsNullOrWhiteSpace(state.TextColor))
        {
            try
            {
                var brush = (SolidColorBrush)new BrushConverter().ConvertFromString(state.TextColor)!;
                TextColorIndicator.Background = brush;
            }
            catch
            {
                // Keep previous indicator color if CSS color isn't parseable by WPF
            }
        }
    }

    private void SetActive(WpfButton button, bool isActive)
    {
        if (isActive)
        {
            button.Background = _isDark ? DarkActiveBg : LightActiveBg;
            button.BorderBrush = _isDark ? DarkActiveBorder : LightActiveBorder;
        }
        else
        {
            button.Background = MediaBrushes.Transparent;
            button.BorderBrush = MediaBrushes.Transparent;
        }
    }

    private void FormatButton_Click(object sender, RoutedEventArgs e)
    {
        if (sender is WpfButton { Tag: string cmd })
        {
            FormatCommandRequested?.Invoke(this, cmd);
        }
    }

    private void LinkButton_Click(object sender, RoutedEventArgs e)
    {
        TextColorPopup.IsOpen = false;
        HighlightPopup.IsOpen = false;
        InsertLinkRequested?.Invoke(this, EventArgs.Empty);
    }

    private void InsertImageButton_Click(object sender, RoutedEventArgs e)
    {
        TextColorPopup.IsOpen = false;
        HighlightPopup.IsOpen = false;
        InsertImageRequested?.Invoke(this, EventArgs.Empty);
    }

    private void FontFamilyCombo_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_suppressEvents) return;
        EmitTypography();
    }

    private void FontSizeCombo_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_suppressEvents) return;
        EmitTypography();
    }

    private void DecreaseFontSize_Click(object sender, RoutedEventArgs e)
    {
        var idx = FontSizeCombo.SelectedIndex;
        if (idx > 0)
        {
            FontSizeCombo.SelectedIndex = idx - 1;
        }
    }

    private void IncreaseFontSize_Click(object sender, RoutedEventArgs e)
    {
        var idx = FontSizeCombo.SelectedIndex;
        if (idx >= 0 && idx < FontSizes.Length - 1)
        {
            FontSizeCombo.SelectedIndex = idx + 1;
        }
    }

    private void EmitTypography()
    {
        var family = FontFamilyCombo.SelectedItem as string ?? FontFamilies[0];
        var size = FontSizeCombo.SelectedItem is double d ? d : 14;
        TypographyChanged?.Invoke(this, (family, size));
    }

    private void OpacitySlider_ValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        var val = Math.Clamp(e.NewValue, 0.35, 1.0);
        if (OpacityPercentText is not null)
        {
            OpacityPercentText.Text = $"{Math.Round(val * 100)}%";
        }

        if (_suppressEvents) return;
        OpacityChanged?.Invoke(this, val);
    }

    private void TextColorMenuButton_Click(object sender, RoutedEventArgs e)
    {
        HighlightPopup.IsOpen = false;
        TextColorPopup.IsOpen = !TextColorPopup.IsOpen;
    }

    private void HighlightMenuButton_Click(object sender, RoutedEventArgs e)
    {
        TextColorPopup.IsOpen = false;
        HighlightPopup.IsOpen = !HighlightPopup.IsOpen;
    }

    private void TextColorSwatch_Click(object sender, RoutedEventArgs e)
    {
        TextColorPopup.IsOpen = false;
        if (sender is WpfButton { Tag: string color })
        {
            if (!string.IsNullOrEmpty(color))
            {
                try
                {
                    TextColorIndicator.Background = (SolidColorBrush)new BrushConverter().ConvertFromString(color)!;
                }
                catch
                {
                }
            }
            TextColorRequested?.Invoke(this, color);
        }
    }

    private void HighlightSwatch_Click(object sender, RoutedEventArgs e)
    {
        HighlightPopup.IsOpen = false;
        if (sender is WpfButton { Tag: string color })
        {
            if (!string.IsNullOrEmpty(color))
            {
                try
                {
                    HighlightColorIndicator.Background = (SolidColorBrush)new BrushConverter().ConvertFromString(color)!;
                }
                catch
                {
                }
            }
            HighlightColorRequested?.Invoke(this, color);
        }
    }
}
