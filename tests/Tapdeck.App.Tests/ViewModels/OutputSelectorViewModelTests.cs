using System.IO;
using Tapdeck.App.Services;
using Tapdeck.App.Tests.Fakes;
using Tapdeck.App.ViewModels;
using Tapdeck.Audio;
using Tapdeck.Core.Settings;

namespace Tapdeck.App.Tests.ViewModels;

public class OutputSelectorViewModelTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    /// <summary>Everything an output selector needs, with three connected devices: A speakers, B headphones, C the cable.</summary>
    private sealed class Rig
    {
        public Rig(AppSettings? initial = null, IUiDispatcher? dispatcher = null)
        {
            Engine.Devices.AddRange(
            [
                new AudioDeviceInfo("C", "CABLE Input"),
                new AudioDeviceInfo("B", "Headphones"),
                new AudioDeviceInfo("A", "Speakers"),
            ]);

            Settings = new SettingsSession(Store, initial ?? new AppSettings());
            Dispatcher = dispatcher ?? new ImmediateDispatcher();
            Monitor = new OutputSelectorViewModel(OutputRole.Monitor, Engine, Settings, Warnings, Dispatcher);
            Cable = new OutputSelectorViewModel(OutputRole.Cable, Engine, Settings, Warnings, Dispatcher);
        }

        public FakeAudioEngine Engine { get; } = new();

        public FakeSettingsStore Store { get; } = new();

        public SettingsSession Settings { get; }

        public WarningsViewModel Warnings { get; } = new();

        public IUiDispatcher Dispatcher { get; }

        public OutputSelectorViewModel Monitor { get; }

        public OutputSelectorViewModel Cable { get; }

        public IEnumerable<string> ConfigureCalls => Engine.Calls.Where(c => c.StartsWith("configure:", StringComparison.Ordinal));
    }

    private static DeviceChoice Choice(OutputSelectorViewModel vm, string name) => vm.Choices.Single(c => c.Name == name);

    // ---- The list ----------------------------------------------------------------------------------------------

    [Fact]
    public void The_labels_name_the_outputs()
    {
        var rig = new Rig();

        Assert.Equal("Monitor", rig.Monitor.Label);
        Assert.Equal("Cable", rig.Cable.Label);
    }

    [Fact]
    public async Task The_monitor_list_starts_with_System_default_then_the_connected_devices()
    {
        var rig = new Rig();

        await rig.Monitor.InitializeAsync(Ct);

        Assert.Equal(["System default", "CABLE Input", "Headphones", "Speakers"], rig.Monitor.Choices.Select(c => c.Name));
        Assert.Equal(DeviceChoiceKind.SystemDefault, rig.Monitor.Choices[0].Kind);
        Assert.Null(rig.Monitor.Choices[0].Id);
    }

    [Fact]
    public async Task The_cable_list_starts_with_None_then_the_connected_devices()
    {
        var rig = new Rig();

        await rig.Cable.InitializeAsync(Ct);

        Assert.Equal(["None", "CABLE Input", "Headphones", "Speakers"], rig.Cable.Choices.Select(c => c.Name));
        Assert.Equal(DeviceChoiceKind.None, rig.Cable.Choices[0].Kind);
    }

    [Fact]
    public async Task With_nothing_saved_the_first_entry_is_selected()
    {
        var rig = new Rig();

        await rig.Monitor.InitializeAsync(Ct);
        await rig.Cable.InitializeAsync(Ct);

        Assert.Equal("System default", rig.Monitor.SelectedChoice?.Name);
        Assert.Equal("None", rig.Cable.SelectedChoice?.Name);
    }

    // ---- Startup -----------------------------------------------------------------------------------------------

    [Fact]
    public async Task Startup_selects_the_saved_device_and_applies_it_without_saving_anything()
    {
        var rig = new Rig(new AppSettings { MonitorDeviceId = "B", MonitorDeviceName = "Headphones" });

        await rig.Monitor.InitializeAsync(Ct);

        Assert.Equal("Headphones", rig.Monitor.SelectedChoice?.Name);
        Assert.Equal(["configure:Monitor:B"], rig.ConfigureCalls);
        Assert.Empty(rig.Store.Saved); // restoring the choice is not a change
        Assert.Empty(rig.Warnings.Items);
    }

    [Fact]
    public async Task Startup_applies_null_for_nothing_saved()
    {
        var rig = new Rig();

        await rig.Monitor.InitializeAsync(Ct);
        await rig.Cable.InitializeAsync(Ct);

        Assert.Equal(["configure:Monitor:(null)", "configure:Cable:(null)"], rig.ConfigureCalls);
    }

    [Fact]
    public async Task A_saved_device_that_is_not_connected_stays_visible_and_selected_marked_not_connected()
    {
        var rig = new Rig(new AppSettings { CableDeviceId = "gone", CableDeviceName = "USB Cable" });

        await rig.Cable.InitializeAsync(Ct);

        var selected = rig.Cable.SelectedChoice!;
        Assert.Equal("Not connected: USB Cable", selected.Name);
        Assert.Equal(DeviceChoiceKind.NotConnected, selected.Kind);
        Assert.Equal("gone", selected.Id);
        Assert.Contains(selected, rig.Cable.Choices);
        Assert.Equal(["configure:Cable:gone"], rig.ConfigureCalls); // the engine is told, and reports it as missing
    }

    [Fact]
    public async Task A_saved_device_with_no_saved_name_is_called_an_unknown_device()
    {
        var rig = new Rig(new AppSettings { CableDeviceId = "gone" });

        await rig.Cable.InitializeAsync(Ct);

        Assert.Equal("Not connected: Unknown device", rig.Cable.SelectedChoice?.Name);
    }

    [Fact]
    public async Task Startup_shows_the_engines_warning_for_a_missing_monitor_device()
    {
        var rig = new Rig(new AppSettings { MonitorDeviceId = "gone", MonitorDeviceName = "Studio Headphones" });
        rig.Engine.ConfigureResult = (role, _) => new OutputStatus(
            role, OutputState.Running, "A", "Speakers", OutputIssue.DeviceMissingFellBackToDefault);

        await rig.Monitor.InitializeAsync(Ct);

        var warning = Assert.Single(rig.Warnings.Items);
        Assert.Equal("output:Monitor", warning.Key);
        Assert.Contains("Studio Headphones", warning.Message, StringComparison.Ordinal);
        Assert.Contains("Speakers", warning.Message, StringComparison.Ordinal);
        Assert.False(warning.HasAction);
    }

    [Fact]
    public async Task An_engine_that_is_shutting_down_is_not_an_error_at_startup()
    {
        var rig = new Rig();
        rig.Engine.Throws = new ObjectDisposedException("engine");

        await rig.Monitor.InitializeAsync(Ct); // must not throw

        Assert.Empty(rig.Warnings.Items);
    }

    // ---- Choosing ----------------------------------------------------------------------------------------------

    [Fact]
    public async Task Choosing_a_device_applies_it_to_the_engine_and_saves_its_id_and_name()
    {
        var rig = new Rig();
        await rig.Monitor.InitializeAsync(Ct);

        await rig.Monitor.ApplyChoiceAsync(Choice(rig.Monitor, "Headphones"));

        Assert.Contains("configure:Monitor:B", rig.Engine.Calls);
        Assert.Equal("B", rig.Settings.Current.MonitorDeviceId);
        Assert.Equal("Headphones", rig.Settings.Current.MonitorDeviceName);
        Assert.Equal("B", rig.Store.Saved[^1].MonitorDeviceId);
    }

    [Fact]
    public async Task Choosing_through_the_selection_property_does_the_same_thing()
    {
        var rig = new Rig();
        await rig.Monitor.InitializeAsync(Ct);

        rig.Monitor.SelectedChoice = Choice(rig.Monitor, "Speakers");

        // The fakes complete synchronously, so everything the selection started has finished by now.
        Assert.Contains("configure:Monitor:A", rig.Engine.Calls);
        Assert.Equal("A", rig.Settings.Current.MonitorDeviceId);
        Assert.Equal("Speakers", rig.Monitor.SelectedChoice?.Name);
    }

    [Fact]
    public async Task Choosing_System_default_or_None_saves_nothing_for_that_output()
    {
        var rig = new Rig(new AppSettings
        {
            MonitorDeviceId = "B",
            MonitorDeviceName = "Headphones",
            CableDeviceId = "C",
            CableDeviceName = "CABLE Input",
        });
        await rig.Monitor.InitializeAsync(Ct);
        await rig.Cable.InitializeAsync(Ct);

        await rig.Monitor.ApplyChoiceAsync(rig.Monitor.Choices[0]);
        await rig.Cable.ApplyChoiceAsync(rig.Cable.Choices[0]);

        Assert.Null(rig.Settings.Current.MonitorDeviceId);
        Assert.Null(rig.Settings.Current.MonitorDeviceName);
        Assert.Null(rig.Settings.Current.CableDeviceId);
        Assert.Null(rig.Settings.Current.CableDeviceName);
        Assert.Contains("configure:Monitor:(null)", rig.Engine.Calls);
        Assert.Contains("configure:Cable:(null)", rig.Engine.Calls);
    }

    [Fact]
    public async Task Choosing_for_one_output_leaves_the_other_outputs_and_other_settings_alone()
    {
        var rig = new Rig(new AppSettings { CableDeviceId = "C", CableDeviceName = "CABLE Input", LastProfilePath = @"C:\a.json" });
        await rig.Monitor.InitializeAsync(Ct);

        await rig.Monitor.ApplyChoiceAsync(Choice(rig.Monitor, "Speakers"));

        var saved = rig.Store.Saved[^1];
        Assert.Equal("A", saved.MonitorDeviceId);
        Assert.Equal("C", saved.CableDeviceId);
        Assert.Equal("CABLE Input", saved.CableDeviceName);
        Assert.Equal(@"C:\a.json", saved.LastProfilePath);
    }

    [Fact]
    public async Task Choosing_the_not_connected_entry_keeps_the_saved_id_and_name()
    {
        var rig = new Rig(new AppSettings { CableDeviceId = "gone", CableDeviceName = "USB Cable" });
        await rig.Cable.InitializeAsync(Ct);
        await rig.Cable.ApplyChoiceAsync(Choice(rig.Cable, "None"));

        await rig.Cable.ApplyChoiceAsync(rig.Cable.Choices.Single(c => c.Kind == DeviceChoiceKind.NotConnected));

        Assert.Equal("gone", rig.Settings.Current.CableDeviceId);
        Assert.Equal("USB Cable", rig.Settings.Current.CableDeviceName);
    }

    [Fact]
    public async Task Choosing_the_same_entry_again_does_nothing()
    {
        var rig = new Rig();
        await rig.Monitor.InitializeAsync(Ct);
        var before = rig.Engine.Calls.Count;

        rig.Monitor.SelectedChoice = rig.Monitor.SelectedChoice;

        Assert.Equal(before, rig.Engine.Calls.Count);
        Assert.Empty(rig.Store.Saved);
    }

    [Fact]
    public async Task The_dropdown_clearing_its_selection_is_ignored()
    {
        var rig = new Rig();
        await rig.Monitor.InitializeAsync(Ct);
        var before = rig.Monitor.SelectedChoice;
        var calls = rig.Engine.Calls.Count;

        rig.Monitor.SelectedChoice = null;

        Assert.Same(before, rig.Monitor.SelectedChoice);
        Assert.Equal(calls, rig.Engine.Calls.Count);
    }

    [Fact]
    public async Task Choosing_the_same_device_for_both_shows_the_engines_same_device_warning_and_the_choice_stands()
    {
        var rig = new Rig();
        await rig.Monitor.InitializeAsync(Ct);
        await rig.Cable.InitializeAsync(Ct);
        rig.Engine.ConfigureResult = (role, id) => role == OutputRole.Cable
            ? new OutputStatus(role, OutputState.Inactive, id, "Speakers", OutputIssue.SameDeviceAsMonitor)
            : new OutputStatus(role, OutputState.Running, id, "Speakers");

        await rig.Monitor.ApplyChoiceAsync(Choice(rig.Monitor, "Speakers"));
        await rig.Cable.ApplyChoiceAsync(Choice(rig.Cable, "Speakers"));

        var warning = rig.Warnings.Items.Single(w => w.Key == "output:Cable");
        Assert.Contains("same device as the monitor", warning.Message, StringComparison.Ordinal);
        Assert.Equal("A", rig.Settings.Current.CableDeviceId); // the choice is kept, ready to start when either changes
    }

    [Fact]
    public async Task Both_outputs_chosen_at_the_same_time_are_both_saved()
    {
        var rig = new Rig();
        await rig.Monitor.InitializeAsync(Ct);
        await rig.Cable.InitializeAsync(Ct);
        var release = new TaskCompletionSource();
        var entered = new TaskCompletionSource();
        var saves = 0;
        rig.Store.OnSave = async () =>
        {
            if (Interlocked.Increment(ref saves) == 1)
            {
                entered.SetResult();
                await release.Task;
            }
        };

        var monitor = rig.Monitor.ApplyChoiceAsync(Choice(rig.Monitor, "Speakers"));
        await entered.Task;
        var cable = rig.Cable.ApplyChoiceAsync(Choice(rig.Cable, "CABLE Input"));
        release.SetResult();
        await Task.WhenAll(monitor, cable);

        var last = rig.Store.Saved[^1];
        Assert.Equal("A", last.MonitorDeviceId);
        Assert.Equal("C", last.CableDeviceId);
    }

    // ---- When something goes wrong -----------------------------------------------------------------------------

    [Fact]
    public async Task An_unexpected_engine_error_is_shown_as_a_dismissible_warning_and_the_choice_is_still_saved()
    {
        var rig = new Rig();
        await rig.Monitor.InitializeAsync(Ct);
        rig.Engine.Throws = new InvalidOperationException("the driver crashed");

        await rig.Monitor.ApplyChoiceAsync(Choice(rig.Monitor, "Speakers"));

        var warning = rig.Warnings.Items.Single(w => w.Key == "output:Monitor:error");
        Assert.Contains("the driver crashed", warning.Message, StringComparison.Ordinal);
        Assert.True(warning.IsDismissible);
        Assert.Equal("A", rig.Settings.Current.MonitorDeviceId);
    }

    [Fact]
    public async Task A_settings_file_that_cannot_be_written_gives_a_dismissible_warning_and_the_choice_still_applies()
    {
        var rig = new Rig();
        await rig.Monitor.InitializeAsync(Ct);
        rig.Store.ThrowOnSave = new IOException("The disk is full.");

        await rig.Monitor.ApplyChoiceAsync(Choice(rig.Monitor, "Speakers"));

        var warning = rig.Warnings.Items.Single(w => w.Key == "settings-save");
        Assert.Contains("The disk is full.", warning.Message, StringComparison.Ordinal);
        Assert.Contains("until you close Tapdeck", warning.Message, StringComparison.Ordinal);
        Assert.True(warning.IsDismissible);
        Assert.Contains("configure:Monitor:A", rig.Engine.Calls);   // applied
        Assert.Equal("A", rig.Settings.Current.MonitorDeviceId);     // and remembered for this session
    }

    [Fact]
    public async Task A_later_successful_save_clears_the_save_warning()
    {
        var rig = new Rig();
        await rig.Monitor.InitializeAsync(Ct);
        rig.Store.ThrowOnSave = new UnauthorizedAccessException("denied");
        await rig.Monitor.ApplyChoiceAsync(Choice(rig.Monitor, "Speakers"));
        Assert.True(rig.Warnings.Contains("settings-save"));

        rig.Store.ThrowOnSave = null;
        await rig.Monitor.ApplyChoiceAsync(Choice(rig.Monitor, "Headphones"));

        Assert.False(rig.Warnings.Contains("settings-save"));
    }

    [Fact]
    public async Task A_settings_failure_that_is_not_an_IO_error_is_a_warning_and_does_not_escape_the_choice()
    {
        var rig = new Rig();
        await rig.Monitor.InitializeAsync(Ct);
        rig.Store.ThrowOnSave = new InvalidOperationException("The settings store is in a bad state.");

        await rig.Monitor.ApplyChoiceAsync(Choice(rig.Monitor, "Speakers")); // must not throw

        var warning = rig.Warnings.Items.Single(w => w.Key == "settings-save");
        Assert.Contains("bad state", warning.Message, StringComparison.Ordinal);
        Assert.Equal("A", rig.Settings.Current.MonitorDeviceId);
    }

    [Fact]
    public async Task An_unexpected_error_while_retrying_keeps_the_Retry_warning_and_reports_the_error()
    {
        var rig = new Rig();
        await rig.Cable.InitializeAsync(Ct);
        rig.Engine.Raise(new OutputStatus(OutputRole.Cable, OutputState.Faulted, "C", "CABLE Input", OutputIssue.DeviceRemoved));
        rig.Engine.Throws = new InvalidOperationException("the driver stopped answering");

        await rig.Warnings.Items.Single(w => w.Key == "output:Cable").ActionCommand!.ExecuteAsync(null); // must not throw

        var error = rig.Warnings.Items.Single(w => w.Key == "output:Cable:error");
        Assert.Contains("the driver stopped answering", error.Message, StringComparison.Ordinal);
        Assert.Equal("Retry", rig.Warnings.Items.Single(w => w.Key == "output:Cable").ActionText);
    }

    [Fact]
    public async Task An_unexpected_error_at_startup_is_a_warning_and_does_not_throw()
    {
        var rig = new Rig(new AppSettings { CableDeviceId = "C", CableDeviceName = "CABLE Input" });
        rig.Engine.Throws = new InvalidOperationException("no audio service");

        await rig.Cable.InitializeAsync(Ct); // must not throw, so the window still shows

        var warning = Assert.Single(rig.Warnings.Items);
        Assert.Equal("output:Cable:error", warning.Key);
        Assert.Contains("Couldn't start the cable output", warning.Message, StringComparison.Ordinal);
        Assert.Contains("no audio service", warning.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_device_list_that_cannot_be_read_is_a_warning_and_the_dropdown_keeps_its_list_then_recovers()
    {
        var rig = new Rig(new AppSettings { MonitorDeviceId = "B", MonitorDeviceName = "Headphones" });
        await rig.Monitor.InitializeAsync(Ct);
        var before = rig.Monitor.Choices.ToList();
        rig.Engine.DeviceListThrows = new InvalidOperationException("The audio service is not running.");

        rig.Monitor.IsDropDownOpen = true; // must not throw

        Assert.Equal(before, rig.Monitor.Choices);
        Assert.Equal("Headphones", rig.Monitor.SelectedChoice?.Name);
        var warning = rig.Warnings.Items.Single(w => w.Key == "output:Monitor:devices");
        Assert.Contains("audio service is not running", warning.Message, StringComparison.Ordinal);

        rig.Engine.DeviceListThrows = null;
        rig.Monitor.IsDropDownOpen = false;
        rig.Monitor.IsDropDownOpen = true;

        Assert.False(rig.Warnings.Contains("output:Monitor:devices"));
    }

    // ---- Refreshing the list -----------------------------------------------------------------------------------

    [Fact]
    public async Task Opening_the_dropdown_re_reads_the_devices_so_a_new_one_can_be_picked()
    {
        var rig = new Rig();
        await rig.Cable.InitializeAsync(Ct);
        Assert.DoesNotContain(rig.Cable.Choices, c => c.Name == "USB DAC");

        rig.Engine.Devices.Add(new AudioDeviceInfo("D", "USB DAC"));
        rig.Cable.IsDropDownOpen = true;

        Assert.Contains(rig.Cable.Choices, c => c.Name == "USB DAC");
    }

    [Fact]
    public async Task Refreshing_keeps_the_selection_and_never_counts_as_the_user_choosing()
    {
        var rig = new Rig(new AppSettings { MonitorDeviceId = "B", MonitorDeviceName = "Headphones" });
        await rig.Monitor.InitializeAsync(Ct);
        var configureCalls = rig.ConfigureCalls.Count();

        rig.Engine.Devices.Add(new AudioDeviceInfo("D", "USB DAC"));
        rig.Monitor.IsDropDownOpen = true;
        rig.Monitor.IsDropDownOpen = false;
        rig.Monitor.RefreshChoices();

        Assert.Equal("Headphones", rig.Monitor.SelectedChoice?.Name);
        Assert.Equal(configureCalls, rig.ConfigureCalls.Count());
        Assert.Empty(rig.Store.Saved);
    }

    [Fact]
    public async Task A_saved_device_that_gets_connected_replaces_its_not_connected_entry_without_a_new_choice()
    {
        var rig = new Rig(new AppSettings { CableDeviceId = "D", CableDeviceName = "USB Cable" });
        await rig.Cable.InitializeAsync(Ct);
        Assert.Equal(DeviceChoiceKind.NotConnected, rig.Cable.SelectedChoice?.Kind);
        var configureCalls = rig.ConfigureCalls.Count();

        rig.Engine.Devices.Add(new AudioDeviceInfo("D", "USB Cable"));
        rig.Cable.RefreshChoices();

        Assert.Equal(DeviceChoiceKind.Device, rig.Cable.SelectedChoice?.Kind);
        Assert.Equal("USB Cable", rig.Cable.SelectedChoice?.Name);
        Assert.DoesNotContain(rig.Cable.Choices, c => c.Kind == DeviceChoiceKind.NotConnected);
        Assert.Equal(configureCalls, rig.ConfigureCalls.Count());
    }

    [Fact]
    public async Task A_connected_device_that_is_unplugged_becomes_a_not_connected_entry_and_stays_selected()
    {
        var rig = new Rig(new AppSettings { MonitorDeviceId = "B", MonitorDeviceName = "Headphones" });
        await rig.Monitor.InitializeAsync(Ct);

        rig.Engine.Devices.RemoveAll(d => d.Id == "B");
        rig.Monitor.RefreshChoices();

        Assert.Equal("Not connected: Headphones", rig.Monitor.SelectedChoice?.Name);
        Assert.Equal("B", rig.Monitor.SelectedChoice?.Id);
    }

    [Fact]
    public async Task Refreshing_with_no_change_does_not_rebuild_the_list()
    {
        var rig = new Rig();
        await rig.Monitor.InitializeAsync(Ct);
        var changes = 0;
        rig.Monitor.Choices.CollectionChanged += (_, _) => changes++;

        rig.Monitor.RefreshChoices();
        rig.Monitor.RefreshChoices();

        Assert.Equal(0, changes); // an open dropdown would flicker if its list were rebuilt for nothing
    }

    // ---- Status and warnings -----------------------------------------------------------------------------------

    [Fact]
    public async Task A_removed_device_shows_a_warning_with_Retry()
    {
        var rig = new Rig(new AppSettings { CableDeviceId = "C", CableDeviceName = "CABLE Input" });
        await rig.Cable.InitializeAsync(Ct);

        rig.Engine.Raise(new OutputStatus(OutputRole.Cable, OutputState.Faulted, "C", "CABLE Input", OutputIssue.DeviceRemoved));

        var warning = rig.Warnings.Items.Single();
        Assert.Equal("output:Cable", warning.Key);
        Assert.Contains("removed or turned off", warning.Message, StringComparison.Ordinal);
        Assert.Equal("Retry", warning.ActionText);
        Assert.False(warning.IsDismissible); // it stays until the condition is fixed
        Assert.Equal(OutputState.Faulted, rig.Cable.Status.State);
    }

    [Fact]
    public async Task One_output_failing_does_not_touch_the_other_outputs_warning()
    {
        var rig = new Rig();
        await rig.Monitor.InitializeAsync(Ct);
        await rig.Cable.InitializeAsync(Ct);

        rig.Engine.Raise(new OutputStatus(OutputRole.Cable, OutputState.Faulted, "C", "CABLE Input", OutputIssue.DeviceRemoved));
        rig.Engine.Raise(new OutputStatus(OutputRole.Monitor, OutputState.Running, "A", "Speakers"));

        Assert.True(rig.Warnings.Contains("output:Cable")); // the monitor reporting "all fine" did not clear the cable's warning
        Assert.Equal(OutputState.Running, rig.Monitor.Status.State);
        Assert.Equal(OutputState.Faulted, rig.Cable.Status.State);
    }

    [Fact]
    public async Task Both_outputs_can_show_warnings_at_once()
    {
        var rig = new Rig();
        await rig.Monitor.InitializeAsync(Ct);
        await rig.Cable.InitializeAsync(Ct);

        rig.Engine.Raise(new OutputStatus(OutputRole.Monitor, OutputState.Faulted, "A", "Speakers", OutputIssue.DeviceRemoved));
        rig.Engine.Raise(new OutputStatus(OutputRole.Cable, OutputState.Faulted, "C", "CABLE Input", OutputIssue.DeviceRemoved));

        Assert.Equal(["output:Monitor", "output:Cable"], rig.Warnings.Items.Select(w => w.Key));
    }

    [Fact]
    public async Task A_status_with_no_issue_clears_the_warning()
    {
        var rig = new Rig();
        await rig.Cable.InitializeAsync(Ct);
        rig.Engine.Raise(new OutputStatus(OutputRole.Cable, OutputState.Faulted, "C", "CABLE Input", OutputIssue.DeviceRemoved));
        Assert.True(rig.Warnings.Contains("output:Cable"));

        rig.Engine.Raise(new OutputStatus(OutputRole.Cable, OutputState.Running, "C", "CABLE Input"));

        Assert.False(rig.Warnings.Contains("output:Cable"));
    }

    [Fact]
    public async Task While_an_output_is_starting_the_old_warning_stays_until_the_result_is_known()
    {
        var rig = new Rig();
        await rig.Cable.InitializeAsync(Ct);
        rig.Engine.Raise(new OutputStatus(OutputRole.Cable, OutputState.Faulted, "C", "CABLE Input", OutputIssue.DeviceRemoved));

        rig.Engine.Raise(new OutputStatus(OutputRole.Cable, OutputState.Starting, "C", "CABLE Input"));

        Assert.True(rig.Warnings.Contains("output:Cable"));
        Assert.Equal(OutputState.Starting, rig.Cable.Status.State);
    }

    [Fact]
    public async Task The_same_device_warning_clears_when_the_cable_starts()
    {
        var rig = new Rig();
        await rig.Cable.InitializeAsync(Ct);
        rig.Engine.Raise(new OutputStatus(OutputRole.Cable, OutputState.Inactive, "A", "Speakers", OutputIssue.SameDeviceAsMonitor));
        Assert.True(rig.Warnings.Contains("output:Cable"));

        rig.Engine.Raise(new OutputStatus(OutputRole.Cable, OutputState.Running, "A", "Speakers"));

        Assert.False(rig.Warnings.Contains("output:Cable"));
    }

    [Fact]
    public async Task Pressing_Retry_asks_the_engine_to_retry_that_output_and_a_success_clears_the_warning()
    {
        var rig = new Rig();
        await rig.Cable.InitializeAsync(Ct);
        rig.Engine.Raise(new OutputStatus(OutputRole.Cable, OutputState.Faulted, "C", "CABLE Input", OutputIssue.DeviceRemoved));
        rig.Engine.RetryResult = role => new OutputStatus(role, OutputState.Running, "C", "CABLE Input");

        await rig.Warnings.Items.Single().ActionCommand!.ExecuteAsync(null);

        Assert.Contains("retry:Cable", rig.Engine.Calls);
        Assert.False(rig.Warnings.Contains("output:Cable"));
        Assert.Equal(OutputState.Running, rig.Cable.Status.State);
    }

    [Fact]
    public async Task A_retry_that_fails_again_keeps_the_warning_and_the_Retry_button()
    {
        var rig = new Rig();
        await rig.Cable.InitializeAsync(Ct);
        var removed = new OutputStatus(OutputRole.Cable, OutputState.Faulted, "C", "CABLE Input", OutputIssue.DeviceRemoved);
        rig.Engine.Raise(removed);
        rig.Engine.RetryResult = _ => removed;

        await rig.Warnings.Items.Single().ActionCommand!.ExecuteAsync(null);

        var warning = rig.Warnings.Items.Single();
        Assert.Equal("Retry", warning.ActionText);
        Assert.Equal(OutputState.Faulted, rig.Cable.Status.State);
    }

    [Fact]
    public async Task Retrying_while_the_app_closes_is_not_an_error()
    {
        var rig = new Rig();
        await rig.Cable.InitializeAsync(Ct);
        rig.Engine.Raise(new OutputStatus(OutputRole.Cable, OutputState.Faulted, "C", "CABLE Input", OutputIssue.DeviceRemoved));
        rig.Engine.Throws = new ObjectDisposedException("engine");

        await rig.Warnings.Items.Single().ActionCommand!.ExecuteAsync(null); // must not throw
    }

    [Fact]
    public async Task The_warning_uses_the_saved_name_of_a_device_the_engine_cannot_name()
    {
        var rig = new Rig(new AppSettings { CableDeviceId = "gone", CableDeviceName = "CABLE Input (VB-Audio Virtual Cable)" });
        rig.Engine.ConfigureResult = (role, id) => new OutputStatus(role, OutputState.Inactive, id, null, OutputIssue.DeviceMissing);

        await rig.Cable.InitializeAsync(Ct);

        var warning = Assert.Single(rig.Warnings.Items);
        Assert.Contains("CABLE Input (VB-Audio Virtual Cable)", warning.Message, StringComparison.Ordinal);
        Assert.Contains("cable output is off", warning.Message, StringComparison.Ordinal);
    }

    // ---- Threads -----------------------------------------------------------------------------------------------

    [Fact]
    public async Task Status_changes_from_the_engine_are_handed_to_the_ui_thread_not_applied_on_the_spot()
    {
        var queue = new QueueDispatcher();
        var rig = new Rig(dispatcher: queue);
        await rig.Cable.InitializeAsync(Ct);

        rig.Engine.Raise(new OutputStatus(OutputRole.Cable, OutputState.Faulted, "C", "CABLE Input", OutputIssue.DeviceRemoved));

        Assert.Equal(1, queue.Pending);
        Assert.Empty(rig.Warnings.Items); // nothing has touched the UI-owned list yet

        queue.RunAll();

        Assert.Single(rig.Warnings.Items);
        Assert.Equal(OutputState.Faulted, rig.Cable.Status.State);
    }

    [Fact]
    public async Task A_status_change_is_queued_once_by_the_selector_it_belongs_to_and_ignored_by_the_other()
    {
        var queue = new QueueDispatcher();
        var rig = new Rig(dispatcher: queue); // both selectors share this dispatcher
        await rig.Monitor.InitializeAsync(Ct);
        await rig.Cable.InitializeAsync(Ct);

        rig.Engine.Raise(new OutputStatus(OutputRole.Monitor, OutputState.Faulted, "A", "Speakers", OutputIssue.DeviceRemoved));

        Assert.Equal(1, queue.Pending); // the cable selector did not queue a second copy
        queue.RunAll();
        Assert.Equal(OutputState.Faulted, rig.Monitor.Status.State);
        Assert.NotEqual(OutputState.Faulted, rig.Cable.Status.State);
        Assert.Equal(["output:Monitor"], rig.Warnings.Items.Select(w => w.Key));
    }

    [Fact]
    public async Task The_status_property_raises_change_notification()
    {
        var rig = new Rig();
        await rig.Cable.InitializeAsync(Ct);
        var raised = new List<string?>();
        rig.Cable.PropertyChanged += (_, e) => raised.Add(e.PropertyName);

        rig.Engine.Raise(new OutputStatus(OutputRole.Cable, OutputState.Running, "C", "CABLE Input"));

        Assert.Contains(nameof(OutputSelectorViewModel.Status), raised);
    }

    // ---- Arguments ---------------------------------------------------------------------------------------------

    [Fact]
    public void Constructor_rejects_nulls()
    {
        var rig = new Rig();

        Assert.Throws<ArgumentNullException>(() => new OutputSelectorViewModel(OutputRole.Monitor, null!, rig.Settings, rig.Warnings, rig.Dispatcher));
        Assert.Throws<ArgumentNullException>(() => new OutputSelectorViewModel(OutputRole.Monitor, rig.Engine, null!, rig.Warnings, rig.Dispatcher));
        Assert.Throws<ArgumentNullException>(() => new OutputSelectorViewModel(OutputRole.Monitor, rig.Engine, rig.Settings, null!, rig.Dispatcher));
        Assert.Throws<ArgumentNullException>(() => new OutputSelectorViewModel(OutputRole.Monitor, rig.Engine, rig.Settings, rig.Warnings, null!));
    }
}
