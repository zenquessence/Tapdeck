namespace Tapdeck.Audio.Tests;

/// <summary>Measurements on interleaved float audio.</summary>
internal static class Signal
{
    public static double Rms(ReadOnlySpan<float> interleaved, int channels, int channel)
    {
        var frames = interleaved.Length / channels;
        if (frames == 0)
        {
            return 0;
        }

        double sum = 0;
        for (var i = 0; i < frames; i++)
        {
            var s = interleaved[i * channels + channel];
            sum += s * s;
        }

        return Math.Sqrt(sum / frames);
    }

    public static float Peak(ReadOnlySpan<float> interleaved, int channels, int channel)
    {
        float peak = 0;
        for (var i = channel; i < interleaved.Length; i += channels)
        {
            peak = Math.Max(peak, Math.Abs(interleaved[i]));
        }

        return peak;
    }

    /// <summary>
    /// The frequency of a tone, from how often the signal changes sign. Accurate to about 1% on a clean sine.
    /// A wrong resampling ratio shifts it by far more than that.
    /// </summary>
    public static double Frequency(ReadOnlySpan<float> interleaved, int channels, int sampleRate, int channel = 0)
    {
        var frames = interleaved.Length / channels;
        var crossings = 0;
        var sign = 0;

        for (var i = 0; i < frames; i++)
        {
            var s = interleaved[i * channels + channel];
            var current = s > 0 ? 1 : s < 0 ? -1 : 0;
            if (current == 0)
            {
                continue;
            }

            if (sign != 0 && current != sign)
            {
                crossings++;
            }

            sign = current;
        }

        return crossings / 2.0 / (frames / (double)sampleRate);
    }

    /// <summary>The middle part of the audio, leaving out <paramref name="trimFraction"/> at each end (encoder padding, fades).</summary>
    public static ReadOnlySpan<float> Middle(ReadOnlySpan<float> interleaved, int channels, double trimFraction = 0.1)
    {
        var frames = interleaved.Length / channels;
        var skip = (int)(frames * trimFraction);
        return interleaved.Slice(skip * channels, (frames - 2 * skip) * channels);
    }

    /// <summary>The largest difference between the left and right channel of interleaved stereo. 0 means identical.</summary>
    public static float MaxChannelDifference(ReadOnlySpan<float> stereo)
    {
        float max = 0;
        for (var i = 0; i + 1 < stereo.Length; i += 2)
        {
            max = Math.Max(max, Math.Abs(stereo[i] - stereo[i + 1]));
        }

        return max;
    }
}
