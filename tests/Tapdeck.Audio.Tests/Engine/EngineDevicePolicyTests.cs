namespace Tapdeck.Audio.Tests.Engine;

/// <summary>Which device each output ends up on, and what its status says, for every combination of choices.</summary>
public class EngineDevicePolicyTests
{
    // Device ids used throughout: A and B are ordinary outputs, C is the cable, D is the system default in some tests.
    private static EngineHarness Create(string defaultId = "A")
    {
        var h = new EngineHarness();
        h.Catalog.Add("A", "Speakers");
        h.Catalog.Add("B", "Headphones");
        h.Catalog.Add("C", "CABLE Input");
        h.Catalog.DefaultId = defaultId;
        return h;
    }

    // ---- Monitor -----------------------------------------------------------------------------------------------

    [Fact]
    public async Task The_monitor_with_no_choice_runs_on_the_system_default_device_with_no_warning()
    {
        using var h = Create(defaultId: "B");

        var status = await h.ConfigureMonitor(null);

        Assert.Equal(new OutputStatus(OutputRole.Monitor, OutputState.Running, "B", "Headphones"), status);
        Assert.Equal(["B"], h.Players.Running.Select(p => p.DeviceId));
    }

    [Fact]
    public async Task The_monitor_runs_on_the_chosen_device_when_it_is_there()
    {
        using var h = Create(defaultId: "A");

        var status = await h.ConfigureMonitor("B");

        Assert.Equal(OutputState.Running, status.State);
        Assert.Equal("B", status.DeviceId);
        Assert.Equal(OutputIssue.None, status.Issue);
        Assert.Equal(["B"], h.Players.Running.Select(p => p.DeviceId));
    }

    [Fact]
    public async Task A_missing_monitor_device_falls_back_to_the_default_and_says_so()
    {
        using var h = Create(defaultId: "A");

        var status = await h.ConfigureMonitor("gone");

        Assert.Equal(OutputState.Running, status.State);
        Assert.Equal("A", status.DeviceId);
        Assert.Equal("Speakers", status.DeviceName);
        Assert.Equal(OutputIssue.DeviceMissingFellBackToDefault, status.Issue);
        Assert.Equal(["A"], h.Players.Running.Select(p => p.DeviceId));
    }

    [Fact]
    public async Task A_missing_monitor_device_with_no_default_is_inactive_with_no_devices()
    {
        using var h = new EngineHarness(); // no devices at all

        var status = await h.ConfigureMonitor("gone");

        Assert.Equal(new OutputStatus(OutputRole.Monitor, OutputState.Inactive, null, null, OutputIssue.NoDevices), status);
        Assert.Empty(h.Players.Created);
    }

    [Fact]
    public async Task No_choice_and_no_devices_at_all_is_inactive_with_no_devices()
    {
        using var h = new EngineHarness();

        var status = await h.ConfigureMonitor(null);

        Assert.Equal(OutputState.Inactive, status.State);
        Assert.Equal(OutputIssue.NoDevices, status.Issue);
    }

    [Fact]
    public async Task Device_ids_are_compared_ignoring_case()
    {
        using var h = new EngineHarness();
        h.Catalog.Add("{0.0.0.0}.{ABC}", "Speakers");
        h.Catalog.DefaultId = "{0.0.0.0}.{ABC}";

        var status = await h.ConfigureMonitor("{0.0.0.0}.{abc}");

        Assert.Equal(OutputIssue.None, status.Issue); // found, not treated as missing
    }

    [Fact]
    public async Task Changing_the_monitor_replaces_its_player_and_leaves_no_old_one_running()
    {
        using var h = Create();
        await h.ConfigureMonitor("A");

        await h.ConfigureMonitor("B");

        Assert.Equal(["B"], h.Players.Running.Select(p => p.DeviceId));
        Assert.True(h.Players.For("A").Single().Disposed);
    }

    [Fact]
    public async Task Choosing_the_device_the_monitor_already_runs_on_does_nothing()
    {
        using var h = Create();
        await h.ConfigureMonitor("A");

        var status = await h.ConfigureMonitor("A");

        Assert.Equal(OutputState.Running, status.State);
        Assert.Single(h.Players.Created); // no second player
    }

    // ---- Cable -------------------------------------------------------------------------------------------------

    [Fact]
    public async Task The_cable_with_no_choice_is_inactive_with_no_warning()
    {
        using var h = Create();

        var status = await h.ConfigureCable(null);

        Assert.Equal(new OutputStatus(OutputRole.Cable, OutputState.Inactive, null, null), status);
        Assert.Empty(h.Players.Created);
    }

