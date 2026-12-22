using Windows.Win32;

namespace WinStickies.Interop.Input;

/// <summary>
/// Exposes Win32 user input timing metrics.
/// </summary>
public static class InputMetricsHelper
{
    private const uint MinDoubleClickMs = 200;
    private const uint MaxDoubleClickMs = 700;
    private const int FallbackDoubleClickMs = 400;

    /// <summary>
    /// Returns the system double-click interval in milliseconds, clamped to [200, 700]
    /// with a 400 ms fallback if unavailable.
    /// </summary>
    public static int GetDoubleClickTimeMs()
    {
        var raw = PInvoke.GetDoubleClickTime();
        if (raw == 0)
        {
            return FallbackDoubleClickMs;
        }

        return (int)Math.Clamp(raw, MinDoubleClickMs, MaxDoubleClickMs);
    }
}
