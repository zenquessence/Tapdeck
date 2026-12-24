namespace Tapdeck.Core.Profiles;

public interface IProfileStore
{
    /// <summary>Reads a profile file.</summary>
    /// <exception cref="ProfileFormatException">The file is not a usable profile (corrupt, or from a newer version).</exception>
    /// <exception cref="IOException">The file is missing or cannot be read. A missing file is a <see cref="FileNotFoundException"/>.</exception>
    Task<Profile> LoadAsync(string path, CancellationToken cancellationToken = default);

    /// <summary>Writes a profile file atomically. The existing file is untouched if anything fails.</summary>
    Task SaveAsync(string path, Profile profile, CancellationToken cancellationToken = default);
}
