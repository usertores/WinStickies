using WinStickies.Core.Models;
using WinStickies.Core.Persistence;
using WinStickies.Interop.SystemIntegration;
using WinStickies.Interop.Windowing;

namespace WinStickies.App.Services;

/// <summary>
/// Manages loading, saving, resolving effective Windows theme/backdrop, and startup registration.
/// </summary>
public sealed class AppSettingsService
{
    private readonly SettingsRepository _repository;

    public AppSettings Current { get; private set; }

    public event EventHandler<AppSettings>? SettingsChanged;

    public AppSettingsService(SettingsRepository repository)
    {
        _repository = repository ?? throw new ArgumentNullException(nameof(repository));
        Current = AppSettings.LoadFrom(_repository);
        Current.StartWithWindows = StartupRegistrationHelper.IsEnabled();
    }

    public AppSettings Load()
    {
        var loaded = AppSettings.LoadFrom(_repository);
        loaded.StartWithWindows = StartupRegistrationHelper.IsEnabled();
        Current = loaded;
        return loaded.Clone();
    }

    public void Save(AppSettings settings)
    {
        ArgumentNullException.ThrowIfNull(settings);

        var normalized = settings.Clone();
        normalized.ThemeMode = AppSettings.NormalizeThemeMode(normalized.ThemeMode);
        normalized.BackdropKind = AppSettings.NormalizeBackdropKind(normalized.BackdropKind);
        normalized.SnapThresholdDip = Math.Clamp(
            normalized.SnapThresholdDip,
            AppSettings.MinSnapThresholdDip,
            AppSettings.MaxSnapThresholdDip);

        normalized.SaveTo(_repository);

        try
        {
            StartupRegistrationHelper.SetEnabled(normalized.StartWithWindows);
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine($"[AppSettingsService] Failed to update startup registration: {ex.Message}");
            normalized.StartWithWindows = StartupRegistrationHelper.IsEnabled();
        }

        Current = normalized;
        SettingsChanged?.Invoke(this, Current.Clone());
    }

    public bool ResolveEffectiveDarkTheme() =>
        AppSettings.NormalizeThemeMode(Current.ThemeMode) switch
        {
            "dark" => true,
            "light" => false,
            _ => DwmHelper.IsWindowsDarkTheme()
        };

    public WindowBackdropKind ResolveEffectiveBackdrop()
    {
        if (!DwmHelper.IsTransparencyEnabled())
        {
            return WindowBackdropKind.None;
        }

        return AppSettings.NormalizeBackdropKind(Current.BackdropKind) switch
        {
            "mica" => WindowBackdropKind.Mica,
            "acrylic" => WindowBackdropKind.Acrylic,
            "none" => WindowBackdropKind.None,
            _ => WindowBackdropKind.Mica
        };
    }
}
