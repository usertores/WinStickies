using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;
using Windows.Win32;
using Windows.Win32.Foundation;
using Windows.Win32.Graphics.Gdi;
using Windows.Win32.UI.Shell;
using Windows.Win32.UI.WindowsAndMessaging;

namespace WinStickies.Interop.Windowing;

public enum DockEdge
{
    Left = 0,
    Right = 2
}

/// <summary>
/// Implements Microsoft OneNote / Windows AppBar desktop docking via SHAppBarMessage.
/// Reserves desktop work area along the left or right edge of the active monitor,
/// responds to taskbar/DPI/display/fullscreen changes, and restores floating bounds on undock.
/// </summary>
public sealed class AppBarDockHelper : IDisposable
{
    private const double MinWidthDip = 300;
    private const uint CallbackMessageId = PInvoke.WM_USER + 6; // 0x0406
    private const uint SpiSetWorkArea = 0x002F;

    private readonly Window _window;
    private readonly uint _taskbarCreatedMsg = PInvoke.RegisterWindowMessage("TaskbarCreated");
    private double _dockedWidthDip;
    private DockEdge _edge = DockEdge.Right;
    private HwndSource? _hwndSource;
    private IntPtr _hwnd;
    private Rect _savedFloatingRect;
    private bool _hasSavedFloatingRect;
    private bool _savedTopmost;
    private RECT _dockedRectPx;
    private bool _hasDockedRect;
    private bool _isRegistered;
    private bool _isUpdatingPosition;
    private bool _isInSizeMove;
    private bool _fullscreenAppActive;
    private bool _disposed;

    public AppBarDockHelper(Window window, double defaultWidthDip = 360)
    {
        _window = window ?? throw new ArgumentNullException(nameof(window));
        _dockedWidthDip = Math.Max(MinWidthDip, double.IsFinite(defaultWidthDip) ? defaultWidthDip : 360);
        _window.Closed += OnWindowClosed;
    }

    public bool IsDocked { get; private set; }

    public DockEdge CurrentEdge => _edge;

    public double DockedWidthDip => _dockedWidthDip;

    public event Action<bool>? DockedStateChanged;

    public event Action<double>? DockedWidthChanged;

    public void Dock(DockEdge edge = DockEdge.Right, double? widthDip = null)
    {
        if (_disposed)
        {
            return;
        }

        if (widthDip.HasValue && double.IsFinite(widthDip.Value))
        {
            _dockedWidthDip = Math.Max(MinWidthDip, widthDip.Value);
        }

        _edge = edge;

        if (!EnsureHwndAndHook())
        {
            return;
        }

        var wasDocked = IsDocked;
        if (!wasDocked)
        {
            CaptureFloatingBounds();
            if (_window.WindowState == WindowState.Maximized)
            {
                _window.WindowState = WindowState.Normal;
            }
        }

        if (!_isRegistered)
        {
            if (!RegisterAppBar())
            {
                return;
            }
        }

        IsDocked = true;
        _fullscreenAppActive = false;
        UpdateDockPosition();

        if (!wasDocked)
        {
            DockedStateChanged?.Invoke(true);
        }
    }

    public void Undock()
    {
        if (_disposed)
        {
            return;
        }

        var wasDocked = IsDocked;
        UnregisterAppBar();
        IsDocked = false;
        _fullscreenAppActive = false;
        _hasDockedRect = false;
        _isInSizeMove = false;

        if (wasDocked)
        {
            _window.Topmost = _savedTopmost;
            if (_hasSavedFloatingRect && _savedFloatingRect.Width > 0 && _savedFloatingRect.Height > 0)
            {
                _window.Left = _savedFloatingRect.Left;
                _window.Top = _savedFloatingRect.Top;
                _window.Width = _savedFloatingRect.Width;
                _window.Height = _savedFloatingRect.Height;
            }

            DockedStateChanged?.Invoke(false);
        }
    }

    public void ToggleDock(DockEdge edge = DockEdge.Right, double? widthDip = null)
    {
        if (IsDocked)
        {
            Undock();
        }
        else
        {
            Dock(edge, widthDip);
        }
    }

    /// <summary>
    /// Removes the AppBar reservation while preserving <see cref="IsDocked"/>
    /// so desktop work area is freed whenever the window is hidden or minimized.
    /// </summary>
    public void SuspendForHideOrMinimize()
    {
        if (_disposed)
        {
            return;
        }

        UnregisterAppBar();
        _fullscreenAppActive = false;
        _hasDockedRect = false;
        _isInSizeMove = false;
    }

