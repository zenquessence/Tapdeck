using System.IO;

namespace Tapdeck.App.Services;

/// <summary>Which files Tapdeck accepts as sounds.</summary>
public static class SupportedAudioFiles
{
    private static readonly string[] SupportedExtensions = [".wav", ".mp3", ".flac"];

    /// <summary>"WAV, MP3 or FLAC", for messages.</summary>
    public const string FormatsText = "WAV, MP3 or FLAC";

    /// <summary>True for a path ending in .wav, .mp3 or .flac, in any letter case. Blank or extensionless paths are not supported.</summary>
    public static bool IsSupported(string? path)
    {
        if (string.IsNullOrWhiteSpace(path))
        {
            return false;
        }

        var extension = Path.GetExtension(path);
        foreach (var supported in SupportedExtensions)
        {
            if (string.Equals(extension, supported, StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }
        }

        return false;
    }
}
