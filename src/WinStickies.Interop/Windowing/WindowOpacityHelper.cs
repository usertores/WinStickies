using System.Windows;
using System.Windows.Interop;
using Windows.Win32;
using Windows.Win32.Foundation;
using Windows.Win32.UI.WindowsAndMessaging;

namespace WinStickies.Interop.Windowing;

/// <summary>
/// Applies true Win32 layered-window alpha translucency for WPF windows using
/// AllowsTransparency="False" (required by WebView2), clearing WS_EX_LAYERED when opaque.
/// </summary>
public static class WindowOpacityHelper
{
    public const double MinOpacity = 0.35;

    public static void ApplyOpacity(Window window, double opacity)
    {
        ArgumentNullException.ThrowIfNull(window);

        var handle = new WindowInteropHelper(window).Handle;
        if (handle == IntPtr.Zero)
        {
            return;
        }

        var sanitized = double.IsFinite(opacity) ? opacity : 1.0;
        var clamped = Math.Clamp(sanitized, MinOpacity, 1.0);
        var alpha = (byte)Math.Round(clamped * 255.0);

        var hwnd = new HWND(handle);
        var exStyle = unchecked((uint)PInvoke.GetWindowLong(hwnd, WINDOW_LONG_PTR_INDEX.GWL_EXSTYLE));
        const uint layeredFlag = (uint)WINDOW_EX_STYLE.WS_EX_LAYERED;

        if (alpha >= 255)
        {
            if ((exStyle & layeredFlag) != 0)
            {
                PInvoke.SetWindowLong(
                    hwnd,
                    WINDOW_LONG_PTR_INDEX.GWL_EXSTYLE,
                    unchecked((int)(exStyle & ~layeredFlag)));
            }

            return;
        }

        if ((exStyle & layeredFlag) == 0)
        {
            PInvoke.SetWindowLong(
                hwnd,
                WINDOW_LONG_PTR_INDEX.GWL_EXSTYLE,
                unchecked((int)(exStyle | layeredFlag)));
        }

        PInvoke.SetLayeredWindowAttributes(
            hwnd,
            new COLORREF(0),
            alpha,
            LAYERED_WINDOW_ATTRIBUTES_FLAGS.LWA_ALPHA);
    }
}
