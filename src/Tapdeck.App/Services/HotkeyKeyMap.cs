using System.Windows.Input;
using Tapdeck.Core.Hotkeys;

namespace Tapdeck.App.Services;

/// <summary>Turns a stored gesture into the numbers <c>RegisterHotKey</c> takes.</summary>
public static class HotkeyKeyMap
{
    private const HotkeyModifiers AllModifiers =
        HotkeyModifiers.Alt | HotkeyModifiers.Ctrl | HotkeyModifiers.Shift | HotkeyModifiers.Win;

    /// <summary>
    /// Resolves a WPF <see cref="Key"/> name such as <c>F5</c> or <c>NumPad5</c> to a virtual-key code. Returns false for a name
    /// that is not a key, or a key with no virtual-key code.
    /// </summary>
    public static bool TryGetVirtualKey(string? keyName, out uint virtualKey)
    {
        virtualKey = 0;

        var name = keyName?.Trim();
        // Enum.TryParse also accepts numbers ("5") and lists ("A, B"), which are not key names.
        if (string.IsNullOrEmpty(name) || !char.IsLetter(name[0]) || !name.All(char.IsLetterOrDigit))
        {
            return false;
        }

        if (!Enum.TryParse<Key>(name, ignoreCase: true, out var key) || !Enum.IsDefined(key) || key == Key.None)
        {
            return false;
        }

        var code = KeyInterop.VirtualKeyFromKey(key);
        if (code <= 0)
        {
            return false;
        }

        virtualKey = (uint)code;
        return true;
    }

    /// <summary>The <c>MOD_*</c> flags for a gesture. <see cref="HotkeyModifiers"/> uses the same values.</summary>
    public static uint ToNativeModifiers(HotkeyModifiers modifiers) => (uint)(modifiers & AllModifiers);
}
