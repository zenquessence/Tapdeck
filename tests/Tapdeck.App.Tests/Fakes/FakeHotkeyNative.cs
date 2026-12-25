using Tapdeck.App.Services;

namespace Tapdeck.App.Tests.Fakes;

/// <summary>Stands in for Windows: remembers what is registered and refuses the combinations a test marks as taken.</summary>
internal sealed class FakeHotkeyNative : IHotkeyNative
{
    private readonly Dictionary<int, (uint Modifiers, uint VirtualKey)> _active = [];

    /// <summary>Win32 error to return when a (modifiers, virtual key) pair is registered. Missing means success.</summary>
    public Dictionary<(uint Modifiers, uint VirtualKey), int> Errors { get; } = [];

    /// <summary>Every call to <see cref="Register"/>, including refused ones.</summary>
    public List<(int Id, uint Modifiers, uint VirtualKey)> RegisterCalls { get; } = [];

    public IReadOnlyCollection<(uint Modifiers, uint VirtualKey)> Active => _active.Values;

    public bool Disposed { get; private set; }

    public event Action<int>? HotkeyPressed;

    public int Register(int id, uint modifiers, uint virtualKey)
    {
        RegisterCalls.Add((id, modifiers, virtualKey));

        if (Errors.TryGetValue((modifiers, virtualKey), out var error))
        {
            return error;
        }

        if (_active.ContainsKey(id))
        {
            throw new InvalidOperationException($"Id {id} is registered twice.");
        }

        _active[id] = (modifiers, virtualKey);
        return 0;
    }

    public void Unregister(int id) => _active.Remove(id);

    /// <summary>Plays the part of Windows sending WM_HOTKEY for the registration that has this gesture.</summary>
    public void Press(uint modifiers, uint virtualKey)
    {
        var id = _active.Single(pair => pair.Value == (modifiers, virtualKey)).Key;
        HotkeyPressed?.Invoke(id);
    }

    public void PressId(int id) => HotkeyPressed?.Invoke(id);

    public void Dispose() => Disposed = true;
}
