using Windows.Win32;
using Windows.Win32.UI.WindowsAndMessaging;

namespace WinStickies.Interop.Windowing;

/// <summary>
/// Wraps Win32 icon handle lifecycle APIs so WPF services avoid ad-hoc DllImport declarations.
/// </summary>
public static class NativeIconHelper
{
    public static bool DestroyIcon(IntPtr hIcon)
    {
        if (hIcon == IntPtr.Zero)
        {
            return false;
        }

        return PInvoke.DestroyIcon(new HICON(hIcon));
    }
}
