using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;
using WinStickies.App.Services;
using WinStickies.Core.Models;
using WinStickies.Core.Services;
using WinStickies.Interop.Windowing;
using MediaColor = System.Windows.Media.Color;

namespace WinStickies.App.Views;

/// <summary>
/// Non-intrusive Windows 11 Fluent toast pill anchored bottom-right above the taskbar.
/// Appears when the Hub is hidden and matched contextual notes exist for the active app/file/web.
/// </summary>
public partial class ContextToastWindow : Window
{
    private static readonly TimeSpan AutoHideDuration = TimeSpan.FromSeconds(5.5);
    private static readonly TimeSpan SameContextCooldown = TimeSpan.FromSeconds(45);

    private readonly DispatcherTimer _autoHideTimer;
    private StickyNote? _primaryNote;
    private string? _lastShownKey;
    private DateTime _lastShownUtc = DateTime.MinValue;
    private bool _isPointerInside;
    private bool _isClosed;

    public event EventHandler<StickyNote>? OpenNoteRequested;
    public event EventHandler? OpenHubRequested;

    public ContextToastWindow()
    {
        InitializeComponent();

        _autoHideTimer = new DispatcherTimer
        {
            Interval = AutoHideDuration
        };
        _autoHideTimer.Tick += (_, _) => HideToast();

        SourceInitialized += (_, _) => DwmHelper.ApplyRoundedCorners(this, smallRadius: true);
        SizeChanged += (_, _) =>
        {
            if (IsVisible)
            {
                PositionBottomRight();
            }
        };
        Closed += (_, _) =>
        {
            _isClosed = true;
            _autoHideTimer.Stop();
        };
    }

    public void ShowSuggestions(ActiveContext context, IReadOnlyList<StickyNote> matchedNotes, bool isDark)
    {
        if (_isClosed)
        {
            return;
        }

        if (!Dispatcher.CheckAccess())
        {
            Dispatcher.Invoke(() => ShowSuggestions(context, matchedNotes, isDark));
            return;
        }

        if (_isClosed)
        {
            return;
        }

        if (context is null || context.IsEmpty || matchedNotes is null || matchedNotes.Count == 0)
        {
            HideToast();
            return;
        }

        var spamKey = BuildContextSpamKey(context, matchedNotes);
        var now = DateTime.UtcNow;
        if (string.Equals(spamKey, _lastShownKey, StringComparison.OrdinalIgnoreCase) &&
            (now - _lastShownUtc) < SameContextCooldown)
        {
            return;
        }

        _lastShownKey = spamKey;
        _lastShownUtc = now;
        _primaryNote = matchedNotes[0];

        var noteTheme = NoteThemePalette.Get(_primaryNote.ColorTheme);
        ApplyTheme(isDark, noteTheme);

        var contextLabel = FormatContextLabel(context);
        var count = matchedNotes.Count;
        var noun = count == 1 ? "note" : "notes";
        ContextSummaryText.Text = string.IsNullOrWhiteSpace(contextLabel)
            ? (count == 1 ? "1 suggested note" : $"{count} suggested notes")
            : $"{count} {noun} for {contextLabel}";

        var cleanedTitle = MarkdownPreviewHelper.StripMarkdownLine(_primaryNote.Title);
        PrimaryNoteTitleText.Text = string.IsNullOrWhiteSpace(cleanedTitle)
            ? MarkdownPreviewHelper.DefaultTitle
            : cleanedTitle;

        if (count > 1)
        {
            ExtraCountText.Text = $"+{count - 1} more";
            ExtraCountBadge.Visibility = Visibility.Visible;
        }
        else
        {
            ExtraCountBadge.Visibility = Visibility.Collapsed;
        }

        PositionBottomRight();

        if (!IsVisible)
        {
            Show();
            PositionBottomRight();
        }

        ContentGrid.BeginAnimation(
            OpacityProperty,
            new DoubleAnimation(0.0, 1.0, TimeSpan.FromMilliseconds(160))
            {
                EasingFunction = new QuadraticEase { EasingMode = EasingMode.EaseOut }
            });

        _autoHideTimer.Stop();
        if (!_isPointerInside)
        {
            _autoHideTimer.Start();
        }
    }

