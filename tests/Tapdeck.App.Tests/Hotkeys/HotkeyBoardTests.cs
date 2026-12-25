using Tapdeck.App.Services;
using Tapdeck.App.Tests.Fakes;
using Tapdeck.App.ViewModels;
using Tapdeck.Core.Hotkeys;
using Tapdeck.Core.Profiles;
using Tapdeck.Core.Settings;

namespace Tapdeck.App.Tests.Hotkeys;

/// <summary>The main view model with a real <see cref="HotkeyService"/> on a fake Windows: warnings, pressing, saving, capture.</summary>
public class HotkeyBoardTests
{
    private const uint VkF5 = 0x74;
    private const uint VkF6 = 0x75;
    private const uint VkF9 = 0x78;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private sealed record Board(
        MainViewModel ViewModel,
        FakeHotkeyNative Native,
        FakeAudioEngine Engine,
        FakeSettingsStore Store);

    private static SoundEntry Entry(string name, HotkeyGesture? hotkey = null) => new()
    {
        Id = Guid.NewGuid(),
        Name = name,
        FilePath = $@"C:\s\{name}.wav",
        Hotkey = hotkey,
    };

    private static async Task<Board> StartAsync(
        AppSettings? settings = null,
        Action<FakeHotkeyNative>? prepare = null,
        params SoundEntry[] sounds)
    {
        var native = new FakeHotkeyNative();
        prepare?.Invoke(native);
        var engine = new FakeAudioEngine();
        var store = new FakeSettingsStore();
        var state = new StartupState(settings ?? new AppSettings(), new Profile { Sounds = sounds.ToList() }, null, null);
        var viewModel = new MainViewModel(
            state,
            engine,
            new SettingsSession(store, state.Settings),
            new ImmediateDispatcher(),
            new ManualTimeProvider(),
            new HotkeyService(native));

        await viewModel.InitializeAsync(Ct);
        return new Board(viewModel, native, engine, store);
    }

    private static HotkeyGesture F(int n) => new(HotkeyModifiers.None, $"F{n}");

    [Fact]
    public async Task Startup_registers_the_hotkeys_of_the_profile_and_the_saved_stop_all_key()
    {
        var kick = Entry("Kick", F(5));
        var board = await StartAsync(new AppSettings { StopAllHotkey = F(9) }, null, kick);

        Assert.Equal(2, board.Native.Active.Count);
        Assert.Contains((0u, VkF9), board.Native.Active);
        Assert.Contains((0u, VkF5), board.Native.Active);
        Assert.Empty(board.ViewModel.Warnings.Items);
    }

    [Fact]
    public async Task Pressing_a_sound_hotkey_plays_it_like_a_click()
    {
        var kick = Entry("Kick", F(5)) with { Volume = 0.5f, Mode = PlaybackMode.Restart };
        var board = await StartAsync(null, null, kick);

        board.Native.Press(0, VkF5);

        var play = Assert.Single(board.Engine.Plays);
        Assert.Equal(kick.Id, play.Id);
        Assert.Equal(0.5f, play.Volume);
    }

    [Fact]
    public async Task Pressing_the_stop_all_hotkey_stops_everything()
    {
        var board = await StartAsync(new AppSettings { StopAllHotkey = F(9) });

        board.Native.Press(0, VkF9);

        Assert.Equal(1, board.Engine.StopAllCount);
    }

    [Fact]
    public async Task Setting_the_stop_all_hotkey_registers_it_and_saves_it_in_the_settings()
    {
        var board = await StartAsync();

        board.ViewModel.StopAllHotkey = F(9);

        Assert.Equal([(0u, VkF9)], board.Native.Active);
        Assert.Equal(F(9), board.Store.Saved.Last().StopAllHotkey);
    }

    [Fact]
    public async Task A_conflict_with_another_program_raises_a_keyed_warning_and_fixing_it_clears_it()
    {
        var kick = Entry("Kick", F(5));
        var board = await StartAsync(null, native => native.Errors[(0, VkF5)] = 1409, kick);
        var key = HotkeyManager.WarningKeyFor(kick.Id.ToString());

        var warning = Assert.Single(board.ViewModel.Warnings.Items);
        Assert.Equal(key, warning.Key);
        Assert.Contains("Kick", warning.Message, StringComparison.Ordinal);
        Assert.Contains("in use by another application", warning.Message, StringComparison.Ordinal);

        board.ViewModel.Sounds[0].Hotkey = F(6);

        Assert.False(board.ViewModel.Warnings.Contains(key));
        Assert.Equal([(0u, VkF6)], board.Native.Active);
    }

