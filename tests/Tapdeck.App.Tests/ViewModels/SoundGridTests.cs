using Tapdeck.App.Services;
using Tapdeck.App.Tests.Fakes;
using Tapdeck.App.ViewModels;
using Tapdeck.Audio;
using Tapdeck.Audio.Clips;
using Tapdeck.Core.Profiles;
using Tapdeck.Core.Settings;

namespace Tapdeck.App.Tests.ViewModels;

/// <summary>The sound grid on the main view model: adding files, skipped files, startup loading and Stop All.</summary>
public class SoundGridTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static MainViewModel Create(FakeAudioEngine engine, int startupSounds = 0)
    {
        var profile = new Profile
        {
            Sounds = Enumerable.Range(0, startupSounds)
                .Select(i => new SoundEntry { Id = Guid.NewGuid(), Name = $"Saved {i}", FilePath = $@"C:\saved\{i}.wav" })
                .ToList(),
        };

        var state = new StartupState(new AppSettings(), profile, ProfilePath: null, Notice: null);
        var session = new SettingsSession(new FakeSettingsStore(), state.Settings);
        return new MainViewModel(state, engine, session, new ImmediateDispatcher(), new ManualTimeProvider());
    }

    [Fact]
    public async Task Adding_files_makes_one_tile_per_supported_file_with_default_names_and_loads_each()
    {
        var engine = new FakeAudioEngine();
        var viewModel = Create(engine);

        await viewModel.AddFilesAsync([@"C:\s\boom.wav", @"C:\s\notes.txt", @"C:\s\Song.MP3", @"C:\s\boom.wav"]);

        // The same file twice makes two tiles.
        Assert.Equal(["boom", "Song", "boom"], viewModel.Sounds.Select(t => t.Name));
        Assert.Equal(3, viewModel.Sounds.Select(t => t.Id).Distinct().Count());
        Assert.All(viewModel.Sounds, t => Assert.Equal(1f, t.Volume));
        Assert.All(viewModel.Sounds, t => Assert.Equal(PlaybackMode.Overlap, t.Mode));
        Assert.Equal(
            viewModel.Sounds.Select(t => (t.Id, (string?)t.FilePath)),
            engine.Loads);
    }

    [Fact]
    public async Task Tiles_appear_at_once_as_loading_and_become_ready_when_the_loads_finish()
    {
        var gate = new TaskCompletionSource();
        var engine = new FakeAudioEngine { LoadGate = gate.Task };
        var viewModel = Create(engine);

        var adding = viewModel.AddFilesAsync([@"C:\s\a.wav", @"C:\s\b.flac"]);

        Assert.Equal(2, viewModel.Sounds.Count);
        Assert.All(viewModel.Sounds, t => Assert.True(t.IsLoading));
        Assert.Equal(2, engine.Loads.Count); // both loads were started without waiting for the first

        gate.SetResult();
        await adding;

        Assert.All(viewModel.Sounds, t => Assert.True(t.IsReady));
    }

    [Fact]
    public async Task Counts_and_summary_update_as_sounds_are_added()
    {
        var viewModel = Create(new FakeAudioEngine());
        var changed = new List<string?>();
        viewModel.PropertyChanged += (_, e) => changed.Add(e.PropertyName);
        Assert.False(viewModel.HasSounds);

        await viewModel.AddFilesAsync([@"C:\s\a.wav", @"C:\s\b.wav"]);

        Assert.True(viewModel.HasSounds);
        Assert.Equal("2 sounds", viewModel.SoundCountText);
        Assert.Equal("Untitled * \u00B7 2 sounds", viewModel.ProfileSummary); // adding files marks the profile dirty
        Assert.Contains(nameof(MainViewModel.HasSounds), changed);
        Assert.Contains(nameof(MainViewModel.SoundCountText), changed);
        Assert.Contains(nameof(MainViewModel.ProfileSummary), changed);
    }

    [Fact]
    public async Task The_add_files_command_adds_the_dropped_paths()
    {
        var viewModel = Create(new FakeAudioEngine());

        await viewModel.AddFilesCommand.ExecuteAsync([@"C:\s\a.wav"]);

        Assert.Equal("a", Assert.Single(viewModel.Sounds).Name);
    }

    [Fact]
    public async Task Unsupported_files_give_one_dismissible_warning_and_a_clean_drop_clears_it()
    {
        var engine = new FakeAudioEngine();
        var viewModel = Create(engine);

        await viewModel.AddFilesAsync([@"C:\s\a.txt", @"C:\s\b.png", @"C:\s\c.zip", @"C:\s\d.doc", @"C:\s\ok.wav"]);

        var warning = Assert.Single(viewModel.Warnings.Items);
        Assert.Equal("files-skipped", warning.Key);
        Assert.True(warning.IsDismissible);
        Assert.Contains("a.txt", warning.Message, StringComparison.Ordinal);
        Assert.Contains("b.png", warning.Message, StringComparison.Ordinal);
        Assert.Contains("c.zip", warning.Message, StringComparison.Ordinal);
        Assert.DoesNotContain("d.doc", warning.Message, StringComparison.Ordinal);
        Assert.Contains("4 files", warning.Message, StringComparison.Ordinal);
        Assert.Contains("1 more", warning.Message, StringComparison.Ordinal);
        Assert.Equal("ok", Assert.Single(viewModel.Sounds).Name);

        await viewModel.AddFilesAsync([@"C:\s\fine.flac"]);

        Assert.Empty(viewModel.Warnings.Items);
        Assert.Equal(2, viewModel.Sounds.Count);
    }

    [Fact]
    public async Task A_second_drop_with_skipped_files_replaces_the_warning_instead_of_adding_another()
    {
        var viewModel = Create(new FakeAudioEngine());

        await viewModel.AddFilesAsync([@"C:\s\a.txt"]);
        await viewModel.AddFilesAsync([@"C:\s\b.png"]);

        var warning = Assert.Single(viewModel.Warnings.Items);
        Assert.Contains("b.png", warning.Message, StringComparison.Ordinal);
        Assert.Empty(viewModel.Sounds);
    }

    [Fact]
    public async Task A_failed_load_leaves_a_broken_tile_in_the_grid()
    {
        var engine = new FakeAudioEngine
        {
            LoadResult = (_, _) => ClipLoadResult.Failed(ClipLoadFailure.FileNotFound, "The file wasn't found."),
        };
        var viewModel = Create(engine);

        await viewModel.AddFilesAsync([@"C:\s\missing.wav"]);

        var tile = Assert.Single(viewModel.Sounds);
        Assert.True(tile.IsBroken);
        Assert.Equal("File not found", tile.StatusText);
    }

    [Fact]
    public void Stop_All_calls_the_engine()
    {
        var engine = new FakeAudioEngine();
        var viewModel = Create(engine);

        viewModel.StopAllCommand.Execute(null);

        Assert.Equal(1, engine.StopAllCount);
    }

    [Fact]
    public async Task Startup_tiles_start_loading_and_load_in_InitializeAsync_after_both_outputs_are_up()
    {
        var engine = new FakeAudioEngine();
        var viewModel = Create(engine, startupSounds: 2);

        Assert.Equal(2, viewModel.Sounds.Count);
        Assert.All(viewModel.Sounds, t => Assert.True(t.IsLoading));
        Assert.Empty(engine.Loads);
        Assert.Equal("2 sounds", viewModel.SoundCountText);

        await viewModel.InitializeAsync(Ct);

        Assert.All(viewModel.Sounds, t => Assert.True(t.IsReady));
        var calls = engine.Calls;
        Assert.Equal(["configure:Monitor:(null)", "configure:Cable:(null)"], calls.Take(2));
        Assert.Equal([@"load:C:\saved\0.wav", @"load:C:\saved\1.wav"], calls.Skip(2).Order(StringComparer.Ordinal));
    }
}