    public void HideToast()
    {
        if (_isClosed)
        {
            return;
        }

        if (!Dispatcher.CheckAccess())
        {
            Dispatcher.Invoke(HideToast);
            return;
        }

        if (_isClosed)
        {
            return;
        }

        _autoHideTimer.Stop();
        _isPointerInside = false;

        if (IsVisible)
        {
            Hide();
        }
    }

    public void ResetCooldown()
    {
        _lastShownKey = null;
        _lastShownUtc = DateTime.MinValue;
    }

    private void PositionBottomRight()
    {
        UpdateLayout();
        var work = SystemParameters.WorkArea;
        var actualHeight = ActualHeight > 0 ? ActualHeight : 104;
        Left = work.Right - Width - 16;
        Top = work.Bottom - actualHeight - 16;
    }

    private void ApplyTheme(bool isDark, NoteThemeColors primaryNoteTheme)
    {
        AccentStripe.Background = primaryNoteTheme.SwatchBrush;
        NoteColorDot.Fill = primaryNoteTheme.SwatchBrush;
        NoteColorDot.Stroke = FreezeBrush(isDark
            ? MediaColor.FromArgb(0x55, 0xFF, 0xFF, 0xFF)
            : MediaColor.FromArgb(0x33, 0x00, 0x00, 0x00));

        if (isDark)
        {
            var bg = FreezeBrush(MediaColor.FromRgb(0x25, 0x26, 0x2B));
            Background = bg;
            RootBorder.Background = bg;
            RootBorder.BorderBrush = FreezeBrush(MediaColor.FromRgb(0x3E, 0x41, 0x4B));

            var secondaryText = FreezeBrush(MediaColor.FromRgb(0xA1, 0xA7, 0xB3));
            ContextLinkIcon.Stroke = secondaryText;
            ContextSummaryText.Foreground = secondaryText;
            CloseButton.Foreground = secondaryText;
            PrimaryNoteTitleText.Foreground = FreezeBrush(MediaColor.FromRgb(0xF3, 0xF4, 0xF6));
            ExtraCountBadge.Background = FreezeBrush(MediaColor.FromRgb(0x1E, 0x3A, 0x5F));
            ExtraCountText.Foreground = FreezeBrush(MediaColor.FromRgb(0x93, 0xC5, 0xFD));

            Resources["ToastCloseHoverBrush"] = FreezeBrush(MediaColor.FromArgb(0x20, 0xFF, 0xFF, 0xFF));
            Resources["ToastClosePressedBrush"] = FreezeBrush(MediaColor.FromArgb(0x34, 0xFF, 0xFF, 0xFF));
            Resources["ToastPrimaryBg"] = FreezeBrush(MediaColor.FromRgb(0x4C, 0xC2, 0xFF));
            Resources["ToastPrimaryHoverBg"] = FreezeBrush(MediaColor.FromRgb(0x66, 0xCC, 0xFF));
            Resources["ToastPrimaryPressedBg"] = FreezeBrush(MediaColor.FromRgb(0x33, 0xB4, 0xF5));
            Resources["ToastPrimaryFg"] = FreezeBrush(MediaColor.FromRgb(0x0D, 0x1B, 0x2A));
            Resources["ToastSecondaryBg"] = FreezeBrush(MediaColor.FromRgb(0x32, 0x34, 0x3C));
            Resources["ToastSecondaryHoverBg"] = FreezeBrush(MediaColor.FromRgb(0x3D, 0x40, 0x4A));
            Resources["ToastSecondaryPressedBg"] = FreezeBrush(MediaColor.FromRgb(0x48, 0x4B, 0x56));
            Resources["ToastSecondaryBorder"] = FreezeBrush(MediaColor.FromRgb(0x46, 0x49, 0x54));
            Resources["ToastSecondaryFg"] = FreezeBrush(MediaColor.FromRgb(0xF3, 0xF4, 0xF6));
        }
        else
        {
            var bg = FreezeBrush(MediaColor.FromRgb(0xFB, 0xFB, 0xFB));
            Background = bg;
            RootBorder.Background = bg;
            RootBorder.BorderBrush = FreezeBrush(MediaColor.FromRgb(0xD8, 0xDC, 0xE3));

            var secondaryText = FreezeBrush(MediaColor.FromRgb(0x5F, 0x63, 0x68));
            ContextLinkIcon.Stroke = secondaryText;
            ContextSummaryText.Foreground = secondaryText;
            CloseButton.Foreground = secondaryText;
            PrimaryNoteTitleText.Foreground = FreezeBrush(MediaColor.FromRgb(0x1B, 0x1B, 0x1B));
            ExtraCountBadge.Background = FreezeBrush(MediaColor.FromRgb(0xE8, 0xF1, 0xFC));
            ExtraCountText.Foreground = FreezeBrush(MediaColor.FromRgb(0x00, 0x55, 0xA4));

            Resources["ToastCloseHoverBrush"] = FreezeBrush(MediaColor.FromArgb(0x14, 0x00, 0x00, 0x00));
            Resources["ToastClosePressedBrush"] = FreezeBrush(MediaColor.FromArgb(0x24, 0x00, 0x00, 0x00));
            Resources["ToastPrimaryBg"] = FreezeBrush(MediaColor.FromRgb(0x00, 0x67, 0xC0));
            Resources["ToastPrimaryHoverBg"] = FreezeBrush(MediaColor.FromRgb(0x19, 0x75, 0xC5));
            Resources["ToastPrimaryPressedBg"] = FreezeBrush(MediaColor.FromRgb(0x00, 0x52, 0x9B));
            Resources["ToastPrimaryFg"] = FreezeBrush(MediaColor.FromRgb(0xFF, 0xFF, 0xFF));
            Resources["ToastSecondaryBg"] = FreezeBrush(MediaColor.FromRgb(0xF0, 0xF2, 0xF5));
            Resources["ToastSecondaryHoverBg"] = FreezeBrush(MediaColor.FromRgb(0xE4, 0xE7, 0xEC));
            Resources["ToastSecondaryPressedBg"] = FreezeBrush(MediaColor.FromRgb(0xD8, 0xDC, 0xE3));
            Resources["ToastSecondaryBorder"] = FreezeBrush(MediaColor.FromRgb(0xD5, 0xD8, 0xDE));
            Resources["ToastSecondaryFg"] = FreezeBrush(MediaColor.FromRgb(0x1B, 0x1B, 0x1B));
        }
    }

