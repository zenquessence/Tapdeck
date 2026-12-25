using Tapdeck.App.ViewModels;

namespace Tapdeck.App.Services;

/// <summary>
/// Sits between the board and <see cref="IHotkeyService"/>: sends the bindings, and turns every result that is not
/// <see cref="HotkeyStatus.Registered"/> into a keyed warning (<c>hotkey:&lt;key&gt;</c>). A warning clears as soon as its binding
/// registers, changes, or goes away. Use from the UI thread only.
/// </summary>
public sealed class HotkeyManager : IDisposable
{
    public const string StopAllKey = "stopall";

    private readonly IHotkeyService _service;
    private readonly WarningsViewModel _warnings;
    private readonly HashSet<string> _warned = [];

    public HotkeyManager(IHotkeyService service, WarningsViewModel warnings)
    {
        ArgumentNullException.ThrowIfNull(service);
        ArgumentNullException.ThrowIfNull(warnings);
        _service = service;
        _warnings = warnings;
        _service.HotkeyPressed += OnPressed;
    }

    /// <summary>Raised on the UI thread with the owner's key (a sound id, or <see cref="StopAllKey"/>).</summary>
    public event Action<string>? Pressed;

    public static string WarningKeyFor(string bindingKey) => $"hotkey:{bindingKey}";

    /// <summary>Registers <paramref name="bindings"/> in place of the previous set and updates the warnings.</summary>
    public void Apply(IReadOnlyList<HotkeyBinding> bindings) => Report(_service.Apply(bindings));

    /// <summary>Unregisters everything while a hotkey is being captured.</summary>
    public void Suspend() => _service.Suspend();

    /// <summary>Registers again after capture and updates the warnings, since another program may have taken a key meanwhile.</summary>
    public void Resume() => Report(_service.Resume());

    public void Dispose()
    {
        _service.HotkeyPressed -= OnPressed;
        _service.Dispose();
    }

    private void OnPressed(string key) => Pressed?.Invoke(key);

    private void Report(IReadOnlyList<HotkeyResult> results)
    {
        var stillWarned = new HashSet<string>();

        foreach (var result in results)
        {
            var warningKey = WarningKeyFor(result.Binding.Key);

            if (result.Status == HotkeyStatus.Registered)
            {
                _warnings.Clear(warningKey);
                continue;
            }

            var shown = result.Binding.Gesture.ToDisplayString();
            _warnings.Set(warningKey, $"{result.Binding.Label}: hotkey {shown} isn't active. {result.Message}");
            stillWarned.Add(warningKey);
        }

        foreach (var gone in _warned.Where(key => !stillWarned.Contains(key)))
        {
            _warnings.Clear(gone);
        }

        _warned.Clear();
        _warned.UnionWith(stillWarned);
    }
}
