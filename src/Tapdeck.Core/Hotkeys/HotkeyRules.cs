namespace Tapdeck.Core.Hotkeys;

/// <summary>
/// Decides which hotkeys Tapdeck accepts. Pure logic with no OS or WPF dependency.
/// <list type="bullet">
/// <item>With at least one modifier (Ctrl, Alt, Shift or Win), any real key is accepted.</item>
/// <item>With no modifier, only F1 to F24 and the numpad keys are accepted.</item>
/// <item>A missing key, or a key that is itself a modifier (or not a key at all), is never accepted.</item>
/// </list>
/// Key names are compared ignoring case and surrounding whitespace.
/// Whether a name maps to a real virtual key is checked by the app when it registers the hotkey.
/// </summary>
public static class HotkeyRules
{
    private const HotkeyModifiers AllModifiers =
        HotkeyModifiers.Alt | HotkeyModifiers.Ctrl | HotkeyModifiers.Shift | HotkeyModifiers.Win;

    private static readonly HashSet<string> ModifierKeyNames = new(StringComparer.OrdinalIgnoreCase)
    {
        "LeftCtrl", "RightCtrl", "LeftAlt", "RightAlt", "LeftShift", "RightShift", "LWin", "RWin",
    };

    /// <summary>WPF <c>Key</c> values that never correspond to a physical key.</summary>
    private static readonly HashSet<string> NotRealKeyNames = new(StringComparer.OrdinalIgnoreCase)
    {
        "None", "System", "DeadCharProcessed",
    };

    /// <summary>
    /// The keys that may be used as a hotkey without any modifier: F1 to F24, NumPad0 to NumPad9, and the numpad
    /// operator keys (Multiply, Add, Subtract, Decimal, Divide, Separator). Names are WPF <c>Key</c> names.
    /// </summary>
    public static IReadOnlySet<string> KeysAllowedWithoutModifier { get; } = BuildKeysAllowedWithoutModifier();

    /// <summary>True when <paramref name="key"/> may be used with no modifier.</summary>
    public static bool IsAllowedWithoutModifier(string? key)
    {
        var name = key?.Trim();
        return !string.IsNullOrEmpty(name) && KeysAllowedWithoutModifier.Contains(name);
    }

    public static HotkeyValidationResult Validate(HotkeyGesture gesture)
    {
        ArgumentNullException.ThrowIfNull(gesture);
        return Validate(gesture.Modifiers, gesture.Key);
    }

    public static HotkeyValidationResult Validate(HotkeyModifiers modifiers, string? key)
    {
        var name = key?.Trim();

        if (string.IsNullOrEmpty(name))
        {
            return HotkeyValidationResult.Invalid("No key selected. Press a key to use as the hotkey.");
        }

        if ((modifiers & ~AllModifiers) != HotkeyModifiers.None)
        {
            return HotkeyValidationResult.Invalid("The hotkey uses a modifier that Tapdeck doesn't support.");
        }

        if (ModifierKeyNames.Contains(name))
        {
            return HotkeyValidationResult.Invalid(
                "Ctrl, Alt, Shift and Win can't be a hotkey by themselves. Press another key as well.");
        }

        if (NotRealKeyNames.Contains(name))
        {
            return HotkeyValidationResult.Invalid($"'{name}' can't be used as a hotkey.");
        }

        if (modifiers != HotkeyModifiers.None || KeysAllowedWithoutModifier.Contains(name))
        {
            return HotkeyValidationResult.Valid;
        }

        return HotkeyValidationResult.Invalid(
            $"{HotkeyKeyNames.ToDisplayName(name)} needs a modifier. " +
            "Without Ctrl, Alt, Shift or Win, only F1 to F24 and the numpad keys can be used as hotkeys.");
    }

    private static HashSet<string> BuildKeysAllowedWithoutModifier()
    {
        var keys = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        for (var i = 1; i <= 24; i++)
        {
            keys.Add($"F{i}");
        }

        for (var i = 0; i <= 9; i++)
        {
            keys.Add($"NumPad{i}");
        }

        foreach (var name in new[] { "Multiply", "Add", "Subtract", "Decimal", "Divide", "Separator" })
        {
            keys.Add(name);
        }

        return keys;
    }
}
