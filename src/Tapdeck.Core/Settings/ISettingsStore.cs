namespace Tapdeck.Core.Settings;

public interface ISettingsStore
{
    /// <summary>
    /// Reads the settings. A missing file, or one that is empty or not valid settings JSON, gives default settings.
    /// </summary>
    /// <exception cref="IOException">The file exists but cannot be read.</exception>
    Task<AppSettings> LoadAsync(CancellationToken cancellationToken = default);

    /// <summary>Writes the settings atomically.</summary>
    Task SaveAsync(AppSettings settings, CancellationToken cancellationToken = default);
}
