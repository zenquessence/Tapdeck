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
        private const string FilesSkippedKey = "files-skipped";
    private const string HotkeyCaptureWarningKey = "hotkey-capture";
    private const string ProfileOpenKey = "profile-open";
    private const string ProfileSaveKey = "profile-save";
    private const string ProfileErrorKey = "profile-error";
    private const int MaxSkippedNamesShown = 3;

    private readonly IAudioEngine _engine;
    private readonly IUiDispatcher _dispatcher;
    private readonly TimeProvider _timeProvider;
    private readonly List<SoundTileViewModel> _startupTiles;
    private readonly SettingsSession _settings;
    private readonly HotkeyManager? _hotkeys;
    private readonly ProfileSession _session;
    private readonly IProfileStore? _profileStore;
    private readonly IDialogService? _dialogs;
    private bool _replacingBoard;
    private bool _isProfileMenuOpen;
    private SoundTileViewModel? _selected;
    private HotkeyGesture? _stopAllHotkey;
    private bool _hotkeysStarted;
    private bool _keepRunningInTray;
    private string _filterText = string.Empty;

    /// <param name="profileStore">Reads and writes profile files. Null turns the profile commands off (tests that are not about them).</param>
    /// <param name="dialogs">The file and prompt dialogs for the profile commands. Null turns the profile commands off.</param>
    /// <param name="hotkeys">
    /// The global hotkey service. Null leaves hotkeys off (tests that are not about hotkeys). The view model owns it and disposes it.
    /// </param>
    public MainViewModel(
        StartupState startup,
        IAudioEngine engine,
        SettingsSession settings,
        IUiDispatcher dispatcher,
        TimeProvider? timeProvider = null,
        IHotkeyService? hotkeys = null,
        IProfileStore? profileStore = null,
        IDialogService? dialogs = null)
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
        _keepRunningInTray = startup.Settings.KeepRunningInTray;

        _profileStore = profileStore;
        _dialogs = dialogs;
        _session = new ProfileSession(startup.ProfilePath, startup.Profile);
        _session.Changed += () =>
        {
            OnPropertyChanged(nameof(ProfileName));
            OnPropertyChanged(nameof(IsDirty));
            OnPropertyChanged(nameof(ProfileSummary));
        };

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
            OnPropertyChanged(nameof(HasNoMatches));
            OnPropertyChanged(nameof(SoundCountText));
            OnPropertyChanged(nameof(ProfileSummary));
            if (!_replacingBoard)
            {
                _session.MarkDirty();
                ApplyHotkeys();
            }
        };

        // A device that stops takes its loops with it.
        _engine.OutputStatusChanged += OnOutputStatusChanged;

        SuspendHotkeysCommand = new RelayCommand(() => _hotkeys?.Suspend());
        ResumeHotkeysCommand = new RelayCommand(() => _hotkeys?.Resume());
        HotkeyStatusCommand = new RelayCommand<string>(ReportHotkeyCapture);

        AddFilesCommand = new AsyncRelayCommand<string[]>(
            paths => AddFilesAsync(paths ?? []),
            AsyncRelayCommandOptions.AllowConcurrentExecutions);
        StopAllCommand = new RelayCommand(StopAll);
        ClearFilterCommand = new RelayCommand(() => FilterText = string.Empty);
        SelectSoundCommand = new RelayCommand<SoundTileViewModel>(SelectSound);
        CloseEditCommand = new RelayCommand(() =>
        {
            if (!IsProfileMenuOpen && Selected is null)
            {
                FilterText = string.Empty; // nothing else to close, so Esc ends the search
                return;
            }

            IsProfileMenuOpen = false;
            Selected = null;
        });
        ToggleProfileMenuCommand = new RelayCommand(() => IsProfileMenuOpen = !IsProfileMenuOpen);
        NewProfileCommand = new AsyncRelayCommand(() =>
        {
            IsProfileMenuOpen = false;
            return NewProfileAsync();
        });
        OpenProfileCommand = new AsyncRelayCommand(() =>
        {
            IsProfileMenuOpen = false;
            return OpenProfileAsync();
        });
        SaveProfileCommand = new AsyncRelayCommand(() =>
        {
            IsProfileMenuOpen = false;
            return SaveAsync();
        });
        SaveProfileAsCommand = new AsyncRelayCommand(() =>
        {
            IsProfileMenuOpen = false;
            return SaveAsAsync();
        });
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
    public string ProfileName => _session.Name;

    /// <summary>True when the board has changed since the profile was opened or saved.</summary>
    public bool IsDirty => _session.IsDirty;

    /// <summary>The sound tiles, in grid order.</summary>
    public ObservableCollection<SoundTileViewModel> Sounds { get; } = [];

    public bool HasSounds => Sounds.Count > 0;

    /// <summary>"No sounds", "1 sound" or "N sounds".</summary>
    public string SoundCountText => SoundCountTextFor(Sounds.Count);

    public string ProfileSummary => $"{ProfileName}{(IsDirty ? " *" : string.Empty)} \u00B7 {SoundCountText}";

    /// <summary>
    /// The search box. Shows only the sounds whose name contains this text, ignoring case and surrounding spaces. Tiles that are
    /// hidden stay on the board and keep their hotkeys. Renaming a sound does not hide it until the text changes.
    /// </summary>
    public string FilterText
    {
        get => _filterText;
        set
        {
            if (!SetProperty(ref _filterText, value ?? string.Empty))
            {
                return;
            }

            var text = _filterText.Trim();
            foreach (var tile in Sounds)
            {
                tile.IsFilteredOut = !tile.Name.Contains(text, StringComparison.CurrentCultureIgnoreCase);
            }

            OnPropertyChanged(nameof(HasFilter));
            OnPropertyChanged(nameof(HasNoMatches));
            OnPropertyChanged(nameof(NoMatchesText));
        }
    }

    public bool HasFilter => FilterText.Length > 0;

    /// <summary>True when there are sounds but the search hides them all.</summary>
    public bool HasNoMatches => HasSounds && Sounds.All(tile => tile.IsFilteredOut);

    public string NoMatchesText => $"No sounds match \"{FilterText.Trim()}\"";

    public WarningsViewModel Warnings { get; }

    public OutputSelectorViewModel Monitor { get; }

    public OutputSelectorViewModel Cable { get; }

    /// <summary>Adds the dropped files as sounds. Receives the file paths from the window's drop.</summary>
    public IAsyncRelayCommand<string[]> AddFilesCommand { get; }

    /// <summary>Fades every sound out.</summary>
    public IRelayCommand StopAllCommand { get; }

    /// <summary>Empties the search box.</summary>
    public IRelayCommand ClearFilterCommand { get; }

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

    /// <summary>
    /// When on (the default), closing or minimizing the window hides it to the tray and the app keeps running. Saved in the app
    /// settings. The window and tray read it when the user closes or minimizes, so a change applies at once.
    /// </summary>
    public bool KeepRunningInTray
    {
        get => _keepRunningInTray;
        set
        {
            if (SetProperty(ref _keepRunningInTray, value))
            {
                _ = SaveKeepRunningInTrayAsync(value);
            }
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

    /// <summary>True while the Profile menu is showing.</summary>
    public bool IsProfileMenuOpen
    {
        get => _isProfileMenuOpen;
        set => SetProperty(ref _isProfileMenuOpen, value);
    }

    public IRelayCommand ToggleProfileMenuCommand { get; }

    /// <summary>Starts an empty untitled profile, after asking about unsaved changes.</summary>
    public IAsyncRelayCommand NewProfileCommand { get; }

    /// <summary>Asks for a profile file and opens it, after asking about unsaved changes.</summary>
    public IAsyncRelayCommand OpenProfileCommand { get; }

    /// <summary>Saves to the profile file, or asks for one while the profile is untitled.</summary>
    public IAsyncRelayCommand SaveProfileCommand { get; }

    /// <summary>Asks for a file and saves the profile there.</summary>
    public IAsyncRelayCommand SaveProfileAsCommand { get; }

    /// <summary>Right-clicking a tile calls this. Opens the edit panel on that tile.</summary>
    public IRelayCommand<SoundTileViewModel> SelectSoundCommand { get; }

    /// <summary>Closes the edit panel or the profile menu. With neither open, clears the search. Bound to the close button and to Esc.</summary>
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

        if (tiles.Count > 0)
        {
            FilterText = string.Empty; // so the new tiles are seen
        }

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
    public void Dispose()
    {
        _engine.OutputStatusChanged -= OnOutputStatusChanged;
        _hotkeys?.Dispose();
    }

    private void StopAll()
    {
        _engine.StopAll();
        RefreshLooping();
    }

    private void RefreshLooping()
    {
        foreach (var tile in Sounds)
        {
            tile.RefreshLooping();
        }
    }

    /// <summary>Runs on whatever thread the engine changed the status on.</summary>
    private void OnOutputStatusChanged(object? sender, OutputStatusChangedEventArgs e) => _dispatcher.Post(RefreshLooping);

    // ---- Profiles ----------------------------------------------------------------------------------------------

    /// <summary>
    /// Starts an empty untitled profile. Asks first when there are unsaved changes. Returns false when the user cancels or a
    /// save fails. Never throws: a failure becomes a warning.
    /// </summary>
    public Task<bool> NewProfileAsync() => GuardAsync("Starting a new profile", async () =>
    {
        if (!await ConfirmDiscardAsync())
        {
            return false;
        }

        ReplaceBoard(new Profile());
        _session.Opened(null, new Profile());
        Warnings.Clear(ProfileOpenKey);
        await SaveLastProfilePathAsync(null);
        return true;
    });

    /// <summary>
    /// Opens a profile: <paramref name="path"/>, or the file the user picks. Asks first when there are unsaved changes. The file
    /// is read before anything changes, so a bad file leaves the current profile as it was. Returns false when nothing was
    /// opened. Never throws: a failure becomes a warning.
    /// </summary>
    public Task<bool> OpenProfileAsync(string? path = null) => GuardAsync("Opening the profile", async () =>
    {
        if (_profileStore is null || _dialogs is null || !await ConfirmDiscardAsync())
        {
            return false;
        }

        path ??= _dialogs.PickProfileToOpen();
        if (string.IsNullOrWhiteSpace(path))
        {
            return false;
        }

        Profile profile;
        try
        {
            profile = await _profileStore.LoadAsync(path);
        }
        catch (Exception ex)
        {
            Warnings.Set(ProfileOpenKey, DescribeOpenFailure(path, ex), dismissible: true);
            return false;
        }

        var tiles = ReplaceBoard(profile);
        _session.Opened(path, profile);
        Warnings.Clear(ProfileOpenKey);

        var loading = Task.WhenAll(tiles.Select(tile => tile.LoadAsync()));
        await SaveLastProfilePathAsync(path);
        await loading;
        return true;
    });

    /// <summary>Saves to the profile's file, or asks for one while it is untitled. Returns false when nothing was saved.</summary>
    public Task<bool> SaveAsync() => GuardAsync("Saving the profile", async () =>
        _session.Path is { } path ? await SaveToAsync(path) : await SaveAsInnerAsync());

    /// <summary>Asks for a file and saves the profile there. Returns false when the user cancels or the save fails.</summary>
    public Task<bool> SaveAsAsync() => GuardAsync("Saving the profile", SaveAsInnerAsync);

    /// <summary>
    /// Asks what to do about unsaved changes before the window closes. True means the window may close. False means the user
    /// cancelled or a save failed, and the app stays open. Never throws.
    /// </summary>
    public Task<bool> ConfirmCloseAsync() => GuardAsync("Closing", ConfirmDiscardAsync);

    private async Task<bool> SaveAsInnerAsync()
    {
        if (_profileStore is null || _dialogs is null)
        {
            return false;
        }

        var path = _dialogs.PickProfileToSave(_session.Name, _session.Path);
        if (string.IsNullOrWhiteSpace(path) || !await SaveToAsync(path))
        {
            return false;
        }

        await SaveLastProfilePathAsync(path);
        return true;
    }

    private async Task<bool> SaveToAsync(string path)
    {
        if (_profileStore is null)
        {
            return false;
        }

        var profile = BuildProfile();
        try
        {
            await _profileStore.SaveAsync(path, profile);
        }
        catch (Exception ex)
        {
            Warnings.Set(
                ProfileSaveKey,
                $"Couldn't save {Path.GetFileName(path)}: {ex.Message} Your changes are still open.",
                dismissible: true);
            return false;
        }

        Warnings.Clear(ProfileSaveKey);
        _session.Saved(path, profile);
        return true;
    }

    /// <summary>True when it is fine to replace or close the profile: nothing unsaved, or the user saved or chose not to.</summary>
    private async Task<bool> ConfirmDiscardAsync()
    {
        if (!_session.IsDirty || _dialogs is null)
        {
            return true;
        }

        return _dialogs.ConfirmUnsaved(_session.Name) switch
        {
            UnsavedChoice.Save => await SaveAsync(),
            UnsavedChoice.DontSave => true,
            _ => false,
        };
    }

    /// <summary>The board as a profile: absolute paths and the tiles' current ids, names, volumes, modes and hotkeys.</summary>
    private Profile BuildProfile() => new()
    {
        Sounds = Sounds
            .Select(tile => new SoundEntry
            {
                Id = tile.Id,
                Name = tile.Name,
                FilePath = AbsolutePath(tile.FilePath),
                Volume = tile.Volume,
                Mode = tile.Mode,
                Color = tile.Color,
                Hotkey = tile.Hotkey,
            })
            .ToList(),
    };

    /// <summary>
    /// Stops everything, forgets the old sounds in the engine, puts the new profile's tiles on the board (Loading) and registers
    /// their hotkeys in place of the old ones. Returns the new tiles, which the caller loads.
    /// </summary>
    private List<SoundTileViewModel> ReplaceBoard(Profile profile)
    {
        _engine.StopAll();
        Selected = null;
        FilterText = string.Empty;

        var tiles = profile.Sounds.Select(CreateTile).ToList();

        _replacingBoard = true;
        try
        {
            foreach (var old in Sounds.ToList())
            {
                old.PropertyChanged -= OnTileChanged;
                _engine.RemoveClip(old.Id);
                old.Detach();
            }

            Sounds.Clear();
            foreach (var tile in tiles)
            {
                Sounds.Add(tile);
            }
        }
        finally
        {
            _replacingBoard = false;
        }

        ApplyHotkeys();
        return tiles;
    }

    private async Task SaveLastProfilePathAsync(string? path)
    {
        try
        {
            await _settings.UpdateAsync(s => s with { LastProfilePath = path });
            Warnings.Clear("settings-save");
        }
        catch (Exception ex)
        {
            Warnings.Set(
                "settings-save",
                $"Tapdeck couldn't remember the open profile ({ex.Message}). It will not reopen at the next start.",
                dismissible: true);
        }
    }

    /// <summary>Runs a profile operation so that nothing it throws escapes: the failure becomes a warning and the result is false.</summary>
    private async Task<bool> GuardAsync(string what, Func<Task<bool>> operation)
    {
        try
        {
            return await operation();
        }
        catch (Exception ex)
        {
            Warnings.Set(ProfileErrorKey, $"{what} failed: {ex.Message}", dismissible: true);
            return false;
        }
    }

    private static string DescribeOpenFailure(string path, Exception ex)
    {
        var name = Path.GetFileName(path);
        return ex switch
        {
            ProfileFormatException => $"{ex.Message} The current profile is unchanged.",
            FileNotFoundException or DirectoryNotFoundException => $"Couldn't open {name}: the file wasn't found. The current profile is unchanged.",
            _ => $"Couldn't open {name}: {ex.Message} The current profile is unchanged.",
        };
    }

    private static string AbsolutePath(string path)
    {
        try
        {
            return string.IsNullOrWhiteSpace(path) ? path : Path.GetFullPath(path);
        }
        catch (Exception ex) when (ex is ArgumentException or NotSupportedException or PathTooLongException)
        {
            return path;
        }
    }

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
        if (_replacingBoard)
        {
            return;
        }

        switch (e.PropertyName)
        {
            case nameof(SoundTileViewModel.Hotkey):
                _session.MarkDirty();
                ApplyHotkeys();
                break;
            case nameof(SoundTileViewModel.Name):
            case nameof(SoundTileViewModel.Volume):
            case nameof(SoundTileViewModel.Mode):
            case nameof(SoundTileViewModel.Color):
            case nameof(SoundTileViewModel.FilePath):
                _session.MarkDirty();
                break;
        }
    }

    private void OnHotkeyPressed(string key)
    {
        if (key == HotkeyManager.StopAllKey)
        {
            StopAll();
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

    private async Task SaveKeepRunningInTrayAsync(bool value)
    {
        try
        {
            await _settings.UpdateAsync(s => s with { KeepRunningInTray = value });
            Warnings.Clear("settings-save");
        }
        catch (Exception ex)
        {
            Warnings.Set(
                "settings-save",
                $"Your Keep running in tray choice couldn't be saved ({ex.Message}). It will apply until you close Tapdeck.",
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

    private static string SoundCountTextFor(int count) => count switch
    {
        0 => "No sounds",
        1 => "1 sound",
        _ => $"{count} sounds",
    };
}
