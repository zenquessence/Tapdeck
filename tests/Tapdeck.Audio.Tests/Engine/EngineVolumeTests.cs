namespace Tapdeck.Audio.Tests.Engine;

/// <summary>The monitor and cable levels: each scales only its own output, and each outlives device changes.</summary>
public class EngineVolumeTests
{
    private const float Tolerance = 1e-6f;

    private static async Task<EngineHarness> CreateRunning()
    {
        var h = new EngineHarness();
        h.Catalog.Add("A", "Speakers");
        h.Catalog.Add("B", "Headphones");
        h.Catalog.Add("C", "CABLE Input");
        h.Catalog.DefaultId = "A";
        await h.ConfigureMonitor("A");
        await h.ConfigureCable("C");
        return h;
    }

    private static void AssertScaled(float[] actual, ReadOnlySpan<float> clip, float scale)
    {
        for (var i = 0; i < actual.Length; i++)
        {
            Assert.Equal(clip[i] * scale, actual[i], Tolerance);
        }
    }

    [Fact]
    public async Task The_monitor_level_leaves_the_cable_alone()
    {
        using var h = await CreateRunning();
        var clip = await h.LoadSine(Guid.NewGuid());
        var monitor = h.Players.RunningOn("A");
        var cable = h.Players.RunningOn("C");

        h.Engine.SetOutputVolume(OutputRole.Monitor, 0.25f);
        monitor.Pull(10);
        cable.Pull(10);
        h.Engine.Play(clip.Id, 1f, RetriggerMode.Overlap);

        AssertScaled(monitor.Pull(500), clip.GetBuffer(48000).Span, 0.25f);
        AssertScaled(cable.Pull(500), clip.GetBuffer(48000).Span, 1f);
    }

    [Fact]
    public async Task The_cable_level_leaves_the_monitor_alone()
    {
        using var h = await CreateRunning();
        var clip = await h.LoadSine(Guid.NewGuid());
        var monitor = h.Players.RunningOn("A");
        var cable = h.Players.RunningOn("C");

        h.Engine.SetOutputVolume(OutputRole.Cable, 0.5f);
        monitor.Pull(10);
        cable.Pull(10);
        h.Engine.Play(clip.Id, 1f, RetriggerMode.Overlap);

        AssertScaled(monitor.Pull(500), clip.GetBuffer(48000).Span, 1f);
        AssertScaled(cable.Pull(500), clip.GetBuffer(48000).Span, 0.5f);
    }

    [Fact]
    public async Task The_per_sound_volume_still_applies_on_top_of_the_output_level()
    {
        using var h = await CreateRunning();
        var clip = await h.LoadSine(Guid.NewGuid());
        var monitor = h.Players.RunningOn("A");

        h.Engine.SetOutputVolume(OutputRole.Monitor, 0.5f);
        monitor.Pull(10);
        h.Engine.Play(clip.Id, 0.5f, RetriggerMode.Overlap);

        AssertScaled(monitor.Pull(500), clip.GetBuffer(48000).Span, 0.25f);
    }

    [Fact]
    public async Task A_level_set_before_the_output_exists_applies_when_it_starts()
    {
        using var h = new EngineHarness();
        h.Catalog.Add("A", "Speakers");
        h.Catalog.Add("C", "CABLE Input");
        h.Catalog.DefaultId = "A";
        var clip = await h.LoadSine(Guid.NewGuid());

        h.Engine.SetOutputVolume(OutputRole.Monitor, 0.5f);
        h.Engine.SetOutputVolume(OutputRole.Cable, 0.25f);
        await h.ConfigureMonitor("A");
        await h.ConfigureCable("C");
        h.Engine.Play(clip.Id, 1f, RetriggerMode.Overlap);

        AssertScaled(h.Players.RunningOn("A").Pull(500), clip.GetBuffer(48000).Span, 0.5f);
        AssertScaled(h.Players.RunningOn("C").Pull(500), clip.GetBuffer(48000).Span, 0.25f);
    }

    [Fact]
    public async Task The_level_stays_when_the_output_moves_to_another_device()
    {
        using var h = await CreateRunning();
        var clip = await h.LoadSine(Guid.NewGuid());
        h.Engine.SetOutputVolume(OutputRole.Monitor, 0.5f);

        await h.ConfigureMonitor("B");
        h.Engine.Play(clip.Id, 1f, RetriggerMode.Overlap);

        AssertScaled(h.Players.RunningOn("B").Pull(500), clip.GetBuffer(48000).Span, 0.5f);
    }

    [Fact]
    public async Task A_level_outside_0_to_1_is_kept_within_it()
    {
        using var h = await CreateRunning();
        var clip = await h.LoadSine(Guid.NewGuid());
        var monitor = h.Players.RunningOn("A");
        var cable = h.Players.RunningOn("C");

        h.Engine.SetOutputVolume(OutputRole.Monitor, 3f);
        h.Engine.SetOutputVolume(OutputRole.Cable, -1f);
        monitor.Pull(10);
        cable.Pull(10);
        h.Engine.Play(clip.Id, 1f, RetriggerMode.Overlap);

        AssertScaled(monitor.Pull(500), clip.GetBuffer(48000).Span, 1f);
        AssertScaled(cable.Pull(500), clip.GetBuffer(48000).Span, 0f);
    }
}
