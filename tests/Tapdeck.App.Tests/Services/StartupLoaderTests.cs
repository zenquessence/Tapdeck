using System.IO;
using Tapdeck.App.Services;
using Tapdeck.App.Tests.Fakes;
using Tapdeck.Core.Profiles;
using Tapdeck.Core.Settings;

namespace Tapdeck.App.Tests.Services;

public class StartupLoaderTests
{
    private const string LastPath = @"C:\boards\main.json";

    private readonly FakeSettingsStore _settings = new();
    private readonly FakeProfileStore _profiles = new();

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private StartupLoader Create() => new(_settings, _profiles);

    [Fact]
    public async Task No_last_profile_starts_untitled_without_a_notice_and_without_touching_the_profile_store()
    {
        var state = await Create().LoadAsync(Ct);

        Assert.Null(state.ProfilePath);
        Assert.Empty(state.Profile.Sounds);
        Assert.Null(state.Notice);
        Assert.Empty(_profiles.LoadedPaths);
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    public async Task A_blank_last_profile_path_counts_as_none(string path)
    {
        _settings.Settings = new AppSettings { LastProfilePath = path };

        var state = await Create().LoadAsync(Ct);

        Assert.Null(state.ProfilePath);
        Assert.Null(state.Notice);
        Assert.Empty(_profiles.LoadedPaths);
    }

    [Fact]
    public async Task A_valid_last_profile_is_loaded_with_its_path_and_the_settings_are_kept()
    {
        var profile = new Profile { Sounds = [new SoundEntry { Id = Guid.NewGuid(), Name = "Airhorn" }] };
        _settings.Settings = new AppSettings { LastProfilePath = LastPath, CableDeviceId = "cable" };
        _profiles.Add(LastPath, profile);

        var state = await Create().LoadAsync(Ct);

        Assert.Same(profile, state.Profile);
        Assert.Equal(LastPath, state.ProfilePath);
        Assert.Equal("cable", state.Settings.CableDeviceId);
        Assert.Null(state.Notice);
        Assert.Equal([LastPath], _profiles.LoadedPaths);
    }

    [Fact]
    public async Task A_missing_last_profile_starts_untitled_with_a_notice_naming_the_file()
    {
        _settings.Settings = new AppSettings { LastProfilePath = LastPath, MonitorDeviceId = "monitor" };

        var state = await Create().LoadAsync(Ct);

        Assert.Null(state.ProfilePath);
        Assert.Empty(state.Profile.Sounds);
        Assert.Contains(LastPath, state.Notice, StringComparison.Ordinal);
        Assert.Contains("wasn't found", state.Notice, StringComparison.Ordinal);
        Assert.Equal("monitor", state.Settings.MonitorDeviceId); // other settings still apply
    }

    [Fact]
    public async Task A_missing_folder_is_treated_like_a_missing_file()
    {
        _settings.Settings = new AppSettings { LastProfilePath = LastPath };
        _profiles.AddFailure(LastPath, new DirectoryNotFoundException("gone"));

        var state = await Create().LoadAsync(Ct);

        Assert.Null(state.ProfilePath);
        Assert.Contains("wasn't found", state.Notice, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_damaged_last_profile_starts_untitled_and_shows_the_format_error_message()
    {
        _settings.Settings = new AppSettings { LastProfilePath = LastPath };
        _profiles.AddFailure(
            LastPath,
            new ProfileFormatException(ProfileFormatError.Corrupt, LastPath, "'main.json' isn't a valid Tapdeck profile."));

        var state = await Create().LoadAsync(Ct);

        Assert.Null(state.ProfilePath);
        Assert.Empty(state.Profile.Sounds);
        Assert.Equal("'main.json' isn't a valid Tapdeck profile.", state.Notice);
    }

    [Fact]
    public async Task A_last_profile_from_a_newer_version_starts_untitled_with_the_version_message()
    {
        _settings.Settings = new AppSettings { LastProfilePath = LastPath };
        _profiles.AddFailure(
            LastPath,
            new ProfileFormatException(ProfileFormatError.NewerVersion, LastPath, "'main.json' was saved by a newer version of Tapdeck."));

        var state = await Create().LoadAsync(Ct);

        Assert.Null(state.ProfilePath);
        Assert.Contains("newer version", state.Notice, StringComparison.Ordinal);
    }

    [Theory]
    [MemberData(nameof(UnreadableFileExceptions))]
    public async Task An_unreadable_last_profile_starts_untitled_with_a_notice(Exception failure)
    {
        _settings.Settings = new AppSettings { LastProfilePath = LastPath };
        _profiles.AddFailure(LastPath, failure);

        var state = await Create().LoadAsync(Ct);

        Assert.Null(state.ProfilePath);
        Assert.Contains("couldn't be read", state.Notice, StringComparison.Ordinal);
        Assert.Contains(LastPath, state.Notice, StringComparison.Ordinal);
    }

    public static TheoryData<Exception> UnreadableFileExceptions() => new()
    {
        new IOException("sharing violation"),
        new UnauthorizedAccessException("access denied"),
    };

    [Theory]
    [MemberData(nameof(UnreadableFileExceptions))]
    public async Task Unreadable_settings_start_untitled_with_defaults_and_a_notice(Exception failure)
    {
        _settings.ThrowOnLoad = failure;

        var state = await Create().LoadAsync(Ct);

        Assert.Equal(new AppSettings(), state.Settings);
        Assert.Null(state.ProfilePath);
        Assert.Contains("Settings could not be read", state.Notice, StringComparison.Ordinal);
        Assert.Empty(_profiles.LoadedPaths);
    }

    // ---- Settings warnings (damaged or empty settings.json) ----------------------------------------------------

    private const string DamagedWarning =
        "settings.json was damaged, so Tapdeck is using default settings. " +
        "The damaged file was saved as settings.json.bak in the same folder.";

    [Fact]
    public async Task A_settings_warning_is_shown_as_the_startup_notice_and_defaults_are_used()
    {
        _settings.Settings = new AppSettings();
        _settings.Warning = DamagedWarning;

        var state = await Create().LoadAsync(Ct);

        Assert.Equal(DamagedWarning, state.Notice);
        Assert.Equal(new AppSettings(), state.Settings);
        Assert.Null(state.ProfilePath);
        Assert.Empty(state.Profile.Sounds);
        Assert.Empty(_profiles.LoadedPaths);
    }

    [Fact]
    public async Task A_settings_warning_does_not_stop_a_profile_from_loading()
    {
        var profile = new Profile { Sounds = [new SoundEntry { Id = Guid.NewGuid(), Name = "Airhorn" }] };
        _settings.Settings = new AppSettings { LastProfilePath = LastPath };
        _settings.Warning = DamagedWarning;
        _profiles.Add(LastPath, profile);

        var state = await Create().LoadAsync(Ct);

        Assert.Same(profile, state.Profile);
        Assert.Equal(LastPath, state.ProfilePath);
        Assert.Equal(DamagedWarning, state.Notice);
    }

    [Fact]
    public async Task A_settings_warning_and_a_profile_problem_are_both_shown()
    {
        _settings.Settings = new AppSettings { LastProfilePath = LastPath };
        _settings.Warning = DamagedWarning;

        var state = await Create().LoadAsync(Ct);

        Assert.StartsWith(DamagedWarning, state.Notice, StringComparison.Ordinal);
        Assert.Contains("wasn't found", state.Notice, StringComparison.Ordinal);
    }

    [Fact]
    public async Task No_warning_means_no_notice()
    {
        _settings.Warning = null;

        var state = await Create().LoadAsync(Ct);

        Assert.Null(state.Notice);
    }

    [Fact]
    public async Task Unexpected_exceptions_are_not_swallowed()
    {
        _settings.Settings = new AppSettings { LastProfilePath = LastPath };
        _profiles.AddFailure(LastPath, new InvalidOperationException("bug"));

        await Assert.ThrowsAsync<InvalidOperationException>(() => Create().LoadAsync(Ct));
    }

    [Fact]
    public void Constructor_rejects_null_stores()
    {
        Assert.Throws<ArgumentNullException>(() => new StartupLoader(null!, _profiles));
        Assert.Throws<ArgumentNullException>(() => new StartupLoader(_settings, null!));
    }
}
