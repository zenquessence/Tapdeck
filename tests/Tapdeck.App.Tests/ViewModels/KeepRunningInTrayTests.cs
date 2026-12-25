using System.IO;
using Tapdeck.App.Services;
using Tapdeck.App.Tests.Fakes;
using Tapdeck.App.ViewModels;
using Tapdeck.Core.Settings;

namespace Tapdeck.App.Tests.ViewModels;

/// <summary>The Keep running in tray checkbox.</summary>
public class KeepRunningInTrayTests
{
    private static (MainViewModel ViewModel, FakeSettingsStore Store) Create(AppSettings? settings = null)
    {
        var state = StartupState.Untitled(settings);
        var store = new FakeSettingsStore();
        var viewModel = new MainViewModel(
            state,
            new FakeAudioEngine(),
            new SettingsSession(store, state.Settings),
            new ImmediateDispatcher());
        return (viewModel, store);
    }

    [Fact]
    public void It_is_on_with_no_saved_setting()
    {
        Assert.True(Create().ViewModel.KeepRunningInTray);
    }

    [Fact]
    public void It_starts_as_the_saved_setting()
    {
        Assert.False(Create(new AppSettings { KeepRunningInTray = false }).ViewModel.KeepRunningInTray);
    }

    [Fact]
    public void Turning_it_off_saves_the_setting_and_keeps_the_others()
    {
        var (viewModel, store) = Create(new AppSettings { MonitorDeviceId = "A" });

        viewModel.KeepRunningInTray = false;

        Assert.True(SpinWait.SpinUntil(() => store.Saved.Count == 1, TimeSpan.FromSeconds(5)));
        var saved = store.Saved[0];
        Assert.False(saved.KeepRunningInTray);
        Assert.Equal("A", saved.MonitorDeviceId);
    }

    [Fact]
    public void Setting_the_same_value_saves_nothing()
    {
        var (viewModel, store) = Create();

        viewModel.KeepRunningInTray = true;

        Assert.Empty(store.Saved);
    }

    [Fact]
    public void A_failed_save_keeps_the_choice_for_this_run_and_says_so()
    {
        var (viewModel, store) = Create();
        store.ThrowOnSave = new IOException("disk full");

        viewModel.KeepRunningInTray = false;

        Assert.False(viewModel.KeepRunningInTray);
        Assert.True(SpinWait.SpinUntil(() => viewModel.Warnings.HasWarnings, TimeSpan.FromSeconds(5)));
        Assert.Contains("disk full", viewModel.Warnings.Items[0].Message, StringComparison.Ordinal);
    }
}