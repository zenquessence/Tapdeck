using NAudio.Wave;
using Tapdeck.Audio.Devices;
using Tapdeck.Audio.Mixing;
using Tapdeck.Audio.Output;

namespace Tapdeck.Audio.Tests.Fakes;

/// <summary>A pretend set of audio devices that tests can add to and remove from while the engine runs.</summary>
internal sealed class FakeRenderDeviceCatalog : IRenderDeviceCatalog
{
    private readonly object _lock = new();
    private readonly List<AudioDeviceInfo> _devices = [];
    private readonly Dictionary<string, int> _rates = new(StringComparer.OrdinalIgnoreCase);

    public string? DefaultId { get; set; }

    public AudioDeviceInfo Add(string id, string? name = null, int sampleRate = 48000)
    {
        var device = new AudioDeviceInfo(id, name ?? $"Device {id}");
        lock (_lock)
        {
            _devices.RemoveAll(d => d.Id == id);
            _devices.Add(device);
            _rates[id] = sampleRate;
        }

        return device;
    }

    public void Remove(string id)
    {
        lock (_lock)
        {
            _devices.RemoveAll(d => d.Id == id);
            _rates.Remove(id);
        }
    }

    public IReadOnlyList<AudioDeviceInfo> GetActiveDevices()
    {
        lock (_lock)
        {
            return _devices.OrderBy(d => d.Name, StringComparer.CurrentCultureIgnoreCase).ToList();
        }
    }

    public AudioDeviceInfo? GetDefaultDevice()
    {
        lock (_lock)
        {
            return _devices.FirstOrDefault(d => d.Id == DefaultId);
        }
    }

    public int? GetMixSampleRate(string deviceId)
    {
        lock (_lock)
        {
            return _rates.TryGetValue(deviceId, out var rate) ? rate : null;
        }
    }
}

/// <summary>Creates pretend players and keeps a log of what the engine does with them, in order.</summary>
internal sealed class FakeOutputPlayerFactory : IOutputPlayerFactory
{
    private readonly object _lock = new();
    private readonly List<FakeOutputPlayer> _created = [];
    private readonly List<string> _log = [];
    private int _concurrentStarts;
    private int _maxConcurrentStarts;

    /// <summary>Returns an exception for the engine to see when it starts a player on that device, or null to let it start.</summary>
    public Func<string, OutputPlayerException?>? FailStartFor { get; set; }

    /// <summary>Runs inside <see cref="IOutputPlayer.Start"/>, before it succeeds or fails. Tests use it to hold a start open.</summary>
    public Action<string>? OnStart { get; set; }

    public IReadOnlyList<FakeOutputPlayer> Created
    {
        get
        {
            lock (_lock)
            {
                return _created.ToList();
            }
        }
    }

    /// <summary>Everything that happened, in order, such as <c>start:A</c> and <c>dispose:A</c>.</summary>
    public IReadOnlyList<string> Log
    {
        get
        {
            lock (_lock)
            {
                return _log.ToList();
            }
        }
    }

    public int MaxConcurrentStarts => Volatile.Read(ref _maxConcurrentStarts);

    public IReadOnlyList<FakeOutputPlayer> Running => Created.Where(p => p.IsRunning).ToList();

    public IReadOnlyList<FakeOutputPlayer> For(string deviceId) => Created.Where(p => p.DeviceId == deviceId).ToList();

    public FakeOutputPlayer RunningOn(string deviceId) =>
        Running.Single(p => p.DeviceId == deviceId);

    public IOutputPlayer Create(string deviceId, OutputRole role)
    {
        var player = new FakeOutputPlayer(this, deviceId, role);
        lock (_lock)
        {
            _created.Add(player);
            _log.Add($"create:{deviceId}");
        }

        return player;
    }

    internal void Record(string entry)
    {
        lock (_lock)
        {
            _log.Add(entry);
        }
    }

    internal void EnterStart()
    {
        var now = Interlocked.Increment(ref _concurrentStarts);
        int seen;
        do
        {
            seen = Volatile.Read(ref _maxConcurrentStarts);
        }
        while (now > seen && Interlocked.CompareExchange(ref _maxConcurrentStarts, now, seen) != seen);
    }

    internal void ExitStart() => Interlocked.Decrement(ref _concurrentStarts);
}

internal sealed class FakeOutputPlayer : IOutputPlayer
{
    private readonly FakeOutputPlayerFactory _factory;
    private volatile bool _started;
    private volatile bool _disposed;
    private volatile bool _stoppedByItself;
    private ISampleProvider? _source;

    public FakeOutputPlayer(FakeOutputPlayerFactory factory, string deviceId, OutputRole role)
    {
        _factory = factory;
        DeviceId = deviceId;
        Role = role;
    }

    public string DeviceId { get; }

    /// <summary>The role the engine passed to the factory when it created this player.</summary>
    public OutputRole Role { get; }

    public bool Disposed => _disposed;

    public bool IsRunning => _started && !_disposed && !_stoppedByItself;

    public event EventHandler<OutputPlayerStoppedEventArgs>? Stopped;

    public void Start(ISampleProvider source)
    {
        _factory.EnterStart();
        try
        {
            _factory.OnStart?.Invoke(DeviceId);

            var failure = _factory.FailStartFor?.Invoke(DeviceId);
            if (failure is not null)
            {
                _factory.Record($"start-failed:{DeviceId}");
                throw failure;
            }

            _source = source;
            _started = true;
            _factory.Record($"start:{DeviceId}");
        }
        finally
        {
            _factory.ExitStart();
        }
    }

    /// <summary>Pretends the device disappeared or the driver failed: the player stops by itself.</summary>
    public void RaiseStopped(OutputPlayerException? error)
    {
        _stoppedByItself = true;
        Stopped?.Invoke(this, new OutputPlayerStoppedEventArgs(error));
    }

    /// <summary>Plays the clock forward by pulling audio from the mixer, as the real player's thread would.</summary>
    public float[] Pull(int frames)
    {
        var source = _source ?? throw new InvalidOperationException("The player was never started.");
        var buffer = new float[frames * 2];
        var read = source.Read(buffer);
        Assert.Equal(buffer.Length, read);
        return buffer;
    }

    public int SampleRate => (_source ?? throw new InvalidOperationException("The player was never started.")).WaveFormat.SampleRate;

    /// <summary>Commands queued to this player's mixer that it has not read yet. Zero for a player that was never started.</summary>
    public int PendingCommands => (_source as OutputMixer)?.PendingCommandCount ?? 0;

    public int ActiveVoices => (_source as OutputMixer)?.ActiveVoiceCount ?? 0;

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        _factory.Record($"dispose:{DeviceId}");

        // NAudio's player announces PlaybackStopped (with no error) when it is stopped on purpose. The engine must not
        // mistake that for a failure, so the fake does the same.
        if (_started && !_stoppedByItself)
        {
            Stopped?.Invoke(this, new OutputPlayerStoppedEventArgs(null));
        }
    }
}
