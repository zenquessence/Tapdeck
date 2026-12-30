using System.IO;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Tapdeck.App.Services;
using Tapdeck.Audio;
using Tapdeck.Audio.Clips;
using Tapdeck.Core.Hotkeys;
using Tapdeck.Core.Profiles;

namespace Tapdeck.App.ViewModels;

/// <summary>Where a sound tile is in its life: waiting for the clip to decode, ready to play, or unable to load.</summary>
public enum SoundTileState
{
    Loading,
    Ready,
    Broken,
}

/// <summary>
/// One sound button in the grid. Starts <see cref="SoundTileState.Loading"/>; <see cref="LoadAsync"/> decodes the clip through the
/// engine and moves it to Ready or Broken. Clicking plays the sound (only when Ready) and flashes the tile briefly. Dropping a file
/// on the tile relinks it. The edit panel changes the name, volume and mode; those apply to the next trigger. Use from the UI
/// thread only. Nothing here throws: every failure is a Broken tile or a warning.
/// </summary>
public sealed class SoundTileViewModel : ObservableObject
{
    /// <summary>How long the tile stays highlighted after a trigger.</summary>
    public static readonly TimeSpan FlashDuration = TimeSpan.FromMilliseconds(150);

    private const string LoadingText = "Loading\u2026";
    private const string LoopingText = "Looping";
    private const string FallbackName = "Untitled sound";

    private readonly IAudioEngine _engine;
    private readonly IUiDispatcher _dispatcher;
    private readonly TimeProvider _timeProvider;
    private readonly WarningsViewModel _warnings;

    private ITimer? _flashTimer;
    private int _flashGeneration;
    private bool _isFlashing;
    private bool _isRelinking;
    private bool _isRemoved;
    private bool _isSelected;

    private string _name;
    private float _volume;
    private PlaybackMode _mode;
    private TileColor _color;
    private bool _isLooping;
    private bool _isFilteredOut;
    private HotkeyGesture? _hotkey;
    private string _filePath;
    private SoundTileState _state = SoundTileState.Loading;
    private string _statusText = LoadingText;
    private string? _failureMessage;

    public SoundTileViewModel(
        SoundEntry entry,
        IAudioEngine engine,
        IUiDispatcher dispatcher,
        TimeProvider timeProvider,
        WarningsViewModel warnings)
    {
        ArgumentNullException.ThrowIfNull(entry);
        ArgumentNullException.ThrowIfNull(engine);
        ArgumentNullException.ThrowIfNull(dispatcher);
        ArgumentNullException.ThrowIfNull(timeProvider);
        ArgumentNullException.ThrowIfNull(warnings);

        Id = entry.Id;
        _name = NameOrFallback(entry.Name);
        _volume = ClampVolume(entry.Volume);
        _mode = entry.Mode;
        _color = entry.Color;
        _hotkey = entry.Hotkey;
        _filePath = entry.FilePath;

        _engine = engine;
        _dispatcher = dispatcher;
        _timeProvider = timeProvider;
        _warnings = warnings;

        TriggerCommand = new RelayCommand(Trigger);
        ReplaceFileCommand = new AsyncRelayCommand<string[]>(paths => ReplaceFileAsync(paths));
        SetModeCommand = new RelayCommand<PlaybackMode>(mode => Mode = mode);
    }

    /// <summary>The choices in the edit panel's colour row, in order.</summary>
    public static IReadOnlyList<TileColor> Colors { get; } = Enum.GetValues<TileColor>();

    public Guid Id { get; }

    /// <summary>The sound's name, without surrounding spaces. A blank name is refused and the previous name is kept.</summary>
    public string Name
    {
        get => _name;
        set
        {
            var trimmed = value?.Trim();
            if (string.IsNullOrEmpty(trimmed))
            {
                // A sound always has a name. Raise the change again so a text box showing the blank text shows the name back.
                OnPropertyChanged(nameof(Name));
                return;
            }

            SetProperty(ref _name, trimmed);
        }
    }

