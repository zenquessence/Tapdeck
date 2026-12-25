namespace Tapdeck.App.Services;

/// <summary>The tray icon and its menu. A seam so <see cref="TrayShell"/> can be tested without a real icon.</summary>
public interface ITrayIcon : IDisposable
{
    /// <summary>The icon was double-clicked, or Open was chosen in its menu.</summary>
    event Action? OpenRequested;

    /// <summary>Stop All was chosen in the menu.</summary>
    event Action? StopAllRequested;

    /// <summary>Exit was chosen in the menu.</summary>
    event Action? ExitRequested;

    /// <summary>Puts the icon in the notification area.</summary>
    void Show();
}

/// <summary>The main window, as far as <see cref="TrayShell"/> needs it.</summary>
public interface IShellWindow
{
    /// <summary>Hides the window (and its taskbar button) without closing it.</summary>
    void HideToTray();

    /// <summary>Shows the window if hidden, restores it if minimized and brings it to the front.</summary>
    void ShowAndActivate();

    /// <summary>Lets the next close really close the window, without asking about unsaved changes again.</summary>
    void AllowClose();
}

/// <summary>
/// Decides what close, minimize and the tray menu do. While <c>keepRunningInTray</c> is on, closing or minimizing hides the
/// window and the app (hotkeys and audio included) keeps running. Exit asks about unsaved changes first, then removes the icon
/// and shuts the app down. Use from the UI thread only.
/// </summary>
public sealed class TrayShell : IDisposable
{
    private readonly ITrayIcon _tray;
    private readonly IShellWindow _window;
    private readonly Func<bool> _keepRunningInTray;
    private readonly Func<bool> _hasUnsavedChanges;
    private readonly Func<Task<bool>> _confirmExit;
    private readonly Action _stopAll;
    private readonly Action _shutdown;
    private bool _exiting;
    private bool _exitInProgress;

    /// <param name="keepRunningInTray">Reads the "Keep running in tray" setting each time it matters.</param>
    /// <param name="hasUnsavedChanges">True when the open profile has unsaved changes.</param>
    /// <param name="confirmExit">Asks about unsaved changes. Returns false when the user cancels.</param>
    /// <param name="stopAll">Fades every sound out.</param>
    /// <param name="shutdown">Ends the application.</param>
    public TrayShell(
        ITrayIcon tray,
        IShellWindow window,
        Func<bool> keepRunningInTray,
        Func<bool> hasUnsavedChanges,
        Func<Task<bool>> confirmExit,
        Action stopAll,
        Action shutdown)
    {
        ArgumentNullException.ThrowIfNull(tray);
        ArgumentNullException.ThrowIfNull(window);
        ArgumentNullException.ThrowIfNull(keepRunningInTray);
        ArgumentNullException.ThrowIfNull(hasUnsavedChanges);
        ArgumentNullException.ThrowIfNull(confirmExit);
        ArgumentNullException.ThrowIfNull(stopAll);
        ArgumentNullException.ThrowIfNull(shutdown);

        _tray = tray;
        _window = window;
        _keepRunningInTray = keepRunningInTray;
        _hasUnsavedChanges = hasUnsavedChanges;
        _confirmExit = confirmExit;
        _stopAll = stopAll;
        _shutdown = shutdown;

        _tray.OpenRequested += Open;
        _tray.StopAllRequested += _stopAll;
        _tray.ExitRequested += OnExitRequested;
        _tray.Show();
    }

    /// <summary>True once the app is on its way out, so a close is a real close.</summary>
    public bool IsExiting => _exiting;

    /// <summary>
    /// The window is being closed. Returns true when the close was turned into hiding to the tray, so the caller cancels it.
    /// </summary>
    public bool TryHideInsteadOfClose()
    {
        if (_exiting || !_keepRunningInTray())
        {
            return false;
        }

        _window.HideToTray();
        return true;
    }

    /// <summary>The window was minimized. Hides it to the tray when the setting is on.</summary>
    public void OnMinimized()
    {
        if (!_exiting && _keepRunningInTray())
        {
            _window.HideToTray();
        }
    }

    /// <summary>Windows is logging off or shutting down: from here on a close is a real close.</summary>
    public void OnSessionEnding() => _exiting = true;

    public void Open() => _window.ShowAndActivate();

    /// <summary>Exits the app, after asking about unsaved changes. Does nothing more when the user cancels.</summary>
    public async Task ExitAsync()
    {
        if (_exitInProgress)
        {
            return;
        }

        _exitInProgress = true;
        try
        {
            if (_hasUnsavedChanges())
            {
                // The question and a possible Save As dialog belong on a visible window.
                _window.ShowAndActivate();
            }

            if (!await _confirmExit())
            {
                return;
            }

            _exiting = true;
            _window.AllowClose();
            _tray.Dispose();
            _shutdown();
        }
        finally
        {
            _exitInProgress = false;
        }
    }

    /// <summary>Removes the tray icon. Safe to call more than once.</summary>
    public void Dispose()
    {
        _tray.OpenRequested -= Open;
        _tray.StopAllRequested -= _stopAll;
        _tray.ExitRequested -= OnExitRequested;
        _tray.Dispose();
    }

    private async void OnExitRequested()
    {
        try
        {
            await ExitAsync();
        }
        catch (Exception ex)
        {
            // Raised from a tray menu, with nobody to catch it. Reaching here is a bug; say so instead of crashing silently.
            System.Windows.MessageBox.Show(
                $"Tapdeck could not exit.\n\n{ex.Message}",
                "Tapdeck",
                System.Windows.MessageBoxButton.OK,
                System.Windows.MessageBoxImage.Error);
        }
    }
}
