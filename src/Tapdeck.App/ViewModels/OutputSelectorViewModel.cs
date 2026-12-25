using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using Tapdeck.App.Services;
using Tapdeck.Audio;
using Tapdeck.Core.Settings;

namespace Tapdeck.App.ViewModels;

/// <summary>
/// The device dropdown for one output (monitor or cable). Offers "System default" (monitor) or "None" (cable) plus every device
/// that is connected. Saves the user's choice in the settings, applies it to the engine, and keeps this output's warning in the
/// warnings list up to date. Use from the UI thread only.
/// </summary>
public sealed class OutputSelectorViewModel : ObservableObject
{
    private readonly IAudioEngine _engine;
    private readonly SettingsSession _settings;
    private readonly WarningsViewModel _warnings;
    private readonly IUiDispatcher _dispatcher;

    private DeviceChoice? _selectedChoice;
    private bool _isDropDownOpen;
    private bool _suppressUserChange;
    private OutputStatus _status;
    private double _volumePercent;
    private bool _volumeSaving;
    private bool _volumeSavePending;
    private Task _volumeSaveTask = Task.CompletedTask;

    public OutputSelectorViewModel(
        OutputRole role,
        IAudioEngine engine,
        SettingsSession settings,
        WarningsViewModel warnings,
        IUiDispatcher dispatcher)
    {
        ArgumentNullException.ThrowIfNull(engine);
        ArgumentNullException.ThrowIfNull(settings);
        ArgumentNullException.ThrowIfNull(warnings);
        ArgumentNullException.ThrowIfNull(dispatcher);

        Role = role;
        _engine = engine;
        _settings = settings;
        _warnings = warnings;
        _dispatcher = dispatcher;
        _status = engine.GetStatus(role);
        _volumePercent = SavedVolumePercent;

        engine.OutputStatusChanged += OnEngineStatusChanged;
    }

    public OutputRole Role { get; }

    public string Label => Role == OutputRole.Monitor ? "Monitor" : "Cable";

    /// <summary>What the dropdown lists. Rebuilt by <see cref="RefreshChoices"/>.</summary>
    public ObservableCollection<DeviceChoice> Choices { get; } = [];

    /// <summary>The entry the dropdown shows as chosen. Setting it from the UI chooses that device.</summary>
    public DeviceChoice? SelectedChoice
    {
        get => _selectedChoice;
        set
        {
            if (value is null || Equals(value, _selectedChoice))
            {
                // The ComboBox clears its selection while the list is rebuilt. That is not a choice.
                return;
            }

            _selectedChoice = value;
            OnPropertyChanged();

            if (!_suppressUserChange)
            {
                _ = ApplyChoiceAsync(value);
            }
        }
    }

    /// <summary>Bound to the dropdown. Opening it re-reads the list of devices, so a newly connected device is there to pick.</summary>
    public bool IsDropDownOpen
    {
        get => _isDropDownOpen;
        set
        {
            if (SetProperty(ref _isDropDownOpen, value) && value)
            {
                RefreshChoices();
            }
        }
    }

    /// <summary>The engine's latest report on this output.</summary>
    public OutputStatus Status
    {
        get => _status;
        private set => SetProperty(ref _status, value);
    }

    /// <summary>
    /// This output's level as a whole percentage, 0 to 100. Setting it from the slider applies it to the engine at once, so it is
    /// heard while the slider moves, and then saves it. Saves that pile up during a drag are merged into one write of the last value.
    /// </summary>
    public double VolumePercent
    {
        get => _volumePercent;
        set
        {
            if (double.IsNaN(value))
            {
                return;
            }

            var percent = Math.Clamp(Math.Round(value), 0, AppSettings.MaxVolumePercent);
            if (!SetProperty(ref _volumePercent, percent))
            {
                return;
            }

            _engine.SetOutputVolume(Role, VolumeLevel);

            if (_volumeSaving)
            {
                _volumeSavePending = true;
            }
            else
            {
                _volumeSaveTask = SaveVolumeAsync();
            }
        }
    }

    /// <summary>Finishes when the volume saves started so far are done. For tests.</summary>
    public Task PendingVolumeSave => _volumeSaveTask;

    private float VolumeLevel => (float)(_volumePercent / 100d);

    private string WarningKey => $"output:{Role}";

    private string? SavedDeviceId => Role == OutputRole.Monitor ? _settings.Current.MonitorDeviceId : _settings.Current.CableDeviceId;

