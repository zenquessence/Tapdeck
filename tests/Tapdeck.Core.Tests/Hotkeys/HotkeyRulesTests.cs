using Tapdeck.Core.Hotkeys;

namespace Tapdeck.Core.Tests.Hotkeys;

public class HotkeyRulesTests
{
    // ---- Data -------------------------------------------------------------------------------------------------

    public static TheoryData<string> FunctionKeys()
    {
        var data = new TheoryData<string>();
        for (var i = 1; i <= 24; i++)
        {
            data.Add($"F{i}");
        }

        return data;
    }

    public static TheoryData<string> NumpadKeys()
    {
        var data = new TheoryData<string>();
        for (var i = 0; i <= 9; i++)
        {
            data.Add($"NumPad{i}");
        }

        foreach (var name in new[] { "Multiply", "Add", "Subtract", "Decimal", "Divide", "Separator" })
        {
            data.Add(name);
        }

        return data;
    }

    /// <summary>
    /// Keys that must be rejected without a modifier: letters, digits, whitespace and editing keys, navigation,
    /// punctuation, lock and system keys, media and browser keys, plus near-misses of the allowed names.
    /// (Every key of WPF's Key enum is checked exhaustively in Tapdeck.App.Tests.)
    /// </summary>
    public static TheoryData<string> KeysThatNeedAModifier()
    {
        var data = new TheoryData<string>();

        for (var c = 'A'; c <= 'Z'; c++)
        {
            data.Add(c.ToString());
        }

        for (var i = 0; i <= 9; i++)
        {
            data.Add($"D{i}");
        }

        foreach (var name in new[]
        {
            // whitespace and editing
            "Space", "Return", "Enter", "Tab", "Back", "Delete", "Insert", "Escape", "Clear",
            // navigation
            "Home", "End", "Prior", "Next", "PageUp", "PageDown", "Up", "Down", "Left", "Right",
            // punctuation
            "OemTilde", "OemMinus", "OemPlus", "OemComma", "OemPeriod", "OemQuestion", "OemSemicolon",
            "OemQuotes", "OemOpenBrackets", "OemCloseBrackets", "OemPipe", "OemBackslash",
            // locks and system
            "Capital", "NumLock", "Scroll", "Snapshot", "Pause", "Apps", "Sleep",
            // media and browser
            "VolumeUp", "VolumeDown", "VolumeMute", "MediaPlayPause", "MediaNextTrack",
            "BrowserBack", "BrowserHome", "LaunchMail",
            // near misses of the allowed names
            "F0", "F25", "F32", "F01", "F", "NumPad", "NumPad10", "NumPadX", "Num5", "Plus", "Mult", "Numpad 5",
        })
        {
            data.Add(name);
        }

        return data;
    }

    // ---- No modifier: F1 to F24 and numpad are allowed ---------------------------------------------------------

    [Theory]
    [MemberData(nameof(FunctionKeys))]
    public void Function_keys_are_allowed_without_a_modifier(string key)
    {
        var result = HotkeyRules.Validate(HotkeyModifiers.None, key);

        Assert.True(result.IsValid, result.Reason);
        Assert.Null(result.Reason);
        Assert.True(HotkeyRules.IsAllowedWithoutModifier(key));
    }

    [Theory]
    [MemberData(nameof(NumpadKeys))]
    public void Numpad_keys_are_allowed_without_a_modifier(string key)
    {
        var result = HotkeyRules.Validate(HotkeyModifiers.None, key);

        Assert.True(result.IsValid, result.Reason);
        Assert.Null(result.Reason);
        Assert.True(HotkeyRules.IsAllowedWithoutModifier(key));
    }

    [Fact]
    public void The_set_allowed_without_a_modifier_is_exactly_F1_to_F24_and_the_sixteen_numpad_keys()
    {
        var expected = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        for (var i = 1; i <= 24; i++)
        {
            expected.Add($"F{i}");
        }

        for (var i = 0; i <= 9; i++)
        {
            expected.Add($"NumPad{i}");
        }

        expected.UnionWith(["Multiply", "Add", "Subtract", "Decimal", "Divide", "Separator"]);

        Assert.Equal(40, HotkeyRules.KeysAllowedWithoutModifier.Count);
        Assert.True(expected.SetEquals(HotkeyRules.KeysAllowedWithoutModifier));
    }

    // ---- No modifier: every other key is rejected --------------------------------------------------------------

    [Theory]
    [MemberData(nameof(KeysThatNeedAModifier))]
    public void Every_other_key_is_rejected_without_a_modifier(string key)
    {
        var result = HotkeyRules.Validate(HotkeyModifiers.None, key);

        Assert.False(result.IsValid);
        Assert.False(HotkeyRules.IsAllowedWithoutModifier(key));
        Assert.False(string.IsNullOrWhiteSpace(result.Reason));
    }

    [Fact]
    public void Rejection_reason_explains_the_rule()
    {
        var result = HotkeyRules.Validate(HotkeyModifiers.None, "A");

        Assert.False(result.IsValid);
        Assert.Contains("needs a modifier", result.Reason, StringComparison.Ordinal);
        Assert.Contains("F1 to F24", result.Reason, StringComparison.Ordinal);
        Assert.Contains("numpad", result.Reason, StringComparison.Ordinal);
    }

