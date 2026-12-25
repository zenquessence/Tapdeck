using Tapdeck.Audio.Clips;
using Tapdeck.Audio.Output;
using Tapdeck.Audio.Tests.Fakes;

namespace Tapdeck.Audio.Tests.Engine;

/// <summary>An engine wired to fake devices and players, with the status events it raises recorded.</summary>
internal sealed class EngineHarness : IDisposable
{
    private readonly object _eventsLock = new();
    private readonly List<OutputStatus> _events = [];
    private readonly TempDirectory _files = new();

    public EngineHarness()
    {
        Library = new ClipLibrary();
        Engine = new Tapdeck.Audio.AudioEngine(Catalog, Players, Library);
        Engine.OutputStatusChanged += (_, e) =>
        {
            lock (_eventsLock)
            {
                _events.Add(e.Status);
            }
        };
    }

    public FakeRenderDeviceCatalog Catalog { get; } = new();

    public FakeOutputPlayerFactory Players { get; } = new();

    public ClipLibrary Library { get; }

    public Tapdeck.Audio.AudioEngine Engine { get; }

    public static CancellationToken Ct => TestContext.Current.CancellationToken;

    /// <summary>Every status the engine has announced, in order.</summary>
    public IReadOnlyList<OutputStatus> Events
    {
        get
        {
            lock (_eventsLock)
            {
                return _events.ToList();
            }
        }
    }

    public OutputStatus Monitor => Engine.GetStatus(OutputRole.Monitor);

    public OutputStatus Cable => Engine.GetStatus(OutputRole.Cable);

    public Task<OutputStatus> ConfigureMonitor(string? deviceId) => Engine.ConfigureOutputAsync(OutputRole.Monitor, deviceId, Ct);

    public Task<OutputStatus> ConfigureCable(string? deviceId) => Engine.ConfigureOutputAsync(OutputRole.Cable, deviceId, Ct);

    public static OutputPlayerException Removed(string message = "The device was removed or turned off.") =>
        new(OutputFailure.DeviceRemoved, message);

    public static OutputPlayerException InUse() =>
        new(OutputFailure.DeviceInUse, "Another program is using the device in exclusive mode.");

    /// <summary>Writes a mono sine WAV and loads it into the engine under <paramref name="id"/>.</summary>
    public async Task<PreloadedClip> LoadSine(Guid id, int sampleRate = 44100, double seconds = 0.5, double amplitude = 0.5)
    {
        var path = _files.FilePath($"{id:N}.wav");
        WavFile.Write(path, sampleRate, 1, WavSampleFormat.Pcm16, (int)(sampleRate * seconds), WavFile.Sine(440, amplitude, sampleRate));

        var result = await Engine.LoadClipAsync(id, path, Ct);
        Assert.True(result.Succeeded, result.Message);
        return result.Clip;
    }

    /// <summary>Waits for work the engine does in the background, such as disposing a failed output's player.</summary>
    public static async Task WaitUntil(Func<bool> condition, string because)
    {
        var deadline = DateTime.UtcNow.AddSeconds(10);
        while (!condition())
        {
            if (DateTime.UtcNow > deadline)
            {
                Assert.Fail($"Timed out waiting for: {because}");
            }

            await Task.Delay(5, Ct);
        }
    }

    public void Dispose()
    {
        Engine.Dispose();
        _files.Dispose();
    }
}
