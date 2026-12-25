using Tapdeck.Core.Hotkeys;

namespace Tapdeck.App.Services;

/// <summary>What happened when a hotkey was applied.</summary>
public enum HotkeyStatus
{
    /// <summary>Registered with Windows, so it works from any application.</summary>
    Registered,

    /// <summary>Another application already owns this combination (Win32 error 1409).</summary>
    InUse,

    /// <summary>The gesture breaks the hotkey rules, or its key name is not a key Windows can register. It is kept, not registered.</summary>
    Invalid,

    /// <summary>Another binding in Tapdeck has the same gesture and came first. Windows was not asked.</summary>
    DuplicateInApp,
}

/// <summary>One hotkey to register.</summary>
/// <param name="Key">Who owns it: a sound's id, or <c>stopall</c>. Warnings are keyed by it.</param>
/// <param name="Label">A name to show in messages: the sound's name, or "Stop All".</param>
/// <param name="Gesture">The modifiers and key.</param>
public sealed record HotkeyBinding(string Key, string Label, HotkeyGesture Gesture);

/// <summary>The outcome for one binding. <paramref name="Message"/> is a sentence for the user, or null when registered.</summary>
public sealed record HotkeyResult(HotkeyBinding Binding, HotkeyStatus Status, string? Message);

/// <summary>Global hotkeys: registers them with Windows and reports presses. Use from the UI thread only.</summary>
public interface IHotkeyService : IDisposable
{
    /// <summary>Raised on the UI thread with the binding's key when a registered hotkey is pressed.</summary>
    event Action<string>? HotkeyPressed;

    /// <summary>
    /// Replaces every registration with <paramref name="bindings"/> and returns one result per binding, in order. While
    /// <see cref="Suspend"/> is in effect nothing is registered with Windows: the checks that need no OS call still run, and
    /// the OS outcome comes from <see cref="Resume"/>.
    /// </summary>
    IReadOnlyList<HotkeyResult> Apply(IReadOnlyList<HotkeyBinding> bindings);

    /// <summary>Unregisters everything so a keystroke reaches the app (a registered hotkey swallows its own keystroke).</summary>
    void Suspend();

    /// <summary>Registers the last applied bindings again and returns their results.</summary>
    IReadOnlyList<HotkeyResult> Resume();
}