    [Fact]
    public void Rejection_reason_names_the_key_in_readable_form()
    {
        var result = HotkeyRules.Validate(HotkeyModifiers.None, "OemTilde");

        Assert.Contains("`", result.Reason, StringComparison.Ordinal);
    }

    // ---- With a modifier: any real key is allowed --------------------------------------------------------------

    [Theory]
    [InlineData(HotkeyModifiers.Ctrl)]
    [InlineData(HotkeyModifiers.Alt)]
    [InlineData(HotkeyModifiers.Shift)]
    [InlineData(HotkeyModifiers.Win)]
    public void Any_key_is_allowed_with_a_single_modifier(HotkeyModifiers modifier)
    {
        foreach (var key in new[] { "A", "Z", "D1", "Space", "Return", "Escape", "Tab", "Back", "OemTilde", "Up", "F5", "NumPad5" })
        {
            var result = HotkeyRules.Validate(modifier, key);
            Assert.True(result.IsValid, $"{modifier}+{key}: {result.Reason}");
        }
    }

    [Fact]
    public void Any_combination_of_modifiers_is_allowed()
    {
        for (var bits = 1; bits <= 15; bits++)
        {
            var modifiers = (HotkeyModifiers)bits;
            var result = HotkeyRules.Validate(modifiers, "A");
            Assert.True(result.IsValid, $"{modifiers}+A: {result.Reason}");
        }
    }

    [Fact]
    public void Function_and_numpad_keys_are_also_allowed_with_a_modifier()
    {
        Assert.True(HotkeyRules.Validate(HotkeyModifiers.Ctrl | HotkeyModifiers.Alt | HotkeyModifiers.Shift, "F24").IsValid);
        Assert.True(HotkeyRules.Validate(HotkeyModifiers.Shift, "NumPad0").IsValid);
    }

    // ---- Never allowed -----------------------------------------------------------------------------------------

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void A_missing_key_is_rejected_with_or_without_modifiers(string? key)
    {
        Assert.False(HotkeyRules.Validate(HotkeyModifiers.None, key).IsValid);
        Assert.False(HotkeyRules.Validate(HotkeyModifiers.Ctrl, key).IsValid);
        Assert.False(string.IsNullOrWhiteSpace(HotkeyRules.Validate(HotkeyModifiers.Ctrl, key).Reason));
    }

    [Theory]
    [InlineData("LeftCtrl")]
    [InlineData("RightCtrl")]
    [InlineData("LeftAlt")]
    [InlineData("RightAlt")]
    [InlineData("LeftShift")]
    [InlineData("RightShift")]
    [InlineData("LWin")]
    [InlineData("RWin")]
    public void A_modifier_key_cannot_be_the_hotkey_itself(string key)
    {
        Assert.False(HotkeyRules.Validate(HotkeyModifiers.None, key).IsValid);

        var withModifier = HotkeyRules.Validate(HotkeyModifiers.Ctrl, key);
        Assert.False(withModifier.IsValid);
        Assert.Contains("by themselves", withModifier.Reason, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("None")]
    [InlineData("System")]
    [InlineData("DeadCharProcessed")]
    public void Names_that_are_not_physical_keys_are_rejected_even_with_a_modifier(string key)
    {
        Assert.False(HotkeyRules.Validate(HotkeyModifiers.None, key).IsValid);
        Assert.False(HotkeyRules.Validate(HotkeyModifiers.Ctrl | HotkeyModifiers.Alt, key).IsValid);
    }

    [Fact]
    public void Unknown_modifier_bits_are_rejected()
    {
        var result = HotkeyRules.Validate((HotkeyModifiers)16, "F5");

        Assert.False(result.IsValid);
        Assert.Contains("modifier", result.Reason, StringComparison.Ordinal);
    }

    // ---- Name handling -----------------------------------------------------------------------------------------

    [Theory]
    [InlineData("f5")]
    [InlineData("F5")]
    [InlineData("  F5  ")]
    [InlineData("numpad5")]
    [InlineData("NUMPAD5")]
    [InlineData("multiply")]
    public void Key_names_ignore_case_and_surrounding_whitespace(string key)
    {
        Assert.True(HotkeyRules.Validate(HotkeyModifiers.None, key).IsValid);
    }

    [Fact]
    public void Validate_accepts_a_gesture()
    {
        Assert.True(HotkeyRules.Validate(new HotkeyGesture(HotkeyModifiers.None, "F5")).IsValid);
        Assert.False(HotkeyRules.Validate(new HotkeyGesture(HotkeyModifiers.None, "A")).IsValid);
        Assert.True(HotkeyRules.Validate(new HotkeyGesture(HotkeyModifiers.Ctrl, "A")).IsValid);
    }

    [Fact]
    public void Validate_rejects_a_null_gesture_with_an_exception()
    {
        Assert.Throws<ArgumentNullException>(() => HotkeyRules.Validate(null!));
    }
}
