using System.Diagnostics;
using System.Reflection;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using WinStickies.App.Services;
using WinStickies.Core.Models;
using WinStickies.Interop.Windowing;
using MediaColor = System.Windows.Media.Color;
using WpfComboBox = System.Windows.Controls.ComboBox;
using WpfTextBox = System.Windows.Controls.TextBox;

namespace WinStickies.App.Views;

/// <summary>
/// Native Windows 11 Fluent settings window for appearance, global hotkeys, context privacy, and startup.
/// </summary>
public partial class SettingsWindow : Window
{
    private const string PrivacyPolicyUrl = "https://winstickies.pages.dev/privacy";

    private readonly AppSettingsService _settingsService;
    private readonly bool _isReady;

    public AppSettings? SavedSettings { get; private set; }

    public SettingsWindow(AppSettingsService settingsService, IReadOnlyList<string>? failedHotkeys = null)
    {
        _settingsService = settingsService ?? throw new ArgumentNullException(nameof(settingsService));
        InitializeComponent();

        AppVersionText.Text = GetAppVersionLabel();
        LoadSettingsIntoControls(_settingsService.Load());
        SetFailedHotkeys(failedHotkeys);
        ApplyThemeResources(ResolveSelectedDarkTheme());
        _isReady = true;

        SourceInitialized += OnSourceInitialized;
        Loaded += (_, _) =>
        {
            var maxWorkHeight = SystemParameters.WorkArea.Height - 32;
            if (maxWorkHeight > MinHeight && Height > maxWorkHeight)
            {
                Height = maxWorkHeight;
            }
        };
    }

    public void SetFailedHotkeys(IReadOnlyList<string>? failedHotkeys)
    {
        if (!Dispatcher.CheckAccess())
        {
            Dispatcher.Invoke(() => SetFailedHotkeys(failedHotkeys));
            return;
        }

        if (failedHotkeys is null || failedHotkeys.Count == 0)
        {
            HotkeyWarningText.Text = string.Empty;
            HotkeyWarningBanner.Visibility = Visibility.Collapsed;
            return;
        }

        var list = string.Join(", ", failedHotkeys);
        HotkeyWarningText.Text = failedHotkeys.Count == 1
            ? $"Could not register the shortcut {list} because it is already in use by another app."
            : $"Could not register the following shortcuts because they are already in use by another app: {list}.";
        HotkeyWarningBanner.Visibility = Visibility.Visible;
    }

    public void RefreshSystemTheme()
    {
        if (!Dispatcher.CheckAccess())
        {
            Dispatcher.Invoke(RefreshSystemTheme);
            return;
        }

        var isDark = ResolveSelectedDarkTheme();
        ApplyThemeResources(isDark);
        ApplyWindowChromeEffects(isDark, ResolveSelectedBackdrop());
    }

    private void OnSourceInitialized(object? sender, EventArgs e)
    {
        DwmHelper.ApplyRoundedCorners(this, smallRadius: false);
        ApplyWindowChromeEffects(ResolveSelectedDarkTheme(), ResolveSelectedBackdrop());
    }

    private void LoadSettingsIntoControls(AppSettings settings)
    {
        SelectComboByTag(ThemeModeCombo, AppSettings.NormalizeThemeMode(settings.ThemeMode), AppSettings.DefaultThemeMode);
        SelectComboByTag(BackdropCombo, AppSettings.NormalizeBackdropKind(settings.BackdropKind), AppSettings.DefaultBackdropKind);

        SnapThresholdSlider.Value = Math.Clamp(settings.SnapThresholdDip, AppSettings.MinSnapThresholdDip, AppSettings.MaxSnapThresholdDip);
        UpdateSnapThresholdLabel((int)Math.Round(SnapThresholdSlider.Value));

        HotkeyNewNoteBox.Text = settings.HotkeyNewNote;
        HotkeyToggleHubBox.Text = settings.HotkeyToggleHub;
        HotkeyBringAllToFrontBox.Text = settings.HotkeyBringAllToFront;
        HotkeyNewContextNoteBox.Text = settings.HotkeyNewContextNote;
        HotkeyToggleCollapseActiveBox.Text = settings.HotkeyToggleCollapseActive;

        AutoCaptureSourceCheckBox.IsChecked = settings.AutoCaptureSource;
        ShowContextToastCheckBox.IsChecked = settings.ShowContextToast;
        IgnorePrivateBrowsingCheckBox.IsChecked = settings.IgnorePrivateBrowsing;
        ExcludedAppsBox.Text = settings.ExcludedAppsRaw;
        ExcludedDomainsBox.Text = settings.ExcludedDomainsRaw;
        StartWithWindowsCheckBox.IsChecked = settings.StartWithWindows;

        ValidateHotkeys();
    }

