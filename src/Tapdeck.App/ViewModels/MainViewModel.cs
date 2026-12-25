using System.Collections.ObjectModel;
using System.ComponentModel;
using System.IO;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Tapdeck.App.Services;
using Tapdeck.Audio;
using Tapdeck.Core.Hotkeys;
using Tapdeck.Core.Profiles;

namespace Tapdeck.App.ViewModels;

public sealed class MainViewModel : ObservableObject, IDisposable
{
    private const string UntitledProfileName = "Untitled";
    private const string FilesSkippedKey = "files-skipped";
    private const string HotkeyCaptureWarningKey = "hotkey-capture";
    private const int MaxSkippedNamesShown = 3;

    private readonly IAudioEngine _engine;
    private readonly IUiDispatcher _dispatcher;
    private readonly TimeProvider _timeProvider;
    private readonly List<SoundTileViewModel> _startupTiles;
    private readonly SettingsSession _settings;
    private readonly HotkeyManager? _hotkeys;
    private SoundTileViewModel? _selected;
    private HotkeyGesture? _stopAllHotkey;
    private bool _hotkeysStarted;

    /// <param name="hotkeys">
    /// The global hotkey service. Null leaves hotkeys off (tests that are not about hotkeys). The view model owns it and disposes it.
    /// </param>
    public MainViewModel(
        StartupState startup,
        IAudioEngine engine,
        SettingsSession settings,
        IUiDispatcher dispatcher,
        TimeProvider? timeProvider = null,
        IHotkeyService? hotkeys = null)
    {
        ArgumentNullException.ThrowIfNull(startup);
        ArgumentNullException.ThrowIfNull(engine);
        ArgumentNullException.ThrowIfNull(settings);
        ArgumentNullException.ThrowIfNull(dispatcher);

        _engine = engine;
        _dispatcher = dispatcher;
        _timeProvider = timeProvider ?? TimeProvider.System;
        _settings = settings;
        _stopAllHotkey = startup.Settings.StopAllHotkey;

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

        if (hotkeys is not null)
        {
            _hotkeys = new HotkeyManager(hotkeys, Warnings);
            _hotkeys.Pressed += OnHotkeyPressed;
        }

        Sounds.CollectionChanged += (_, _) =>
        {
            OnPropertyChanged(nameof(HasSounds));
            OnPropertyChanged(nameof(SoundCountText));
            OnPropertyChanged(nameof(ProfileSummary));
            ApplyHotkeys();
        };

        SuspendHotkeysCommand = new RelayCommand(() => _hotkeys?.Suspend());
        ResumeHotkeysCommand = new RelayCommand(() => _hotkeys?.Resume());
        HotkeyStatusCommand = new RelayCommand<string>(ReportHotkeyCapture);

        AddFilesCommand = new AsyncRelayCommand<string[]>(
            paths => AddFilesAsync(paths ?? []),
            AsyncRelayCommandOptions.AllowConcurrentExecutions);
        StopAllCommand = new RelayCommand(_engine.StopAll);
        SelectSoundCommand = new RelayCommand<SoundTileViewModel>(SelectSound);
        CloseEditCommand = new RelayCommand(() => Selected = null);
        RemoveSelectedCommand = new RelayCommand(() =>
        {
            if (Selected is { } tile)
            {
                RemoveSound(tile);
            }
        });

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
    /// The hotkey that fades every sound out, from any application. Saved in the app settings. A gesture that breaks the hotkey
    /// rules is kept but not registered, with a warning.
    /// </summary>
    public HotkeyGesture? StopAllHotkey
    {
        get => _stopAllHotkey;
        set
        {
            if (!SetProperty(ref _stopAllHotkey, value))
            {
                return;
            }

            ApplyHotkeys();
            _ = SaveStopAllHotkeyAsync(value);
        }
    }

    /// <summary>Runs when a hotkey capture box gets focus: unregisters every hotkey so the keystroke reaches the box.</summary>
    public IRelayCommand SuspendHotkeysCommand { get; }

    /// <summary>Runs when a hotkey capture box loses focus: registers the hotkeys again.</summary>
    public IRelayCommand ResumeHotkeysCommand { get; }

    /// <summary>Receives the reason a captured combination was rejected, or null to clear that warning.</summary>
    public IRelayCommand<string> HotkeyStatusCommand { get; }

    /// <summary>The tile the edit panel is showing, or null when the panel is closed.</summary>
    public SoundTileViewModel? Selected
    {
        get => _selected;
        private set
        {
            var previous = _selected;
            if (!SetProperty(ref _selected, value))
            {
                return;
            }

            if (previous is not null)
            {
                previous.IsSelected = false;
            }

            if (value is not null)
            {
                value.IsSelected = true;
            }

            OnPropertyChanged(nameof(HasSelection));
        }
    }

    public bool HasSelection => Selected is not null;

    /// <summary>Right-clicking a tile calls this. Opens the edit panel on that tile.</summary>
    public IRelayCommand<SoundTileViewModel> SelectSoundCommand { get; }

    /// <summary>Closes the edit panel. Bound to its close button and to Esc.</summary>
    public IRelayCommand CloseEditCommand { get; }

    /// <summary>Removes the tile the edit panel is showing.</summary>
    public IRelayCommand RemoveSelectedCommand { get; }

    /// <summary>
    /// Brings both outputs up on the saved devices, then loads the startup profile's sounds. The monitor goes first so the cable
    /// can tell whether it would share the monitor's device. Call once, after the window is showing, so a slow device or a long
    /// list of files never delays the window.
    /// </summary>
    public async Task InitializeAsync(CancellationToken cancellationToken = default)
    {
        await Monitor.InitializeAsync(cancellationToken);
        await Cable.InitializeAsync(cancellationToken);

        _hotkeysStarted = true;
        ApplyHotkeys();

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

    private SoundTileViewModel CreateTile(SoundEntry entry)
    {
        var tile = new SoundTileViewModel(entry, _engine, _dispatcher, _timeProvider, Warnings);
        tile.PropertyChanged += OnTileChanged;
        return tile;
    }

    /// <summary>Unregisters every hotkey. Call when the app exits.</summary>
    public void Dispose() => _hotkeys?.Dispose();

    // ---- Hotkeys -----------------------------------------------------------------------------------------------

    /// <summary>
    /// Registers the stop-all hotkey and every sound's hotkey in place of what was registered before, and updates the
    /// hotkey warnings. Does nothing until <see cref="InitializeAsync"/> has brought the outputs up.
    /// </summary>
    public void ApplyHotkeys()
    {
        if (_hotkeys is null || !_hotkeysStarted)
        {
            return;
        }

        var bindings = new List<HotkeyBinding>();
        if (StopAllHotkey is { } stopAll)
        {
            bindings.Add(new HotkeyBinding(HotkeyManager.StopAllKey, "Stop All", stopAll));
        }

        foreach (var tile in Sounds)
        {
            if (tile.Hotkey is { } gesture)
            {
                bindings.Add(new HotkeyBinding(tile.Id.ToString(), tile.Name, gesture));
            }
        }

        _hotkeys.Apply(bindings);
    }

    private void OnTileChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName is nameof(SoundTileViewModel.Hotkey))
        {
            ApplyHotkeys();
        }
    }

