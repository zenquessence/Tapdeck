using System.Text.Json;
using Tapdeck.Core.Persistence;
using Tapdeck.Core.Profiles;

namespace Tapdeck.Core.Settings;

public sealed class SettingsStore : ISettingsStore
{
    private readonly string _path;

    public SettingsStore(string path)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        _path = path;
    }

    /// <summary><c>%AppData%\Tapdeck\settings.json</c></summary>
    public static string DefaultPath { get; } = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
        "Tapdeck",
        "settings.json");

    public async Task<AppSettings> LoadAsync(CancellationToken cancellationToken = default)
    {
        byte[] bytes;
        try
        {
            bytes = await File.ReadAllBytesAsync(_path, cancellationToken).ConfigureAwait(false);
        }
        catch (FileNotFoundException)
        {
            return new AppSettings();
        }
        catch (DirectoryNotFoundException)
        {
            return new AppSettings();
        }

        try
        {
            var settings = JsonSerializer.Deserialize<AppSettings>(TapdeckJson.SkipBom(bytes), TapdeckJson.Options);
            return settings is null ? new AppSettings() : Normalize(settings);
        }
        catch (JsonException)
        {
            // Settings are a convenience, not user content, so a damaged file falls back to defaults.
            // The next save replaces it.
            return new AppSettings();
        }
    }

    public async Task SaveAsync(AppSettings settings, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(settings);

        var bytes = JsonSerializer.SerializeToUtf8Bytes(settings, TapdeckJson.Options);
        await AtomicFile.WriteAllBytesAsync(_path, bytes, cancellationToken).ConfigureAwait(false);
    }

    private static AppSettings Normalize(AppSettings settings) => settings with
    {
        MonitorDeviceId = NullIfBlank(settings.MonitorDeviceId),
        MonitorDeviceName = NullIfBlank(settings.MonitorDeviceName),
        CableDeviceId = NullIfBlank(settings.CableDeviceId),
        CableDeviceName = NullIfBlank(settings.CableDeviceName),
        LastProfilePath = NullIfBlank(settings.LastProfilePath),
        StopAllHotkey = ProfileNormalizer.NormalizeHotkey(settings.StopAllHotkey),
    };

    private static string? NullIfBlank(string? value) => string.IsNullOrWhiteSpace(value) ? null : value;
}
