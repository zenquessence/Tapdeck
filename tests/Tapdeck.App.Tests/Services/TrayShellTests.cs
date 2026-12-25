using Tapdeck.App.Services;
using Tapdeck.App.Tests.Fakes;

namespace Tapdeck.App.Tests.Services;

/// <summary>What close, minimize and the tray menu do.</summary>
public class TrayShellTests
{
    private sealed class Rig
    {
        public Rig(bool keepRunning = true)
        {
            KeepRunning = keepRunning;
            Shell = new TrayShell(
                Tray,
                Window,
                () => KeepRunning,
                () => Dirty,
                async () =>
                {
                    Window.Log.Add("confirm");
                    ConfirmCalls++;
                    if (HoldConfirm is { } hold)
                    {
                        await hold.Task;
                    }

                    return ConfirmAnswer;
                },
                () => StopAllCalls++,
                () =>
                {
                    Window.Log.Add("shutdown");
                    ShutdownCalls++;
                });
        }

        public FakeTrayIcon Tray { get; } = new();

        public FakeShellWindow Window { get; } = new();

        public TrayShell Shell { get; }

        public bool KeepRunning { get; set; }

        public bool Dirty { get; set; }

        public bool ConfirmAnswer { get; set; } = true;

        public TaskCompletionSource? HoldConfirm { get; set; }

        public int ConfirmCalls { get; private set; }

        public int StopAllCalls { get; private set; }

        public int ShutdownCalls { get; private set; }
    }

    [Fact]
    public void The_icon_is_shown_when_the_shell_starts()
    {
        Assert.True(new Rig().Tray.Shown);
    }

    [Fact]
    public void Closing_hides_the_window_instead_when_the_setting_is_on()
    {
        var rig = new Rig(keepRunning: true);

        var hidden = rig.Shell.TryHideInsteadOfClose();

        Assert.True(hidden);
        Assert.False(rig.Window.Visible);
        Assert.Equal(0, rig.ShutdownCalls);
    }

    [Fact]
    public void Closing_is_left_alone_when_the_setting_is_off()
    {
        var rig = new Rig(keepRunning: false);

        Assert.False(rig.Shell.TryHideInsteadOfClose());
        Assert.True(rig.Window.Visible);
    }

    [Fact]
    public void Minimizing_hides_the_window_when_the_setting_is_on()
    {
        var rig = new Rig(keepRunning: true);

        rig.Shell.OnMinimized();

        Assert.False(rig.Window.Visible);
    }

    [Fact]
    public void Minimizing_is_left_alone_when_the_setting_is_off()
    {
        var rig = new Rig(keepRunning: false);

        rig.Shell.OnMinimized();

        Assert.True(rig.Window.Visible);
    }

    [Fact]
    public void A_change_of_the_setting_applies_to_the_next_close_without_a_restart()
    {
        var rig = new Rig(keepRunning: true);
        Assert.True(rig.Shell.TryHideInsteadOfClose());

        rig.KeepRunning = false;

        Assert.False(rig.Shell.TryHideInsteadOfClose());
    }

    [Fact]
    public void Double_clicking_the_icon_shows_the_window_again()
    {
        var rig = new Rig();
        rig.Shell.TryHideInsteadOfClose();

        rig.Tray.DoubleClick();

        Assert.True(rig.Window.Visible);
        Assert.Equal(1, rig.Window.ShowCalls);
    }

    [Fact]
    public void The_Open_menu_item_shows_the_window()
    {
        var rig = new Rig();
        rig.Shell.OnMinimized();

        rig.Tray.ChooseOpen();

        Assert.True(rig.Window.Visible);
    }

    [Fact]
    public void Stop_All_from_the_menu_stops_the_sounds_and_leaves_the_window_alone()
    {
        var rig = new Rig();
        rig.Shell.TryHideInsteadOfClose();

        rig.Tray.ChooseStopAll();

        Assert.Equal(1, rig.StopAllCalls);
        Assert.False(rig.Window.Visible);
        Assert.Equal(0, rig.ShutdownCalls);
    }

