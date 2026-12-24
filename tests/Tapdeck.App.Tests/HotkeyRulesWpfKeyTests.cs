using System.Windows.Input;
using Tapdeck.Core.Hotkeys;

namespace Tapdeck.App.Tests;

/// <summary>
/// Checks <see cref="HotkeyRules"/> against every name in WPF's <see cref="Key"/> enum, which is the vocabulary the
/// profile files and the hotkey capture control use. Tapdeck.Core has no WPF reference, so this is the only place
/// the rules can be tested against the real key names.
/// </summary>
public class HotkeyRulesWpfKeyTests
{
    /// <summary>
    /// The keys allowed without a modifier, built here from the WPF enum itself so a misspelt name in
    /// <see cref="HotkeyRules"/> cannot hide. <see cref="Enum.Parse{TEnum}(string)"/> throws if a name is not a real Key.
    /// </summary>
    private static readonly HashSet<string> ExpectedWithoutModifier = BuildExpectedWithoutModifier();

    /// <summary>WPF Key names that are modifiers or not physical keys, so can never be the key of a hotkey.</summary>
    private static readonly HashSet<string> NeverAHotkey = new(
        [
            nameof(Key.None),
            nameof(Key.LeftCtrl), nameof(Key.RightCtrl),
            nameof(Key.LeftAlt), nameof(Key.RightAlt),
            nameof(Key.LeftShift), nameof(Key.RightShift),
            nameof(Key.LWin), nameof(Key.RWin),
            nameof(Key.System),
            nameof(Key.DeadCharProcessed),
        ],
        StringComparer.Ordinal);

    private static HashSet<string> BuildExpectedWithoutModifier()
    {
        var keys = new List<Key>();

        for (var n = 1; n <= 24; n++)
        {
            keys.Add(Enum.Parse<Key>($"F{n}"));
        }

        for (var n = 0; n <= 9; n++)
        {
            keys.Add(Enum.Parse<Key>($"NumPad{n}"));
        }

        keys.AddRange([Key.Multiply, Key.Add, Key.Separator, Key.Subtract, Key.Decimal, Key.Divide]);

        return keys.Select(k => Enum.GetName(k)!).ToHashSet(StringComparer.Ordinal);
    }

    /// <summary>Every name of the Key enum, including aliases such as Return/Enter and Prior/PageUp.</summary>
    private static string[] AllKeyNames => Enum.GetNames<Key>();

    [Fact]
    public void Every_name_allowed_without_a_modifier_is_a_real_WPF_key()
    {
        var notKeys = HotkeyRules.KeysAllowedWithoutModifier
            .Where(name => !Enum.TryParse<Key>(name, ignoreCase: false, out _))
            .ToList();

        Assert.Empty(notKeys);
    }

    [Fact]
    public void The_allowed_set_matches_F1_to_F24_plus_the_numpad_keys_taken_from_the_WPF_enum()
    {
        Assert.Equal(40, ExpectedWithoutModifier.Count);
        Assert.True(ExpectedWithoutModifier.SetEquals(HotkeyRules.KeysAllowedWithoutModifier));
    }

    [Fact]
    public void Without_a_modifier_exactly_F1_to_F24_and_the_numpad_keys_are_accepted_and_every_other_WPF_key_is_rejected()
    {
        var names = AllKeyNames;
        Assert.True(names.Length > 150, $"Expected the full Key enum, got {names.Length} names.");

        var wronglyAccepted = new List<string>();
        var wronglyRejected = new List<string>();

        foreach (var name in names)
        {
            var accepted = HotkeyRules.Validate(HotkeyModifiers.None, name).IsValid;
            var shouldBeAccepted = ExpectedWithoutModifier.Contains(name);

            if (accepted && !shouldBeAccepted)
            {
                wronglyAccepted.Add(name);
            }
            else if (!accepted && shouldBeAccepted)
            {
                wronglyRejected.Add(name);
            }
        }

        Assert.Empty(wronglyAccepted);
        Assert.Empty(wronglyRejected);
    }

    [Theory]
    [InlineData(HotkeyModifiers.Ctrl)]
    [InlineData(HotkeyModifiers.Alt)]
    [InlineData(HotkeyModifiers.Shift)]
    [InlineData(HotkeyModifiers.Win)]
    [InlineData(HotkeyModifiers.Ctrl | HotkeyModifiers.Alt | HotkeyModifiers.Shift | HotkeyModifiers.Win)]
    public void With_a_modifier_every_WPF_key_is_accepted_except_modifier_keys_and_non_keys(HotkeyModifiers modifiers)
    {
        var wronglyAccepted = new List<string>();
        var wronglyRejected = new List<string>();

        foreach (var name in AllKeyNames)
        {
            var accepted = HotkeyRules.Validate(modifiers, name).IsValid;
            var shouldBeAccepted = !NeverAHotkey.Contains(name);

            if (accepted && !shouldBeAccepted)
            {
                wronglyAccepted.Add(name);
            }
            else if (!accepted && shouldBeAccepted)
            {
                wronglyRejected.Add(name);
            }
        }

        Assert.Empty(wronglyAccepted);
        Assert.Empty(wronglyRejected);
    }

    [Fact]
    public void Display_names_exist_for_the_keys_a_user_is_most_likely_to_pick()
    {
        // Not a rule, just a guard that the labels do not fall through to raw enum names for common keys.
        Assert.Equal("Num 5", HotkeyKeyNames.ToDisplayName(nameof(Key.NumPad5)));
        Assert.Equal("1", HotkeyKeyNames.ToDisplayName(nameof(Key.D1)));
        Assert.Equal("Esc", HotkeyKeyNames.ToDisplayName(nameof(Key.Escape)));
    }
}
