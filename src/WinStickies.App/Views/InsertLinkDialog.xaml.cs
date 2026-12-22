using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using WinStickies.Interop.Windowing;
using MediaColor = System.Windows.Media.Color;

namespace WinStickies.App.Views;

public partial class InsertLinkDialog : Window
{
    private readonly bool _isDark;
    private readonly bool _hasExistingLink;

    public string ResultUrl { get; private set; } = string.Empty;
    public string ResultText { get; private set; } = string.Empty;

    public InsertLinkDialog(bool isDark = false, string? initialUrl = null, string? initialText = null)
    {
        InitializeComponent();
        _isDark = isDark;
        _hasExistingLink = !string.IsNullOrWhiteSpace(initialUrl);
        ApplyTheme(isDark);

        UrlTextBox.Text = initialUrl?.Trim() ?? string.Empty;
        LinkTextBox.Text = initialText ?? string.Empty;

        if (_hasExistingLink)
        {
            Title = "Editar enlace";
            DialogTitleText.Text = "Editar enlace";
            RemoveLinkButton.Visibility = Visibility.Visible;
        }

        SourceInitialized += (_, _) =>
        {
            DwmHelper.ApplyRoundedCorners(this, smallRadius: false);
            DwmHelper.ApplyImmersiveDarkMode(this, _isDark);
        };
    }

    private void Window_Loaded(object sender, RoutedEventArgs e)
    {
        if (Owner is not null)
        {
            Topmost = Owner.Topmost;
        }
        else
        {
            var workArea = SystemParameters.WorkArea;
            Left = workArea.Left + (workArea.Width - ActualWidth) / 2;
            Top = workArea.Top + (workArea.Height - ActualHeight) / 2;
        }

        UrlTextBox.Focus();
        if (UrlTextBox.Text.Length > 0)
        {
            UrlTextBox.SelectAll();
        }
    }

