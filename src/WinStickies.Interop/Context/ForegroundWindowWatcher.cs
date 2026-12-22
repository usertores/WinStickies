using System.Diagnostics;
using System.IO;
using Windows.Win32;
using Windows.Win32.Foundation;
using Windows.Win32.Graphics.Dwm;
using Windows.Win32.System.Threading;
using Windows.Win32.UI.Accessibility;
using Windows.Win32.UI.WindowsAndMessaging;
using WinStickies.Core.Models;
using WinStickies.Core.Services;

namespace WinStickies.Interop.Context;

public sealed record OpenAppInfo(
    string ProcessName,
    string DisplayName,
    string WindowTitle,
    string? ExecutablePath,
    IntPtr WindowHandle);

/// <summary>
/// Event-driven Win32 watcher using SetWinEventHook (0% idle CPU).
/// Emits ActiveContext snapshots whenever the user switches apps, files, or browser tabs,
/// and provides on-demand enumeration of open desktop apps for contextual linking.
/// </summary>
public sealed class ForegroundWindowWatcher : IDisposable
{
    private const int ObjIdWindow = 0;
    private const int DebounceMilliseconds = 140;
    private const int WsExToolWindow = 0x00000080;

    private static readonly HashSet<string> IgnoredWindowClasses = new(StringComparer.OrdinalIgnoreCase)
    {
        "Windows.UI.Core.CoreWindow",
        "TaskListThumbnailWnd",
        "WorkerW",
        "Progman",
        "XamlExplorerHostIslandWindow",
        "ForegroundStaging",
        "Shell_InputSwitchTopLevelWindow",
        "Windows.Internal.Shell.TabProxyWindow",
        "Internet Explorer_Hidden",
        "Shell_TrayWnd",
        "Shell_SecondaryTrayWnd",
        "NotifyIconOverflowWindow",
        "TopLevelWindowForOverflowXamlIsland",
        "DV2ControlHost",
        "MultitaskingViewFrame",
        "AltTab",
        "TaskSwitcherWnd"
    };

    private static readonly HashSet<string> IgnoredProcesses = new(StringComparer.OrdinalIgnoreCase)
    {
        "textinputhost",
        "shellexperiencehost",
        "searchhost",
        "minisearchhost",
        "startmenuexperiencehost",
        "wdadesktopservice",
        "screenclippinghost",
        "screensketch",
        "lockapp",
        "applicationframehost",
        "systemsettingsbroker"
    };

    private readonly uint _ownProcessId = (uint)Environment.ProcessId;
    private readonly WINEVENTPROC _winEventDelegate;
    private readonly object _sync = new();
    private HWINEVENTHOOK _foregroundHook;
    private HWINEVENTHOOK _nameChangeHook;
    private CancellationTokenSource? _debounceCts;
    private ActiveContext? _lastEmittedContext;
    private bool _disposed;
    private volatile bool _isPaused;

    public event EventHandler<ActiveContext>? ActiveContextChanged;

    /// <summary>
    /// Pauses detection. Resuming forgets the last emitted context, so returning to the same app
    /// as before the pause is detected again.
    /// </summary>
    public bool IsPaused
    {
        get => _isPaused;
        set
        {
            if (_isPaused == value)
            {
                return;
            }

            _isPaused = value;
            if (!value)
            {
                lock (_sync)
                {
                    _lastEmittedContext = null;
                }
            }
        }
    }

    /// <summary>
    /// Optional privacy predicate. When it returns <c>true</c> for a captured context,
    /// the sensitive context is suppressed and <see cref="ActiveContext.Empty"/> is emitted instead.
    /// </summary>
    public Func<ActiveContext, bool>? ExclusionFilter { get; set; }

    /// <summary>
    /// Optional predicate indicating whether any domain-level privacy exclusions are active.
    /// When <c>true</c>, browser windows wait for UIA URL resolution before emitting so titles
    /// of excluded domains never leak momentarily.
    /// </summary>
    public Func<bool>? HasExcludedDomainsProvider { get; set; }

    public ForegroundWindowWatcher()
    {
        // Keep delegate rooted to prevent GC collection while hooks are active
        _winEventDelegate = OnWinEvent;
    }

