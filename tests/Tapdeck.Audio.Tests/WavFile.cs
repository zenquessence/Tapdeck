namespace Tapdeck.Audio.Tests;

internal enum WavSampleFormat
{
    Pcm16,
    Pcm24,
    Float32,
}

/// <summary>
/// Writes WAV files for tests, byte by byte, independently of NAudio, so the code under test is not checked against itself.
/// Files with more than two channels use the WAVE_FORMAT_EXTENSIBLE header, as real multichannel files do.
/// </summary>
internal static class WavFile
{
    /// <param name="sample">Returns the sample for a given frame index and channel index, in the range -1 to 1.</param>
    public static void Write(
        string path,
        int sampleRate,
        int channels,
        WavSampleFormat format,
        int frames,
        Func<int, int, float> sample)
    {
        var bytesPerSample = format switch
        {
            WavSampleFormat.Pcm16 => 2,
            WavSampleFormat.Pcm24 => 3,
            _ => 4,
        };
        var bits = bytesPerSample * 8;
        var extensible = channels > 2;
        var fmtSize = extensible ? 40 : 16;
        var dataSize = frames * channels * bytesPerSample;
        var pad = dataSize % 2;

        using var stream = File.Create(path);
        using var w = new BinaryWriter(stream);

        w.Write("RIFF"u8);
        w.Write(4 + (8 + fmtSize) + (8 + dataSize + pad));
        w.Write("WAVE"u8);

        w.Write("fmt "u8);
        w.Write(fmtSize);
        var formatCode = (short)(format == WavSampleFormat.Float32 ? 3 : 1);
        w.Write((short)(extensible ? unchecked((short)0xFFFE) : formatCode));
        w.Write((short)channels);
        w.Write(sampleRate);
        w.Write(sampleRate * channels * bytesPerSample);
        w.Write((short)(channels * bytesPerSample));
        w.Write((short)bits);
        if (extensible)
        {
            w.Write((short)22);
            w.Write((short)bits);
            w.Write(ChannelMask(channels));
            w.Write(formatCode);
            w.Write(new byte[] { 0x00, 0x00, 0x00, 0x00, 0x10, 0x00, 0x80, 0x00, 0x00, 0xAA, 0x00, 0x38, 0x9B, 0x71 });
        }

        w.Write("data"u8);
        w.Write(dataSize);
        for (var frame = 0; frame < frames; frame++)
        {
            for (var channel = 0; channel < channels; channel++)
            {
                WriteSample(w, format, sample(frame, channel));
            }
        }

        if (pad == 1)
        {
            w.Write((byte)0);
        }
    }

    /// <summary>The value a reader gives back for <paramref name="value"/> after it has been stored in <paramref name="format"/>.</summary>
    public static float RoundTrip(float value, WavSampleFormat format) => format switch
    {
        WavSampleFormat.Pcm16 => ToInt(value, 32768f, short.MinValue, short.MaxValue) / 32768f,
        WavSampleFormat.Pcm24 => ToInt(value, 8388608f, -8388608, 8388607) / 8388608f,
        _ => value,
    };

    public static Func<int, int, float> Sine(double frequency, double amplitude, int sampleRate) =>
        (frame, _) => (float)(amplitude * Math.Sin(2 * Math.PI * frequency * frame / sampleRate));

    private static void WriteSample(BinaryWriter w, WavSampleFormat format, float value)
    {
        switch (format)
        {
            case WavSampleFormat.Pcm16:
                w.Write((short)ToInt(value, 32768f, short.MinValue, short.MaxValue));
                break;

            case WavSampleFormat.Pcm24:
                var s24 = ToInt(value, 8388608f, -8388608, 8388607);
                w.Write((byte)(s24 & 0xFF));
                w.Write((byte)((s24 >> 8) & 0xFF));
                w.Write((byte)((s24 >> 16) & 0xFF));
                break;

            default:
                w.Write(value);
                break;
        }
    }

    private static int ToInt(float value, float scale, int min, int max) =>
        Math.Clamp((int)MathF.Round(value * scale), min, max);

    private static int ChannelMask(int channels) => channels switch
    {
        3 => 0x7,     // FL FR FC
        4 => 0x33,    // FL FR BL BR
        5 => 0x607,   // FL FR FC SL SR (positions 3 and 4 are the two surrounds)
        6 => 0x3F,    // FL FR FC LFE BL BR
        8 => 0x63F,   // FL FR FC LFE BL BR SL SR
        _ => 0,
    };
}
