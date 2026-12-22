using System.Globalization;
using WinStickies.Core.Persistence;

namespace WinStickies.Core.Models;

/// <summary>
/// Pure application settings model persisted via <see cref="SettingsRepository"/>.
/// </summary>
public sealed class AppSettings
{
    public const string DefaultThemeMode = "auto";
    public const string DefaultBackdropKind = "mica";
    public const int MinSnapThresholdDip = 4;
    public const int MaxSnapThresholdDip = 32;
    public const int DefaultSnapThresholdDip = 12;
    public const bool DefaultShowContextToast = true;
    public const bool DefaultAutoCaptureSource = true;
    public const bool DefaultHubDocked = false;
    public const double MinHubDockedWidth = 300;
    public const double MaxHubDockedWidth = 1200;
    public const double DefaultHubDockedWidth = 360;
    public const bool DefaultIgnorePrivateBrowsing = true;
    public const string DefaultExcludedAppsRaw = "1password, keepass, keepassxc, bitwarden";
    public const string DefaultExcludedDomainsRaw = "";
    public const bool DefaultStartWithWindows = false;

    public const string DefaultHotkeyNewNote = "Win+Alt+N";
    public const string DefaultHotkeyToggleHub = "Win+Alt+H";
    public const string DefaultHotkeyBringAllToFront = "Win+Alt+Space";
    public const string DefaultHotkeyNewContextNote = "Win+Alt+L";
    public const string DefaultHotkeyToggleCollapseActive = "Win+Alt+C";

    public const string KeyThemeMode = "theme_mode";
    public const string KeyBackdropKind = "backdrop_kind";
    public const string KeySnapThresholdDip = "snap_threshold_dip";
    public const string KeyShowContextToast = "show_context_toast";
    public const string KeyAutoCaptureSource = "auto_capture_source";
    public const string KeyHubDocked = "hub_docked";
    public const string KeyHubDockedWidth = "hub_docked_width";
    public const string KeyIgnorePrivateBrowsing = "ignore_private_browsing";
    public const string KeyExcludedApps = "excluded_apps";
    public const string KeyExcludedDomains = "excluded_domains";
    public const string KeyStartWithWindows = "start_with_windows";
    public const string KeyHotkeyNewNote = "hotkey_new_note";
    public const string KeyHotkeyToggleHub = "hotkey_toggle_hub";
    public const string KeyHotkeyBringAllToFront = "hotkey_bring_all_to_front";
    public const string KeyHotkeyNewContextNote = "hotkey_new_context_note";
    public const string KeyHotkeyToggleCollapseActive = "hotkey_toggle_collapse_active";

    private const uint ModAlt = 0x0001;
    private const uint ModControl = 0x0002;
    private const uint ModShift = 0x0004;
    private const uint ModWin = 0x0008;
    private const uint VkSpace = 0x20;
    private const uint VkF1 = 0x70;

    private int _snapThresholdDip = DefaultSnapThresholdDip;
    private double _hubDockedWidth = DefaultHubDockedWidth;

    public string ThemeMode { get; set; } = DefaultThemeMode;

    public string BackdropKind { get; set; } = DefaultBackdropKind;

    public int SnapThresholdDip
    {
        get => _snapThresholdDip;
        set => _snapThresholdDip = Math.Clamp(value, MinSnapThresholdDip, MaxSnapThresholdDip);
    }

    public bool ShowContextToast { get; set; } = DefaultShowContextToast;

    public bool AutoCaptureSource { get; set; } = DefaultAutoCaptureSource;

    public bool HubDocked { get; set; } = DefaultHubDocked;

    public double HubDockedWidth
    {
        get => _hubDockedWidth;
        set => _hubDockedWidth = double.IsFinite(value)
            ? Math.Clamp(value, MinHubDockedWidth, MaxHubDockedWidth)
            : DefaultHubDockedWidth;
    }

    public bool IgnorePrivateBrowsing { get; set; } = DefaultIgnorePrivateBrowsing;

    public string ExcludedAppsRaw { get; set; } = DefaultExcludedAppsRaw;

    public string ExcludedDomainsRaw { get; set; } = DefaultExcludedDomainsRaw;

    public bool StartWithWindows { get; set; } = DefaultStartWithWindows;

    public string HotkeyNewNote { get; set; } = DefaultHotkeyNewNote;

    public string HotkeyToggleHub { get; set; } = DefaultHotkeyToggleHub;

    public string HotkeyBringAllToFront { get; set; } = DefaultHotkeyBringAllToFront;

    public string HotkeyNewContextNote { get; set; } = DefaultHotkeyNewContextNote;

    public string HotkeyToggleCollapseActive { get; set; } = DefaultHotkeyToggleCollapseActive;

    public static AppSettings LoadFrom(SettingsRepository repo)
    {
        ArgumentNullException.ThrowIfNull(repo);
        return FromDictionary(repo.GetAll());
    }