    public void Start()
    {
        if (_disposed)
        {
            return;
        }

        if (_foregroundHook == default)
        {
            _foregroundHook = PInvoke.SetWinEventHook(
                PInvoke.EVENT_SYSTEM_FOREGROUND,
                PInvoke.EVENT_SYSTEM_FOREGROUND,
                HMODULE.Null,
                _winEventDelegate,
                0,
                0,
                PInvoke.WINEVENT_OUTOFCONTEXT | PInvoke.WINEVENT_SKIPOWNPROCESS);
        }

        if (_nameChangeHook == default)
        {
            _nameChangeHook = PInvoke.SetWinEventHook(
                PInvoke.EVENT_OBJECT_NAMECHANGE,
                PInvoke.EVENT_OBJECT_NAMECHANGE,
                HMODULE.Null,
                _winEventDelegate,
                0,
                0,
                PInvoke.WINEVENT_OUTOFCONTEXT | PInvoke.WINEVENT_SKIPOWNPROCESS);
        }

        // Seed context immediately from current foreground window (if external) so linking works right away.
        _ = Task.Run(() =>
        {
            try
            {
                var initial = CaptureCurrentForeground();
                if (!initial.IsEmpty)
                {
                    lock (_sync)
                    {
                        if (_disposed)
                        {
                            return;
                        }
                        _lastEmittedContext = initial;
                    }
                    ActiveContextChanged?.Invoke(this, initial);
                }
            }
            catch (Exception ex)
            {
                Debug.WriteLine($"[ForegroundWindowWatcher] Initial seed error: {ex.Message}");
            }
        });
    }

    public ActiveContext CaptureCurrentForeground()
    {
        if (IsPaused || _disposed)
        {
            return ActiveContext.Empty;
        }

        var hwnd = PInvoke.GetForegroundWindow();
        var ctx = InspectWindow(hwnd, includeUrl: true);
        if (ctx.IsEmpty)
        {
            return ActiveContext.Empty;
        }

        var filter = ExclusionFilter;
        if (filter is not null && filter(ctx))
        {
            return ActiveContext.Empty;
        }

        return ctx;
    }

    /// <summary>
    /// Enumerates visible top-level desktop windows (excluding WinStickies itself, shell chrome,
    /// cloaked/suspended UWP windows, and privacy-excluded apps) so users can link any running app in 1 click.
    /// </summary>
    public IReadOnlyList<OpenAppInfo> GetOpenApplications()
    {
        var seenProcesses = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var results = new List<OpenAppInfo>();
        var filter = ExclusionFilter;

        PInvoke.EnumWindows((hwnd, _) =>
        {
            try
            {
                if (!PInvoke.IsWindowVisible(hwnd))
                {
                    return true;
                }

                var exStyle = PInvoke.GetWindowLong(hwnd, WINDOW_LONG_PTR_INDEX.GWL_EXSTYLE);
                if ((exStyle & WsExToolWindow) != 0)
                {
                    return true;
                }

                if (IsWindowCloaked(hwnd))
                {
                    return true;
                }

                var className = ReadClassName(hwnd);
                if (IgnoredWindowClasses.Contains(className))
                {
                    return true;
                }

                var title = ReadWindowTitle(hwnd);
                if (string.IsNullOrWhiteSpace(title))
                {
                    return true;
                }

                var pid = ResolveEffectivePid(hwnd);
                if (pid == 0 || pid == _ownProcessId)
                {
                    return true;
                }

                var exePath = ReadExecutablePath(pid);
                var processName = !string.IsNullOrWhiteSpace(exePath)
                    ? Path.GetFileNameWithoutExtension(exePath)
                    : TryReadProcessName(pid);

                if (string.IsNullOrWhiteSpace(processName) ||
                    IsIgnoredProcessForWindow(processName, className))
                {
                    return true;
                }

                if (filter is not null)
                {
                    var probe = new ActiveContext(processName, exePath, title, null, null, null, DateTime.UtcNow);
                    if (filter(probe))
                    {
                        return true;
                    }
                }

                if (!seenProcesses.Add(processName))
                {
                    return true;
                }

                var displayName = ResolveFriendlyAppName(exePath, processName);
                results.Add(new OpenAppInfo(processName, displayName, title, exePath, GetHwndIntPtr(hwnd)));
            }
            catch
            {
                // Ignore transient windows closing mid-enumeration
            }

            return true;
        }, 0);

        return results
            .OrderBy(a => a.DisplayName, StringComparer.CurrentCultureIgnoreCase)
            .ToList();
    }

