namespace Tapdeck.Core.Profiles;

/// <summary>What happens when a sound is triggered while it is already playing.</summary>
public enum PlaybackMode
{
    /// <summary>The new play starts on top of the one still playing.</summary>
    Overlap = 0,

    /// <summary>The earlier play fades out and the new one starts from the beginning.</summary>
    Restart = 1,

    /// <summary>The sound repeats until it is triggered again or everything is stopped.</summary>
    Loop = 2,
}
