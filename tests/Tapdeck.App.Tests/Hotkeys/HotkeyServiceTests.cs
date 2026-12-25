using Tapdeck.App.Services;
using Tapdeck.App.Tests.Fakes;
using Tapdeck.Core.Hotkeys;

namespace Tapdeck.App.Tests.Hotkeys;

public class HotkeyServiceTests
{
    private const uint Ctrl = 2;
    private const uint Alt = 1;
    private const uint VkF5 = 0x74;
    private const uint VkA = 0x41;

    private static HotkeyBinding Bind(string key, string gestureKey, HotkeyModifiers modifiers = HotkeyModifiers.None) =>
        new(key, $"Sound {key}", new HotkeyGesture(modifiers, gestureKey));

    private static (HotkeyService Service, FakeHotkeyNative Native) Create()
    {
        var native = new FakeHotkeyNative();
        return (new HotkeyService(native), native);
    }

    [Fact]
    public void A_valid_binding_is_registered_with_its_modifiers_and_virtual_key()
    {
        var (service, native) = Create();

        var results = service.Apply([Bind("one", "A", HotkeyModifiers.Ctrl)]);

        Assert.Equal(HotkeyStatus.Registered, Assert.Single(results).Status);
        Assert.Equal([(Ctrl, VkA)], native.Active);
    }

    [Fact]
    public void F5_and_NumPad5_alone_are_accepted_and_a_plain_letter_is_rejected_without_asking_Windows()
    {
        var (service, native) = Create();

        var results = service.Apply([Bind("f5", "F5"), Bind("num", "NumPad5"), Bind("a", "A")]);

        Assert.Equal([HotkeyStatus.Registered, HotkeyStatus.Registered, HotkeyStatus.Invalid], results.Select(r => r.Status));
        Assert.Contains("needs a modifier", results[2].Message, StringComparison.Ordinal);
        Assert.Equal(2, native.RegisterCalls.Count);
    }

    [Fact]
    public void A_key_name_that_does_not_resolve_is_invalid_and_not_registered()
    {
        var (service, native) = Create();

        var result = Assert.Single(service.Apply([Bind("x", "Nope", HotkeyModifiers.Ctrl)]));

        Assert.Equal(HotkeyStatus.Invalid, result.Status);
        Assert.Empty(native.RegisterCalls);
    }

    [Fact]
    public void With_two_bindings_on_the_same_gesture_the_first_wins_and_Windows_is_asked_once()
    {
        var (service, native) = Create();

        var results = service.Apply([Bind("first", "F5"), Bind("second", "F5")]);

        Assert.Equal([HotkeyStatus.Registered, HotkeyStatus.DuplicateInApp], results.Select(r => r.Status));
        Assert.Contains("already assigned to Sound first", results[1].Message, StringComparison.Ordinal);
        Assert.Single(native.RegisterCalls);
    }

    [Fact]
    public void Error_1409_means_in_use_by_another_application()
    {
        var (service, native) = Create();
        native.Errors[(Ctrl, VkA)] = 1409;

        var result = Assert.Single(service.Apply([Bind("one", "A", HotkeyModifiers.Ctrl)]));

        Assert.Equal(HotkeyStatus.InUse, result.Status);
        Assert.Contains("in use by another application", result.Message, StringComparison.Ordinal);
        Assert.Empty(native.Active);
    }

