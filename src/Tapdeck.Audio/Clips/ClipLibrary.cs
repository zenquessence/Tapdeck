using System.Collections.Concurrent;
using System.Diagnostics.CodeAnalysis;

namespace Tapdeck.Audio.Clips;

/// <summary>
/// The clips that are loaded, by sound id. Loading decodes on a thread-pool thread, with a limit on how many files decode
/// at once, and also prepares a buffer for every sample rate an output needs, so playing never has to wait.
/// </summary>
public sealed class ClipLibrary
{
    private readonly ConcurrentDictionary<Guid, PreloadedClip> _clips = new();
    private readonly ConcurrentDictionary<int, byte> _requiredRates = new();
    private readonly SemaphoreSlim _gate;

    /// <param name="maxConcurrentLoads">
    /// How many files may be decoded or resampled at the same time. Defaults to half the processor count, at least 1.
    /// </param>
    public ClipLibrary(int? maxConcurrentLoads = null)
    {
        var limit = maxConcurrentLoads ?? Math.Max(1, Environment.ProcessorCount / 2);
        ArgumentOutOfRangeException.ThrowIfLessThan(limit, 1);
        _gate = new SemaphoreSlim(limit, limit);
    }

    /// <summary>
    /// Test seam: runs on the loading thread after a clip is decoded and prepared, and just before it becomes visible
    /// in the library. Lets a test add a sample rate in exactly the window the second preparation pass exists for.
    /// </summary>
    internal Action<PreloadedClip>? BeforePublish { get; set; }

    public int Count => _clips.Count;

    /// <summary>The sample rates every clip is prepared for, besides 48 kHz. Grows through <see cref="EnsureRateAsync"/>.</summary>
    public IReadOnlyList<int> RequiredSampleRates => _requiredRates.Keys.Order().ToList();

    /// <summary>
    /// Decodes <paramref name="path"/> and stores it as the clip for <paramref name="id"/>.
    /// A failure is returned, not thrown, and leaves any clip already stored for <paramref name="id"/> untouched.
    /// A success replaces it.
    /// </summary>
    /// <exception cref="OperationCanceledException">Cancellation was requested.</exception>
    public async Task<ClipLoadResult> LoadAsync(Guid id, string? path, CancellationToken cancellationToken = default)
    {
        await _gate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            var clip = await Task.Run(
                () =>
                {
                    var samples = ClipDecoder.Decode(path, cancellationToken);
                    var decoded = new PreloadedClip(id, path!, samples);
                    PrepareRates(decoded);
                    BeforePublish?.Invoke(decoded);
                    return decoded;
                },
                cancellationToken).ConfigureAwait(false);

            _clips[id] = clip;

            // A rate may have been added while this clip was decoding, after the first pass but before the clip was
            // visible to EnsureRateAsync. This second pass closes that gap. It is free when nothing changed.
            PrepareRates(clip);

            return ClipLoadResult.Success(clip);
        }
        catch (ClipLoadException ex)
        {
            return ClipLoadResult.Failed(ex.Failure, ex.Message);
        }
        catch (OutOfMemoryException)
        {
            // From resampling for an output rate. Decoding reports its own out-of-memory as a ClipLoadException.
            return ClipLoadResult.Failed(ClipLoadFailure.OutOfMemory, "The clip is too large to load into memory.");
        }
        finally
        {
            _gate.Release();
        }
    }

    public bool TryGet(Guid id, [NotNullWhen(true)] out PreloadedClip? clip) => _clips.TryGetValue(id, out clip);

    public PreloadedClip? Get(Guid id) => _clips.GetValueOrDefault(id);

    /// <summary>Forgets a clip. Voices that are already playing it keep their own reference and finish normally.</summary>
    public bool Remove(Guid id) => _clips.TryRemove(id, out _);

    /// <summary>
    /// Makes <paramref name="sampleRate"/> a rate every clip is prepared for, and prepares it now for the clips already
    /// loaded. Clips loaded later are prepared as they load. Call this before starting an output at that rate.
    /// </summary>
    public async Task EnsureRateAsync(int sampleRate, CancellationToken cancellationToken = default)
    {
        ArgumentOutOfRangeException.ThrowIfLessThanOrEqual(sampleRate, 0);

        if (sampleRate == ClipFormat.SampleRate)
        {
            return;
        }

        // Register the rate first. A clip that finishes loading from now on sees it; clips already stored are handled below.
        _requiredRates[sampleRate] = 0;

        var work = _clips.Values.Select(async clip =>
        {
            await _gate.WaitAsync(cancellationToken).ConfigureAwait(false);
            try
            {
                await Task.Run(() => clip.GetBuffer(sampleRate), cancellationToken).ConfigureAwait(false);
            }
            finally
            {
                _gate.Release();
            }
        });

        await Task.WhenAll(work).ConfigureAwait(false);
    }

    private void PrepareRates(PreloadedClip clip)
    {
        foreach (var rate in _requiredRates.Keys)
        {
            clip.GetBuffer(rate);
        }
    }
}
