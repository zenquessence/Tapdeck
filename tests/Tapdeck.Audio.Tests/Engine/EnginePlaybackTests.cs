namespace Tapdeck.Audio.Tests.Engine;

/// <summary>Sounds reaching both outputs, at each output's own sample rate.</summary>
public class EnginePlaybackTests
{
    /// <summary>The monitor (A) runs at 44.1 kHz and the cable (C) at 48 kHz, so the two need different buffers.</summary>
    private static async Task<EngineHarness> CreateRunning(int monitorRate = 44100, int cableRate = 48000)
    {
        var h = new EngineHarness();
        h.Catalog.Add("A", "Speakers", monitorRate);
        h.Catalog.Add("C", "CABLE Input", cableRate);
        h.Catalog.DefaultId = "A";
        await h.ConfigureMonitor("A");
        await h.ConfigureCable("C");
        return h;
    }

    private static void AssertStartsWith(float[] actual, ReadOnlySpan<float> expectedClip, float gain)
    {
        for (var i = 0; i < actual.Length; i++)
        {
            Assert.Equal(expectedClip[i] * gain, actual[i], 0f);
        }
    }

    [Fact]
    public async Task Each_output_plays_the_sound_from_the_buffer_made_for_its_own_sample_rate()
    {
        using var h = await CreateRunning(monitorRate: 44100, cableRate: 48000);
        var clip = await h.LoadSine(Guid.NewGuid());
        var monitor = h.Players.RunningOn("A");
        var cable = h.Players.RunningOn("C");

        h.Engine.Play(clip.Id, 0.5f, RetriggerMode.Overlap);

        Assert.Equal(44100, monitor.SampleRate);
        Assert.Equal(48000, cable.SampleRate);
        AssertStartsWith(monitor.Pull(1000), clip.GetBuffer(44100).Span, 0.5f);
        AssertStartsWith(cable.Pull(1000), clip.GetBuffer(48000).Span, 0.5f);
    }

    [Fact]
    public async Task The_buffers_differ_because_the_rates_differ()
    {
        using var h = await CreateRunning(monitorRate: 44100, cableRate: 48000);
        var clip = await h.LoadSine(Guid.NewGuid(), seconds: 1.0);

        Assert.NotEqual(clip.GetBuffer(44100).Length, clip.GetBuffer(48000).Length);
        Assert.InRange(clip.GetBuffer(44100).Length / 2, 44100 - 16, 44100 + 16);
        Assert.InRange(clip.GetBuffer(48000).Length / 2, 48000 - 16, 48000 + 16);
    }

    [Fact]
    public async Task Both_outputs_play_at_the_same_pitch_whatever_their_rates()
    {
        using var h = await CreateRunning(monitorRate: 44100, cableRate: 96000);
        var clip = await h.LoadSine(Guid.NewGuid(), seconds: 1.0);

        h.Engine.Play(clip.Id, 1f, RetriggerMode.Overlap);
        var monitor = h.Players.RunningOn("A").Pull(44100);
        var cable = h.Players.RunningOn("C").Pull(96000);

        Assert.InRange(Signal.Frequency(Signal.Middle(monitor, 2), 2, 44100), 440 * 0.99, 440 * 1.01);
        Assert.InRange(Signal.Frequency(Signal.Middle(cable, 2), 2, 96000), 440 * 0.99, 440 * 1.01);
    }

    [Fact]
    public async Task Playing_an_unloaded_sound_does_nothing()
    {
        using var h = await CreateRunning();

        h.Engine.Play(Guid.NewGuid(), 1f, RetriggerMode.Overlap);

        Assert.Equal(0, h.Players.RunningOn("A").PendingCommands);
        Assert.Equal(0, h.Players.RunningOn("C").PendingCommands);
    }

    [Fact]
    public async Task Playing_with_no_output_running_does_nothing_and_does_not_throw()
    {
        using var h = new EngineHarness();
        var clip = await h.LoadSine(Guid.NewGuid());

        h.Engine.Play(clip.Id, 1f, RetriggerMode.Overlap);
        h.Engine.StopAll();
    }

