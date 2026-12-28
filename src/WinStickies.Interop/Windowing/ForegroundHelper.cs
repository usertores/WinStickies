using Windows.Win32;
using Windows.Win32.Foundation;

namespace WinStickies.Interop.Windowing;

public static class ForegroundHelper
{
    /// <summary>Brings a window of this process to the foreground, so it receives the keyboard and outside clicks.</summary>
    public static void Activate(IntPtr handle)
    {
        if (handle != IntPtr.Zero)
        {
            PInvoke.SetForegroundWindow(new HWND(handle));
        }
    }
}
