namespace Tapdeck.Core.Hotkeys;

/// <summary>
/// Modifier keys of a hotkey. The values match the Win32 <c>MOD_*</c> constants used by
/// <c>RegisterHotKey</c> (MOD_ALT = 1, MOD_CONTROL = 2, MOD_SHIFT = 4, MOD_WIN = 8).
/// </summary>
[Flags]
public enum HotkeyModifiers
{
    None = 0,
    Alt = 1,
    Ctrl = 2,
    Shift = 4,
    Win = 8,
}
