using System.Runtime.InteropServices;
using Tapdeck.Audio.Clips;

namespace Tapdeck.Audio.Tests.Clips;

public class PreloadedClipTests
{
    /// <summary>A clip holding a 2 s, 440 Hz stereo sine at 48 kHz, amplitude 0.5.</summary>
    private static PreloadedClip Sine(double seconds = 2.0)
    {
        var frames = (int)(48000 * seconds);
        var samples = new float[frames * 2];
        for (var i = 0; i < frames; i++)
        {
            var value = (float)(0.5 * Math.Sin(2 * Math.PI * 440 * i / 48000));
            samples[i * 2] = value;
            samples[i * 2 + 1] = value;
        }

        return new PreloadedClip(Guid.NewGuid(), @"C:\sine.wav", samples);
    }

    private static float[] ArrayOf(ReadOnlyMemory<float> memory)
    {
        Assert.True(MemoryMarshal.TryGetArray(memory, out var segment), "Expected the buffer to be backed by an array.");
        Assert.Equal(0, segment.Offset);
        Assert.Equal(memory.Length, segment.Count);
        return segment.Array!;
    }

    [Fact]
    public void Basic_properties_describe_the_canonical_clip()
    {
        var id = Guid.NewGuid();
        var clip = new PreloadedClip(id, @"C:\a\b.wav", new float[48000 * 2 * 3]);

        Assert.Equal(id, clip.Id);
        Assert.Equal(@"C:\a\b.wav", clip.FilePath);
        Assert.Equal(48000 * 3, clip.FrameCount);
        Assert.Equal(TimeSpan.FromSeconds(3), clip.Duration);
        Assert.Equal(48000 * 2 * 3, clip.Samples.Length);
    }

    [Fact]
    public void A_clip_must_hold_whole_stereo_frames()
    {
        Assert.Throws<ArgumentException>(() => new PreloadedClip(Guid.NewGuid(), "x", new float[3]));
    }

    [Fact]
    public void The_48000_buffer_is_the_canonical_array_itself_with_no_copy_and_no_resample()
    {
        var clip = Sine();

        var buffer = clip.GetBuffer(48000);

        Assert.Same(ArrayOf(clip.Samples), ArrayOf(buffer));
        Assert.Equal(0, clip.ResampleRuns);
    }

    [Fact]
    public void A_44100_buffer_has_the_right_length_pitch_and_level()
    {
        var clip = Sine();

        var buffer = clip.GetBuffer(44100).Span;

        Assert.Equal(0, buffer.Length % 2);
        Assert.InRange(buffer.Length / 2, 88200 - 16, 88200 + 16); // 2 s at 44.1 kHz
        Assert.InRange(Signal.Frequency(Signal.Middle(buffer, 2), 2, 44100), 440 * 0.99, 440 * 1.01);
        Assert.InRange(Signal.Rms(buffer, 2, 0), 0.5 / Math.Sqrt(2) * 0.98, 0.5 / Math.Sqrt(2) * 1.02);
    }

    [Fact]
    public void A_96000_buffer_is_twice_as_long()
    {
        var clip = Sine();

        var buffer = clip.GetBuffer(96000).Span;

        Assert.InRange(buffer.Length / 2, 192000 - 32, 192000 + 32);
        Assert.InRange(Signal.Frequency(Signal.Middle(buffer, 2), 2, 96000), 440 * 0.99, 440 * 1.01);
    }

    [Fact]
    public void The_second_request_for_a_rate_returns_the_same_buffer_without_resampling_again()
    {
        var clip = Sine();

        var first = clip.GetBuffer(44100);
        var second = clip.GetBuffer(44100);

        Assert.Same(ArrayOf(first), ArrayOf(second));
        Assert.Equal(1, clip.ResampleRuns);
    }

    [Fact]
    public void Concurrent_requests_for_one_rate_resample_once_and_all_get_the_same_buffer()
    {
        var clip = Sine(seconds: 4.0);
        const int threads = 16;
        var results = new float[threads][];
        using var start = new Barrier(threads);

        Parallel.For(0, threads, new ParallelOptions { MaxDegreeOfParallelism = threads }, i =>
        {
            start.SignalAndWait(); // release every thread at once to maximise contention
            results[i] = ArrayOf(clip.GetBuffer(44100));
        });

        Assert.Equal(1, clip.ResampleRuns);
        Assert.All(results, r => Assert.Same(results[0], r));
    }

    [Fact]
    public void Different_rates_are_cached_independently_and_listed_in_order()
    {
        var clip = Sine(seconds: 0.5);
        Assert.Equal([48000], clip.CachedSampleRates);

        clip.GetBuffer(96000);
        clip.GetBuffer(44100);
        clip.GetBuffer(96000);

        Assert.Equal([44100, 48000, 96000], clip.CachedSampleRates);
        Assert.Equal(2, clip.ResampleRuns);
    }

    [Fact]
    public void A_buffer_is_not_cached_until_it_is_requested()
    {
        var clip = Sine(seconds: 0.5);

        Assert.DoesNotContain(44100, clip.CachedSampleRates);
        Assert.Equal(0, clip.ResampleRuns);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    [InlineData(-48000)]
    public void A_sample_rate_that_is_not_positive_is_rejected(int rate)
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => Sine(0.1).GetBuffer(rate));
    }

    [Fact]
    public void Resampling_does_not_change_the_canonical_samples()
    {
        var clip = Sine(seconds: 0.5);
        var before = clip.Samples.ToArray();

        clip.GetBuffer(44100);
        clip.GetBuffer(96000);

        Assert.Equal(before, clip.Samples.ToArray());
    }

    [Fact]
    public void A_resampled_mono_style_clip_keeps_both_channels_equal()
    {
        var clip = Sine(seconds: 0.5);

        var buffer = clip.GetBuffer(44100).Span;

        Assert.True(Signal.MaxChannelDifference(buffer) < 1e-6f);
    }
}
