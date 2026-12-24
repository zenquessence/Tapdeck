namespace Tapdeck.Audio.Tests;

/// <summary>The format facts stored in a FLAC file's STREAMINFO block.</summary>
internal readonly record struct FlacInfo(int SampleRate, int Channels, int BitsPerSample, long TotalSamples)
{
    public double Seconds => (double)TotalSamples / SampleRate;

    /// <summary>
    /// Reads STREAMINFO, which is always the first metadata block: "fLaC", a 4-byte block header, then 34 bytes of which
    /// bytes 10 to 17 hold the sample rate (20 bits), channels minus one (3 bits), bits per sample minus one (5 bits)
    /// and the total number of samples per channel (36 bits).
    /// </summary>
    public static FlacInfo Read(string path)
    {
        var b = File.ReadAllBytes(path);
        Assert.True(b.Length >= 42, $"'{path}' is too short to be a FLAC file.");
        Assert.Equal("fLaC", System.Text.Encoding.ASCII.GetString(b, 0, 4));
        Assert.Equal(0, b[4] & 0x7F); // first block must be STREAMINFO

        var sampleRate = (b[18] << 12) | (b[19] << 4) | (b[20] >> 4);
        var channels = ((b[20] >> 1) & 0x7) + 1;
        var bits = (((b[20] & 0x1) << 4) | (b[21] >> 4)) + 1;
        var total = ((long)(b[21] & 0xF) << 32) | ((long)b[22] << 24) | ((long)b[23] << 16) | ((long)b[24] << 8) | b[25];

        return new FlacInfo(sampleRate, channels, bits, total);
    }
}
