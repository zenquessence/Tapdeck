namespace Tapdeck.Core.Profiles;

/// <summary>A soundboard: the ordered list of sounds. The order is the order of the buttons in the grid.</summary>
public sealed record Profile
{
    /// <summary>
    /// The newest profile file format this build reads. Version 2 added <see cref="PlaybackMode.Loop"/>.
    /// Files are saved in the oldest format that can hold them, see <see cref="ProfileStore.SaveAsync"/>.
    /// </summary>
    public const int CurrentVersion = 2;

    public int Version { get; init; } = CurrentVersion;

    public IReadOnlyList<SoundEntry> Sounds { get; init; } = [];
}