    /// <summary>Linear gain, 0 to 1. Values outside that range are clamped; NaN is ignored.</summary>
    public float Volume
    {
        get => _volume;
        set
        {
            if (float.IsNaN(value))
            {
                return;
            }

            if (SetProperty(ref _volume, ClampVolume(value)))
            {
                OnPropertyChanged(nameof(VolumePercent));
            }
        }
    }

    /// <summary>The volume as a whole percentage, 0 to 100. The edit panel's slider works in this unit.</summary>
    public double VolumePercent
    {
        get => Math.Round(Volume * 100d);
        set => Volume = (float)(value / 100d);
    }

    public PlaybackMode Mode
    {
        get => _mode;
        set
        {
            if (SetProperty(ref _mode, value))
            {
                OnPropertyChanged(nameof(IsOverlapMode));
                OnPropertyChanged(nameof(IsRestartMode));
                OnPropertyChanged(nameof(IsLoopMode));
            }
        }
    }

    /// <summary>The tile's tint.</summary>
    public TileColor Color
    {
        get => _color;
        set => SetProperty(ref _color, value);
    }

    public bool IsOverlapMode => Mode == PlaybackMode.Overlap;

    public bool IsRestartMode => Mode == PlaybackMode.Restart;

    public bool IsLoopMode => Mode == PlaybackMode.Loop;

    /// <summary>
    /// The sound's global hotkey, or null for none. A gesture that breaks the hotkey rules is kept (so saving never deletes it)
    /// but is not registered; the main view model warns about it.
    /// </summary>
    public HotkeyGesture? Hotkey
    {
        get => _hotkey;
        set
        {
            if (SetProperty(ref _hotkey, value))
            {
                OnPropertyChanged(nameof(HotkeyText));
                OnPropertyChanged(nameof(HasHotkey));
            }
        }
    }

    /// <summary>The hotkey as a label such as <c>Ctrl+F1</c>, for the badge on the tile. Empty when there is none.</summary>
    public string HotkeyText => Hotkey?.ToDisplayString() ?? string.Empty;

    public bool HasHotkey => Hotkey is not null;

    public string FilePath
    {
        get => _filePath;
        private set
        {
            if (SetProperty(ref _filePath, value))
            {
                OnPropertyChanged(nameof(ToolTipText));
            }
        }
    }

    public SoundTileState State
    {
        get => _state;
        private set
        {
            if (SetProperty(ref _state, value))
            {
                OnPropertyChanged(nameof(IsLoading));
                OnPropertyChanged(nameof(IsReady));
                OnPropertyChanged(nameof(IsBroken));
            }
        }
    }

    public bool IsLoading => State == SoundTileState.Loading;

    public bool IsReady => State == SoundTileState.Ready;

    public bool IsBroken => State == SoundTileState.Broken;

    /// <summary>
    /// A short line under the name: "Loading…", the reason a sound is broken, "Looping" while it loops, or empty when it is ready.
    /// </summary>
    public string StatusText
    {
        get => IsLooping && IsReady ? LoopingText : _statusText;
        private set => SetProperty(ref _statusText, value);
    }

    /// <summary>The full message for a broken tile, from the engine. Null when the tile is not broken or gave no message.</summary>
    public string? FailureMessage => _failureMessage;

    /// <summary>
    /// The tile's tooltip. A broken tile gets the full message, the file path and a hint to relink; other tiles show the path.
    /// </summary>
    public string ToolTipText
    {
        get
        {
            if (State != SoundTileState.Broken)
            {
                return FilePath;
            }

            var lines = new List<string>(3);
            if (!string.IsNullOrWhiteSpace(_failureMessage))
            {
                lines.Add(_failureMessage);
            }

            lines.Add(FilePath);
            lines.Add($"Drop a {SupportedAudioFiles.FormatsText} file on this tile to relink it.");
            return string.Join(Environment.NewLine, lines);
        }
    }