    [Theory]
    [InlineData(2f, 1f)]
    [InlineData(0.25f, 0.25f)]
    [InlineData(-1f, 0f)]
    [InlineData(float.NaN, 0f)]
    [InlineData(float.PositiveInfinity, 1f)]
    public async Task The_volume_is_limited_to_zero_through_one(float requested, float expectedGain)
    {
        using var h = await CreateRunning(monitorRate: 48000, cableRate: 48000);
        var clip = await h.LoadSine(Guid.NewGuid(), amplitude: 0.5);

        h.Engine.Play(clip.Id, requested, RetriggerMode.Overlap);

        AssertStartsWith(h.Players.RunningOn("A").Pull(500), clip.GetBuffer(48000).Span, expectedGain);
    }

    [Fact]
    public async Task A_removed_clip_is_no_longer_played_but_one_already_sounding_finishes()
    {
        using var h = await CreateRunning(monitorRate: 48000, cableRate: 48000);
        var id = Guid.NewGuid();
        var clip = await h.LoadSine(id, seconds: 0.5);
        var monitor = h.Players.RunningOn("A");

        h.Engine.Play(id, 1f, RetriggerMode.Overlap);
        monitor.Pull(100); // the play is now under way
        h.Engine.RemoveClip(id);
        h.Engine.Play(id, 1f, RetriggerMode.Overlap); // ignored

        var rest = monitor.Pull(clip.FrameCount);

        Assert.Equal(0, monitor.PendingCommands);
        Assert.Contains(rest, s => s != 0f); // the first play kept going after the clip was removed
    }

    // ---- Overlap, restart and stop through the engine ----------------------------------------------------------

    [Fact]
    public async Task Restart_fades_the_earlier_play_out_on_both_outputs()
    {
        using var h = await CreateRunning(monitorRate: 48000, cableRate: 48000);
        var id = Guid.NewGuid();
        var clip = await h.LoadSine(id, seconds: 1.0);
        var monitor = h.Players.RunningOn("A");
        var cable = h.Players.RunningOn("C");

        h.Engine.Play(id, 1f, RetriggerMode.Overlap);
        monitor.Pull(2000);
        cable.Pull(2000);
        h.Engine.Play(id, 1f, RetriggerMode.Restart);
        monitor.Pull(1);
        cable.Pull(1);

        Assert.Equal(2, monitor.ActiveVoices); // the old play is fading, the new one is playing
        Assert.Equal(2, cable.ActiveVoices);

        monitor.Pull(300);
        cable.Pull(300);

        Assert.Equal(1, monitor.ActiveVoices); // 5 ms later the old play is gone
        Assert.Equal(1, cable.ActiveVoices);
    }

    [Fact]
    public async Task Overlap_stacks_plays_on_both_outputs()
    {
        using var h = await CreateRunning(monitorRate: 48000, cableRate: 48000);
        var id = Guid.NewGuid();
        await h.LoadSine(id, seconds: 1.0);

        h.Engine.Play(id, 1f, RetriggerMode.Overlap);
        h.Engine.Play(id, 1f, RetriggerMode.Overlap);
        h.Players.RunningOn("A").Pull(1000);
        h.Players.RunningOn("C").Pull(1000);

        Assert.Equal(2, h.Players.RunningOn("A").ActiveVoices);
        Assert.Equal(2, h.Players.RunningOn("C").ActiveVoices);
    }