    /// <summary>
    /// Re-registers the AppBar and reapplies docked geometry if <see cref="IsDocked"/> is active.
    /// </summary>
    public void ResumeAfterShowOrRestore()
    {
        if (_disposed || !IsDocked)
        {
            return;
        }

        if (!EnsureHwndAndHook())
        {
            return;
        }

        if (!_isRegistered)
        {
            if (!RegisterAppBar())
            {
                return;
            }
        }

        UpdateDockPosition();
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        _window.Closed -= OnWindowClosed;

        UnregisterAppBar();
        _hasDockedRect = false;
        _isInSizeMove = false;
        DetachHook();
    }

    private void OnWindowClosed(object? sender, EventArgs e) => Dispose();

    private void CaptureFloatingBounds()
    {
        var width = double.IsFinite(_window.Width) && _window.Width > 0 ? _window.Width : _window.ActualWidth;
        var height = double.IsFinite(_window.Height) && _window.Height > 0 ? _window.Height : _window.ActualHeight;
        var left = double.IsFinite(_window.Left) ? _window.Left : 0;
        var top = double.IsFinite(_window.Top) ? _window.Top : 0;

        _savedFloatingRect = new Rect(left, top, width, height);
        _hasSavedFloatingRect = width > 0 && height > 0;
        _savedTopmost = _window.Topmost;
    }

    private bool EnsureHwndAndHook()
    {
        var handle = new WindowInteropHelper(_window).Handle;
        if (handle == IntPtr.Zero)
        {
            return false;
        }

        if (_hwnd != handle || _hwndSource is null)
        {
            DetachHook();
            _hwnd = handle;
            _hwndSource = HwndSource.FromHwnd(_hwnd);
            _hwndSource?.AddHook(WndProc);
        }

        return _hwnd != IntPtr.Zero;
    }

    private void DetachHook()
    {
        if (_hwndSource is not null)
        {
            _hwndSource.RemoveHook(WndProc);
            _hwndSource = null;
        }
    }

    private bool RegisterAppBar()
    {
        if (_hwnd == IntPtr.Zero)
        {
            return false;
        }

        var abd = CreateAppBarData(_hwnd);
        abd.uCallbackMessage = CallbackMessageId;

        var result = PInvoke.SHAppBarMessage(PInvoke.ABM_NEW, ref abd);
        _isRegistered = result != 0;
        return _isRegistered;
    }

    private void UnregisterAppBar()
    {
        if (!_isRegistered || _hwnd == IntPtr.Zero)
        {
            _isRegistered = false;
            return;
        }

        var abd = CreateAppBarData(_hwnd);
        PInvoke.SHAppBarMessage(PInvoke.ABM_REMOVE, ref abd);
        _isRegistered = false;
    }

    private void UpdateDockPosition()
    {
        if (_disposed || !_isRegistered || _isUpdatingPosition || _hwnd == IntPtr.Zero)
        {
            return;
        }

        _isUpdatingPosition = true;
        var committed = false;
        try
        {
            var monitor = PInvoke.MonitorFromWindow(new HWND(_hwnd), MONITOR_FROM_FLAGS.MONITOR_DEFAULTTONEAREST);
            var monitorInfo = new MONITORINFO { cbSize = (uint)Marshal.SizeOf<MONITORINFO>() };
            if (!PInvoke.GetMonitorInfo(monitor, ref monitorInfo))
            {
                return;
            }

            var dpi = VisualTreeHelper.GetDpi(_window);
            var scaleX = dpi.DpiScaleX > 0 ? dpi.DpiScaleX : 1.0;

            var monitorWidthPx = Math.Max(1, monitorInfo.rcMonitor.right - monitorInfo.rcMonitor.left);
            var minWidthPx = Math.Max(1, (int)Math.Round(MinWidthDip * scaleX));
            var maxWidthPx = Math.Max(minWidthPx, (int)(monitorWidthPx * 0.5f));
            var desiredWidthPx = (int)Math.Round(_dockedWidthDip * scaleX);
            var widthPx = Math.Clamp(desiredWidthPx, minWidthPx, maxWidthPx);

            var abd = CreateAppBarData(_hwnd);
            abd.uEdge = _edge == DockEdge.Left ? PInvoke.ABE_LEFT : PInvoke.ABE_RIGHT;
            abd.rc = monitorInfo.rcMonitor;

            if (_edge == DockEdge.Right)
            {
                abd.rc.left = abd.rc.right - widthPx;
            }
            else
            {
                abd.rc.right = abd.rc.left + widthPx;
            }

            // Standard Windows AppBar sequence:
            // 1. ABM_QUERYPOS lets the shell adjust top/bottom (taskbar) and outer edges.
            PInvoke.SHAppBarMessage(PInvoke.ABM_QUERYPOS, ref abd);

            // 2. Re-apply desired width relative to the shell-approved outer edge.
            if (_edge == DockEdge.Right)
            {
                abd.rc.left = abd.rc.right - widthPx;
            }
            else
            {
                abd.rc.right = abd.rc.left + widthPx;
            }

            // 3. ABM_SETPOS commits the final reserved rectangle to the shell.
            PInvoke.SHAppBarMessage(PInvoke.ABM_SETPOS, ref abd);

            _dockedRectPx = abd.rc;
            _hasDockedRect = true;
            committed = true;

            ApplyDockedWindowPosCore();
        }
        finally
        {
            _isUpdatingPosition = false;
        }

        if (committed)
        {
            // Deferred reapply ensures the window stays pinned even after Explorer finishes
            // broadcasting SPI_SETWORKAREA to shift overlapping desktop windows.
            _window.Dispatcher.BeginInvoke(ReapplyDockedWindowPos, DispatcherPriority.ApplicationIdle);
        }
    }

