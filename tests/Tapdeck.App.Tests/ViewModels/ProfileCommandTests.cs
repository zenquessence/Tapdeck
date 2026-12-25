using System.IO;
using Tapdeck.App.Services;
using Tapdeck.App.Tests.Fakes;
using Tapdeck.App.ViewModels;
using Tapdeck.Audio;
using Tapdeck.Core.Hotkeys;
using Tapdeck.Core.Profiles;
using Tapdeck.Core.Settings;

namespace Tapdeck.App.Tests.ViewModels;

/// <summary>Profile commands, the dirty flag and closing: New, Open, Save, Save As and the unsaved-changes prompt.</summary>
public class ProfileCommandTests
{
    private const uint VkF5 = 0x74;
    private const uint VkF6 = 0x75;
    private const string BoardPath = @"C:\boards\main.json";
    private const string OtherPath = @"C:\boards\other.json";

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private sealed record Board(
        MainViewModel ViewModel,
        FakeAudioEngine Engine,
        FakeProfileStore Profiles,
        FakeSettingsStore Settings,
        FakeDialogService Dialogs,
        FakeHotkeyNative Native);

    private static SoundEntry Entry(string name, HotkeyGesture? hotkey = null) => new()
    {
        Id = Guid.NewGuid(),
        Name = name,
        FilePath = $@"C:\s\{name}.wav",
        Volume = 0.5f,
        Mode = PlaybackMode.Restart,
        Hotkey = hotkey,
    };

    private static HotkeyGesture F(int n) => new(HotkeyModifiers.None, $"F{n}");

    private static async Task<Board> StartAsync(string? path = BoardPath, params SoundEntry[] sounds)
    {
        var native = new FakeHotkeyNative();
        var engine = new FakeAudioEngine();
        var profiles = new FakeProfileStore();
        var settingsStore = new FakeSettingsStore();
        var dialogs = new FakeDialogService();
        var profile = new Profile { Sounds = sounds.ToList() };
        var state = new StartupState(new AppSettings { LastProfilePath = path }, profile, path, null);
        var viewModel = new MainViewModel(
            state,
            engine,
            new SettingsSession(settingsStore, state.Settings),
            new ImmediateDispatcher(),
            new ManualTimeProvider(),
            new HotkeyService(native),
            profiles,
            dialogs);
        await viewModel.InitializeAsync(Ct);
        return new Board(viewModel, engine, profiles, settingsStore, dialogs, native);
    }

    // ---- Dirty flag --------------------------------------------------------------------------------------------

    [Fact]
    public async Task A_freshly_opened_profile_is_not_dirty()
    {
        var board = await StartAsync(BoardPath, Entry("Kick"));

        Assert.False(board.ViewModel.IsDirty);
        Assert.Equal("main \u00B7 1 sound", board.ViewModel.ProfileSummary);
    }

    public static TheoryData<string> Edits() => new() { "add", "remove", "rename", "volume", "mode", "hotkey" };

