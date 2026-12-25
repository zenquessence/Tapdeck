using System.IO;
using Tapdeck.Core.Settings;

namespace Tapdeck.App.Services;

/// <summary>
/// The settings while the app runs. Anything that changes a setting goes through <see cref="UpdateAsync"/>, which applies the
/// change to the one current copy and saves it. Saves run one at a time and always write the latest copy, so two changes made
/// close together (the monitor and the cable device, say) can never overwrite each other with a stale copy.
/// </summary>
public sealed class SettingsSession
{
    private readonly ISettingsStore _store;
    private readonly SemaphoreSlim _saveGate = new(1, 1);
    private readonly object _lock = new();
    private AppSettings _current;

    public SettingsSession(ISettingsStore store, AppSettings initial)
    {
        ArgumentNullException.ThrowIfNull(store);
        ArgumentNullException.ThrowIfNull(initial);
        _store = store;
        _current = initial;
    }

    /// <summary>The settings as they are now, including changes whose save has not finished.</summary>
    public AppSettings Current
    {
        get
        {
            lock (_lock)
            {
                return _current;
            }
        }
    }

    /// <summary>
    /// Applies <paramref name="change"/> to the current settings and saves the result. The change is kept in memory even when
    /// the save fails, so the running app stays consistent.
    /// </summary>
    /// <exception cref="IOException">The settings file could not be written.</exception>
    /// <exception cref="UnauthorizedAccessException">The settings file could not be written.</exception>
    public async Task UpdateAsync(Func<AppSettings, AppSettings> change, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(change);

        lock (_lock)
        {
            _current = change(_current);
        }

        await _saveGate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            await _store.SaveAsync(Current, cancellationToken).ConfigureAwait(false);
        }
        finally
        {
            _saveGate.Release();
        }
    }
}
