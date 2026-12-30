namespace Tapdeck.Audio.Tests.Engine;

/// <summary>Starting and stopping loops on both outputs together.</summary>
public class EngineLoopTests
{
    private static async Task<EngineHarness> CreateRunning(bool cable = true)
    {
        var h = new EngineHarness();
        h.Catalog.Add("A", "Speakers", 48000);
        h.Catalog.Add("C", "CABLE Input", 44100);
        h.Catalog.DefaultId = "A";
        await h.ConfigureMonitor("A");
        if (cable)
        {
            await h.ConfigureCable("C");
        }

        return h;
    }

    private static bool IsSilent(float[] samples) => samples.All(s => s == 0f);

    [Fact]
    public async Task A_loop_outlasts_its_clip_and_the_next_trigger_stops_it_on_both_outputs()
    {
        using var h = await CreateRunning();
        var clip = await h.LoadSine(Guid.NewGuid(), seconds: 0.05);
        var monitor = h.Players.RunningOn("A");
        var cable = h.Players.RunningOn("C");

        h.Engine.Play(clip.Id, 1f, RetriggerMode.Loop);
        monitor.Pull(20000);
        cable.Pull(20000);
        Assert.True(h.Engine.IsLooping(clip.Id));
        Assert.False(IsSilent(monitor.Pull(1000)));
        Assert.False(IsSilent(cable.Pull(1000)));

        h.Engine.Play(clip.Id, 1f, RetriggerMode.Loop);
        monitor.Pull(1000);
        cable.Pull(1000);

        Assert.False(h.Engine.IsLooping(clip.Id));
        Assert.True(IsSilent(monitor.Pull(1000)));
        Assert.True(IsSilent(cable.Pull(1000)));
    }

    [Fact]
    public async Task A_cable_connected_during_a_loop_does_not_start_looping_when_the_loop_is_stopped()
    {
        using var h = await CreateRunning(cable: false);
        var clip = await h.LoadSine(Guid.NewGuid(), seconds: 0.05);
        h.Engine.Play(clip.Id, 1f, RetriggerMode.Loop);
        await h.ConfigureCable("C");

        h.Engine.Play(clip.Id, 1f, RetriggerMode.Loop);
        h.Players.RunningOn("A").Pull(1000);

        Assert.False(h.Engine.IsLooping(clip.Id));
        Assert.True(IsSilent(h.Players.RunningOn("C").Pull(1000)));
        Assert.True(IsSilent(h.Players.RunningOn("A").Pull(1000)));
    }

    [Fact]
    public async Task Changing_the_mode_during_a_loop_ends_the_loop_on_the_next_trigger()
    {
        using var h = await CreateRunning(cable: false);
        var clip = await h.LoadSine(Guid.NewGuid(), seconds: 0.05);
        var monitor = h.Players.RunningOn("A");
        h.Engine.Play(clip.Id, 1f, RetriggerMode.Loop);
        monitor.Pull(1000);

        h.Engine.Play(clip.Id, 1f, RetriggerMode.Overlap);

        Assert.False(h.Engine.IsLooping(clip.Id));
        Assert.False(IsSilent(monitor.Pull(1000))); // the new play
        monitor.Pull(10000);
        Assert.True(IsSilent(monitor.Pull(1000)));
    }

    [Fact]
    public async Task Removing_a_sound_or_stopping_everything_ends_its_loop()
    {
        using var h = await CreateRunning();
        var removed = await h.LoadSine(Guid.NewGuid());
        var stopped = await h.LoadSine(Guid.NewGuid());
        h.Engine.Play(removed.Id, 1f, RetriggerMode.Loop);
        h.Engine.Play(stopped.Id, 1f, RetriggerMode.Loop);

        h.Engine.RemoveClip(removed.Id);
        Assert.False(h.Engine.IsLooping(removed.Id));
        Assert.True(h.Engine.IsLooping(stopped.Id));

        h.Engine.StopAll();
        Assert.False(h.Engine.IsLooping(stopped.Id));
    }
}
