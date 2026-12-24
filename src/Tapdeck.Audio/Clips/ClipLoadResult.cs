using System.Diagnostics.CodeAnalysis;

namespace Tapdeck.Audio.Clips;

/// <summary>The outcome of loading a clip: either the clip, or why it could not be loaded.</summary>
public sealed record ClipLoadResult
{
    private ClipLoadResult()
    {
    }

    /// <summary>The loaded clip. Null when loading failed.</summary>
    public PreloadedClip? Clip { get; private init; }

    /// <summary>Why loading failed. Null when it succeeded.</summary>
    public ClipLoadFailure? Failure { get; private init; }

    /// <summary>A short message for the user when loading failed. Empty when it succeeded.</summary>
    public string Message { get; private init; } = string.Empty;

    [MemberNotNullWhen(true, nameof(Clip))]
    public bool Succeeded => Clip is not null;

    public static ClipLoadResult Success(PreloadedClip clip)
    {
        ArgumentNullException.ThrowIfNull(clip);
        return new ClipLoadResult { Clip = clip };
    }

    public static ClipLoadResult Failed(ClipLoadFailure failure, string message) =>
        new() { Failure = failure, Message = message };
}
