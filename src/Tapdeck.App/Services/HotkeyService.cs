using Tapdeck.Core.Hotkeys;

namespace Tapdeck.App.Services;

/// <summary>
/// Registers global hotkeys with Windows. Every gesture is checked with <see cref="HotkeyRules"/> and resolved to a virtual key
/// before Windows is asked; two bindings with the same gesture are caught first (the first wins). Ids come from a pool so a
/// registration never reuses an id that is still live. Use from the UI thread only.
/// </summary>
public sealed class HotkeyService : IHotkeyService
{
    private const int FirstId = 0x1000;
    private const int ErrorHotkeyAlreadyRegistered = 1409;

    private readonly IHotkeyNative _native;
    private readonly Dictionary<int, string> _activeIds = [];
    private readonly Stack<int> _freeIds = new();
    private int _nextId = FirstId;

    private IReadOnlyList<HotkeyBinding> _bindings = [];
    private IReadOnlyList<HotkeyResult> _results = [];
    private bool _suspended;
    private bool _disposed;

    /// <summary>Uses a real message-only window. Create on the UI thread.</summary>
    public HotkeyService()
        : this(new Win32HotkeyNative())
    {
    }

    public HotkeyService(IHotkeyNative native)
    {
        ArgumentNullException.ThrowIfNull(native);
        _native = native;
        _native.HotkeyPressed += OnNativePressed;
    }

    public event Action<string>? HotkeyPressed;

    public IReadOnlyList<HotkeyResult> Apply(IReadOnlyList<HotkeyBinding> bindings)
    {
        ArgumentNullException.ThrowIfNull(bindings);
        ObjectDisposedException.ThrowIf(_disposed, this);

        _bindings = bindings.ToList();
        return Evaluate();
    }

    public void Suspend()
    {
        if (_disposed || _suspended)
        {
            return;
        }

        _suspended = true;
        UnregisterAll();
    }

    public IReadOnlyList<HotkeyResult> Resume()
    {
        if (_disposed || !_suspended)
        {
            return _results;
        }

        _suspended = false;
        return Evaluate();
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        UnregisterAll();
        _disposed = true;
        _native.HotkeyPressed -= OnNativePressed;
        _native.Dispose();
    }

    private IReadOnlyList<HotkeyResult> Evaluate()
    {
        UnregisterAll();

        var results = new List<HotkeyResult>(_bindings.Count);
        var claimed = new Dictionary<(HotkeyModifiers, uint), HotkeyBinding>();

        foreach (var binding in _bindings)
        {
            var gesture = binding.Gesture;

            var rule = HotkeyRules.Validate(gesture);
            if (!rule.IsValid)
            {
                results.Add(new HotkeyResult(binding, HotkeyStatus.Invalid, rule.Reason));
                continue;
            }

            if (!HotkeyKeyMap.TryGetVirtualKey(gesture.Key, out var virtualKey))
            {
                results.Add(new HotkeyResult(
                    binding,
                    HotkeyStatus.Invalid,
                    $"'{gesture.Key}' isn't a key Windows can use as a hotkey."));
                continue;
            }

            var gestureKey = (gesture.Modifiers, virtualKey);
            if (claimed.TryGetValue(gestureKey, out var first))
            {
                results.Add(new HotkeyResult(binding, HotkeyStatus.DuplicateInApp, $"It's already assigned to {first.Label}."));
                continue;
            }

            claimed[gestureKey] = binding;

            if (_suspended)
            {
                // Nothing is registered while suspended. Resume asks Windows and reports any conflict then.
                results.Add(new HotkeyResult(binding, HotkeyStatus.Registered, null));
                continue;
            }

            results.Add(Register(binding, virtualKey));
        }

        _results = results;
        return results;
    }

    private HotkeyResult Register(HotkeyBinding binding, uint virtualKey)
    {
        var id = RentId();
        var error = _native.Register(id, HotkeyKeyMap.ToNativeModifiers(binding.Gesture.Modifiers), virtualKey);

        if (error == 0)
        {
            _activeIds[id] = binding.Key;
            return new HotkeyResult(binding, HotkeyStatus.Registered, null);
        }

        _freeIds.Push(id);

        return error == ErrorHotkeyAlreadyRegistered
            ? new HotkeyResult(binding, HotkeyStatus.InUse, "It's in use by another application.")
            : new HotkeyResult(binding, HotkeyStatus.Invalid, $"Windows refused it (error {error}).");
    }

    private int RentId() => _freeIds.Count > 0 ? _freeIds.Pop() : _nextId++;

    private void UnregisterAll()
    {
        foreach (var id in _activeIds.Keys)
        {
            _native.Unregister(id);
            _freeIds.Push(id);
        }

        _activeIds.Clear();
    }

    private void OnNativePressed(int id)
    {
        if (_activeIds.TryGetValue(id, out var key))
        {
            HotkeyPressed?.Invoke(key);
        }
    }
}
