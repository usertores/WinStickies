using WinStickies.Core.Models;
using WinStickies.Core.Persistence;

namespace WinStickies.Core.Tests;

public sealed class AppSettingsTests : IDisposable
{
    private readonly string _tempDir;
    private readonly DatabaseInitializer _db;
    private readonly SettingsRepository _settings;

    public AppSettingsTests()
    {
        _tempDir = Path.Combine(Path.GetTempPath(), "WinStickies_AppSettingsTests_" + Guid.NewGuid().ToString("N"));
        _db = new DatabaseInitializer(_tempDir);
        _db.Initialize();
        _settings = new SettingsRepository(_db);
    }

    public void Dispose()
    {
        DatabaseInitializer.ClearAllPools();
        if (Directory.Exists(_tempDir))
        {
            Directory.Delete(_tempDir, recursive: true);
        }
    }

    [Fact]
    public void Defaults_HaveExpectedValues()
    {
        var defaults = new AppSettings();

        Assert.Equal("auto", defaults.ThemeMode);
        Assert.Equal("mica", defaults.BackdropKind);
        Assert.Equal(12, defaults.SnapThresholdDip);
        Assert.True(defaults.ShowContextToast);
        Assert.True(defaults.AutoCaptureSource);
        Assert.False(defaults.HubDocked);
        Assert.Equal(360, defaults.HubDockedWidth);
        Assert.True(defaults.IgnorePrivateBrowsing);
        Assert.Equal("1password, keepass, keepassxc, bitwarden", defaults.ExcludedAppsRaw);
        Assert.Equal("", defaults.ExcludedDomainsRaw);
        Assert.False(defaults.StartWithWindows);
        Assert.Equal("Win+Alt+N", defaults.HotkeyNewNote);
        Assert.Equal("Win+Alt+H", defaults.HotkeyToggleHub);
        Assert.Equal("Win+Alt+Space", defaults.HotkeyBringAllToFront);
        Assert.Equal("Win+Alt+L", defaults.HotkeyNewContextNote);
        Assert.Equal("Win+Alt+C", defaults.HotkeyToggleCollapseActive);
    }

    [Fact]
    public void SaveToAndLoadFrom_RoundTripsAllSettings()
    {
        var original = new AppSettings
        {
            ThemeMode = "dark",
            BackdropKind = "acrylic",
            SnapThresholdDip = 20,
            ShowContextToast = false,
            AutoCaptureSource = false,
            HubDocked = true,
            HubDockedWidth = 420,
            IgnorePrivateBrowsing = false,
            ExcludedAppsRaw = "",
            ExcludedDomainsRaw = "banco.example, intranet.local",
            StartWithWindows = true,
            HotkeyNewNote = "Ctrl+Alt+N",
            HotkeyToggleHub = "Ctrl+Shift+H",
            HotkeyBringAllToFront = "Win+Shift+Space",
            HotkeyNewContextNote = "Alt+Shift+L",
            HotkeyToggleCollapseActive = "Ctrl+Shift+F5"
        };

        original.SaveTo(_settings);
        var loaded = AppSettings.LoadFrom(_settings);

        Assert.Equal("dark", loaded.ThemeMode);
        Assert.Equal("acrylic", loaded.BackdropKind);
        Assert.Equal(20, loaded.SnapThresholdDip);
        Assert.False(loaded.ShowContextToast);
        Assert.False(loaded.AutoCaptureSource);
        Assert.True(loaded.HubDocked);
        Assert.Equal(420, loaded.HubDockedWidth);
        Assert.False(loaded.IgnorePrivateBrowsing);
        Assert.Equal("", loaded.ExcludedAppsRaw);
        Assert.Equal("banco.example, intranet.local", loaded.ExcludedDomainsRaw);
        Assert.True(loaded.StartWithWindows);
        Assert.Equal("Ctrl+Alt+N", loaded.HotkeyNewNote);
        Assert.Equal("Ctrl+Shift+H", loaded.HotkeyToggleHub);
        Assert.Equal("Win+Shift+Space", loaded.HotkeyBringAllToFront);
        Assert.Equal("Alt+Shift+L", loaded.HotkeyNewContextNote);
        Assert.Equal("Ctrl+Shift+F5", loaded.HotkeyToggleCollapseActive);
    }

    [Theory]
    [InlineData(-10, 4)]
    [InlineData(0, 4)]
    [InlineData(3, 4)]
    [InlineData(4, 4)]
    [InlineData(16, 16)]
    [InlineData(32, 32)]
    [InlineData(33, 32)]
    [InlineData(999, 32)]
    public void SnapThresholdDip_ClampsToValidRange(int input, int expected)
    {
        var model = new AppSettings { SnapThresholdDip = input };
        Assert.Equal(expected, model.SnapThresholdDip);

        _settings.Set(AppSettings.KeySnapThresholdDip, input.ToString());
        var loaded = AppSettings.LoadFrom(_settings);
        Assert.Equal(expected, loaded.SnapThresholdDip);
    }