    [Fact]
    public async Task The_cable_runs_on_the_chosen_device()
    {
        using var h = Create();

        var status = await h.ConfigureCable("C");

        Assert.Equal(new OutputStatus(OutputRole.Cable, OutputState.Running, "C", "CABLE Input"), status);
        Assert.Equal(["C"], h.Players.Running.Select(p => p.DeviceId));
    }

    [Fact]
    public async Task A_missing_cable_device_stays_silent_and_says_so_and_does_not_fall_back_to_anything()
    {
        using var h = Create();

        var status = await h.ConfigureCable("gone");

        Assert.Equal(OutputState.Inactive, status.State);
        Assert.Equal(OutputIssue.DeviceMissing, status.Issue);
        Assert.Equal("gone", status.DeviceId);
        Assert.Empty(h.Players.Created);
    }

    [Fact]
    public async Task Choosing_none_for_a_running_cable_stops_it()
    {
        using var h = Create();
        await h.ConfigureCable("C");

        var status = await h.ConfigureCable(null);

        Assert.Equal(OutputState.Inactive, status.State);
        Assert.Equal(OutputIssue.None, status.Issue);
        Assert.Empty(h.Players.Running);
        Assert.True(h.Players.For("C").Single().Disposed);
    }

    [Fact]
    public async Task A_cable_whose_device_comes_back_starts_when_it_is_configured_again()
    {
        using var h = Create();
        await h.ConfigureCable("D"); // not there yet
        Assert.Equal(OutputIssue.DeviceMissing, h.Cable.Issue);

        h.Catalog.Add("D", "USB cable");
        var status = await h.ConfigureCable("D");

        Assert.Equal(OutputState.Running, status.State);
        Assert.Equal(OutputIssue.None, status.Issue);
    }

    // ---- Same device -------------------------------------------------------------------------------------------

    [Fact]
    public async Task The_cable_stays_off_when_the_monitor_is_on_the_system_default_and_the_cable_is_that_device()
    {
        using var h = Create(defaultId: "C");
        await h.ConfigureMonitor(null); // "System default" resolves to C

        var status = await h.ConfigureCable("C");

        Assert.Equal(new OutputStatus(OutputRole.Cable, OutputState.Inactive, "C", "CABLE Input", OutputIssue.SameDeviceAsMonitor), status);
        Assert.Equal(["C"], h.Players.Created.Select(p => p.DeviceId)); // only the monitor's player was ever made
    }

    [Fact]
    public async Task The_cable_stays_off_when_both_name_the_same_device()
    {
        using var h = Create();
        await h.ConfigureMonitor("B");

        var status = await h.ConfigureCable("B");

        Assert.Equal(OutputState.Inactive, status.State);
        Assert.Equal(OutputIssue.SameDeviceAsMonitor, status.Issue);
        Assert.Equal(["B"], h.Players.Running.Select(p => p.DeviceId));
    }

    [Fact]
    public async Task The_cable_stays_off_when_the_monitor_falls_back_to_the_cables_device()
    {
        using var h = Create(defaultId: "C");
        await h.ConfigureMonitor("gone"); // missing, so falls back to the default, which is C
        Assert.Equal("C", h.Monitor.DeviceId);

        var status = await h.ConfigureCable("C");

        Assert.Equal(OutputIssue.SameDeviceAsMonitor, status.Issue);
        Assert.Equal(OutputState.Inactive, status.State);
        Assert.Equal(OutputIssue.DeviceMissingFellBackToDefault, h.Monitor.Issue); // the monitor's own warning is unaffected
    }

    [Fact]
    public async Task The_cable_stays_off_if_the_cable_is_chosen_first_and_the_monitor_then_lands_on_it()
    {
        using var h = Create(defaultId: "C");
        await h.ConfigureCable("C"); // monitor not configured yet, so nothing clashes
        Assert.Equal(OutputState.Running, h.Cable.State);

        await h.ConfigureMonitor(null); // now "System default" is C

        Assert.Equal(OutputIssue.SameDeviceAsMonitor, h.Cable.Issue);
        Assert.Equal(OutputState.Inactive, h.Cable.State);
        Assert.Equal(["C"], h.Players.Running.Select(p => p.DeviceId)); // only the monitor
    }

