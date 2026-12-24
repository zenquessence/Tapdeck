using System.IO;
using Tapdeck.Core.Profiles;
using Tapdeck.Core.Settings;

namespace Tapdeck.App.Services;

/// <summary>
/// Loads the settings and the last-opened profile at startup. It never throws for the expected failures: whatever goes
/// wrong, the app still starts, with an untitled profile and a notice saying what happened.
/// </summary>
public sealed class StartupLoader
{
    private readonly ISettingsStore _settingsStore;
    private readonly IProfileStore _profileStore;

    public StartupLoader(ISettingsStore settingsStore, IProfileStore profileStore)
    {
        ArgumentNullException.ThrowIfNull(settingsStore);
        ArgumentNullException.ThrowIfNull(profileStore);
        _settingsStore = settingsStore;
        _profileStore = profileStore;
    }

    public async Task<StartupState> LoadAsync(CancellationToken cancellationToken = default)
    {
        SettingsLoadResult loaded;
        try
        {
            loaded = await _settingsStore.LoadAsync(cancellationToken);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return StartupState.Untitled(notice: $"Settings could not be read ({ex.Message}). Using defaults.");
        }

        var settings = loaded.Settings;
        var settingsWarning = loaded.Warning;

        var path = settings.LastProfilePath;
        if (string.IsNullOrWhiteSpace(path))
        {
            return StartupState.Untitled(settings, settingsWarning);
        }

        try
        {
            var profile = await _profileStore.LoadAsync(path, cancellationToken);
            return new StartupState(settings, profile, path, settingsWarning);
        }
        catch (ProfileFormatException ex)
        {
            return StartupState.Untitled(settings, Join(settingsWarning, ex.Message));
        }
        catch (Exception ex) when (ex is FileNotFoundException or DirectoryNotFoundException)
        {
            return StartupState.Untitled(
                settings,
                Join(settingsWarning, $"The last profile wasn't found: {path}. Started with an empty profile."));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return StartupState.Untitled(
                settings,
                Join(settingsWarning, $"The last profile couldn't be read: {path} ({ex.Message})."));
        }
    }

    private static string Join(string? first, string second) =>
        string.IsNullOrEmpty(first) ? second : $"{first} {second}";
}
