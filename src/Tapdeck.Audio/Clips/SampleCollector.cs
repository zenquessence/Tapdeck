using System.Buffers;
using NAudio.Wave;

namespace Tapdeck.Audio.Clips;

/// <summary>Reads a sample provider to its end into one array.</summary>
internal static class SampleCollector
{
    /// <summary>
    /// Reads <paramref name="source"/> until it returns 0 and returns every sample, interleaved.
    /// Samples are read in one-second chunks from the array pool and joined once at the end, so the peak is the clip
    /// plus its chunks, not a series of ever larger copies.
    /// </summary>
    /// <param name="maxSamples">
    /// The most samples (not frames) to accept. Exceeding it throws <see cref="ClipLoadException"/> with
    /// <see cref="ClipLoadFailure.OutOfMemory"/>. Null means <see cref="Array.MaxLength"/>, the largest array .NET can hold.
    /// </param>
    /// <exception cref="OperationCanceledException">Cancellation was requested.</exception>
    public static float[] ReadAll(ISampleProvider source, CancellationToken cancellationToken, long? maxSamples = null)
    {
        var limit = maxSamples ?? Array.MaxLength;
        var format = source.WaveFormat;
        var chunkSize = format.SampleRate * format.Channels; // one second

        var chunks = new List<float[]>();
        var counts = new List<int>();
        long total = 0;

        try
        {
            while (true)
            {
                cancellationToken.ThrowIfCancellationRequested();

                var chunk = ArrayPool<float>.Shared.Rent(chunkSize);
                int read;
                try
                {
                    read = source.Read(chunk.AsSpan(0, chunkSize));
                }
                catch
                {
                    ArrayPool<float>.Shared.Return(chunk);
                    throw;
                }

                if (read <= 0)
                {
                    ArrayPool<float>.Shared.Return(chunk);
                    break;
                }

                chunks.Add(chunk);
                counts.Add(read);
                total += read;

                if (total > limit)
                {
                    throw new ClipLoadException(
                        ClipLoadFailure.OutOfMemory,
                        filePath: null,
                        "The clip is too large to load into memory.");
                }
            }

            var result = new float[total];
            var offset = 0;
            for (var i = 0; i < chunks.Count; i++)
            {
                chunks[i].AsSpan(0, counts[i]).CopyTo(result.AsSpan(offset));
                offset += counts[i];
            }

            return result;
        }
        finally
        {
            foreach (var chunk in chunks)
            {
                ArrayPool<float>.Shared.Return(chunk);
            }
        }
    }
}
