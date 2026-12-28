using System.Windows;
using System.Windows.Controls.Primitives;

namespace WinStickies.App.Controls;

/// <summary>
/// WPF hosts context menus and tooltips in layered windows, and Windows gives those no corners, shadow or Acrylic.
/// This moves them to regular popup windows, which <see cref="FlyoutSurface"/> then frames natively.
/// </summary>
public static class NativeFlyout
{
    /// <summary>
    /// Set by the shared Popup style. It also reaches the popups WPF creates for context menus and tooltips,
    /// after the framework made them transparent and before they create their window.
    /// </summary>
    public static readonly DependencyProperty UsesRegularWindowProperty = DependencyProperty.RegisterAttached(
        "UsesRegularWindow",
        typeof(bool),
        typeof(NativeFlyout),
        new PropertyMetadata(false, static (d, e) =>
        {
            if (d is Popup popup && (bool)e.NewValue)
            {
                popup.AllowsTransparency = false;
            }
        }));

    /// <summary>Keeps the icon column in every row, for menus where only some rows have an icon or a check mark.</summary>
    public static readonly DependencyProperty HasIconColumnProperty = DependencyProperty.RegisterAttached(
        "HasIconColumn",
        typeof(bool),
        typeof(NativeFlyout),
        new FrameworkPropertyMetadata(false, FrameworkPropertyMetadataOptions.Inherits));

    public static bool GetUsesRegularWindow(DependencyObject element) =>
        (bool)element.GetValue(UsesRegularWindowProperty);

    public static void SetUsesRegularWindow(DependencyObject element, bool value) =>
        element.SetValue(UsesRegularWindowProperty, value);

    public static bool GetHasIconColumn(DependencyObject element) => (bool)element.GetValue(HasIconColumnProperty);

    public static void SetHasIconColumn(DependencyObject element, bool value) =>
        element.SetValue(HasIconColumnProperty, value);
}
