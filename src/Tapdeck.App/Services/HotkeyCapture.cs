using System.Windows.Input;
using Tapdeck.Core.Hotkeys;

namespace Tapdeck.App.Services;

/// <summary>What a key press means to the hotkey capture box.</summary>
public enum HotkeyCaptureKind
{
    /// <summary>A modifier on its own. Wait for the real key.</summary>
    Ignored,

    /// <summary>Tab (or Shift+Tab) on its own: keep moving through the window instead of trapping the keyboard in the box.</summary>
    PassThrough,

    /// <summary>Esc with no modifier: leave capture and keep the current hotkey.</summary>
    Cancelled,

    /// <summary>Backspace or Delete with no modifier: remove the hotkey.</summary>
    Cleared,

    /// <summary>A valid gesture. <see cref="HotkeyCaptureOutcome.Gesture"/> is set.</summary>
    Captured,

    /// <summary>The gesture breaks the rules. Not applied; <see cref="HotkeyCaptureOutcome.Message"/> says why.</summary>
    Rejected,
}

public sealed record HotkeyCaptureOutcome(HotkeyCaptureKind Kind, HotkeyGesture? Gesture = null, string? Message = null);

/// <summary>The decisions behind the hotkey capture box, apart from the control, so they can be tested.</summary>
public static class HotkeyCapture
{
    /// <param name="key">The pressed key. Pass <c>SystemKey</c> when WPF reports <see cref="Key.System"/> (Alt held).</param>
    /// <param name="modifiers">The modifier keys held down.</param>
    public static HotkeyCaptureOutcome Evaluate(Key key, ModifierKeys modifiers)
    {
        if (IsModifierKey(key) || key is Key.None or Key.System or Key.DeadCharProcessed or Key.ImeProcessed)
        {
            return new HotkeyCaptureOutcome(HotkeyCaptureKind.Ignored);
        }

        if (key == Key.Tab && (modifiers & ~ModifierKeys.Shift) == ModifierKeys.None)
        {
            return new HotkeyCaptureOutcome(HotkeyCaptureKind.PassThrough);
        }

        if (modifiers == ModifierKeys.None)
        {
            switch (key)
            {
                case Key.Escape:
                    return new HotkeyCaptureOutcome(HotkeyCaptureKind.Cancelled);
                case Key.Back or Key.Delete:
                    return new HotkeyCaptureOutcome(HotkeyCaptureKind.Cleared);
            }
        }

        var gesture = new HotkeyGesture(ToHotkeyModifiers(modifiers), key.ToString());

        var rule = HotkeyRules.Validate(gesture);
        if (!rule.IsValid)
        {
            return new HotkeyCaptureOutcome(HotkeyCaptureKind.Rejected, Message: rule.Reason);
        }

        if (!HotkeyKeyMap.TryGetVirtualKey(gesture.Key, out _))
        {
            return new HotkeyCaptureOutcome(
                HotkeyCaptureKind.Rejected,
                Message: $"{HotkeyKeyNames.ToDisplayName(gesture.Key)} can't be used as a hotkey.");
        }

        return new HotkeyCaptureOutcome(HotkeyCaptureKind.Captured, gesture);
    }

    public static HotkeyModifiers ToHotkeyModifiers(ModifierKeys modifiers)
    {
        var result = HotkeyModifiers.None;
        if (modifiers.HasFlag(ModifierKeys.Control))
        {
            result |= HotkeyModifiers.Ctrl;
        }

        if (modifiers.HasFlag(ModifierKeys.Alt))
        {
            result |= HotkeyModifiers.Alt;
        }

        if (modifiers.HasFlag(ModifierKeys.Shift))
        {
            result |= HotkeyModifiers.Shift;
        }

        if (modifiers.HasFlag(ModifierKeys.Windows))
        {
            result |= HotkeyModifiers.Win;
        }

        return result;
    }

    private static bool IsModifierKey(Key key) =>
        key is Key.LeftCtrl or Key.RightCtrl or Key.LeftAlt or Key.RightAlt
            or Key.LeftShift or Key.RightShift or Key.LWin or Key.RWin;
}
