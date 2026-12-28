using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media.Animation;

namespace WinStickies.App.Controls;

/// <summary>Eases mouse wheel scrolling instead of jumping three lines at a time.</summary>
public static class SmoothScroll
{
    private const double DipsPerNotch = 96;
    private static readonly Duration NotchDuration = new(TimeSpan.FromMilliseconds(180));

    public static readonly DependencyProperty IsEnabledProperty = DependencyProperty.RegisterAttached(
        "IsEnabled",
        typeof(bool),
        typeof(SmoothScroll),
        new PropertyMetadata(false, OnIsEnabledChanged));

    private static readonly DependencyProperty TargetProperty = DependencyProperty.RegisterAttached(
        "Target",
        typeof(double),
        typeof(SmoothScroll),
        new PropertyMetadata(double.NaN));

    private static readonly DependencyProperty OffsetProperty = DependencyProperty.RegisterAttached(
        "Offset",
        typeof(double),
        typeof(SmoothScroll),
        new PropertyMetadata(0.0, static (d, e) =>
        {
            if (d is ScrollViewer viewer && !double.IsNaN((double)viewer.GetValue(TargetProperty)))
            {
                viewer.ScrollToVerticalOffset((double)e.NewValue);
            }
        }));

    public static bool GetIsEnabled(DependencyObject element) => (bool)element.GetValue(IsEnabledProperty);

    public static void SetIsEnabled(DependencyObject element, bool value) => element.SetValue(IsEnabledProperty, value);

    /// <summary>Drops a scroll in progress. Call before moving the viewport from code.</summary>
    public static void Stop(ScrollViewer viewer)
    {
        ArgumentNullException.ThrowIfNull(viewer);
        viewer.SetValue(TargetProperty, double.NaN);
        viewer.BeginAnimation(OffsetProperty, null);
    }

    private static void OnIsEnabledChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        if (d is not ScrollViewer viewer)
        {
            return;
        }

        viewer.PreviewMouseWheel -= OnPreviewMouseWheel;
        viewer.PreviewMouseDown -= OnPreviewMouseDown;
        if ((bool)e.NewValue)
        {
            viewer.PreviewMouseWheel += OnPreviewMouseWheel;
            viewer.PreviewMouseDown += OnPreviewMouseDown;
        }
    }

    private static void OnPreviewMouseDown(object sender, MouseButtonEventArgs e) => Stop((ScrollViewer)sender);

    private static void OnPreviewMouseWheel(object sender, MouseWheelEventArgs e)
    {
        var viewer = (ScrollViewer)sender;
        if (e.Handled || !SystemParameters.ClientAreaAnimation || viewer.ScrollableHeight <= 0)
        {
            return;
        }

        var pending = (double)viewer.GetValue(TargetProperty);
        var from = double.IsNaN(pending) ? viewer.VerticalOffset : pending;
        var target = Math.Clamp(
            from - (e.Delta / (double)Mouse.MouseWheelDeltaForOneLine * DipsPerNotch),
            0,
            viewer.ScrollableHeight);

        e.Handled = true;
        viewer.SetValue(TargetProperty, target);

        var animation = new DoubleAnimation(viewer.VerticalOffset, target, NotchDuration)
        {
            EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut }
        };
        animation.Completed += (_, _) =>
        {
            if ((double)viewer.GetValue(TargetProperty) == target)
            {
                Stop(viewer);
            }
        };
        viewer.BeginAnimation(OffsetProperty, animation, HandoffBehavior.SnapshotAndReplace);
    }
}