    private static string FormatContextLabel(ActiveContext context)
    {
        if (!string.IsNullOrWhiteSpace(context.Domain))
        {
            return context.Domain.Trim();
        }

        if (!string.IsNullOrWhiteSpace(context.FilePath))
        {
            var fileName = System.IO.Path.GetFileName(context.FilePath.Trim());
            return string.IsNullOrWhiteSpace(fileName) ? context.FilePath.Trim() : fileName;
        }

        return context.ProcessName?.Trim() ?? string.Empty;
    }

    private static string BuildContextSpamKey(ActiveContext context, IReadOnlyList<StickyNote> matchedNotes)
    {
        var contextBucket = !string.IsNullOrWhiteSpace(context.Domain)
            ? $"dom:{context.Domain.Trim()}"
            : !string.IsNullOrWhiteSpace(context.FilePath)
                ? $"file:{context.FilePath.Trim()}"
                : $"app:{context.ProcessName.Trim()}";

        var noteIds = string.Join(",", matchedNotes.Select(n => n.Id).OrderBy(id => id, StringComparer.Ordinal));
        return $"{contextBucket}::{noteIds}";
    }

    private static SolidColorBrush FreezeBrush(MediaColor color)
    {
        var brush = new SolidColorBrush(color);
        brush.Freeze();
        return brush;
    }

    private void Window_MouseEnter(object sender, System.Windows.Input.MouseEventArgs e)
    {
        _isPointerInside = true;
        _autoHideTimer.Stop();
    }

    private void Window_MouseLeave(object sender, System.Windows.Input.MouseEventArgs e)
    {
        _isPointerInside = false;
        if (IsVisible)
        {
            _autoHideTimer.Stop();
            _autoHideTimer.Start();
        }
    }

    private void OpenNoteButton_Click(object sender, RoutedEventArgs e)
    {
        var note = _primaryNote;
        HideToast();
        if (note is not null)
        {
            OpenNoteRequested?.Invoke(this, note);
        }
    }

    private void OpenHubButton_Click(object sender, RoutedEventArgs e)
    {
        HideToast();
        OpenHubRequested?.Invoke(this, EventArgs.Empty);
    }

    private void CloseButton_Click(object sender, RoutedEventArgs e) => HideToast();
}
