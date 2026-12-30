using System.Text.Json;
using Tapdeck.Core.Persistence;

namespace Tapdeck.Core.Profiles;

public sealed class ProfileStore : IProfileStore
{
    public async Task<Profile> LoadAsync(string path, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);

        var bytes = await File.ReadAllBytesAsync(path, cancellationToken).ConfigureAwait(false);
        return Parse(bytes, path);
    }

    public async Task SaveAsync(string path, Profile profile, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        ArgumentNullException.ThrowIfNull(profile);

        // Serialize first: if this throws, no file has been touched.
        var bytes = JsonSerializer.SerializeToUtf8Bytes(
            profile with { Version = VersionNeededBy(profile) },
            TapdeckJson.Options);

        await AtomicFile.WriteAllBytesAsync(path, bytes, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>
    /// The oldest format that can hold the profile. Tapdeck 1.1.0 and earlier reject the word "loop" as a damaged file, so only
    /// a profile that uses it is marked version 2, which they report as saved by a newer version. Every other profile stays
    /// readable by them.
    /// </summary>
    private static int VersionNeededBy(Profile profile) =>
        profile.Sounds.Any(sound => sound.Mode == PlaybackMode.Loop) ? 2 : 1;

    /// <summary>
    /// Says where in the file the problem is, in terms a user can find ("sounds[1].mode", "line 4"), without the
    /// serializer's internal wording, which names .NET types. The full technical message stays on the inner exception.
    /// </summary>
    private static string DescribeLocation(JsonException ex)
    {
        // "$" is the document root, "$.sounds[1].mode" is a position inside it.
        var where = ex.Path is { Length: > 2 } p && p.StartsWith("$.", StringComparison.Ordinal) ? p[2..] : null;
        var line = ex.LineNumber is { } n ? $"line {n + 1}" : null; // LineNumber is zero-based

        return (where, line) switch
        {
            (not null, not null) => $"Problem at {where} ({line}).",
            (not null, null) => $"Problem at {where}.",
            (null, not null) => $"Problem at {line}.",
            _ => "The file is not valid JSON.",
        };
    }

    private static Profile Parse(byte[] bytes, string path)
    {
        var fileName = Path.GetFileName(path);

        Profile? profile;
        try
        {
            profile = JsonSerializer.Deserialize<Profile>(TapdeckJson.SkipBom(bytes), TapdeckJson.Options);
        }
        catch (JsonException ex)
        {
            throw new ProfileFormatException(
                ProfileFormatError.Corrupt,
                path,
                $"'{fileName}' isn't a valid Tapdeck profile. {DescribeLocation(ex)}",
                ex);
        }

        if (profile is null)
        {
            throw new ProfileFormatException(
                ProfileFormatError.Corrupt,
                path,
                $"'{fileName}' isn't a valid Tapdeck profile. The file does not contain a profile.");
        }

        if (profile.Version > Profile.CurrentVersion)
        {
            throw new ProfileFormatException(
                ProfileFormatError.NewerVersion,
                path,
                $"'{fileName}' was saved by a newer version of Tapdeck " +
                $"(profile format {profile.Version}; this version reads up to format {Profile.CurrentVersion}).");
        }

        if (profile.Version < 1)
        {
            throw new ProfileFormatException(
                ProfileFormatError.Corrupt,
                path,
                $"'{fileName}' isn't a valid Tapdeck profile. Its format version is {profile.Version}.");
        }

        return ProfileNormalizer.Normalize(profile);
    }
}