    public static AppSettings FromDictionary(IReadOnlyDictionary<string, string> values)
    {
        ArgumentNullException.ThrowIfNull(values);

        var settings = new AppSettings
        {
            ThemeMode = NormalizeThemeMode(GetString(values, KeyThemeMode, DefaultThemeMode)),
            BackdropKind = NormalizeBackdropKind(GetString(values, KeyBackdropKind, DefaultBackdropKind)),
            SnapThresholdDip = ParseInt(values, KeySnapThresholdDip, DefaultSnapThresholdDip),
            ShowContextToast = ParseBool(values, KeyShowContextToast, DefaultShowContextToast),
            AutoCaptureSource = ParseBool(values, KeyAutoCaptureSource, DefaultAutoCaptureSource),
            HubDocked = ParseBool(values, KeyHubDocked, DefaultHubDocked),
            HubDockedWidth = ParseDouble(values, KeyHubDockedWidth, DefaultHubDockedWidth),
            IgnorePrivateBrowsing = ParseBool(values, KeyIgnorePrivateBrowsing, DefaultIgnorePrivateBrowsing),
            ExcludedAppsRaw = values.TryGetValue(KeyExcludedApps, out var excludedApps)
                ? excludedApps
                : DefaultExcludedAppsRaw,
            ExcludedDomainsRaw = values.TryGetValue(KeyExcludedDomains, out var excludedDomains)
                ? excludedDomains
                : DefaultExcludedDomainsRaw,
            StartWithWindows = ParseBool(values, KeyStartWithWindows, DefaultStartWithWindows),
            HotkeyNewNote = GetNonEmptyOrDefault(values, KeyHotkeyNewNote, DefaultHotkeyNewNote),
            HotkeyToggleHub = GetNonEmptyOrDefault(values, KeyHotkeyToggleHub, DefaultHotkeyToggleHub),
            HotkeyBringAllToFront = GetNonEmptyOrDefault(values, KeyHotkeyBringAllToFront, DefaultHotkeyBringAllToFront),
            HotkeyNewContextNote = GetNonEmptyOrDefault(values, KeyHotkeyNewContextNote, DefaultHotkeyNewContextNote),
            HotkeyToggleCollapseActive = GetNonEmptyOrDefault(values, KeyHotkeyToggleCollapseActive, DefaultHotkeyToggleCollapseActive)
        };

        return settings;
    }

    public void SaveTo(SettingsRepository repo)
    {
        ArgumentNullException.ThrowIfNull(repo);

        foreach (var (key, value) in ToDictionary())
        {
            repo.Set(key, value);
        }
    }

    public Dictionary<string, string> ToDictionary() =>
        new(StringComparer.Ordinal)
        {
            [KeyThemeMode] = NormalizeThemeMode(ThemeMode),
            [KeyBackdropKind] = NormalizeBackdropKind(BackdropKind),
            [KeySnapThresholdDip] = Math.Clamp(SnapThresholdDip, MinSnapThresholdDip, MaxSnapThresholdDip)
                .ToString(CultureInfo.InvariantCulture),
            [KeyShowContextToast] = ShowContextToast ? "true" : "false",
            [KeyAutoCaptureSource] = AutoCaptureSource ? "true" : "false",
            [KeyHubDocked] = HubDocked ? "true" : "false",
            [KeyHubDockedWidth] = Math.Clamp(
                    double.IsFinite(HubDockedWidth) ? HubDockedWidth : DefaultHubDockedWidth,
                    MinHubDockedWidth,
                    MaxHubDockedWidth)
                .ToString(CultureInfo.InvariantCulture),
            [KeyIgnorePrivateBrowsing] = IgnorePrivateBrowsing ? "true" : "false",
            [KeyExcludedApps] = ExcludedAppsRaw ?? string.Empty,
            [KeyExcludedDomains] = ExcludedDomainsRaw ?? string.Empty,
            [KeyStartWithWindows] = StartWithWindows ? "true" : "false",
            [KeyHotkeyNewNote] = string.IsNullOrWhiteSpace(HotkeyNewNote) ? DefaultHotkeyNewNote : HotkeyNewNote.Trim(),
            [KeyHotkeyToggleHub] = string.IsNullOrWhiteSpace(HotkeyToggleHub) ? DefaultHotkeyToggleHub : HotkeyToggleHub.Trim(),
            [KeyHotkeyBringAllToFront] = string.IsNullOrWhiteSpace(HotkeyBringAllToFront) ? DefaultHotkeyBringAllToFront : HotkeyBringAllToFront.Trim(),
            [KeyHotkeyNewContextNote] = string.IsNullOrWhiteSpace(HotkeyNewContextNote) ? DefaultHotkeyNewContextNote : HotkeyNewContextNote.Trim(),
            [KeyHotkeyToggleCollapseActive] = string.IsNullOrWhiteSpace(HotkeyToggleCollapseActive) ? DefaultHotkeyToggleCollapseActive : HotkeyToggleCollapseActive.Trim()
        };

