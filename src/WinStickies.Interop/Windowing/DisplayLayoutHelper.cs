using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using Windows.Win32;
using Windows.Win32.Foundation;
using Windows.Win32.Graphics.Gdi;
using Windows.Win32.UI.HiDpi;
using Windows.Win32.UI.WindowsAndMessaging;
using WinStickies.Core.Models;

namespace WinStickies.Interop.Windowing;

/// <summary>
/// Lists the connected displays and reads or sets a window position in physical pixels.
/// </summary>
public static class DisplayLayoutHelper
{
    public static unsafe IReadOnlyList<DisplayArea> GetDisplays()
    {
        var monitors = new List<HMONITOR>();
        PInvoke.EnumDisplayMonitors(default, (RECT?)null, (monitor, _, _, _) =>
        {
            monitors.Add(monitor);
            return true;
        }, default);

        var displays = new List<DisplayArea>(monitors.Count);
        foreach (var monitor in monitors)
        {
            var info = new MONITORINFOEXW();
            info.monitorInfo.cbSize = (uint)sizeof(MONITORINFOEXW);
            if (!PInvoke.GetMonitorInfo(monitor, (MONITORINFO*)&info))
            {
                continue;
            }

            var dpi = PInvoke.GetDpiForMonitor(monitor, MONITOR_DPI_TYPE.MDT_EFFECTIVE_DPI, out var dpiX, out _).Succeeded
                ? (int)dpiX
                : 96;
            var bounds = info.monitorInfo.rcMonitor;
            displays.Add(new DisplayArea(
                GetMonitorModel(info.szDevice.ToString()),
                bounds.left,
                bounds.top,
                bounds.right,
                bounds.bottom,
                dpi));
        }

        return displays;
    }

    public static bool TryGetPosition(Window window, out int x, out int y)
    {
        var hwnd = new WindowInteropHelper(window).Handle;
        if (hwnd != IntPtr.Zero && PInvoke.GetWindowRect(new HWND(hwnd), out var rect))
        {
            x = rect.left;
            y = rect.top;
            return true;
        }

        x = 0;
        y = 0;
        return false;
    }

    /// <summary>
    /// Moves the window without raising WM_WINDOWPOSCHANGING, so magnetic snapping cannot pull it elsewhere.
    /// </summary>
    public static void MoveTo(Window window, int x, int y)
    {
        var hwnd = new WindowInteropHelper(window).Handle;
        if (hwnd == IntPtr.Zero)
        {
            return;
        }

        PInvoke.SetWindowPos(
            new HWND(hwnd),
            default,
            x,
            y,
            0,
            0,
            SET_WINDOW_POS_FLAGS.SWP_NOSIZE |
            SET_WINDOW_POS_FLAGS.SWP_NOZORDER |
            SET_WINDOW_POS_FLAGS.SWP_NOACTIVATE |
            SET_WINDOW_POS_FLAGS.SWP_NOOWNERZORDER |
            SET_WINDOW_POS_FLAGS.SWP_NOSENDCHANGING);
    }

    public static bool IsOnAnyDisplay(Window window)
    {
        var hwnd = new WindowInteropHelper(window).Handle;
        return hwnd != IntPtr.Zero &&
               !PInvoke.MonitorFromWindow(new HWND(hwnd), MONITOR_FROM_FLAGS.MONITOR_DEFAULTTONULL).IsNull;
    }

    /// <summary>
    /// The model code (such as DEL40F3) from an ID like <c>MONITOR\DEL40F3\{class}\0001</c>. The rest of the ID
    /// changes with the port or dock, and would make the same monitor look like a new one.
    /// </summary>
    private static unsafe string GetMonitorModel(string deviceName)
    {
        var device = new DISPLAY_DEVICEW { cb = (uint)sizeof(DISPLAY_DEVICEW) };
        if (!PInvoke.EnumDisplayDevices(deviceName, 0, ref device, 0))
        {
            return string.Empty;
        }

        var parts = device.DeviceID.ToString().Split('\\');
        return parts.Length > 1 ? parts[1] : string.Empty;
    }
}
