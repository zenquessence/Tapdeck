using System.Runtime.InteropServices;
using System.Windows.Interop;

namespace Tapdeck.App.Services;

/// <summary>
/// <c>RegisterHotKey</c> on a message-only window (an <see cref="HwndSource"/> whose parent is <c>HWND_MESSAGE</c>), which
/// receives <c>WM_HOTKEY</c>. Create and dispose it on the UI thread: Windows delivers the messages to the thread that made the window.
/// </summary>
public sealed class Win32HotkeyNative : IHotkeyNative
{
    private const int WmHotkey = 0x0312;
    private const uint ModNoRepeat = 0x4000;
    private static readonly IntPtr HwndMessage = new(-3);

    private readonly HwndSource _source;
    private bool _disposed;

    public Win32HotkeyNative()
    {
        _source = new HwndSource(new HwndSourceParameters("Tapdeck.Hotkeys")
        {
            ParentWindow = HwndMessage,
            WindowStyle = 0,
        });
        _source.AddHook(WndProc);
    }

    public event Action<int>? HotkeyPressed;

    public int Register(int id, uint modifiers, uint virtualKey)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);

        // NOREPEAT: holding the key fires once, not repeatedly.
        return RegisterHotKey(_source.Handle, id, modifiers | ModNoRepeat, virtualKey)
            ? 0
            : Marshal.GetLastWin32Error();
    }

    public void Unregister(int id)
    {
        if (!_disposed)
        {
            UnregisterHotKey(_source.Handle, id);
        }
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        _source.RemoveHook(WndProc);
        _source.Dispose(); // destroying the window also drops every hotkey registered on it
    }

    private IntPtr WndProc(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
    {
        if (msg == WmHotkey)
        {
            handled = true;
            HotkeyPressed?.Invoke(wParam.ToInt32());
        }

        return IntPtr.Zero;
    }

    [DllImport("user32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool RegisterHotKey(IntPtr hWnd, int id, uint fsModifiers, uint vk);

    [DllImport("user32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool UnregisterHotKey(IntPtr hWnd, int id);
}
