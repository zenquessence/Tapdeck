using System.Collections.ObjectModel;
using System.IO;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Tapdeck.App.Services;
using Tapdeck.Audio;
using Tapdeck.Core.Profiles;

namespace Tapdeck.App.ViewModels;

public sealed class MainViewModel : ObservableObject
{
    private const string UntitledProfileName = "Untitled";
    private const string FilesSkippedKey = "files-skipped";
    private const int MaxSkippedNamesShown = 3;

    private readonly IAudioEngine _engine;
    private readonly IUiDispatcher _dispatcher;
    private readonly TimeProvider _timeProvider;
    private readonly List<SoundTileViewModel> _startupTiles;

    public MainViewModel(
        StartupState startup,
        IAudioEngine engine,
        SettingsSession settings,
        IUiDispatcher dispatcher,
        TimeProvider? timeProvider = null)
    {
        ArgumentNullException.ThrowIfNull(startup);
        ArgumentNullException.ThrowIfNull(engine);
        ArgumentNullException.ThrowIfNull(settings);
        ArgumentNullException.ThrowIfNull(dispatcher);

        _engine = engine;
        _dispatcher = dispatcher;
        _timeProvider = timeProvider ?? TimeProvider.System;

        ProfileName = ProfileNameFor(startup.ProfilePath);

        Warnings = new WarningsViewModel();
        Monitor = new OutputSelectorViewModel(OutputRole.Monitor, engine, settings, Warnings, dispatcher);
        Cable = new OutputSelectorViewModel(OutputRole.Cable, engine, settings, Warnings, dispatcher);

        // Tiles start Loading; InitializeAsync loads them once both outputs are up.
        _startupTiles = startup.Profile.Sounds.Select(CreateTile).ToList();
        foreach (var tile in _startupTiles)
        {
            Sounds.Add(tile);
        }

        Sounds.CollectionChanged += (_, _) =>
        {
            OnPropertyChanged(nameof(HasSounds));
            OnPropertyChanged(nameof(SoundCountText));
            OnPropertyChanged(nameof(ProfileSummary));
        };

        AddFilesCommand = new AsyncRelayCommand<string[]>(
            paths => AddFilesAsync(paths ?? []),
            AsyncRelayCommandOptions.AllowConcurrentExecutions);
        StopAllCommand = new RelayCommand(_engine.StopAll);

        if (!string.IsNullOrWhiteSpace(startup.Notice))
        {
            Warnings.Set("startup", startup.Notice, dismissible: true);
        }
    }

    public string Title => "Tapdeck";

    public string EmptyStateText => "Drop WAV, MP3 or FLAC files here";

    /// <summary>The profile's file name without extension, or "Untitled".</summary>
    public string ProfileName { get; }

    /// <summary>The sound tiles, in grid order.</summary>
    public ObservableCollection<SoundTileViewModel> Sounds { get; } = [];

    public bool HasSounds => Sounds.Count > 0;

    /// <summary>"No sounds", "1 sound" or "N sounds".</summary>
    public string SoundCountText => SoundCountTextFor(Sounds.Count);

    public string ProfileSummary => $"{ProfileName} \u00B7 {SoundCountText}";

    public WarningsViewModel Warnings { get; }

    public OutputSelectorViewModel Monitor { get; }

    public OutputSelectorViewModel Cable { get; }

    /// <summary>Adds the dropped files as sounds. Receives the file paths from the window's drop.</summary>
    public IAsyncRelayCommand<string[]> AddFilesCommand { get; }

    /// <summary>Fades every sound out.</summary>
    public IRelayCommand StopAllCommand { get; }

    /// <summary>
    /// Brings both outputs up on the saved devices, then loads the startup profile's sounds. The monitor goes first so the cable
    /// can tell whether it would share the monitor's device. Call once, after the window is showing, so a slow device or a long
    /// list of files never delays the window.
    /// </summary>
    public async Task InitializeAsync(CancellationToken cancellationToken = default)
    {
        await Monitor.InitializeAsync(cancellationToken);
        await Cable.InitializeAsync(cancellationToken);

        await Task.WhenAll(_startupTiles.Select(tile => tile.LoadAsync(cancellationToken)));
    }

    /// <summary>
    /// Adds one sound per supported file, named after the file. The tiles appear at once as Loading and load in parallel.
    /// Files of other types are skipped and reported in one dismissible warning; a drop with nothing skipped clears that warning.
    /// The same file may be added more than once.
    /// </summary>
    public async Task AddFilesAsync(IReadOnlyList<string> paths)
    {
        ArgumentNullException.ThrowIfNull(paths);

        var supported = paths.Where(SupportedAudioFiles.IsSupported).ToList();
        var skipped = paths.Where(path => !SupportedAudioFiles.IsSupported(path)).ToList();
        ReportSkipped(skipped);

        var tiles = supported
            .Select(path => CreateTile(new SoundEntry
            {
                Id = Guid.NewGuid(),
                Name = Path.GetFileNameWithoutExtension(path),
                FilePath = path,
                Volume = 1f,
                Mode = PlaybackMode.Overlap,
            }))
            .ToList();

        foreach (var tile in tiles)
        {
            Sounds.Add(tile);
        }

        await Task.WhenAll(tiles.Select(tile => tile.LoadAsync()));
    }

    private SoundTileViewModel CreateTile(SoundEntry entry) =>
        new(entry, _engine, _dispatcher, _timeProvider, Warnings);

    private void ReportSkipped(List<string> skipped)
    {
        if (skipped.Count == 0)
        {
            Warnings.Clear(FilesSkippedKey);
            return;
        }

        var names = skipped.Select(DisplayName).Take(MaxSkippedNamesShown).ToList();
        var message = skipped.Count == 1
            ? $"Skipped {names[0]}. Tapdeck plays {SupportedAudioFiles.FormatsText} files."
            : $"Skipped {skipped.Count} files: {string.Join(", ", names)}"
                + (skipped.Count > names.Count ? $" and {skipped.Count - names.Count} more" : string.Empty)
                + $". Tapdeck plays {SupportedAudioFiles.FormatsText} files.";

        Warnings.Set(FilesSkippedKey, message, dismissible: true);
    }

    private static string DisplayName(string path)
    {
        var name = string.IsNullOrWhiteSpace(path) ? string.Empty : Path.GetFileName(path.TrimEnd('\\', '/'));
        return name.Length > 0 ? name : "(unnamed)";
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
