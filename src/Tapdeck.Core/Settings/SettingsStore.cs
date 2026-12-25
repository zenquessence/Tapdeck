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

    /// <summary>Where a damaged settings file is copied to: the settings path plus <c>.bak</c>.</summary>
    public string BackupPath => _path + ".bak";

    public async Task<SettingsLoadResult> LoadAsync(CancellationToken cancellationToken = default)
    {
        byte[] bytes;
        try
        {
            bytes = await File.ReadAllBytesAsync(_path, cancellationToken).ConfigureAwait(false);
        }
        catch (FileNotFoundException)
        {
            return new SettingsLoadResult(new AppSettings());
        }
        catch (DirectoryNotFoundException)
        {
            return new SettingsLoadResult(new AppSettings());
        }

        var fileName = Path.GetFileName(_path);

        if (IsBlank(bytes))
        {
            // Nothing in the file is worth keeping, and copying it would overwrite an earlier backup that might be.
            return new SettingsLoadResult(
                new AppSettings(),
                $"{fileName} was empty, so Tapdeck is using default settings.");
        }

        try
        {
            var settings = JsonSerializer.Deserialize<AppSettings>(TapdeckJson.SkipBom(bytes), TapdeckJson.Options);
            if (settings is not null)
            {
                return new SettingsLoadResult(Normalize(settings));
            }
        }
        catch (JsonException)
        {
            // Fall through to the damaged-file path.
        }

        return new SettingsLoadResult(new AppSettings(), BackUpDamagedFile(fileName));
    }

    public async Task SaveAsync(AppSettings settings, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(settings);

        var bytes = JsonSerializer.SerializeToUtf8Bytes(settings, TapdeckJson.Options);
        await AtomicFile.WriteAllBytesAsync(_path, bytes, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>
    /// Copies the damaged file to <see cref="BackupPath"/> (replacing any earlier backup) and returns the warning to show.
    /// The damaged file itself stays where it is until the next save replaces it, so a failure to back up loses nothing.
    /// </summary>
    private string BackUpDamagedFile(string fileName)
    {
        var backupName = Path.GetFileName(BackupPath);
        try
        {
            File.Copy(_path, BackupPath, overwrite: true);
            return $"{fileName} was damaged, so Tapdeck is using default settings. " +
                   $"The damaged file was saved as {backupName} in the same folder.";
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return $"{fileName} was damaged, so Tapdeck is using default settings. " +
                   $"The damaged file could not be backed up ({ex.Message}).";
        }
    }

    private static bool IsBlank(byte[] bytes)
    {
        foreach (var b in TapdeckJson.SkipBom(bytes))
        {
            if (b is not (0x20 or 0x09 or 0x0A or 0x0D))
            {
                return false;
            }
        }

        return true;
    }

    private static AppSettings Normalize(AppSettings settings) => settings with
    {
        MonitorDeviceId = NullIfBlank(settings.MonitorDeviceId),
        MonitorDeviceName = NullIfBlank(settings.MonitorDeviceName),
        CableDeviceId = NullIfBlank(settings.CableDeviceId),
        CableDeviceName = NullIfBlank(settings.CableDeviceName),
        MonitorVolumePercent = Math.Clamp(settings.MonitorVolumePercent, 0, AppSettings.MaxVolumePercent),
        CableVolumePercent = Math.Clamp(settings.CableVolumePercent, 0, AppSettings.MaxVolumePercent),
        LastProfilePath = NullIfBlank(settings.LastProfilePath),
        StopAllHotkey = ProfileNormalizer.NormalizeHotkey(settings.StopAllHotkey),
    };

    private static string? NullIfBlank(string? value) => string.IsNullOrWhiteSpace(value) ? null : value;
}
