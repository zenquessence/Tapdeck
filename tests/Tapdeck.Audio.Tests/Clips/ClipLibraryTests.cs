using Tapdeck.Audio.Clips;

namespace Tapdeck.Audio.Tests.Clips;

public class ClipLibraryTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static string Wav(TempDirectory dir, string name, double seconds = 0.5, int sampleRate = 44100, int channels = 1)
    {
        var path = dir.FilePath(name);
        WavFile.Write(
            path,
            sampleRate,
            channels,
            WavSampleFormat.Pcm16,
            (int)(sampleRate * seconds),
            WavFile.Sine(440, 0.5, sampleRate));
        return path;
    }

    // ---- Loading -----------------------------------------------------------------------------------------------

    [Fact]
    public async Task Loading_a_wav_stores_a_clip_and_reports_it()
    {
        using var dir = new TempDirectory();
        var path = Wav(dir, "a.wav", seconds: 1.0);
        var id = Guid.NewGuid();
        var library = new ClipLibrary();

        var result = await library.LoadAsync(id, path, Ct);

        Assert.True(result.Succeeded);
        Assert.Null(result.Failure);
        Assert.Equal(string.Empty, result.Message);
        Assert.Equal(id, result.Clip.Id);
        Assert.Equal(path, result.Clip.FilePath);
        Assert.InRange(result.Clip.Duration.TotalSeconds, 0.99, 1.01);
        Assert.Equal(1, library.Count);
        Assert.Same(result.Clip, library.Get(id));
        Assert.True(library.TryGet(id, out var found));
        Assert.Same(result.Clip, found);
    }

    [Fact]
    public async Task The_flac_fixture_loads_through_the_library()
    {
        var path = Fixtures.MustExist(Fixtures.Flac);
        var library = new ClipLibrary();

        var result = await library.LoadAsync(Guid.NewGuid(), path, Ct);

        Assert.True(result.Succeeded, result.Message);
        Assert.InRange(result.Clip.Duration.TotalSeconds, 1.99, 2.01);
    }

    [Fact]
    public async Task The_mp3_fixture_loads_through_the_library()
    {
        var library = new ClipLibrary();

        var result = await library.LoadAsync(Guid.NewGuid(), Fixtures.MustExist(Fixtures.Mp3), Ct);

        Assert.True(result.Succeeded, result.Message);
        Assert.InRange(result.Clip.Duration.TotalSeconds, 1.95, 2.15);
    }

    [Fact]
    public async Task A_failed_load_is_returned_with_its_kind_and_message_and_stores_nothing()
    {
        using var dir = new TempDirectory();
        var id = Guid.NewGuid();
        var library = new ClipLibrary();

        var result = await library.LoadAsync(id, dir.FilePath("missing.wav"), Ct);

        Assert.False(result.Succeeded);
        Assert.Null(result.Clip);
        Assert.Equal(ClipLoadFailure.FileNotFound, result.Failure);
        Assert.Contains("wasn't found", result.Message, StringComparison.Ordinal);
        Assert.Equal(0, library.Count);
        Assert.Null(library.Get(id));
        Assert.False(library.TryGet(id, out _));
    }

    [Fact]
    public async Task A_blank_path_fails_without_throwing()
    {
        var library = new ClipLibrary();

        var result = await library.LoadAsync(Guid.NewGuid(), null, Ct);

        Assert.Equal(ClipLoadFailure.FileNotFound, result.Failure);
    }

    [Fact]
    public async Task Every_failure_kind_comes_back_as_a_result()
    {
        using var dir = new TempDirectory();
        File.WriteAllText(dir.FilePath("bad.wav"), "not audio");
        var busy = Wav(dir, "busy.wav");
        using var lockStream = new FileStream(busy, FileMode.Open, FileAccess.ReadWrite, FileShare.None);
        var library = new ClipLibrary();

        var notAudio = await library.LoadAsync(Guid.NewGuid(), dir.FilePath("bad.wav"), Ct);
        var inUse = await library.LoadAsync(Guid.NewGuid(), busy, Ct);

        Assert.Equal(ClipLoadFailure.UnsupportedOrCorrupt, notAudio.Failure);
        Assert.Equal(ClipLoadFailure.Unreadable, inUse.Failure);
        Assert.Equal(0, library.Count);
    }

    [Fact]
    public async Task A_failed_reload_keeps_the_old_clip()
    {
        using var dir = new TempDirectory();
        var id = Guid.NewGuid();
        var library = new ClipLibrary();
        var first = await library.LoadAsync(id, Wav(dir, "good.wav"), Ct);
        Assert.True(first.Succeeded);

        var missing = await library.LoadAsync(id, dir.FilePath("gone.wav"), Ct);
        File.WriteAllText(dir.FilePath("bad.wav"), "not audio");
        var corrupt = await library.LoadAsync(id, dir.FilePath("bad.wav"), Ct);

        Assert.False(missing.Succeeded);
        Assert.False(corrupt.Succeeded);
        Assert.Same(first.Clip, library.Get(id));
        Assert.Equal(1, library.Count);
    }

    [Fact]
    public async Task A_successful_reload_replaces_the_clip()
    {
        using var dir = new TempDirectory();
        var id = Guid.NewGuid();
        var library = new ClipLibrary();
        var first = await library.LoadAsync(id, Wav(dir, "one.wav", seconds: 0.5), Ct);

        var second = await library.LoadAsync(id, Wav(dir, "two.wav", seconds: 1.5), Ct);

        Assert.True(second.Succeeded);
        Assert.NotSame(first.Clip, second.Clip);
        Assert.Same(second.Clip, library.Get(id));
        Assert.Equal(dir.FilePath("two.wav"), library.Get(id)!.FilePath);
        Assert.Equal(1, library.Count);
    }

    [Fact]
    public async Task A_replaced_clip_stays_usable_for_whoever_still_holds_it()
    {
        using var dir = new TempDirectory();
        var id = Guid.NewGuid();
        var library = new ClipLibrary();
        var first = await library.LoadAsync(id, Wav(dir, "one.wav"), Ct);
        var length = first.Clip!.Samples.Length;

        await library.LoadAsync(id, Wav(dir, "two.wav", seconds: 1.0), Ct);

        Assert.Equal(length, first.Clip.Samples.Length);
        Assert.True(first.Clip.Samples.Span[length / 2] != 0f || first.Clip.Samples.Span[length / 2 + 2] != 0f);
    }

    // ---- Remove ------------------------------------------------------------------------------------------------

    [Fact]
    public async Task Remove_forgets_the_clip_and_says_whether_there_was_one()
    {
        using var dir = new TempDirectory();
        var id = Guid.NewGuid();
        var library = new ClipLibrary();
        await library.LoadAsync(id, Wav(dir, "a.wav"), Ct);

        Assert.True(library.Remove(id));
        Assert.False(library.Remove(id));
        Assert.Null(library.Get(id));
        Assert.Equal(0, library.Count);
    }

    // ---- Sample rates ------------------------------------------------------------------------------------------

    [Fact]
    public async Task EnsureRate_prepares_a_buffer_for_every_clip_already_loaded()
    {
        using var dir = new TempDirectory();
        var library = new ClipLibrary();
        var a = (await library.LoadAsync(Guid.NewGuid(), Wav(dir, "a.wav"), Ct)).Clip!;
        var b = (await library.LoadAsync(Guid.NewGuid(), Wav(dir, "b.wav"), Ct)).Clip!;

        await library.EnsureRateAsync(44100, Ct);

        Assert.Contains(44100, a.CachedSampleRates);
        Assert.Contains(44100, b.CachedSampleRates);
        Assert.Equal([44100], library.RequiredSampleRates);
        Assert.Equal(1, a.ResampleRuns);
        Assert.Equal(1, b.ResampleRuns);
    }

    [Fact]
    public async Task Clips_loaded_after_EnsureRate_have_that_rate_ready_when_the_load_completes()
    {
        using var dir = new TempDirectory();
        var library = new ClipLibrary();
        await library.EnsureRateAsync(96000, Ct);
        await library.EnsureRateAsync(44100, Ct);

        var clip = (await library.LoadAsync(Guid.NewGuid(), Wav(dir, "late.wav"), Ct)).Clip!;

        Assert.Equal([44100, 48000, 96000], clip.CachedSampleRates);
        Assert.Equal(2, clip.ResampleRuns); // exactly one resample per extra rate
        Assert.Equal([44100, 96000], library.RequiredSampleRates);
    }

    [Fact]
    public async Task EnsureRate_for_48000_changes_nothing_because_the_canonical_copy_already_exists()
    {
        using var dir = new TempDirectory();
        var library = new ClipLibrary();
        var clip = (await library.LoadAsync(Guid.NewGuid(), Wav(dir, "a.wav"), Ct)).Clip!;

        await library.EnsureRateAsync(48000, Ct);

        Assert.Empty(library.RequiredSampleRates);
        Assert.Equal(0, clip.ResampleRuns);
    }

    [Fact]
    public async Task EnsureRate_twice_for_the_same_rate_does_no_extra_work()
    {
        using var dir = new TempDirectory();
        var library = new ClipLibrary();
        var clip = (await library.LoadAsync(Guid.NewGuid(), Wav(dir, "a.wav"), Ct)).Clip!;

        await library.EnsureRateAsync(44100, Ct);
        await library.EnsureRateAsync(44100, Ct);

        Assert.Equal(1, clip.ResampleRuns);
        Assert.Equal([44100], library.RequiredSampleRates);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    public async Task EnsureRate_rejects_a_rate_that_is_not_positive(int rate)
    {
        await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() => new ClipLibrary().EnsureRateAsync(rate, Ct));
    }

    /// <summary>Blocks on a task from a callback. Kept out of the test methods themselves.</summary>
    private static void BlockOn(Task task) => task.GetAwaiter().GetResult();

    [Fact]
    public async Task A_rate_added_after_a_clip_was_prepared_but_before_it_became_visible_still_reaches_that_clip()
    {
        using var dir = new TempDirectory();
        var library = new ClipLibrary(maxConcurrentLoads: 2);

        // The exact window the second preparation pass exists for. EnsureRate cannot see this clip yet (it is not
        // published), and the clip's first pass has already finished, so only the second pass can prepare the new rate.
        library.BeforePublish = _ => BlockOn(library.EnsureRateAsync(44100, Ct));

        var result = await library.LoadAsync(Guid.NewGuid(), Wav(dir, "a.wav"), Ct);

        Assert.True(result.Succeeded, result.Message);
        Assert.Contains(44100, result.Clip.CachedSampleRates);
        Assert.Equal(1, result.Clip.ResampleRuns);
    }

    [Fact]
    public async Task A_rate_added_while_clips_are_still_loading_reaches_every_clip()
    {
        using var dir = new TempDirectory();
        var library = new ClipLibrary(maxConcurrentLoads: 2);
        var path = Wav(dir, "shared.wav", seconds: 1.0);

        // Start many loads, then add a rate while they are in flight. Whichever side of each clip's publish step the
        // rate lands on, the clip must end up with that rate prepared exactly once.
        var loads = Enumerable.Range(0, 12).Select(_ => library.LoadAsync(Guid.NewGuid(), path, Ct)).ToArray();
        await library.EnsureRateAsync(44100, Ct);
        var results = await Task.WhenAll(loads);

        Assert.All(results, r => Assert.True(r.Succeeded, r.Message));
        Assert.All(results, r =>
        {
            Assert.Contains(44100, r.Clip!.CachedSampleRates);
            Assert.Equal(1, r.Clip.ResampleRuns);
        });
    }

    // ---- Concurrency and cancellation --------------------------------------------------------------------------

    [Fact]
    public async Task Many_loads_at_once_all_complete_even_with_a_limit_of_one()
    {
        using var dir = new TempDirectory();
        var path = Wav(dir, "a.wav");
        var library = new ClipLibrary(maxConcurrentLoads: 1);

        var results = await Task.WhenAll(Enumerable.Range(0, 10).Select(_ => library.LoadAsync(Guid.NewGuid(), path, Ct)));

        Assert.All(results, r => Assert.True(r.Succeeded, r.Message));
        Assert.Equal(10, library.Count);
    }

    [Fact]
    public async Task A_mix_of_good_and_bad_loads_at_once_keeps_each_result_separate()
    {
        using var dir = new TempDirectory();
        var good = Wav(dir, "good.wav");
        var missing = dir.FilePath("missing.wav");
        var library = new ClipLibrary(maxConcurrentLoads: 3);

        var results = await Task.WhenAll(Enumerable.Range(0, 12)
            .Select(i => library.LoadAsync(Guid.NewGuid(), i % 3 == 0 ? missing : good, Ct)));

        Assert.Equal(4, results.Count(r => r.Failure == ClipLoadFailure.FileNotFound));
        Assert.Equal(8, results.Count(r => r.Succeeded));
        Assert.Equal(8, library.Count);
    }

    [Fact]
    public async Task A_load_cancelled_before_it_starts_throws_and_stores_nothing()
    {
        using var dir = new TempDirectory();
        var library = new ClipLibrary();
        using var cts = new CancellationTokenSource();
        await cts.CancelAsync();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(
            () => library.LoadAsync(Guid.NewGuid(), Wav(dir, "a.wav"), cts.Token));

        Assert.Equal(0, library.Count);
    }

    [Fact]
    public async Task A_cancelled_load_does_not_leave_the_concurrency_gate_closed()
    {
        using var dir = new TempDirectory();
        var path = Wav(dir, "a.wav");
        var library = new ClipLibrary(maxConcurrentLoads: 1);
        using var cts = new CancellationTokenSource();
        await cts.CancelAsync();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => library.LoadAsync(Guid.NewGuid(), path, cts.Token));

        var result = await library.LoadAsync(Guid.NewGuid(), path, Ct);

        Assert.True(result.Succeeded);
    }

    [Fact]
    public async Task A_failed_load_does_not_leave_the_concurrency_gate_closed()
    {
        using var dir = new TempDirectory();
        var library = new ClipLibrary(maxConcurrentLoads: 1);

        for (var i = 0; i < 3; i++)
        {
            await library.LoadAsync(Guid.NewGuid(), dir.FilePath("missing.wav"), Ct);
        }

        var result = await library.LoadAsync(Guid.NewGuid(), Wav(dir, "a.wav"), Ct);
        Assert.True(result.Succeeded);
    }

    [Fact]
    public void The_concurrency_limit_must_be_at_least_one()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => new ClipLibrary(maxConcurrentLoads: 0));
        Assert.Throws<ArgumentOutOfRangeException>(() => new ClipLibrary(maxConcurrentLoads: -2));
    }
}