    private void Header_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (e.ButtonState == MouseButtonState.Pressed)
        {
            DragMove();
        }
    }

    private void UrlTextBox_TextChanged(object sender, TextChangedEventArgs e)
    {
        if (ErrorText.Visibility == Visibility.Visible)
        {
            ErrorText.Visibility = Visibility.Collapsed;
            UrlTextBox.Tag = null;
        }
    }

    private void AcceptButton_Click(object sender, RoutedEventArgs e)
    {
        var rawUrl = UrlTextBox.Text?.Trim() ?? string.Empty;
        if (rawUrl.Length == 0 && _hasExistingLink)
        {
            ResultUrl = string.Empty;
            ResultText = LinkTextBox.Text?.Trim() ?? string.Empty;
            DialogResult = true;
            return;
        }

        if (!TryNormalizeUrl(rawUrl, out var normalizedUrl))
        {
            UrlTextBox.Tag = "Invalid";
            ErrorText.Text = "Introduce una URL válida (por ejemplo, https://ejemplo.com).";
            ErrorText.Visibility = Visibility.Visible;
            UrlTextBox.Focus();
            UrlTextBox.SelectAll();
            return;
        }

        ResultUrl = normalizedUrl;
        ResultText = LinkTextBox.Text?.Trim() ?? string.Empty;
        DialogResult = true;
    }

    private void RemoveLinkButton_Click(object sender, RoutedEventArgs e)
    {
        ResultUrl = string.Empty;
        ResultText = string.Empty;
        DialogResult = true;
    }

    public static bool TryNormalizeUrl(string? rawUrl, out string normalizedUrl)
    {
        normalizedUrl = string.Empty;
        var candidate = rawUrl?.Trim() ?? string.Empty;
        if (candidate.Length == 0 || candidate.Any(char.IsWhiteSpace))
        {
            return false;
        }

        var lower = candidate.ToLowerInvariant();
        if (lower.StartsWith("javascript:", StringComparison.Ordinal) ||
            lower.StartsWith("vbscript:", StringComparison.Ordinal) ||
            lower.StartsWith("data:", StringComparison.Ordinal))
        {
            return false;
        }

        if (!candidate.Contains("://", StringComparison.Ordinal) &&
            !lower.StartsWith("mailto:", StringComparison.Ordinal) &&
            !lower.StartsWith("tel:", StringComparison.Ordinal))
        {
            if (!candidate.Contains('.'))
            {
                return false;
            }

            candidate = "https://" + candidate;
        }

        if (!Uri.TryCreate(candidate, UriKind.Absolute, out var uri))
        {
            return false;
        }

        var scheme = uri.Scheme.ToLowerInvariant();
        if (scheme is not ("http" or "https" or "mailto" or "tel" or "ftp"))
        {
            return false;
        }

        normalizedUrl = scheme is "mailto" or "tel" ? candidate : uri.AbsoluteUri;
        return true;
    }

    private void ApplyTheme(bool isDark)
    {
        FluentThemeResources.Apply(Resources, isDark);

        if (isDark)
        {
            SetBrush("DlgSurfaceBrush", 0x23, 0x25, 0x2A);
            SetBrush("DlgBorderBrush", 0x43, 0x46, 0x50);
            SetBrush("DlgHeaderBorderBrush", 0x35, 0x37, 0x3E);
            SetBrush("DlgInputBgBrush", 0x2C, 0x2E, 0x34);
            SetBrush("DlgInputBorderBrush", 0x47, 0x4B, 0x56);
            SetBrush("DlgInputHoverBorderBrush", 0x5A, 0x5F, 0x6D);
            SetBrush("DlgInputFocusBorderBrush", 0x60, 0xCD, 0xFF);
            SetBrush("DlgTextBrush", 0xF0, 0xF2, 0xF5);
            SetBrush("DlgMutedBrush", 0xA6, 0xAB, 0xB5);
            SetBrush("DlgAccentBrush", 0x60, 0xCD, 0xFF);
            SetBrush("DlgCloseHoverBrush", 0x26, 0xFF, 0xFF, 0xFF);
            SetBrush("DlgErrorBrush", 0xFF, 0x99, 0xA4);
            SetBrush("DlgRemoveHoverBrush", 0x24, 0xFF, 0x99, 0xA4);
            SetBrush("DlgRemovePressedBrush", 0x36, 0xFF, 0x99, 0xA4);
            Background = (SolidColorBrush)Resources["DlgSurfaceBrush"];
        }
        else
        {
            SetBrush("DlgSurfaceBrush", 0xF7, 0xF7, 0xF8);
            SetBrush("DlgBorderBrush", 0xD1, 0xD5, 0xDB);
            SetBrush("DlgHeaderBorderBrush", 0xE5, 0xE7, 0xEB);
            SetBrush("DlgInputBgBrush", 0xFF, 0xFF, 0xFF);
            SetBrush("DlgInputBorderBrush", 0xCF, 0xD4, 0xDC);
            SetBrush("DlgInputHoverBorderBrush", 0xB6, 0xBD, 0xC8);
            SetBrush("DlgInputFocusBorderBrush", 0x00, 0x67, 0xC0);
            SetBrush("DlgTextBrush", 0x1B, 0x1B, 0x1B);
            SetBrush("DlgMutedBrush", 0x5F, 0x63, 0x68);
            SetBrush("DlgAccentBrush", 0x00, 0x67, 0xC0);
            SetBrush("DlgCloseHoverBrush", 0x14, 0x00, 0x00, 0x00);
            SetBrush("DlgErrorBrush", 0xC4, 0x2B, 0x1C);
            SetBrush("DlgRemoveHoverBrush", 0x14, 0xC4, 0x2B, 0x1C);
            SetBrush("DlgRemovePressedBrush", 0x24, 0xC4, 0x2B, 0x1C);
            Background = (SolidColorBrush)Resources["DlgSurfaceBrush"];
        }
    }

    private void SetBrush(string key, byte r, byte g, byte b)
    {
        var brush = new SolidColorBrush(MediaColor.FromRgb(r, g, b));
        brush.Freeze();
        Resources[key] = brush;
    }

    private void SetBrush(string key, byte a, byte r, byte g, byte b)
    {
        var brush = new SolidColorBrush(MediaColor.FromArgb(a, r, g, b));
        brush.Freeze();
        Resources[key] = brush;
    }
}
