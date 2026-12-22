using System.Windows;

namespace WinStickies.App.Views;

/// <summary>
/// Attached state for formatting toggle buttons so XAML ControlTemplate triggers can
/// render an unmistakable active state that is never masked by IsMouseOver hover triggers.
/// </summary>
public static class FormatButtonState
{
    public static readonly DependencyProperty IsActiveProperty = DependencyProperty.RegisterAttached(
        "IsActive",
        typeof(bool),
        typeof(FormatButtonState),
        new FrameworkPropertyMetadata(false));

    public static bool GetIsActive(DependencyObject element) =>
        (bool)element.GetValue(IsActiveProperty);

    public static void SetIsActive(DependencyObject element, bool value) =>
        element.SetValue(IsActiveProperty, value);
}
