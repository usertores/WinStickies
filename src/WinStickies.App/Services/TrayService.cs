using System.Drawing;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Shapes;
using Microsoft.Win32;
using WinStickies.App.Controls;
using WinStickies.App.Views;
using WinStickies.Interop.Windowing;
using Color = System.Drawing.Color;
using Pen = System.Drawing.Pen;
using Size = System.Drawing.Size;
using WinForms = System.Windows.Forms;
using WpfContextMenu = System.Windows.Controls.ContextMenu;
using WpfMenuItem = System.Windows.Controls.MenuItem;
using WpfPath = System.Windows.Shapes.Path;

namespace WinStickies.App.Services;

public sealed class TrayService : IDisposable
{
    private const int MaxNotifyIconTextLength = 63;
    private const string DefaultTooltip = "WinStickies";
    private const string SettingsGlyph =
        "M6.8,1.5 H9.2 L9.7,3.7 L10.8,4.4 L13.0,3.8 L14.1,5.8 L12.6,7.4 V8.6 L14.1,10.2 L13.0,12.2 L10.8,11.6 " +
        "L9.7,12.3 L9.2,14.5 H6.8 L6.3,12.3 L5.2,11.6 L3.0,12.2 L1.9,10.2 L3.4,8.6 V7.4 L1.9,5.8 L3.0,3.8 L5.2,4.4 " +
        "L6.3,3.7 Z M8,5.75 A2.25,2.25 0 1 0 8,10.25 A2.25,2.25 0 1 0 8,5.75 Z";

    private readonly Func<bool> _isDarkTheme;
    private readonly WinForms.NotifyIcon _notifyIcon;
    private readonly WpfContextMenu _menu;
    private readonly HwndSource _menuOwner;
    private readonly WpfMenuItem _pauseContextItem;
    private Icon _icon;
    private bool _suppressPauseEvent;
    private bool _disposed;

    public event EventHandler? NewNoteRequested;
    public event EventHandler? ToggleHubRequested;
    public event EventHandler<bool>? ContextPauseToggled;
    public event EventHandler? SettingsRequested;
    public event EventHandler? ExitRequested;

    public TrayService(Func<bool> isDarkTheme)
    {
        ArgumentNullException.ThrowIfNull(isDarkTheme);
        _isDarkTheme = isDarkTheme;

        _pauseContextItem = new WpfMenuItem { Header = "Pause context detection", IsCheckable = true };
        _pauseContextItem.Checked += (_, _) => OnPauseItemToggled(paused: true);
        _pauseContextItem.Unchecked += (_, _) => OnPauseItemToggled(paused: false);

        _menu = new WpfContextMenu
        {
            Placement = PlacementMode.MousePoint,
            Items =
            {
                CreateItem("New note", "M7,2 V12 M2,7 H12", () => NewNoteRequested?.Invoke(this, EventArgs.Empty)),
                CreateItem("Notes list", "M2,2 H12 V12 H2 Z M5,5.5 H9 M5,8.5 H8", () => ToggleHubRequested?.Invoke(this, EventArgs.Empty)),
                new Separator(),
                _pauseContextItem,
                CreateItem("Settings", SettingsGlyph, () => SettingsRequested?.Invoke(this, EventArgs.Empty)),
                new Separator(),
                CreateItem("Exit", "M6,2 H2.5 A1,1 0 0 0 1.5,3 V11 A1,1 0 0 0 2.5,12 H6 M9.2,4.5 L12.5,7 L9.2,9.5 M5.5,7 H12.2", () => ExitRequested?.Invoke(this, EventArgs.Empty))
            }
        };
        NativeFlyout.SetHasIconColumn(_menu, true);
        _menuOwner = new HwndSource(new HwndSourceParameters("WinStickiesTrayMenu", 0, 0) { WindowStyle = 0 });

        _icon = LoadAppIcon();

        _notifyIcon = new WinForms.NotifyIcon
        {
            Text = DefaultTooltip,
            Icon = _icon,
            Visible = true
        };

        _notifyIcon.MouseUp += (_, e) =>
        {
            if (e.Button == WinForms.MouseButtons.Right)
            {
                OpenMenu();
            }
        };

        _notifyIcon.MouseClick += (_, e) =>
        {
            if (e.Button == WinForms.MouseButtons.Left)
            {
                ToggleHubRequested?.Invoke(this, EventArgs.Empty);
            }
        };

        SystemEvents.DisplaySettingsChanged += OnDisplaySettingsChanged;
    }

    private void OpenMenu()
    {
        FluentThemeResources.Apply(_menu, _isDarkTheme());

        // Without the foreground, Windows would not tell the menu about clicks outside it or about the keyboard.
        ForegroundHelper.Activate(_menuOwner.Handle);
        _menu.IsOpen = true;
    }

    private void OnPauseItemToggled(bool paused)
    {
        if (_suppressPauseEvent)
        {
            return;
        }

        SetTooltipSafe(paused ? "WinStickies · Context detection paused" : DefaultTooltip);
        ContextPauseToggled?.Invoke(this, paused);
    }

