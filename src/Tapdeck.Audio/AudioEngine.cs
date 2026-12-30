using System.Diagnostics;
using Tapdeck.Audio.Clips;
using Tapdeck.Audio.Devices;
using Tapdeck.Audio.Output;

namespace Tapdeck.Audio;

/// <summary>
/// The audio engine: two outputs (monitor and cable) that every sound plays to at once.
/// <para>
/// <b>Choosing devices.</b> The monitor falls back to the system default device when its chosen device is missing. The cable
/// stays silent in that case. If the cable and the monitor would be on the same device, the cable stays silent
/// (<see cref="OutputIssue.SameDeviceAsMonitor"/>) and starts by itself as soon as either is changed. This is decided when a
/// selection changes. Changes of the Windows default device while running are not tracked.
/// </para>
/// <para>
/// <b>A device that disappears while running</b> stops only that output. The other keeps playing, and the monitor is never
/// moved to the default device behind the user's back. The user picks a device again, or retries.
/// </para>
/// <para>
/// <b>Threads.</b> Configuration calls run one at a time. <see cref="Play"/>, <see cref="StopAll"/> and <see cref="GetStatus"/>
/// may be called from any thread at any time and never wait for a configuration call.
/// </para>
/// </summary>
public sealed class AudioEngine : IAudioEngine
{
    private readonly IRenderDeviceCatalog _catalog;
    private readonly IOutputPlayerFactory _playerFactory;
    private readonly ClipLibrary _library;

    private readonly SemaphoreSlim _gate = new(1, 1);
    private readonly object _statusLock = new();

    private AudioOutput? _monitor;
    private AudioOutput? _cable;

    private OutputStatus _monitorStatus = new(OutputRole.Monitor, OutputState.Inactive, null, null);
    private OutputStatus _cableStatus = new(OutputRole.Cable, OutputState.Inactive, null, null);

    // Written only while holding _gate.
    private string? _monitorSelection;
    private string? _cableSelection;
    private string? _monitorResolvedId;

    // Kept here, not on the outputs, so a level survives a change of device and a restart of the output.
    private float _monitorVolume = 1f;
    private float _cableVolume = 1f;

    // Makes "is it looping, then stop it, otherwise start it" one step, so two triggers at once cannot start two loops.
    private readonly object _playLock = new();

    private int _disposed;

    /// <summary>Creates the engine on the real Windows audio devices.</summary>
    public AudioEngine()
        : this(new WasapiRenderDeviceCatalog(), new WasapiOutputPlayerFactory(), new ClipLibrary())
    {
    }

    internal AudioEngine(IRenderDeviceCatalog catalog, IOutputPlayerFactory playerFactory, ClipLibrary library)
    {
        ArgumentNullException.ThrowIfNull(catalog);
        ArgumentNullException.ThrowIfNull(playerFactory);
        ArgumentNullException.ThrowIfNull(library);

        _catalog = catalog;
        _playerFactory = playerFactory;
        _library = library;
    }

    public event EventHandler<OutputStatusChangedEventArgs>? OutputStatusChanged;

    // ---- Devices and status ------------------------------------------------------------------------------------

    public IReadOnlyList<AudioDeviceInfo> GetRenderDevices() => _catalog.GetActiveDevices();

    public OutputStatus GetStatus(OutputRole role)
    {
        lock (_statusLock)
        {
            return role == OutputRole.Monitor ? _monitorStatus : _cableStatus;
        }
    }

    // ---- Clips and playback ------------------------------------------------------------------------------------

    public Task<ClipLoadResult> LoadClipAsync(Guid soundId, string? path, CancellationToken cancellationToken = default) =>
        _library.LoadAsync(soundId, path, cancellationToken);

    public void RemoveClip(Guid soundId)
    {
        _library.Remove(soundId);
        lock (_playLock)
        {
            StopLoop(soundId);
        }
    }

    public bool IsLooping(Guid soundId) =>
        Volatile.Read(ref _monitor)?.IsLooping(soundId) == true || Volatile.Read(ref _cable)?.IsLooping(soundId) == true;

    public void Play(Guid soundId, float volume, RetriggerMode mode)
    {
        lock (_playLock)
        {
            // Decided here for both outputs together. If each output decided for itself, one that was connected in the middle
            // of a loop would start looping on the trigger that stops the other.
            if (StopLoop(soundId) && mode == RetriggerMode.Loop)
            {
                return;
            }

            StartPlay(soundId, volume, mode);
        }
    }

