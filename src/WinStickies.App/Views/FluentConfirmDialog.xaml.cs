using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using WinStickies.Interop.Windowing;
using MediaColor = System.Windows.Media.Color;
using WpfPoint = System.Windows.Point;

namespace WinStickies.App.Views;

/// <summary>
/// Shared helper that applies Windows 11 Light or Dark Fluent brush overrides
/// to any Window, Control, or ContextMenu <see cref="ResourceDictionary"/>.
/// </summary>
public static class FluentThemeResources
{
    public static void Apply(FrameworkElement target, bool isDark)
    {
        ArgumentNullException.ThrowIfNull(target);
        Apply(target.Resources, isDark);
    }

    public static void Apply(ResourceDictionary resources, bool isDark)
    {
        ArgumentNullException.ThrowIfNull(resources);

        if (isDark)
        {
            // ContextMenu & MenuItem
            Set(resources, "FluentMenuBgBrush", 0xFF, 0x2C, 0x2C, 0x2C);
            Set(resources, "FluentMenuBorderBrush", 0xFF, 0x3F, 0x3F, 0x3F);
            Set(resources, "FluentMenuItemHoverBrush", 0x16, 0xFF, 0xFF, 0xFF);
            Set(resources, "FluentMenuItemPressedBrush", 0x22, 0xFF, 0xFF, 0xFF);
            Set(resources, "FluentMenuTextBrush", 0xFF, 0xF5, 0xF5, 0xF5);
            Set(resources, "FluentMenuSubtleTextBrush", 0xFF, 0xB4, 0xB4, 0xB4);
            Set(resources, "FluentMenuSeparatorBrush", 0x1F, 0xFF, 0xFF, 0xFF);
            Set(resources, "FluentMenuDangerBrush", 0xFF, 0xFF, 0x99, 0xA4);
            Set(resources, "FluentMenuDangerHoverBrush", 0x24, 0xFF, 0x99, 0xA4);

            // Controls & ComboBox
            Set(resources, "FluentControlBgBrush", 0xFF, 0x32, 0x32, 0x32);
            Set(resources, "FluentControlHoverBgBrush", 0xFF, 0x3A, 0x3A, 0x3A);
            Set(resources, "FluentControlPressedBgBrush", 0xFF, 0x2A, 0x2A, 0x2A);
            Set(resources, "FluentControlBorderBrush", 0xFF, 0x48, 0x48, 0x48);
            Set(resources, "FluentControlHoverBorderBrush", 0xFF, 0x5C, 0x5C, 0x5C);
            Set(resources, "FluentControlTextBrush", 0xFF, 0xF5, 0xF5, 0xF5);
            Set(resources, "FluentControlSubtleTextBrush", 0xFF, 0xC4, 0xC4, 0xC4);
            Set(resources, "FluentComboSelectedBgBrush", 0x28, 0x60, 0xCD, 0xFF);

            // Buttons
            Set(resources, "FluentPrimaryBgBrush", 0xFF, 0x60, 0xCD, 0xFF);
            Set(resources, "FluentPrimaryHoverBgBrush", 0xFF, 0x74, 0xD4, 0xFF);
            Set(resources, "FluentPrimaryPressedBgBrush", 0xFF, 0x4C, 0xC2, 0xFF);
            Set(resources, "FluentPrimaryTextBrush", 0xFF, 0x00, 0x00, 0x00);

            Set(resources, "FluentDangerBgBrush", 0xFF, 0xD9, 0x38, 0x29);
            Set(resources, "FluentDangerHoverBgBrush", 0xFF, 0xE3, 0x4B, 0x3D);
            Set(resources, "FluentDangerPressedBgBrush", 0xFF, 0xC2, 0x2D, 0x20);
            Set(resources, "FluentDangerTextBrush", 0xFF, 0xFF, 0xFF, 0xFF);

            Set(resources, "FluentSecondaryBgBrush", 0xFF, 0x34, 0x34, 0x34);
            Set(resources, "FluentSecondaryHoverBgBrush", 0xFF, 0x3E, 0x3E, 0x3E);
            Set(resources, "FluentSecondaryPressedBgBrush", 0xFF, 0x2C, 0x2C, 0x2C);
            Set(resources, "FluentSecondaryBorderBrush", 0xFF, 0x4A, 0x4A, 0x4A);
            Set(resources, "FluentSecondaryTextBrush", 0xFF, 0xF5, 0xF5, 0xF5);

            // ScrollBar
            Set(resources, "FluentScrollThumbBrush", 0x48, 0xFF, 0xFF, 0xFF);
            Set(resources, "FluentScrollThumbHoverBrush", 0x70, 0xFF, 0xFF, 0xFF);
            Set(resources, "FluentScrollThumbDragBrush", 0x90, 0xFF, 0xFF, 0xFF);

            // ToggleSwitch
            Set(resources, "FluentToggleOffBgBrush", 0x19, 0x00, 0x00, 0x00);
            Set(resources, "FluentToggleOffHoverBgBrush", 0x0B, 0xFF, 0xFF, 0xFF);
            Set(resources, "FluentToggleOffStrokeBrush", 0xFF, 0x9E, 0x9E, 0x9E);
            Set(resources, "FluentToggleOffKnobBrush", 0xFF, 0xCF, 0xCF, 0xCF);

            // Title bar
            Set(resources, "CaptionForegroundBrush", 0xFF, 0xFF, 0xFF, 0xFF);
            Set(resources, "TitleBarHoverBrush", 0x18, 0xFF, 0xFF, 0xFF);
            Set(resources, "TitleBarPressedBrush", 0x10, 0xFF, 0xFF, 0xFF);
        }
        else
        {
            // ContextMenu & MenuItem
            Set(resources, "FluentMenuBgBrush", 0xFF, 0xFF, 0xFF, 0xFF);
            Set(resources, "FluentMenuBorderBrush", 0xFF, 0xE0, 0xE0, 0xE0);
            Set(resources, "FluentMenuItemHoverBrush", 0x0E, 0x00, 0x00, 0x00);
            Set(resources, "FluentMenuItemPressedBrush", 0x18, 0x00, 0x00, 0x00);
            Set(resources, "FluentMenuTextBrush", 0xFF, 0x1B, 0x1B, 0x1B);
            Set(resources, "FluentMenuSubtleTextBrush", 0xFF, 0x5F, 0x63, 0x68);
            Set(resources, "FluentMenuSeparatorBrush", 0x16, 0x00, 0x00, 0x00);
            Set(resources, "FluentMenuDangerBrush", 0xFF, 0xC4, 0x2B, 0x1C);
            Set(resources, "FluentMenuDangerHoverBrush", 0x14, 0xC4, 0x2B, 0x1C);

            // Controls & ComboBox
            Set(resources, "FluentControlBgBrush", 0xFF, 0xFF, 0xFF, 0xFF);
            Set(resources, "FluentControlHoverBgBrush", 0xFF, 0xF9, 0xF9, 0xFA);
            Set(resources, "FluentControlPressedBgBrush", 0xFF, 0xF0, 0xF1, 0xF4);
            Set(resources, "FluentControlBorderBrush", 0xFF, 0xD1, 0xD5, 0xDB);
            Set(resources, "FluentControlHoverBorderBrush", 0xFF, 0xB6, 0xBD, 0xC8);
            Set(resources, "FluentControlTextBrush", 0xFF, 0x1B, 0x1B, 0x1B);
            Set(resources, "FluentControlSubtleTextBrush", 0xFF, 0x5F, 0x63, 0x68);
            Set(resources, "FluentComboSelectedBgBrush", 0x1A, 0x00, 0x67, 0xC0);

            // Buttons
            Set(resources, "FluentPrimaryBgBrush", 0xFF, 0x00, 0x67, 0xC0);
            Set(resources, "FluentPrimaryHoverBgBrush", 0xFF, 0x19, 0x75, 0xC5);
            Set(resources, "FluentPrimaryPressedBgBrush", 0xFF, 0x00, 0x52, 0x9B);
            Set(resources, "FluentPrimaryTextBrush", 0xFF, 0xFF, 0xFF, 0xFF);

            Set(resources, "FluentDangerBgBrush", 0xFF, 0xC4, 0x2B, 0x1C);
            Set(resources, "FluentDangerHoverBgBrush", 0xFF, 0xB0, 0x25, 0x18);
            Set(resources, "FluentDangerPressedBgBrush", 0xFF, 0x96, 0x1F, 0x14);
            Set(resources, "FluentDangerTextBrush", 0xFF, 0xFF, 0xFF, 0xFF);

            Set(resources, "FluentSecondaryBgBrush", 0xFF, 0xFF, 0xFF, 0xFF);
            Set(resources, "FluentSecondaryHoverBgBrush", 0xFF, 0xF5, 0xF6, 0xF8);
            Set(resources, "FluentSecondaryPressedBgBrush", 0xFF, 0xEA, 0xEC, 0xEF);
            Set(resources, "FluentSecondaryBorderBrush", 0xFF, 0xD1, 0xD5, 0xDB);
            Set(resources, "FluentSecondaryTextBrush", 0xFF, 0x1B, 0x1B, 0x1B);

            // ScrollBar
            Set(resources, "FluentScrollThumbBrush", 0x38, 0x00, 0x00, 0x00);
            Set(resources, "FluentScrollThumbHoverBrush", 0x60, 0x00, 0x00, 0x00);
            Set(resources, "FluentScrollThumbDragBrush", 0x80, 0x00, 0x00, 0x00);

            // ToggleSwitch
            Set(resources, "FluentToggleOffBgBrush", 0x06, 0x00, 0x00, 0x00);
            Set(resources, "FluentToggleOffHoverBgBrush", 0x0F, 0x00, 0x00, 0x00);
            Set(resources, "FluentToggleOffStrokeBrush", 0xFF, 0x8A, 0x8A, 0x8A);
            Set(resources, "FluentToggleOffKnobBrush", 0xFF, 0x5D, 0x5D, 0x5D);

            // Title bar
            Set(resources, "CaptionForegroundBrush", 0xFF, 0x1B, 0x1B, 0x1B);
            Set(resources, "TitleBarHoverBrush", 0x12, 0x00, 0x00, 0x00);
            Set(resources, "TitleBarPressedBrush", 0x0A, 0x00, 0x00, 0x00);
        }
    }

