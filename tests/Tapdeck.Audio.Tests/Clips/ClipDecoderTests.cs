using Tapdeck.Audio.Clips;

namespace Tapdeck.Audio.Tests.Clips;

public class ClipDecoderTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static string Wav(
        TempDirectory dir,
        string name,
        int sampleRate,
        int channels,
        WavSampleFormat format,
        double seconds,
        Func<int, int, float> sample)
    {
        var path = dir.FilePath(name);
        WavFile.Write(path, sampleRate, channels, format, (int)(sampleRate * seconds), sample);
        return path;
    }

    // ---- WAV: format, channels, sample rate --------------------------------------------------------------------

    [Fact]
    public void Mono_44100_wav_becomes_stereo_48000_with_the_right_length_pitch_and_level()
    {
        using var dir = new TempDirectory();
        var path = Wav(dir, "mono.wav", 44100, 1, WavSampleFormat.Pcm16, 2.0, WavFile.Sine(440, 0.5, 44100));

        var samples = ClipDecoder.Decode(path, Ct);

        var frames = samples.Length / ClipFormat.Channels;
        Assert.Equal(0, samples.Length % 2);
        Assert.InRange(frames, 96000 - 16, 96000 + 16); // 2 s at 48 kHz

        var middle = Signal.Middle(samples, 2);
        Assert.InRange(Signal.Frequency(middle, 2, 48000), 440 * 0.99, 440 * 1.01); // pitch survives the resample
        Assert.InRange(Signal.Rms(samples, 2, 0), 0.5 / Math.Sqrt(2) * 0.98, 0.5 / Math.Sqrt(2) * 1.02); // 0.3536
        Assert.InRange(Signal.Peak(samples, 2, 0), 0.49f, 0.51f);
    }

    [Fact]
    public void A_mono_clip_plays_equally_in_both_channels()
    {
        using var dir = new TempDirectory();
        var path = Wav(dir, "mono.wav", 44100, 1, WavSampleFormat.Pcm16, 0.5, WavFile.Sine(440, 0.5, 44100));

        var samples = ClipDecoder.Decode(path, Ct);

        Assert.True(Signal.Rms(samples, 2, 0) > 0.1);
        Assert.Equal(0f, Signal.MaxChannelDifference(samples));
    }

    [Fact]
    public void Stereo_48000_wav_passes_through_sample_for_sample()
    {
        using var dir = new TempDirectory();
        // Different tones left and right, so a swap or a mix-down would show.
        float Sample(int frame, int channel) =>
            (float)(0.4 * Math.Sin(2 * Math.PI * (channel == 0 ? 440 : 880) * frame / 48000));
        var path = Wav(dir, "stereo.wav", 48000, 2, WavSampleFormat.Pcm16, 0.25, Sample);

        var samples = ClipDecoder.Decode(path, Ct);

        Assert.Equal(12000 * 2, samples.Length);
        for (var frame = 0; frame < 12000; frame++)
        {
            for (var channel = 0; channel < 2; channel++)
            {
                var expected = WavFile.RoundTrip(Sample(frame, channel), WavSampleFormat.Pcm16);
                Assert.Equal(expected, samples[frame * 2 + channel], 1e-6f);
            }
        }
    }

    [Fact]
    public void A_24_bit_wav_decodes_with_full_precision()
    {
        using var dir = new TempDirectory();
        float Sample(int frame, int channel) =>
            (float)(0.7 * Math.Sin(2 * Math.PI * (channel == 0 ? 330 : 550) * frame / 48000));
        var path = Wav(dir, "24bit.wav", 48000, 2, WavSampleFormat.Pcm24, 0.25, Sample);

        var samples = ClipDecoder.Decode(path, Ct);

        Assert.Equal(12000 * 2, samples.Length);
        var worst = 0f;
        for (var frame = 0; frame < 12000; frame++)
        {
            for (var channel = 0; channel < 2; channel++)
            {
                var expected = WavFile.RoundTrip(Sample(frame, channel), WavSampleFormat.Pcm24);
                worst = Math.Max(worst, Math.Abs(expected - samples[frame * 2 + channel]));
            }
        }

        Assert.True(worst < 1e-6f, $"Largest error was {worst}.");
        Assert.True(Signal.Peak(samples, 2, 0) > 0.69f); // genuinely loud, not 16-bit-quantised silence
    }

    [Fact]
    public void A_32_bit_float_wav_at_22050_hz_is_upsampled_with_pitch_preserved()
    {
        using var dir = new TempDirectory();
        var path = Wav(dir, "float22k.wav", 22050, 1, WavSampleFormat.Float32, 2.0, WavFile.Sine(440, 0.5, 22050));

        var samples = ClipDecoder.Decode(path, Ct);

        Assert.InRange(samples.Length / 2, 96000 - 16, 96000 + 16);
        Assert.InRange(Signal.Frequency(Signal.Middle(samples, 2), 2, 48000), 440 * 0.99, 440 * 1.01);
        Assert.InRange(Signal.Rms(samples, 2, 0), 0.5 / Math.Sqrt(2) * 0.98, 0.5 / Math.Sqrt(2) * 1.02);
    }

    [Fact]
    public void A_96000_hz_stereo_wav_is_downsampled_with_each_channel_keeping_its_own_pitch()
    {
        using var dir = new TempDirectory();
        float Sample(int frame, int channel) =>
            (float)(0.4 * Math.Sin(2 * Math.PI * (channel == 0 ? 440 : 1000) * frame / 96000));
        var path = Wav(dir, "96k.wav", 96000, 2, WavSampleFormat.Pcm16, 2.0, Sample);

        var samples = ClipDecoder.Decode(path, Ct);

        Assert.InRange(samples.Length / 2, 96000 - 16, 96000 + 16);
        var middle = Signal.Middle(samples, 2);
        Assert.InRange(Signal.Frequency(middle, 2, 48000, channel: 0), 440 * 0.99, 440 * 1.01);
        Assert.InRange(Signal.Frequency(middle, 2, 48000, channel: 1), 1000 * 0.99, 1000 * 1.01);
    }

    [Fact]
    public void A_wav_with_no_samples_is_reported_as_containing_no_audio()
    {
        using var dir = new TempDirectory();
        var path = dir.FilePath("zero.wav");
        WavFile.Write(path, 44100, 1, WavSampleFormat.Pcm16, frames: 0, (_, _) => 0f);

        var ex = Assert.Throws<ClipLoadException>(() => ClipDecoder.Decode(path, Ct));

        Assert.Equal(ClipLoadFailure.UnsupportedOrCorrupt, ex.Failure);
        Assert.Contains("no audio", ex.Message, StringComparison.Ordinal);
        Assert.Equal(path, ex.FilePath);
    }

    // ---- WAV: more than two channels ---------------------------------------------------------------------------

    /// <summary>A source whose only signal is a sine on one channel, loud enough to measure.</summary>
    private static (double Left, double Right) DownmixedLevels(int channels, int signalChannel)
    {
        using var dir = new TempDirectory();
        float Sample(int frame, int channel) =>
            channel == signalChannel ? (float)(0.5 * Math.Sin(2 * Math.PI * 440 * frame / 48000)) : 0f;
        var path = Wav(dir, $"{channels}ch.wav", 48000, channels, WavSampleFormat.Float32, 0.5, Sample);

        var samples = ClipDecoder.Decode(path);

        return (Signal.Rms(samples, 2, 0), Signal.Rms(samples, 2, 1));
    }

    private const double SourceRms = 0.5 / 1.41421356237; // rms of a 0.5-amplitude sine
    private const double Minus3Db = 0.7071;

    [Theory]
    // channels, channel with the signal, expected left gain, expected right gain
    [InlineData(3, 0, 1.0, 0.0)]          // FL
    [InlineData(3, 1, 0.0, 1.0)]          // FR
    [InlineData(3, 2, Minus3Db, Minus3Db)] // FC
    [InlineData(4, 0, 1.0, 0.0)]          // FL
    [InlineData(4, 2, Minus3Db, 0.0)]     // BL
    [InlineData(4, 3, 0.0, Minus3Db)]     // BR
    [InlineData(5, 2, Minus3Db, Minus3Db)] // FC
    [InlineData(5, 3, Minus3Db, 0.0)]     // BL
    [InlineData(5, 4, 0.0, Minus3Db)]     // BR
    [InlineData(6, 0, 1.0, 0.0)]          // FL
    [InlineData(6, 1, 0.0, 1.0)]          // FR
    [InlineData(6, 2, Minus3Db, Minus3Db)] // FC (centre dialogue)
    [InlineData(6, 3, 0.0, 0.0)]          // LFE is dropped
    [InlineData(6, 4, Minus3Db, 0.0)]     // BL
    [InlineData(6, 5, 0.0, Minus3Db)]     // BR
    [InlineData(8, 2, Minus3Db, Minus3Db)] // FC
    [InlineData(8, 3, 0.0, 0.0)]          // LFE is dropped
    [InlineData(8, 6, Minus3Db, 0.0)]     // SL
    [InlineData(8, 7, 0.0, Minus3Db)]     // SR
    [InlineData(7, 0, 0.25, 0.0)]         // no standard layout assumed: even channels left, averaged over 4
    [InlineData(7, 1, 0.0, 1.0 / 3)]      // odd channels right, averaged over 3
    public void More_than_two_channels_are_folded_down_to_stereo(int channels, int signalChannel, double leftGain, double rightGain)
    {
        var (left, right) = DownmixedLevels(channels, signalChannel);

        Assert.Equal(SourceRms * leftGain, left, SourceRms * 0.01 + 1e-4);
        Assert.Equal(SourceRms * rightGain, right, SourceRms * 0.01 + 1e-4);
    }

    [Fact]
    public void Centre_channel_dialogue_in_5_1_is_heard_equally_on_both_sides_and_not_lost()
    {
        var (left, right) = DownmixedLevels(6, signalChannel: 2);

        Assert.True(left > 0.1 && right > 0.1, $"Left {left}, right {right}.");
        Assert.Equal(left, right, 1e-6);
    }

    [Theory]
    [InlineData(3)]
    [InlineData(4)]
    [InlineData(5)]
    [InlineData(6)]
    [InlineData(7)]
    [InlineData(8)]
    [InlineData(10)]
    public void The_downmix_matrix_has_one_row_per_input_channel_and_two_columns(int channels)
    {
        var matrix = StereoConverter.DownmixMatrix(channels);

        Assert.Equal(channels, matrix.GetLength(0));
        Assert.Equal(2, matrix.GetLength(1));
    }

    // ---- MP3 and FLAC (Media Foundation) -----------------------------------------------------------------------

    [Fact]
    public void The_mp3_fixture_decodes_to_a_non_silent_440_hz_tone_of_about_two_seconds()
    {
        var path = Fixtures.MustExist(Fixtures.Mp3);

        var samples = ClipDecoder.Decode(path, Ct);

        var seconds = samples.Length / 2 / 48000.0;
        Assert.InRange(seconds, 1.95, 2.15); // MP3 adds encoder padding
        Assert.InRange(Signal.Rms(samples, 2, 0), 0.07, 0.10); // a 0.125-amplitude sine is 0.088
        Assert.InRange(Signal.Frequency(Signal.Middle(samples, 2, 0.15), 2, 48000), 440 * 0.97, 440 * 1.03);
        Assert.True(Signal.MaxChannelDifference(samples) < 1e-6f, "A mono clip must play equally on both channels.");
    }

    [Fact]
    public void The_flac_fixture_is_the_44100_hz_mono_2_second_file_the_tests_expect()
    {
        var path = Fixtures.MustExist(Fixtures.Flac);

        var info = FlacInfo.Read(path);

        Assert.Equal(44100, info.SampleRate);
        Assert.Equal(1, info.Channels);
        Assert.Equal(88200, info.TotalSamples);
        Assert.Equal(2.0, info.Seconds, 1e-9);
    }

    [Fact]
    public void The_flac_fixture_decodes_to_a_non_silent_48000_hz_stereo_440_hz_tone_of_two_seconds()
    {
        var path = Fixtures.MustExist(Fixtures.Flac);

        var samples = ClipDecoder.Decode(path, Ct);

        Assert.Equal(0, samples.Length % 2);
        Assert.InRange(samples.Length / 2, 96000 - 480, 96000 + 480); // 2.00 s, give or take 10 ms
        Assert.True(Signal.Rms(samples, 2, 0) > 0.01, "The decoded FLAC is silent.");
        Assert.True(Signal.Peak(samples, 2, 0) <= 1.0f);
        Assert.InRange(Signal.Frequency(Signal.Middle(samples, 2), 2, 48000), 440 * 0.99, 440 * 1.01);
        Assert.True(Signal.MaxChannelDifference(samples) < 1e-6f, "A mono clip must play equally on both channels.");
    }

    // ---- Failures ----------------------------------------------------------------------------------------------

    [Fact]
    public void A_missing_file_is_FileNotFound()
    {
        using var dir = new TempDirectory();
        var path = dir.FilePath("nope.wav");

        var ex = Assert.Throws<ClipLoadException>(() => ClipDecoder.Decode(path, Ct));

        Assert.Equal(ClipLoadFailure.FileNotFound, ex.Failure);
        Assert.Equal(path, ex.FilePath);
        Assert.Contains("wasn't found", ex.Message, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(".wav")]
    [InlineData(".mp3")]
    [InlineData(".flac")]
    public void A_missing_file_is_FileNotFound_whichever_reader_would_have_opened_it(string extension)
    {
        using var dir = new TempDirectory();

        var inExistingFolder = Assert.Throws<ClipLoadException>(() => ClipDecoder.Decode(dir.FilePath("nope" + extension), Ct));
        var inMissingFolder = Assert.Throws<ClipLoadException>(
            () => ClipDecoder.Decode(Path.Combine(dir.DirectoryPath, "no", "such", "folder", "nope" + extension), Ct));

        Assert.Equal(ClipLoadFailure.FileNotFound, inExistingFolder.Failure);
        Assert.Equal(ClipLoadFailure.FileNotFound, inMissingFolder.Failure);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void A_blank_path_is_FileNotFound_with_a_message_that_says_no_file_is_set(string? path)
    {
        var ex = Assert.Throws<ClipLoadException>(() => ClipDecoder.Decode(path, Ct));

        Assert.Equal(ClipLoadFailure.FileNotFound, ex.Failure);
        Assert.Contains("No file is set", ex.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void A_folder_given_as_the_path_is_FileNotFound()
    {
        using var dir = new TempDirectory();

        var ex = Assert.Throws<ClipLoadException>(() => ClipDecoder.Decode(dir.DirectoryPath, Ct));

        Assert.Equal(ClipLoadFailure.FileNotFound, ex.Failure);
    }

    [Theory]
    [InlineData(".wav")]
    [InlineData(".mp3")]
    [InlineData(".flac")]
    public void Random_bytes_with_an_audio_extension_are_UnsupportedOrCorrupt(string extension)
    {
        using var dir = new TempDirectory();
        var path = dir.FilePath("garbage" + extension);
        var bytes = new byte[4096];
        new Random(42).NextBytes(bytes);
        File.WriteAllBytes(path, bytes);

        var ex = Assert.Throws<ClipLoadException>(() => ClipDecoder.Decode(path, Ct));

        Assert.Equal(ClipLoadFailure.UnsupportedOrCorrupt, ex.Failure);
        Assert.NotNull(ex.InnerException); // the technical detail is kept
        Assert.Contains("WAV, MP3 or FLAC", ex.Message, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(".wav")]
    [InlineData(".mp3")]
    [InlineData(".flac")]
    public void An_empty_file_with_an_audio_extension_is_UnsupportedOrCorrupt(string extension)
    {
        using var dir = new TempDirectory();
        var path = dir.FilePath("empty" + extension);
        File.WriteAllBytes(path, []);

        var ex = Assert.Throws<ClipLoadException>(() => ClipDecoder.Decode(path, Ct));

        Assert.Equal(ClipLoadFailure.UnsupportedOrCorrupt, ex.Failure);
    }

    [Fact]
    public void A_text_file_renamed_to_mp3_is_UnsupportedOrCorrupt()
    {
        using var dir = new TempDirectory();
        var path = dir.FilePath("notes.mp3");
        File.WriteAllText(path, "this is not audio, just text");

        var ex = Assert.Throws<ClipLoadException>(() => ClipDecoder.Decode(path, Ct));

        Assert.Equal(ClipLoadFailure.UnsupportedOrCorrupt, ex.Failure);
    }

    [Fact]
    public void A_wav_cut_off_in_its_header_is_UnsupportedOrCorrupt()
    {
        using var dir = new TempDirectory();
        var good = Wav(dir, "good.wav", 44100, 1, WavSampleFormat.Pcm16, 0.1, WavFile.Sine(440, 0.5, 44100));
        var cut = dir.FilePath("cut.wav");
        File.WriteAllBytes(cut, File.ReadAllBytes(good)[..20]);

        var ex = Assert.Throws<ClipLoadException>(() => ClipDecoder.Decode(cut, Ct));

        Assert.Equal(ClipLoadFailure.UnsupportedOrCorrupt, ex.Failure);
    }

    [Fact]
    public void A_wav_file_in_use_by_another_program_is_Unreadable()
    {
        using var dir = new TempDirectory();
        var path = Wav(dir, "busy.wav", 44100, 1, WavSampleFormat.Pcm16, 0.1, WavFile.Sine(440, 0.5, 44100));
        using var lockStream = new FileStream(path, FileMode.Open, FileAccess.ReadWrite, FileShare.None);

        var ex = Assert.Throws<ClipLoadException>(() => ClipDecoder.Decode(path, Ct));

        Assert.Equal(ClipLoadFailure.Unreadable, ex.Failure);
        Assert.Contains("in use", ex.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void An_mp3_file_in_use_by_another_program_is_Unreadable_even_though_Media_Foundation_reports_it_as_a_COM_error()
    {
        using var dir = new TempDirectory();
        var path = dir.FilePath("busy.mp3");
        File.Copy(Fixtures.MustExist(Fixtures.Mp3), path);
        using var lockStream = new FileStream(path, FileMode.Open, FileAccess.ReadWrite, FileShare.None);

        var ex = Assert.Throws<ClipLoadException>(() => ClipDecoder.Decode(path, Ct));

        Assert.Equal(ClipLoadFailure.Unreadable, ex.Failure);
    }

    [Fact]
    public void A_flac_file_in_use_by_another_program_is_Unreadable()
    {
        using var dir = new TempDirectory();
        var path = dir.FilePath("busy.flac");
        File.Copy(Fixtures.MustExist(Fixtures.Flac), path);
        using var lockStream = new FileStream(path, FileMode.Open, FileAccess.ReadWrite, FileShare.None);

        var ex = Assert.Throws<ClipLoadException>(() => ClipDecoder.Decode(path, Ct));

        Assert.Equal(ClipLoadFailure.Unreadable, ex.Failure);
    }

    [Fact]
    public void A_file_another_program_has_open_for_reading_can_still_be_decoded()
    {
        using var dir = new TempDirectory();
        var path = Wav(dir, "shared.wav", 48000, 2, WavSampleFormat.Pcm16, 0.1, WavFile.Sine(440, 0.5, 48000));
        using var readStream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read);

        var samples = ClipDecoder.Decode(path, Ct);

        Assert.True(samples.Length > 0);
    }

    [Fact]
    public void A_clip_over_the_size_limit_is_OutOfMemory_and_names_the_file()
    {
        using var dir = new TempDirectory();
        var path = Wav(dir, "long.wav", 48000, 2, WavSampleFormat.Pcm16, 1.0, WavFile.Sine(440, 0.5, 48000));

        var ex = Assert.Throws<ClipLoadException>(() => ClipDecoder.Decode(path, Ct, maxSamples: 1000));

        Assert.Equal(ClipLoadFailure.OutOfMemory, ex.Failure);
        Assert.Equal(path, ex.FilePath);
        Assert.Contains("too large", ex.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void A_clip_exactly_at_the_size_limit_is_accepted()
    {
        using var dir = new TempDirectory();
        var path = Wav(dir, "exact.wav", 48000, 2, WavSampleFormat.Pcm16, 0.5, WavFile.Sine(440, 0.5, 48000));

        var samples = ClipDecoder.Decode(path, Ct, maxSamples: 24000 * 2);

        Assert.Equal(24000 * 2, samples.Length);
    }

    [Fact]
    public void A_cancelled_decode_throws_OperationCanceledException_not_a_load_failure()
    {
        using var dir = new TempDirectory();
        var path = Wav(dir, "cancel.wav", 48000, 2, WavSampleFormat.Pcm16, 1.0, WavFile.Sine(440, 0.5, 48000));
        using var cts = new CancellationTokenSource();
        cts.Cancel();

        Assert.ThrowsAny<OperationCanceledException>(() => ClipDecoder.Decode(path, cts.Token));
    }

    [Fact]
    public void Every_failure_kind_has_a_non_empty_user_message()
    {
        using var dir = new TempDirectory();
        File.WriteAllText(dir.FilePath("bad.wav"), "nope");
        var good = Wav(dir, "good.wav", 48000, 2, WavSampleFormat.Pcm16, 0.1, WavFile.Sine(440, 0.5, 48000));
        var busy = Wav(dir, "busy.wav", 48000, 2, WavSampleFormat.Pcm16, 0.1, WavFile.Sine(440, 0.5, 48000));
        using var lockStream = new FileStream(busy, FileMode.Open, FileAccess.ReadWrite, FileShare.None);

        var failures = new[]
        {
            Assert.Throws<ClipLoadException>(() => ClipDecoder.Decode(dir.FilePath("missing.wav"), Ct)),
            Assert.Throws<ClipLoadException>(() => ClipDecoder.Decode(dir.FilePath("bad.wav"), Ct)),
            Assert.Throws<ClipLoadException>(() => ClipDecoder.Decode(good, Ct, maxSamples: 0)),
            Assert.Throws<ClipLoadException>(() => ClipDecoder.Decode(busy, Ct)),
        };
        Assert.Equal(
            [ClipLoadFailure.FileNotFound, ClipLoadFailure.UnsupportedOrCorrupt, ClipLoadFailure.OutOfMemory, ClipLoadFailure.Unreadable],
            failures.Select(f => f.Failure));

        var messages = failures.Select(f => f.Message).ToArray();
        Assert.All(messages, m => Assert.False(string.IsNullOrWhiteSpace(m)));
        Assert.All(messages, m => Assert.DoesNotContain("Exception", m, StringComparison.Ordinal));
        Assert.All(messages, m => Assert.DoesNotContain("0x", m, StringComparison.Ordinal));
    }
}