    /// <summary>Fades the sound's loop out on every output. Returns whether it was looping on any of them.</summary>
    private bool StopLoop(Guid soundId)
    {
        if (!IsLooping(soundId))
        {
            return false;
        }

        Volatile.Read(ref _monitor)?.StopLoop(soundId);
        Volatile.Read(ref _cable)?.StopLoop(soundId);
        return true;
    }

    private void StartPlay(Guid soundId, float volume, RetriggerMode mode)
    {
        if (!_library.TryGet(soundId, out var clip))
        {
            return;
        }

        var gain = float.IsNaN(volume) ? 0f : Math.Clamp(volume, 0f, 1f);

        foreach (var output in new[] { Volatile.Read(ref _monitor), Volatile.Read(ref _cable) })
        {
            if (output is null)
            {
                continue;
            }

            try
            {
                output.Play(clip, gain, mode);
            }
            catch (OutOfMemoryException)
            {
                // The buffer for this output's rate could not be made. The other output still plays.
            }
        }
    }

    public void SetOutputVolume(OutputRole role, float volume)
    {
        var level = float.IsNaN(volume) ? 0f : Math.Clamp(volume, 0f, 1f);

        if (role == OutputRole.Monitor)
        {
            Volatile.Write(ref _monitorVolume, level);
            Volatile.Read(ref _monitor)?.SetVolume(level);
        }
        else
        {
            Volatile.Write(ref _cableVolume, level);
            Volatile.Read(ref _cable)?.SetVolume(level);
        }
    }

    private float VolumeOf(OutputRole role) =>
        role == OutputRole.Monitor ? Volatile.Read(ref _monitorVolume) : Volatile.Read(ref _cableVolume);

    public void StopAll()
    {
        Volatile.Read(ref _monitor)?.StopAll();
        Volatile.Read(ref _cable)?.StopAll();
    }

    // ---- Configuration -----------------------------------------------------------------------------------------

