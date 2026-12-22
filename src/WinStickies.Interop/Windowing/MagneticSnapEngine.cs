using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using Windows.Win32;
using Windows.Win32.Foundation;
using Windows.Win32.Graphics.Dwm;
using Windows.Win32.Graphics.Gdi;
using Windows.Win32.UI.WindowsAndMessaging;

namespace WinStickies.Interop.Windowing;

/// <summary>
/// Intercepts WM_WINDOWPOSCHANGING to magnetically snap a sticky note window
/// to monitor work-area edges/corners and to all other open sticky note windows.
/// </summary>
public sealed class MagneticSnapEngine : IDisposable
{
    private readonly Window _window;
    private readonly Func<IEnumerable<Window>> _getSiblingWindows;
    private int _snapThresholdDip;
    private HwndSource? _hwndSource;
    private IntPtr _hwnd;

    public int SnapThresholdDip
    {
        get => _snapThresholdDip;
        set => _snapThresholdDip = Math.Clamp(value, 1, 64);
    }

    /// <summary>
    /// Creates a magnetic snap engine whose base snap threshold (in DIPs) is scaled dynamically
    /// to physical pixels using the active window/monitor DPI.
    /// </summary>
    public MagneticSnapEngine(
        Window window,
        Func<IEnumerable<Window>> getSiblingWindows,
        int snapThresholdPx = 12)
    {
        _window = window;
        _getSiblingWindows = getSiblingWindows;
        _snapThresholdDip = Math.Max(1, snapThresholdPx);
    }

    public void Attach()
    {
        _hwnd = new WindowInteropHelper(_window).Handle;
        if (_hwnd == IntPtr.Zero)
        {
            return;
        }

        _hwndSource = HwndSource.FromHwnd(_hwnd);
        _hwndSource?.AddHook(WndProc);
    }

    private IntPtr WndProc(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
    {
        if (msg == PInvoke.WM_WINDOWPOSCHANGING && lParam != IntPtr.Zero)
        {
            ApplyMagneticSnap(lParam);
        }

        return IntPtr.Zero;
    }

    private unsafe void ApplyMagneticSnap(IntPtr lParam)
    {
        var pos = Marshal.PtrToStructure<WINDOWPOS>(lParam);
        if ((pos.flags & SET_WINDOW_POS_FLAGS.SWP_NOMOVE) != 0 || pos.cx <= 0 || pos.cy <= 0)
        {
            return;
        }

        // Skip snapping when the window is being resized so dragging a left/top border
        // never teleports the window.
        if ((pos.flags & SET_WINDOW_POS_FLAGS.SWP_NOSIZE) == 0 &&
            PInvoke.GetWindowRect(new HWND(_hwnd), out var currentRect))
        {
            var currentWidth = currentRect.right - currentRect.left;
            var currentHeight = currentRect.bottom - currentRect.top;
            if (pos.cx != currentWidth || pos.cy != currentHeight)
            {
                return;
            }
        }

        var dpi = VisualTreeHelper.GetDpi(_window);
        var scaleX = dpi.DpiScaleX > 0 ? dpi.DpiScaleX : 1.0;
        var scaleY = dpi.DpiScaleY > 0 ? dpi.DpiScaleY : 1.0;
        var thresholdX = Math.Max(1, (int)Math.Round(_snapThresholdDip * scaleX));
        var thresholdY = Math.Max(1, (int)Math.Round(_snapThresholdDip * scaleY));

        var candidate = new RECT
        {
            left = pos.x,
            top = pos.y,
            right = pos.x + pos.cx,
            bottom = pos.y + pos.cy
        };

        var bestDx = int.MaxValue;
        var bestDy = int.MaxValue;

        // 1. Snap to active monitor work area (respects taskbar across multi-monitor setups)
        var monitor = PInvoke.MonitorFromRect(&candidate, MONITOR_FROM_FLAGS.MONITOR_DEFAULTTONEAREST);
        var monitorInfo = new MONITORINFO { cbSize = (uint)Marshal.SizeOf<MONITORINFO>() };
        if (PInvoke.GetMonitorInfo(monitor, ref monitorInfo))
        {
            var work = monitorInfo.rcWork;
            TrySnapDelta(work.left - candidate.left, thresholdX, ref bestDx);
            TrySnapDelta(work.right - candidate.right, thresholdX, ref bestDx);
            TrySnapDelta(work.top - candidate.top, thresholdY, ref bestDy);
            TrySnapDelta(work.bottom - candidate.bottom, thresholdY, ref bestDy);
        }

        // 2. Snap to edges of sibling sticky notes
        foreach (var sibling in _getSiblingWindows())
        {
            if (ReferenceEquals(sibling, _window) || !sibling.IsVisible)
            {
                continue;
            }

            var siblingHwnd = new WindowInteropHelper(sibling).Handle;
            if (siblingHwnd == IntPtr.Zero || siblingHwnd == _hwnd)
            {
                continue;
            }

            var siblingNativeHwnd = new HWND(siblingHwnd);
            if (IsWindowCloaked(siblingNativeHwnd) ||
                PInvoke.IsIconic(siblingNativeHwnd) ||
                !PInvoke.GetWindowRect(siblingNativeHwnd, out var other))
            {
                continue;
            }

            // Check horizontal snap when vertically overlapping (or nearby)
            var verticallyNear = candidate.bottom + thresholdY >= other.top &&
                                 candidate.top - thresholdY <= other.bottom;
            if (verticallyNear)
            {
                TrySnapDelta(other.right - candidate.left, thresholdX, ref bestDx);   // stick left edge to other's right
                TrySnapDelta(other.left - candidate.right, thresholdX, ref bestDx);   // stick right edge to other's left
                TrySnapDelta(other.left - candidate.left, thresholdX, ref bestDx);    // align left edges
                TrySnapDelta(other.right - candidate.right, thresholdX, ref bestDx);  // align right edges
            }

            // Check vertical snap when horizontally overlapping (or nearby)
            var horizontallyNear = candidate.right + thresholdX >= other.left &&
                                   candidate.left - thresholdX <= other.right;
            if (horizontallyNear)
            {
                TrySnapDelta(other.bottom - candidate.top, thresholdY, ref bestDy);    // stick top to other's bottom
                TrySnapDelta(other.top - candidate.bottom, thresholdY, ref bestDy);    // stick bottom to other's top
                TrySnapDelta(other.top - candidate.top, thresholdY, ref bestDy);       // align top edges
                TrySnapDelta(other.bottom - candidate.bottom, thresholdY, ref bestDy); // align bottom edges
            }
        }

        var changed = false;
        if (bestDx != int.MaxValue)
        {
            pos.x += bestDx;
            changed = true;
        }

        if (bestDy != int.MaxValue)
        {
            pos.y += bestDy;
            changed = true;
        }

        if (changed)
        {
            Marshal.StructureToPtr(pos, lParam, fDeleteOld: false);
        }
    }

    private static unsafe bool IsWindowCloaked(HWND hwnd)
    {
        int cloaked = 0;
        var hr = PInvoke.DwmGetWindowAttribute(
            hwnd,
            DWMWINDOWATTRIBUTE.DWMWA_CLOAKED,
            &cloaked,
            sizeof(int));
        return hr.Succeeded && cloaked != 0;
    }

    private static void TrySnapDelta(int delta, int thresholdPx, ref int currentBest)
    {
        if (Math.Abs(delta) <= thresholdPx && Math.Abs(delta) < Math.Abs(currentBest))
        {
            currentBest = delta;
        }
    }

    public void Dispose()
    {
        _hwndSource?.RemoveHook(WndProc);
        _hwndSource = null;
    }
}
