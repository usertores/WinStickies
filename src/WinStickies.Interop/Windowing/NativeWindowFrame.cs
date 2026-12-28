using System.Windows;
using System.Windows.Interop;
using Windows.Win32;
using Windows.Win32.Foundation;
using Windows.Win32.UI.Shell;
using Windows.Win32.UI.WindowsAndMessaging;

namespace WinStickies.Interop.Windowing;

/// <summary>What the title bar does beyond moving the window. Every action is optional.</summary>
public sealed class TitleBarActions
{
    /// <summary>A press and release that did not move the window.</summary>
    public Action? Click { get; init; }

    public Action? DoubleClick { get; init; }

    /// <summary>Right click, with the pointer position in physical screen pixels.</summary>
    public Action<Point>? RightClick { get; init; }
}

/// <summary>
/// Makes a window that draws its own title bar behave as a regular Windows one: the system moves and snaps it,
/// and animates it when it opens, minimizes and closes. The title bar height is the window's WindowChrome.CaptionHeight.
/// </summary>
public static class NativeWindowFrame
{
    private const nuint SubclassId = 2;
    private const uint CaptionStyle = (uint)WINDOW_STYLE.WS_CAPTION;
    private const uint SystemMenuStyle = (uint)WINDOW_STYLE.WS_SYSMENU;

    // Held for the life of the process: Windows keeps calling it after the managed reference would be collected.
    private static readonly SUBCLASSPROC AllowSmallWindows = AllowSmallWindowsProc;

    /// <summary>Call once the window has a handle (SourceInitialized).</summary>
    /// <param name="window">Window with a WindowChrome that extends the glass frame over the whole client area.</param>
    /// <param name="actions">Extra behaviour of the title bar.</param>
    /// <param name="isTranslucent">
    /// The window lets Mica show through. Windows would also show its own caption buttons there, and it only
    /// leaves them out of windows without a system menu.
    /// </param>
    public static void Attach(Window window, TitleBarActions? actions = null, bool isTranslucent = false)
    {
        ArgumentNullException.ThrowIfNull(window);

        var handle = new WindowInteropHelper(window).Handle;
        if (handle == IntPtr.Zero || HwndSource.FromHwnd(handle) is not { } source)
        {
            throw new InvalidOperationException("The window has no handle yet.");
        }

        var hwnd = new HWND(handle);

        // Windows only animates windows that have a caption, but it also gives them a minimum height above
        // that of a collapsed note. WPF keeps enforcing the MinWidth and MinHeight of each window.
        PInvoke.SetWindowSubclass(hwnd, AllowSmallWindows, SubclassId, 0);

        var style = unchecked((uint)PInvoke.GetWindowLong(hwnd, WINDOW_LONG_PTR_INDEX.GWL_STYLE));
        style |= CaptionStyle;
        if (isTranslucent)
        {
            style &= ~SystemMenuStyle;
        }

        PInvoke.SetWindowLong(hwnd, WINDOW_LONG_PTR_INDEX.GWL_STYLE, unchecked((int)style));
        PInvoke.SetWindowPos(
            hwnd,
            HWND.Null,
            0,
            0,
            0,
            0,
            SET_WINDOW_POS_FLAGS.SWP_NOMOVE |
            SET_WINDOW_POS_FLAGS.SWP_NOSIZE |
            SET_WINDOW_POS_FLAGS.SWP_NOZORDER |
            SET_WINDOW_POS_FLAGS.SWP_NOACTIVATE |
            SET_WINDOW_POS_FLAGS.SWP_FRAMECHANGED);

        var titleBar = actions ?? new TitleBarActions();
        source.AddHook((IntPtr _, int msg, IntPtr wParam, IntPtr lParam, ref bool handled) =>
            OnMessage(hwnd, unchecked((uint)msg), wParam, lParam, titleBar, ref handled));
    }

    private static IntPtr OnMessage(
        HWND hwnd,
        uint msg,
        IntPtr wParam,
        IntPtr lParam,
        TitleBarActions actions,
        ref bool handled)
    {
        if (wParam != (IntPtr)PInvoke.HTCAPTION)
        {
            return IntPtr.Zero;
        }

        switch (msg)
        {
            case PInvoke.WM_NCLBUTTONDOWN when actions.Click is not null:
                // The system runs the whole drag inside this call, so on return the mouse is already up.
                PInvoke.GetWindowRect(hwnd, out var before);
                var result = PInvoke.DefWindowProc(hwnd, msg, new WPARAM((nuint)(nint)wParam), new LPARAM(lParam));
                PInvoke.GetWindowRect(hwnd, out var after);
                if (before.left == after.left && before.top == after.top)
                {
                    actions.Click();
                }

                handled = true;
                return result.Value;

            case PInvoke.WM_NCLBUTTONDBLCLK:
                // None of these windows maximizes.
                actions.DoubleClick?.Invoke();
                handled = true;
                return IntPtr.Zero;

            case PInvoke.WM_NCRBUTTONUP:
                actions.RightClick?.Invoke(PointFromLParam(lParam));
                handled = true;
                return IntPtr.Zero;

            default:
                return IntPtr.Zero;
        }
    }

    // Signed halves: monitors left of or above the main one have negative coordinates.
    private static Point PointFromLParam(IntPtr lParam)
    {
        var packed = unchecked((int)lParam.ToInt64());
        return new Point(unchecked((short)packed), unchecked((short)(packed >> 16)));
    }

    private static unsafe LRESULT AllowSmallWindowsProc(HWND hwnd, uint msg, WPARAM wParam, LPARAM lParam, nuint id, nuint data)
    {
        if (msg == PInvoke.WM_GETMINMAXINFO)
        {
            var info = (MINMAXINFO*)lParam.Value;
            info->ptMinTrackSize.X = 1;
            info->ptMinTrackSize.Y = 1;
        }
        else if (msg == PInvoke.WM_NCDESTROY)
        {
            PInvoke.RemoveWindowSubclass(hwnd, AllowSmallWindows, SubclassId);
        }

        return PInvoke.DefSubclassProc(hwnd, msg, wParam, lParam);
    }
}
