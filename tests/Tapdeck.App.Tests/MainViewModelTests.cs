using Tapdeck.App.Services;
using Tapdeck.App.Tests.Fakes;
using Tapdeck.App.ViewModels;
using Tapdeck.Audio;
using Tapdeck.Core.Profiles;
using Tapdeck.Core.Settings;

namespace Tapdeck.App.Tests;

public class MainViewModelTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static MainViewModel Create(
        string? profilePath = null,
        int sounds = 0,
        string? notice = null,
        FakeAudioEngine? engine = null,
        AppSettings? settings = null)
    {
        var profile = new Profile
        {
            Sounds = Enumerable.Range(0, sounds)
                .Select(i => new SoundEntry { Id = Guid.NewGuid(), Name = $"Sound {i}" })
                .ToList(),
        };

        var state = new StartupState(settings ?? new AppSettings(), profile, profilePath, notice);
        var session = new SettingsSession(new FakeSettingsStore(), state.Settings);
        return new MainViewModel(state, engine ?? new FakeAudioEngine(), session, new ImmediateDispatcher());
    }

    [Fact]
    public void Title_is_the_app_name()
    {
        Assert.Equal("Tapdeck", Create().Title);
    }

    [Fact]
    public void Empty_state_names_the_supported_formats()
    {
        var viewModel = Create();

        Assert.Contains("WAV", viewModel.EmptyStateText, StringComparison.Ordinal);
        Assert.Contains("MP3", viewModel.EmptyStateText, StringComparison.Ordinal);
        Assert.Contains("FLAC", viewModel.EmptyStateText, StringComparison.Ordinal);
    }

    [Fact]
    public void An_untitled_profile_is_called_Untitled()
    {
        Assert.Equal("Untitled", Create(profilePath: null).ProfileName);
    }

    [Theory]
    [InlineData(@"C:\Users\Zoë\Documents\stream board.json", "stream board")]
    [InlineData(@"D:\boards\main.tapdeck.json", "main.tapdeck")]
    [InlineData(@"E:\boards\noextension", "noextension")]
    public void A_loaded_profile_is_named_after_its_file(string path, string expectedName)
    {
        Assert.Equal(expectedName, Create(profilePath: path).ProfileName);
    }

    [Theory]
    [InlineData(0, "No sounds")]
    [InlineData(1, "1 sound")]
    [InlineData(2, "2 sounds")]
    [InlineData(25, "25 sounds")]
    public void Sound_count_text_is_pluralised(int count, string expected)
    {
        Assert.Equal(expected, Create(sounds: count).SoundCountText);
    }

    [Fact]
    public void Profile_summary_combines_name_and_count()
    {
        var viewModel = Create(profilePath: @"C:\boards\main.json", sounds: 3);

        Assert.Equal("main \u00B7 3 sounds", viewModel.ProfileSummary);
    }

    // ---- Startup notice, now a warning -------------------------------------------------------------------------

    [Fact]
    public void A_clean_startup_shows_no_warnings()
    {
        var viewModel = Create();

        Assert.Empty(viewModel.Warnings.Items);
        Assert.False(viewModel.Warnings.HasWarnings);
    }

    [Fact]
    public void A_startup_notice_becomes_a_dismissible_warning()
    {
        var viewModel = Create(notice: "The last profile wasn't found.");

        var warning = Assert.Single(viewModel.Warnings.Items);
        Assert.Equal("startup", warning.Key);
        Assert.Equal("The last profile wasn't found.", warning.Message);
        Assert.True(warning.IsDismissible);
        Assert.False(warning.HasAction);
    }

    [Fact]
    public void A_blank_startup_notice_shows_nothing()
    {
        Assert.Empty(Create(notice: "   ").Warnings.Items);
    }

    [Fact]
    public void Dismissing_the_startup_notice_removes_it()
    {
        var viewModel = Create(notice: "Something happened.");

        viewModel.Warnings.Items[0].DismissCommand.Execute(null);

        Assert.Empty(viewModel.Warnings.Items);
    }

    // ---- Outputs -----------------------------------------------------------------------------------------------

    [Fact]
    public void The_two_selectors_are_the_monitor_and_the_cable()
    {
        var viewModel = Create();

        Assert.Equal(OutputRole.Monitor, viewModel.Monitor.Role);
        Assert.Equal(OutputRole.Cable, viewModel.Cable.Role);
    }

    [Fact]
    public async Task Initializing_brings_up_the_monitor_first_and_then_the_cable_on_the_saved_devices()
    {
        var engine = new FakeAudioEngine();
        engine.Devices.AddRange([new AudioDeviceInfo("A", "Speakers"), new AudioDeviceInfo("C", "CABLE Input")]);
        var viewModel = Create(
            engine: engine,
            settings: new AppSettings { MonitorDeviceId = "A", MonitorDeviceName = "Speakers", CableDeviceId = "C", CableDeviceName = "CABLE Input" });

        await viewModel.InitializeAsync(Ct);

        Assert.Equal(["configure:Monitor:A", "configure:Cable:C"], engine.Calls);
        Assert.Equal("Speakers", viewModel.Monitor.SelectedChoice?.Name);
        Assert.Equal("CABLE Input", viewModel.Cable.SelectedChoice?.Name);
    }

    [Fact]
    public async Task The_selectors_share_one_warnings_list_so_each_output_can_warn_at_once()
    {
        var engine = new FakeAudioEngine();
        var viewModel = Create(notice: "Startup note.", engine: engine);
        await viewModel.InitializeAsync(Ct);

        engine.Raise(new OutputStatus(OutputRole.Monitor, OutputState.Faulted, "A", "Speakers", OutputIssue.DeviceRemoved));
        engine.Raise(new OutputStatus(OutputRole.Cable, OutputState.Faulted, "C", "CABLE Input", OutputIssue.DeviceRemoved));

        Assert.Equal(["startup", "output:Monitor", "output:Cable"], viewModel.Warnings.Items.Select(w => w.Key));
    }

    [Fact]
    public void Constructor_rejects_nulls()
    {
        var state = StartupState.Untitled();
        var session = new SettingsSession(new FakeSettingsStore(), state.Settings);
        var engine = new FakeAudioEngine();
        var dispatcher = new ImmediateDispatcher();

        Assert.Throws<ArgumentNullException>(() => new MainViewModel(null!, engine, session, dispatcher));
        Assert.Throws<ArgumentNullException>(() => new MainViewModel(state, null!, session, dispatcher));
        Assert.Throws<ArgumentNullException>(() => new MainViewModel(state, engine, null!, dispatcher));
        Assert.Throws<ArgumentNullException>(() => new MainViewModel(state, engine, session, null!));
    }
}