    private void OnWinEvent(
        HWINEVENTHOOK hWinEventHook,
        uint @event,
        HWND hwnd,
        int idObject,
        int idChild,
        uint idEventThread,
        uint dwmsEventTime)
    {
        if (IsPaused || _disposed || hwnd == HWND.Null)
        {
            return;
        }

        if (@event == PInvoke.EVENT_OBJECT_NAMECHANGE)
        {
            if (idObject != ObjIdWindow || hwnd != PInvoke.GetForegroundWindow())
            {
                return;
            }
        }

        CancellationToken token;
        lock (_sync)
        {
            if (_disposed)
            {
                return;
            }

            _debounceCts?.Cancel();
            _debounceCts?.Dispose();
            var cts = new CancellationTokenSource();
            _debounceCts = cts;
            token = cts.Token;
        }

        _ = Task.Run(() => ProcessForegroundChangeAsync(hwnd, token), token);
    }

    private async Task ProcessForegroundChangeAsync(HWND hwnd, CancellationToken token)
    {
        try
        {
            await Task.Delay(DebounceMilliseconds, token);
            if (IsPaused || _disposed || token.IsCancellationRequested)
            {
                return;
            }

            // Capture fast base context (app/title/file) first.
            var fastCtx = InspectWindow(hwnd, includeUrl: false);
            if (fastCtx.IsEmpty)
            {
                return;
            }

            var isBrowser = BrowserUrlExtractor.IsBrowserProcess(fastCtx.ProcessName);
            var deferBrowserEmit = isBrowser && (HasExcludedDomainsProvider?.Invoke() == true);

            if (!deferBrowserEmit)
            {
                EmitIfChanged(fastCtx, token);
            }

            // Enrich browser windows with UIA address-bar extraction off the UI thread.
            if (isBrowser)
            {
                if (deferBrowserEmit && ExclusionFilter?.Invoke(fastCtx) == true)
                {
                    EmitIfChanged(fastCtx, token);
                    return;
                }

                var url = BrowserUrlExtractor.TryExtractUrl(GetHwndIntPtr(hwnd), fastCtx.ProcessName);
                if (IsPaused || _disposed || token.IsCancellationRequested)
                {
                    return;
                }

                if (!string.IsNullOrWhiteSpace(url))
                {
                    var enriched = fastCtx with
                    {
                        Url = url,
                        Domain = ContextMatcher.ExtractDomain(url),
                        CapturedAtUtc = DateTime.UtcNow
                    };
                    EmitIfChanged(enriched, token);
                }
                else if (deferBrowserEmit)
                {
                    EmitIfChanged(fastCtx, token);
                }
            }
        }
        catch (OperationCanceledException)
        {
        }
        catch (Exception ex)
        {
            Debug.WriteLine($"[ForegroundWindowWatcher] {ex.Message}");
        }
    }

    private void EmitIfChanged(ActiveContext rawCtx, CancellationToken token)
    {
        if (IsPaused || _disposed || token.IsCancellationRequested)
        {
            return;
        }

        var filter = ExclusionFilter;
        var ctxToEmit = filter is not null && filter(rawCtx)
            ? ActiveContext.Empty
            : rawCtx;

        lock (_sync)
        {
            if (_disposed || token.IsCancellationRequested)
            {
                return;
            }

            if (AreEquivalent(_lastEmittedContext, ctxToEmit))
            {
                return;
            }

            _lastEmittedContext = ctxToEmit;
        }

        ActiveContextChanged?.Invoke(this, ctxToEmit);
    }

    private static bool AreEquivalent(ActiveContext? previous, ActiveContext current)
    {
        if (previous is null)
        {
            return false;
        }

        return string.Equals(previous.ProcessName, current.ProcessName, StringComparison.OrdinalIgnoreCase) &&
               string.Equals(previous.WindowTitle, current.WindowTitle, StringComparison.Ordinal) &&
               string.Equals(previous.Url, current.Url, StringComparison.Ordinal) &&
               string.Equals(previous.Domain, current.Domain, StringComparison.OrdinalIgnoreCase) &&
               string.Equals(previous.FilePath, current.FilePath, StringComparison.OrdinalIgnoreCase);
    }

