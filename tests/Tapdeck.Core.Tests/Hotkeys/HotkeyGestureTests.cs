using Tapdeck.Core.Hotkeys;

namespace Tapdeck.Core.Tests.Hotkeys;

public class HotkeyGestureTests
{
    [Theory]
    [InlineData(HotkeyModifiers.None, "F1", "F1")]
    [InlineData(HotkeyModifiers.Ctrl | HotkeyModifiers.Alt, "F1", "Ctrl+Alt+F1")]
    [InlineData(HotkeyModifiers.Win | HotkeyModifiers.Shift | HotkeyModifiers.Alt | HotkeyModifiers.Ctrl, "A", "Ctrl+Alt+Shift+Win+A")]
    [InlineData(HotkeyModifiers.Shift, "A", "Shift+A")]
    [InlineData(HotkeyModifiers.Ctrl, "D1", "Ctrl+1")]
    [InlineData(HotkeyModifiers.None, "NumPad5", "Num 5")]
    [InlineData(HotkeyModifiers.None, "Add", "Num +")]
    [InlineData(HotkeyModifiers.None, "Divide", "Num /")]
    [InlineData(HotkeyModifiers.Ctrl, "Return", "Ctrl+Enter")]
    [InlineData(HotkeyModifiers.Alt, "Escape", "Alt+Esc")]
    [InlineData(HotkeyModifiers.Ctrl, "OemTilde", "Ctrl+`")]
    [InlineData(HotkeyModifiers.Ctrl, "Prior", "Ctrl+Page Up")]
    [InlineData(HotkeyModifiers.Ctrl, "Space", "Ctrl+Space")]
    public void Display_string_lists_modifiers_in_a_fixed_order_then_a_readable_key(
        HotkeyModifiers modifiers, string key, string expected)
    {
        Assert.Equal(expected, new HotkeyGesture(modifiers, key).ToDisplayString());
    }

    [Fact]
    public void Display_string_copes_with_a_missing_key()
    {
        Assert.Equal("Ctrl", new HotkeyGesture(HotkeyModifiers.Ctrl, string.Empty).ToDisplayString());
        Assert.Equal("None", new HotkeyGesture(HotkeyModifiers.None, string.Empty).ToDisplayString());
    }

    [Fact]
    public void Modifier_values_match_the_win32_constants_used_by_RegisterHotKey()
    {
        Assert.Equal(1, (int)HotkeyModifiers.Alt);   // MOD_ALT
        Assert.Equal(2, (int)HotkeyModifiers.Ctrl);  // MOD_CONTROL
        Assert.Equal(4, (int)HotkeyModifiers.Shift); // MOD_SHIFT
        Assert.Equal(8, (int)HotkeyModifiers.Win);   // MOD_WIN
    }

    [Fact]
    public void Gestures_with_the_same_modifiers_and_key_are_equal()
    {
        Assert.Equal(
            new HotkeyGesture(HotkeyModifiers.Ctrl, "F5"),
            new HotkeyGesture(HotkeyModifiers.Ctrl, "F5"));
        Assert.NotEqual(
            new HotkeyGesture(HotkeyModifiers.Ctrl, "F5"),
            new HotkeyGesture(HotkeyModifiers.Alt, "F5"));
    }
}
