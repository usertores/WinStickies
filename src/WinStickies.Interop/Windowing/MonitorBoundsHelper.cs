using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Media;
using Windows.Win32;
using Windows.Win32.Foundation;
using Windows.Win32.Graphics.Gdi;

namespace WinStickies.Interop.Windowing;

/// <summary>
/// Clamps saved or candidate window rectangles to the nearest active monitor's work area
/// so windows never open off-screen after monitor disconnects or DPI/resolution changes.
/// </summary>
public static class MonitorBoundsHelper
{
    private const double DefaultWidthDip = 320.0;
    private const double DefaultHeightDip = 260.0;

    public static Rect EnsureVisibleOnMonitor(
        Window referenceWindow,
        double xDip,
        double yDip,
        double widthDip,
        double heightDip)
    {
        var safeWidth = double.IsFinite(widthDip) && widthDip > 0 ? widthDip : DefaultWidthDip;
        var safeHeight = double.IsFinite(heightDip) && heightDip > 0 ? heightDip : DefaultHeightDip;
        var safeX = double.IsFinite(xDip) ? xDip : 0.0;
        var safeY = double.IsFinite(yDip) ? yDip : 0.0;

        var scaleX = 1.0;
        var scaleY = 1.0;
        if (referenceWindow is not null)
        {
            var dpi = VisualTreeHelper.GetDpi(referenceWindow);
            if (dpi.DpiScaleX > 0)
            {
                scaleX = dpi.DpiScaleX;
            }

            if (dpi.DpiScaleY > 0)
            {
                scaleY = dpi.DpiScaleY;
            }
        }

        var candidatePx = new RECT
        {
            left = (int)Math.Round(safeX * scaleX),
            top = (int)Math.Round(safeY * scaleY),
            right = (int)Math.Round((safeX + safeWidth) * scaleX),
            bottom = (int)Math.Round((safeY + safeHeight) * scaleY)
        };

        Rect workDip;
        HMONITOR monitor;
        unsafe
        {
            monitor = PInvoke.MonitorFromRect(&candidatePx, MONITOR_FROM_FLAGS.MONITOR_DEFAULTTONEAREST);
        }

        var monitorInfo = new MONITORINFO { cbSize = (uint)Marshal.SizeOf<MONITORINFO>() };
        if (PInvoke.GetMonitorInfo(monitor, ref monitorInfo))
        {
            var workLeft = monitorInfo.rcWork.left / scaleX;
            var workTop = monitorInfo.rcWork.top / scaleY;
            var workWidth = Math.Max(1.0, (monitorInfo.rcWork.right - monitorInfo.rcWork.left) / scaleX);
            var workHeight = Math.Max(1.0, (monitorInfo.rcWork.bottom - monitorInfo.rcWork.top) / scaleY);
            workDip = new Rect(workLeft, workTop, workWidth, workHeight);
        }
        else
        {
            workDip = SystemParameters.WorkArea;
        }

        var finalWidth = Math.Min(safeWidth, Math.Max(1.0, workDip.Width));
        var finalHeight = Math.Min(safeHeight, Math.Max(1.0, workDip.Height));

        var maxX = Math.Max(workDip.Left, workDip.Right - finalWidth);
        var maxY = Math.Max(workDip.Top, workDip.Bottom - finalHeight);

        var clampedX = Math.Clamp(safeX, workDip.Left, maxX);
        var clampedY = Math.Clamp(safeY, workDip.Top, maxY);

        return new Rect(clampedX, clampedY, finalWidth, finalHeight);
    }
}
