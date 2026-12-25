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
/// on the tile relinks it. Use from the UI thread only. Nothing here throws: every failure is a Broken tile or a warning.
/// </summary>
public sealed class SoundTileViewModel : ObservableObject
{
    /// <summary>How long the tile stays highlighted after a trigger.</summary>
    public static readonly TimeSpan FlashDuration = TimeSpan.FromMilliseconds(150);

    private readonly IAudioEngine _engine;
    private readonly IUiDispatcher _dispatcher;
    private readonly TimeProvider _timeProvider;
    private readonly WarningsViewModel _warnings;

    private ITimer? _flashTimer;
    private int _flashGeneration;
    private bool _isFlashing;
    private bool _isRelinking;

    private string _filePath;
    private SoundTileState _state = SoundTileState.Loading;
    private string _statusText = LoadingText;
    private string? _failureMessage;

    private const string LoadingText = "Loading\u2026";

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
        Name = entry.Name;
        Volume = entry.Volume;
        Mode = entry.Mode;
        Hotkey = entry.Hotkey;
        _filePath = entry.FilePath;

        _engine = engine;
        _dispatcher = dispatcher;
        _timeProvider = timeProvider;
        _warnings = warnings;

        TriggerCommand = new RelayCommand(Trigger);
        ReplaceFileCommand = new AsyncRelayCommand<string[]>(paths => ReplaceFileAsync(paths));
    }

    public Guid Id { get; }

    public string Name { get; }

    /// <summary>Linear gain, 0 to 1.</summary>
    public float Volume { get; }

    public PlaybackMode Mode { get; }

    /// <summary>Kept for the hotkey tasks. Not used by the tile yet.</summary>
    public HotkeyGesture? Hotkey { get; }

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

    /// <summary>A short line under the name: "Loading…", the reason a sound is broken, or empty when it is ready.</summary>
    public string StatusText
    {
        get => _statusText;
        private set => SetProperty(ref _statusText, value);
    }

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

    /// <summary>Plays the sound. Does nothing while the tile is loading or broken.</summary>
    public IRelayCommand TriggerCommand { get; }

    /// <summary>
    /// Takes the paths of dropped files and relinks the tile to the first supported one. A failure leaves the tile as it was
    /// and shows a warning.
    /// </summary>
    public IAsyncRelayCommand<string[]> ReplaceFileCommand { get; }

    // ---- Loading -----------------------------------------------------------------------------------------------

    /// <summary>Decodes the tile's file through the engine and sets the tile to Ready or Broken. Never throws.</summary>
    public async Task LoadAsync(CancellationToken cancellationToken = default)
    {
        var result = await TryLoadAsync(FilePath, cancellationToken);
        if (result is null)
        {
            return; // cancelled, or the app is closing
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
                return; // cancelled, or the app is closing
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

    /// <summary>Asks the engine to load. Returns null when cancelled or the app is closing; an engine failure becomes a failed result.</summary>
    private async Task<ClipLoadResult?> TryLoadAsync(string path, CancellationToken cancellationToken)
    {
        try
        {
            return await _engine.LoadClipAsync(Id, path, cancellationToken);
        }
        catch (Exception ex) when (ex is OperationCanceledException or ObjectDisposedException)
        {
            return null;
        }
        catch (Exception ex)
        {
            return ClipLoadResult.Failed(ClipLoadFailure.UnsupportedOrCorrupt, ex.Message);
        }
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
        OnPropertyChanged(nameof(ToolTipText));
    }

    private static string StatusFor(ClipLoadFailure? failure) => failure switch
    {
        ClipLoadFailure.FileNotFound => "File not found",
        ClipLoadFailure.Unreadable => "File is in use",
        ClipLoadFailure.OutOfMemory => "Too large to load",
        _ => "Can't read this file",
    };

    // ---- Playing -----------------------------------------------------------------------------------------------

    private void Trigger()
    {
        if (State != SoundTileState.Ready)
        {
            return;
        }

        _engine.Play(Id, Volume, Mode == PlaybackMode.Restart ? RetriggerMode.Restart : RetriggerMode.Overlap);
        Flash();
    }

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
