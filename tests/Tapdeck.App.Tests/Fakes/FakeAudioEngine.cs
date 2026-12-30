using Tapdeck.Audio;
using Tapdeck.Audio.Clips;

namespace Tapdeck.App.Tests.Fakes;

/// <summary>An engine that records what the app asks of it and reports whatever statuses a test gives it.</summary>
internal sealed class FakeAudioEngine : IAudioEngine
{
    private readonly object _lock = new();
    private readonly List<string> _calls = [];
    private readonly List<(Guid Id, string? Path)> _loads = [];
    private readonly List<(Guid Id, float Volume, RetriggerMode Mode)> _plays = [];
    private readonly List<Guid> _removed = [];

    public List<AudioDeviceInfo> Devices { get; } = [];

    /// <summary>The status each output reports. Starts as inactive with no issue.</summary>
    public Dictionary<OutputRole, OutputStatus> Statuses { get; } = new()
    {
        [OutputRole.Monitor] = new OutputStatus(OutputRole.Monitor, OutputState.Inactive, null, null),
        [OutputRole.Cable] = new OutputStatus(OutputRole.Cable, OutputState.Inactive, null, null),
    };

    /// <summary>Decides what <see cref="ConfigureOutputAsync"/> returns. By default the output runs on the device asked for.</summary>
    public Func<OutputRole, string?, OutputStatus>? ConfigureResult { get; set; }

    public Func<OutputRole, OutputStatus>? RetryResult { get; set; }

    /// <summary>Thrown by the next configure or retry call, to test how the app copes with an engine failure.</summary>
    public Exception? Throws { get; set; }

    public event EventHandler<OutputStatusChangedEventArgs>? OutputStatusChanged;

    /// <summary>What was asked, in order, such as <c>configure:Monitor:A</c> or <c>retry:Cable</c>.</summary>
    public IReadOnlyList<string> Calls
    {
        get
        {
            lock (_lock)
            {
                return _calls.ToList();
            }
        }
    }

    /// <summary>Thrown by <see cref="GetRenderDevices"/>, to test a device list that cannot be read.</summary>
    public Exception? DeviceListThrows { get; set; }

    public IReadOnlyList<AudioDeviceInfo> GetRenderDevices()
    {
        if (DeviceListThrows is not null)
        {
            throw DeviceListThrows;
        }

        return Devices.ToList();
    }

    public OutputStatus GetStatus(OutputRole role) => Statuses[role];

    public Task<OutputStatus> ConfigureOutputAsync(OutputRole role, string? deviceId, CancellationToken cancellationToken = default)
    {
        Record($"configure:{role}:{deviceId ?? "(null)"}");
        ThrowIfAsked();

        var device = Devices.FirstOrDefault(d => d.Id == deviceId);
        var status = ConfigureResult?.Invoke(role, deviceId)
            ?? new OutputStatus(
                role,
                deviceId is null && role == OutputRole.Cable ? OutputState.Inactive : OutputState.Running,
                deviceId,
                device?.Name);
        Statuses[role] = status;
        return Task.FromResult(status);
    }

    public Task<OutputStatus> RetryOutputAsync(OutputRole role, CancellationToken cancellationToken = default)
    {
        Record($"retry:{role}");
        ThrowIfAsked();

        var status = RetryResult?.Invoke(role) ?? Statuses[role];
        Statuses[role] = status;
        return Task.FromResult(status);
    }

    /// <summary>Makes the engine announce a status, as it does when a device is removed.</summary>
    public void Raise(OutputStatus status)
    {
        Statuses[status.Role] = status;
        OutputStatusChanged?.Invoke(this, new OutputStatusChangedEventArgs(status));
    }

    /// <summary>Decides what <see cref="LoadClipAsync"/> returns. By default every load succeeds.</summary>
    public Func<Guid, string?, ClipLoadResult>? LoadResult { get; set; }

    /// <summary>When set, every load waits for this task before it returns, so a test can look at tiles that are still Loading.</summary>
    public Task? LoadGate { get; set; }

    /// <summary>Every load that was asked for, in order.</summary>
    public IReadOnlyList<(Guid Id, string? Path)> Loads
    {
        get
        {
            lock (_lock)
            {
                return _loads.ToList();
            }
        }
    }

    /// <summary>Every play that was asked for, in order.</summary>
    public IReadOnlyList<(Guid Id, float Volume, RetriggerMode Mode)> Plays
    {
        get
        {
            lock (_lock)
            {
                return _plays.ToList();
            }
        }
    }

    /// <summary>How many times <see cref="StopAll"/> was called.</summary>
    public int StopAllCount { get; private set; }

    public async Task<ClipLoadResult> LoadClipAsync(Guid soundId, string? path, CancellationToken cancellationToken = default)
    {
        lock (_lock)
        {
            _loads.Add((soundId, path));
            _calls.Add($"load:{path}");
        }

        if (LoadGate is not null)
        {
            await LoadGate;
        }

        return LoadResult?.Invoke(soundId, path)
            ?? ClipLoadResult.Success(new PreloadedClip(soundId, path ?? string.Empty, new float[4]));
    }

    /// <summary>Every clip the app asked to forget, in order. A clip can appear twice if it was stored again after the first removal.</summary>
    public IReadOnlyList<Guid> Removed
    {
        get
        {
            lock (_lock)
            {
                return _removed.ToList();
            }
        }
    }

    public void RemoveClip(Guid soundId)
    {
        lock (_lock)
        {
            _removed.Add(soundId);
            _calls.Add($"remove:{soundId}");
        }
    }

    public void Play(Guid soundId, float volume, RetriggerMode mode)
    {
        lock (_lock)
        {
            _plays.Add((soundId, volume, mode));

            // Like the real engine: any trigger ends the loop, and a loop trigger only starts one that was not running.
            if (!Loops.Remove(soundId) && mode == RetriggerMode.Loop)
            {
                Loops.Add(soundId);
            }
        }
    }

    /// <summary>The sounds looping now. A test can change it to act out a device that stops.</summary>
    public HashSet<Guid> Loops { get; } = [];

    public bool IsLooping(Guid soundId) => Loops.Contains(soundId);

    /// <summary>Every output level that was set, in order.</summary>
    public List<(OutputRole Role, float Volume)> Volumes { get; } = [];

    public void SetOutputVolume(OutputRole role, float volume) => Volumes.Add((role, volume));

    public void StopAll()
    {
        StopAllCount++;
        Loops.Clear();
    }

    public void Dispose()
    {
    }

    private void Record(string call)
    {
        lock (_lock)
        {
            _calls.Add(call);
        }
    }

    private void ThrowIfAsked()
    {
        if (Throws is not null)
        {
            throw Throws;
        }
    }
}
