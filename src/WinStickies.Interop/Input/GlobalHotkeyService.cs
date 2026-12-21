using System.Windows.Interop;
using Windows.Win32;
using Windows.Win32.Foundation;
using Windows.Win32.UI.Input.KeyboardAndMouse;

namespace WinStickies.Interop.Input;

[Flags]
public enum HotkeyModifiers : uint
{
    None = 0,
    Alt = 0x0001,
    Control = 0x0002,
    Shift = 0x0004,
    Win = 0x0008,
    NoRepeat = 0x4000
}

/// <summary>
/// Registers system-wide Win32 hotkeys on a hidden message-only HwndSource
/// so shortcuts work even when no WinStickies window is focused or visible.
/// </summary>
public sealed class GlobalHotkeyService : IDisposable
{
    private readonly HwndSource _messageWindow;
    private readonly Dictionary<int, Action> _callbacks = [];
    private int _nextId = 1;
    private bool _disposed;

    public GlobalHotkeyService()
    {
        var parameters = new HwndSourceParameters("WinStickies_HotkeySink")
        {
            Width = 0,
            Height = 0,
            PositionX = 0,
            PositionY = 0,
            WindowStyle = 0,
            ParentWindow = new IntPtr(-3) // HWND_MESSAGE
        };

        _messageWindow = new HwndSource(parameters);
        _messageWindow.AddHook(WndProc);
    }

    /// <summary>
    /// Registers a global hotkey and returns its registration ID, or null if already claimed by another app.
    /// </summary>
    public int? Register(HotkeyModifiers modifiers, uint virtualKey, Action callback)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);

        var id = _nextId++;
        var hwnd = new HWND(_messageWindow.Handle);
        var mods = (HOT_KEY_MODIFIERS)(modifiers | HotkeyModifiers.NoRepeat);

        if (!PInvoke.RegisterHotKey(hwnd, id, mods, virtualKey))
        {
            return null;
        }

        _callbacks[id] = callback;
        return id;
    }

    public void Unregister(int id)
    {
        if (_disposed || !_callbacks.Remove(id))
        {
            return;
        }

        PInvoke.UnregisterHotKey(new HWND(_messageWindow.Handle), id);
    }

    private IntPtr WndProc(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
    {
        if (msg == (int)PInvoke.WM_HOTKEY)
        {
            var id = wParam.ToInt32();
            if (_callbacks.TryGetValue(id, out var callback))
            {
                handled = true;
                callback();
            }
        }

        return IntPtr.Zero;
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        var hwnd = new HWND(_messageWindow.Handle);
        foreach (var id in _callbacks.Keys.ToList())
        {
            PInvoke.UnregisterHotKey(hwnd, id);
        }

        _callbacks.Clear();
        _messageWindow.RemoveHook(WndProc);
        _messageWindow.Dispose();
    }
}