    private static void SelectComboByTag(WpfComboBox comboBox, string tag, string fallbackTag)
    {
        comboBox.SelectedValue = tag;
        if (comboBox.SelectedItem is null)
        {
            comboBox.SelectedValue = fallbackTag;
        }
    }

    private bool ResolveSelectedDarkTheme()
    {
        var mode = ThemeModeCombo.SelectedValue as string ?? _settingsService.Current.ThemeMode;
        return AppSettings.NormalizeThemeMode(mode) switch
        {
            "dark" => true,
            "light" => false,
            _ => DwmHelper.IsWindowsDarkTheme()
        };
    }

    private WindowBackdropKind ResolveSelectedBackdrop()
    {
        var kind = BackdropCombo.SelectedValue as string ?? _settingsService.Current.BackdropKind;
        return AppSettings.NormalizeBackdropKind(kind) switch
        {
            "mica" => WindowBackdropKind.Mica,
            "acrylic" => WindowBackdropKind.Acrylic,
            "none" => WindowBackdropKind.None,
            _ => WindowBackdropKind.Mica
        };
    }

    private void ApplyWindowChromeEffects(bool isDark, WindowBackdropKind backdrop)
    {
        DwmHelper.ApplyImmersiveDarkMode(this, isDark);
        _ = DwmHelper.ApplySystemBackdrop(this, backdrop);
    }

