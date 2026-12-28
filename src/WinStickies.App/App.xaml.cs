using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Threading;
using Microsoft.Win32;
using WinStickies.App.Services;
using WinStickies.App.Views;
using WinStickies.Core.Models;
using WinStickies.Core.Persistence;
using WinStickies.Core.Services;
using WinStickies.Interop.Context;
using WinStickies.Interop.Input;

namespace WinStickies.App;

public partial class App : System.Windows.Application
{
    private const string ShowHubEventName = "WinStickies_ShowHub_Event";

    private Mutex? _singleInstanceMutex;
    private EventWaitHandle? _showHubEvent;
    private CancellationTokenSource? _showHubListenerCts;
    private Thread? _showHubListenerThread;
    private TrayService? _trayService;
    private ForegroundWindowWatcher? _contextWatcher;
    private GlobalHotkeyService? _hotkeyService;
    private NoteWindowManager? _windowManager;
    private HubWindow? _hubWindow;
    private ContextToastWindow? _contextToastWindow;
    private SettingsWindow? _settingsWindow;
    private AppSettingsService? _settingsService;
    private PrivacyFilter? _privacyFilter;
    private readonly ContextMatcher _contextMatcher = new();
    private readonly List<int> _registeredHotkeyIds = [];
    private readonly List<string> _failedHotkeys = [];
    private bool _isExiting;
    private bool _systemEventsSubscribed;