    private static void Set(ResourceDictionary resources, string key, byte a, byte r, byte g, byte b)
    {
        var brush = new SolidColorBrush(MediaColor.FromArgb(a, r, g, b));
        brush.Freeze();
        resources[key] = brush;
    }
}

/// <summary>
/// In-window Windows 11 Fluent confirmation overlay centered directly over the owner window.
/// Covers WebView2 airspace cleanly via a top-level owned transparent window.
/// </summary>
public partial class FluentConfirmDialog : Window
{
    private const double MinOverlayWidth = 260;
    private const double MinOverlayHeight = 180;

    private readonly Window? _ownerWindow;
    private readonly bool _defaultToCancel;

    public FluentConfirmDialog(
        Window? owner,
        string title,
        string message,
        string confirmText = "Delete",
        string cancelText = "Cancel",
        bool isDanger = true,
        bool isDark = false)
    {
        InitializeComponent();

        _ownerWindow = owner;
        TitleText.Text = title;
        MessageText.Text = message;
        ConfirmButton.Content = confirmText;

        var hasCancelButton = !string.IsNullOrWhiteSpace(cancelText);
        if (!hasCancelButton)
        {
            CancelButton.Visibility = Visibility.Collapsed;
            ButtonsGrid.Columns = 1;
            ConfirmButton.Margin = new Thickness(0);
        }
        else
        {
            CancelButton.Content = cancelText;
        }

        ConfirmButton.Style = (Style)FindResource(isDanger ? "FluentDangerButtonStyle" : "FluentPrimaryButtonStyle");

        _defaultToCancel = isDanger && hasCancelButton;
        ConfirmButton.IsDefault = !_defaultToCancel;
        CancelButton.IsDefault = _defaultToCancel;

        if (owner is HubWindow { IsDocked: true } || !DwmHelper.SupportsNativeFrame)
        {
            ScrimBorder.CornerRadius = new CornerRadius(0);
        }

        ApplyTheme(isDark);
        PositionOverOwner(_ownerWindow, useSelfDpiTransform: false);

        SourceInitialized += (_, _) => PositionOverOwner(_ownerWindow, useSelfDpiTransform: true);
    }

