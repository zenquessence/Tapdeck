using System.Windows.Input;
using Tapdeck.App.Services;
using Tapdeck.Core.Hotkeys;

namespace Tapdeck.App.Tests.Hotkeys;

/// <summary>The gesture to Windows mapping, and what the capture box does with each key press.</summary>
public class HotkeyCaptureTests
{
    // ---- Gesture to modifier and virtual key -------------------------------------------------------------------

    [Theory]
    [InlineData("F5", 0x74u)]
    [InlineData("F24", 0x87u)]
    [InlineData("NumPad5", 0x65u)]
    [InlineData("A", 0x41u)]
    [InlineData("D1", 0x31u)]
    [InlineData("  f5 ", 0x74u)]
    public void Key_names_map_to_virtual_keys(string name, uint expected)
    {
        Assert.True(HotkeyKeyMap.TryGetVirtualKey(name, out var vk));
        Assert.Equal(expected, vk);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("None")]
    [InlineData("NotAKey")]
    [InlineData("5")]
    [InlineData("A, B")]
    public void Names_that_are_not_keys_do_not_resolve(string? name)
    {
        Assert.False(HotkeyKeyMap.TryGetVirtualKey(name, out _));
    }

    [Fact]
    public void Modifiers_map_to_the_Win32_flags()
    {
        Assert.Equal(1u, HotkeyKeyMap.ToNativeModifiers(HotkeyModifiers.Alt));
        Assert.Equal(2u, HotkeyKeyMap.ToNativeModifiers(HotkeyModifiers.Ctrl));
        Assert.Equal(4u, HotkeyKeyMap.ToNativeModifiers(HotkeyModifiers.Shift));
        Assert.Equal(8u, HotkeyKeyMap.ToNativeModifiers(HotkeyModifiers.Win));
        Assert.Equal(7u, HotkeyKeyMap.ToNativeModifiers(HotkeyModifiers.Alt | HotkeyModifiers.Ctrl | HotkeyModifiers.Shift));
        Assert.Equal(0u, HotkeyKeyMap.ToNativeModifiers(HotkeyModifiers.None));
    }

    // ---- The no-modifier rule at capture time ------------------------------------------------------------------

    [Theory]
    [InlineData(Key.F5)]
    [InlineData(Key.F24)]
    [InlineData(Key.NumPad5)]
    [InlineData(Key.Multiply)]
    public void A_function_or_numpad_key_alone_is_captured(Key key)
    {
        var outcome = HotkeyCapture.Evaluate(key, ModifierKeys.None);

        Assert.Equal(HotkeyCaptureKind.Captured, outcome.Kind);
        Assert.Equal(new HotkeyGesture(HotkeyModifiers.None, key.ToString()), outcome.Gesture);
    }

    [Fact]
    public void A_letter_alone_is_rejected_with_a_message_that_explains_the_rule()
    {
        var outcome = HotkeyCapture.Evaluate(Key.A, ModifierKeys.None);

        Assert.Equal(HotkeyCaptureKind.Rejected, outcome.Kind);
        Assert.Null(outcome.Gesture);
        Assert.Contains("needs a modifier", outcome.Message, StringComparison.Ordinal);
        Assert.Contains("F1 to F24", outcome.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void A_letter_with_Ctrl_is_captured()
    {
        var outcome = HotkeyCapture.Evaluate(Key.A, ModifierKeys.Control);

        Assert.Equal(HotkeyCaptureKind.Captured, outcome.Kind);
        Assert.Equal(new HotkeyGesture(HotkeyModifiers.Ctrl, "A"), outcome.Gesture);
    }

    [Fact]
    public void All_four_modifiers_are_carried_into_the_gesture()
    {
        var all = ModifierKeys.Control | ModifierKeys.Alt | ModifierKeys.Shift | ModifierKeys.Windows;

        var outcome = HotkeyCapture.Evaluate(Key.Q, all);

        Assert.Equal(
            HotkeyModifiers.Ctrl | HotkeyModifiers.Alt | HotkeyModifiers.Shift | HotkeyModifiers.Win,
            outcome.Gesture?.Modifiers);
    }

    // ---- Control keys ------------------------------------------------------------------------------------------

    [Theory]
    [InlineData(Key.LeftCtrl, ModifierKeys.Control)]
    [InlineData(Key.RightShift, ModifierKeys.Shift)]
    [InlineData(Key.LeftAlt, ModifierKeys.Alt)]
    [InlineData(Key.LWin, ModifierKeys.Windows)]
    public void A_modifier_on_its_own_is_ignored(Key key, ModifierKeys held)
    {
        Assert.Equal(HotkeyCaptureKind.Ignored, HotkeyCapture.Evaluate(key, held).Kind);
    }

    [Fact]
    public void Escape_cancels_and_Backspace_or_Delete_clear()
    {
        Assert.Equal(HotkeyCaptureKind.Cancelled, HotkeyCapture.Evaluate(Key.Escape, ModifierKeys.None).Kind);
        Assert.Equal(HotkeyCaptureKind.Cleared, HotkeyCapture.Evaluate(Key.Back, ModifierKeys.None).Kind);
        Assert.Equal(HotkeyCaptureKind.Cleared, HotkeyCapture.Evaluate(Key.Delete, ModifierKeys.None).Kind);
    }

    [Fact]
    public void Ctrl_Backspace_is_a_hotkey_not_a_clear()
    {
        var outcome = HotkeyCapture.Evaluate(Key.Back, ModifierKeys.Control);

        Assert.Equal(HotkeyCaptureKind.Captured, outcome.Kind);
    }

    [Fact]
    public void Tab_keeps_moving_focus_so_the_keyboard_is_not_trapped()
    {
        Assert.Equal(HotkeyCaptureKind.PassThrough, HotkeyCapture.Evaluate(Key.Tab, ModifierKeys.None).Kind);
        Assert.Equal(HotkeyCaptureKind.PassThrough, HotkeyCapture.Evaluate(Key.Tab, ModifierKeys.Shift).Kind);
    }
}