    private void OnHotkeyPressed(string key)
    {
        if (key == HotkeyManager.StopAllKey)
        {
            _engine.StopAll();
            return;
        }

        // Same action as a click: does nothing for a tile that is loading or broken.
        Sounds.FirstOrDefault(tile => tile.Id.ToString() == key)?.TriggerCommand.Execute(null);
    }

    private void ReportHotkeyCapture(string? rejection)
    {
        if (string.IsNullOrWhiteSpace(rejection))
        {
            Warnings.Clear(HotkeyCaptureWarningKey);
        }
        else
        {
            Warnings.Set(HotkeyCaptureWarningKey, $"That hotkey wasn't applied. {rejection}", dismissible: true);
        }
    }

    private async Task SaveStopAllHotkeyAsync(HotkeyGesture? gesture)
    {
        try
        {
            await _settings.UpdateAsync(s => s with { StopAllHotkey = gesture });
            Warnings.Clear("settings-save");
        }
        catch (Exception ex)
        {
            Warnings.Set(
                "settings-save",
                $"Your Stop All hotkey couldn't be saved ({ex.Message}). It will apply until you close Tapdeck.",
                dismissible: true);
        }
    }

    private void SelectSound(SoundTileViewModel? tile)
    {
        // Only a tile still on the board can be edited.
        if (tile is not null && Sounds.Contains(tile))
        {
            Selected = tile;
        }
    }

    /// <summary>Forgets the sound in the engine, takes its tile off the grid and closes the edit panel if it was showing it.</summary>
    private void RemoveSound(SoundTileViewModel tile)
    {
        if (!Sounds.Remove(tile))
        {
            return;
        }

        tile.PropertyChanged -= OnTileChanged;
        _engine.RemoveClip(tile.Id);
        tile.Detach();

        if (Selected == tile)
        {
            Selected = null;
        }
    }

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
