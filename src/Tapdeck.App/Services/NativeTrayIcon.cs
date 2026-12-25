using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Windows.Interop;

namespace Tapdeck.App.Services;

/// <summary>
/// A notification-area icon made with <c>Shell_NotifyIcon</c> on a message-only window, using the app's own icon. Double-click
/// opens; the right-click menu has Open, Stop All and Exit. It adds itself again when Explorer restarts. Create and dispose it on
/// the UI thread: Windows delivers the icon's messages to the thread that made the window. This avoids Windows Forms, which would
/// add about 15 MB to the self-contained app just for a NotifyIcon.
/// </summary>
public sealed class NativeTrayIcon : ITrayIcon
{
    private const string ToolTip = "Tapdeck";
    private const uint CallbackMessage = 0x8000 + 1; // WM_APP + 1
    private const int WmLButtonDblClk = 0x0203;
    private const int WmRButtonUp = 0x0205;
    private const int WmNull = 0x0000;
    private const uint NimAdd = 0;
    private const uint NimDelete = 2;
    private const uint NifMessage = 0x1;
    private const uint NifIcon = 0x2;
    private const uint NifTip = 0x4;
    private const uint MfString = 0x0;
    private const uint MfSeparator = 0x800;
    private const uint MfDefault = 0x1000;
    private const uint TpmRightButton = 0x2;
    private const uint TpmReturnCmd = 0x100;
    private const uint IdOpen = 1;
    private const uint IdStopAll = 2;
    private const uint IdExit = 3;
    private const int IdiApplication = 32512;
    private static readonly IntPtr HwndMessage = new(-3);

    private readonly HwndSource _source;
    private readonly uint _taskbarCreated = RegisterWindowMessage("TaskbarCreated");
    private readonly bool _ownsIcon;
    private IntPtr _icon;
    private bool _added;
    private bool _disposed;

    public NativeTrayIcon()
    {
        _source = new HwndSource(new HwndSourceParameters("Tapdeck.Tray")
        {
            ParentWindow = HwndMessage,
            WindowStyle = 0,
        });
        _source.AddHook(WndProc);
        _icon = LoadAppIcon(out _ownsIcon);
    }

    public event Action? OpenRequested;

    public event Action? StopAllRequested;

    public event Action? ExitRequested;

    public void Show()
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        Add();
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        Remove();
        _source.RemoveHook(WndProc);
        _source.Dispose();
        if (_ownsIcon && _icon != IntPtr.Zero)
        {
            DestroyIcon(_icon);
        }

        _icon = IntPtr.Zero;
    }

    private void Add()
    {
        var data = NewData();
        _added = Shell_NotifyIcon(NimAdd, ref data);
    }

    private void Remove()
    {
        if (!_added)
        {
            return;
        }

        var data = NewData();
        Shell_NotifyIcon(NimDelete, ref data);
        _added = false;
    }

    private NotifyIconData NewData() => new()
    {
        Size = (uint)Marshal.SizeOf<NotifyIconData>(),
        Hwnd = _source.Handle,
        Id = 1,
        Flags = NifMessage | NifIcon | NifTip,
        CallbackMessage = CallbackMessage,
        Icon = _icon,
        Tip = ToolTip,
    };

    private IntPtr WndProc(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
    {
        if (msg == CallbackMessage)
        {
            handled = true;
            switch (lParam.ToInt32())
            {
                case WmLButtonDblClk:
                    OpenRequested?.Invoke();
                    break;
                case WmRButtonUp:
                    ShowMenu();
                    break;
            }
        }
        else if (_taskbarCreated != 0 && (uint)msg == _taskbarCreated)
        {
            // Explorer restarted and dropped every icon.
            _added = false;
            Add();
        }

        return IntPtr.Zero;
    }

    private void ShowMenu()
    {
        var menu = CreatePopupMenu();
        if (menu == IntPtr.Zero)
        {
            return;
        }

        try
        {
            AppendMenu(menu, MfString | MfDefault, IdOpen, "Open");
            AppendMenu(menu, MfString, IdStopAll, "Stop All");
            AppendMenu(menu, MfSeparator, 0, null);
            AppendMenu(menu, MfString, IdExit, "Exit");

            GetCursorPos(out var point);
            // Without this the menu does not close when the user clicks elsewhere.
            SetForegroundWindow(_source.Handle);
            var choice = TrackPopupMenu(menu, TpmRightButton | TpmReturnCmd, point.X, point.Y, 0, _source.Handle, IntPtr.Zero);
            PostMessage(_source.Handle, WmNull, IntPtr.Zero, IntPtr.Zero);

            switch ((uint)choice)
            {
                case IdOpen:
                    OpenRequested?.Invoke();
                    break;
                case IdStopAll:
                    StopAllRequested?.Invoke();
                    break;
                case IdExit:
                    ExitRequested?.Invoke();
                    break;
            }
        }
        finally
        {
            DestroyMenu(menu);
        }
    }

    /// <summary>The small icon from this program's own icon resource (the one set by ApplicationIcon), or the generic one.</summary>
    private static IntPtr LoadAppIcon(out bool owned)
    {
        var path = Environment.ProcessPath;
        if (!string.IsNullOrEmpty(path) && ExtractIconEx(path, 0, IntPtr.Zero, out var small, 1) > 0 && small != IntPtr.Zero)
        {
            owned = true;
            return small;
        }

        owned = false;
        Debug.WriteLine($"Tapdeck: no icon in {path}, using the default one.");
        return LoadIcon(IntPtr.Zero, new IntPtr(IdiApplication));
    }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct NotifyIconData
    {
        public uint Size;
        public IntPtr Hwnd;
        public uint Id;
        public uint Flags;
        public uint CallbackMessage;
        public IntPtr Icon;

        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)]
        public string Tip;

        public uint State;
        public uint StateMask;

        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 256)]
        public string Info;

        public uint TimeoutOrVersion;

        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 64)]
        public string InfoTitle;

        public uint InfoFlags;
        public Guid GuidItem;
        public IntPtr BalloonIcon;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct Point
    {
        public int X;
        public int Y;
    }

    [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool Shell_NotifyIcon(uint message, ref NotifyIconData data);

    [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
    private static extern uint ExtractIconEx(string file, int index, IntPtr large, out IntPtr small, uint count);

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern uint RegisterWindowMessage(string name);

    [DllImport("user32.dll")]
    private static extern IntPtr LoadIcon(IntPtr instance, IntPtr name);

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool DestroyIcon(IntPtr icon);

    [DllImport("user32.dll")]
    private static extern IntPtr CreatePopupMenu();

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool DestroyMenu(IntPtr menu);

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool AppendMenu(IntPtr menu, uint flags, nuint id, string? text);

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GetCursorPos(out Point point);

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool SetForegroundWindow(IntPtr hwnd);

    [DllImport("user32.dll")]
    private static extern int TrackPopupMenu(IntPtr menu, uint flags, int x, int y, int reserved, IntPtr hwnd, IntPtr rect);

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool PostMessage(IntPtr hwnd, int message, IntPtr wParam, IntPtr lParam);
}