    private static WpfMenuItem CreateItem(string header, string glyph, Action onClick)
    {
        var icon = new WpfPath
        {
            Data = Geometry.Parse(glyph),
            StrokeThickness = 1.2,
            StrokeStartLineCap = PenLineCap.Round,
            StrokeEndLineCap = PenLineCap.Round,
            StrokeLineJoin = PenLineJoin.Round,
            Width = 14,
            Height = 14,
            Stretch = Stretch.Uniform
        };
        icon.SetResourceReference(Shape.StrokeProperty, "FluentMenuTextBrush");

        var item = new WpfMenuItem { Header = header, Icon = icon };
        item.Click += (_, _) => onClick();
        return item;
    }

    public void SetContextPaused(bool paused)
    {
        if (_disposed)
        {
            return;
        }

        _suppressPauseEvent = true;
        try
        {
            _pauseContextItem.IsChecked = paused;
        }
        finally
        {
            _suppressPauseEvent = false;
        }

        SetTooltipSafe(paused ? "WinStickies · Context detection paused" : DefaultTooltip);
    }

    public void UpdateContextIndicator(int suggestedCount, string? contextLabel)
    {
        if (_disposed)
        {
            return;
        }

        if (_pauseContextItem.IsChecked)
        {
            SetTooltipSafe("WinStickies · Context detection paused");
            return;
        }

        if (suggestedCount <= 0)
        {
            SetTooltipSafe(DefaultTooltip);
            return;
        }

        var noun = suggestedCount == 1 ? "note" : "notes";
        var cleanedLabel = contextLabel?.Trim();
        var rawText = !string.IsNullOrWhiteSpace(cleanedLabel)
            ? $"WinStickies · {suggestedCount} {noun} for {cleanedLabel}"
            : suggestedCount == 1
                ? "WinStickies · 1 suggested note"
                : $"WinStickies · {suggestedCount} suggested notes";

        SetTooltipSafe(rawText);
    }

    private void SetTooltipSafe(string text)
    {
        if (_disposed)
        {
            return;
        }

        _notifyIcon.Text = TruncateForNotifyIcon(text);
    }

    private static string TruncateForNotifyIcon(string text)
    {
        if (string.IsNullOrEmpty(text))
        {
            return DefaultTooltip;
        }

        return text.Length <= MaxNotifyIconTextLength
            ? text
            : text[..(MaxNotifyIconTextLength - 1)] + "…";
    }

    private void OnDisplaySettingsChanged(object? sender, EventArgs e)
    {
        if (_disposed)
        {
            return;
        }

        var dispatcher = System.Windows.Application.Current?.Dispatcher;
        if (dispatcher is not null && !dispatcher.CheckAccess())
        {
            dispatcher.BeginInvoke(RefreshTrayIcon);
            return;
        }

        RefreshTrayIcon();
    }

    private void RefreshTrayIcon()
    {
        if (_disposed)
        {
            return;
        }

        try
        {
            var nextIcon = LoadAppIcon();
            var previousIcon = _icon;
            _icon = nextIcon;
            _notifyIcon.Icon = nextIcon;
            previousIcon.Dispose();
        }
        catch
        {
            // Keep existing tray icon if display settings change transiently fails
        }
    }

    private static Icon LoadAppIcon()
    {
        var smallIconSize = WinForms.SystemInformation.SmallIconSize;
        try
        {
            var uri = new Uri("pack://application:,,,/Assets/app.ico", UriKind.Absolute);
            var resourceInfo = System.Windows.Application.GetResourceStream(uri);
            if (resourceInfo?.Stream is not null)
            {
                using var stream = resourceInfo.Stream;
                return new Icon(stream, smallIconSize);
            }
        }
        catch
        {
            // Fall back to synthesized icon if resource stream is unavailable
        }

        return CreateStickyNoteIcon(smallIconSize);
    }

    private static Icon CreateStickyNoteIcon(Size size)
    {
        var width = Math.Max(16, size.Width);
        var height = Math.Max(16, size.Height);
        using var bmp = new Bitmap(width, height);
        using (var g = Graphics.FromImage(bmp))
        {
            g.Clear(Color.Transparent);
            var inset = Math.Max(2, width / 8);
            var rectWidth = Math.Max(8, width - (inset * 2));
            var rectHeight = Math.Max(8, height - (inset * 2));
            var headerHeight = Math.Max(3, rectHeight / 4);
            using var body = new SolidBrush(Color.FromArgb(255, 255, 238, 122));
            using var header = new SolidBrush(Color.FromArgb(255, 235, 205, 65));
            using var border = new Pen(Color.FromArgb(255, 168, 138, 24), width >= 24 ? 2 : 1);
            g.FillRectangle(body, inset, inset, rectWidth, rectHeight);
            g.FillRectangle(header, inset, inset, rectWidth, headerHeight);
            g.DrawRectangle(border, inset, inset, rectWidth - 1, rectHeight - 1);
        }

        var hIcon = bmp.GetHicon();
        try
        {
            using var tempIcon = Icon.FromHandle(hIcon);
            return (Icon)tempIcon.Clone();
        }
        finally
        {
            NativeIconHelper.DestroyIcon(hIcon);
        }
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        SystemEvents.DisplaySettingsChanged -= OnDisplaySettingsChanged;
        _notifyIcon.Visible = false;
        _notifyIcon.Icon = null;
        _notifyIcon.Dispose();
        _menu.IsOpen = false;
        _menuOwner.Dispose();
        _icon.Dispose();
    }
}
