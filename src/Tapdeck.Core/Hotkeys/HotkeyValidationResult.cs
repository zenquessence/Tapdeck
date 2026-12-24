namespace Tapdeck.Core.Hotkeys;

/// <summary>The outcome of checking a hotkey against <see cref="HotkeyRules"/>.</summary>
/// <param name="IsValid">True when the hotkey may be registered.</param>
/// <param name="Reason">When invalid, a message suitable for showing to the user. Null when valid.</param>
public readonly record struct HotkeyValidationResult(bool IsValid, string? Reason)
{
    public static HotkeyValidationResult Valid { get; } = new(true, null);

    public static HotkeyValidationResult Invalid(string reason) => new(false, reason);
}
