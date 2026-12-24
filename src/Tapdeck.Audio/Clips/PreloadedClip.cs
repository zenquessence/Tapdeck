using System.Collections.Concurrent;
using NAudio.Wave.SampleProviders;

namespace Tapdeck.Audio.Clips;

/// <summary>
/// A clip held in memory, ready to play with no disk or decoding work. The canonical copy is 32-bit float, stereo,
/// 48 kHz. An output whose device runs at another rate asks for <see cref="GetBuffer"/> and gets a copy resampled once,
/// up front, and cached. Buffers never change after they are created, so they are safe to read from the audio thread.
/// </summary>
public sealed class PreloadedClip
{
    private readonly float[] _canonical;
    private readonly ConcurrentDictionary<int, Lazy<float[]>> _resampled = new();
    private int _resampleRuns;

    internal PreloadedClip(Guid id, string filePath, float[] canonicalSamples)
    {
        ArgumentNullException.ThrowIfNull(canonicalSamples);
        if (canonicalSamples.Length % ClipFormat.Channels != 0)
        {
            throw new ArgumentException("Samples must hold whole stereo frames.", nameof(canonicalSamples));
        }

        Id = id;
        FilePath = filePath;
        _canonical = canonicalSamples;
    }

    public Guid Id { get; }

    /// <summary>The file the clip was loaded from.</summary>
    public string FilePath { get; }

    /// <summary>Length in stereo frames at 48 kHz.</summary>
    public int FrameCount => _canonical.Length / ClipFormat.Channels;

    public TimeSpan Duration => TimeSpan.FromSeconds((double)FrameCount / ClipFormat.SampleRate);

    /// <summary>The canonical samples: interleaved stereo float at 48 kHz.</summary>
    public ReadOnlyMemory<float> Samples => _canonical;

    /// <summary>The sample rates that currently have a buffer, always including 48 kHz.</summary>
    public IReadOnlyList<int> CachedSampleRates => _resampled
        .Where(pair => pair.Value.IsValueCreated)
        .Select(pair => pair.Key)
        .Append(ClipFormat.SampleRate)
        .Distinct()
        .Order()
        .ToList();

    /// <summary>How many times a resample has actually run. For tests: each rate should cost exactly one.</summary>
    internal int ResampleRuns => Volatile.Read(ref _resampleRuns);

    /// <summary>
    /// The clip as interleaved stereo float at <paramref name="sampleRate"/>. The first call for a rate resamples and
    /// caches; later calls, from any thread, return the same buffer. 48 kHz returns the canonical samples with no copy.
    /// </summary>
    /// <remarks>The returned memory must be treated as read-only.</remarks>
    public ReadOnlyMemory<float> GetBuffer(int sampleRate)
    {
        ArgumentOutOfRangeException.ThrowIfLessThanOrEqual(sampleRate, 0);

        if (sampleRate == ClipFormat.SampleRate)
        {
            return _canonical;
        }

        var entry = _resampled.GetOrAdd(
            sampleRate,
            static (rate, clip) => new Lazy<float[]>(() => clip.Resample(rate), LazyThreadSafetyMode.ExecutionAndPublication),
            this);

        try
        {
            return entry.Value;
        }
        catch
        {
            // Lazy remembers an exception forever. Forget this entry so a later call can try again.
            _resampled.TryRemove(new KeyValuePair<int, Lazy<float[]>>(sampleRate, entry));
            throw;
        }
    }

    private float[] Resample(int sampleRate)
    {
        Interlocked.Increment(ref _resampleRuns);

        var source = new ArraySampleProvider(_canonical, ClipFormat.SampleRate, ClipFormat.Channels);
        var resampler = new WdlResamplingSampleProvider(source, sampleRate);
        return SampleCollector.ReadAll(resampler, CancellationToken.None);
    }
}