    public AppSettings Clone() =>
        new()
        {
            ThemeMode = ThemeMode,
            BackdropKind = BackdropKind,
            SnapThresholdDip = SnapThresholdDip,
            ShowContextToast = ShowContextToast,
            AutoCaptureSource = AutoCaptureSource,
            HubDocked = HubDocked,
            HubDockedWidth = HubDockedWidth,
            IgnorePrivateBrowsing = IgnorePrivateBrowsing,
            ExcludedAppsRaw = ExcludedAppsRaw,
            ExcludedDomainsRaw = ExcludedDomainsRaw,
            StartWithWindows = StartWithWindows,
            HotkeyNewNote = HotkeyNewNote,
            HotkeyToggleHub = HotkeyToggleHub,
            HotkeyBringAllToFront = HotkeyBringAllToFront,
            HotkeyNewContextNote = HotkeyNewContextNote,
            HotkeyToggleCollapseActive = HotkeyToggleCollapseActive
        };

    public static string NormalizeThemeMode(string? value) =>
        value?.Trim().ToLowerInvariant() switch
        {
            "light" => "light",
            "dark" => "dark",
            _ => DefaultThemeMode
        };

    public static string NormalizeBackdropKind(string? value) =>
        value?.Trim().ToLowerInvariant() switch
        {
            "acrylic" => "acrylic",
            "none" => "none",
            _ => DefaultBackdropKind
        };

    /// <summary>
    /// Parses a human-readable hotkey specification (e.g. "Win+Alt+N", "Ctrl+Shift+F5", "Win+Alt+Space")
    /// into Win32 RegisterHotKey modifier flags and a virtual-key code.
    /// </summary>
    public static bool TryParseHotkey(string? spec, out uint modifiers, out uint virtualKey)
    {
        modifiers = 0;
        virtualKey = 0;

        if (string.IsNullOrWhiteSpace(spec))
        {
            return false;
        }

        var parts = spec.Split('+');
        uint parsedModifiers = 0;
        uint parsedKey = 0;
        bool hasKey = false;

        foreach (var rawPart in parts)
        {
            var token = rawPart.Trim();
            if (token.Length == 0)
            {
                return false;
            }

            switch (token.ToLowerInvariant())
            {
                case "win":
                    parsedModifiers |= ModWin;
                    continue;
                case "ctrl":
                case "control":
                    parsedModifiers |= ModControl;
                    continue;
                case "alt":
                    parsedModifiers |= ModAlt;
                    continue;
                case "shift":
                    parsedModifiers |= ModShift;
                    continue;
            }

            if (hasKey || !TryParseVirtualKey(token, out parsedKey))
            {
                return false;
            }

            hasKey = true;
        }

        if (parsedModifiers == 0 || !hasKey)
        {
            return false;
        }

        modifiers = parsedModifiers;
        virtualKey = parsedKey;
        return true;
    }

    private static bool TryParseVirtualKey(string token, out uint virtualKey)
    {
        virtualKey = 0;

        if (token.Length == 1)
        {
            var upper = char.ToUpperInvariant(token[0]);
            if (upper is >= 'A' and <= 'Z' || upper is >= '0' and <= '9')
            {
                virtualKey = upper;
                return true;
            }

            return false;
        }

        if (string.Equals(token, "Space", StringComparison.OrdinalIgnoreCase))
        {
            virtualKey = VkSpace;
            return true;
        }

        if (token.Length is 2 or 3 &&
            (token[0] == 'F' || token[0] == 'f') &&
            token[1] != '0' &&
            int.TryParse(token.AsSpan(1), NumberStyles.None, CultureInfo.InvariantCulture, out var fnNumber) &&
            fnNumber is >= 1 and <= 12)
        {
            virtualKey = VkF1 + (uint)(fnNumber - 1);
            return true;
        }

        return false;
    }

    private static string GetString(IReadOnlyDictionary<string, string> values, string key, string defaultValue) =>
        values.TryGetValue(key, out var raw) ? raw : defaultValue;

    private static string GetNonEmptyOrDefault(IReadOnlyDictionary<string, string> values, string key, string defaultValue) =>
        values.TryGetValue(key, out var raw) && !string.IsNullOrWhiteSpace(raw)
            ? raw.Trim()
            : defaultValue;

    private static int ParseInt(IReadOnlyDictionary<string, string> values, string key, int defaultValue) =>
        values.TryGetValue(key, out var raw) &&
        int.TryParse(raw.Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out var parsed)
            ? parsed
            : defaultValue;

    private static double ParseDouble(IReadOnlyDictionary<string, string> values, string key, double defaultValue) =>
        values.TryGetValue(key, out var raw) &&
        double.TryParse(raw.Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out var parsed) &&
        double.IsFinite(parsed)
            ? parsed
            : defaultValue;

    private static bool ParseBool(IReadOnlyDictionary<string, string> values, string key, bool defaultValue)
    {
        if (!values.TryGetValue(key, out var raw))
        {
            return defaultValue;
        }

        var trimmed = raw.Trim();
        if (bool.TryParse(trimmed, out var parsed))
        {
            return parsed;
        }

        return trimmed switch
        {
            "1" => true,
            "0" => false,
            _ => defaultValue
        };
    }
}