    [Fact]
    public async Task Moving_the_monitor_away_starts_the_cable_by_itself_and_clears_the_warning()
    {
        using var h = Create();
        await h.ConfigureMonitor("A");
        await h.ConfigureCable("A");
        Assert.Equal(OutputIssue.SameDeviceAsMonitor, h.Cable.Issue);

        await h.ConfigureMonitor("B");

        Assert.Equal(new OutputStatus(OutputRole.Cable, OutputState.Running, "A", "Speakers"), h.Cable);
        Assert.Equal(new[] { "A", "B" }, h.Players.Running.Select(p => p.DeviceId).Order());
    }

    [Fact]
    public async Task Changing_the_cable_to_another_device_starts_it_and_clears_the_warning()
    {
        using var h = Create();
        await h.ConfigureMonitor("A");
        await h.ConfigureCable("A");
        Assert.Equal(OutputIssue.SameDeviceAsMonitor, h.Cable.Issue);

        var status = await h.ConfigureCable("C");

        Assert.Equal(new OutputStatus(OutputRole.Cable, OutputState.Running, "C", "CABLE Input"), status);
    }

    [Fact]
    public async Task Moving_the_monitor_onto_a_running_cables_device_stops_the_cable_before_the_monitor_starts()
    {
        using var h = Create();
        await h.ConfigureMonitor("A");
        await h.ConfigureCable("C");

        await h.ConfigureMonitor("C");

        var log = h.Players.Log.ToList();
        var cableStopped = log.IndexOf("dispose:C");
        var monitorStarted = log.LastIndexOf("start:C");
        Assert.True(cableStopped >= 0 && monitorStarted > cableStopped, $"Expected the cable to stop first. Log: {string.Join(", ", log)}");

        Assert.Equal(OutputIssue.SameDeviceAsMonitor, h.Cable.Issue);
        Assert.Equal(OutputState.Running, h.Monitor.State);
        Assert.Single(h.Players.Running, p => p.DeviceId == "C"); // never two players on one device
    }

    [Fact]
    public async Task Moving_the_monitor_does_not_restart_a_cable_that_is_unaffected()
    {
        using var h = Create();
        await h.ConfigureCable("C");
        var cablePlayer = h.Players.RunningOn("C");

        await h.ConfigureMonitor("A");
        await h.ConfigureMonitor("B");

        Assert.Same(cablePlayer, h.Players.RunningOn("C"));
        Assert.False(cablePlayer.Disposed);
        Assert.Single(h.Players.For("C"));
    }

    [Fact]
    public async Task Moving_the_cable_does_not_restart_the_monitor()
    {
        using var h = Create();
        await h.ConfigureMonitor("A");
        var monitorPlayer = h.Players.RunningOn("A");

        await h.ConfigureCable("B");
        await h.ConfigureCable("C");

        Assert.Same(monitorPlayer, h.Players.RunningOn("A"));
        Assert.Single(h.Players.For("A"));
    }

    // ---- Listing and status events -----------------------------------------------------------------------------

    [Fact]
    public void The_device_list_comes_from_the_catalog()
    {
        using var h = Create();

        Assert.Equal(["CABLE Input", "Headphones", "Speakers"], h.Engine.GetRenderDevices().Select(d => d.Name));
    }

    [Fact]
    public async Task A_start_announces_Starting_then_Running()
    {
        using var h = Create();

        await h.ConfigureMonitor("A");

        Assert.Equal(
            [
                new OutputStatus(OutputRole.Monitor, OutputState.Starting, "A", "Speakers"),
                new OutputStatus(OutputRole.Monitor, OutputState.Running, "A", "Speakers"),
            ],
            h.Events);
    }

    [Fact]
    public async Task Configuring_to_the_same_state_announces_nothing_new()
    {
        using var h = Create();
        await h.ConfigureMonitor("A");
        var countBefore = h.Events.Count;

        await h.ConfigureMonitor("A");
        await h.ConfigureCable(null);

        Assert.Equal(countBefore, h.Events.Count);
    }

    [Fact]
    public async Task The_status_getter_matches_the_last_announcement()
    {
        using var h = Create();

        await h.ConfigureMonitor("B");
        await h.ConfigureCable("C");

        Assert.Equal(h.Events.Last(e => e.Role == OutputRole.Monitor), h.Monitor);
        Assert.Equal(h.Events.Last(e => e.Role == OutputRole.Cable), h.Cable);
    }

    [Fact]
    public async Task A_cancelled_configure_throws_and_changes_nothing()
    {
        using var h = Create();
        using var cts = new CancellationTokenSource();
        await cts.CancelAsync();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(
            () => h.Engine.ConfigureOutputAsync(OutputRole.Monitor, "A", cts.Token));

        Assert.Equal(OutputState.Inactive, h.Monitor.State);
        Assert.Empty(h.Players.Created);
    }
}