    /// <summary>True for a moment after the sound is triggered. The tile highlights while it is set.</summary>
    public bool IsFlashing
    {
        get => _isFlashing;
        private set => SetProperty(ref _isFlashing, value);
    }

    /// <summary>True while the sound repeats. The next trigger stops it. Kept up to date by <see cref="RefreshLooping"/>.</summary>
    public bool IsLooping
    {
        get => _isLooping;
        private set
        {
            if (SetProperty(ref _isLooping, value))
            {
                OnPropertyChanged(nameof(StatusText));
            }
        }
    }

    /// <summary>True while the board's search hides this tile. Its hotkey still works. Set by the main view model.</summary>
    public bool IsFilteredOut
    {
        get => _isFilteredOut;
        internal set => SetProperty(ref _isFilteredOut, value);
    }

    /// <summary>True while the edit panel is showing this tile. Set by the main view model, which keeps one tile selected at most.</summary>
    public bool IsSelected
    {
        get => _isSelected;
        internal set => SetProperty(ref _isSelected, value);
    }

    /// <summary>Plays the sound. Does nothing while the tile is loading or broken.</summary>
    public IRelayCommand TriggerCommand { get; }

    /// <summary>
    /// Takes the paths of dropped files and relinks the tile to the first supported one. A failure leaves the tile as it was
    /// and shows a warning.
    /// </summary>
    public IAsyncRelayCommand<string[]> ReplaceFileCommand { get; }

    /// <summary>Sets <see cref="Mode"/> from the edit panel's segmented toggle.</summary>
    public IRelayCommand<PlaybackMode> SetModeCommand { get; }

    // ---- Loading -----------------------------------------------------------------------------------------------

    /// <summary>Decodes the tile's file through the engine and sets the tile to Ready or Broken. Never throws.</summary>
    public async Task LoadAsync(CancellationToken cancellationToken = default)
    {
        if (_isRemoved)
        {
            return;
        }

        var result = await TryLoadAsync(FilePath, cancellationToken);
        if (result is null)
        {
            return; // cancelled, the app is closing, or the sound was removed while loading
        }

        if (result.Succeeded)
        {
            SetReady();
        }
        else
        {
            SetBroken(result.Failure, result.Message);
        }
    }

    /// <summary>
    /// Called when the sound is removed from the board. Clears this tile's relink warning and stops the flash timer. A load
    /// still in flight will drop its clip when it finishes, because the engine would otherwise keep a sound nobody can play.
    /// </summary>
    public void Detach()
    {
        _isRemoved = true;
        _flashTimer?.Dispose();
        _flashTimer = null;
        _warnings.Clear(RelinkWarningKey);
    }

    // ---- Relinking ---------------------------------------------------------------------------------------------

    /// <summary>
    /// Replaces the sound's file with the first supported one in <paramref name="paths"/>. The tile keeps its name, volume, mode
    /// and hotkey. If nothing can be used, or the file does not load, the tile is left exactly as it was and a warning says why.
    /// A failed relink never removes the clip that is already loaded. Ignored while the tile is loading or already relinking.
    /// </summary>
    public async Task ReplaceFileAsync(IReadOnlyList<string>? paths, CancellationToken cancellationToken = default)
    {
        if (State == SoundTileState.Loading || _isRelinking)
        {
            return;
        }

        var newPath = paths?.FirstOrDefault(SupportedAudioFiles.IsSupported);
        if (newPath is null)
        {
            WarnRelink($"Couldn't relink \"{Name}\": drop a {SupportedAudioFiles.FormatsText} file.");
            return;
        }

        _isRelinking = true;
        try
        {
            var result = await TryLoadAsync(newPath, cancellationToken);
            if (result is null)
            {
                return; // cancelled, the app is closing, or the sound was removed while loading
            }

            if (!result.Succeeded)
            {
                WarnRelink($"Couldn't relink \"{Name}\" to {Path.GetFileName(newPath)}: {ReasonFor(result)}");
                return;
            }

            FilePath = newPath;
            SetReady();
            _warnings.Clear(RelinkWarningKey);
        }
        finally
        {
            _isRelinking = false;
        }
    }

