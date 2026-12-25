namespace Tapdeck.App.Services;

/// <summary>The Windows calls behind <see cref="HotkeyService"/>. A seam so the rules around them can be tested without the OS.</summary>
public interface IHotkeyNative : IDisposable
{
    /// <summary>Raised with the registration id when Windows sends <c>WM_HOTKEY</c>.</summary>
    event Action<int>? HotkeyPressed;

    /// <summary>Registers a hotkey. Returns 0 on success, otherwise the Win32 error code (1409 when another program owns it).</summary>
    int Register(int id, uint modifiers, uint virtualKey);

    void Unregister(int id);
}