    private void ReapplyDockedWindowPos()
    {
        if (_disposed ||
            !_isRegistered ||
            !_hasDockedRect ||
            _isUpdatingPosition ||
            _isInSizeMove ||
            _hwnd == IntPtr.Zero ||
            !_window.IsVisible ||
            _window.WindowState == WindowState.Minimized ||
            PInvoke.IsIconic(new HWND(_hwnd)))
        {
            return;
        }

        _isUpdatingPosition = true;
        try
        {
            ApplyDockedWindowPosCore();
        }
        finally
        {
            _isUpdatingPosition = false;
        }
    }

    private void ApplyDockedWindowPosCore()
    {
        var targetWidth = Math.Max(1, _dockedRectPx.right - _dockedRectPx.left);
        var targetHeight = Math.Max(1, _dockedRectPx.bottom - _dockedRectPx.top);
        var insertAfter = _fullscreenAppActive ? HWND.HWND_NOTOPMOST : HWND.HWND_TOPMOST;

        PInvoke.SetWindowPos(
            new HWND(_hwnd),
            insertAfter,
            _dockedRectPx.left,
            _dockedRectPx.top,
            targetWidth,
            targetHeight,
            SET_WINDOW_POS_FLAGS.SWP_NOACTIVATE);

        _window.Topmost = !_fullscreenAppActive;
    }

