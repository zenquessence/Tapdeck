using Tapdeck.Core.Hotkeys;

namespace Tapdeck.Core.Profiles;

/// <summary>One sound button in a profile.</summary>
public sealed record SoundEntry
{
    /// <summary>Stable identity of the sound inside the app. Generated on load if the file has none.</summary>
    public Guid Id { get; init; }

    public string Name { get; init; } = string.Empty;

    /// <summary>Absolute path of the audio file.</summary>
    public string FilePath { get; init; } = string.Empty;

    /// <summary>Linear gain from 0 (silent) to 1 (full scale).</summary>
    public float Volume { get; init; } = 1f;

    public PlaybackMode Mode { get; init; } = PlaybackMode.Overlap;

    /// <summary>The tile's tint. Tapdeck 1.1.0 and earlier ignore it.</summary>
    public TileColor Color { get; init; } = TileColor.None;

    /// <summary>
    /// The sound's hotkey, if any. A stored gesture that breaks <see cref="HotkeyRules"/> is still kept here,
    /// so saving the profile does not silently delete it. It is simply not registered.
    /// </summary>
    public HotkeyGesture? Hotkey { get; init; }
}
