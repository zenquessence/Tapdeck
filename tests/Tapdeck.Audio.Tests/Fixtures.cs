namespace Tapdeck.Audio.Tests;

/// <summary>Paths of the audio files committed (or supplied) under <c>Fixtures</c>.</summary>
internal static class Fixtures
{
    private static string Path(string name) => RepoPaths.Combine("tests", "Tapdeck.Audio.Tests", "Fixtures", name);

    /// <summary>
    /// 2 s, 440 Hz sine, mono, 44.1 kHz, amplitude 0.125, encoded at 64 kbps with NAudio's Media Foundation MP3 encoder
    /// (<c>MediaFoundationEncoder.EncodeToMp3</c>). Committed to the repo.
    /// </summary>
    public static string Mp3 => Path("sine-440-mono-44100.mp3");

    /// <summary>
    /// 2 s, 440 Hz sine, mono, 44.1 kHz, FLAC. Supplied by the project owner, not generated here, so it also checks that a
    /// FLAC from a real encoder decodes. Tests that use it fail, not skip, when it is missing.
    /// </summary>
    public static string Flac => Path("sample.flac");

    /// <summary>Fails the calling test with an instruction if <paramref name="path"/> does not exist.</summary>
    public static string MustExist(string path)
    {
        Assert.True(
            File.Exists(path),
            $"The test fixture is missing: {path}. " +
            "Add the file at that path. This test is required to run, so it fails instead of skipping.");
        return path;
    }
}
