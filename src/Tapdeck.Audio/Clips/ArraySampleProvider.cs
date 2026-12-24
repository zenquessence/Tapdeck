using NAudio.Wave;

namespace Tapdeck.Audio.Clips;

/// <summary>Plays an in-memory block of interleaved float samples once, from the start.</summary>
internal sealed class ArraySampleProvider : ISampleProvider
{
    private readonly ReadOnlyMemory<float> _samples;
    private int _position;

    public ArraySampleProvider(ReadOnlyMemory<float> samples, int sampleRate, int channels)
    {
        _samples = samples;
        WaveFormat = WaveFormat.CreateIeeeFloatWaveFormat(sampleRate, channels);
    }

    public WaveFormat WaveFormat { get; }

    public int Read(Span<float> buffer)
    {
        var count = Math.Min(buffer.Length, _samples.Length - _position);
        if (count <= 0)
        {
            return 0;
        }

        _samples.Span.Slice(_position, count).CopyTo(buffer);
        _position += count;
        return count;
    }
}