    private void ApplyThemeResources(bool isDark)
    {
        FluentThemeResources.Apply(Resources, isDark);

        if (isDark)
        {
            SetBrush("SettingsWindowBg", 0xFF, 0x20, 0x20, 0x20);
            SetBrush("SettingsWindowBorder", 0xFF, 0x3A, 0x3A, 0x3A);
            SetBrush("SettingsCardBg", 0xFF, 0x2B, 0x2B, 0x2B);
            SetBrush("SettingsCardBorder", 0xFF, 0x38, 0x38, 0x38);
            SetBrush("SettingsControlBg", 0xFF, 0x32, 0x32, 0x32);
            SetBrush("SettingsControlBorder", 0xFF, 0x48, 0x48, 0x48);
            SetBrush("SettingsControlHoverBorder", 0xFF, 0x5C, 0x5C, 0x5C);
            SetBrush("SettingsTextPrimary", 0xFF, 0xF5, 0xF5, 0xF5);
            SetBrush("SettingsTextSecondary", 0xFF, 0xC4, 0xC4, 0xC4);
            SetBrush("SettingsTextMuted", 0xFF, 0x9A, 0x9A, 0x9A);
            SetBrush("SettingsCaptionHover", 0x1A, 0xFF, 0xFF, 0xFF);
            SetBrush("SettingsCaptionPressed", 0x28, 0xFF, 0xFF, 0xFF);
            SetBrush("SettingsAccentBrush", 0xFF, 0x60, 0xCD, 0xFF);
            SetBrush("SettingsAccentHoverBrush", 0xFF, 0x74, 0xD4, 0xFF);
            SetBrush("SettingsAccentPressedBrush", 0xFF, 0x4C, 0xC2, 0xFF);
            SetBrush("SettingsAccentTextBrush", 0xFF, 0x00, 0x00, 0x00);
            SetBrush("SettingsSecondaryBtnBg", 0xFF, 0x34, 0x34, 0x34);
            SetBrush("SettingsSecondaryBtnHover", 0xFF, 0x3E, 0x3E, 0x3E);
            SetBrush("SettingsSecondaryBtnPressed", 0xFF, 0x2E, 0x2E, 0x2E);
            SetBrush("SettingsPopupBg", 0xFF, 0x2C, 0x2C, 0x2C);
            SetBrush("SettingsDivider", 0xFF, 0x36, 0x36, 0x36);
            SetBrush("SettingsErrorBg", 0xFF, 0x3F, 0x1F, 0x21);
            SetBrush("SettingsErrorBorder", 0xFF, 0x8E, 0x3A, 0x3E);
            SetBrush("SettingsErrorText", 0xFF, 0xFF, 0xB4, 0xAB);
            SetBrush("SettingsWarningBg", 0xFF, 0x43, 0x35, 0x19);
            SetBrush("SettingsWarningBorder", 0xFF, 0x7A, 0x5E, 0x24);
            SetBrush("SettingsWarningText", 0xFF, 0xFF, 0xE0, 0x82);
            SetBrush("SettingsWarningIcon", 0xFF, 0xFC, 0xE1, 0x00);
            SetBrush("SettingsInputErrorBorder", 0xFF, 0xFF, 0x6B, 0x6B);
            SetBrush("SettingsScrollThumb", 0x48, 0xFF, 0xFF, 0xFF);
            SetBrush("SettingsScrollThumbHover", 0x70, 0xFF, 0xFF, 0xFF);
        }
        else
        {
            SetBrush("SettingsWindowBg", 0xFF, 0xF3, 0xF3, 0xF3);
            SetBrush("SettingsWindowBorder", 0xFF, 0xDC, 0xDF, 0xE4);
            SetBrush("SettingsCardBg", 0xFF, 0xFF, 0xFF, 0xFF);
            SetBrush("SettingsCardBorder", 0xFF, 0xE5, 0xE7, 0xEB);
            SetBrush("SettingsControlBg", 0xFF, 0xFF, 0xFF, 0xFF);
            SetBrush("SettingsControlBorder", 0xFF, 0xD1, 0xD5, 0xDB);
            SetBrush("SettingsControlHoverBorder", 0xFF, 0xB6, 0xBD, 0xC8);
            SetBrush("SettingsTextPrimary", 0xFF, 0x1B, 0x1B, 0x1B);
            SetBrush("SettingsTextSecondary", 0xFF, 0x5F, 0x63, 0x68);
            SetBrush("SettingsTextMuted", 0xFF, 0x5E, 0x64, 0x6C);
            SetBrush("SettingsCaptionHover", 0x14, 0x00, 0x00, 0x00);
            SetBrush("SettingsCaptionPressed", 0x22, 0x00, 0x00, 0x00);
            SetBrush("SettingsAccentBrush", 0xFF, 0x00, 0x67, 0xC0);
            SetBrush("SettingsAccentHoverBrush", 0xFF, 0x19, 0x75, 0xC5);
            SetBrush("SettingsAccentPressedBrush", 0xFF, 0x00, 0x52, 0x9B);
            SetBrush("SettingsAccentTextBrush", 0xFF, 0xFF, 0xFF, 0xFF);
            SetBrush("SettingsSecondaryBtnBg", 0xFF, 0xFF, 0xFF, 0xFF);
            SetBrush("SettingsSecondaryBtnHover", 0xFF, 0xF7, 0xF8, 0xFA);
            SetBrush("SettingsSecondaryBtnPressed", 0xFF, 0xEC, 0xEE, 0xF2);
            SetBrush("SettingsPopupBg", 0xFF, 0xFF, 0xFF, 0xFF);
            SetBrush("SettingsDivider", 0xFF, 0xEC, 0xEE, 0xF2);
            SetBrush("SettingsErrorBg", 0xFF, 0xFD, 0xEC, 0xEC);
            SetBrush("SettingsErrorBorder", 0xFF, 0xF2, 0xB8, 0xB5);
            SetBrush("SettingsErrorText", 0xFF, 0x9F, 0x1D, 0x1D);
            SetBrush("SettingsWarningBg", 0xFF, 0xFF, 0xF4, 0xCE);
            SetBrush("SettingsWarningBorder", 0xFF, 0xE6, 0xC2, 0x60);
            SetBrush("SettingsWarningText", 0xFF, 0x6D, 0x4C, 0x00);
            SetBrush("SettingsWarningIcon", 0xFF, 0x9D, 0x5D, 0x00);
            SetBrush("SettingsInputErrorBorder", 0xFF, 0xC4, 0x2B, 0x1C);
            SetBrush("SettingsScrollThumb", 0x38, 0x00, 0x00, 0x00);
            SetBrush("SettingsScrollThumbHover", 0x60, 0x00, 0x00, 0x00);
        }
    }