    [Fact]
    public async Task StopAll_fades_every_sound_to_silence_on_both_outputs_in_five_milliseconds()
    {
        using var h = await CreateRunning(monitorRate: 48000, cableRate: 48000);
        var clip = await h.LoadSine(Guid.NewGuid(), seconds: 1.0, amplitude: 0.8);
        var monitor = h.Players.RunningOn("A");
        var cable = h.Players.RunningOn("C");
        h.Engine.Play(clip.Id, 1f, RetriggerMode.Overlap);
        monitor.Pull(1000);
        cable.Pull(1000);

        h.Engine.StopAll();
        var monitorTail = monitor.Pull(1000);
        var cableTail = cable.Pull(1000);

        foreach (var tail in new[] { monitorTail, cableTail })
        {
            Assert.Contains(tail[..480], s => s != 0f);                  // the first 240 frames still sound, fading
            Assert.All(tail[480..], s => Assert.Equal(0f, s));            // then silence
        }

        Assert.Equal(0, monitor.ActiveVoices);
        Assert.Equal(0, cable.ActiveVoices);
    }

    [Fact]
    public async Task The_fade_is_five_milliseconds_at_each_outputs_own_rate()
    {
        using var h = await CreateRunning(monitorRate: 44100, cableRate: 96000);
        var clip = await h.LoadSine(Guid.NewGuid(), seconds: 1.0, amplitude: 0.8);
        h.Engine.Play(clip.Id, 1f, RetriggerMode.Overlap);
        var monitor = h.Players.RunningOn("A");
        var cable = h.Players.RunningOn("C");
        monitor.Pull(2000);
        cable.Pull(2000);

        h.Engine.StopAll();
        monitor.Pull(219); // 220 frames at 44.1 kHz
        cable.Pull(479);   // 480 frames at 96 kHz
        Assert.Equal(1, monitor.ActiveVoices);
        Assert.Equal(1, cable.ActiveVoices);
        monitor.Pull(1);
        cable.Pull(1);

        Assert.Equal(0, monitor.ActiveVoices);
        Assert.Equal(0, cable.ActiveVoices);
    }

    // ---- Preparing buffers for the output rates ----------------------------------------------------------------

    [Fact]
    public async Task A_clip_loaded_before_an_output_starts_has_that_outputs_rate_ready_by_the_time_it_is_running()
    {
        using var h = new EngineHarness();
        h.Catalog.Add("A", "Speakers", 44100);
        h.Catalog.DefaultId = "A";
        var clip = await h.LoadSine(Guid.NewGuid());
        Assert.DoesNotContain(44100, clip.CachedSampleRates);

        await h.ConfigureMonitor("A");

        Assert.Contains(44100, clip.CachedSampleRates);
        Assert.Equal(1, clip.ResampleRuns);
    }

    [Fact]
    public async Task A_clip_loaded_after_the_outputs_are_running_has_each_rate_ready_when_the_load_completes()
    {
        using var h = await CreateRunning(monitorRate: 44100, cableRate: 96000);

        var clip = await h.LoadSine(Guid.NewGuid());

        Assert.Equal([44100, 48000, 96000], clip.CachedSampleRates);
        Assert.Equal(2, clip.ResampleRuns);
    }

    [Fact]
    public async Task Two_outputs_at_the_same_rate_share_one_prepared_buffer()
    {
        using var h = await CreateRunning(monitorRate: 44100, cableRate: 44100);

        var clip = await h.LoadSine(Guid.NewGuid());

        Assert.Equal(1, clip.ResampleRuns);
    }

    [Fact]
    public async Task A_device_with_the_canonical_rate_needs_no_resampling_at_all()
    {
        using var h = await CreateRunning(monitorRate: 48000, cableRate: 48000);

        var clip = await h.LoadSine(Guid.NewGuid());

        Assert.Equal(0, clip.ResampleRuns);
    }

    [Fact]
    public async Task A_failed_load_is_returned_as_a_result_and_the_engine_keeps_working()
    {
        using var h = await CreateRunning();

        var result = await h.Engine.LoadClipAsync(Guid.NewGuid(), @"C:\no\such\file.wav", EngineHarness.Ct);

        Assert.False(result.Succeeded);
        Assert.Equal(Tapdeck.Audio.Clips.ClipLoadFailure.FileNotFound, result.Failure);
        Assert.Equal(OutputState.Running, h.Monitor.State);
    }
}