    [Fact]
    public async Task A_duplicate_warns_for_the_second_sound_only_and_clears_when_it_changes()
    {
        var one = Entry("One", F(5));
        var two = Entry("Two", F(5));
        var board = await StartAsync(null, null, one, two);

        var warning = Assert.Single(board.ViewModel.Warnings.Items);
        Assert.Equal(HotkeyManager.WarningKeyFor(two.Id.ToString()), warning.Key);
        Assert.Contains("already assigned to One", warning.Message, StringComparison.Ordinal);

        board.ViewModel.Sounds[1].Hotkey = F(6);

        Assert.Empty(board.ViewModel.Warnings.Items);
    }

    [Fact]
    public async Task An_invalid_hotkey_from_the_profile_is_kept_but_not_registered_and_warns()
    {
        var plain = new HotkeyGesture(HotkeyModifiers.None, "A");
        var board = await StartAsync(null, null, Entry("Letter", plain));

        Assert.Equal(plain, board.ViewModel.Sounds[0].Hotkey);
        Assert.Empty(board.Native.Active);
        var warning = Assert.Single(board.ViewModel.Warnings.Items);
        Assert.Contains("needs a modifier", warning.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task An_invalid_stop_all_hotkey_from_the_settings_is_kept_but_not_registered_and_warns()
    {
        var plain = new HotkeyGesture(HotkeyModifiers.None, "A");
        var board = await StartAsync(new AppSettings { StopAllHotkey = plain });

        Assert.Equal(plain, board.ViewModel.StopAllHotkey);
        Assert.Empty(board.Native.Active);
        Assert.True(board.ViewModel.Warnings.Contains(HotkeyManager.WarningKeyFor(HotkeyManager.StopAllKey)));
    }

    [Fact]
    public async Task Changing_the_set_of_sounds_reapplies_the_hotkeys()
    {
        var kick = Entry("Kick", F(5));
        var board = await StartAsync(null, null, kick);
        Assert.Single(board.Native.Active);

        board.ViewModel.SelectSoundCommand.Execute(board.ViewModel.Sounds[0]);
        board.ViewModel.RemoveSelectedCommand.Execute(null);

        Assert.Empty(board.Native.Active);
    }

    [Fact]
    public async Task Capturing_suspends_every_hotkey_and_leaving_the_box_registers_them_again()
    {
        var board = await StartAsync(new AppSettings { StopAllHotkey = F(9) }, null, Entry("Kick", F(5)));
        Assert.Equal(2, board.Native.Active.Count);

        board.ViewModel.SuspendHotkeysCommand.Execute(null);
        Assert.Empty(board.Native.Active);

        board.ViewModel.ResumeHotkeysCommand.Execute(null);
        Assert.Equal(2, board.Native.Active.Count);
    }

    [Fact]
    public async Task Resuming_after_capture_warns_about_a_combination_taken_in_the_meantime()
    {
        var board = await StartAsync(null, null, Entry("Kick", F(5)));

        board.ViewModel.SuspendHotkeysCommand.Execute(null);
        board.Native.Errors[(0, VkF5)] = 1409;
        board.ViewModel.ResumeHotkeysCommand.Execute(null);

        Assert.Single(board.ViewModel.Warnings.Items);
    }

    [Fact]
    public async Task A_rejected_capture_shows_a_dismissible_warning_and_the_next_good_one_clears_it()
    {
        var board = await StartAsync();

        board.ViewModel.HotkeyStatusCommand.Execute("A needs a modifier.");
        var warning = Assert.Single(board.ViewModel.Warnings.Items);
        Assert.True(warning.IsDismissible);
        Assert.Contains("A needs a modifier.", warning.Message, StringComparison.Ordinal);

        board.ViewModel.HotkeyStatusCommand.Execute(null);
        Assert.Empty(board.ViewModel.Warnings.Items);
    }

    [Fact]
    public async Task Disposing_the_view_model_unregisters_every_hotkey()
    {
        var board = await StartAsync(new AppSettings { StopAllHotkey = F(9) }, null, Entry("Kick", F(5)));

        board.ViewModel.Dispose();

        Assert.Empty(board.Native.Active);
        Assert.True(board.Native.Disposed);
    }
}
