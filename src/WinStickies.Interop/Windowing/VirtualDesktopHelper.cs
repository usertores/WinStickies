using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;

namespace WinStickies.Interop.Windowing;

/// <summary>
/// Wraps the documented Windows 10/11 IVirtualDesktopManager COM interface
/// to persist and restore each sticky note's virtual desktop assignment.
/// </summary>
public static class VirtualDesktopHelper
{
    private static readonly Guid ClsidVirtualDesktopManager = new("AA509086-5CA9-4C25-8F95-589D3C07B48A");

    [ComImport]
    [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    [Guid("A5CD92FF-29BE-454C-8D04-D82879FB3F1B")]
    private interface IVirtualDesktopManager
    {
        [PreserveSig]
        int IsWindowOnCurrentVirtualDesktop(IntPtr topLevelWindow, out bool onCurrentDesktop);

        [PreserveSig]
        int GetWindowDesktopId(IntPtr topLevelWindow, out Guid desktopId);

        [PreserveSig]
        int MoveWindowToDesktop(IntPtr topLevelWindow, ref Guid desktopId);
    }

    private static IVirtualDesktopManager? TryCreateManager()
    {
        try
        {
            var type = Type.GetTypeFromCLSID(ClsidVirtualDesktopManager);
            if (type is null)
            {
                return null;
            }

            return Activator.CreateInstance(type) as IVirtualDesktopManager;
        }
        catch (Exception ex)
        {
            Debug.WriteLine($"[VirtualDesktopHelper] Unable to create IVirtualDesktopManager: {ex.Message}");
            return null;
        }
    }

    public static string? TryGetWindowDesktopId(Window window)
    {
        var hwnd = new WindowInteropHelper(window).Handle;
        if (hwnd == IntPtr.Zero)
        {
            return null;
        }

        var manager = TryCreateManager();
        if (manager is null)
        {
            return null;
        }

        try
        {
            var hr = manager.GetWindowDesktopId(hwnd, out var desktopId);
            if (hr == 0 && desktopId != Guid.Empty)
            {
                return desktopId.ToString("D");
            }
        }
        catch (Exception ex)
        {
            Debug.WriteLine($"[VirtualDesktopHelper] GetWindowDesktopId failed: {ex.Message}");
        }
        finally
        {
            Marshal.ReleaseComObject(manager);
        }

        return null;
    }

    public static bool TryMoveWindowToDesktop(Window window, string? desktopIdString)
    {
        if (string.IsNullOrWhiteSpace(desktopIdString) ||
            !Guid.TryParse(desktopIdString, out var targetDesktopId) ||
            targetDesktopId == Guid.Empty)
        {
            return false;
        }

        var hwnd = new WindowInteropHelper(window).Handle;
        if (hwnd == IntPtr.Zero)
        {
            return false;
        }

        var manager = TryCreateManager();
        if (manager is null)
        {
            return false;
        }

        try
        {
            if (manager.GetWindowDesktopId(hwnd, out var currentDesktopId) == 0 &&
                currentDesktopId == targetDesktopId)
            {
                return true;
            }

            var hr = manager.MoveWindowToDesktop(hwnd, ref targetDesktopId);
            return hr == 0;
        }
        catch (Exception ex)
        {
            Debug.WriteLine($"[VirtualDesktopHelper] MoveWindowToDesktop failed: {ex.Message}");
            return false;
        }
        finally
        {
            Marshal.ReleaseComObject(manager);
        }
    }
}
