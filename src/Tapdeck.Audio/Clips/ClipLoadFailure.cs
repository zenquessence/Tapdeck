namespace Tapdeck.Audio.Clips;

/// <summary>Why a clip could not be loaded.</summary>
public enum ClipLoadFailure
{
    /// <summary>There is no file at the path (or no path was given).</summary>
    FileNotFound,

    /// <summary>
    /// The file exists but is not audio Tapdeck can decode: wrong format, damaged, empty, or it holds no audio.
    /// </summary>
    UnsupportedOrCorrupt,

    /// <summary>The decoded clip does not fit in memory.</summary>
    OutOfMemory,

    /// <summary>The file exists but could not be opened: in use by another program, no permission, or an I/O error.</summary>
    Unreadable,
}
