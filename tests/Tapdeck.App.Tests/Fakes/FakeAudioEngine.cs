using Tapdeck.Audio;
using Tapdeck.Audio.Clips;

namespace Tapdeck.App.Tests.Fakes;

/// <summary>An engine that records what the app asks of it and reports whatever statuses a test gives it.</summary>
internal sealed class FakeAudioEngine : IAudioEngine
{
    private readonly object _lock = new();
    private readonly List<string> _calls = [];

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

    public IReadOnlyList<AudioDeviceInfo> GetRenderDevices() => Devices.ToList();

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

    public Task<ClipLoadResult> LoadClipAsync(Guid soundId, string? path, CancellationToken cancellationToken = default) =>
        throw new NotSupportedException("Not used by these tests.");

    public void RemoveClip(Guid soundId)
    {
    }

    public void Play(Guid soundId, float volume, RetriggerMode mode)
    {
    }

    public void StopAll()
    {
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
