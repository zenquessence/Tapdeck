using NAudio.Wave;
using NAudio.Wave.SampleProviders;

namespace Tapdeck.Audio.Clips;

/// <summary>Converts any float audio source to interleaved stereo.</summary>
internal static class StereoConverter
{
    /// <summary>-3 dB, the usual gain for folding a centre or surround channel into a front channel.</summary>
    private const float Minus3Db = 0.7071f;

    public static ISampleProvider ToStereo(ISampleProvider source)
    {
        var channels = source.WaveFormat.Channels;

        return channels switch
        {
            1 => new MonoToStereoSampleProvider(source), // copies the sample to both channels at full level
            2 => source,
            > 2 => new ChannelMixerSampleProvider(source, DownmixMatrix(channels)),
            _ => throw new NotSupportedException($"Audio with {channels} channels is not supported."),
        };
    }

    /// <summary>
    /// The mixing matrix for folding <paramref name="channels"/> channels down to stereo, as
    /// <c>[input channel, output channel]</c> (the orientation <see cref="ChannelMixerSampleProvider"/> expects).
    /// <para>
    /// Layouts are assumed to follow the standard Windows channel order: 3 = FL FR FC, 4 = FL FR BL BR,
    /// 5 = FL FR FC BL BR, 6 = FL FR FC LFE BL BR (5.1), 8 = FL FR FC LFE BL BR SL SR (7.1). Centre and surround
    /// channels go in at -3 dB, the LFE channel is dropped. Any other count uses a plain split: even-numbered
    /// channels to the left, odd-numbered to the right, each side averaged.
    /// </para>
    /// The result is not normalised, so a clip that is loud on every channel at once can exceed full scale.
    /// The output mixer clamps, and the per-sound volume brings it back down.
    /// </summary>
    internal static float[,] DownmixMatrix(int channels)
    {
        var matrix = new float[channels, 2];

        const int L = 0;
        const int R = 1;

        switch (channels)
        {
            case 3: // FL FR FC
                matrix[0, L] = 1f;
                matrix[1, R] = 1f;
                matrix[2, L] = matrix[2, R] = Minus3Db;
                break;

            case 4: // FL FR BL BR
                matrix[0, L] = 1f;
                matrix[1, R] = 1f;
                matrix[2, L] = Minus3Db;
                matrix[3, R] = Minus3Db;
                break;

            case 5: // FL FR FC BL BR
                matrix[0, L] = 1f;
                matrix[1, R] = 1f;
                matrix[2, L] = matrix[2, R] = Minus3Db;
                matrix[3, L] = Minus3Db;
                matrix[4, R] = Minus3Db;
                break;

            case 6: // FL FR FC LFE BL BR
                matrix[0, L] = 1f;
                matrix[1, R] = 1f;
                matrix[2, L] = matrix[2, R] = Minus3Db;
                // channel 3 (LFE) is dropped
                matrix[4, L] = Minus3Db;
                matrix[5, R] = Minus3Db;
                break;

            case 8: // FL FR FC LFE BL BR SL SR
                matrix[0, L] = 1f;
                matrix[1, R] = 1f;
                matrix[2, L] = matrix[2, R] = Minus3Db;
                // channel 3 (LFE) is dropped
                matrix[4, L] = Minus3Db;
                matrix[5, R] = Minus3Db;
                matrix[6, L] = Minus3Db;
                matrix[7, R] = Minus3Db;
                break;

            default:
                var leftCount = (channels + 1) / 2;
                var rightCount = channels / 2;
                for (var c = 0; c < channels; c++)
                {
                    if (c % 2 == 0)
                    {
                        matrix[c, L] = 1f / leftCount;
                    }
                    else
                    {
                        matrix[c, R] = 1f / rightCount;
                    }
                }

                break;
        }

        return matrix;
    }
}
