using Tapdeck.App.Services;
using Tapdeck.App.ViewModels;
using Tapdeck.Core.Profiles;
using Tapdeck.Core.Settings;

namespace Tapdeck.App.Tests;

public class MainViewModelTests
{
    private static MainViewModel Create(string? profilePath = null, int sounds = 0, string? notice = null)
    {
        var profile = new Profile
        {
            Sounds = Enumerable.Range(0, sounds)
                .Select(i => new SoundEntry { Id = Guid.NewGuid(), Name = $"Sound {i}" })
                .ToList(),
        };

        return new MainViewModel(new StartupState(new AppSettings(), profile, profilePath, notice));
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

    [Fact]
    public void Startup_notice_is_empty_when_startup_was_clean()
    {
        var viewModel = Create();

        Assert.Equal(string.Empty, viewModel.StartupNotice);
        Assert.False(viewModel.HasStartupNotice);
    }

    [Fact]
    public void Startup_notice_is_exposed_when_present()
    {
        var viewModel = Create(notice: "The last profile wasn't found.");

        Assert.Equal("The last profile wasn't found.", viewModel.StartupNotice);
        Assert.True(viewModel.HasStartupNotice);
    }

    [Fact]
    public void A_null_startup_state_is_rejected()
    {
        Assert.Throws<ArgumentNullException>(() => new MainViewModel(null!));
    }
}
