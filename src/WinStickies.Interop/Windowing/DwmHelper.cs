using System.Windows;
using System.Windows.Interop;
using Microsoft.Win32;
using Windows.Win32;
using Windows.Win32.Foundation;
using Windows.Win32.Graphics.Dwm;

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
