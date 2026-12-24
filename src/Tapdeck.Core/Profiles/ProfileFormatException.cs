namespace Tapdeck.Core.Profiles;

public enum ProfileFormatError
{
    /// <summary>The file is not valid profile JSON (bad syntax, wrong value types, unknown enum text, empty file).</summary>
    Corrupt,

    /// <summary>The file was written by a newer version of Tapdeck than this one.</summary>
    NewerVersion,
}

/// <summary>
/// Thrown when a profile file can be read but is not a profile this build can use.
/// Missing files and I/O failures are not wrapped: they surface as the usual <see cref="IOException"/> types.
/// The message is written for the user.
/// </summary>
public sealed class ProfileFormatException : Exception
{
    public ProfileFormatException(ProfileFormatError error, string? filePath, string message, Exception? innerException = null)
        : base(message, innerException)
    {
        Error = error;
        FilePath = filePath;
    }

    public ProfileFormatError Error { get; }

    public string? FilePath { get; }
}
