using System.Diagnostics;
using System.IO;
using Windows.Win32;
using Windows.Win32.Foundation;
using Windows.Win32.Graphics.Dwm;
using Windows.Win32.System.Threading;
using Windows.Win32.UI.WindowsAndMessaging;
using WinStickies.Core.Models;
using WinStickies.Core.Services;

namespace WinStickies.Interop.Context;

/// <summary>
/// Opens or focuses the source linked to a sticky note (URL, file/folder path, or desktop app window).
/// </summary>
public static class SourceActivator
{
    private static readonly HashSet<string> DangerousFileExtensions = new(StringComparer.OrdinalIgnoreCase)
    {
        ".exe",
        ".bat",
        ".cmd",
        ".com",
        ".ps1",
        ".vbs",
        ".vbe",
        ".js",
        ".jse",
        ".wsf",
        ".msi",
        ".msp",
        ".scr",
        ".pif",
        ".cpl",
        ".hta",
        ".lnk"
    };

    public static bool TryOpenOrFocusSource(ContextLinkType linkType, string matchValue, string? displayLabel)
    {
        if (string.IsNullOrWhiteSpace(matchValue))
        {
            return false;
        }

        var trimmed = matchValue.Trim();

        try
        {
            switch (linkType)
            {
                case ContextLinkType.Url:
                    return TryOpenHttpUrl(trimmed);

                case ContextLinkType.Domain:
                    return TryOpenHttpUrl(trimmed.Contains("://", StringComparison.Ordinal)
                        ? trimmed
                        : "https://" + trimmed);

                case ContextLinkType.FilePath:
                    if (Directory.Exists(trimmed))
                    {
                        Process.Start(new ProcessStartInfo(trimmed) { UseShellExecute = true });
                        return true;
                    }

                    if (File.Exists(trimmed))
                    {
                        if (IsDangerousFilePath(trimmed))
                        {
                            Debug.WriteLine($"[SourceActivator] Blocked launching dangerous executable path '{trimmed}'.");
                            return false;
                        }

                        Process.Start(new ProcessStartInfo(trimmed) { UseShellExecute = true });
                        return true;
                    }

                    // Fallback when FilePath only holds a filename extracted from a window title.
                    return TryFocusWindow(processName: null, titleHint: !string.IsNullOrWhiteSpace(displayLabel) ? displayLabel : trimmed);

                case ContextLinkType.WindowTitle:
                    return TryFocusWindow(processName: null, titleHint: !string.IsNullOrWhiteSpace(displayLabel) ? displayLabel : trimmed);

                case ContextLinkType.App:
                default:
                    return TryFocusWindow(processName: trimmed, titleHint: displayLabel);
            }
        }
        catch (Exception ex)
        {
            Debug.WriteLine($"[SourceActivator] Failed to activate {linkType} '{trimmed}': {ex.Message}");
            return false;
        }
    }

    private static bool IsDangerousFilePath(string path)
    {
        var ext = Path.GetExtension(path.TrimEnd(' ', '.'));
        return !string.IsNullOrEmpty(ext) && DangerousFileExtensions.Contains(ext);
    }