    private ActiveContext InspectWindow(HWND hwnd, bool includeUrl)
    {
        if (hwnd == HWND.Null)
        {
            return ActiveContext.Empty;
        }

        var className = ReadClassName(hwnd);
        if (IgnoredWindowClasses.Contains(className))
        {
            return ActiveContext.Empty;
        }

        var pid = ResolveEffectivePid(hwnd);
        if (pid == 0 || pid == _ownProcessId)
        {
            return ActiveContext.Empty;
        }

        var title = ReadWindowTitle(hwnd);
        var exePath = ReadExecutablePath(pid);
        var processName = !string.IsNullOrWhiteSpace(exePath)
            ? Path.GetFileNameWithoutExtension(exePath)
            : TryReadProcessName(pid);

        if (string.IsNullOrWhiteSpace(processName) ||
            IsIgnoredProcessForWindow(processName, className))
        {
            return ActiveContext.Empty;
        }

        var hwndPtr = GetHwndIntPtr(hwnd);
        string? url = null;
        string? domain = null;
        if (includeUrl && BrowserUrlExtractor.IsBrowserProcess(processName))
        {
            url = BrowserUrlExtractor.TryExtractUrl(hwndPtr, processName);
            domain = ContextMatcher.ExtractDomain(url);
        }

        var filePath = BrowserUrlExtractor.TryExtractFileHint(title, processName);
        var iconBase64 = WindowIconExtractor.TryExtractIconBase64(hwndPtr, exePath, processName);

        return new ActiveContext(
            ProcessName: processName,
            ExecutablePath: exePath,
            WindowTitle: title,
            Url: url,
            Domain: domain,
            FilePath: filePath,
            CapturedAtUtc: DateTime.UtcNow,
            IconBase64: iconBase64);
    }

    private static bool IsIgnoredProcessForWindow(string processName, string className)
    {
        if (IgnoredProcesses.Contains(processName))
        {
            return true;
        }

        // Allow File Explorer folder windows (CabinetWClass), ignore all other explorer shell hosts.
        if (string.Equals(processName, "explorer", StringComparison.OrdinalIgnoreCase))
        {
            return !string.Equals(className, "CabinetWClass", StringComparison.OrdinalIgnoreCase);
        }

        return false;
    }

    /// <summary>
    /// Resolves the actual process ID behind UWP/MSIX windows hosted inside ApplicationFrameHost.exe.
    /// </summary>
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

    private static unsafe IntPtr GetHwndIntPtr(HWND hwnd) => (IntPtr)hwnd.Value;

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

    private static unsafe string ReadClassName(HWND hwnd)
    {
        var buffer = new char[256];
        fixed (char* ptr = buffer)
        {
            var copied = PInvoke.GetClassName(hwnd, ptr, buffer.Length);
            return copied > 0 ? new string(buffer, 0, copied) : string.Empty;
        }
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

    private static string ResolveFriendlyAppName(string? exePath, string processName)
    {
        if (!string.IsNullOrWhiteSpace(exePath))
        {
            try
            {
                var info = FileVersionInfo.GetVersionInfo(exePath);
                if (!string.IsNullOrWhiteSpace(info.FileDescription))
                {
                    return info.FileDescription.Trim();
                }

                if (!string.IsNullOrWhiteSpace(info.ProductName))
                {
                    return info.ProductName.Trim();
                }
            }
            catch
            {
                // Fall back to process name
            }
        }

        return processName;
    }

    public void Dispose()
    {
        lock (_sync)
        {
            if (_disposed)
            {
                return;
            }

            _disposed = true;
            _debounceCts?.Cancel();
            _debounceCts?.Dispose();
            _debounceCts = null;
        }

        if (_foregroundHook != default)
        {
            PInvoke.UnhookWinEvent(_foregroundHook);
            _foregroundHook = default;
        }

        if (_nameChangeHook != default)
        {
            PInvoke.UnhookWinEvent(_nameChangeHook);
            _nameChangeHook = default;
        }
    }
}
