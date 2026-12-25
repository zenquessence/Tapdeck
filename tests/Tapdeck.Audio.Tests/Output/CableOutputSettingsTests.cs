using Tapdeck.Audio.Output;
using Tapdeck.Audio.Tests.Engine;

namespace Tapdeck.Audio.Tests.Output;

/// <summary>Which player settings each output role gets, and that the engine tells the player factory the role.</summary>
public class CableOutputSettingsTests
{
    [Fact]
    public void The_cable_role_asks_for_NAudios_stock_buffer_and_no_MMCSS_task()
    {
        var settings = WasapiPlayerSettings.For(OutputRole.Cable);

        Assert.Null(settings.LatencyMilliseconds);
        Assert.Null(settings.MmcssTaskName);
    }

    [Fact]
    public void The_monitor_role_keeps_the_30_ms_buffer_and_the_Pro_Audio_MMCSS_task()
    {
        var settings = WasapiPlayerSettings.For(OutputRole.Monitor);

        Assert.Equal(30, settings.LatencyMilliseconds);
        Assert.Equal("Pro Audio", settings.MmcssTaskName);
    }

    [Fact]
    public async Task The_engine_passes_the_cable_role_for_the_cable_device_and_the_monitor_role_for_the_monitor_device()
    {
        using var h = new EngineHarness();
        h.Catalog.Add("A", "Speakers");
        h.Catalog.Add("C", "CABLE Input");

        await h.ConfigureMonitor("A");
        await h.ConfigureCable("C");

        Assert.Equal(OutputRole.Monitor, h.Players.RunningOn("A").Role);
        Assert.Equal(OutputRole.Cable, h.Players.RunningOn("C").Role);
    }
}
