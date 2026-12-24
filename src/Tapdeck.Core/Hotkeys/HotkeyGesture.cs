namespace Tapdeck.Core.Hotkeys;

/// <summary>
/// A hotkey: modifier keys plus one key.
/// </summary>
/// <param name="Modifiers">The modifier keys that must be held.</param>
/// <param name="Key">
/// The key, as the name of a WPF <c>System.Windows.Input.Key</c> value such as <c>F1</c> or <c>NumPad5</c>.
/// Tapdeck.Core has no WPF reference, so the name is kept as text and resolved to a virtual-key code by the app.
/// </param>
public sealed record HotkeyGesture(HotkeyModifiers Modifiers, string Key)
{
    /// <summary>A label such as <c>Ctrl+Alt+F1</c>. Modifiers always appear in the order Ctrl, Alt, Shift, Win.</summary>
    public string ToDisplayString()
    {
        var parts = new List<string>(5);

        if (Modifiers.HasFlag(HotkeyModifiers.Ctrl))
        {
            parts.Add("Ctrl");
        }

        if (Modifiers.HasFlag(HotkeyModifiers.Alt))
        {
            parts.Add("Alt");
        }

        if (Modifiers.HasFlag(HotkeyModifiers.Shift))
        {
            parts.Add("Shift");
        }

        if (Modifiers.HasFlag(HotkeyModifiers.Win))
        {
            parts.Add("Win");
        }

        var key = HotkeyKeyNames.ToDisplayName(Key);
        if (key.Length > 0)
        {
            parts.Add(key);
        }

        return parts.Count == 0 ? "None" : string.Join('+', parts);
    }
}
