using Tapdeck.App.Services;
using Tapdeck.App.Tests.Fakes;
using Tapdeck.App.ViewModels;
using Tapdeck.Audio;
using Tapdeck.Audio.Clips;
using Tapdeck.Core.Profiles;

namespace Tapdeck.App.Tests.ViewModels;

/// <summary>The edit panel: changing a tile's name, volume and mode, selecting tiles, and removing them.</summary>
public class EditPanelTests
{
    private static MainViewModel Create(FakeAudioEngine engine)
    {
        var state = StartupState.Untitled();
        var session = new SettingsSession(new FakeSettingsStore(), state.Settings);
        return new MainViewModel(state, engine, session, new ImmediateDispatcher(), new ManualTimeProvider());
    }

    private static async Task<MainViewModel> WithSoundsAsync(FakeAudioEngine engine, params string[] names)
    {
        var viewModel = Create(engine);
        await viewModel.AddFilesAsync(names.Select(name => $@"C:\s\{name}.wav").ToList());
        return viewModel;
    }

    // ---- Editing a tile ----------------------------------------------------------------------------------------

    [Fact]
    public async Task Editing_the_name_volume_and_mode_updates_the_tile()
    {
        var viewModel = await WithSoundsAsync(new FakeAudioEngine(), "boom");
        var tile = Assert.Single(viewModel.Sounds);

        tile.Name = "  Air horn  ";
        tile.VolumePercent = 35;
        tile.SetModeCommand.Execute(PlaybackMode.Restart);

        Assert.Equal("Air horn", tile.Name);
        Assert.Equal(0.35f, tile.Volume);
        Assert.Equal(35d, tile.VolumePercent);
        Assert.Equal(PlaybackMode.Restart, tile.Mode);
        Assert.True(tile.IsRestartMode);
        Assert.False(tile.IsOverlapMode);
    }

    [Fact]
    public async Task A_blank_name_is_refused_and_the_old_name_is_raised_again_for_the_text_box()
    {
        var viewModel = await WithSoundsAsync(new FakeAudioEngine(), "boom");
        var tile = Assert.Single(viewModel.Sounds);
        var changed = new List<string?>();
        tile.PropertyChanged += (_, e) => changed.Add(e.PropertyName);

        tile.Name = "   ";

        Assert.Equal("boom", tile.Name);
        Assert.Contains(nameof(SoundTileViewModel.Name), changed);
    }

    [Fact]
    public async Task Volume_is_clamped_to_zero_to_one_and_the_percent_follows()
    {
        var viewModel = await WithSoundsAsync(new FakeAudioEngine(), "boom");
        var tile = Assert.Single(viewModel.Sounds);
        var changed = new List<string?>();
        tile.PropertyChanged += (_, e) => changed.Add(e.PropertyName);

        tile.Volume = 1.7f;
        Assert.Equal(1f, tile.Volume);
        Assert.Equal(100d, tile.VolumePercent);

        tile.VolumePercent = -5;
        Assert.Equal(0f, tile.Volume);
        Assert.Equal(0d, tile.VolumePercent);
        Assert.Contains(nameof(SoundTileViewModel.VolumePercent), changed);
    }

    [Fact]
    public async Task The_new_volume_and_mode_reach_the_engine_on_the_next_trigger()
    {
        var engine = new FakeAudioEngine();
        var viewModel = await WithSoundsAsync(engine, "boom");
        var tile = Assert.Single(viewModel.Sounds);

        tile.VolumePercent = 35;
        tile.SetModeCommand.Execute(PlaybackMode.Restart);
        tile.TriggerCommand.Execute(null);

        Assert.Equal((tile.Id, 0.35f, RetriggerMode.Restart), Assert.Single(engine.Plays));
    }

    // ---- Selecting ---------------------------------------------------------------------------------------------

