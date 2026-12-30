using Tapdeck.Audio.Mixing;

namespace Tapdeck.Audio.Tests.Mixing;

/// <summary>Looping plays: no gap at the seam, and a clean fade when they are stopped.</summary>
public class OutputMixerLoopTests
{
    private const int Rate = 48000;

    private static readonly Guid Id = Guid.NewGuid();

    /// <summary>Left = frame + 1 thousandths, right = the negative, so every frame of the clip can be told apart.</summary>
    private static float[] Ramp(int frames)
    {
        var samples = new float[frames * 2];
        for (var i = 0; i < frames; i++)
        {
            samples[i * 2] = (i + 1) / 1000f;
            samples[i * 2 + 1] = -(i + 1) / 1000f;
        }

        return samples;
    }

    private static float[] Render(OutputMixer mixer, int frames)
    {
        var buffer = new float[frames * 2];
        mixer.Read(buffer);
        return buffer;
    }

    [Theory]
    [InlineData(7)] // the clip is shorter than the buffer, so one read goes round many times
    [InlineData(100)] // the clip ends exactly at the end of the buffer
    [InlineData(130)] // the seam falls inside a later buffer
    public void A_loop_repeats_with_no_gap(int clipFrames)
    {
        var mixer = new OutputMixer(Rate);
        var clip = Ramp(clipFrames);
        mixer.Play(Id, clip, 1f, RetriggerMode.Loop);

        for (var read = 0; read < 5; read++)
        {
            var output = Render(mixer, 100);
            for (var i = 0; i < 100; i++)
            {
                var frame = (read * 100 + i) % clipFrames;
                Assert.Equal(clip[frame * 2], output[i * 2], 1e-6f);
                Assert.Equal(clip[frame * 2 + 1], output[i * 2 + 1], 1e-6f);
            }
        }

        Assert.True(mixer.IsLooping(Id));
        Assert.Equal(1, mixer.ActiveVoiceCount);
    }

    [Fact]
    public void Stopping_a_loop_fades_it_across_the_seam_and_then_it_is_gone()
    {
        var mixer = new OutputMixer(Rate);
        var clip = Enumerable.Repeat(0.5f, 200).ToArray(); // 100 frames, shorter than the fade
        mixer.Play(Id, clip, 1f, RetriggerMode.Loop);
        Render(mixer, 100); // the loop is now back at frame 0, where a fade must not be mistaken for "not started yet"

        mixer.StopLoop(Id);
        var output = Render(mixer, mixer.FadeFrames + 50);

        for (var i = 0; i < mixer.FadeFrames; i++)
        {
            Assert.Equal(0.5f * (mixer.FadeFrames - i) / mixer.FadeFrames, output[i * 2], 1e-5f);
        }

        Assert.All(output[(mixer.FadeFrames * 2)..], s => Assert.Equal(0f, s));
        Assert.False(mixer.IsLooping(Id));
        Assert.Equal(0, mixer.ActiveVoiceCount);
    }

    [Fact]
    public void A_loop_started_and_stopped_within_one_buffer_makes_no_sound()
    {
        var mixer = new OutputMixer(Rate);
        mixer.Play(Id, Ramp(50), 1f, RetriggerMode.Loop);
        mixer.StopLoop(Id);

        Assert.All(Render(mixer, 100), s => Assert.Equal(0f, s));
        Assert.Equal(0, mixer.ActiveVoiceCount);
    }

    [Fact]
    public void Stopping_a_loop_leaves_other_sounds_and_other_plays_alone()
    {
        var mixer = new OutputMixer(Rate);
        var other = Guid.NewGuid();
        mixer.Play(Id, new float[20000], 1f, RetriggerMode.Overlap);
        mixer.Play(other, Ramp(50), 1f, RetriggerMode.Loop);
        mixer.Play(Id, Ramp(50), 1f, RetriggerMode.Loop);
        Render(mixer, 100);

        mixer.StopLoop(Id);
        Render(mixer, 1000);

        Assert.True(mixer.IsLooping(other));
        Assert.Equal(2, mixer.ActiveVoiceCount);
    }

    [Fact]
    public void Stop_all_ends_every_loop()
    {
        var mixer = new OutputMixer(Rate);
        mixer.Play(Id, Ramp(50), 1f, RetriggerMode.Loop);
        Render(mixer, 100);

        mixer.StopAll();
        Render(mixer, mixer.FadeFrames);

        Assert.False(mixer.IsLooping(Id));
        Assert.Equal(0, mixer.ActiveVoiceCount);
    }

    [Fact]
    public void An_empty_clip_does_not_loop()
    {
        var mixer = new OutputMixer(Rate);
        mixer.Play(Id, Array.Empty<float>(), 1f, RetriggerMode.Loop);

        Render(mixer, 100);

        Assert.False(mixer.IsLooping(Id));
        Assert.Equal(0, mixer.ActiveVoiceCount);
    }
}
