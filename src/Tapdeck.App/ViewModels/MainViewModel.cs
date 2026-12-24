using System.IO;
using CommunityToolkit.Mvvm.ComponentModel;
using Tapdeck.App.Services;

namespace Tapdeck.App.ViewModels;

public sealed class MainViewModel : ObservableObject
{
    private const string UntitledProfileName = "Untitled";

    public MainViewModel(StartupState startup)
    {
        ArgumentNullException.ThrowIfNull(startup);

        ProfileName = ProfileNameFor(startup.ProfilePath);
        SoundCountText = SoundCountTextFor(startup.Profile.Sounds.Count);
        StartupNotice = startup.Notice ?? string.Empty;
    }

    public string Title => "Tapdeck";

    public string EmptyStateText => "Drop WAV, MP3 or FLAC files here";

    /// <summary>The profile's file name without extension, or "Untitled".</summary>
    public string ProfileName { get; }

    /// <summary>"No sounds", "1 sound" or "N sounds".</summary>
    public string SoundCountText { get; }

    public string ProfileSummary => $"{ProfileName} \u00B7 {SoundCountText}";

    /// <summary>A message about how startup went (missing or damaged last profile). Empty when there is none.</summary>
    public string StartupNotice { get; }

    public bool HasStartupNotice => StartupNotice.Length > 0;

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
