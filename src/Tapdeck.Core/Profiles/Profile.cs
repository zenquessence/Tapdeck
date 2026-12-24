namespace Tapdeck.Core.Profiles;

/// <summary>A soundboard: the ordered list of sounds. The order is the order of the buttons in the grid.</summary>
public sealed record Profile
{
    /// <summary>The profile file format version this build reads and writes.</summary>
    public const int CurrentVersion = 1;

    public int Version { get; init; } = CurrentVersion;

    public IReadOnlyList<SoundEntry> Sounds { get; init; } = [];
}
