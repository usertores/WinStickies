using System.Diagnostics;
using System.IO;
using Windows.Win32;
using Windows.Win32.Foundation;
using Windows.Win32.System.Threading;
using Windows.Win32.UI.Accessibility;
using WinStickies.Core.Models;
using WinStickies.Core.Services;

namespace WinStickies.Interop.Context;

/// <summary>
/// Event-driven Win32 watcher using SetWinEventHook (0% idle CPU).
/// Emits ActiveContext snapshots whenever the user switches apps, files, or browser tabs.
/// </summary>
public sealed class ForegroundWindowWatcher : IDisposable
{
    private const int ObjIdWindow = 0;
    private const int DebounceMilliseconds = 160;

    private readonly uint _ownProcessId = (uint)Environment.ProcessId;
    private readonly WINEVENTPROC _winEventDelegate;
    private readonly object _sync = new();
    private HWINEVENTHOOK _foregroundHook;
    private HWINEVENTHOOK _nameChangeHook;
    private CancellationTokenSource? _debounceCts;
    private ActiveContext? _lastEmittedContext;
    private bool _disposed;

    public event EventHandler<ActiveContext>? ActiveContextChanged;

    public bool IsPaused { get; set; }

    /// <summary>
    /// Optional privacy predicate. When it returns <c>true</c> for a captured context,
    /// the sensitive context is suppressed and <see cref="ActiveContext.Empty"/> is emitted instead.
    /// </summary>
    public Func<ActiveContext, bool>? ExclusionFilter { get; set; }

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
    }

    public ActiveContext CaptureCurrentForeground()
    {
        var hwnd = PInvoke.GetForegroundWindow();
        var ctx = InspectWindow(hwnd);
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

        _ = Task.Run(async () =>
        {
            try
            {
                await Task.Delay(DebounceMilliseconds, token);
                if (IsPaused || _disposed || token.IsCancellationRequested)
                {
                    return;
                }

                var rawCtx = InspectWindow(hwnd);
                if (rawCtx.IsEmpty)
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
            catch (OperationCanceledException)
            {
            }
            catch (Exception ex)
            {
                Debug.WriteLine($"[ForegroundWindowWatcher] {ex.Message}");
            }
        }, token);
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

    private unsafe ActiveContext InspectWindow(HWND hwnd)
    {
        if (hwnd == HWND.Null)
        {
            return ActiveContext.Empty;
        }

        uint pid = 0;
        PInvoke.GetWindowThreadProcessId(hwnd, &pid);
        if (pid == 0 || pid == _ownProcessId)
        {
            return ActiveContext.Empty;
        }

        var title = ReadWindowTitle(hwnd);
        var exePath = ReadExecutablePath(pid);
        var processName = !string.IsNullOrWhiteSpace(exePath)
            ? Path.GetFileNameWithoutExtension(exePath)
            : TryReadProcessName(pid);

        var url = BrowserUrlExtractor.TryExtractUrl((IntPtr)hwnd.Value, processName);
        var domain = ContextMatcher.ExtractDomain(url);
        var filePath = BrowserUrlExtractor.TryExtractFileHint(title, processName);

        return new ActiveContext(
            ProcessName: processName,
            ExecutablePath: exePath,
            WindowTitle: title,
            Url: url,
            Domain: domain,
            FilePath: filePath,
            CapturedAtUtc: DateTime.UtcNow);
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