    private static bool TryOpenHttpUrl(string candidate)
    {
        if (!Uri.TryCreate(candidate, UriKind.Absolute, out var uri))
        {
            return false;
        }

        if (!string.Equals(uri.Scheme, Uri.UriSchemeHttp, StringComparison.OrdinalIgnoreCase) &&
            !string.Equals(uri.Scheme, Uri.UriSchemeHttps, StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        Process.Start(new ProcessStartInfo(uri.AbsoluteUri) { UseShellExecute = true });
        return true;
    }

    private static bool TryFocusWindow(string? processName, string? titleHint)
    {
        var ownPid = (uint)Environment.ProcessId;
        var targetProcess = NormalizeProcessName(processName);
        var targetTitle = titleHint?.Trim() ?? string.Empty;
        var cleanedTargetTitle = ContextMatcher.CleanBrowserWindowTitle(targetTitle);

        HWND bestHwnd = HWND.Null;
        var bestScore = 0;

        PInvoke.EnumWindows((hwnd, _) =>
        {
            try
            {
                if (!PInvoke.IsWindowVisible(hwnd) || IsWindowCloaked(hwnd))
                {
                    return true;
                }

                var pid = ResolveEffectivePid(hwnd);
                if (pid == 0 || pid == ownPid)
                {
                    return true;
                }

                var title = ReadWindowTitle(hwnd);
                var score = 0;

                if (!string.IsNullOrEmpty(targetProcess))
                {
                    var exePath = ReadExecutablePath(pid);
                    var procName = !string.IsNullOrWhiteSpace(exePath)
                        ? Path.GetFileNameWithoutExtension(exePath)
                        : TryReadProcessName(pid);

                    if (!string.Equals(NormalizeProcessName(procName), targetProcess, StringComparison.OrdinalIgnoreCase))
                    {
                        return true;
                    }

                    score = 10;
                }

                if (!string.IsNullOrEmpty(targetTitle) && !string.IsNullOrWhiteSpace(title))
                {
                    var cleanedWindowTitle = ContextMatcher.CleanBrowserWindowTitle(title);

                    if (string.Equals(title.Trim(), targetTitle, StringComparison.OrdinalIgnoreCase))
                    {
                        score += 100;
                    }
                    else if (!string.IsNullOrEmpty(cleanedTargetTitle) &&
                             string.Equals(cleanedWindowTitle, cleanedTargetTitle, StringComparison.OrdinalIgnoreCase))
                    {
                        score += 90;
                    }
                    else if (title.Contains(targetTitle, StringComparison.OrdinalIgnoreCase) ||
                             (!string.IsNullOrEmpty(cleanedTargetTitle) &&
                              cleanedWindowTitle.Contains(cleanedTargetTitle, StringComparison.OrdinalIgnoreCase)))
                    {
                        score += 60;
                    }
                }

                if (score > bestScore)
                {
                    bestScore = score;
                    bestHwnd = hwnd;
                }
            }
            catch
            {
                // Ignore transient windows closing mid-enumeration
            }

            return true;
        }, 0);

        if (bestHwnd == HWND.Null)
        {
            return false;
        }

        if (PInvoke.IsIconic(bestHwnd))
        {
            PInvoke.ShowWindow(bestHwnd, SHOW_WINDOW_CMD.SW_RESTORE);
        }

        return PInvoke.SetForegroundWindow(bestHwnd);
    }

    private static string NormalizeProcessName(string? processName)
    {
        if (string.IsNullOrWhiteSpace(processName))
        {
            return string.Empty;
        }

        var trimmed = processName.Trim();
        return trimmed.EndsWith(".exe", StringComparison.OrdinalIgnoreCase)
            ? trimmed[..^4]
            : trimmed;
    }

    private static unsafe uint ResolveEffectivePid(HWND hwnd)
    {
        uint hostPid = 0;
        PInvoke.GetWindowThreadProcessId(hwnd, &hostPid);
        if (hostPid == 0)
        {
            return 0;
        }

        var hostExe = ReadExecutablePath(hostPid);
        var hostName = !string.IsNullOrWhiteSpace(hostExe)
            ? Path.GetFileNameWithoutExtension(hostExe)
            : TryReadProcessName(hostPid);

        if (!string.Equals(hostName, "ApplicationFrameHost", StringComparison.OrdinalIgnoreCase))
        {
            return hostPid;
        }

        var targetHostPid = hostPid;
        uint resolvedChildPid = targetHostPid;
        PInvoke.EnumChildWindows(hwnd, (childHwnd, _) =>
        {
            uint childPid = 0;
            PInvoke.GetWindowThreadProcessId(childHwnd, &childPid);
            if (childPid != 0 && childPid != targetHostPid)
            {
                resolvedChildPid = childPid;
                return false;
            }
            return true;
        }, 0);

        return resolvedChildPid;
    }

    private static unsafe bool IsWindowCloaked(HWND hwnd)
    {
        int cloaked = 0;
        var hr = PInvoke.DwmGetWindowAttribute(
            hwnd,
            DWMWINDOWATTRIBUTE.DWMWA_CLOAKED,
            &cloaked,
            sizeof(int));
        return hr.Succeeded && cloaked != 0;
    }

    private static unsafe string ReadWindowTitle(HWND hwnd)
    {
        var len = PInvoke.GetWindowTextLength(hwnd);
        if (len <= 0)
        {
            return string.Empty;
        }

        var buffer = new char[len + 1];
        fixed (char* ptr = buffer)
        {
            var copied = PInvoke.GetWindowText(hwnd, ptr, buffer.Length);
            return copied > 0 ? new string(buffer, 0, copied) : string.Empty;
        }
    }

    private static unsafe string? ReadExecutablePath(uint pid)
    {
        var handle = PInvoke.OpenProcess(
            PROCESS_ACCESS_RIGHTS.PROCESS_QUERY_LIMITED_INFORMATION,
            false,
            pid);

        if (handle.IsNull)
        {
            return null;
        }

        try
        {
            var buffer = new char[1024];
            uint size = (uint)buffer.Length;
            fixed (char* ptr = buffer)
            {
                if (PInvoke.QueryFullProcessImageName(handle, PROCESS_NAME_FORMAT.PROCESS_NAME_WIN32, new PWSTR(ptr), &size))
                {
                    return new string(buffer, 0, (int)size);
                }
            }

            return null;
        }
        finally
        {
            PInvoke.CloseHandle(handle);
        }
    }

    private static string TryReadProcessName(uint pid)
    {
        try
        {
            using var proc = Process.GetProcessById((int)pid);
            return proc.ProcessName;
        }
        catch
        {
            return string.Empty;
        }
    }
}
