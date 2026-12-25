using Tapdeck.App.Services;

namespace Tapdeck.App.Tests.Services;

public class SupportedAudioFilesTests
{
    [Theory]
    [InlineData("boom.wav")]
    [InlineData("boom.WAV")]
    [InlineData(@"C:\sounds\Song.Mp3")]
    [InlineData(@"C:\sounds\clip.flac")]
    [InlineData(@"C:\sounds\CLIP.FLAC")]
    [InlineData(@"C:\my.sounds\take 2.wav")]
    public void Wav_mp3_and_flac_are_supported_in_any_letter_case(string path)
    {
        Assert.True(SupportedAudioFiles.IsSupported(path));
    }

    [Theory]
    [InlineData("notes.txt")]
    [InlineData("cover.png")]
    [InlineData("boom.wav.bak")]
    [InlineData("boom.ogg")]
    [InlineData("boom")]
    [InlineData(@"C:\sounds\wav")]
    [InlineData(@"C:\sounds\")]
    [InlineData("boom.")]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData(null)]
    public void Other_blank_or_extensionless_paths_are_not_supported(string? path)
    {
        Assert.False(SupportedAudioFiles.IsSupported(path));
    }
}
