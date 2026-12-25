using Tapdeck.Audio.Output;

namespace Tapdeck.Audio.Tests.Engine;

/// <summary>What happens when a device fails to open, disappears while running, or comes back.</summary>
public class EngineFaultTests
{
    private static EngineHarness Create()
    {
        var h = new EngineHarness();
        h.Catalog.Add("A", "Speakers");
        h.Catalog.Add("B", "Headphones");
        h.Catalog.Add("C", "CABLE Input");
        h.Catalog.DefaultId = "A";
        return h;
    }

    private static async Task<EngineHarness> CreateRunning()
    {
        var h = Create();
        await h.ConfigureMonitor("A");
        await h.ConfigureCable("C");
        return h;
    }

    // ---- A device disappears while running ---------------------------------------------------------------------

    [Fact]
    public async Task When_the_monitors_device_is_removed_only_the_monitor_stops_and_the_cable_keeps_playing()
    {
        using var h = await CreateRunning();
        var clip = await h.LoadSine(Guid.NewGuid());
        var monitor = h.Players.RunningOn("A");
        var cable = h.Players.RunningOn("C");
        h.Catalog.Remove("A");

        monitor.RaiseStopped(EngineHarness.Removed());

        Assert.Equal(OutputState.Faulted, h.Monitor.State);
        Assert.Equal(OutputIssue.DeviceRemoved, h.Monitor.Issue);
        Assert.Equal("A", h.Monitor.DeviceId);
        Assert.Equal("Speakers", h.Monitor.DeviceName);
        Assert.Contains("removed", h.Monitor.Detail, StringComparison.Ordinal);

        Assert.Equal(new OutputStatus(OutputRole.Cable, OutputState.Running, "C", "CABLE Input"), h.Cable);

        h.Engine.Play(clip.Id, 1f, RetriggerMode.Overlap);
        Assert.Equal(0, monitor.PendingCommands); // nothing is queued to the dead output
        Assert.Equal(1, cable.PendingCommands);   // the cable still gets the sound
        Assert.Contains(cable.Pull(2000), s => s != 0f);
    }

    [Fact]
    public async Task When_the_cables_device_is_removed_only_the_cable_stops_and_the_monitor_keeps_playing()
    {
        using var h = await CreateRunning();
        var clip = await h.LoadSine(Guid.NewGuid());
        var monitor = h.Players.RunningOn("A");
        var cable = h.Players.RunningOn("C");
        h.Catalog.Remove("C");

        cable.RaiseStopped(EngineHarness.Removed());

        Assert.Equal(OutputState.Faulted, h.Cable.State);
        Assert.Equal(OutputIssue.DeviceRemoved, h.Cable.Issue);
        Assert.Equal(OutputState.Running, h.Monitor.State);

        h.Engine.Play(clip.Id, 1f, RetriggerMode.Overlap);
        Assert.Equal(0, cable.PendingCommands);
        Assert.Equal(1, monitor.PendingCommands);
    }

    [Fact]
    public async Task The_failed_outputs_player_is_cleaned_up_in_the_background()
    {
        using var h = await CreateRunning();
        var monitor = h.Players.RunningOn("A");

        monitor.RaiseStopped(EngineHarness.Removed());

        await EngineHarness.WaitUntil(() => monitor.Disposed, "the faulted player to be disposed");
        Assert.False(h.Players.RunningOn("C").Disposed);
    }

    [Fact]
    public async Task The_monitor_is_not_moved_to_the_default_device_when_its_device_is_removed()
    {
        using var h = Create();
        await h.ConfigureMonitor("B"); // not the default, which is A
        h.Catalog.Remove("B");

        h.Players.RunningOn("B").RaiseStopped(EngineHarness.Removed());

        Assert.Equal(OutputState.Faulted, h.Monitor.State);
        Assert.Equal("B", h.Monitor.DeviceId);
        Assert.Empty(h.Players.For("A")); // the default device was never opened
    }

    [Fact]
    public async Task Other_driver_errors_are_reported_as_playback_failures_with_the_message()
    {
        using var h = await CreateRunning();

        h.Players.RunningOn("A").RaiseStopped(new OutputPlayerException(OutputFailure.Other, "The audio driver reported an error."));

        Assert.Equal(OutputState.Faulted, h.Monitor.State);
        Assert.Equal(OutputIssue.PlaybackFailed, h.Monitor.Issue);
        Assert.Equal("The audio driver reported an error.", h.Monitor.Detail);
    }

