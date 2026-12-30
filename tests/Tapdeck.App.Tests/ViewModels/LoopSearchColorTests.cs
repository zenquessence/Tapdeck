using System.IO;
using Tapdeck.App.Services;
using Tapdeck.App.Tests.Fakes;
using Tapdeck.App.ViewModels;
using Tapdeck.Audio;
using Tapdeck.Core.Profiles;

namespace Tapdeck.App.Tests.ViewModels;

/// <summary>Loop mode on a tile, the search box, and tile colours.</summary>
public class LoopSearchColorTests
{
    private static async Task<MainViewModel> WithSoundsAsync(FakeAudioEngine engine, params string[] names)
    {
        var state = StartupState.Untitled();
        var viewModel = new MainViewModel(
            state,
            engine,
            new SettingsSession(new FakeSettingsStore(), state.Settings),
            new ImmediateDispatcher(),
            new ManualTimeProvider());
        await viewModel.AddFilesAsync(names.Select(name => $@"C:\s\{name}.wav").ToList());
        return viewModel;
    }

    private static string[] Shown(MainViewModel viewModel) =>
        viewModel.Sounds.Where(tile => !tile.IsFilteredOut).Select(tile => tile.Name).ToArray();

    // ---- Loop --------------------------------------------------------------------------------------------------

    [Fact]
    public async Task A_loop_tile_says_so_while_it_loops_and_the_next_trigger_ends_it()
    {
        var engine = new FakeAudioEngine();
        var viewModel = await WithSoundsAsync(engine, "rain");
        var tile = Assert.Single(viewModel.Sounds);
        tile.SetModeCommand.Execute(PlaybackMode.Loop);
        Assert.True(tile.IsLoopMode);

        tile.TriggerCommand.Execute(null);
        Assert.Equal(RetriggerMode.Loop, Assert.Single(engine.Plays).Mode);
        Assert.True(tile.IsLooping);
        Assert.Equal("Looping", tile.StatusText);

        tile.TriggerCommand.Execute(null);
        Assert.False(tile.IsLooping);
        Assert.Equal(string.Empty, tile.StatusText);
    }

    [Fact]
    public async Task Stop_all_clears_the_looping_mark()
    {
        var viewModel = await WithSoundsAsync(new FakeAudioEngine(), "rain");
        var tile = Assert.Single(viewModel.Sounds);
        tile.Mode = PlaybackMode.Loop;
        tile.TriggerCommand.Execute(null);

        viewModel.StopAllCommand.Execute(null);

        Assert.False(tile.IsLooping);
    }

    [Fact]
    public async Task A_device_that_stops_clears_the_looping_mark()
    {
        var engine = new FakeAudioEngine();
        var viewModel = await WithSoundsAsync(engine, "rain");
        var tile = Assert.Single(viewModel.Sounds);
        tile.Mode = PlaybackMode.Loop;
        tile.TriggerCommand.Execute(null);

        engine.Loops.Clear();
        engine.Raise(new OutputStatus(OutputRole.Monitor, OutputState.Faulted, "A", "Speakers", OutputIssue.DeviceRemoved));

        Assert.False(tile.IsLooping);
    }

    // ---- Search ------------------------------------------------------------------------------------------------

    [Fact]
    public async Task Search_shows_only_names_that_contain_the_text_whatever_the_case()
    {
        var viewModel = await WithSoundsAsync(new FakeAudioEngine(), "Air horn", "Drum roll", "Horn section");

        viewModel.FilterText = " HORN ";
        Assert.Equal(["Air horn", "Horn section"], Shown(viewModel));
        Assert.False(viewModel.HasNoMatches);

        viewModel.FilterText = "piano";
        Assert.Empty(Shown(viewModel));
        Assert.True(viewModel.HasNoMatches);
        Assert.Equal("No sounds match \"piano\"", viewModel.NoMatchesText);

        viewModel.ClearFilterCommand.Execute(null);
        Assert.Equal(3, Shown(viewModel).Length);
        Assert.False(viewModel.HasFilter);
    }

    [Fact]
    public async Task Search_does_not_change_the_board_and_new_sounds_end_it()
    {
        var viewModel = await WithSoundsAsync(new FakeAudioEngine(), "Air horn", "Drum roll");
        var tile = viewModel.Sounds[0];
        viewModel.FilterText = "drum";

        tile.Name = "Drums"; // stays hidden until the text changes, and more important, nothing jumps while typing a name
        Assert.Equal(2, viewModel.Sounds.Count);

        await viewModel.AddFilesAsync([@"C:\s\bell.wav"]);
        Assert.Equal(string.Empty, viewModel.FilterText);
        Assert.Equal(3, Shown(viewModel).Length);
    }

    [Fact]
    public async Task Escape_closes_the_edit_panel_first_and_then_clears_the_search()
    {
        var viewModel = await WithSoundsAsync(new FakeAudioEngine(), "Air horn");
        viewModel.FilterText = "air";
        viewModel.SelectSoundCommand.Execute(viewModel.Sounds[0]);

        viewModel.CloseEditCommand.Execute(null);
        Assert.False(viewModel.HasSelection);
        Assert.Equal("air", viewModel.FilterText);

        viewModel.CloseEditCommand.Execute(null);
        Assert.Equal(string.Empty, viewModel.FilterText);
    }

    // ---- Colour ------------------------------------------------------------------------------------------------

    [Fact]
    public async Task Color_and_loop_mode_are_saved_and_opened_again()
    {
        var path = Path.Combine(Path.GetTempPath(), $"tapdeck-{Guid.NewGuid():N}.json");
        try
        {
            var entry = new SoundEntry { Id = Guid.NewGuid(), Name = "Rain", FilePath = @"C:\s\rain.wav" };
            var state = StartupState.Untitled() with { ProfilePath = path, Profile = new Profile { Sounds = [entry] } };
            var store = new ProfileStore();
            var viewModel = new MainViewModel(
                state,
                new FakeAudioEngine(),
                new SettingsSession(new FakeSettingsStore(), state.Settings),
                new ImmediateDispatcher(),
                new ManualTimeProvider(),
                profileStore: store,
                dialogs: new FakeDialogService());

            var tile = Assert.Single(viewModel.Sounds);
            tile.Color = TileColor.Green;
            tile.Mode = PlaybackMode.Loop;
            Assert.True(viewModel.IsDirty);
            Assert.True(await viewModel.SaveAsync());

            var saved = Assert.Single((await store.LoadAsync(path, TestContext.Current.CancellationToken)).Sounds);
            Assert.Equal(TileColor.Green, saved.Color);
            Assert.Equal(PlaybackMode.Loop, saved.Mode);
        }
        finally
        {
            File.Delete(path);
        }
    }
}
