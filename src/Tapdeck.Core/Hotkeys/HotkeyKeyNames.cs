using System.Globalization;

namespace Tapdeck.Core.Hotkeys;

/// <summary>
/// Turns key names (the names of WPF's <c>System.Windows.Input.Key</c> enum, which is what profiles store)
/// into short, readable labels for the UI.
/// </summary>
public static class HotkeyKeyNames
{
    private static readonly Dictionary<string, string> DisplayNames = BuildDisplayNames();

    /// <summary>Returns the label for a key name, or the trimmed name itself when there is no friendlier label.</summary>
    public static string ToDisplayName(string? key)
    {
        var name = key?.Trim();
        if (string.IsNullOrEmpty(name))
        {
            return string.Empty;
        }

        return DisplayNames.TryGetValue(name, out var display) ? display : name;
    }

    private static Dictionary<string, string> BuildDisplayNames()
    {
        var map = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            ["Return"] = "Enter",
            ["Enter"] = "Enter",
            ["Escape"] = "Esc",
            ["Back"] = "Backspace",
            ["Prior"] = "Page Up",
            ["PageUp"] = "Page Up",
            ["Next"] = "Page Down",
            ["PageDown"] = "Page Down",
            ["Capital"] = "Caps Lock",
            ["CapsLock"] = "Caps Lock",
            ["Snapshot"] = "Print Screen",
            ["PrintScreen"] = "Print Screen",
            ["Scroll"] = "Scroll Lock",
            ["NumLock"] = "Num Lock",

            ["Multiply"] = "Num *",
            ["Add"] = "Num +",
            ["Subtract"] = "Num -",
            ["Decimal"] = "Num .",
            ["Divide"] = "Num /",
            ["Separator"] = "Num Separator",

            ["OemTilde"] = "`",
            ["OemMinus"] = "-",
            ["OemPlus"] = "=",
            ["OemOpenBrackets"] = "[",
            ["OemCloseBrackets"] = "]",
            ["OemPipe"] = "\\",
            ["OemBackslash"] = "\\",
            ["OemSemicolon"] = ";",
            ["OemQuotes"] = "'",
            ["OemComma"] = ",",
            ["OemPeriod"] = ".",
            ["OemQuestion"] = "/",
        };

        for (var i = 0; i <= 9; i++)
        {
            var digit = i.ToString(CultureInfo.InvariantCulture);
            map[$"D{digit}"] = digit;
            map[$"NumPad{digit}"] = $"Num {digit}";
        }

        return map;
    }
}
