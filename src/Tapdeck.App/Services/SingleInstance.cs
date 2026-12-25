namespace Tapdeck.App.Services;

/// <summary>
/// Lets one copy of Tapdeck run per Windows session. The first copy owns a named mutex and listens on a named event. A second
/// copy finds the mutex taken, sets the event to tell the first to show its window, and exits. The installer looks for the same
/// mutex (<see cref="DefaultName"/>) to tell whether Tapdeck is running, so keep the name in step with <c>installer\Tapdeck.iss</c>.
/// </summary>
public sealed class SingleInstance : IDisposable
{
    /// <summary>The mutex name. Tapdeck.iss checks for it before installing or uninstalling.</summary>
    public const string DefaultName = "Tapdeck.SingleInstance.6F0B7B7E-3C1D-4D5A-9B47-2E8A1C5D9F10";

    private readonly Mutex _mutex;
    private readonly EventWaitHandle _show;
    private readonly ManualResetEvent _stop = new(false);
    private readonly Thread _listener;
    private bool _disposed;

    private SingleInstance(Mutex mutex, EventWaitHandle show)
    {
        _mutex = mutex;
        _show = show;
        _listener = new Thread(Listen) { IsBackground = true, Name = "Tapdeck.SingleInstance" };
        _listener.Start();
    }

    /// <summary>
    /// Raised on a background thread when another copy was started and asked this one to show itself. Marshal to the UI
    /// thread before touching a window.
    /// </summary>
    public event Action? ShowRequested;

    /// <summary>
    /// Takes the single-instance mutex. Returns the owner when this is the first copy. Returns null when another copy
    /// already runs, after asking that copy to show its window.
    /// </summary>
    public static SingleInstance? TryAcquire(string name = DefaultName)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);

        // The event comes first so that a copy that loses the race for the mutex always finds it to signal.
        var show = new EventWaitHandle(false, EventResetMode.AutoReset, ShowEventName(name));
        var mutex = new Mutex(initiallyOwned: false, ScopedName(name), out var createdNew);
        if (!createdNew)
        {
            mutex.Dispose();
            show.Set();
            show.Dispose();
            return null;
        }

        // The mutex lives as long as this handle is open, which is as long as the owner is alive (it is never waited on).
        return new SingleInstance(mutex, show);
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        _stop.Set();
        _listener.Join(TimeSpan.FromSeconds(1));
        _show.Dispose();
        _stop.Dispose();
        _mutex.Dispose();
    }

    private static string ScopedName(string name) => @"Local\" + name;

    private static string ShowEventName(string name) => @"Local\" + name + ".Show";

    private void Listen()
    {
        WaitHandle[] handles = [_stop, _show];
        try
        {
            while (WaitHandle.WaitAny(handles) == 1)
            {
                ShowRequested?.Invoke();
            }
        }
        catch (ObjectDisposedException)
        {
            // Disposed while the handler was still running.
        }
    }
}