    [Fact]
    public void Another_Windows_error_is_reported_as_invalid()
    {
        var (service, native) = Create();
        native.Errors[(0, VkF5)] = 87;

        var result = Assert.Single(service.Apply([Bind("one", "F5")]));

        Assert.Equal(HotkeyStatus.Invalid, result.Status);
        Assert.Contains("87", result.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void Applying_again_replaces_the_old_registrations()
    {
        var (service, native) = Create();
        service.Apply([Bind("one", "F5")]);

        service.Apply([Bind("one", "A", HotkeyModifiers.Alt)]);

        Assert.Equal([(Alt, VkA)], native.Active);
    }

    [Fact]
    public void Suspend_unregisters_everything_and_Resume_registers_it_again()
    {
        var (service, native) = Create();
        service.Apply([Bind("one", "F5")]);

        service.Suspend();
        Assert.Empty(native.Active);

        var results = service.Resume();
        Assert.Equal(HotkeyStatus.Registered, Assert.Single(results).Status);
        Assert.Equal([(0u, VkF5)], native.Active);
    }

    [Fact]
    public void Resume_notices_a_combination_another_program_took_in_the_meantime()
    {
        var (service, native) = Create();
        service.Apply([Bind("one", "F5")]);

        service.Suspend();
        native.Errors[(0, VkF5)] = 1409;
        var results = service.Resume();

        Assert.Equal(HotkeyStatus.InUse, Assert.Single(results).Status);
    }

    [Fact]
    public void Applying_while_suspended_registers_nothing_until_Resume()
    {
        var (service, native) = Create();
        service.Suspend();

        var results = service.Apply([Bind("one", "F5"), Bind("two", "A")]);

        Assert.Equal([HotkeyStatus.Registered, HotkeyStatus.Invalid], results.Select(r => r.Status));
        Assert.Empty(native.RegisterCalls);

        service.Resume();
        Assert.Equal([(0u, VkF5)], native.Active);
    }

    [Fact]
    public void A_press_raises_the_event_with_the_binding_key_and_an_unknown_id_is_ignored()
    {
        var (service, native) = Create();
        var pressed = new List<string>();
        service.HotkeyPressed += pressed.Add;
        service.Apply([Bind("one", "F5")]);

        native.Press(0, VkF5);
        native.PressId(999_999);

        Assert.Equal(["one"], pressed);
    }

    [Fact]
    public void Ids_of_unregistered_hotkeys_are_reused_and_never_collide_with_live_ones()
    {
        var (service, native) = Create();

        service.Apply([Bind("one", "F5"), Bind("two", "F6")]);
        service.Apply([Bind("one", "F5"), Bind("two", "F6"), Bind("three", "F7")]);

        Assert.Equal(3, native.Active.Count); // FakeHotkeyNative throws if an id is registered twice
    }

    [Fact]
    public void Dispose_unregisters_everything_and_releases_the_window()
    {
        var (service, native) = Create();
        service.Apply([Bind("one", "F5")]);

        service.Dispose();

        Assert.Empty(native.Active);
        Assert.True(native.Disposed);
    }

    // ---- The real operating system -----------------------------------------------------------------------------

    /// <summary>
    /// Registers an obscure combination, then asks again from a second window. Windows answers error 1409. Kept synchronous so
    /// both message windows are created, used and destroyed on the same thread.
    /// </summary>
    [Fact]
    public void A_second_window_registering_the_same_combination_gets_in_use()
    {
        var gesture = new HotkeyGesture(HotkeyModifiers.Ctrl | HotkeyModifiers.Alt | HotkeyModifiers.Shift, "F24");
        var binding = new HotkeyBinding("real", "Real", gesture);
        HotkeyStatus[] statuses = [];

        // WPF windows need an STA thread. Both windows live and die on it.
        RunOnStaThread(() =>
        {
            using var first = new HotkeyService();
            using var second = new HotkeyService();

            statuses = [first.Apply([binding])[0].Status, second.Apply([binding])[0].Status];
        });

        Assert.Equal([HotkeyStatus.Registered, HotkeyStatus.InUse], statuses);
    }

    private static void RunOnStaThread(Action action)
    {
        Exception? failure = null;
        var thread = new Thread(() =>
        {
            try
            {
                action();
            }
            catch (Exception ex)
            {
                failure = ex;
            }
        });
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        thread.Join();

        if (failure is not null)
        {
            System.Runtime.ExceptionServices.ExceptionDispatchInfo.Capture(failure).Throw();
        }
    }
}