    public async Task<OutputStatus> ConfigureOutputAsync(OutputRole role, string? deviceId, CancellationToken cancellationToken = default)
    {
        ThrowIfDisposed();
        await _gate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            ThrowIfDisposed();

            if (role == OutputRole.Monitor)
            {
                _monitorSelection = deviceId;
                await ApplyMonitorAsync(noFallback: false).ConfigureAwait(false);
            }
            else
            {
                _cableSelection = deviceId;
                await ApplyCableAsync(force: IsFaulted(OutputRole.Cable), allowStart: true).ConfigureAwait(false);
            }

            return GetStatus(role);
        }
        finally
        {
            _gate.Release();
        }
    }

    public async Task<OutputStatus> RetryOutputAsync(OutputRole role, CancellationToken cancellationToken = default)
    {
        ThrowIfDisposed();
        await _gate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            ThrowIfDisposed();
            var status = GetStatus(role);

            if (role == OutputRole.Monitor)
            {
                if (status.State == OutputState.Faulted || (status.State == OutputState.Inactive && _monitorResolvedId is null))
                {
                    // Same device as before, never the default. With no device at all, look for one again.
                    await ApplyMonitorAsync(noFallback: _monitorResolvedId is not null).ConfigureAwait(false);
                }
            }
            else if (status.State == OutputState.Faulted)
            {
                await ApplyCableAsync(force: true, allowStart: true).ConfigureAwait(false);
            }

            return GetStatus(role);
        }
        finally
        {
            _gate.Release();
        }
    }

    /// <summary>
    /// Works out which device the monitor should be on and puts it there. Then re-checks the cable, which depends on it.
    /// </summary>
    /// <param name="noFallback">
    /// True when retrying: stay on the device the monitor was already using, and if it is still not there, change nothing.
    /// </param>
    private async Task ApplyMonitorAsync(bool noFallback)
    {
        var devices = _catalog.GetActiveDevices();
        var defaultDevice = _catalog.GetDefaultDevice();

        AudioDeviceInfo? target;
        var issue = OutputIssue.None;

        if (noFallback && _monitorResolvedId is not null)
        {
            target = Find(devices, _monitorResolvedId);
            if (target is null)
            {
                return; // still gone: the status already says so
            }

            issue = _monitorSelection is null || _monitorSelection == target.Id || defaultDevice?.Id != target.Id
                ? OutputIssue.None
                : OutputIssue.DeviceMissingFellBackToDefault;
        }
        else if (_monitorSelection is null)
        {
            target = defaultDevice;
        }
        else
        {
            target = Find(devices, _monitorSelection);
            if (target is null)
            {
                target = defaultDevice;
                issue = OutputIssue.DeviceMissingFellBackToDefault;
            }
        }

        _monitorResolvedId = target?.Id;

        if (target is null)
        {
            await StopOutputAsync(OutputRole.Monitor).ConfigureAwait(false);
            SetStatus(new OutputStatus(OutputRole.Monitor, OutputState.Inactive, null, null, OutputIssue.NoDevices));
        }
        else
        {
            // Before the monitor moves, make sure the cable is not left on the device the monitor is moving to.
            if (_cableSelection is not null)
            {
                await ApplyCableAsync(force: false, allowStart: false).ConfigureAwait(false);
            }

            var current = Volatile.Read(ref _monitor);
            if (current is not null && current.DeviceId == target.Id)
            {
                SetStatus(new OutputStatus(OutputRole.Monitor, OutputState.Running, target.Id, target.Name, issue));
            }
            else
            {
                await StartOutputAsync(OutputRole.Monitor, target, issue).ConfigureAwait(false);
            }
        }

        if (_cableSelection is not null)
        {
            await ApplyCableAsync(force: false, allowStart: true).ConfigureAwait(false);
        }
    }

    /// <summary>Works out whether the cable should be running, and starts or stops it to match.</summary>
    /// <param name="force">Restart even if it is already running on the right device.</param>
    /// <param name="allowStart">False to only stop the cable when it must be stopped.</param>
    private async Task ApplyCableAsync(bool force, bool allowStart)
    {
        var selection = _cableSelection;

        if (selection is null)
        {
            await StopOutputAsync(OutputRole.Cable).ConfigureAwait(false);
            SetStatus(new OutputStatus(OutputRole.Cable, OutputState.Inactive, null, null));
            return;
        }

        var target = Find(_catalog.GetActiveDevices(), selection);

        if (target is null)
        {
            await StopOutputAsync(OutputRole.Cable).ConfigureAwait(false);

            // A cable that was running and then lost its device keeps the more specific "removed" status.
            var existing = GetStatus(OutputRole.Cable);
            if (!(existing.State == OutputState.Faulted && existing.DeviceId == selection))
            {
                SetStatus(new OutputStatus(OutputRole.Cable, OutputState.Inactive, selection, null, OutputIssue.DeviceMissing));
            }

            return;
        }

        if (_monitorResolvedId == selection)
        {
            await StopOutputAsync(OutputRole.Cable).ConfigureAwait(false);
            SetStatus(new OutputStatus(
                OutputRole.Cable, OutputState.Inactive, target.Id, target.Name, OutputIssue.SameDeviceAsMonitor));
            return;
        }

        var current = Volatile.Read(ref _cable);
        if (current is not null && current.DeviceId == target.Id && !force)
        {
            SetStatus(new OutputStatus(OutputRole.Cable, OutputState.Running, target.Id, target.Name));
            return;
        }

        if (allowStart)
        {
            await StartOutputAsync(OutputRole.Cable, target, OutputIssue.None).ConfigureAwait(false);
        }
    }

    /// <summary>
    /// Stops whatever the role is running, then opens the device and starts playing on it. The outcome, good or bad, is
    /// recorded as the role's status. A failure is not thrown.
    /// </summary>
    private async Task StartOutputAsync(OutputRole role, AudioDeviceInfo device, OutputIssue issue)
    {
        await StopOutputAsync(role).ConfigureAwait(false);
        SetStatus(new OutputStatus(role, OutputState.Starting, device.Id, device.Name));

        try
        {
            var rate = await Task.Run(() => _catalog.GetMixSampleRate(device.Id)).ConfigureAwait(false)
                ?? throw new OutputPlayerException(OutputFailure.DeviceRemoved, "The device was not found.");

            // Every clip needs a buffer at this device's rate before the first sound can play without a delay.
            await _library.EnsureRateAsync(rate).ConfigureAwait(false);

            var output = await Task.Run(
                () => AudioOutput.Start(_playerFactory, device, rate, role, OnOutputStopped, VolumeOf(role))).ConfigureAwait(false);

            if (Volatile.Read(ref _disposed) != 0)
            {
                output.Dispose();
                return;
            }

            Exchange(role, output);

            // A level set while the device was opening was stored but had no output to reach. Catch up.
            output.SetVolume(VolumeOf(role));
            SetStatus(new OutputStatus(role, OutputState.Running, device.Id, device.Name, issue));
        }
        catch (OutputPlayerException ex)
        {
            var failure = ex.Failure == OutputFailure.DeviceRemoved ? OutputIssue.DeviceRemoved : OutputIssue.InitFailed;
            SetStatus(new OutputStatus(role, OutputState.Faulted, device.Id, device.Name, failure, ex.Message));
        }
        catch (OutOfMemoryException)
        {
            SetStatus(new OutputStatus(
                role,
                OutputState.Faulted,
                device.Id,
                device.Name,
                OutputIssue.InitFailed,
                "There is not enough memory to prepare the loaded sounds for this device."));
        }
    }

    private async Task StopOutputAsync(OutputRole role)
    {
        var output = Exchange(role, null);
        if (output is not null)
        {
            await Task.Run(output.Dispose).ConfigureAwait(false);
        }
    }

    /// <summary>
    /// An output's player stopped by itself, on a background thread: the device was removed, or the driver failed. Takes that
    /// output out of play at once so nothing is queued to it, records why, and cleans it up. Does not wait for a
    /// configuration call in progress, and leaves the other output alone.
    /// </summary>
    private void OnOutputStopped(AudioOutput output, OutputPlayerException? error)
    {
        OutputRole role;
        if (Interlocked.CompareExchange(ref _monitor, null, output) == output)
        {
            role = OutputRole.Monitor;
        }
        else if (Interlocked.CompareExchange(ref _cable, null, output) == output)
        {
            role = OutputRole.Cable;
        }
        else
        {
            return; // it was already replaced or stopped on purpose
        }

        var removed = error?.Failure == OutputFailure.DeviceRemoved;
        SetStatus(new OutputStatus(
            role,
            OutputState.Faulted,
            output.DeviceId,
            output.DeviceName,
            removed ? OutputIssue.DeviceRemoved : OutputIssue.PlaybackFailed,
            error?.Message ?? "Playback stopped unexpectedly."));

        _ = DisposeInBackgroundAsync(output);
    }

    /// <summary>
    /// Disposes an output that nothing waits for. Its failure has nowhere useful to go, so it is written to Debug output. It must
    /// not escape as an exception on a task nobody observes.
    /// </summary>
    private static async Task DisposeInBackgroundAsync(AudioOutput output)
    {
        try
        {
            await Task.Run(output.Dispose).ConfigureAwait(false);
        }
        catch (Exception ex)
        {
            Debug.WriteLine($"Disposing the {output.DeviceName} output failed: {ex}");
        }
    }

    // ---- Helpers -----------------------------------------------------------------------------------------------

    private bool IsFaulted(OutputRole role) => GetStatus(role).State == OutputState.Faulted;

    private static AudioDeviceInfo? Find(IReadOnlyList<AudioDeviceInfo> devices, string id) =>
        devices.FirstOrDefault(d => string.Equals(d.Id, id, StringComparison.OrdinalIgnoreCase));

    private AudioOutput? Exchange(OutputRole role, AudioOutput? value) => role == OutputRole.Monitor
        ? Interlocked.Exchange(ref _monitor, value)
        : Interlocked.Exchange(ref _cable, value);

    private void SetStatus(OutputStatus status)
    {
        lock (_statusLock)
        {
            ref var slot = ref status.Role == OutputRole.Monitor ? ref _monitorStatus : ref _cableStatus;
            if (slot == status)
            {
                return;
            }

            slot = status;
        }

        if (Volatile.Read(ref _disposed) == 0)
        {
            OutputStatusChanged?.Invoke(this, new OutputStatusChangedEventArgs(status));
        }
    }

    private void ThrowIfDisposed() => ObjectDisposedException.ThrowIf(Volatile.Read(ref _disposed) != 0, this);

    public void Dispose()
    {
        if (Interlocked.Exchange(ref _disposed, 1) != 0)
        {
            return;
        }

        Interlocked.Exchange(ref _monitor, null)?.Dispose();
        Interlocked.Exchange(ref _cable, null)?.Dispose();
    }
}
