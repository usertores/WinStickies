using Microsoft.Win32;
using Windows.ApplicationModel;

namespace WinStickies.Interop.SystemIntegration;

/// <summary>
/// Manages per-user Windows startup registration using WinRT <see cref="StartupTask"/> when running
/// as an MSIX package, or <c>HKCU\...\Run</c> when running unpackaged.
/// </summary>
public static class StartupRegistrationHelper
{
    private const string StartupTaskId = "WinStickiesStartup";
    private const string RunKeyPath = @"Software\Microsoft\Windows\CurrentVersion\Run";
    private const string ValueName = "WinStickies";

    public static bool IsEnabled()
    {
        if (PackageIdentityHelper.IsRunningPackaged())
        {
            return IsPackagedStartupEnabled();
        }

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
        if (PackageIdentityHelper.IsRunningPackaged())
        {
            SetPackagedStartupEnabled(enabled);
            return;
        }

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

    private static bool IsPackagedStartupEnabled()
    {
        try
        {
            return Task.Run(async () =>
            {
                var task = await StartupTask.GetAsync(StartupTaskId).AsTask().ConfigureAwait(false);
                return task.State is StartupTaskState.Enabled or StartupTaskState.EnabledByPolicy;
            }).GetAwaiter().GetResult();
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine($"[StartupRegistrationHelper] Failed to query packaged StartupTask: {ex.Message}");
            return false;
        }
    }

    private static void SetPackagedStartupEnabled(bool enabled)
    {
        try
        {
            Task.Run(async () =>
            {
                var task = await StartupTask.GetAsync(StartupTaskId).AsTask().ConfigureAwait(false);
                if (enabled)
                {
                    if (task.State is not (StartupTaskState.Enabled or StartupTaskState.EnabledByPolicy))
                    {
                        var resultState = await task.RequestEnableAsync().AsTask().ConfigureAwait(false);
                        System.Diagnostics.Debug.WriteLine($"[StartupRegistrationHelper] Packaged StartupTask enable result: {resultState}");
                    }
                }
                else
                {
                    task.Disable();
                }
            }).GetAwaiter().GetResult();
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine($"[StartupRegistrationHelper] Failed to update packaged StartupTask: {ex.Message}");
        }
    }
}