    private IntPtr WndProc(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
    {
        if (_disposed)
        {
            return IntPtr.Zero;
        }

        var uMsg = unchecked((uint)msg);

        if (_taskbarCreatedMsg != 0 && uMsg == _taskbarCreatedMsg)
        {
            if (IsDocked && _window.IsVisible && _window.WindowState != WindowState.Minimized)
            {
                _isRegistered = false;
                _hasDockedRect = false;
                if (RegisterAppBar())
                {
                    UpdateDockPosition();
                }
            }

            return IntPtr.Zero;
        }

        if (uMsg == CallbackMessageId)
        {
            var notifyCode = unchecked((uint)wParam.ToInt64());
            switch (notifyCode)
            {
                case PInvoke.ABN_POSCHANGED:
                    if (_isRegistered && !_isUpdatingPosition)
                    {
                        _window.Dispatcher.BeginInvoke(UpdateDockPosition);
                    }
                    break;

                case PInvoke.ABN_FULLSCREENAPP:
                    _fullscreenAppActive = lParam != IntPtr.Zero;
                    if (IsDocked)
                    {
                        _window.Topmost = !_fullscreenAppActive;
                    }
                    break;
            }

            return IntPtr.Zero;
        }

        if (uMsg == PInvoke.WM_ENTERSIZEMOVE)
        {
            _isInSizeMove = true;
            return IntPtr.Zero;
        }

        if (uMsg == PInvoke.WM_EXITSIZEMOVE)
        {
            _isInSizeMove = false;
            if (_isRegistered && !_isUpdatingPosition && _hwnd != IntPtr.Zero)
            {
                HandleDockedResizeCompleted(hwnd);
            }

            return IntPtr.Zero;
        }

        if (!_isRegistered || _isUpdatingPosition)
        {
            return IntPtr.Zero;
        }

        if (uMsg == PInvoke.WM_WINDOWPOSCHANGING && lParam != IntPtr.Zero)
        {
            if (!_isInSizeMove &&
                _hasDockedRect &&
                _window.WindowState != WindowState.Minimized &&
                !PInvoke.IsIconic(new HWND(hwnd)))
            {
                var wp = Marshal.PtrToStructure<WINDOWPOS>(lParam);
                if ((wp.flags & SET_WINDOW_POS_FLAGS.SWP_HIDEWINDOW) == 0)
                {
                    var targetX = _dockedRectPx.left;
                    var targetY = _dockedRectPx.top;
                    var targetW = Math.Max(1, _dockedRectPx.right - _dockedRectPx.left);
                    var targetH = Math.Max(1, _dockedRectPx.bottom - _dockedRectPx.top);

                    var noMove = (wp.flags & SET_WINDOW_POS_FLAGS.SWP_NOMOVE) != 0;
                    var noSize = (wp.flags & SET_WINDOW_POS_FLAGS.SWP_NOSIZE) != 0;

                    var posDiffers = !noMove && (wp.x != targetX || wp.y != targetY);
                    var sizeDiffers = !noSize && (wp.cx != targetW || wp.cy != targetH);

                    if ((noMove || noSize) && PInvoke.GetWindowRect(new HWND(hwnd), out var actualRect))
                    {
                        if (noMove && (actualRect.left != targetX || actualRect.top != targetY))
                        {
                            posDiffers = true;
                        }

                        if (noSize &&
                            ((actualRect.right - actualRect.left) != targetW ||
                             (actualRect.bottom - actualRect.top) != targetH))
                        {
                            sizeDiffers = true;
                        }
                    }

                    if (posDiffers || sizeDiffers)
                    {
                        wp.x = targetX;
                        wp.y = targetY;
                        wp.cx = targetW;
                        wp.cy = targetH;

                        if (posDiffers)
                        {
                            wp.flags &= ~SET_WINDOW_POS_FLAGS.SWP_NOMOVE;
                        }

                        if (sizeDiffers)
                        {
                            wp.flags &= ~SET_WINDOW_POS_FLAGS.SWP_NOSIZE;
                        }

                        Marshal.StructureToPtr(wp, lParam, fDeleteOld: false);
                    }
                }
            }
        }
        else if (uMsg == PInvoke.WM_SETTINGCHANGE)
        {
            if (unchecked((uint)wParam.ToInt64()) == SpiSetWorkArea)
            {
                _window.Dispatcher.BeginInvoke(ReapplyDockedWindowPos, DispatcherPriority.ApplicationIdle);
            }
        }
        else if (uMsg == PInvoke.WM_ACTIVATE)
        {
            var abd = CreateAppBarData(hwnd);
            PInvoke.SHAppBarMessage(PInvoke.ABM_ACTIVATE, ref abd);
        }
        else if (uMsg == PInvoke.WM_WINDOWPOSCHANGED)
        {
            var abd = CreateAppBarData(hwnd);
            PInvoke.SHAppBarMessage(PInvoke.ABM_WINDOWPOSCHANGED, ref abd);
        }
        else if (uMsg == PInvoke.WM_DISPLAYCHANGE || uMsg == PInvoke.WM_DPICHANGED)
        {
            _window.Dispatcher.BeginInvoke(UpdateDockPosition);
        }

        return IntPtr.Zero;
    }

    private void HandleDockedResizeCompleted(IntPtr hwnd)
    {
        if (!PInvoke.GetWindowRect(new HWND(hwnd), out var rect))
        {
            UpdateDockPosition();
            return;
        }

        var widthPx = rect.right - rect.left;
        if (widthPx <= 0)
        {
            UpdateDockPosition();
            return;
        }

        var dpi = VisualTreeHelper.GetDpi(_window);
        var scaleX = dpi.DpiScaleX > 0 ? dpi.DpiScaleX : 1.0;

        var monitor = PInvoke.MonitorFromWindow(new HWND(hwnd), MONITOR_FROM_FLAGS.MONITOR_DEFAULTTONEAREST);
        var monitorInfo = new MONITORINFO { cbSize = (uint)Marshal.SizeOf<MONITORINFO>() };
        double maxWidthDip = double.PositiveInfinity;
        if (PInvoke.GetMonitorInfo(monitor, ref monitorInfo))
        {
            var monitorWidthPx = Math.Max(1, monitorInfo.rcMonitor.right - monitorInfo.rcMonitor.left);
            maxWidthDip = Math.Max(MinWidthDip, Math.Floor((monitorWidthPx * 0.5) / scaleX));
        }

        var measuredDip = Math.Round(widthPx / scaleX);
        var clampedWidthDip = Math.Clamp(measuredDip, MinWidthDip, maxWidthDip);
        var widthChanged = Math.Abs(clampedWidthDip - _dockedWidthDip) >= 0.5;
        _dockedWidthDip = clampedWidthDip;

        UpdateDockPosition();

        if (widthChanged)
        {
            DockedWidthChanged?.Invoke(_dockedWidthDip);
        }
    }

    private static APPBARDATA CreateAppBarData(IntPtr hwnd) =>
        new()
        {
            cbSize = (uint)Marshal.SizeOf<APPBARDATA>(),
            hWnd = new HWND(hwnd)
        };
}
