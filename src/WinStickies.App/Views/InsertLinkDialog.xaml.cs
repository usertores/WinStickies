using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using WinStickies.Interop.Windowing;
using MediaColor = System.Windows.Media.Color;

namespace WinStickies.App.Views;

public partial class InsertLinkDialog : Window
{
    public string ResultUrl { get; private set; } = string.Empty;
    public string ResultText { get; private set; } = string.Empty;

    public InsertLinkDialog(string initialUrl = "", string initialText = "", bool isDark = false)
    {
        InitializeComponent();
        ApplyTheme(isDark);

        UrlTextBox.Text = initialUrl ?? string.Empty;
        LinkTextBox.Text = initialText ?? string.Empty;

        SourceInitialized += (_, _) => DwmHelper.ApplyRoundedCorners(this, smallRadius: false);
    }

    private void Window_Loaded(object sender, RoutedEventArgs e)
    {
        if (Owner is null)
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
        }
    }

    private void AcceptButton_Click(object sender, RoutedEventArgs e)
    {
        var rawUrl = UrlTextBox.Text?.Trim() ?? string.Empty;
        if (!TryNormalizeUrl(rawUrl, out var normalizedUrl))
        {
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
        if (isDark)
        {
            SetBrush("DlgSurfaceBrush", 0x23, 0x25, 0x2A);
            SetBrush("DlgBorderBrush", 0x43, 0x46, 0x50);
            SetBrush("DlgHeaderBorderBrush", 0x35, 0x37, 0x3E);
            SetBrush("DlgInputBgBrush", 0x2C, 0x2E, 0x34);
            SetBrush("DlgInputBorderBrush", 0x47, 0x4B, 0x56);
            SetBrush("DlgInputFocusBorderBrush", 0x7C, 0xB7, 0xFF);
            SetBrush("DlgTextBrush", 0xF0, 0xF2, 0xF5);
            SetBrush("DlgMutedBrush", 0xA6, 0xAB, 0xB5);
            SetBrush("DlgAccentBrush", 0x25, 0x63, 0xEB);
            SetBrush("DlgAccentHoverBrush", 0x3B, 0x82, 0xF6);
            SetBrush("DlgAccentPressedBrush", 0x1D, 0x4E, 0xD8);
            SetBrush("DlgSecondaryBgBrush", 0x2C, 0x2E, 0x34);
            SetBrush("DlgSecondaryHoverBrush", 0x36, 0x39, 0x42);
            SetBrush("DlgSecondaryPressedBrush", 0x40, 0x44, 0x4F);
            SetBrush("DlgCloseHoverBrush", 0x26, 0xFF, 0xFF, 0xFF);
            SetBrush("DlgErrorBrush", 0xFF, 0x8A, 0x80);
            Background = (SolidColorBrush)Resources["DlgSurfaceBrush"];
        }
        else
        {
            SetBrush("DlgSurfaceBrush", 0xF7, 0xF7, 0xF8);
            SetBrush("DlgBorderBrush", 0xD1, 0xD5, 0xDB);
            SetBrush("DlgHeaderBorderBrush", 0xE5, 0xE7, 0xEB);
            SetBrush("DlgInputBgBrush", 0xFF, 0xFF, 0xFF);
            SetBrush("DlgInputBorderBrush", 0xCF, 0xD4, 0xDC);
            SetBrush("DlgInputFocusBorderBrush", 0x00, 0x67, 0xC0);
            SetBrush("DlgTextBrush", 0x1B, 0x1B, 0x1B);
            SetBrush("DlgMutedBrush", 0x5F, 0x63, 0x68);
            SetBrush("DlgAccentBrush", 0x00, 0x67, 0xC0);
            SetBrush("DlgAccentHoverBrush", 0x19, 0x75, 0xC5);
            SetBrush("DlgAccentPressedBrush", 0x00, 0x52, 0x9B);
            SetBrush("DlgSecondaryBgBrush", 0xFF, 0xFF, 0xFF);
            SetBrush("DlgSecondaryHoverBrush", 0xF0, 0xF1, 0xF4);
            SetBrush("DlgSecondaryPressedBrush", 0xE4, 0xE6, 0xEB);
            SetBrush("DlgCloseHoverBrush", 0x14, 0x00, 0x00, 0x00);
            SetBrush("DlgErrorBrush", 0xC4, 0x2B, 0x1C);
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
