using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using Microsoft.Win32;
using Windows.Win32;
using Windows.Win32.Foundation;
using Windows.Win32.Graphics.Dwm;
using Windows.Win32.UI.Controls;

namespace WinStickies.Interop.Windowing;

public enum WindowBackdropKind
{
    None = 0,
    Mica = 2,
    Acrylic = 3,
    TabbedMica = 4
}

public static class DwmHelper
{
    private const int DwmwaUseImmersiveDarkMode = 20;
    private const int DwmwaSystemBackdropType = 38;
    private const uint DwmColorDefault = 0xFFFFFFFF;
    private const uint DwmColorNone = 0xFFFFFFFE;
    private const string PersonalizeKeyPath = @"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize";

    public static unsafe void ApplyRoundedCorners(Window window, bool smallRadius = false) =>
        SetCornerPreference(window, rounded: true, smallRadius: smallRadius);

    public static unsafe void SetCornerPreference(Window window, bool rounded, bool smallRadius = false)
    {
        var handle = new WindowInteropHelper(window).Handle;
        if (handle == IntPtr.Zero)
        {
            return;
        }

        var preference = !rounded
            ? DWM_WINDOW_CORNER_PREFERENCE.DWMWCP_DONOTROUND
            : smallRadius
                ? DWM_WINDOW_CORNER_PREFERENCE.DWMWCP_ROUNDSMALL
                : DWM_WINDOW_CORNER_PREFERENCE.DWMWCP_ROUND;

        PInvoke.DwmSetWindowAttribute(
            new HWND(handle),
            DWMWINDOWATTRIBUTE.DWMWA_WINDOW_CORNER_PREFERENCE,
            &preference,
            (uint)sizeof(DWM_WINDOW_CORNER_PREFERENCE));
    }

    public static unsafe bool ApplySystemBackdrop(Window window, WindowBackdropKind backdrop)
    {
        if (!OperatingSystem.IsWindowsVersionAtLeast(10, 0, 22621))
        {
            return false;
        }

        var handle = new WindowInteropHelper(window).Handle;
        if (handle == IntPtr.Zero)
        {
            return false;
        }

        if (backdrop == WindowBackdropKind.None || !IsTransparencyEnabled())
        {
            int noneValue = 1; // DWMSBT_NONE
            PInvoke.DwmSetWindowAttribute(
                new HWND(handle),
                (DWMWINDOWATTRIBUTE)DwmwaSystemBackdropType,
                &noneValue,
                (uint)sizeof(int));
            return false;
        }

        int value = (int)backdrop;
        var hr = PInvoke.DwmSetWindowAttribute(
            new HWND(handle),
            (DWMWINDOWATTRIBUTE)DwmwaSystemBackdropType,
            &value,
            (uint)sizeof(int));

        return hr.Succeeded;
    }

    public static unsafe void ApplyImmersiveDarkMode(Window window, bool isDark)
    {
        var handle = new WindowInteropHelper(window).Handle;
        if (handle == IntPtr.Zero)
        {
            return;
        }

        int useDark = isDark ? 1 : 0;
        PInvoke.DwmSetWindowAttribute(
            new HWND(handle),
            (DWMWINDOWATTRIBUTE)DwmwaUseImmersiveDarkMode,
            &useDark,
            (uint)sizeof(int));
    }

    /// <summary>
    /// Sets the colour of the 1px frame Windows draws around the window. <c>null</c> restores the system default.
    /// </summary>
    public static void SetBorderColor(Window window, Color? color) =>
        SetBorderColor(
            new WindowInteropHelper(window).Handle,
            color is { } c ? (uint)(c.R | (c.G << 8) | (c.B << 16)) : DwmColorDefault);

    /// <summary>Removes the 1px frame Windows draws around the window (docked, edge-to-edge surfaces).</summary>
    public static void RemoveBorder(Window window) =>
        SetBorderColor(new WindowInteropHelper(window).Handle, DwmColorNone);

    private static unsafe void SetBorderColor(IntPtr handle, uint colorRef)
    {
        if (handle == IntPtr.Zero || !SupportsNativeFrame)
        {
            return;
        }

        PInvoke.DwmSetWindowAttribute(
            new HWND(handle),
            DWMWINDOWATTRIBUTE.DWMWA_BORDER_COLOR,
            &colorRef,
            sizeof(uint));
    }

    /// <summary>Windows 11 draws the rounded corners, shadow and 1px frame itself.</summary>
    public static bool SupportsNativeFrame => OperatingSystem.IsWindowsVersionAtLeast(10, 0, 22000);

    /// <summary>
    /// Gives a menu, drop-down or tooltip window the corners, shadow, frame and Acrylic of a Windows 11 flyout.
    /// Returns whether the Acrylic material is showing, so the caller knows if its content must be opaque.
    /// </summary>
    public static unsafe bool ApplyFlyoutFrame(IntPtr handle, bool isDark, bool smallRadius)
    {
        if (handle == IntPtr.Zero || !SupportsNativeFrame)
        {
            return false;
        }

        var hwnd = new HWND(handle);
        var corners = smallRadius
            ? DWM_WINDOW_CORNER_PREFERENCE.DWMWCP_ROUNDSMALL
            : DWM_WINDOW_CORNER_PREFERENCE.DWMWCP_ROUND;
        PInvoke.DwmSetWindowAttribute(
            hwnd,
            DWMWINDOWATTRIBUTE.DWMWA_WINDOW_CORNER_PREFERENCE,
            &corners,
            (uint)sizeof(DWM_WINDOW_CORNER_PREFERENCE));

        int useDark = isDark ? 1 : 0;
        PInvoke.DwmSetWindowAttribute(
            hwnd,
            (DWMWINDOWATTRIBUTE)DwmwaUseImmersiveDarkMode,
            &useDark,
            sizeof(int));

        if (!OperatingSystem.IsWindowsVersionAtLeast(10, 0, 22621) || !IsTransparencyEnabled())
        {
            return false;
        }

        var margins = new MARGINS { cxLeftWidth = -1, cxRightWidth = -1, cyTopHeight = -1, cyBottomHeight = -1 };
        if (PInvoke.DwmExtendFrameIntoClientArea(hwnd, in margins).Failed)
        {
            return false;
        }

        int material = (int)WindowBackdropKind.Acrylic;
        if (PInvoke.DwmSetWindowAttribute(
                hwnd,
                (DWMWINDOWATTRIBUTE)DwmwaSystemBackdropType,
                &material,
                sizeof(int)).Failed)
        {
            return false;
        }

        // Flyouts never take activation, and DWM paints the flat inactive fallback until told otherwise.
        PInvoke.SendMessage(hwnd, PInvoke.WM_NCACTIVATE, new WPARAM(1), new LPARAM(-1));
        return true;
    }

    public static bool IsWindowsDarkTheme()
    {
        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(PersonalizeKeyPath, writable: false);
            if (key?.GetValue("AppsUseLightTheme") is int appsUseLightTheme)
            {
                return appsUseLightTheme == 0;
            }
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine($"[DwmHelper] Failed to read AppsUseLightTheme: {ex.Message}");
        }

        return false;
    }

    public static bool IsTransparencyEnabled()
    {
        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(PersonalizeKeyPath, writable: false);
            if (key?.GetValue("EnableTransparency") is int enableTransparency)
            {
                return enableTransparency != 0;
            }
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine($"[DwmHelper] Failed to read EnableTransparency: {ex.Message}");
        }

        return true;
    }
}