    [Theory]
    [MemberData(nameof(Edits))]
    public async Task Every_kind_of_edit_marks_the_profile_dirty(string edit)
    {
        var board = await StartAsync(BoardPath, Entry("Kick"));
        var tile = board.ViewModel.Sounds[0];

        switch (edit)
        {
            case "add":
                await board.ViewModel.AddFilesAsync([@"C:\s\new.wav"]);
                break;
            case "remove":
                board.ViewModel.SelectSoundCommand.Execute(tile);
                board.ViewModel.RemoveSelectedCommand.Execute(null);
                break;
            case "rename":
                tile.Name = "Snare";
                break;
            case "volume":
                tile.Volume = 0.8f;
                break;
            case "mode":
                tile.Mode = PlaybackMode.Overlap;
                break;
            case "hotkey":
                tile.Hotkey = F(7);
                break;
        }

        Assert.True(board.ViewModel.IsDirty);
        Assert.Contains(" * ", board.ViewModel.ProfileSummary, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Save_As_writes_absolute_paths_and_current_ids_and_clears_the_dirty_flag()
    {
        var kick = Entry("Kick", F(5));
        var board = await StartAsync(BoardPath, kick);
        board.ViewModel.Sounds[0].Name = "Big kick";
        board.Dialogs.SavePath = OtherPath;

        var saved = await board.ViewModel.SaveAsAsync();

        Assert.True(saved);
        Assert.False(board.ViewModel.IsDirty);
        Assert.Equal("other", board.ViewModel.ProfileName);
        var (path, profile) = Assert.Single(board.Profiles.Saved);
        Assert.Equal(OtherPath, path);
        var entry = Assert.Single(profile.Sounds);
        Assert.Equal(kick.Id, entry.Id);
        Assert.Equal("Big kick", entry.Name);
        Assert.Equal(kick.FilePath, entry.FilePath);
        Assert.True(Path.IsPathRooted(entry.FilePath));
        Assert.Equal(0.5f, entry.Volume);
        Assert.Equal(PlaybackMode.Restart, entry.Mode);
        Assert.Equal(F(5), entry.Hotkey);
    }

    [Fact]
    public async Task Save_writes_to_the_open_file_without_asking_where()
    {
        var board = await StartAsync(BoardPath, Entry("Kick"));
        board.ViewModel.Sounds[0].Volume = 0.2f;

        Assert.True(await board.ViewModel.SaveAsync());

        Assert.Equal(0, board.Dialogs.SavePrompts);
        Assert.Equal(BoardPath, Assert.Single(board.Profiles.Saved).Path);
        Assert.False(board.ViewModel.IsDirty);
    }

    [Fact]
    public async Task Save_on_an_untitled_profile_asks_where_and_remembers_the_file()
    {
        var board = await StartAsync(path: null);
        await board.ViewModel.AddFilesAsync([@"C:\s\a.wav"]);
        board.Dialogs.SavePath = OtherPath;

        Assert.True(await board.ViewModel.SaveAsync());

        Assert.Equal(1, board.Dialogs.SavePrompts);
        Assert.Equal(OtherPath, board.Settings.Saved[^1].LastProfilePath);
    }

    [Fact]
    public async Task Cancelling_the_save_dialog_saves_nothing_and_keeps_the_changes()
    {
        var board = await StartAsync(path: null);
        await board.ViewModel.AddFilesAsync([@"C:\s\a.wav"]);
        board.Dialogs.SavePath = null;

        Assert.False(await board.ViewModel.SaveAsync());

        Assert.Empty(board.Profiles.Saved);
        Assert.True(board.ViewModel.IsDirty);
    }

    [Fact]
    public async Task A_failed_save_warns_and_leaves_the_profile_dirty()
    {
        var board = await StartAsync(BoardPath, Entry("Kick"));
        board.ViewModel.Sounds[0].Volume = 0.2f;
        board.Profiles.ThrowOnSave = new IOException("disk full");

        Assert.False(await board.ViewModel.SaveAsync());

        Assert.True(board.ViewModel.IsDirty);
        Assert.Contains("disk full", Assert.Single(board.ViewModel.Warnings.Items).Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Save_As_stores_the_path_as_the_last_profile()
    {
        var board = await StartAsync(BoardPath, Entry("Kick"));
        board.Dialogs.SavePath = OtherPath;

        await board.ViewModel.SaveAsAsync();

        Assert.Equal(OtherPath, board.Settings.Saved[^1].LastProfilePath);
    }

    // ---- Open --------------------------------------------------------------------------------------------------

    [Fact]
    public async Task Open_with_unsaved_changes_prompts_and_Cancel_aborts()
    {
        var board = await StartAsync(BoardPath, Entry("Kick"));
        board.ViewModel.Sounds[0].Volume = 0.2f;
        board.Dialogs.Choice = UnsavedChoice.Cancel;
        board.Dialogs.OpenPath = OtherPath;

        var opened = await board.ViewModel.OpenProfileAsync();

        Assert.False(opened);
        Assert.Equal(1, board.Dialogs.UnsavedPrompts);
        Assert.Equal(0, board.Dialogs.OpenPrompts);
        Assert.Empty(board.Profiles.LoadedPaths);
        Assert.Equal("main", board.ViewModel.ProfileName);
        Assert.Single(board.ViewModel.Sounds);
        Assert.True(board.ViewModel.IsDirty);
    }

    [Fact]
    public async Task Open_without_changes_does_not_prompt()
    {
        var board = await StartAsync(BoardPath, Entry("Kick"));
        board.Profiles.Add(OtherPath, new Profile { Sounds = [Entry("Snare")] });
        board.Dialogs.OpenPath = OtherPath;

        Assert.True(await board.ViewModel.OpenProfileAsync());

        Assert.Equal(0, board.Dialogs.UnsavedPrompts);
    }

    [Fact]
    public async Task Open_with_Save_chosen_saves_the_old_profile_first()
    {
        var board = await StartAsync(BoardPath, Entry("Kick"));
        board.ViewModel.Sounds[0].Volume = 0.2f;
        board.Dialogs.Choice = UnsavedChoice.Save;
        board.Profiles.Add(OtherPath, new Profile());
        board.Dialogs.OpenPath = OtherPath;

        Assert.True(await board.ViewModel.OpenProfileAsync());

        Assert.Equal(BoardPath, Assert.Single(board.Profiles.Saved).Path);
        Assert.Equal("other", board.ViewModel.ProfileName);
    }

    [Fact]
    public async Task Open_with_Dont_Save_chosen_discards_the_changes()
    {
        var board = await StartAsync(BoardPath, Entry("Kick"));
        board.ViewModel.Sounds[0].Volume = 0.2f;
        board.Dialogs.Choice = UnsavedChoice.DontSave;
        board.Profiles.Add(OtherPath, new Profile());
        board.Dialogs.OpenPath = OtherPath;

        Assert.True(await board.ViewModel.OpenProfileAsync());

        Assert.Empty(board.Profiles.Saved);
        Assert.Empty(board.ViewModel.Sounds);
    }

    [Fact]
    public async Task Open_swaps_the_clips_and_the_hotkeys()
    {
        var oldSound = Entry("Kick", F(5));
        var newSound = Entry("Snare", F(6));
        var board = await StartAsync(BoardPath, oldSound);
        board.Profiles.Add(OtherPath, new Profile { Sounds = [newSound] });
        board.Dialogs.OpenPath = OtherPath;

        Assert.True(await board.ViewModel.OpenProfileAsync());

        Assert.Equal(1, board.Engine.StopAllCount);
        Assert.Contains(oldSound.Id, board.Engine.Removed);
        var tile = Assert.Single(board.ViewModel.Sounds);
        Assert.Equal(newSound.Id, tile.Id);
        Assert.True(tile.IsReady);
        Assert.Contains((newSound.Id, newSound.FilePath), board.Engine.Loads.Select(l => (l.Id, l.Path!)));
        Assert.Equal([(0u, VkF6)], board.Native.Active);
        Assert.DoesNotContain((0u, VkF5), board.Native.Active);
        Assert.False(board.ViewModel.IsDirty);
        Assert.Equal("other", board.ViewModel.ProfileName);
    }

    [Fact]
    public async Task Open_stores_the_path_as_the_last_profile()
    {
        var board = await StartAsync(path: null);
        board.Profiles.Add(OtherPath, new Profile());

        Assert.True(await board.ViewModel.OpenProfileAsync(OtherPath));

        Assert.Equal(OtherPath, board.Settings.Saved[^1].LastProfilePath);
    }

    [Fact]
    public async Task A_bad_file_leaves_the_session_unchanged_and_warns()
    {
        var kick = Entry("Kick", F(5));
        var board = await StartAsync(BoardPath, kick);
        board.Profiles.AddFailure(
            OtherPath,
            new ProfileFormatException(ProfileFormatError.Corrupt, OtherPath, "'other.json' isn't a valid Tapdeck profile."));
        board.Dialogs.OpenPath = OtherPath;

        Assert.False(await board.ViewModel.OpenProfileAsync());

        Assert.Equal("main", board.ViewModel.ProfileName);
        Assert.Equal(kick.Id, Assert.Single(board.ViewModel.Sounds).Id);
        Assert.Equal(0, board.Engine.StopAllCount);
        Assert.Empty(board.Engine.Removed);
        Assert.Equal([(0u, VkF5)], board.Native.Active);
        Assert.Empty(board.Settings.Saved);
        Assert.Contains("isn't a valid Tapdeck profile", Assert.Single(board.ViewModel.Warnings.Items).Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_missing_file_is_reported_without_changing_anything()
    {
        var board = await StartAsync(BoardPath, Entry("Kick"));

        Assert.False(await board.ViewModel.OpenProfileAsync(@"C:\boards\gone.json"));

        Assert.Single(board.ViewModel.Sounds);
        Assert.Contains("gone.json", Assert.Single(board.ViewModel.Warnings.Items).Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Cancelling_the_open_dialog_changes_nothing()
    {
        var board = await StartAsync(BoardPath, Entry("Kick"));
        board.Dialogs.OpenPath = null;

        Assert.False(await board.ViewModel.OpenProfileAsync());

        Assert.Single(board.ViewModel.Sounds);
        Assert.Empty(board.Profiles.LoadedPaths);
    }

    // ---- New ---------------------------------------------------------------------------------------------------

    [Fact]
    public async Task New_after_the_prompt_starts_an_empty_untitled_profile()
    {
        var kick = Entry("Kick", F(5));
        var board = await StartAsync(BoardPath, kick);
        board.ViewModel.Sounds[0].Volume = 0.2f;
        board.Dialogs.Choice = UnsavedChoice.DontSave;

        Assert.True(await board.ViewModel.NewProfileAsync());

        Assert.Equal(1, board.Dialogs.UnsavedPrompts);
        Assert.Empty(board.ViewModel.Sounds);
        Assert.Equal("Untitled", board.ViewModel.ProfileName);
        Assert.False(board.ViewModel.IsDirty);
        Assert.Contains(kick.Id, board.Engine.Removed);
        Assert.Empty(board.Native.Active);
        Assert.Null(board.Settings.Saved[^1].LastProfilePath);
    }

    [Fact]
    public async Task New_with_Cancel_keeps_the_board()
    {
        var board = await StartAsync(BoardPath, Entry("Kick"));
        board.ViewModel.Sounds[0].Volume = 0.2f;
        board.Dialogs.Choice = UnsavedChoice.Cancel;

        Assert.False(await board.ViewModel.NewProfileAsync());

        Assert.Single(board.ViewModel.Sounds);
        Assert.Equal("main", board.ViewModel.ProfileName);
    }

    // ---- Closing -----------------------------------------------------------------------------------------------

    [Fact]
    public async Task Closing_a_clean_profile_does_not_prompt()
    {
        var board = await StartAsync(BoardPath, Entry("Kick"));

        Assert.True(await board.ViewModel.ConfirmCloseAsync());

        Assert.Equal(0, board.Dialogs.UnsavedPrompts);
    }

    [Theory]
    [InlineData(UnsavedChoice.Cancel, false)]
    [InlineData(UnsavedChoice.DontSave, true)]
    [InlineData(UnsavedChoice.Save, true)]
    public async Task Closing_with_unsaved_changes_follows_the_choice(UnsavedChoice choice, bool mayClose)
    {
        var board = await StartAsync(BoardPath, Entry("Kick"));
        board.ViewModel.Sounds[0].Volume = 0.2f;
        board.Dialogs.Choice = choice;

        Assert.Equal(mayClose, await board.ViewModel.ConfirmCloseAsync());

        Assert.Equal(1, board.Dialogs.UnsavedPrompts);
        Assert.Equal(choice == UnsavedChoice.Save ? 1 : 0, board.Profiles.Saved.Count);
    }

    [Fact]
    public async Task Closing_stays_open_when_the_save_fails()
    {
        var board = await StartAsync(BoardPath, Entry("Kick"));
        board.ViewModel.Sounds[0].Volume = 0.2f;
        board.Dialogs.Choice = UnsavedChoice.Save;
        board.Profiles.ThrowOnSave = new IOException("locked");

        Assert.False(await board.ViewModel.ConfirmCloseAsync());
    }
}