    [Fact]
    public async Task Selecting_another_tile_moves_the_panel_to_it_and_only_one_tile_is_selected()
    {
        var viewModel = await WithSoundsAsync(new FakeAudioEngine(), "a", "b");
        var a = viewModel.Sounds[0];
        var b = viewModel.Sounds[1];

        viewModel.SelectSoundCommand.Execute(a);
        Assert.Same(a, viewModel.Selected);
        Assert.True(a.IsSelected);

        viewModel.SelectSoundCommand.Execute(b);
        Assert.Same(b, viewModel.Selected);
        Assert.True(viewModel.HasSelection);
        Assert.False(a.IsSelected);
        Assert.True(b.IsSelected);

        b.Name = "Bee";
        Assert.Equal("a", a.Name);
        Assert.Equal("Bee", b.Name);
    }

    [Fact]
    public async Task Closing_the_panel_clears_the_selection()
    {
        var viewModel = await WithSoundsAsync(new FakeAudioEngine(), "a");
        var a = Assert.Single(viewModel.Sounds);
        viewModel.SelectSoundCommand.Execute(a);

        viewModel.CloseEditCommand.Execute(null);

        Assert.Null(viewModel.Selected);
        Assert.False(viewModel.HasSelection);
        Assert.False(a.IsSelected);
    }

    [Fact]
    public async Task A_removed_tile_cannot_be_selected_again()
    {
        var viewModel = await WithSoundsAsync(new FakeAudioEngine(), "a");
        var a = Assert.Single(viewModel.Sounds);
        viewModel.SelectSoundCommand.Execute(a);
        viewModel.RemoveSelectedCommand.Execute(null);

        viewModel.SelectSoundCommand.Execute(a);

        Assert.False(viewModel.HasSelection);
    }

    // ---- Removing ----------------------------------------------------------------------------------------------

    [Fact]
    public async Task Removing_a_sound_forgets_its_clip_takes_its_tile_off_the_grid_and_closes_the_panel()
    {
        var engine = new FakeAudioEngine();
        var viewModel = await WithSoundsAsync(engine, "a", "b");
        var removed = viewModel.Sounds[0];
        var kept = viewModel.Sounds[1];
        viewModel.SelectSoundCommand.Execute(removed);

        viewModel.RemoveSelectedCommand.Execute(null);

        Assert.Equal(removed.Id, Assert.Single(engine.Removed));
        Assert.Same(kept, Assert.Single(viewModel.Sounds));
        Assert.Null(viewModel.Selected);
        Assert.False(viewModel.HasSelection);
        Assert.False(removed.IsSelected);
    }

    [Fact]
    public async Task Removing_a_sound_while_it_loads_drops_the_clip_that_finishes_loading_afterwards()
    {
        var gate = new TaskCompletionSource();
        var engine = new FakeAudioEngine { LoadGate = gate.Task };
        var viewModel = Create(engine);
        var adding = viewModel.AddFilesAsync([@"C:\s\slow.wav"]);
        var tile = Assert.Single(viewModel.Sounds);
        viewModel.SelectSoundCommand.Execute(tile);

        viewModel.RemoveSelectedCommand.Execute(null);
        gate.SetResult();
        await adding;

        // Once when the sound was removed, and again when the late load stored the clip.
        Assert.Equal(2, engine.Removed.Count(id => id == tile.Id));
        Assert.True(tile.IsLoading);
        Assert.Empty(viewModel.Sounds);
    }

    [Fact]
    public async Task Removing_a_tile_clears_the_warning_about_its_failed_relink()
    {
        var engine = new FakeAudioEngine
        {
            LoadResult = (_, _) => ClipLoadResult.Failed(ClipLoadFailure.FileNotFound, "The file wasn't found."),
        };
        var viewModel = await WithSoundsAsync(engine, "missing");
        var tile = Assert.Single(viewModel.Sounds);
        await tile.ReplaceFileAsync([@"C:\s\other.wav"], TestContext.Current.CancellationToken);
        Assert.Single(viewModel.Warnings.Items);

        viewModel.SelectSoundCommand.Execute(tile);
        viewModel.RemoveSelectedCommand.Execute(null);

        Assert.Empty(viewModel.Warnings.Items);
    }
}
