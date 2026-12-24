namespace Tapdeck.Core.Settings;

public interface ISettingsStore
{
    /// <summary>
    /// Reads the settings.
    /// <list type="bullet">
    /// <item>A missing file gives default settings and no warning.</item>
    /// <item>
    /// A damaged file (not valid settings JSON) is first copied to <c>settings.json.bak</c>, then default settings are
    /// returned with a warning that says so.
    /// </item>
    /// <item>An empty file gives default settings and a warning. There is nothing worth backing up.</item>
    /// </list>
    /// </summary>
    /// <exception cref="IOException">The file exists but cannot be read.</exception>
    Task<SettingsLoadResult> LoadAsync(CancellationToken cancellationToken = default);

    /// <summary>Writes the settings atomically.</summary>
    Task SaveAsync(AppSettings settings, CancellationToken cancellationToken = default);
}