    public static bool Show(
        Window? owner,
        string title,
        string message,
        string confirmText = "Delete",
        string cancelText = "Cancel",
        bool isDanger = true,
        bool isDark = false)
    {
        var dialog = new FluentConfirmDialog(owner, title, message, confirmText, cancelText, isDanger, isDark);
        return dialog.ShowDialog() == true;
    }

    private void ApplyTheme(bool isDark)
    {
        FluentThemeResources.Apply(Resources, isDark);

        if (isDark)
        {
            CardBorder.Background = FreezeBrush(0xFF, 0x2B, 0x2B, 0x2B);
            CardBorder.BorderBrush = FreezeBrush(0xFF, 0x3F, 0x3F, 0x3F);
            TitleText.Foreground = FreezeBrush(0xFF, 0xFF, 0xFF, 0xFF);
            MessageText.Foreground = FreezeBrush(0xFF, 0xD0, 0xD0, 0xD0);
            FooterBorder.Background = FreezeBrush(0xFF, 0x20, 0x20, 0x20);
            FooterBorder.BorderBrush = FreezeBrush(0xFF, 0x36, 0x36, 0x36);
        }
        else
        {
            CardBorder.Background = FreezeBrush(0xFF, 0xFF, 0xFF, 0xFF);
            CardBorder.BorderBrush = FreezeBrush(0x24, 0x00, 0x00, 0x00);
            TitleText.Foreground = FreezeBrush(0xFF, 0x1B, 0x1B, 0x1B);
            MessageText.Foreground = FreezeBrush(0xFF, 0x4A, 0x4A, 0x4A);
            FooterBorder.Background = FreezeBrush(0xFF, 0xF3, 0xF3, 0xF3);
            FooterBorder.BorderBrush = FreezeBrush(0xFF, 0xE5, 0xE5, 0xE5);
        }
    }