    [Fact]
    public void LoadFrom_NormalizesInvalidValuesAndBlankHotkeys()
    {
        _settings.Set(AppSettings.KeyThemeMode, "sepia");
        _settings.Set(AppSettings.KeyBackdropKind, "blur");
        _settings.Set(AppSettings.KeySnapThresholdDip, "not-a-number");
        _settings.Set(AppSettings.KeyHotkeyNewNote, "   ");
        _settings.Set(AppSettings.KeyShowContextToast, "0");
        _settings.Set(AppSettings.KeyAutoCaptureSource, "0");
        _settings.Set(AppSettings.KeyHubDocked, "1");
        _settings.Set(AppSettings.KeyHubDockedWidth, "not-a-double");
        _settings.Set(AppSettings.KeyIgnorePrivateBrowsing, "1");

        var loaded = AppSettings.LoadFrom(_settings);

        Assert.Equal("auto", loaded.ThemeMode);
        Assert.Equal("mica", loaded.BackdropKind);
        Assert.Equal(12, loaded.SnapThresholdDip);
        Assert.Equal("Win+Alt+N", loaded.HotkeyNewNote);
        Assert.False(loaded.ShowContextToast);
        Assert.False(loaded.AutoCaptureSource);
        Assert.True(loaded.HubDocked);
        Assert.Equal(360, loaded.HubDockedWidth);
        Assert.True(loaded.IgnorePrivateBrowsing);
    }

    [Theory]
    [InlineData(-50, 300)]
    [InlineData(200, 300)]
    [InlineData(300, 300)]
    [InlineData(420, 420)]
    [InlineData(1200, 1200)]
    [InlineData(5000, 1200)]
    public void HubDockedWidth_ClampsToValidRange(double input, double expected)
    {
        var model = new AppSettings { HubDockedWidth = input };
        Assert.Equal(expected, model.HubDockedWidth);

        _settings.Set(AppSettings.KeyHubDockedWidth, input.ToString(System.Globalization.CultureInfo.InvariantCulture));
        var loaded = AppSettings.LoadFrom(_settings);
        Assert.Equal(expected, loaded.HubDockedWidth);
    }

    [Theory]
    [InlineData("Win+Alt+N", 0x0008u | 0x0001u, 0x4Eu)]
    [InlineData("Ctrl+Shift+F5", 0x0002u | 0x0004u, 0x74u)]
    [InlineData("Win+Alt+Space", 0x0008u | 0x0001u, 0x20u)]
    [InlineData("Control+0", 0x0002u, 0x30u)]
    [InlineData("alt+shift+9", 0x0001u | 0x0004u, 0x39u)]
    [InlineData("win + alt + c", 0x0008u | 0x0001u, 0x43u)]
    [InlineData("Ctrl+F1", 0x0002u, 0x70u)]
    [InlineData("Ctrl+F12", 0x0002u, 0x7Bu)]
    public void TryParseHotkey_ValidSpecs_ReturnsExpectedValues(string spec, uint expectedModifiers, uint expectedVk)
    {
        var ok = AppSettings.TryParseHotkey(spec, out var modifiers, out var vk);

        Assert.True(ok);
        Assert.Equal(expectedModifiers, modifiers);
        Assert.Equal(expectedVk, vk);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("N")]
    [InlineData("Win+Alt")]
    [InlineData("Win+A+B")]
    [InlineData("Win++N")]
    [InlineData("+Win+N")]
    [InlineData("Win+N+")]
    [InlineData("Win+F0")]
    [InlineData("Win+F13")]
    [InlineData("Win+F01")]
    [InlineData("Super+N")]
    [InlineData("Win+Tab")]
    public void TryParseHotkey_InvalidSpecs_ReturnsFalse(string? spec)
    {
        var ok = AppSettings.TryParseHotkey(spec, out var modifiers, out var vk);

        Assert.False(ok);
        Assert.Equal(0u, modifiers);
        Assert.Equal(0u, vk);
    }

    [Fact]
    public void Clone_ReturnsIndependentCopy()
    {
        var original = new AppSettings
        {
            ThemeMode = "light",
            SnapThresholdDip = 10,
            AutoCaptureSource = true,
            HubDocked = false,
            HubDockedWidth = 360
        };
        var clone = original.Clone();
        clone.ThemeMode = "dark";
        clone.SnapThresholdDip = 28;
        clone.AutoCaptureSource = false;
        clone.HubDocked = true;
        clone.HubDockedWidth = 480;

        Assert.Equal("light", original.ThemeMode);
        Assert.Equal(10, original.SnapThresholdDip);
        Assert.True(original.AutoCaptureSource);
        Assert.False(original.HubDocked);
        Assert.Equal(360, original.HubDockedWidth);
    }
}