    private int SavedVolumePercent => Math.Clamp(
        Role == OutputRole.Monitor ? _settings.Current.MonitorVolumePercent : _settings.Current.CableVolumePercent,
        0,
        AppSettings.MaxVolumePercent);

    private string? SavedDeviceName => Role == OutputRole.Monitor ? _settings.Current.MonitorDeviceName : _settings.Current.CableDeviceName;

    // ---- Startup -----------------------------------------------------------------------------------------------

    /// <summary>Shows the saved choice and brings the output up on it. Call once at startup.</summary>
    public async Task InitializeAsync(CancellationToken cancellationToken = default)
    {
        RefreshChoices();

        // Before the device opens, so the first sound is already at the saved level.
        _engine.SetOutputVolume(Role, VolumeLevel);

        try
        {
            var status = await _engine.ConfigureOutputAsync(Role, SavedDeviceId, cancellationToken);
            ApplyStatus(status);
        }
        catch (ObjectDisposedException)
        {
            // The app is closing.
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            ReportEngineError($"Couldn't start the {Label.ToLowerInvariant()} output", ex);
        }
    }

    // ---- The dropdown ------------------------------------------------------------------------------------------

    /// <summary>
    /// Re-reads the connected devices and rebuilds the list, keeping the current choice. The saved device is always in the
    /// list: as a normal entry if it is connected, as a "not connected" entry if not, so the dropdown never changes the
    /// choice by itself.
    /// </summary>
    public void RefreshChoices()
    {
        IReadOnlyList<AudioDeviceInfo> devices;
        try
        {
            devices = _engine.GetRenderDevices();
        }
        catch (Exception ex)
        {
            // Keep the list as it is. The dropdown reads the devices again the next time it opens.
            _warnings.Set(
                $"{WarningKey}:devices",
                $"Couldn't read the list of {Label.ToLowerInvariant()} devices: {ex.Message}",
                dismissible: true);
            return;
        }

        _warnings.Clear($"{WarningKey}:devices");

        var wanted = BuildChoices(devices);
        var selection = FindSelection(wanted);

        if (Choices.SequenceEqual(wanted))
        {
            SetSelectionQuietly(Choices.First(c => Equals(c, selection)));
            return;
        }

        _suppressUserChange = true;
        try
        {
            Choices.Clear();
            foreach (var choice in wanted)
            {
                Choices.Add(choice);
            }

            _selectedChoice = selection;
            OnPropertyChanged(nameof(SelectedChoice));
        }
        finally
        {
            _suppressUserChange = false;
        }
    }

    private List<DeviceChoice> BuildChoices(IReadOnlyList<AudioDeviceInfo> devices)
    {
        var list = new List<DeviceChoice>
        {
            Role == OutputRole.Monitor
                ? new DeviceChoice(null, "System default", DeviceChoiceKind.SystemDefault)
                : new DeviceChoice(null, "None", DeviceChoiceKind.None),
        };

        list.AddRange(devices.Select(d => new DeviceChoice(d.Id, d.Name, DeviceChoiceKind.Device, d.Name)));

        var savedId = SavedDeviceId;
        if (savedId is not null && !devices.Any(d => string.Equals(d.Id, savedId, StringComparison.OrdinalIgnoreCase)))
        {
            var name = SavedDeviceName ?? "Unknown device";
            // The status comes first: the closed dropdown trims long names at the end, and "not connected" is the part
            // the user must not miss.
            list.Add(new DeviceChoice(savedId, $"Not connected: {name}", DeviceChoiceKind.NotConnected, SavedDeviceName));
        }

        return list;
    }

    private DeviceChoice FindSelection(List<DeviceChoice> choices)
    {
        var savedId = SavedDeviceId;
        if (savedId is null)
        {
            return choices[0];
        }

        return choices.FirstOrDefault(c => c.Id is not null && string.Equals(c.Id, savedId, StringComparison.OrdinalIgnoreCase))
            ?? choices[0];
    }

    private void SetSelectionQuietly(DeviceChoice choice)
    {
        if (Equals(choice, _selectedChoice))
        {
            return;
        }

        _suppressUserChange = true;
        try
        {
            _selectedChoice = choice;
            OnPropertyChanged(nameof(SelectedChoice));
        }
        finally
        {
            _suppressUserChange = false;
        }
    }