    private void PositionOverOwner(Window? owner, bool useSelfDpiTransform)
    {
        if (owner is { IsLoaded: true, IsVisible: true })
        {
            if (Owner is null)
            {
                Owner = owner;
            }

            Topmost = owner.Topmost;

            var ownerWidthDip = owner.ActualWidth > 0 ? owner.ActualWidth : owner.Width;
            var ownerHeightDip = owner.ActualHeight > 0 ? owner.ActualHeight : owner.Height;

            if (double.IsNaN(ownerWidthDip) || ownerWidthDip <= 0)
            {
                ownerWidthDip = MinOverlayWidth;
            }

            if (double.IsNaN(ownerHeightDip) || ownerHeightDip <= 0)
            {
                ownerHeightDip = MinOverlayHeight;
            }

            var ownerLeft = owner.Left;
            var ownerTop = owner.Top;
            var ownerWidth = ownerWidthDip;
            var ownerHeight = ownerHeightDip;

            var ownerSource = PresentationSource.FromVisual(owner);
            var targetSource = useSelfDpiTransform
                ? PresentationSource.FromVisual(this) ?? ownerSource
                : ownerSource;

            if (ownerSource?.CompositionTarget is not null && targetSource?.CompositionTarget is not null)
            {
                try
                {
                    var screenTopLeft = owner.PointToScreen(new WpfPoint(0, 0));
                    var screenBottomRight = owner.PointToScreen(new WpfPoint(ownerWidthDip, ownerHeightDip));
                    var fromDevice = targetSource.CompositionTarget.TransformFromDevice;
                    var dipTopLeft = fromDevice.Transform(screenTopLeft);
                    var dipBottomRight = fromDevice.Transform(screenBottomRight);

                    ownerLeft = dipTopLeft.X;
                    ownerTop = dipTopLeft.Y;
                    ownerWidth = Math.Max(1.0, dipBottomRight.X - dipTopLeft.X);
                    ownerHeight = Math.Max(1.0, dipBottomRight.Y - dipTopLeft.Y);
                }
                catch (InvalidOperationException)
                {
                    // Fallback to owner DIP coordinates if visual is not connected
                }
            }

            var targetWidth = Math.Max(ownerWidth, MinOverlayWidth);
            var targetHeight = Math.Max(ownerHeight, MinOverlayHeight);
            var targetLeft = ownerLeft + (ownerWidth - targetWidth) / 2.0;
            var targetTop = ownerTop + (ownerHeight - targetHeight) / 2.0;

            // Clamp only if we had to expand beyond a tiny/collapsed owner window
            if (targetWidth > ownerWidth || targetHeight > ownerHeight)
            {
                HideScrim();
                var reference = useSelfDpiTransform ? this : owner;
                var clamped = MonitorBoundsHelper.EnsureVisibleOnMonitor(reference, targetLeft, targetTop, targetWidth, targetHeight);
                targetLeft = clamped.Left;
                targetTop = clamped.Top;
            }

            Left = targetLeft;
            Top = targetTop;
            Width = targetWidth;
            Height = targetHeight;
            return;
        }

        // Defensive fallback if no visible owner was provided
        var workArea = SystemParameters.WorkArea;
        Width = 340;
        Height = 220;
        Left = workArea.Left + (workArea.Width - Width) / 2.0;
        Top = workArea.Top + (workArea.Height - Height) / 2.0;
    }

