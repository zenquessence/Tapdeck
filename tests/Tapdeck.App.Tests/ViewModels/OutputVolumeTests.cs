using System.IO;
using Tapdeck.App.Services;
using Tapdeck.App.Tests.Fakes;
using Tapdeck.App.ViewModels;
using Tapdeck.Audio;
using Tapdeck.Core.Settings;

namespace Tapdeck.App.Tests.ViewModels;

/// <summary>The volume slider that sits with each device dropdown.</summary>
public class OutputVolumeTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private sealed class Rig
    {
        public Rig(AppSettings? initial = null)
        {
            Settings = new SettingsSession(Store, initial ?? new AppSettings());
            Monitor = new OutputSelectorViewModel(OutputRole.Monitor, Engine, Settings, Warnings, new ImmediateDispatcher());
            Cable = new OutputSelectorViewModel(OutputRole.Cable, Engine, Settings, Warnings, new ImmediateDispatcher());
        }

        public FakeAudioEngine Engine { get; } = new();

        public FakeSettingsStore Store { get; } = new();

        public SettingsSession Settings { get; }

        public WarningsViewModel Warnings { get; } = new();

        public OutputSelectorViewModel Monitor { get; }

        public OutputSelectorViewModel Cable { get; }
    }

    [Fact]
    public void Both_sliders_start_at_100_with_no_saved_setting()
    {
        var rig = new Rig();

        Assert.Equal(100, rig.Monitor.VolumePercent);
        Assert.Equal(100, rig.Cable.VolumePercent);
    }

    [Fact]
    public void The_sliders_start_at_the_saved_volumes()
    {
        var rig = new Rig(new AppSettings { MonitorVolumePercent = 40, CableVolumePercent = 75 });

        Assert.Equal(40, rig.Monitor.VolumePercent);
        Assert.Equal(75, rig.Cable.VolumePercent);
    }

    [Fact]
    public async Task Startup_gives_the_engine_the_saved_volume_before_the_device_opens()
    {
        var rig = new Rig(new AppSettings { MonitorVolumePercent = 40 });
        var order = new List<string>();
        rig.Engine.ConfigureResult = (role, _) =>
        {
            order.Add($"configure:{rig.Engine.Volumes.Count}");
            return new OutputStatus(role, OutputState.Running, null, null);
        };

        await rig.Monitor.InitializeAsync(Ct);

        Assert.Equal([(OutputRole.Monitor, 0.4f)], rig.Engine.Volumes);
        Assert.Equal(["configure:1"], order);
    }

    [Fact]
    public void Moving_a_slider_reaches_the_engine_at_once_for_that_output_only()
    {
        var rig = new Rig();

        rig.Monitor.VolumePercent = 30;
        rig.Cable.VolumePercent = 60;

        Assert.Equal([(OutputRole.Monitor, 0.3f), (OutputRole.Cable, 0.6f)], rig.Engine.Volumes);
    }

    [Fact]
    public async Task Moving_a_slider_saves_only_its_own_setting()
    {
        var rig = new Rig();

        rig.Monitor.VolumePercent = 30;
        await rig.Monitor.PendingVolumeSave;

        var saved = rig.Store.Saved.Last();
        Assert.Equal(30, saved.MonitorVolumePercent);
        Assert.Equal(100, saved.CableVolumePercent);
        Assert.Equal(30, rig.Settings.Current.MonitorVolumePercent);
    }

    [Fact]
    public async Task Changes_during_a_slow_save_are_merged_and_the_last_value_is_saved()
    {
        var rig = new Rig();
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        rig.Store.OnSave = () => release.Task;

        rig.Monitor.VolumePercent = 10;
        rig.Monitor.VolumePercent = 20;
        rig.Monitor.VolumePercent = 30;
        release.SetResult();
        await rig.Monitor.PendingVolumeSave;

        Assert.Equal(30, rig.Store.Saved.Last().MonitorVolumePercent);
        Assert.True(rig.Store.Saved.Count <= 2, $"Expected the saves to be merged, but there were {rig.Store.Saved.Count}.");
    }

    [Fact]
    public async Task The_sliders_do_not_overwrite_a_device_choice_saved_at_the_same_time()
    {
        var rig = new Rig();

        rig.Monitor.VolumePercent = 50;
        await rig.Settings.UpdateAsync(s => s with { MonitorDeviceId = "A" }, Ct);
        await rig.Monitor.PendingVolumeSave;

        var saved = rig.Store.Saved.Last();
        Assert.Equal("A", saved.MonitorDeviceId);
        Assert.Equal(50, saved.MonitorVolumePercent);
    }

    [Theory]
    [InlineData(-5, 0)]
    [InlineData(140, 100)]
    [InlineData(33.6, 34)]
    public void The_slider_value_is_kept_to_a_whole_percentage_from_0_to_100(double asked, double expected)
    {
        var rig = new Rig(new AppSettings { CableVolumePercent = 50 });

        rig.Cable.VolumePercent = asked;

        Assert.Equal(expected, rig.Cable.VolumePercent);
        Assert.Equal((OutputRole.Cable, (float)(expected / 100d)), rig.Engine.Volumes.Last());
    }

    [Fact]
    public void Setting_the_value_it_already_has_does_nothing()
    {
        var rig = new Rig();

        rig.Monitor.VolumePercent = 100;

        Assert.Empty(rig.Engine.Volumes);
        Assert.Empty(rig.Store.Saved);
    }

    [Fact]
    public async Task A_save_that_fails_warns_but_the_volume_stays_applied()
    {
        var rig = new Rig();
        rig.Store.ThrowOnSave = new IOException("disk full");

        rig.Monitor.VolumePercent = 20;
        await rig.Monitor.PendingVolumeSave;

        Assert.Equal([(OutputRole.Monitor, 0.2f)], rig.Engine.Volumes);
        Assert.Equal(20, rig.Settings.Current.MonitorVolumePercent);
        Assert.True(rig.Warnings.HasWarnings);
    }
}
