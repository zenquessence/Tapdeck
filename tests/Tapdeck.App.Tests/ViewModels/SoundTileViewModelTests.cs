using Tapdeck.App.Tests.Fakes;
using Tapdeck.App.ViewModels;
using Tapdeck.Audio;
using Tapdeck.Audio.Clips;
using Tapdeck.Core.Hotkeys;
using Tapdeck.Core.Profiles;

namespace Tapdeck.App.Tests.ViewModels;

public class SoundTileViewModelTests
{
    private static readonly HotkeyGesture Hotkey = new(HotkeyModifiers.Ctrl, "F5");

    private sealed class Fixture
    {
        public FakeAudioEngine Engine { get; } = new();

        public ManualTimeProvider Time { get; } = new();

        public WarningsViewModel Warnings { get; } = new();

        public SoundTileViewModel Tile(
            string path = @"C:\sounds\boom.wav",
            float volume = 0.4f,
            PlaybackMode mode = PlaybackMode.Restart,
            string name = "Boom") =>
            new(
                new SoundEntry { Id = Guid.NewGuid(), Name = name, FilePath = path, Volume = volume, Mode = mode, Hotkey = Hotkey },
                Engine,
                new ImmediateDispatcher(),
                Time,
                Warnings);

        public async Task<SoundTileViewModel> ReadyTileAsync(string path = @"C:\sounds\boom.wav", float volume = 0.4f, PlaybackMode mode = PlaybackMode.Restart)
        {
            var tile = Tile(path, volume, mode);
            await tile.LoadAsync(TestContext.Current.CancellationToken);
            return tile;
        }

        public async Task<SoundTileViewModel> BrokenTileAsync(string path = @"C:\sounds\boom.wav")
        {
            Engine.LoadResult = (_, _) => ClipLoadResult.Failed(ClipLoadFailure.FileNotFound, "The file wasn't found.");
            var tile = Tile(path);
            await tile.LoadAsync(TestContext.Current.CancellationToken);
            Engine.LoadResult = null;
            return tile;
        }
    }

    // ---- Loading and the broken state --------------------------------------------------------------------------

    [Fact]
    public async Task A_new_tile_is_loading_and_becomes_ready_when_the_clip_loads()
    {
        var f = new Fixture();
        var tile = f.Tile();

        Assert.Equal(SoundTileState.Loading, tile.State);
        Assert.True(tile.IsLoading);

        await tile.LoadAsync(TestContext.Current.CancellationToken);

        Assert.Equal(SoundTileState.Ready, tile.State);
        Assert.True(tile.IsReady);
        Assert.Equal(string.Empty, tile.StatusText);
        Assert.Equal((tile.Id, @"C:\sounds\boom.wav"), Assert.Single(f.Engine.Loads));
    }

    [Theory]
    [InlineData(ClipLoadFailure.FileNotFound, "File not found")]
    [InlineData(ClipLoadFailure.UnsupportedOrCorrupt, "Can't read this file")]
    [InlineData(ClipLoadFailure.Unreadable, "File is in use")]
    [InlineData(ClipLoadFailure.OutOfMemory, "Too large to load")]
    public async Task A_failed_load_makes_a_broken_tile_with_a_short_reason_and_a_full_tooltip(ClipLoadFailure failure, string expectedStatus)
    {
        var f = new Fixture();
        f.Engine.LoadResult = (_, _) => ClipLoadResult.Failed(failure, "The full explanation.");
        var tile = f.Tile(@"C:\sounds\boom.wav");

        await tile.LoadAsync(TestContext.Current.CancellationToken);

        Assert.True(tile.IsBroken);
        Assert.Equal(expectedStatus, tile.StatusText);
        Assert.Contains("The full explanation.", tile.ToolTipText, StringComparison.Ordinal);
        Assert.Contains(@"C:\sounds\boom.wav", tile.ToolTipText, StringComparison.Ordinal);
        Assert.Contains("relink", tile.ToolTipText, StringComparison.OrdinalIgnoreCase);
    }

    // ---- Relinking ---------------------------------------------------------------------------------------------

    [Fact]
    public async Task Relinking_fixes_a_broken_tile_and_keeps_its_name_volume_mode_and_hotkey()
    {
        var f = new Fixture();
        var tile = await f.BrokenTileAsync();

        await tile.ReplaceFileCommand.ExecuteAsync([@"C:\new\fresh.mp3"]);

        Assert.True(tile.IsReady);
        Assert.Equal(@"C:\new\fresh.mp3", tile.FilePath);
        Assert.Equal("Boom", tile.Name);
        Assert.Equal(0.4f, tile.Volume);
        Assert.Equal(PlaybackMode.Restart, tile.Mode);
        Assert.Equal(Hotkey, tile.Hotkey);
        Assert.Equal((tile.Id, @"C:\new\fresh.mp3"), f.Engine.Loads[^1]);
    }

    [Fact]
    public async Task A_failed_relink_leaves_a_broken_tile_as_it_was_and_a_good_relink_clears_the_warning()
    {
        var f = new Fixture();
        var tile = await f.BrokenTileAsync(@"C:\old\gone.wav");
        var statusBefore = tile.StatusText;
        f.Engine.LoadResult = (_, _) => ClipLoadResult.Failed(ClipLoadFailure.UnsupportedOrCorrupt, "The file is damaged.");

        await tile.ReplaceFileAsync([@"C:\new\bad.wav"], TestContext.Current.CancellationToken);

        Assert.True(tile.IsBroken);
        Assert.Equal(@"C:\old\gone.wav", tile.FilePath);
        Assert.Equal(statusBefore, tile.StatusText);
        Assert.Contains("The file is damaged.", Assert.Single(f.Warnings.Items).Message, StringComparison.Ordinal);

        f.Engine.LoadResult = null;
        await tile.ReplaceFileAsync([@"C:\new\good.wav"], TestContext.Current.CancellationToken);

        Assert.True(tile.IsReady);
        Assert.Empty(f.Warnings.Items);
    }

