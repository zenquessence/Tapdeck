namespace Tapdeck.Audio;

/// <summary>What happens when a sound is triggered while an earlier play of it is still sounding.</summary>
public enum RetriggerMode
{
    /// <summary>The new play starts on top of the earlier one, which keeps going.</summary>
    Overlap,

    /// <summary>
    /// The earlier plays of that sound fade out over <see cref="AudioConstants.StopFadeMilliseconds"/> while the new one
    /// starts from the beginning at full level.
    /// </summary>
    Restart,
}