    private string RelinkWarningKey => $"relink:{Id}";

    private void WarnRelink(string message) => _warnings.Set(RelinkWarningKey, message, dismissible: true);

    private static string ReasonFor(ClipLoadResult result) =>
        string.IsNullOrWhiteSpace(result.Message) ? StatusFor(result.Failure) : result.Message;

    /// <summary>
    /// Asks the engine to load. Returns null when cancelled, when the app is closing, or when the sound was removed while the load
    /// ran (in which case the clip the engine just stored is dropped again). An engine failure becomes a failed result.
    /// </summary>
    private async Task<ClipLoadResult?> TryLoadAsync(string path, CancellationToken cancellationToken)
    {
        ClipLoadResult result;
        try
        {
            result = await _engine.LoadClipAsync(Id, path, cancellationToken);
        }
        catch (Exception ex) when (ex is OperationCanceledException or ObjectDisposedException)
        {
            return null;
        }
        catch (Exception ex)
        {
            result = ClipLoadResult.Failed(ClipLoadFailure.UnsupportedOrCorrupt, ex.Message);
        }

        if (_isRemoved)
        {
            _engine.RemoveClip(Id);
            return null;
        }

        return result;
    }

    private void SetReady()
    {
        _failureMessage = null;
        State = SoundTileState.Ready;
        StatusText = string.Empty;
        OnPropertyChanged(nameof(ToolTipText));
    }

    private void SetBroken(ClipLoadFailure? failure, string message)
    {
        _failureMessage = string.IsNullOrWhiteSpace(message) ? null : message;
        State = SoundTileState.Broken;
        StatusText = StatusFor(failure);
        OnPropertyChanged(nameof(FailureMessage));
        OnPropertyChanged(nameof(ToolTipText));
    }

    private static string StatusFor(ClipLoadFailure? failure) => failure switch
    {
        ClipLoadFailure.FileNotFound => "File not found",
        ClipLoadFailure.Unreadable => "File is in use",
        ClipLoadFailure.OutOfMemory => "Too large to load",
        _ => "Can't read this file",
    };

    private static string NameOrFallback(string? name)
    {
        var trimmed = name?.Trim();
        return string.IsNullOrEmpty(trimmed) ? FallbackName : trimmed;
    }

    private static float ClampVolume(float volume) => float.IsNaN(volume) ? 1f : Math.Clamp(volume, 0f, 1f);

    // ---- Playing -----------------------------------------------------------------------------------------------

    private void Trigger()
    {
        if (State != SoundTileState.Ready)
        {
            return;
        }

        var mode = Mode switch
        {
            PlaybackMode.Restart => RetriggerMode.Restart,
            PlaybackMode.Loop => RetriggerMode.Loop,
            _ => RetriggerMode.Overlap,
        };

        _engine.Play(Id, Volume, mode);
        RefreshLooping();
        Flash();
    }

    /// <summary>Asks the engine whether the sound is looping. Call after anything that can start or end a loop.</summary>
    internal void RefreshLooping() => IsLooping = _engine.IsLooping(Id);

    private void Flash()
    {
        _flashGeneration++;
        IsFlashing = true;

        _flashTimer ??= _timeProvider.CreateTimer(OnFlashElapsed, null, Timeout.InfiniteTimeSpan, Timeout.InfiniteTimeSpan);
        _flashTimer.Change(FlashDuration, Timeout.InfiniteTimeSpan); // restarts the countdown on every trigger
    }

    private void OnFlashElapsed(object? state)
    {
        // Runs on a timer thread. A trigger between now and the posted work running starts a new countdown, so only the
        // latest trigger's timer may clear the flag.
        var generation = Volatile.Read(ref _flashGeneration);
        _dispatcher.Post(() =>
        {
            if (generation == _flashGeneration)
            {
                IsFlashing = false;
            }
        });
    }
}
