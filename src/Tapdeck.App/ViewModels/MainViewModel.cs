using System.IO;
using CommunityToolkit.Mvvm.ComponentModel;
using Tapdeck.App.Services;
using Tapdeck.Audio;

namespace Tapdeck.App.ViewModels;

public sealed class MainViewModel : ObservableObject
{
    private const string UntitledProfileName = "Untitled";

    public MainViewModel(StartupState startup, IAudioEngine engine, SettingsSession settings, IUiDispatcher dispatcher)
    {
        ArgumentNullException.ThrowIfNull(startup);
        ArgumentNullException.ThrowIfNull(engine);
        ArgumentNullException.ThrowIfNull(settings);
        ArgumentNullException.ThrowIfNull(dispatcher);

        ProfileName = ProfileNameFor(startup.ProfilePath);
        SoundCountText = SoundCountTextFor(startup.Profile.Sounds.Count);

        Warnings = new WarningsViewModel();
        Monitor = new OutputSelectorViewModel(OutputRole.Monitor, engine, settings, Warnings, dispatcher);
        Cable = new OutputSelectorViewModel(OutputRole.Cable, engine, settings, Warnings, dispatcher);

        if (!string.IsNullOrWhiteSpace(startup.Notice))
        {
            Warnings.Set("startup", startup.Notice, dismissible: true);
        }
    }

    public string Title => "Tapdeck";

    public string EmptyStateText => "Drop WAV, MP3 or FLAC files here";

    /// <summary>The profile's file name without extension, or "Untitled".</summary>
    public string ProfileName { get; }

    /// <summary>"No sounds", "1 sound" or "N sounds".</summary>
    public string SoundCountText { get; }

    public string ProfileSummary => $"{ProfileName} \u00B7 {SoundCountText}";

    public WarningsViewModel Warnings { get; }

    public OutputSelectorViewModel Monitor { get; }

    public OutputSelectorViewModel Cable { get; }

    /// <summary>
    /// Brings both outputs up on the saved devices. The monitor goes first so the cable can tell whether it would share the
    /// monitor's device. Call once, after the window is showing, so a slow device never delays the window.
    /// </summary>
    public async Task InitializeAsync(CancellationToken cancellationToken = default)
    {
        await Monitor.InitializeAsync(cancellationToken);
        await Cable.InitializeAsync(cancellationToken);
    }

    private static string ProfileNameFor(string? path)
    {
        if (string.IsNullOrWhiteSpace(path))
        {
            return UntitledProfileName;
        }

        var name = Path.GetFileNameWithoutExtension(path);
        return string.IsNullOrWhiteSpace(name) ? UntitledProfileName : name;
    }

    private static string SoundCountTextFor(int count) => count switch
    {
        0 => "No sounds",
        1 => "1 sound",
        _ => $"{count} sounds",
    };
}
