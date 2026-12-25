using System.Runtime.CompilerServices;
using NAudio.Wave;
using Tapdeck.Audio.Mixing;

namespace Tapdeck.Audio.Tests.Mixing;

public class OutputMixerTests
{
    private const int Rate = 48000;

    /// <summary>5 ms at 48 kHz.</summary>
    private const int Fade = 240;

    private const float Tolerance = 1e-6f;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    // ---- Helpers -----------------------------------------------------------------------------------------------

    private static float[] Constant(int frames, float value) => Constant(frames, value, value);

    private static float[] Constant(int frames, float left, float right)
    {
        var samples = new float[frames * 2];
        for (var i = 0; i < frames; i++)
        {
            samples[i * 2] = left;
            samples[i * 2 + 1] = right;
        }

        return samples;
    }

    /// <summary>Left = (frame + 1) / 10000, right = the negative of it, so every frame is unique and the channels differ.</summary>
    private static float[] Ramp(int frames)
    {
        var samples = new float[frames * 2];
        for (var i = 0; i < frames; i++)
        {
            samples[i * 2] = (i + 1) / 10000f;
            samples[i * 2 + 1] = -(i + 1) / 10000f;
        }

        return samples;
    }

    private static float[] Sine(int frames, double frequency, double amplitude)
    {
        var samples = new float[frames * 2];
        for (var i = 0; i < frames; i++)
        {
            var v = (float)(amplitude * Math.Sin(2 * Math.PI * frequency * i / Rate));
            samples[i * 2] = v;
            samples[i * 2 + 1] = v * 0.5f;
        }

        return samples;
    }

    /// <summary>Reads <paramref name="frames"/> frames in one call.</summary>
    private static float[] Render(OutputMixer mixer, int frames)
    {
        var buffer = new float[frames * 2];
        var read = mixer.Read(buffer);
        Assert.Equal(buffer.Length, read);
        return buffer;
    }

    /// <summary>Reads <paramref name="frames"/> frames in reads of <paramref name="chunkFrames"/> frames.</summary>
    private static float[] RenderChunked(OutputMixer mixer, int frames, int chunkFrames)
    {
        var result = new float[frames * 2];
        for (var done = 0; done < frames; done += chunkFrames)
        {
            var n = Math.Min(chunkFrames, frames - done);
            var read = mixer.Read(result.AsSpan(done * 2, n * 2));
            Assert.Equal(n * 2, read);
        }

        return result;
    }

    private static float Left(float[] stereo, int frame) => stereo[frame * 2];

    private static float Right(float[] stereo, int frame) => stereo[frame * 2 + 1];

    /// <summary>The fade multiplier at frame <paramref name="f"/> after a fade began: 1 at the start, 1/240 on the last frame.</summary>
    private static float FadeLevel(int f) => (Fade - f) / (float)Fade;

    private static void AssertSame(float[] expected, float[] actual, float tolerance = Tolerance)
    {
        Assert.Equal(expected.Length, actual.Length);
        for (var i = 0; i < expected.Length; i++)
        {
            if (Math.Abs(expected[i] - actual[i]) > tolerance)
            {
                Assert.Fail($"Samples differ at index {i} (frame {i / 2}, channel {i % 2}): expected {expected[i]}, got {actual[i]}.");
            }
        }
    }

    private static void AssertSilent(float[] samples, int fromFrame = 0, int toFrame = int.MaxValue)
    {
        var to = Math.Min(toFrame, samples.Length / 2);
        for (var f = fromFrame; f < to; f++)
        {
            if (Left(samples, f) != 0f || Right(samples, f) != 0f)
            {
                Assert.Fail($"Expected silence at frame {f}, got L={Left(samples, f)} R={Right(samples, f)}.");
            }
        }
    }

    // ---- Construction ------------------------------------------------------------------------------------------

    [Fact]
    public void The_format_is_stereo_float_at_the_device_rate()
    {
        var mixer = new OutputMixer(44100);

        Assert.Equal(WaveFormatEncoding.IeeeFloat, mixer.WaveFormat.Encoding);
        Assert.Equal(2, mixer.WaveFormat.Channels);
        Assert.Equal(44100, mixer.WaveFormat.SampleRate);
        Assert.Equal(32, mixer.WaveFormat.BitsPerSample);
    }

    [Theory]
    [InlineData(48000, 240)]
    [InlineData(44100, 220)]
    [InlineData(96000, 480)]
    [InlineData(192000, 960)]
    [InlineData(8000, 40)]
    [InlineData(1000, 5)]
    [InlineData(100, 1)] // 0.5 frames rounds down to 0, so the minimum of 1 applies
    [InlineData(1, 1)]
    public void The_fade_lasts_five_milliseconds_and_never_less_than_one_frame(int sampleRate, int expectedFrames)
    {
        Assert.Equal(expectedFrames, new OutputMixer(sampleRate).FadeFrames);
    }

