using System.Drawing;
using System.Runtime.InteropServices;
using WinForms = System.Windows.Forms;

namespace WinStickies.App.Services;

public sealed class TrayService : IDisposable
{
    private const int MaxNotifyIconTextLength = 63;
    private const string DefaultTooltip = "WinStickies — Notas adhesivas nativas";

    private readonly WinForms.NotifyIcon _notifyIcon;
    private readonly WinForms.ContextMenuStrip _menu;
    private readonly WinForms.ToolStripMenuItem _pauseContextItem;
    private readonly Icon _icon;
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

    [DllImport("user32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool DestroyIcon(IntPtr hIcon);

    private static Icon LoadAppIcon()
    {
        try
        {
            var uri = new Uri("pack://application:,,,/Assets/app.ico", UriKind.Absolute);
            var resourceInfo = System.Windows.Application.GetResourceStream(uri);
            if (resourceInfo?.Stream is not null)
            {
                using var stream = resourceInfo.Stream;
                return new Icon(stream, new Size(32, 32));
            }
        }
        catch
        {
            // Fall back to synthesized icon if resource stream is unavailable
        }

        return CreateStickyNoteIcon();
    }

    private static Icon CreateStickyNoteIcon()
    {
        using var bmp = new Bitmap(32, 32);
        using (var g = Graphics.FromImage(bmp))
        {
            g.Clear(Color.Transparent);
            using var body = new SolidBrush(Color.FromArgb(255, 255, 238, 122));
            using var header = new SolidBrush(Color.FromArgb(255, 235, 205, 65));
            using var border = new Pen(Color.FromArgb(255, 168, 138, 24), 2);
            g.FillRectangle(body, 4, 4, 24, 24);
            g.FillRectangle(header, 4, 4, 24, 7);
            g.DrawRectangle(border, 4, 4, 24, 24);
        }

        var hIcon = bmp.GetHicon();
        try
        {
            using var tempIcon = Icon.FromHandle(hIcon);
            return (Icon)tempIcon.Clone();
        }
        finally
        {
            DestroyIcon(hIcon);
        }
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        _notifyIcon.Visible = false;
        _notifyIcon.Icon = null;
        _notifyIcon.ContextMenuStrip = null;
        _notifyIcon.Dispose();
        _menu.Dispose();
        _icon.Dispose();
    }
}