    [Fact]
    public async Task Exit_with_nothing_unsaved_shuts_down_and_removes_the_icon_without_showing_the_window()
    {
        var rig = new Rig();
        rig.Shell.TryHideInsteadOfClose();

        await rig.Shell.ExitAsync();

        Assert.Equal(1, rig.ShutdownCalls);
        Assert.True(rig.Tray.Removed);
        Assert.False(rig.Window.Visible);
        Assert.Equal(0, rig.Window.ShowCalls);
        Assert.True(rig.Window.CloseAllowed);
        Assert.True(rig.Shell.IsExiting);
    }

    [Fact]
    public async Task Exit_removes_the_icon_before_shutting_down()
    {
        var rig = new Rig();
        var order = new List<string>();
        var tray = new FakeTrayIcon();
        var shell = new TrayShell(
            tray,
            rig.Window,
            () => true,
            () => false,
            () => Task.FromResult(true),
            () => { },
            () => order.Add(tray.Removed ? "shutdown-after-removal" : "shutdown-before-removal"));

        await shell.ExitAsync();

        Assert.Equal(["shutdown-after-removal"], order);
    }

    [Fact]
    public async Task Exit_with_unsaved_changes_shows_the_window_then_asks()
    {
        var rig = new Rig { Dirty = true };
        rig.Shell.TryHideInsteadOfClose();

        await rig.Shell.ExitAsync();

        Assert.Equal(["hide", "show", "confirm", "allow-close", "shutdown"], rig.Window.Log);
    }

    [Fact]
    public async Task Exit_asks_even_while_the_window_is_hidden_and_a_Cancel_keeps_the_app_running()
    {
        var rig = new Rig { Dirty = true, ConfirmAnswer = false };
        rig.Shell.TryHideInsteadOfClose();

        rig.Tray.ChooseExit();
        await Task.Yield();

        Assert.Equal(1, rig.ConfirmCalls);
        Assert.Equal(0, rig.ShutdownCalls);
        Assert.False(rig.Tray.Removed);
        Assert.False(rig.Window.CloseAllowed);
        Assert.False(rig.Shell.IsExiting);
        Assert.True(rig.Window.Visible); // left open so the user can see what they cancelled
        Assert.True(rig.Shell.TryHideInsteadOfClose()); // and closing still hides to the tray
    }

    [Fact]
    public async Task A_second_Exit_while_the_question_is_open_does_not_ask_again()
    {
        var rig = new Rig { Dirty = true, HoldConfirm = new TaskCompletionSource() };

        var first = rig.Shell.ExitAsync();
        var second = rig.Shell.ExitAsync();
        rig.HoldConfirm!.SetResult();
        await Task.WhenAll(first, second);

        Assert.Equal(1, rig.ConfirmCalls);
        Assert.Equal(1, rig.ShutdownCalls);
    }

    [Fact]
    public async Task Once_exiting_a_close_is_a_real_close()
    {
        var rig = new Rig(keepRunning: true);

        await rig.Shell.ExitAsync();

        Assert.False(rig.Shell.TryHideInsteadOfClose());
    }

    [Fact]
    public void When_Windows_is_ending_the_session_a_close_is_a_real_close()
    {
        var rig = new Rig(keepRunning: true);

        rig.Shell.OnSessionEnding();

        Assert.False(rig.Shell.TryHideInsteadOfClose());
        rig.Shell.OnMinimized();
        Assert.True(rig.Window.Visible);
    }

    [Fact]
    public void Disposing_the_shell_removes_the_icon_and_stops_listening_to_it()
    {
        var rig = new Rig();

        rig.Shell.Dispose();
        rig.Shell.Dispose();
        rig.Tray.ChooseStopAll();
        rig.Tray.DoubleClick();

        Assert.True(rig.Tray.Removed);
        Assert.Equal(0, rig.StopAllCalls);
        Assert.Equal(0, rig.Window.ShowCalls);
    }
}