    [Fact]
    public async Task A_player_that_stops_by_itself_with_no_error_is_still_a_failure()
    {
        using var h = await CreateRunning();

        h.Players.RunningOn("A").RaiseStopped(null);

        Assert.Equal(OutputState.Faulted, h.Monitor.State);
        Assert.Equal(OutputIssue.PlaybackFailed, h.Monitor.Issue);
        Assert.Contains("unexpectedly", h.Monitor.Detail, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_failure_is_announced_as_an_event()
    {
        using var h = await CreateRunning();
        var before = h.Events.Count;

        h.Players.RunningOn("A").RaiseStopped(EngineHarness.Removed());

        var announced = h.Events.Skip(before).ToList();
        var faulted = Assert.Single(announced);
        Assert.Equal(OutputRole.Monitor, faulted.Role);
        Assert.Equal(OutputState.Faulted, faulted.State);
        Assert.Equal(OutputIssue.DeviceRemoved, faulted.Issue);
    }

    [Fact]
    public async Task Both_outputs_can_fail_independently()
    {
        using var h = await CreateRunning();

        h.Players.RunningOn("A").RaiseStopped(EngineHarness.Removed());
        h.Players.RunningOn("C").RaiseStopped(EngineHarness.Removed());

        Assert.Equal(OutputState.Faulted, h.Monitor.State);
        Assert.Equal(OutputState.Faulted, h.Cable.State);
        h.Engine.Play(Guid.NewGuid(), 1f, RetriggerMode.Overlap); // with nothing to play to, this is simply ignored
    }

    [Fact]
    public async Task A_stop_report_from_a_player_that_was_already_replaced_is_ignored()
    {
        using var h = Create();
        await h.ConfigureMonitor("A");
        var old = h.Players.RunningOn("A");
        await h.ConfigureMonitor("B");

        old.RaiseStopped(EngineHarness.Removed()); // a late report from the player that was shut down on purpose

        Assert.Equal(new OutputStatus(OutputRole.Monitor, OutputState.Running, "B", "Headphones"), h.Monitor);
    }

    [Fact]
    public async Task A_second_failure_report_from_an_output_that_already_failed_is_ignored_and_never_blames_the_other_output()
    {
        using var h = await CreateRunning();
        var cable = h.Players.RunningOn("C");
        var monitor = h.Players.RunningOn("A");
        monitor.RaiseStopped(EngineHarness.Removed());
        var afterFirst = h.Events.Count;
        var monitorBefore = h.Monitor;

        // The driver reports the same failure again, or a late report arrives after the output was cleaned up.
        monitor.RaiseStopped(new OutputPlayerException(OutputFailure.Other, "A second, different report."));

        Assert.Equal(afterFirst, h.Events.Count);               // nothing new was announced
        Assert.Equal(monitorBefore, h.Monitor);                 // the first reason stands
        Assert.Equal(OutputState.Running, h.Cable.State);       // and the cable, which never failed, is not marked failed
        Assert.False(cable.Disposed);
    }

    [Fact]
    public async Task A_player_stopped_on_purpose_does_not_count_as_a_failure()
    {
        using var h = Create();
        await h.ConfigureMonitor("A");
        var eventsBefore = h.Events.Count;

        await h.ConfigureCable(null); // touches nothing of the monitor
        await h.ConfigureMonitor("B"); // stops the monitor's old player on purpose

        Assert.DoesNotContain(h.Events.Skip(eventsBefore), e => e.State == OutputState.Faulted);
    }

    // ---- Retry -------------------------------------------------------------------------------------------------

    [Fact]
    public async Task Retry_while_the_device_is_still_gone_changes_nothing()
    {
        using var h = await CreateRunning();
        h.Catalog.Remove("A");
        h.Players.RunningOn("A").RaiseStopped(EngineHarness.Removed());
        var before = h.Monitor;
        var created = h.Players.Created.Count;

        var status = await h.Engine.RetryOutputAsync(OutputRole.Monitor, EngineHarness.Ct);

        Assert.Equal(before, status);
        Assert.Equal(created, h.Players.Created.Count); // nothing new was opened, in particular not the default device
    }

    [Fact]
    public async Task Retry_never_falls_back_to_the_default_device_even_when_one_is_available()
    {
        using var h = Create();
        await h.ConfigureMonitor("B");
        h.Catalog.Remove("B");
        h.Players.RunningOn("B").RaiseStopped(EngineHarness.Removed());

        await h.Engine.RetryOutputAsync(OutputRole.Monitor, EngineHarness.Ct);

        Assert.Equal(OutputState.Faulted, h.Monitor.State);
        Assert.Empty(h.Players.For("A")); // A is the default and is present, and was not touched
    }

    [Fact]
    public async Task Retry_brings_the_monitor_back_on_the_same_device_once_it_is_plugged_in_again()
    {
        using var h = Create();
        await h.ConfigureMonitor("B");
        h.Catalog.Remove("B");
        h.Players.RunningOn("B").RaiseStopped(EngineHarness.Removed());
        h.Catalog.Add("B", "Headphones");

        var status = await h.Engine.RetryOutputAsync(OutputRole.Monitor, EngineHarness.Ct);

        Assert.Equal(new OutputStatus(OutputRole.Monitor, OutputState.Running, "B", "Headphones"), status);
        Assert.Equal(2, h.Players.For("B").Count);
        Assert.Single(h.Players.Running, p => p.DeviceId == "B");
    }

    [Fact]
    public async Task Retry_brings_the_cable_back_once_it_is_plugged_in_again()
    {
        using var h = await CreateRunning();
        h.Catalog.Remove("C");
        h.Players.RunningOn("C").RaiseStopped(EngineHarness.Removed());
        h.Catalog.Add("C", "CABLE Input");

        var status = await h.Engine.RetryOutputAsync(OutputRole.Cable, EngineHarness.Ct);

        Assert.Equal(new OutputStatus(OutputRole.Cable, OutputState.Running, "C", "CABLE Input"), status);
    }

    [Fact]
    public async Task Retry_on_the_cable_while_its_device_is_still_gone_keeps_the_removed_status()
    {
        using var h = await CreateRunning();
        h.Catalog.Remove("C");
        h.Players.RunningOn("C").RaiseStopped(EngineHarness.Removed());
        var before = h.Cable;

        var status = await h.Engine.RetryOutputAsync(OutputRole.Cable, EngineHarness.Ct);

        Assert.Equal(OutputState.Faulted, status.State);
        Assert.Equal(OutputIssue.DeviceRemoved, status.Issue);
        Assert.Equal(before.DeviceId, status.DeviceId);
    }

    [Fact]
    public async Task Retry_on_an_output_that_is_running_does_nothing()
    {
        using var h = await CreateRunning();
        var created = h.Players.Created.Count;

        await h.Engine.RetryOutputAsync(OutputRole.Monitor, EngineHarness.Ct);
        await h.Engine.RetryOutputAsync(OutputRole.Cable, EngineHarness.Ct);

        Assert.Equal(created, h.Players.Created.Count);
        Assert.All(h.Players.Running, p => Assert.False(p.Disposed));
    }

    [Fact]
    public async Task Retry_on_a_monitor_that_found_no_devices_looks_again()
    {
        using var h = new EngineHarness();
        await h.ConfigureMonitor(null);
        Assert.Equal(OutputIssue.NoDevices, h.Monitor.Issue);
        h.Catalog.Add("A", "Speakers");
        h.Catalog.DefaultId = "A";

        var status = await h.Engine.RetryOutputAsync(OutputRole.Monitor, EngineHarness.Ct);

        Assert.Equal(OutputState.Running, status.State);
        Assert.Equal("A", status.DeviceId);
    }

    [Fact]
    public async Task A_retried_monitor_that_had_been_on_the_default_device_by_fallback_keeps_saying_so()
    {
        using var h = Create();
        await h.ConfigureMonitor("gone"); // falls back to A
        Assert.Equal(OutputIssue.DeviceMissingFellBackToDefault, h.Monitor.Issue);
        h.Players.RunningOn("A").RaiseStopped(EngineHarness.Removed()); // and then A is lost too

        var status = await h.Engine.RetryOutputAsync(OutputRole.Monitor, EngineHarness.Ct);

        Assert.Equal(OutputState.Running, status.State);
        Assert.Equal("A", status.DeviceId);
        Assert.Equal(OutputIssue.DeviceMissingFellBackToDefault, status.Issue);
    }

    [Fact]
    public async Task Retrying_the_cable_still_obeys_the_same_device_rule()
    {
        using var h = Create();
        await h.ConfigureCable("C");
        h.Players.RunningOn("C").RaiseStopped(EngineHarness.Removed());
        await h.ConfigureMonitor("C"); // the monitor is now pointed at the cable's device

        var status = await h.Engine.RetryOutputAsync(OutputRole.Cable, EngineHarness.Ct);

        Assert.Equal(OutputState.Inactive, status.State);
        Assert.Equal(OutputIssue.SameDeviceAsMonitor, status.Issue);
    }

    // ---- Reselecting without restarting ------------------------------------------------------------------------

    [Fact]
    public async Task After_a_failure_choosing_a_different_device_starts_it_without_a_restart()
    {
        using var h = await CreateRunning();
        h.Catalog.Remove("A");
        h.Players.RunningOn("A").RaiseStopped(EngineHarness.Removed());

        var status = await h.ConfigureMonitor("B");

        Assert.Equal(new OutputStatus(OutputRole.Monitor, OutputState.Running, "B", "Headphones"), status);
        Assert.Equal(OutputState.Running, h.Cable.State); // and the cable never noticed
    }

    [Fact]
    public async Task After_a_failure_choosing_the_same_device_again_reconnects_it_when_it_is_back()
    {
        using var h = Create();
        await h.ConfigureMonitor("B");
        h.Catalog.Remove("B");
        h.Players.RunningOn("B").RaiseStopped(EngineHarness.Removed());
        h.Catalog.Add("B", "Headphones");

        var status = await h.ConfigureMonitor("B");

        Assert.Equal(OutputState.Running, status.State);
        Assert.Equal("B", status.DeviceId);
        Assert.Equal(OutputIssue.None, status.Issue);
    }

    [Fact]
    public async Task After_a_failure_choosing_system_default_runs_the_monitor_on_it()
    {
        using var h = Create();
        await h.ConfigureMonitor("B");
        h.Catalog.Remove("B");
        h.Players.RunningOn("B").RaiseStopped(EngineHarness.Removed());

        var status = await h.ConfigureMonitor(null);

        Assert.Equal(OutputState.Running, status.State);
        Assert.Equal("A", status.DeviceId);
    }

    // ---- A device that cannot be opened ------------------------------------------------------------------------

    [Fact]
    public async Task A_device_in_exclusive_use_by_another_program_is_a_failed_start_with_the_reason()
    {
        using var h = Create();
        h.Players.FailStartFor = id => id == "A" ? EngineHarness.InUse() : null;

        var status = await h.ConfigureMonitor("A");

        Assert.Equal(OutputState.Faulted, status.State);
        Assert.Equal(OutputIssue.InitFailed, status.Issue);
        Assert.Equal("A", status.DeviceId);
        Assert.Contains("exclusive mode", status.Detail, StringComparison.Ordinal);
        Assert.Empty(h.Players.Running);
    }

    [Fact]
    public async Task A_device_that_vanishes_between_listing_and_opening_is_reported_as_removed()
    {
        using var h = Create();
        h.Players.FailStartFor = id => id == "B" ? EngineHarness.Removed("The device was not found.") : null;

        var status = await h.ConfigureMonitor("B");

        Assert.Equal(OutputState.Faulted, status.State);
        Assert.Equal(OutputIssue.DeviceRemoved, status.Issue);
    }

    [Fact]
    public async Task A_device_whose_rate_cannot_be_read_is_reported_as_removed()
    {
        using var h = Create();
        var catalog = new RateLessCatalog(h.Catalog);
        using var engine = new Tapdeck.Audio.AudioEngine(catalog, h.Players, h.Library);

        var status = await engine.ConfigureOutputAsync(OutputRole.Monitor, "B", EngineHarness.Ct);

        Assert.Equal(OutputState.Faulted, status.State);
        Assert.Equal(OutputIssue.DeviceRemoved, status.Issue);
        Assert.Empty(h.Players.Created);
    }

    /// <summary>A catalog that lists devices but cannot read their sample rate, as when a device is unplugged mid-call.</summary>
    private sealed class RateLessCatalog(Tapdeck.Audio.Tests.Fakes.FakeRenderDeviceCatalog inner) : Tapdeck.Audio.Devices.IRenderDeviceCatalog
    {
        public IReadOnlyList<AudioDeviceInfo> GetActiveDevices() => inner.GetActiveDevices();

        public AudioDeviceInfo? GetDefaultDevice() => inner.GetDefaultDevice();

        public int? GetMixSampleRate(string deviceId) => null;
    }

    [Fact]
    public async Task A_failed_cable_start_does_not_disturb_the_monitor_and_can_be_retried()
    {
        using var h = Create();
        await h.ConfigureMonitor("A");
        h.Players.FailStartFor = id => id == "C" ? EngineHarness.InUse() : null;

        var failed = await h.ConfigureCable("C");

        Assert.Equal(OutputState.Faulted, failed.State);
        Assert.Equal(OutputIssue.InitFailed, failed.Issue);
        Assert.Equal(OutputState.Running, h.Monitor.State);

        h.Players.FailStartFor = null; // the other program let go
        var retried = await h.Engine.RetryOutputAsync(OutputRole.Cable, EngineHarness.Ct);

        Assert.Equal(OutputState.Running, retried.State);
    }

    [Fact]
    public async Task A_failed_start_leaves_the_previous_outputs_player_shut_down_not_running()
    {
        using var h = Create();
        await h.ConfigureMonitor("A");
        h.Players.FailStartFor = id => id == "B" ? EngineHarness.InUse() : null;

        await h.ConfigureMonitor("B");

        Assert.Empty(h.Players.Running);
        Assert.True(h.Players.For("A").Single().Disposed);
        Assert.Equal("B", h.Monitor.DeviceId);
    }

    [Fact]
    public async Task A_later_good_configure_recovers_from_a_failed_start()
    {
        using var h = Create();
        h.Players.FailStartFor = id => id == "A" ? EngineHarness.InUse() : null;
        await h.ConfigureMonitor("A");

        var status = await h.ConfigureMonitor("B");

        Assert.Equal(OutputState.Running, status.State);
        Assert.Equal("B", status.DeviceId);
    }
}
