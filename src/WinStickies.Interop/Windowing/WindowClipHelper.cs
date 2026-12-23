using Windows.Win32;
using Windows.Win32.Foundation;
using Windows.Win32.Graphics.Gdi;

namespace WinStickies.Interop.Windowing;

/// <summary>
/// Clips a child window to part of itself. Hosted windows such as WebView2 ignore WPF clipping,
/// so one inside a ScrollViewer would otherwise paint over whatever the list scrolls under.
/// </summary>
public static class WindowClipHelper
{
    /// <summary>Keeps only the given rectangle visible, in the window's own physical pixels.</summary>
    public static void Clip(IntPtr handle, int left, int top, int right, int bottom)
    {
        if (handle == IntPtr.Zero)
        {
            return;
        }

        HRGN region = PInvoke.CreateRectRgn(left, top, right, bottom);
        if (PInvoke.SetWindowRgn((HWND)handle, region, true) == 0)
        {
            // The system owns the region only when the call succeeds.
            PInvoke.DeleteObject((HGDIOBJ)region);
        }
    }
}