    private void SetBrush(string key, byte a, byte r, byte g, byte b)
    {
        var brush = new SolidColorBrush(MediaColor.FromArgb(a, r, g, b));
        brush.Freeze();
        Resources[key] = brush;
    }

    private void UpdateSnapThresholdLabel(int value)
    {
        SnapThresholdValueText.Text = $"{value} px";
    }

    private bool ValidateHotkeys()
    {
        var fields = new (WpfTextBox Box, string Label)[]
        {
            (HotkeyNewNoteBox, "New note"),
            (HotkeyToggleHubBox, "Show or hide Hub"),
            (HotkeyBringAllToFrontBox, "Bring all notes to front"),
            (HotkeyNewContextNoteBox, "New contextual note"),
            (HotkeyToggleCollapseActiveBox, "Collapse or expand active note")
        };

        var errors = new List<string>();
        var seen = new Dictionary<(uint Modifiers, uint VirtualKey), (WpfTextBox Box, string Label)>();

        foreach (var (box, label) in fields)
        {
            box.Tag = null;
            if (!AppSettings.TryParseHotkey(box.Text, out var modifiers, out var vk))
            {
                box.Tag = "Invalid";
                errors.Add($"\"{label}\": invalid shortcut format.");
                continue;
            }

            if (seen.TryGetValue((modifiers, vk), out var conflict))
            {
                box.Tag = "Invalid";
                conflict.Box.Tag = "Invalid";
                errors.Add($"\"{label}\" and \"{conflict.Label}\" use the same shortcut.");
            }
            else
            {
                seen[(modifiers, vk)] = (box, label);
            }
        }

        if (errors.Count > 0)
        {
            HotkeyErrorText.Text = string.Join(" ", errors);
            HotkeyErrorBanner.Visibility = Visibility.Visible;
            return false;
        }

        HotkeyErrorText.Text = string.Empty;
        HotkeyErrorBanner.Visibility = Visibility.Collapsed;
        return true;
    }

