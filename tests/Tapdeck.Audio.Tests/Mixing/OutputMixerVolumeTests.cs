using Tapdeck.Audio.Mixing;

namespace Tapdeck.Audio.Tests.Mixing;

/// <summary>The level of a whole output, which scales every sound it plays.</summary>
public class OutputMixerVolumeTests
{
    private const int Rate = 48000;

    private static float[] Constant(int frames, float value)
    {
        var samples = new float[frames * 2];
        Array.Fill(samples, value);
        return samples;
    }

    private static float[] Render(OutputMixer mixer, int frames)
    {
        var buffer = new float[frames * 2];
        Assert.Equal(buffer.Length, mixer.Read(buffer));
        return buffer;
    }

    [Fact]
    public void The_level_starts_at_full_and_leaves_sounds_unchanged()
    {
        var mixer = new OutputMixer(Rate);
        mixer.Play(Guid.NewGuid(), Constant(1000, 0.6f), 1f, RetriggerMode.Overlap);

        Assert.Equal(1f, mixer.Volume);
        Assert.All(Render(mixer, 500), s => Assert.Equal(0.6f, s, 1e-6f));
    }

    [Fact]
    public void A_starting_level_applies_from_the_first_sample()
    {
        var mixer = new OutputMixer(Rate, volume: 0.25f);
        mixer.Play(Guid.NewGuid(), Constant(1000, 0.8f), 1f, RetriggerMode.Overlap);

        Assert.All(Render(mixer, 500), s => Assert.Equal(0.2f, s, 1e-6f));
    }

    [Fact]
    public void The_level_multiplies_with_the_sounds_own_gain()
    {
        var mixer = new OutputMixer(Rate, volume: 0.5f);
        mixer.Play(Guid.NewGuid(), Constant(1000, 0.8f), 0.5f, RetriggerMode.Overlap);

        Assert.All(Render(mixer, 500), s => Assert.Equal(0.2f, s, 1e-6f));
    }

    [Fact]
    public void A_change_reaches_a_sound_that_is_already_playing()
    {
        var mixer = new OutputMixer(Rate);
        mixer.Play(Guid.NewGuid(), Constant(20000, 0.8f), 1f, RetriggerMode.Overlap);
        Render(mixer, 100);

        mixer.SetVolume(0.5f);
        Render(mixer, 100); // the buffer the change moves across

        Assert.All(Render(mixer, 100), s => Assert.Equal(0.4f, s, 1e-6f));
    }

    [Fact]
    public void A_change_moves_in_a_straight_line_across_one_buffer_without_a_jump()
    {
        var mixer = new OutputMixer(Rate);
        mixer.Play(Guid.NewGuid(), Constant(20000, 1f), 1f, RetriggerMode.Overlap);
        Render(mixer, 100);

        mixer.SetVolume(0f);
        var moving = Render(mixer, 100);

        var left = Enumerable.Range(0, 100).Select(i => moving[i * 2]).ToArray();
        Assert.True(left[0] > 0.98f, $"The first frame jumped to {left[0]}.");
        Assert.Equal(0f, left[^1], 1e-6f);
        for (var i = 1; i < left.Length; i++)
        {
            Assert.InRange(left[i - 1] - left[i], 0.0099f, 0.0101f);
        }

        Assert.All(Render(mixer, 100), s => Assert.Equal(0f, s));
    }

    [Fact]
    public void A_change_made_while_idle_does_not_fade_in_the_next_sound()
    {
        var mixer = new OutputMixer(Rate);
        mixer.SetVolume(0.5f);
        Render(mixer, 100); // idle: nothing to scale

        mixer.Play(Guid.NewGuid(), Constant(1000, 0.8f), 1f, RetriggerMode.Overlap);

        Assert.All(Render(mixer, 100), s => Assert.Equal(0.4f, s, 1e-6f));
    }

    [Theory]
    [InlineData(-1f, 0f)]
    [InlineData(2f, 1f)]
    [InlineData(float.NaN, 0f)]
    [InlineData(0.3f, 0.3f)]
    public void The_level_is_kept_between_0_and_1(float asked, float expected)
    {
        var mixer = new OutputMixer(Rate);

        mixer.SetVolume(asked);

        Assert.Equal(expected, mixer.Volume);
    }
}
