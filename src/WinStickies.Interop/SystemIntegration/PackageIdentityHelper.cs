using Windows.Win32;
using Windows.Win32.Foundation;

namespace WinStickies.Interop.SystemIntegration;

/// <summary>
/// Detects whether the current process is running with MSIX package identity.
/// </summary>
public static class PackageIdentityHelper
{
    private static readonly Lazy<bool> CachedIsRunningPackaged = new(DetectIsRunningPackaged);

    /// <summary>
    /// Returns <c>true</c> when running as an MSIX-packaged application (for example, from Microsoft Store
    /// or a sideloaded MSIX package); returns <c>false</c> when running unpackaged.
    /// </summary>
    public static bool IsRunningPackaged() => CachedIsRunningPackaged.Value;

    /// <summary>
    /// Returns the current MSIX package full name when packaged, or <c>null</c> when unpackaged.
    /// </summary>
    public static unsafe string? TryGetPackageFullName()
    {
        try
        {
            uint length = 0;
            var error = PInvoke.GetCurrentPackageFullName(&length, default(PWSTR));
            if (error == WIN32_ERROR.APPMODEL_ERROR_NO_PACKAGE || length == 0)
            {
                return null;
            }

            if (error != WIN32_ERROR.ERROR_INSUFFICIENT_BUFFER)
            {
                return null;
            }

            var buffer = new char[length];
            fixed (char* ptr = buffer)
            {
                error = PInvoke.GetCurrentPackageFullName(&length, new PWSTR(ptr));
                if (error != WIN32_ERROR.ERROR_SUCCESS || length == 0)
                {
                    return null;
                }

                var charCount = (int)Math.Min(length, (uint)buffer.Length);
                while (charCount > 0 && buffer[charCount - 1] == '\0')
                {
                    charCount--;
                }

                return charCount > 0 ? new string(buffer, 0, charCount) : null;
            }
        }
        catch (EntryPointNotFoundException)
        {
            return null;
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine($"[PackageIdentityHelper] Failed to query package full name: {ex.Message}");
            return null;
        }
    }

    private static unsafe bool DetectIsRunningPackaged()
    {
        try
        {
            uint length = 0;
            var error = PInvoke.GetCurrentPackageFullName(&length, default(PWSTR));
            return error != WIN32_ERROR.APPMODEL_ERROR_NO_PACKAGE &&
                   (error == WIN32_ERROR.ERROR_INSUFFICIENT_BUFFER || error == WIN32_ERROR.ERROR_SUCCESS);
        }
        catch (EntryPointNotFoundException)
        {
            return false;
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine($"[PackageIdentityHelper] Failed to detect package identity: {ex.Message}");
            return false;
        }
    }
}
