using System.Windows;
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
    private Mutex? _singleInstanceMutex;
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

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);

        _singleInstanceMutex = new Mutex(true, "WinStickies_SingleInstance_Mutex", out var isNew);
        if (!isNew)
        {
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

        _windowManager = new NoteWindowManager(repository, sharedWebViewEnv, attachmentRepository);
        _windowManager.UpdateSnapThreshold(settings.SnapThresholdDip);

        _hubWindow = new HubWindow(_windowManager);
        _hubWindow.ExitAppRequested += (_, _) => Dispatcher.Invoke(Shutdown);
        _hubWindow.SettingsRequested += (_, _) => Dispatcher.Invoke(OpenSettingsWindow);
        _hubWindow.ApplySystemTheme(
            _settingsService.ResolveEffectiveDarkTheme(),
            _settingsService.ResolveEffectiveBackdrop());

        _contextToastWindow = new ContextToastWindow();
        _contextToastWindow.OpenNoteRequested += (_, note) => Dispatcher.Invoke(() => _windowManager.OpenOrFocusNote(note));
        _contextToastWindow.OpenHubRequested += (_, _) => Dispatcher.Invoke(() => _hubWindow.ShowAndActivate());

        _contextWatcher = new ForegroundWindowWatcher
        {
            ExclusionFilter = _privacyFilter.IsExcluded
        };
        _contextWatcher.ActiveContextChanged += OnActiveContextChanged;

        _windowManager.OpenAppsProvider = () => _contextWatcher?.GetOpenApplications() ?? [];
        _windowManager.ForegroundContextProvider = () => _contextWatcher?.CaptureCurrentForeground() ?? ActiveContext.Empty;
        _windowManager.ShowHubRequested += (_, _) => Dispatcher.Invoke(() => _hubWindow.ShowAndActivate());

        _contextWatcher.Start();

        _trayService = new TrayService();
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
            }
        });
        _trayService.SettingsRequested += (_, _) => Dispatcher.Invoke(OpenSettingsWindow);
        _trayService.ExitRequested += (_, _) => Dispatcher.Invoke(Shutdown);

        _hotkeyService = new GlobalHotkeyService();
        RegisterHotkeys(settings);

        _settingsService.SettingsChanged += (_, updated) => Dispatcher.Invoke(() => ApplyUpdatedSettings(updated));

        _windowManager.RestoreOpenNotes();
        _hubWindow.RefreshView();
        _hubWindow.Show();
    }

    private void OnActiveContextChanged(object? sender, ActiveContext ctx)
    {
        if (_hubWindow is null || _windowManager is null || _settingsService is null)
        {
            return;
        }

        _hubWindow.UpdateActiveContext(ctx);

        Dispatcher.Invoke(() =>
        {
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

            if (matches.Count > 0 && !_hubWindow.IsVisible && _settingsService.Current.ShowContextToast)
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

    private void ApplyUpdatedSettings(AppSettings updated)
    {
        _privacyFilter?.UpdateRules(
            PrivacyFilter.ParseList(updated.ExcludedAppsRaw),
            PrivacyFilter.ParseList(updated.ExcludedDomainsRaw),
            updated.IgnorePrivateBrowsing);

        _windowManager?.UpdateSnapThreshold(updated.SnapThresholdDip);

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

        TryRegisterHotkey(settings.HotkeyNewNote, () =>
            Dispatcher.Invoke(() => _windowManager.CreateNewNote()));
        TryRegisterHotkey(settings.HotkeyToggleHub, () =>
            Dispatcher.Invoke(() => _hubWindow.ToggleVisibility()));
        TryRegisterHotkey(settings.HotkeyBringAllToFront, () =>
            Dispatcher.Invoke(() => _windowManager.BringAllOpenNotesToFront()));
        TryRegisterHotkey(settings.HotkeyNewContextNote, () =>
            Dispatcher.Invoke(() => _windowManager.CreateNoteLinkedToCurrentContext()));
        TryRegisterHotkey(settings.HotkeyToggleCollapseActive, () =>
            Dispatcher.Invoke(() => _windowManager.ToggleCollapseActiveNote()));
    }

    private void TryRegisterHotkey(string spec, Action callback)
    {
        if (_hotkeyService is null)
        {
            return;
        }

        if (!AppSettings.TryParseHotkey(spec, out var mods, out var vk))
        {
            return;
        }

        var id = _hotkeyService.Register((HotkeyModifiers)mods, vk, callback);
        if (id.HasValue)
        {
            _registeredHotkeyIds.Add(id.Value);
        }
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
            _settingsWindow.Activate();
            return;
        }

        _settingsWindow = new SettingsWindow(_settingsService);
        _settingsWindow.Closed += (_, _) => _settingsWindow = null;
        _settingsWindow.Show();
        _settingsWindow.Activate();
    }

    protected override void OnExit(ExitEventArgs e)
    {
        _settingsWindow?.Close();
        _contextToastWindow?.Close();
        _hotkeyService?.Dispose();
        _contextWatcher?.Dispose();
        _trayService?.Dispose();
        _windowManager?.CloseAllWindows();
        _hubWindow?.CloseForShutdown();
        _singleInstanceMutex?.Dispose();
        base.OnExit(e);
    }
}