    // ---- Choosing a device -------------------------------------------------------------------------------------

    /// <summary>
    /// Chooses a device as if the user had picked it: applies it to the engine first, so the sound moves at once, then saves it.
    /// The UI reaches this through <see cref="SelectedChoice"/>. It never throws, and is public so it can be awaited in tests.
    /// </summary>
    public async Task ApplyChoiceAsync(DeviceChoice choice)
    {
        ArgumentNullException.ThrowIfNull(choice);

        try
        {
            var status = await _engine.ConfigureOutputAsync(Role, choice.Id);
            ApplyStatus(status);
        }
        catch (ObjectDisposedException)
        {
            return; // the app is closing
        }
        catch (Exception ex)
        {
            ReportEngineError($"Couldn't change the {Label.ToLowerInvariant()} device", ex);
        }

        await SaveChoiceAsync(choice);
    }

    /// <summary>
    /// Saves the choice. Any failure is a warning: this runs unobserved from the dropdown, so it must not throw. The choice
    /// stays in effect for this session.
    /// </summary>
    private async Task SaveChoiceAsync(DeviceChoice choice)
    {
        var id = choice.Kind is DeviceChoiceKind.Device or DeviceChoiceKind.NotConnected ? choice.Id : null;
        var name = id is null ? null : choice.DeviceName;

        try
        {
            await _settings.UpdateAsync(s => Role == OutputRole.Monitor
                ? s with { MonitorDeviceId = id, MonitorDeviceName = name }
                : s with { CableDeviceId = id, CableDeviceName = name });

            _warnings.Clear("settings-save");
        }
        catch (Exception ex)
        {
            _warnings.Set(
                "settings-save",
                $"Your device choice couldn't be saved ({ex.Message}). It will apply until you close Tapdeck.",
                dismissible: true);
        }
    }

    /// <summary>
    /// Saves the volume. Only one save runs at a time. If the volume moves meanwhile, the save goes round again with the latest
    /// value, so a drag writes the file a few times, not once per step. A failure is a warning, and the level stays in effect.
    /// </summary>
    private async Task SaveVolumeAsync()
    {
        _volumeSaving = true;
        try
        {
            do
            {
                _volumeSavePending = false;
                var percent = (int)_volumePercent;

                try
                {
                    await _settings.UpdateAsync(s => Role == OutputRole.Monitor
                        ? s with { MonitorVolumePercent = percent }
                        : s with { CableVolumePercent = percent });

                    _warnings.Clear("settings-save");
                }
                catch (Exception ex)
                {
                    _warnings.Set(
                        "settings-save",
                        $"Your volume setting couldn't be saved ({ex.Message}). It will apply until you close Tapdeck.",
                        dismissible: true);
                }
            }
            while (_volumeSavePending);
        }
        finally
        {
            _volumeSaving = false;
        }
    }

    private void ReportEngineError(string what, Exception ex)
    {
        _warnings.Set($"{WarningKey}:error", $"{what}: {ex.Message}", dismissible: true);
    }

    // ---- Status and warnings -----------------------------------------------------------------------------------

    /// <summary>The user pressed Retry on this output's warning.</summary>
    public async Task RetryAsync()
    {
        try
        {
            var status = await _engine.RetryOutputAsync(Role);
            ApplyStatus(status);
        }
        catch (ObjectDisposedException)
        {
            // The app is closing.
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            // The warning with the Retry button stays, so the user can try again.
            ReportEngineError($"Couldn't retry the {Label.ToLowerInvariant()} output", ex);
        }
    }

    private void OnEngineStatusChanged(object? sender, OutputStatusChangedEventArgs e)
    {
        if (e.Status.Role != Role)
        {
            return;
        }

        // The engine raises this on whatever thread caused the change.
        _dispatcher.Post(() => ApplyStatus(e.Status));
    }

    private void ApplyStatus(OutputStatus status)
    {
        Status = status;

        if (status.State == OutputState.Starting)
        {
            return; // keep showing whatever was shown until the start finishes
        }

        var warning = OutputWarningTranslator.Translate(status, SavedDeviceName);
        if (warning is null)
        {
            _warnings.Clear(WarningKey);
        }
        else if (warning.CanRetry)
        {
            _warnings.Set(WarningKey, warning.Message, "Retry", RetryAsync);
        }
        else
        {
            _warnings.Set(WarningKey, warning.Message);
        }
    }
}
