using System.Windows;

namespace WinStickies.Interop.Windowing;

/// <summary>
/// Implements macOS Stickies "Window Shade": double-click the title bar to roll up
/// the note to a compact strip while preserving its expanded height.
/// </summary>
public static class WindowShadeHelper
{
    public const double CollapsedHeightDip = 32;
    public const double DefaultMinExpandedHeightDip = 120;

    public static void ApplyState(Window window, bool collapsed, ref double expandedHeight)
    {
        if (collapsed)
        {
            if (window.Height > CollapsedHeightDip + 8)
            {
                expandedHeight = window.Height;
            }

            window.MinHeight = CollapsedHeightDip;
            window.Height = CollapsedHeightDip;
        }
        else
        {
            window.MinHeight = DefaultMinExpandedHeightDip;
            window.Height = Math.Max(expandedHeight, DefaultMinExpandedHeightDip);
        }
    }
}
