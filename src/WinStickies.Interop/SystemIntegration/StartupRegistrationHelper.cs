using Microsoft.Win32;

namespace WinStickies.Interop.SystemIntegration;

/// <summary>
/// Manages per-user Windows startup registration via HKCU\...\Run.
/// </summary>
public static class StartupRegistrationHelper
{
    private const string RunKeyPath = @"Software\Microsoft\Windows\CurrentVersion\Run";
    private const string ValueName = "WinStickies";

    public static bool IsEnabled()
    {
        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(RunKeyPath, writable: false);
            return key?.GetValue(ValueName) is string value && !string.IsNullOrWhiteSpace(value);
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine($"[StartupRegistrationHelper] Failed to read Run key: {ex.Message}");
            return false;
        }
    }

    public static void SetEnabled(bool enabled, string? executablePath = null)
    {
        using var key = Registry.CurrentUser.CreateSubKey(RunKeyPath, writable: true);
        if (key is null)
        {
            return;
        }

        if (enabled)
        {
            var rawPath = string.IsNullOrWhiteSpace(executablePath)
                ? Environment.ProcessPath
                : executablePath;

            if (string.IsNullOrWhiteSpace(rawPath))
            {
                return;
            }

            var normalizedPath = rawPath.Trim().Trim('"');
            if (string.IsNullOrWhiteSpace(normalizedPath))
            {
                return;
            }

            key.SetValue(ValueName, $"\"{normalizedPath}\"", RegistryValueKind.String);
        }
        else
        {
            key.DeleteValue(ValueName, throwOnMissingValue: false);
        }
    }
}
