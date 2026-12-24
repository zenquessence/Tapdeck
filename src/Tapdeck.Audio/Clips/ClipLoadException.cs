namespace Tapdeck.Audio.Clips;

/// <summary>
/// A clip file could not be turned into audio. <see cref="Exception.Message"/> is short and written for the user
/// (it is shown on a broken button); the underlying exception, if any, is in <see cref="Exception.InnerException"/>.
/// </summary>
public sealed class ClipLoadException : Exception
{
    public ClipLoadException(ClipLoadFailure failure, string? filePath, string message, Exception? innerException = null)
        : base(message, innerException)
    {
        Failure = failure;
        FilePath = filePath;
    }

    public ClipLoadFailure Failure { get; }

    public string? FilePath { get; }
}
