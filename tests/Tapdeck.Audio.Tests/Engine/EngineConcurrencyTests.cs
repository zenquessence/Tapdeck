namespace Tapdeck.Audio.Tests.Engine;

/// <summary>Configuration calls running at the same time as playback, faults, cancellation and disposal.</summary>
public class EngineConcurrencyTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static EngineHarness Create()
    {
        var h = new EngineHarness();
        h.Catalog.Add("A", "Speakers");
        h.Catalog.Add("B", "Headphones");
        h.Catalog.Add("C", "CABLE Input");
        h.Catalog.DefaultId = "A";
        return h;
    }

    /// <summary>Holds a start of one device open until released, and tells the test when the engine has reached it.</summary>
    private sealed class StartGate
    {
        private readonly ManualResetEventSlim _entered = new(false);
        private readonly ManualResetEventSlim _release = new(false);

        public StartGate(EngineHarness h, string deviceId)
        {
            h.Players.OnStart = id =>
            {
                if (id == deviceId)
                {
                    _entered.Set();
                    _release.Wait(TimeSpan.FromSeconds(30));
                }
            };
        }

        public async Task WaitUntilHeld() => await EngineHarness.WaitUntil(() => _entered.IsSet, "the engine to reach the held start");

        public void Release() => _release.Set();
    }

    // ---- Serialisation -----------------------------------------------------------------------------------------

    [Fact]
    public async Task Configuration_calls_made_at_the_same_time_never_open_two_devices_at_once()
    {
        using var h = Create();
        h.Players.OnStart = _ => Thread.Sleep(25); // widen the window in which an overlap would show

        var calls = new[]
        {
            Task.Run(() => h.ConfigureMonitor("A"), Ct),
            Task.Run(() => h.ConfigureCable("C"), Ct),
            Task.Run(() => h.ConfigureMonitor("B"), Ct),
            Task.Run(() => h.ConfigureCable("A"), Ct),
        };
        await Task.WhenAll(calls);

        Assert.Equal(1, h.Players.MaxConcurrentStarts);

        // Whatever order the calls ran in, the result is consistent: each running output has exactly one live player,
        // and no two outputs share a device.
        var running = h.Players.Running;
        Assert.Equal(running.Count, running.Select(p => p.DeviceId).Distinct().Count());
        Assert.Equal(running.Count, new[] { h.Monitor, h.Cable }.Count(s => s.State == OutputState.Running));
        Assert.All(new[] { h.Monitor, h.Cable }.Where(s => s.State == OutputState.Running),
            s => Assert.Contains(running, p => p.DeviceId == s.DeviceId));
    }

    [Fact]
    public async Task A_second_configuration_call_waits_until_the_first_has_finished()
    {
        using var h = Create();
        var gate = new StartGate(h, "A");

        var first = h.ConfigureMonitor("A");
        await gate.WaitUntilHeld();
        var second = h.ConfigureCable("C");

        await Task.Delay(150, Ct);
        Assert.False(second.IsCompleted);
        Assert.Empty(h.Players.For("C")); // the cable has not even been created yet

        gate.Release();
        await Task.WhenAll(first, second);

        Assert.Equal(OutputState.Running, h.Monitor.State);
        Assert.Equal(OutputState.Running, h.Cable.State);
        Assert.Equal(1, h.Players.MaxConcurrentStarts);
    }

    [Fact]
    public async Task A_waiting_configuration_call_can_be_cancelled_without_harming_the_one_in_progress()
    {
        using var h = Create();
        var gate = new StartGate(h, "A");
        var first = h.ConfigureMonitor("A");
        await gate.WaitUntilHeld();
        using var cts = new CancellationTokenSource();
        var second = h.Engine.ConfigureOutputAsync(OutputRole.Cable, "C", cts.Token);

        await cts.CancelAsync();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => second);

        gate.Release();
        await first;
        Assert.Equal(OutputState.Running, h.Monitor.State);
        Assert.Equal(OutputState.Inactive, h.Cable.State);
        Assert.Empty(h.Players.For("C"));
    }

    // ---- Playback and failures while a call is in progress -----------------------------------------------------

    [Fact]
    public async Task Playing_and_reading_status_never_wait_for_a_configuration_call()
    {
        using var h = Create();
        await h.ConfigureMonitor("A");
        var clip = await h.LoadSine(Guid.NewGuid());
        var gate = new StartGate(h, "C");

        var slow = h.ConfigureCable("C");
        await gate.WaitUntilHeld();

        var played = Task.Run(
            () =>
            {
                h.Engine.Play(clip.Id, 1f, RetriggerMode.Overlap);
                h.Engine.StopAll();
                return h.Engine.GetStatus(OutputRole.Monitor);
            },
            Ct);
        var finished = await Task.WhenAny(played, Task.Delay(2000, Ct));

        Assert.Same(played, finished); // it returned while the cable start was still held open
        Assert.Equal(OutputState.Running, (await played).State);
        Assert.False(slow.IsCompleted);

        gate.Release();
        await slow;
    }

    [Fact]
    public async Task A_failure_report_is_handled_straight_away_even_while_a_configuration_call_is_in_progress()
    {
        using var h = Create();
        await h.ConfigureMonitor("A");
        var monitor = h.Players.RunningOn("A");
        var gate = new StartGate(h, "C");

        var slow = h.ConfigureCable("C");
        await gate.WaitUntilHeld();
        monitor.RaiseStopped(EngineHarness.Removed());

        Assert.Equal(OutputState.Faulted, h.Monitor.State); // not queued behind the held start
        Assert.False(slow.IsCompleted);

        gate.Release();
        await slow;
        Assert.Equal(OutputState.Running, h.Cable.State);
    }

    [Fact]
    public async Task Plays_from_another_thread_while_the_monitor_is_being_changed_back_and_forth_never_fail()
    {
        using var h = Create();
        await h.ConfigureMonitor("A");
        await h.ConfigureCable("C");
        var clip = await h.LoadSine(Guid.NewGuid());
        using var stop = new CancellationTokenSource();
        var plays = 0;

        // A dedicated thread, so it starts at once even when the thread pool is busy with other tests.
        var player = Task.Factory.StartNew(
            () =>
            {
                while (!stop.IsCancellationRequested)
                {
                    var n = Interlocked.Increment(ref plays);
                    h.Engine.Play(clip.Id, 1f, n % 2 == 0 ? RetriggerMode.Overlap : RetriggerMode.Restart);
                    h.Engine.StopAll();
                }
            },
            CancellationToken.None,
            TaskCreationOptions.LongRunning,
            TaskScheduler.Default);

        // Only start changing devices once the player is really playing, so the two genuinely overlap.
        await EngineHarness.WaitUntil(() => Volatile.Read(ref plays) > 0, "the player thread to make its first play");

        // Change devices at least 20 times, and keep going until the player has made at least 200 plays *during* the
        // changes. Fake devices change in microseconds, so a fixed number of changes can finish before a busy machine has
        // scheduled the player thread again. Requiring the overlap makes the test about the engine, not the scheduler.
        const int minimumChanges = 20;
        const int minimumPlaysDuringChanges = 200;
        var playsBeforeChanges = Volatile.Read(ref plays);
        var deadline = DateTime.UtcNow.AddSeconds(20);
        var changes = 0;
        while (changes < minimumChanges || Volatile.Read(ref plays) - playsBeforeChanges < minimumPlaysDuringChanges)
        {
            Assert.True(DateTime.UtcNow < deadline, "The player thread never got to run while devices were being changed.");
            await h.ConfigureMonitor(changes++ % 2 == 0 ? "B" : "A");
        }

        await stop.CancelAsync();
        await player;

        Assert.True(changes >= minimumChanges);
        Assert.Equal(OutputState.Running, h.Monitor.State);
        Assert.Equal(OutputState.Running, h.Cable.State);
        Assert.Equal(2, h.Players.Running.Count);
    }

    // ---- Disposal ----------------------------------------------------------------------------------------------

    [Fact]
    public async Task Disposing_the_engine_shuts_down_both_outputs()
    {
        var h = Create();
        await h.ConfigureMonitor("A");
        await h.ConfigureCable("C");
        var players = h.Players.Created.ToList();

        h.Dispose();

        Assert.All(players, p => Assert.True(p.Disposed));
        Assert.Empty(h.Players.Running);
    }

    [Fact]
    public async Task Playing_after_the_engine_is_disposed_does_nothing()
    {
        var h = Create();
        await h.ConfigureMonitor("A");
        var clip = await h.LoadSine(Guid.NewGuid());
        var monitor = h.Players.RunningOn("A");
        h.Dispose();

        h.Engine.Play(clip.Id, 1f, RetriggerMode.Overlap);
        h.Engine.StopAll();

        Assert.Equal(0, monitor.PendingCommands);
    }

    [Fact]
    public async Task Configuring_after_the_engine_is_disposed_throws()
    {
        var h = Create();
        h.Dispose();

        await Assert.ThrowsAsync<ObjectDisposedException>(() => h.ConfigureMonitor("A"));
        await Assert.ThrowsAsync<ObjectDisposedException>(() => h.Engine.RetryOutputAsync(OutputRole.Cable, Ct));
    }

    [Fact]
    public async Task Disposing_twice_is_harmless()
    {
        var h = Create();
        await h.ConfigureMonitor("A");

        h.Dispose();
        h.Engine.Dispose();
    }

    [Fact]
    public async Task No_events_are_raised_after_the_engine_is_disposed()
    {
        var h = Create();
        await h.ConfigureMonitor("A");
        var monitor = h.Players.RunningOn("A");
        var before = h.Events.Count;

        h.Dispose();
        monitor.RaiseStopped(EngineHarness.Removed()); // a late report from a player that is shutting down

        Assert.Equal(before, h.Events.Count);
    }

    [Fact]
    public async Task A_start_that_finishes_after_the_engine_was_disposed_is_shut_down_not_leaked()
    {
        var h = Create();
        var gate = new StartGate(h, "A");
        var configure = h.ConfigureMonitor("A");
        await gate.WaitUntilHeld();

        h.Engine.Dispose();
        gate.Release();
        await configure; // must complete, not throw or hang

        Assert.All(h.Players.Created, p => Assert.True(p.Disposed));
        Assert.Empty(h.Players.Running);
        h.Dispose();
    }
}
