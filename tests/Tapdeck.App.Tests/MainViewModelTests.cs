using Tapdeck.App.ViewModels;

namespace Tapdeck.App.Tests;

public class MainViewModelTests
{
    [Fact]
    public void Title_is_the_app_name()
    {
        var viewModel = new MainViewModel();

        Assert.Equal("Tapdeck", viewModel.Title);
    }

    [Fact]
    public void Empty_state_names_the_supported_formats()
    {
        var viewModel = new MainViewModel();

        Assert.Contains("WAV", viewModel.EmptyStateText, StringComparison.Ordinal);
        Assert.Contains("MP3", viewModel.EmptyStateText, StringComparison.Ordinal);
        Assert.Contains("FLAC", viewModel.EmptyStateText, StringComparison.Ordinal);
    }
}
