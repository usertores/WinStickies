using System.Windows;
using System.Windows.Interop;
using Windows.Win32;
using Windows.Win32.Foundation;
using Windows.Win32.UI.Shell;
using Windows.Win32.UI.WindowsAndMessaging;

namespace WinStickies.Interop.Windowing;

/// <summary>
/// Applies true Win32 layered-window alpha translucency for WPF windows using
/// AllowsTransparency="False" (required by WebView2), clearing WS_EX_LAYERED when opaque.
/// </summary>
public static class WindowOpacityHelper
{
    /// <summary>The single translucency level, as in macOS Stickies: what is behind shows, the text stays readable.</summary>
    public const double TranslucentOpacity = 0.8;

    private const uint LayeredFlag = (uint)WINDOW_EX_STYLE.WS_EX_LAYERED;
    private const nuint SubclassId = 1;

    // Held for the life of the process: Windows keeps calling it after the managed reference would be collected.
    private static readonly SUBCLASSPROC KeepLayered = KeepLayeredProc;

    public static void Apply(Window window, double opacity)
    {
        ArgumentNullException.ThrowIfNull(window);

        var handle = new WindowInteropHelper(window).Handle;
        if (handle == IntPtr.Zero)
        {
            return;
        }

        var hwnd = new HWND(handle);
        var exStyle = unchecked((uint)PInvoke.GetWindowLong(hwnd, WINDOW_LONG_PTR_INDEX.GWL_EXSTYLE));

        if (opacity >= 1.0)
        {
            PInvoke.RemoveWindowSubclass(hwnd, KeepLayered, SubclassId);
            if ((exStyle & LayeredFlag) != 0)
            {
                PInvoke.SetWindowLong(hwnd, WINDOW_LONG_PTR_INDEX.GWL_EXSTYLE, unchecked((int)(exStyle & ~LayeredFlag)));
            }

            return;
        }

        PInvoke.SetWindowSubclass(hwnd, KeepLayered, SubclassId, 0);
        PInvoke.SetWindowLong(hwnd, WINDOW_LONG_PTR_INDEX.GWL_EXSTYLE, unchecked((int)(exStyle | LayeredFlag)));
        PInvoke.SetLayeredWindowAttributes(
            hwnd,
            new COLORREF(0),
            (byte)Math.Round(opacity * 255.0),
            LAYERED_WINDOW_ATTRIBUTES_FLAGS.LWA_ALPHA);
    }

    /// <summary>
    /// WPF strips WS_EX_LAYERED from every style change of a window without AllowsTransparency, after
    /// its own hooks have run, which silently left notes opaque. The flag is put back once WPF is done.
    /// </summary>
    private static unsafe LRESULT KeepLayeredProc(HWND hwnd, uint msg, WPARAM wParam, LPARAM lParam, nuint id, nuint data)
    {
        var result = PInvoke.DefSubclassProc(hwnd, msg, wParam, lParam);

        if (msg == PInvoke.WM_STYLECHANGING && (int)wParam.Value == (int)WINDOW_LONG_PTR_INDEX.GWL_EXSTYLE)
        {
            ((STYLESTRUCT*)lParam.Value)->styleNew |= LayeredFlag;
        }
        else if (msg == PInvoke.WM_NCDESTROY)
        {
            PInvoke.RemoveWindowSubclass(hwnd, KeepLayered, SubclassId);
        }

        return result;
    }
}