    [Fact]
    public async Task A_bad_relink_on_a_ready_tile_keeps_the_old_path_and_state_and_shows_a_dismissible_warning()
    {
        var f = new Fixture();
        var tile = await f.ReadyTileAsync(@"C:\sounds\boom.wav");
        f.Engine.LoadResult = (_, _) => ClipLoadResult.Failed(ClipLoadFailure.Unreadable, "The file is open in another program.");

        await tile.ReplaceFileAsync([@"C:\new\locked.wav"], TestContext.Current.CancellationToken);

        Assert.True(tile.IsReady);
        Assert.Equal(@"C:\sounds\boom.wav", tile.FilePath);
        Assert.Equal("Boom", tile.Name);
        var warning = Assert.Single(f.Warnings.Items);
        Assert.True(warning.IsDismissible);
        Assert.Contains("Boom", warning.Message, StringComparison.Ordinal);
        Assert.Contains("The file is open in another program.", warning.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Relinking_with_only_unsupported_files_makes_no_engine_call_and_warns()
    {
        var f = new Fixture();
        var tile = await f.ReadyTileAsync();
        var loadsBefore = f.Engine.Loads.Count;

        await tile.ReplaceFileAsync([@"C:\new\notes.txt", @"C:\new\cover.png"], TestContext.Current.CancellationToken);

        Assert.Equal(loadsBefore, f.Engine.Loads.Count);
        Assert.True(tile.IsReady);
        Assert.Equal(@"C:\sounds\boom.wav", tile.FilePath);
        Assert.Single(f.Warnings.Items);
    }

    [Fact]
    public async Task Relinking_uses_the_first_supported_file()
    {
        var f = new Fixture();
        var tile = await f.ReadyTileAsync();

        await tile.ReplaceFileAsync([@"C:\new\notes.txt", @"C:\new\first.flac", @"C:\new\second.wav"], TestContext.Current.CancellationToken);

        Assert.Equal((tile.Id, @"C:\new\first.flac"), f.Engine.Loads[^1]);
        Assert.Equal(@"C:\new\first.flac", tile.FilePath);
    }

    // ---- Playing -----------------------------------------------------------------------------------------------

    [Theory]
    [InlineData(PlaybackMode.Overlap, RetriggerMode.Overlap)]
    [InlineData(PlaybackMode.Restart, RetriggerMode.Restart)]
    public async Task Triggering_a_ready_tile_plays_it_with_the_tiles_volume_and_mode(PlaybackMode mode, RetriggerMode expected)
    {
        var f = new Fixture();
        var tile = await f.ReadyTileAsync(volume: 0.4f, mode: mode);

        tile.TriggerCommand.Execute(null);

        Assert.Equal((tile.Id, 0.4f, expected), Assert.Single(f.Engine.Plays));
    }

    [Fact]
    public async Task Triggering_a_loading_or_broken_tile_does_nothing()
    {
        var f = new Fixture();
        var loading = f.Tile();
        var broken = await f.BrokenTileAsync();

        loading.TriggerCommand.Execute(null);
        broken.TriggerCommand.Execute(null);

        Assert.Empty(f.Engine.Plays);
        Assert.False(loading.IsFlashing);
        Assert.False(broken.IsFlashing);
    }

    [Fact]
    public async Task The_flash_sets_then_clears_after_about_150_milliseconds()
    {
        var f = new Fixture();
        var tile = await f.ReadyTileAsync();

        tile.TriggerCommand.Execute(null);
        Assert.True(tile.IsFlashing);

        f.Time.Advance(TimeSpan.FromMilliseconds(149));
        Assert.True(tile.IsFlashing);

        f.Time.Advance(TimeSpan.FromMilliseconds(1));
        Assert.False(tile.IsFlashing);
    }

    [Fact]
    public async Task A_second_trigger_restarts_the_flash()
    {
        var f = new Fixture();
        var tile = await f.ReadyTileAsync();

        tile.TriggerCommand.Execute(null);
        f.Time.Advance(TimeSpan.FromMilliseconds(100));
        tile.TriggerCommand.Execute(null);

        // 200 ms in: the first trigger's 150 ms are over, but the second trigger's are not.
        f.Time.Advance(TimeSpan.FromMilliseconds(100));
        Assert.True(tile.IsFlashing);

        f.Time.Advance(TimeSpan.FromMilliseconds(50));
        Assert.False(tile.IsFlashing);
    }

    [Fact]
    public async Task The_flag_is_cleared_through_the_dispatcher()
    {
        var f = new Fixture();
        var dispatcher = new QueueDispatcher();
        var tile = new SoundTileViewModel(
            new SoundEntry { Id = Guid.NewGuid(), Name = "Boom", FilePath = "boom.wav" },
            f.Engine,
            dispatcher,
            f.Time,
            f.Warnings);
        await tile.LoadAsync(TestContext.Current.CancellationToken);

        tile.TriggerCommand.Execute(null);
        f.Time.Advance(SoundTileViewModel.FlashDuration);

        Assert.True(tile.IsFlashing);
        dispatcher.RunAll();
        Assert.False(tile.IsFlashing);
    }
}