    private void Window_Loaded(object sender, RoutedEventArgs e)
    {
        PositionOverOwner(_ownerWindow, useSelfDpiTransform: true);

        // Ensure card isn't clipped vertically if the owner window is very short (e.g. collapsed shade)
        CardBorder.Measure(new System.Windows.Size(Math.Max(Width - 32, 248), double.PositiveInfinity));
        var neededHeight = CardBorder.DesiredSize.Height + 32;
        if (neededHeight > Height)
        {
            HideScrim();
            var delta = neededHeight - Height;
            Height = neededHeight;
            var adjustedTop = Top - delta / 2.0;
            var clamped = MonitorBoundsHelper.EnsureVisibleOnMonitor(this, Left, adjustedTop, Width, Height);
            Left = clamped.Left;
            Top = clamped.Top;
        }

        // Subtle 110ms fade-in animation (clear animation on completion so Opacity=1 preserves ClearType)
        var fadeIn = new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(110))
        {
            EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut }
        };
        fadeIn.Completed += (_, _) =>
        {
            RootGrid.Opacity = 1;
            RootGrid.BeginAnimation(OpacityProperty, null);
        };
        RootGrid.BeginAnimation(OpacityProperty, fadeIn);

        Activate();
        if (_defaultToCancel)
        {
            CancelButton.Focus();
        }
        else
        {
            ConfirmButton.Focus();
        }
    }

    private void Window_PreviewKeyDown(object sender, System.Windows.Input.KeyEventArgs e)
    {
        if (e.Key == Key.Escape)
        {
            e.Handled = true;
            CloseWithResult(false);
        }
    }

    /// <summary>For owners smaller than the card, where the scrim would darken the desktop around them.</summary>
    private void HideScrim() => ScrimBorder.Background = System.Windows.Media.Brushes.Transparent;

    private void ScrimBorder_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (ReferenceEquals(e.OriginalSource, ScrimBorder))
        {
            e.Handled = true;
            CloseWithResult(false);
        }
    }

    private void CardBorder_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        // Prevent clicks inside the card from dismissing the scrim
        e.Handled = true;
    }

    private void ConfirmButton_Click(object sender, RoutedEventArgs e) =>
        CloseWithResult(true);

    private void CancelButton_Click(object sender, RoutedEventArgs e) =>
        CloseWithResult(false);

    private void CloseWithResult(bool result)
    {
        try
        {
            DialogResult = result;
        }
        catch (InvalidOperationException)
        {
            Close();
        }
    }

    private static SolidColorBrush FreezeBrush(byte a, byte r, byte g, byte b)
    {
        var brush = new SolidColorBrush(MediaColor.FromArgb(a, r, g, b));
        brush.Freeze();
        return brush;
    }
}