    private void TitleBar_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (e.ButtonState == MouseButtonState.Pressed)
        {
            DragMove();
        }
    }

    private void CloseButton_Click(object sender, RoutedEventArgs e) =>
        CloseWithResult(false);

    private void ThemeModeCombo_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (!_isReady)
        {
            return;
        }

        var isDark = ResolveSelectedDarkTheme();
        ApplyThemeResources(isDark);
        DwmHelper.ApplyImmersiveDarkMode(this, isDark);
    }

    private void SnapThresholdSlider_ValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (SnapThresholdValueText is null)
        {
            return;
        }

        UpdateSnapThresholdLabel((int)Math.Round(e.NewValue));
    }

    private void HotkeyBox_TextChanged(object sender, TextChangedEventArgs e)
    {
        if (!_isReady)
        {
            return;
        }

        ValidateHotkeys();
    }

    private void ResetHotkeys_Click(object sender, RoutedEventArgs e)
    {
        HotkeyNewNoteBox.Text = AppSettings.DefaultHotkeyNewNote;
        HotkeyToggleHubBox.Text = AppSettings.DefaultHotkeyToggleHub;
        HotkeyBringAllToFrontBox.Text = AppSettings.DefaultHotkeyBringAllToFront;
        HotkeyNewContextNoteBox.Text = AppSettings.DefaultHotkeyNewContextNote;
        HotkeyToggleCollapseActiveBox.Text = AppSettings.DefaultHotkeyToggleCollapseActive;
        ValidateHotkeys();
    }

    private void PrivacyPolicyButton_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            Process.Start(new ProcessStartInfo(PrivacyPolicyUrl)
            {
                UseShellExecute = true
            });
        }
        catch (Exception ex)
        {
            Debug.WriteLine($"[SettingsWindow] Failed to open Privacy Policy URL: {ex.Message}");
        }
    }

    private static string GetAppVersionLabel()
    {
        var assembly = typeof(SettingsWindow).Assembly;
        var informational = assembly
            .GetCustomAttribute<AssemblyInformationalVersionAttribute>()?
            .InformationalVersion;

        if (!string.IsNullOrWhiteSpace(informational))
        {
            var plusIdx = informational.IndexOf('+');
            var clean = (plusIdx >= 0 ? informational[..plusIdx] : informational).Trim();
            if (!string.IsNullOrWhiteSpace(clean))
            {
                return $"WinStickies v{clean}";
            }
        }

        var version = assembly.GetName().Version;
        if (version is not null)
        {
            return $"WinStickies v{version.Major}.{version.Minor}.{Math.Max(0, version.Build)}";
        }

        return "WinStickies";
    }

    private void CancelButton_Click(object sender, RoutedEventArgs e) =>
        CloseWithResult(false);

    private void SaveButton_Click(object sender, RoutedEventArgs e)
    {
        if (!ValidateHotkeys())
        {
            HotkeyErrorBanner.BringIntoView();
            return;
        }

        var updated = _settingsService.Current.Clone();
        updated.ThemeMode = AppSettings.NormalizeThemeMode(ThemeModeCombo.SelectedValue as string);
        updated.BackdropKind = AppSettings.NormalizeBackdropKind(BackdropCombo.SelectedValue as string);
        updated.SnapThresholdDip = (int)Math.Round(SnapThresholdSlider.Value);
        updated.HotkeyNewNote = HotkeyNewNoteBox.Text.Trim();
        updated.HotkeyToggleHub = HotkeyToggleHubBox.Text.Trim();
        updated.HotkeyBringAllToFront = HotkeyBringAllToFrontBox.Text.Trim();
        updated.HotkeyNewContextNote = HotkeyNewContextNoteBox.Text.Trim();
        updated.HotkeyToggleCollapseActive = HotkeyToggleCollapseActiveBox.Text.Trim();
        updated.AutoCaptureSource = AutoCaptureSourceCheckBox.IsChecked == true;
        updated.ShowContextToast = ShowContextToastCheckBox.IsChecked == true;
        updated.IgnorePrivateBrowsing = IgnorePrivateBrowsingCheckBox.IsChecked == true;
        updated.ExcludedAppsRaw = ExcludedAppsBox.Text?.Trim() ?? string.Empty;
        updated.ExcludedDomainsRaw = ExcludedDomainsBox.Text?.Trim() ?? string.Empty;
        updated.StartWithWindows = StartWithWindowsCheckBox.IsChecked == true;

        _settingsService.Save(updated);
        SavedSettings = updated;
        CloseWithResult(true);
    }

    private void CloseWithResult(bool result)
    {
        try
        {
            DialogResult = result;
        }
        catch (InvalidOperationException)
        {
            Close();
        }
    }
}
