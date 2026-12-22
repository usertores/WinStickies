using System.Drawing;
using Microsoft.Win32;
using WinStickies.Interop.Windowing;
using WinForms = System.Windows.Forms;

namespace WinStickies.App.Services;

public sealed class TrayService : IDisposable
{
    private const int MaxNotifyIconTextLength = 63;
    private const string DefaultTooltip = "WinStickies — Notas adhesivas nativas";

    private readonly WinForms.NotifyIcon _notifyIcon;
    private readonly WinForms.ContextMenuStrip _menu;
    private readonly WinForms.ToolStripMenuItem _pauseContextItem;
    private Icon _icon;
    private bool _suppressPauseEvent;
    private bool _disposed;

    public event EventHandler? NewNoteRequested;
    public event EventHandler? ToggleHubRequested;
    public event EventHandler<bool>? ContextPauseToggled;
    public event EventHandler? SettingsRequested;
    public event EventHandler? ExitRequested;

    public TrayService()
    {
        _menu = new WinForms.ContextMenuStrip();
        _menu.Items.Add("Nueva nota adhesiva", null, (_, _) => NewNoteRequested?.Invoke(this, EventArgs.Empty));
        _menu.Items.Add("Mostrar / Ocultar Hub", null, (_, _) => ToggleHubRequested?.Invoke(this, EventArgs.Empty));
        _menu.Items.Add(new WinForms.ToolStripSeparator());

        _pauseContextItem = new WinForms.ToolStripMenuItem("Pausar detección contextual")
        {
            CheckOnClick = true
        };
        _pauseContextItem.CheckedChanged += (_, _) =>
        {
            if (_suppressPauseEvent)
            {
                return;
            }

            if (_pauseContextItem.Checked)
            {
                SetTooltipSafe("WinStickies · Detección contextual en pausa");
            }
            else
            {
                SetTooltipSafe(DefaultTooltip);
            }

            ContextPauseToggled?.Invoke(this, _pauseContextItem.Checked);
        };
        _menu.Items.Add(_pauseContextItem);

        _menu.Items.Add("Ajustes…", null, (_, _) => SettingsRequested?.Invoke(this, EventArgs.Empty));
        _menu.Items.Add(new WinForms.ToolStripSeparator());
        _menu.Items.Add("Salir de WinStickies", null, (_, _) => ExitRequested?.Invoke(this, EventArgs.Empty));

        _icon = LoadAppIcon();

        _notifyIcon = new WinForms.NotifyIcon
        {
            Text = DefaultTooltip,
            Icon = _icon,
            ContextMenuStrip = _menu,
            Visible = true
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

    public void SetContextPaused(bool paused)
    {
        if (_disposed)
        {
            return;
        }

        _suppressPauseEvent = true;
        try
        {
            _pauseContextItem.Checked = paused;
        }
        finally
        {
            _suppressPauseEvent = false;
        }

        SetTooltipSafe(paused ? "WinStickies · Detección contextual en pausa" : DefaultTooltip);
    }

    public void UpdateContextIndicator(int suggestedCount, string? contextLabel)
    {
        if (_disposed)
        {
            return;
        }

        if (_pauseContextItem.Checked)
        {
            SetTooltipSafe("WinStickies · Detección contextual en pausa");
            return;
        }

        if (suggestedCount <= 0)
        {
            SetTooltipSafe(DefaultTooltip);
            return;
        }

        var noun = suggestedCount == 1 ? "nota" : "notas";
        var cleanedLabel = contextLabel?.Trim();
        var rawText = !string.IsNullOrWhiteSpace(cleanedLabel)
            ? $"WinStickies · {suggestedCount} {noun} para {cleanedLabel}"
            : suggestedCount == 1
                ? "WinStickies · 1 nota sugerida"
                : $"WinStickies · {suggestedCount} notas sugeridas";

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
        _notifyIcon.ContextMenuStrip = null;
        _notifyIcon.Dispose();
        _menu.Dispose();
        _icon.Dispose();
    }
}
