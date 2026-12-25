namespace Tapdeck.Audio;

/// <summary>The two outputs every sound plays to.</summary>
public enum OutputRole
{
    /// <summary>The device you listen on. When its saved device is missing it falls back to the system default.</summary>
    Monitor,

    /// <summary>The virtual cable that other applications record from. When its device is missing it stays silent.</summary>
    Cable,
}
