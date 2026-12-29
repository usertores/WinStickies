using System.Windows.Threading;
using Microsoft.Win32;
using WinStickies.Core.Services;
using WinStickies.Interop.Windowing;

namespace WinStickies.App.Services;

/// <summary>
/// Tells when the connected displays have changed and stopped changing. Meanwhile Windows moves the notes around
/// by itself, and those positions must not be saved as if the user had chosen them.
/// </summary>
public sealed class DisplayChangeTracker : IDisposable
{
    private readonly Func<string> _readArrangement;
    private readonly DispatcherTimer _settleTimer;
    private string _settledArrangement;
    private bool _disposed;

    /// <summary>Raised on the UI thread one second after the last display change.</summary>
    public event EventHandler? Settled;

    public DisplayChangeTracker(Func<string>? readArrangement = null)
    {
        _readArrangement = readArrangement ?? (() => DisplayArrangement.Describe(DisplayLayoutHelper.GetDisplays()));
        _settledArrangement = _readArrangement();
        _settleTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1) };
        _settleTimer.Tick += OnSettleTimerTick;
        SystemEvents.DisplaySettingsChanged += OnDisplaySettingsChanged;
    }

    /// <summary>
    /// Returns <c>false</c> while the displays are changing, including a change Windows has not announced yet.
    /// </summary>
    public bool TryGetArrangement(out string arrangement)
    {
        arrangement = _settledArrangement;
        if (_settleTimer.IsEnabled)
        {
            return false;
        }

        if (!string.Equals(_readArrangement(), _settledArrangement, StringComparison.Ordinal))
        {
            _settleTimer.Start();
            return false;
        }

        return arrangement.Length > 0;
    }

    public void NotifyDisplaysChanging()
    {
        if (_disposed)
        {
            return;
        }

        _settleTimer.Stop();
        _settleTimer.Start();
    }

    private void OnDisplaySettingsChanged(object? sender, EventArgs e)
    {
        var dispatcher = _settleTimer.Dispatcher;
        if (dispatcher.CheckAccess())
        {
            NotifyDisplaysChanging();
        }
        else
        {
            dispatcher.BeginInvoke(DispatcherPriority.Send, NotifyDisplaysChanging);
        }
    }

    private void OnSettleTimerTick(object? sender, EventArgs e)
    {
        _settleTimer.Stop();
        _settledArrangement = _readArrangement();
        Settled?.Invoke(this, EventArgs.Empty);
    }

    public void Dispose()
    {
        _disposed = true;
        _settleTimer.Stop();
        SystemEvents.DisplaySettingsChanged -= OnDisplaySettingsChanged;
    }
}