    [Fact]
    public void The_fade_length_comes_from_the_shared_constant()
    {
        Assert.Equal(5, AudioConstants.StopFadeMilliseconds);
        Assert.Equal(Rate * AudioConstants.StopFadeMilliseconds / 1000, new OutputMixer(Rate).FadeFrames);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-48000)]
    public void A_sample_rate_that_is_not_positive_is_rejected(int rate)
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => new OutputMixer(rate));
    }

    // ---- Idle --------------------------------------------------------------------------------------------------

    [Theory]
    [InlineData(2)]
    [InlineData(960)]
    [InlineData(48000 * 2)]
    public void An_idle_mixer_returns_the_whole_buffer_as_silence(int samples)
    {
        var mixer = new OutputMixer(Rate);
        var buffer = new float[samples];
        Array.Fill(buffer, 0.75f); // stale contents must be cleared, not mixed into

        var read = mixer.Read(buffer);

        Assert.Equal(samples, read); // returning less than asked, or 0, would stop an NAudio player
        Assert.All(buffer, s => Assert.Equal(0f, s));
        Assert.Equal(0, mixer.ActiveVoiceCount);
    }

    [Fact]
    public void An_empty_buffer_returns_zero()
    {
        var mixer = new OutputMixer(Rate);
        mixer.Play(Guid.NewGuid(), Constant(10, 0.5f), 1f, RetriggerMode.Overlap);

        Assert.Equal(0, mixer.Read(Span<float>.Empty));
        Assert.Equal(1, mixer.PendingCommandCount + mixer.ActiveVoiceCount); // nothing was consumed or lost
    }

    // ---- A single voice ----------------------------------------------------------------------------------------

    [Fact]
    public void A_voice_outputs_its_samples_exactly_with_the_channels_kept_apart()
    {
        var mixer = new OutputMixer(Rate);
        var clip = Ramp(500);
        mixer.Play(Guid.NewGuid(), clip, 1f, RetriggerMode.Overlap);

        var output = Render(mixer, 500);

        AssertSame(clip, output, tolerance: 0f);
    }

    [Theory]
    [InlineData(0.5f)]
    [InlineData(0.25f)]
    [InlineData(2f)]
    public void The_gain_scales_the_voice(float gain)
    {
        var mixer = new OutputMixer(Rate);
        mixer.Play(Guid.NewGuid(), Constant(100, 0.1f, -0.2f), gain, RetriggerMode.Overlap);

        var output = Render(mixer, 100);

        for (var f = 0; f < 100; f++)
        {
            Assert.Equal(0.1f * gain, Left(output, f), Tolerance);
            Assert.Equal(-0.2f * gain, Right(output, f), Tolerance);
        }
    }

    [Fact]
    public void A_gain_of_zero_is_silent_but_still_plays_through()
    {
        var mixer = new OutputMixer(Rate);
        mixer.Play(Guid.NewGuid(), Constant(100, 0.9f), 0f, RetriggerMode.Overlap);

        AssertSilent(Render(mixer, 50));
        Assert.Equal(1, mixer.ActiveVoiceCount);
        AssertSilent(Render(mixer, 100));
        Assert.Equal(0, mixer.ActiveVoiceCount);
    }

    [Fact]
    public void A_voice_that_ends_in_the_middle_of_a_buffer_is_followed_by_silence_and_is_removed()
    {
        var mixer = new OutputMixer(Rate);
        var clip = Ramp(100);
        mixer.Play(Guid.NewGuid(), clip, 1f, RetriggerMode.Overlap);

        var output = Render(mixer, 256);

        AssertSame(clip, output[..200], tolerance: 0f);
        AssertSilent(output, fromFrame: 100);
        Assert.Equal(0, mixer.ActiveVoiceCount);
    }

    [Fact]
    public void A_voice_that_ends_exactly_at_the_end_of_a_buffer_is_removed_by_that_read()
    {
        var mixer = new OutputMixer(Rate);
        mixer.Play(Guid.NewGuid(), Constant(256, 0.5f), 1f, RetriggerMode.Overlap);

        Render(mixer, 255);
        Assert.Equal(1, mixer.ActiveVoiceCount);
        Render(mixer, 1);
        Assert.Equal(0, mixer.ActiveVoiceCount);
    }

    [Fact]
    public void A_voice_carries_on_seamlessly_across_reads_of_any_size()
    {
        var mixer = new OutputMixer(Rate);
        var clip = Ramp(1000);
        mixer.Play(Guid.NewGuid(), clip, 1f, RetriggerMode.Overlap);

        var output = new List<float>();
        foreach (var frames in new[] { 1, 299, 300, 17, 383 })
        {
            output.AddRange(Render(mixer, frames));
        }

        AssertSame(clip, output.ToArray(), tolerance: 0f);
        Assert.Equal(0, mixer.ActiveVoiceCount);
    }

    [Fact]
    public void A_clip_with_no_samples_makes_no_voice()
    {
        var mixer = new OutputMixer(Rate);
        mixer.Play(Guid.NewGuid(), ReadOnlyMemory<float>.Empty, 1f, RetriggerMode.Overlap);

        AssertSilent(Render(mixer, 100));
        Assert.Equal(0, mixer.ActiveVoiceCount);
    }

    [Fact]
    public void Commands_wait_in_the_queue_until_the_next_read()
    {
        var mixer = new OutputMixer(Rate);

        mixer.Play(Guid.NewGuid(), Constant(10, 0.5f), 1f, RetriggerMode.Overlap);
        mixer.StopAll();
        Assert.Equal(2, mixer.PendingCommandCount);
        Assert.Equal(0, mixer.ActiveVoiceCount);

        Render(mixer, 1);
        Assert.Equal(0, mixer.PendingCommandCount);
    }

    // ---- Overlap -----------------------------------------------------------------------------------------------

    [Fact]
    public void Overlapping_voices_add_up()
    {
        var mixer = new OutputMixer(Rate);
        mixer.Play(Guid.NewGuid(), Constant(100, 0.25f, -0.1f), 1f, RetriggerMode.Overlap);
        mixer.Play(Guid.NewGuid(), Constant(100, 0.5f, 0.3f), 1f, RetriggerMode.Overlap);

        var output = Render(mixer, 100);

        for (var f = 0; f < 100; f++)
        {
            Assert.Equal(0.75f, Left(output, f), Tolerance);
            Assert.Equal(0.2f, Right(output, f), Tolerance);
        }

        Assert.Equal(0, mixer.ActiveVoiceCount);
    }

    [Fact]
    public void Overlapping_plays_of_the_same_sound_stack_and_each_runs_from_its_own_start()
    {
        var mixer = new OutputMixer(Rate);
        var id = Guid.NewGuid();
        var clip = Ramp(200);
        mixer.Play(id, clip, 1f, RetriggerMode.Overlap);
        var first = Render(mixer, 100); // the first play is 100 frames in
        mixer.Play(id, clip, 1f, RetriggerMode.Overlap);

        var output = Render(mixer, 100);

        AssertSame(clip[..200], first, tolerance: 0f);
        for (var f = 0; f < 100; f++)
        {
            // First play's frames 100..199 plus the second play's frames 0..99.
            Assert.Equal(clip[(100 + f) * 2] + clip[f * 2], Left(output, f), Tolerance);
            Assert.Equal(clip[(100 + f) * 2 + 1] + clip[f * 2 + 1], Right(output, f), Tolerance);
        }
    }

    [Fact]
    public void Overlap_never_fades_the_earlier_play()
    {
        var mixer = new OutputMixer(Rate);
        var id = Guid.NewGuid();
        mixer.Play(id, Constant(5000, 0.25f), 1f, RetriggerMode.Overlap);
        Render(mixer, 100);
        mixer.Play(id, Constant(5000, 0.25f), 1f, RetriggerMode.Overlap);

        var output = Render(mixer, 1000);

        Assert.All(Enumerable.Range(0, 1000), f => Assert.Equal(0.5f, Left(output, f), Tolerance));
    }

    // ---- Clamping ----------------------------------------------------------------------------------------------

    [Fact]
    public void The_sum_is_clamped_to_plus_and_minus_one()
    {
        var mixer = new OutputMixer(Rate);
        mixer.Play(Guid.NewGuid(), Constant(100, 0.8f, -0.8f), 1f, RetriggerMode.Overlap);
        mixer.Play(Guid.NewGuid(), Constant(100, 0.8f, -0.8f), 1f, RetriggerMode.Overlap);

        var output = Render(mixer, 100);

        for (var f = 0; f < 100; f++)
        {
            Assert.Equal(1f, Left(output, f));
            Assert.Equal(-1f, Right(output, f));
        }
    }

    [Fact]
    public void Samples_exactly_at_full_scale_pass_through_unchanged()
    {
        var mixer = new OutputMixer(Rate);
        mixer.Play(Guid.NewGuid(), Constant(10, 1f, -1f), 1f, RetriggerMode.Overlap);

        var output = Render(mixer, 10);

        Assert.All(Enumerable.Range(0, 10), f =>
        {
            Assert.Equal(1f, Left(output, f));
            Assert.Equal(-1f, Right(output, f));
        });
    }

    [Fact]
    public void Many_loud_voices_never_produce_a_sample_beyond_full_scale()
    {
        var mixer = new OutputMixer(Rate);
        for (var i = 0; i < 20; i++)
        {
            mixer.Play(Guid.NewGuid(), Sine(2000, 300 + i * 50, 0.9), 1f, RetriggerMode.Overlap);
        }

        var output = Render(mixer, 2000);

        Assert.All(output, s => Assert.InRange(s, -1f, 1f));
        Assert.Contains(output, s => s == 1f || s == -1f); // and it really did hit the limit
    }

    // ---- Restart -----------------------------------------------------------------------------------------------

    [Fact]
    public void Restart_fades_the_old_play_out_while_the_new_one_starts_at_full_level()
    {
        var mixer = new OutputMixer(Rate);
        var id = Guid.NewGuid();
        mixer.Play(id, Constant(5000, 0.5f), 1f, RetriggerMode.Overlap);
        AssertSame(Constant(100, 0.5f), Render(mixer, 100)); // the old play is running at full level

        mixer.Play(id, Constant(5000, 0.25f), 1f, RetriggerMode.Restart);
        var output = Render(mixer, 400);

        for (var f = 0; f < Fade; f++)
        {
            // New play at full level from frame 0, old play on a linear ramp from full level down.
            Assert.Equal(0.25f + 0.5f * FadeLevel(f), Left(output, f), Tolerance);
            Assert.Equal(0.25f + 0.5f * FadeLevel(f), Right(output, f), Tolerance);
        }

        for (var f = Fade; f < 400; f++)
        {
            Assert.Equal(0.25f, Left(output, f), Tolerance); // the old play is gone
        }

        Assert.Equal(1, mixer.ActiveVoiceCount);
    }

    [Fact]
    public void Restart_ends_the_old_play_exactly_one_fade_length_after_it_begins()
    {
        var mixer = new OutputMixer(Rate);
        var id = Guid.NewGuid();
        mixer.Play(id, Constant(5000, 0.5f), 1f, RetriggerMode.Overlap);
        Render(mixer, 10);
        mixer.Play(id, Constant(5000, 0.25f), 1f, RetriggerMode.Restart);

        Render(mixer, Fade - 1);
        Assert.Equal(2, mixer.ActiveVoiceCount); // the old play is still fading
        Render(mixer, 1);
        Assert.Equal(1, mixer.ActiveVoiceCount); // and now it is gone
    }

    [Fact]
    public void Restart_only_fades_plays_of_the_same_sound()
    {
        var mixer = new OutputMixer(Rate);
        var kick = Guid.NewGuid();
        var snare = Guid.NewGuid();
        mixer.Play(kick, Constant(5000, 0.1f), 1f, RetriggerMode.Overlap);
        mixer.Play(snare, Constant(5000, 0.2f), 1f, RetriggerMode.Overlap);
        Render(mixer, 100);

        mixer.Play(kick, Constant(5000, 0.4f), 1f, RetriggerMode.Restart);
        var output = Render(mixer, 400);

        for (var f = 0; f < 400; f++)
        {
            var oldKick = f < Fade ? 0.1f * FadeLevel(f) : 0f;
            Assert.Equal(0.2f + 0.4f + oldKick, Left(output, f), Tolerance); // snare untouched
        }
    }

    [Fact]
    public void Restart_fades_every_earlier_play_of_the_sound_not_just_the_latest()
    {
        var mixer = new OutputMixer(Rate);
        var id = Guid.NewGuid();
        mixer.Play(id, Constant(5000, 0.1f), 1f, RetriggerMode.Overlap);
        Render(mixer, 50);
        mixer.Play(id, Constant(5000, 0.2f), 1f, RetriggerMode.Overlap);
        Render(mixer, 50);
        Assert.Equal(2, mixer.ActiveVoiceCount);

        mixer.Play(id, Constant(5000, 0.4f), 1f, RetriggerMode.Restart);
        var output = Render(mixer, 400);

        for (var f = 0; f < 400; f++)
        {
            var faded = f < Fade ? (0.1f + 0.2f) * FadeLevel(f) : 0f;
            Assert.Equal(0.4f + faded, Left(output, f), Tolerance);
        }
    }

    [Fact]
    public void Restart_with_nothing_playing_just_plays()
    {
        var mixer = new OutputMixer(Rate);
        var clip = Ramp(100);
        mixer.Play(Guid.NewGuid(), clip, 1f, RetriggerMode.Restart);

        AssertSame(clip, Render(mixer, 100), tolerance: 0f);
    }

    [Fact]
    public void A_second_restart_during_a_fade_does_not_restart_the_fade_of_the_first_one()
    {
        var mixer = new OutputMixer(Rate);
        var id = Guid.NewGuid();
        mixer.Play(id, Constant(5000, 0.5f), 1f, RetriggerMode.Overlap);
        Render(mixer, 50);
        mixer.Play(id, Constant(5000, 0.0f), 1f, RetriggerMode.Restart); // silent replacement: only the fade is audible
        var firstHalf = Render(mixer, 100);

        mixer.Play(id, Constant(5000, 0.0f), 1f, RetriggerMode.Restart);
        var secondHalf = Render(mixer, 200);

        for (var f = 0; f < 100; f++)
        {
            Assert.Equal(0.5f * FadeLevel(f), Left(firstHalf, f), Tolerance);
        }

        for (var f = 0; f < 140; f++)
        {
            // The first old play keeps following its original fade: it is now 100 frames in.
            Assert.Equal(0.5f * FadeLevel(100 + f), Left(secondHalf, f), Tolerance);
        }

        AssertSilent(secondHalf, fromFrame: 140);
    }

    [Fact]
    public void Restarting_within_the_same_batch_drops_the_unplayed_play_instead_of_doubling_it()
    {
        var mixer = new OutputMixer(Rate);
        var id = Guid.NewGuid();
        var first = Constant(1000, 0.3f);
        var second = Ramp(1000);

        // A double tap: both commands are waiting when the audio thread next reads.
        mixer.Play(id, first, 1f, RetriggerMode.Restart);
        mixer.Play(id, second, 1f, RetriggerMode.Restart);
        var output = Render(mixer, 1000);

        AssertSame(second, output, tolerance: 0f); // only the second play is heard, with no doubled attack
        Assert.Equal(0, mixer.ActiveVoiceCount);
    }

    [Fact]
    public void Restart_with_an_empty_clip_still_fades_the_old_play()
    {
        var mixer = new OutputMixer(Rate);
        var id = Guid.NewGuid();
        mixer.Play(id, Constant(5000, 0.5f), 1f, RetriggerMode.Overlap);
        Render(mixer, 20);

        mixer.Play(id, ReadOnlyMemory<float>.Empty, 1f, RetriggerMode.Restart);
        var output = Render(mixer, 300);

        for (var f = 0; f < Fade; f++)
        {
            Assert.Equal(0.5f * FadeLevel(f), Left(output, f), Tolerance);
        }

        AssertSilent(output, fromFrame: Fade);
        Assert.Equal(0, mixer.ActiveVoiceCount);
    }

    [Fact]
    public void The_restart_fade_applies_the_voice_gain()
    {
        var mixer = new OutputMixer(Rate);
        var id = Guid.NewGuid();
        mixer.Play(id, Constant(5000, 1f), 0.5f, RetriggerMode.Overlap);
        Render(mixer, 20);
        mixer.Play(id, Constant(5000, 0f), 1f, RetriggerMode.Restart);

        var output = Render(mixer, Fade);

        for (var f = 0; f < Fade; f++)
        {
            Assert.Equal(0.5f * FadeLevel(f), Left(output, f), Tolerance);
        }
    }

    // ---- Stop all ----------------------------------------------------------------------------------------------

    [Fact]
    public void StopAll_fades_to_silence_in_exactly_the_fade_length_on_a_straight_ramp_down()
    {
        var mixer = new OutputMixer(Rate);
        mixer.Play(Guid.NewGuid(), Constant(5000, 1f), 1f, RetriggerMode.Overlap);
        Render(mixer, 100);

        mixer.StopAll();
        var output = Render(mixer, 600);

        Assert.Equal(1f, Left(output, 0), Tolerance); // continuous with the level just before: no jump, so no click
        for (var f = 0; f < Fade; f++)
        {
            Assert.Equal(FadeLevel(f), Left(output, f), Tolerance);
            Assert.Equal(FadeLevel(f), Right(output, f), Tolerance);
        }

        Assert.Equal(1f / Fade, Left(output, Fade - 1), Tolerance); // the last audible frame
        AssertSilent(output, fromFrame: Fade);              // then exactly silent
    }

    [Fact]
    public void The_stop_all_fade_only_ever_goes_down()
    {
        var mixer = new OutputMixer(Rate);
        mixer.Play(Guid.NewGuid(), Constant(5000, 0.8f), 1f, RetriggerMode.Overlap);
        Render(mixer, 10);

        mixer.StopAll();
        var output = Render(mixer, Fade + 10);

        for (var f = 1; f < Fade; f++)
        {
            Assert.True(Left(output, f) < Left(output, f - 1), $"Frame {f} ({Left(output, f)}) is not below frame {f - 1} ({Left(output, f - 1)}).");
        }

        // No step between neighbouring frames is bigger than one fade step, which is what keeps it free of clicks.
        var largestStep = Enumerable.Range(1, Fade + 9).Max(f => Math.Abs(Left(output, f) - Left(output, f - 1)));
        Assert.True(largestStep <= 0.8f / Fade + Tolerance, $"Largest step was {largestStep}.");
    }

    [Fact]
    public void StopAll_removes_its_voices_exactly_when_the_fade_ends()
    {
        var mixer = new OutputMixer(Rate);
        mixer.Play(Guid.NewGuid(), Constant(5000, 0.5f), 1f, RetriggerMode.Overlap);
        mixer.Play(Guid.NewGuid(), Constant(5000, 0.5f), 1f, RetriggerMode.Overlap);
        Render(mixer, 10);
        Assert.Equal(2, mixer.ActiveVoiceCount);

        mixer.StopAll();
        Render(mixer, Fade - 1);
        Assert.Equal(2, mixer.ActiveVoiceCount);
        Render(mixer, 1);
        Assert.Equal(0, mixer.ActiveVoiceCount);
    }

    [Fact]
    public void StopAll_fades_every_sound()
    {
        var mixer = new OutputMixer(Rate);
        mixer.Play(Guid.NewGuid(), Constant(5000, 0.1f, -0.1f), 1f, RetriggerMode.Overlap);
        mixer.Play(Guid.NewGuid(), Constant(5000, 0.2f, -0.2f), 1f, RetriggerMode.Overlap);
        mixer.Play(Guid.NewGuid(), Constant(5000, 0.3f, -0.3f), 1f, RetriggerMode.Overlap);
        Render(mixer, 25);

        mixer.StopAll();
        var output = Render(mixer, 400);

        for (var f = 0; f < Fade; f++)
        {
            Assert.Equal(0.6f * FadeLevel(f), Left(output, f), Tolerance);
            Assert.Equal(-0.6f * FadeLevel(f), Right(output, f), Tolerance);
        }

        AssertSilent(output, fromFrame: Fade);
    }

    [Fact]
    public void StopAll_applies_each_voices_own_gain_to_its_fade()
    {
        var mixer = new OutputMixer(Rate);
        mixer.Play(Guid.NewGuid(), Constant(5000, 1f), 0.5f, RetriggerMode.Overlap);
        Render(mixer, 10);

        mixer.StopAll();
        var output = Render(mixer, Fade);

        for (var f = 0; f < Fade; f++)
        {
            Assert.Equal(0.5f * FadeLevel(f), Left(output, f), Tolerance);
        }
    }

    [Fact]
    public void A_second_StopAll_during_the_fade_does_not_restart_it()
    {
        var mixer = new OutputMixer(Rate);
        mixer.Play(Guid.NewGuid(), Constant(5000, 1f), 1f, RetriggerMode.Overlap);
        Render(mixer, 10);

        mixer.StopAll();
        var first = Render(mixer, 100);
        mixer.StopAll();
        var second = Render(mixer, 200);

        for (var f = 0; f < 100; f++)
        {
            Assert.Equal(FadeLevel(f), Left(first, f), Tolerance);
        }

        for (var f = 0; f < Fade - 100; f++)
        {
            Assert.Equal(FadeLevel(100 + f), Left(second, f), Tolerance);
        }

        AssertSilent(second, fromFrame: Fade - 100);
    }

    [Fact]
    public void StopAll_on_an_idle_mixer_is_harmless()
    {
        var mixer = new OutputMixer(Rate);

        mixer.StopAll();
        mixer.StopAll();

        AssertSilent(Render(mixer, 100));
        Assert.Equal(0, mixer.ActiveVoiceCount);
        Assert.Equal(0, mixer.PendingCommandCount);
    }

    [Fact]
    public void A_sound_played_after_StopAll_plays_at_full_level()
    {
        var mixer = new OutputMixer(Rate);
        mixer.Play(Guid.NewGuid(), Constant(5000, 0.5f), 1f, RetriggerMode.Overlap);
        Render(mixer, 10);
        mixer.StopAll();
        Render(mixer, 100); // part-way through the fade

        var id = Guid.NewGuid();
        mixer.Play(id, Constant(1000, 0.25f), 1f, RetriggerMode.Overlap);
        var output = Render(mixer, 200);

        for (var f = 0; f < 200; f++)
        {
            var fadingOld = f < Fade - 100 ? 0.5f * FadeLevel(100 + f) : 0f;
            Assert.Equal(0.25f + fadingOld, Left(output, f), Tolerance); // the new sound is untouched by the earlier StopAll
        }
    }

    [Fact]
    public void The_fade_continues_across_reads_of_any_size()
    {
        var oneRead = new OutputMixer(Rate);
        var manyReads = new OutputMixer(Rate);
        foreach (var mixer in new[] { oneRead, manyReads })
        {
            mixer.Play(Guid.NewGuid(), Sine(5000, 440, 0.7), 0.9f, RetriggerMode.Overlap);
            Render(mixer, 33);
            mixer.StopAll();
        }

        var expected = Render(oneRead, 400);
        var actual = RenderChunked(manyReads, 400, chunkFrames: 7);

        AssertSame(expected, actual);
    }

    [Fact]
    public void A_clip_shorter_than_the_fade_ends_with_its_clip_not_with_the_fade()
    {
        var mixer = new OutputMixer(Rate);
        mixer.Play(Guid.NewGuid(), Constant(100, 1f), 1f, RetriggerMode.Overlap);
        Render(mixer, 50);

        mixer.StopAll();
        var output = Render(mixer, 300);

        for (var f = 0; f < 50; f++)
        {
            Assert.Equal(FadeLevel(f), Left(output, f), Tolerance); // fading, until the clip itself runs out
        }

        AssertSilent(output, fromFrame: 50);
        Assert.Equal(0, mixer.ActiveVoiceCount);
    }

    // ---- Order of commands -------------------------------------------------------------------------------------

    [Fact]
    public void A_Play_followed_by_StopAll_in_one_batch_is_silent()
    {
        var mixer = new OutputMixer(Rate);
        mixer.Play(Guid.NewGuid(), Constant(1000, 0.5f), 1f, RetriggerMode.Overlap);
        mixer.StopAll();

        var output = Render(mixer, 1000);

        AssertSilent(output); // the stop came after the play, and the play had made no sound yet
        Assert.Equal(0, mixer.ActiveVoiceCount);
    }

    [Fact]
    public void A_StopAll_followed_by_Play_in_one_batch_plays_the_new_sound_in_full()
    {
        var mixer = new OutputMixer(Rate);
        mixer.Play(Guid.NewGuid(), Constant(5000, 0.5f), 1f, RetriggerMode.Overlap);
        Render(mixer, 10);

        var clip = Ramp(500);
        mixer.StopAll();
        mixer.Play(Guid.NewGuid(), clip, 1f, RetriggerMode.Overlap);
        var output = Render(mixer, 500);

        for (var f = 0; f < 500; f++)
        {
            var fadingOld = f < Fade ? 0.5f * FadeLevel(f) : 0f;
            Assert.Equal(clip[f * 2] + fadingOld, Left(output, f), Tolerance);
        }
    }

    [Fact]
    public void Commands_apply_in_the_order_they_were_queued()
    {
        var mixer = new OutputMixer(Rate);
        var id = Guid.NewGuid();
        mixer.Play(id, Constant(5000, 0.1f), 1f, RetriggerMode.Overlap);
        Render(mixer, 10);

        // StopAll, then a new play, then a restart of that sound: the new play is dropped unheard, the restart plays.
        mixer.StopAll();
        mixer.Play(id, Constant(5000, 0.2f), 1f, RetriggerMode.Overlap);
        mixer.Play(id, Constant(5000, 0.4f), 1f, RetriggerMode.Restart);
        var output = Render(mixer, 400);

        for (var f = 0; f < 400; f++)
        {
            var fadingOld = f < Fade ? 0.1f * FadeLevel(f) : 0f;
            Assert.Equal(0.4f + fadingOld, Left(output, f), Tolerance);
        }
    }

    // ---- Buffer sizes ------------------------------------------------------------------------------------------

    [Fact]
    public void An_odd_sized_buffer_is_filled_with_whole_frames_and_a_zero_in_the_last_slot_with_no_frame_lost()
    {
        var mixer = new OutputMixer(Rate);
        var clip = Ramp(100);
        mixer.Play(Guid.NewGuid(), clip, 1f, RetriggerMode.Overlap);

        var collected = new List<float>();
        var buffer = new float[7]; // three frames and a stray sample
        for (var i = 0; i < 3; i++)
        {
            Array.Fill(buffer, 9f);
            Assert.Equal(7, mixer.Read(buffer));
            Assert.Equal(0f, buffer[6]);
            collected.AddRange(buffer[..6]);
        }

        AssertSame(clip[..18], collected.ToArray(), tolerance: 0f); // frames 0..8, consecutive
    }

    [Fact]
    public void A_one_sample_buffer_returns_one_zero_and_consumes_nothing()
    {
        var mixer = new OutputMixer(Rate);
        var clip = Ramp(10);
        mixer.Play(Guid.NewGuid(), clip, 1f, RetriggerMode.Overlap);

        var single = new float[] { 9f };
        Assert.Equal(1, mixer.Read(single));
        Assert.Equal(0f, single[0]);

        AssertSame(clip, Render(mixer, 10), tolerance: 0f); // the clip still starts at its first frame
    }

    [Fact]
    public void The_output_does_not_depend_on_how_the_reads_are_chunked()
    {
        float[] RenderScenario(int chunkFrames)
        {
            var mixer = new OutputMixer(Rate);
            var a = Guid.NewGuid();
            var b = Guid.NewGuid();
            var c = Guid.NewGuid();
            var all = new List<float>();

            // Phase 1: two sounds start.
            mixer.Play(a, Sine(3000, 440, 0.4), 0.8f, RetriggerMode.Overlap);
            mixer.Play(b, Sine(5000, 330, 0.3), 1.0f, RetriggerMode.Overlap);
            all.AddRange(RenderChunked(mixer, 960, chunkFrames));

            // Phase 2: restart sound A, start sound C.
            mixer.Play(a, Sine(4000, 550, 0.5), 0.6f, RetriggerMode.Restart);
            mixer.Play(c, Sine(800, 880, 0.2), 1.0f, RetriggerMode.Overlap);
            all.AddRange(RenderChunked(mixer, 960, chunkFrames));

            // Phase 3: stop everything.
            mixer.StopAll();
            all.AddRange(RenderChunked(mixer, 960, chunkFrames));

            return all.ToArray();
        }

        var reference = RenderScenario(960);

        foreach (var chunk in new[] { 480, 120, 64, 30, 10, 2 })
        {
            AssertSame(reference, RenderScenario(chunk));
        }

        Assert.Contains(reference, s => Math.Abs(s) > 0.1f); // the scenario really produced sound
    }

    // ---- Many voices -------------------------------------------------------------------------------------------

    [Fact]
    public void More_voices_than_the_initial_capacity_all_play()
    {
        var mixer = new OutputMixer(Rate);
        for (var i = 0; i < 100; i++)
        {
            mixer.Play(Guid.NewGuid(), Constant(1000, 0.005f), 1f, RetriggerMode.Overlap);
        }

        var output = Render(mixer, 10);

        Assert.Equal(100, mixer.ActiveVoiceCount);
        for (var f = 0; f < 10; f++)
        {
            Assert.Equal(0.5f, Left(output, f), 1e-4f);
        }

        Render(mixer, 990);
        Assert.Equal(0, mixer.ActiveVoiceCount);
    }

    [Fact]
    public void Voices_finishing_at_different_times_leave_the_rest_in_order_and_intact()
    {
        var mixer = new OutputMixer(Rate);
        // Lengths chosen so voices at the start, middle and end of the list finish first.
        var lengths = new[] { 50, 400, 100, 400, 25, 400, 75 };
        foreach (var length in lengths)
        {
            mixer.Play(Guid.NewGuid(), Constant(length, 0.01f), 1f, RetriggerMode.Overlap);
        }

        var output = Render(mixer, 400);

        for (var f = 0; f < 400; f++)
        {
            var expected = lengths.Count(l => l > f) * 0.01f;
            Assert.Equal(expected, Left(output, f), 1e-5f);
        }
    }

    // ---- Arguments ---------------------------------------------------------------------------------------------

    [Fact]
    public void A_clip_that_is_not_whole_stereo_frames_is_rejected()
    {
        var mixer = new OutputMixer(Rate);

        Assert.Throws<ArgumentException>(() => mixer.Play(Guid.NewGuid(), new float[3], 1f, RetriggerMode.Overlap));
        Assert.Equal(0, mixer.PendingCommandCount);
    }

    [Theory]
    [InlineData(-0.1f)]
    [InlineData(float.NaN)]
    [InlineData(float.PositiveInfinity)]
    [InlineData(float.NegativeInfinity)]
    public void A_gain_that_is_negative_or_not_a_finite_number_is_rejected(float gain)
    {
        var mixer = new OutputMixer(Rate);

        Assert.Throws<ArgumentOutOfRangeException>(() => mixer.Play(Guid.NewGuid(), Constant(10, 0.5f), gain, RetriggerMode.Overlap));
        Assert.Equal(0, mixer.PendingCommandCount);
    }

    // ---- Real-time behaviour -----------------------------------------------------------------------------------

    [Fact]
    public void A_steady_state_read_allocates_nothing()
    {
        const int bufferFrames = 960; // 20 ms
        const int warmUpReads = 200;
        const int windows = 6;
        const int readsPerWindow = 80; // 6 x 80 x 20 ms = 9.6 s of audio, inside the 20 s clip

        // One shared 20 s clip, longer than the 14 s that will be read, so all eight voices are still sounding at the end.
        var clip = Sine(Rate * 20, 220, 0.1);
        var mixer = new OutputMixer(Rate);
        for (var i = 0; i < 8; i++)
        {
            mixer.Play(Guid.NewGuid(), clip, 0.1f + i * 0.05f, RetriggerMode.Overlap);
        }

        var buffer = new float[bufferFrames * 2];
        for (var i = 0; i < warmUpReads; i++)
        {
            mixer.Read(buffer); // warm up: JIT, and the first read that takes the commands
        }

        Assert.Equal(8, mixer.ActiveVoiceCount);

        // Measure in several separate windows. A read that allocates does so in every window; a stray allocation from the
        // runtime itself (JIT work, say) can land in one window, and must not fail the test. See MinimumAllocated.
        var perWindow = Enumerable.Range(0, windows).Select(_ => MeasureAllocated(() =>
        {
            for (var i = 0; i < readsPerWindow; i++)
            {
                mixer.Read(buffer);
            }
        })).ToArray();

        Assert.Equal(8, mixer.ActiveVoiceCount); // the voices really were sounding for the whole measurement
        Assert.True(Signal.Rms(buffer, 2, 0) > 0.01, "The last buffer was silent, so the measurement was not of real mixing.");
        Assert.True(perWindow.Min() == 0, $"Every measurement window allocated: {string.Join(", ", perWindow)} bytes.");
    }

    [Fact]
    public void Reads_that_start_stop_fade_and_finish_voices_allocate_nothing()
    {
        // Warm every code path once on a throwaway mixer so JIT work is not counted.
        RunBusyScenario(new OutputMixer(Rate), new float[480 * 2], measure: false);

        // The same busy scenario on fresh mixers. Reads that allocate do so on every run; a stray allocation does not.
        var perRun = Enumerable.Range(0, 5)
            .Select(_ => RunBusyScenario(new OutputMixer(Rate), new float[480 * 2], measure: true))
            .ToArray();

        Assert.True(perRun.Min() == 0, $"Every run allocated: {string.Join(", ", perRun)} bytes.");
    }

    /// <summary>
    /// Bytes allocated on this thread while <paramref name="work"/> runs. The counter moves in whole allocation-context steps of
    /// several KB, so one tiny allocation anywhere reads as thousands of bytes. That makes any single reading unreliable as a
    /// test of "allocates nothing", and the minimum over several readings the right one: code that allocates on every read
    /// shows in all of them, while a one-off stray allocation shows in at most a few.
    /// </summary>
    private static long MeasureAllocated(Action work)
    {
        var before = GC.GetAllocatedBytesForCurrentThread();
        work();
        return GC.GetAllocatedBytesForCurrentThread() - before;
    }

    /// <summary>Plays, restarts, stops and lets voices finish. Only the reads are measured: the producers allocate by design.</summary>
    private static long RunBusyScenario(OutputMixer mixer, float[] buffer, bool measure)
    {
        var ids = Enumerable.Range(0, 4).Select(_ => Guid.NewGuid()).ToArray();
        var clips = ids.Select((_, i) => Sine(3000 + i * 500, 300 + i * 100, 0.1)).ToArray();
        long allocated = 0;

        for (var round = 0; round < 30; round++)
        {
            for (var i = 0; i < ids.Length; i++)
            {
                mixer.Play(ids[i], clips[i], 0.7f, round % 3 == 0 ? RetriggerMode.Restart : RetriggerMode.Overlap);
            }

            if (round % 7 == 6)
            {
                mixer.StopAll();
            }

            var before = measure ? GC.GetAllocatedBytesForCurrentThread() : 0;
            for (var i = 0; i < 5; i++)
            {
                mixer.Read(buffer);
            }

            if (measure)
            {
                allocated += GC.GetAllocatedBytesForCurrentThread() - before;
            }
        }

        return allocated;
    }

    [Fact]
    public void A_finished_voice_does_not_keep_its_clip_alive()
    {
        var mixer = new OutputMixer(Rate);
        var weak = PlayToTheEnd(mixer);

        GC.Collect();
        GC.WaitForPendingFinalizers();
        GC.Collect();

        Assert.False(weak.IsAlive, "The mixer is still holding on to a clip whose voice has finished.");
        Assert.Equal(0, mixer.ActiveVoiceCount);
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static WeakReference PlayToTheEnd(OutputMixer mixer)
    {
        var clip = Constant(100, 0.5f);
        mixer.Play(Guid.NewGuid(), clip, 1f, RetriggerMode.Overlap);
        mixer.Read(new float[400]);
        return new WeakReference(clip);
    }

    [Fact]
    public async Task Plays_queued_from_many_threads_while_the_audio_thread_reads_are_none_lost_or_doubled()
    {
        const int producers = 4;
        const int playsEach = 250;
        const int clipFrames = 300;
        const float value = 0.0005f; // 1000 overlapping voices peak at 0.5, so nothing is clamped

        var mixer = new OutputMixer(Rate);
        var clip = Constant(clipFrames, value);
        var finished = 0;

        var tasks = Enumerable.Range(0, producers).Select(_ => Task.Run(
            () =>
            {
                for (var i = 0; i < playsEach; i++)
                {
                    mixer.Play(Guid.NewGuid(), clip, 1f, RetriggerMode.Overlap);
                }

                Interlocked.Increment(ref finished);
            },
            Ct)).ToArray();

        double total = 0;
        var buffer = new float[480 * 2];
        var deadline = DateTime.UtcNow.AddSeconds(30);
        while (Volatile.Read(ref finished) < producers || mixer.PendingCommandCount > 0 || mixer.ActiveVoiceCount > 0)
        {
            Assert.True(DateTime.UtcNow < deadline, "The mixer did not finish playing the queued sounds in time.");

            mixer.Read(buffer);
            foreach (var s in buffer)
            {
                total += s;
            }
        }

        await Task.WhenAll(tasks);

        // Every play contributes clipFrames frames of `value` on each of the two channels, exactly once.
        var expected = (double)producers * playsEach * clipFrames * 2 * value;
        Assert.Equal(expected, total, expected * 1e-4);
    }
}