    public IReadOnlyList<string> FailedHotkeys => _failedHotkeys;

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);

        DispatcherUnhandledException += OnDispatcherUnhandledException;
        AppDomain.CurrentDomain.UnhandledException += OnCurrentDomainUnhandledException;
        TaskScheduler.UnobservedTaskException += OnUnobservedTaskException;

        _singleInstanceMutex = new Mutex(true, "WinStickies_SingleInstance_Mutex", out var isNew);
        if (!isNew)
        {
            SignalExistingInstanceToShowHub();
            Shutdown();
            return;
        }

        var db = new DatabaseInitializer();
        db.Initialize();

        var repository = new NoteRepository(db);
        var attachmentRepository = new AttachmentRepository(db);
        var settingsRepository = new SettingsRepository(db);

        _settingsService = new AppSettingsService(settingsRepository);
        var settings = _settingsService.Load();

        _privacyFilter = new PrivacyFilter(
            PrivacyFilter.ParseList(settings.ExcludedAppsRaw),
            PrivacyFilter.ParseList(settings.ExcludedDomainsRaw),
            settings.IgnorePrivateBrowsing);

        var sharedWebViewEnv = new SharedWebViewEnvironment(db.AttachmentsDirectory);

        _windowManager = new NoteWindowManager(
            repository,
            sharedWebViewEnv,
            attachmentRepository,
            db.AttachmentsDirectory);
        _windowManager.UpdateSnapThreshold(settings.SnapThresholdDip);
        _windowManager.AutoCaptureSource = settings.AutoCaptureSource;

        _hubWindow = new HubWindow(_windowManager, _settingsService);
        _hubWindow.ExitAppRequested += (_, _) => Dispatcher.Invoke(ExitApplication);
        _hubWindow.SettingsRequested += (_, _) => Dispatcher.Invoke(OpenSettingsWindow);
        _hubWindow.ApplySystemTheme(
            _settingsService.ResolveEffectiveDarkTheme(),
            _settingsService.ResolveEffectiveBackdrop());

        _contextToastWindow = new ContextToastWindow();
        _contextToastWindow.OpenNoteRequested += (_, note) => Dispatcher.Invoke(() => _windowManager.OpenOrFocusNote(note));
        _contextToastWindow.OpenHubRequested += (_, _) => Dispatcher.Invoke(() => _hubWindow.ShowAndActivate());

        _contextWatcher = new ForegroundWindowWatcher
        {
            ExclusionFilter = _privacyFilter.IsExcluded,
            HasExcludedDomainsProvider = () => !string.IsNullOrWhiteSpace(_settingsService?.Current.ExcludedDomainsRaw)
        };
        _contextWatcher.ActiveContextChanged += OnActiveContextChanged;

        _windowManager.OpenAppsProvider = () => _contextWatcher?.GetOpenApplications() ?? [];
        _windowManager.ForegroundContextProvider = () => _contextWatcher?.CaptureCurrentForeground() ?? ActiveContext.Empty;
        _windowManager.ShowHubRequested += (_, _) => Dispatcher.Invoke(() => _hubWindow.ShowAndActivate());

        _contextWatcher.Start();

        _trayService = new TrayService(_settingsService.ResolveEffectiveDarkTheme);
        _trayService.NewNoteRequested += (_, _) => Dispatcher.Invoke(() => _windowManager.CreateNewNote());
        _trayService.ToggleHubRequested += (_, _) => Dispatcher.Invoke(() => _hubWindow.ToggleVisibility());
        _trayService.ContextPauseToggled += (_, paused) => Dispatcher.Invoke(() =>
        {
            if (_contextWatcher is not null)
            {
                _contextWatcher.IsPaused = paused;
            }
            if (paused)
            {
                _contextToastWindow?.HideToast();
                _trayService?.UpdateContextIndicator(0, null);
                _windowManager?.SetLastExternalContext(ActiveContext.Empty);
                _hubWindow?.UpdateActiveContext(ActiveContext.Empty);
            }
        });
        _trayService.SettingsRequested += (_, _) => Dispatcher.Invoke(OpenSettingsWindow);
        _trayService.ExitRequested += (_, _) => Dispatcher.Invoke(ExitApplication);

        _hotkeyService = new GlobalHotkeyService();
        RegisterHotkeys(settings);

        _settingsService.SettingsChanged += (_, updated) => Dispatcher.Invoke(() => ApplyUpdatedSettings(updated));

        SystemEvents.UserPreferenceChanged += OnUserPreferenceChanged;
        _systemEventsSubscribed = true;

        StartShowHubListener();

        _windowManager.RestoreOpenNotes();
        _hubWindow.RefreshView();
        _hubWindow.Show();
    }

    private void ExitApplication()
    {
        if (_isExiting)
        {
            return;
        }

        _isExiting = true;

        try
        {
            _settingsWindow?.Close();
            _contextToastWindow?.Close();
            _windowManager?.CloseAllWindows();
            _hubWindow?.CloseForShutdown();
        }
        catch (Exception ex)
        {
            LogUnhandledException("ExitApplication", ex);
        }

        Shutdown();
    }

    protected override void OnSessionEnding(SessionEndingCancelEventArgs e)
    {
        ExitApplication();
        base.OnSessionEnding(e);
    }

    private void OnActiveContextChanged(object? sender, ActiveContext ctx)
    {
        if (_isExiting || _hubWindow is null || _windowManager is null || _settingsService is null)
        {
            return;
        }

        try
        {
            Dispatcher.Invoke(() =>
            {
                if (_isExiting || _hubWindow is null || _windowManager is null || _settingsService is null)
                {
                    return;
                }

                // Always update LastExternalContext (including ActiveContext.Empty for excluded apps/domains).
                // HubWindow receives the update once via LastExternalContextChanged.
                _windowManager.SetLastExternalContext(ctx);

                if (ctx.IsEmpty)
                {
                    _trayService?.UpdateContextIndicator(0, null);
                    _contextToastWindow?.HideToast();
                    return;
                }

                var matches = _contextMatcher.MatchNotes(_windowManager.GetAllNotes(), ctx)
                    .Select(m => m.Note)
                    .ToList();

                var label = !string.IsNullOrWhiteSpace(ctx.Domain) ? ctx.Domain : ctx.ProcessName;
                _trayService?.UpdateContextIndicator(matches.Count, label);

                var isHubHiddenOrMinimized = !_hubWindow.IsVisible || _hubWindow.WindowState == WindowState.Minimized;
                if (matches.Count > 0 && isHubHiddenOrMinimized && _settingsService.Current.ShowContextToast)
                {
                    _contextToastWindow?.ShowSuggestions(
                        ctx,
                        matches,
                        _settingsService.ResolveEffectiveDarkTheme());
                }
                else if (matches.Count == 0)
                {
                    _contextToastWindow?.HideToast();
                }
            });
        }
        catch (TaskCanceledException)
        {
        }
        catch (OperationCanceledException)
        {
        }
    }

    private void OnUserPreferenceChanged(object? sender, UserPreferenceChangedEventArgs e)
    {
        if (e.Category != UserPreferenceCategory.General || _isExiting)
        {
            return;
        }

        try
        {
            Dispatcher.BeginInvoke(() =>
            {
                if (_isExiting || _settingsService is null)
                {
                    return;
                }

                var isDark = _settingsService.ResolveEffectiveDarkTheme();
                var backdrop = _settingsService.ResolveEffectiveBackdrop();

                _hubWindow?.ApplySystemTheme(isDark, backdrop);
                _settingsWindow?.RefreshSystemTheme();
            });
        }
        catch
        {
            // Ignore shutdown races
        }
    }

    private void ApplyUpdatedSettings(AppSettings updated)
    {
        _privacyFilter?.UpdateRules(
            PrivacyFilter.ParseList(updated.ExcludedAppsRaw),
            PrivacyFilter.ParseList(updated.ExcludedDomainsRaw),
            updated.IgnorePrivateBrowsing);

        _windowManager?.UpdateSnapThreshold(updated.SnapThresholdDip);
        if (_windowManager is not null)
        {
            _windowManager.AutoCaptureSource = updated.AutoCaptureSource;
        }

        if (_settingsService is not null)
        {
            _hubWindow?.ApplySystemTheme(
                _settingsService.ResolveEffectiveDarkTheme(),
                _settingsService.ResolveEffectiveBackdrop());
        }

        if (!updated.ShowContextToast)
        {
            _contextToastWindow?.HideToast();
        }

        RegisterHotkeys(updated);
        _settingsWindow?.SetFailedHotkeys(_failedHotkeys);
    }

    private void RegisterHotkeys(AppSettings settings)
    {
        if (_hotkeyService is null || _windowManager is null || _hubWindow is null)
        {
            return;
        }

        foreach (var id in _registeredHotkeyIds)
        {
            _hotkeyService.Unregister(id);
        }
        _registeredHotkeyIds.Clear();
        _failedHotkeys.Clear();

        TryRegisterHotkey("New note", settings.HotkeyNewNote, () =>
            Dispatcher.Invoke(() => _windowManager.CreateNewNote()));
        TryRegisterHotkey("Show or hide Hub", settings.HotkeyToggleHub, () =>
            Dispatcher.Invoke(() => _hubWindow.ToggleVisibility()));
        TryRegisterHotkey("Bring all notes to front", settings.HotkeyBringAllToFront, () =>
            Dispatcher.Invoke(() => _windowManager.BringAllOpenNotesToFront()));
        TryRegisterHotkey("New contextual note", settings.HotkeyNewContextNote, () =>
            Dispatcher.Invoke(() => _windowManager.CreateNoteLinkedToCurrentContext()));
        TryRegisterHotkey("Collapse or expand active note", settings.HotkeyToggleCollapseActive, () =>
            Dispatcher.Invoke(() => _windowManager.ToggleCollapseActiveNote()));
    }

    private bool TryRegisterHotkey(string label, string spec, Action callback)
    {
        if (_hotkeyService is null || string.IsNullOrWhiteSpace(spec))
        {
            return true;
        }

        var trimmedSpec = spec.Trim();
        if (!AppSettings.TryParseHotkey(trimmedSpec, out var mods, out var vk))
        {
            _failedHotkeys.Add($"{label} ({trimmedSpec})");
            return false;
        }

        var id = _hotkeyService.Register((HotkeyModifiers)mods, vk, callback);
        if (id.HasValue)
        {
            _registeredHotkeyIds.Add(id.Value);
            return true;
        }

        _failedHotkeys.Add($"{label} ({trimmedSpec})");
        return false;
    }

    private void OpenSettingsWindow()
    {
        if (_settingsService is null)
        {
            return;
        }

        if (_settingsWindow is not null)
        {
            if (_settingsWindow.WindowState == WindowState.Minimized)
            {
                _settingsWindow.WindowState = WindowState.Normal;
            }
            _settingsWindow.SetFailedHotkeys(_failedHotkeys);
            _settingsWindow.Activate();
            return;
        }

        _settingsWindow = new SettingsWindow(_settingsService, _failedHotkeys);
        _settingsWindow.Closed += (_, _) => _settingsWindow = null;
        _settingsWindow.Show();
        _settingsWindow.Activate();
    }

    private static void SignalExistingInstanceToShowHub()
    {
        try
        {
            using var existingEvent = EventWaitHandle.OpenExisting(ShowHubEventName);
            existingEvent.Set();
        }
        catch (Exception ex)
        {
            Debug.WriteLine($"[App] Failed to signal existing instance: {ex.Message}");
        }
    }

    private void StartShowHubListener()
    {
        try
        {
            _showHubEvent = new EventWaitHandle(false, EventResetMode.AutoReset, ShowHubEventName);
            _showHubListenerCts = new CancellationTokenSource();
            var token = _showHubListenerCts.Token;
            var waitHandles = new WaitHandle[] { _showHubEvent, token.WaitHandle };

            _showHubListenerThread = new Thread(() =>
            {
                try
                {
                    while (!token.IsCancellationRequested)
                    {
                        var signaled = WaitHandle.WaitAny(waitHandles);
                        if (signaled != 0 || token.IsCancellationRequested)
                        {
                            break;
                        }

                        try
                        {
                            Dispatcher.BeginInvoke(() =>
                            {
                                if (!_isExiting)
                                {
                                    _hubWindow?.ShowAndActivate();
                                }
                            });
                        }
                        catch
                        {
                            break;
                        }
                    }
                }
                catch (ObjectDisposedException)
                {
                }
                catch (Exception ex)
                {
                    Debug.WriteLine($"[App] ShowHub listener error: {ex.Message}");
                }
            })
            {
                IsBackground = true,
                Name = "WinStickies.ShowHubListener"
            };
            _showHubListenerThread.Start();
        }
        catch (Exception ex)
        {
            Debug.WriteLine($"[App] Failed to start ShowHub listener: {ex.Message}");
        }
    }

    private void StopShowHubListener()
    {
        try
        {
            _showHubListenerCts?.Cancel();
            _showHubListenerThread?.Join(200);
        }
        catch
        {
            // Ignore teardown errors
        }
        finally
        {
            _showHubListenerThread = null;
            _showHubListenerCts?.Dispose();
            _showHubListenerCts = null;
            _showHubEvent?.Dispose();
            _showHubEvent = null;
        }
    }

    private void OnDispatcherUnhandledException(object sender, DispatcherUnhandledExceptionEventArgs e)
    {
        LogUnhandledException("DispatcherUnhandledException", e.Exception);

        if (e.Exception is not OutOfMemoryException and not StackOverflowException and not AccessViolationException)
        {
            e.Handled = true;
        }
    }

    private static void OnCurrentDomainUnhandledException(object? sender, UnhandledExceptionEventArgs e)
    {
        if (e.ExceptionObject is Exception ex)
        {
            LogUnhandledException("AppDomain.UnhandledException", ex);
        }
    }

    private static void OnUnobservedTaskException(object? sender, UnobservedTaskExceptionEventArgs e)
    {
        LogUnhandledException("TaskScheduler.UnobservedTaskException", e.Exception);
        e.SetObserved();
    }

    private static void LogUnhandledException(string source, Exception exception)
    {
        try
        {
            var appDataDir = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                "WinStickies");
            Directory.CreateDirectory(appDataDir);

            var logPath = Path.Combine(appDataDir, "crash.log");
            var entry = $"[{DateTime.UtcNow:O}] [{source}] {exception}{Environment.NewLine}{new string('-', 80)}{Environment.NewLine}";
            File.AppendAllText(logPath, entry);
        }
        catch
        {
            // Never throw while logging crashes
        }

        Debug.WriteLine($"[{source}] {exception}");
    }

    protected override void OnExit(ExitEventArgs e)
    {
        DispatcherUnhandledException -= OnDispatcherUnhandledException;
        AppDomain.CurrentDomain.UnhandledException -= OnCurrentDomainUnhandledException;
        TaskScheduler.UnobservedTaskException -= OnUnobservedTaskException;

        if (_systemEventsSubscribed)
        {
            SystemEvents.UserPreferenceChanged -= OnUserPreferenceChanged;
            _systemEventsSubscribed = false;
        }

        StopShowHubListener();

        if (!_isExiting)
        {
            _isExiting = true;
            _settingsWindow?.Close();
            _contextToastWindow?.Close();
            _windowManager?.CloseAllWindows();
            _hubWindow?.CloseForShutdown();
        }

        _hotkeyService?.Dispose();
        _contextWatcher?.Dispose();
        _trayService?.Dispose();
        _singleInstanceMutex?.Dispose();
        base.OnExit(e);
    }
}
