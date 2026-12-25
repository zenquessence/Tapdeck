namespace Tapdeck.App.Tests.Fakes;

/// <summary>A clock that only moves when a test calls <see cref="Advance"/>. Timers fire, on the calling thread, as the clock passes them.</summary>
internal sealed class ManualTimeProvider : TimeProvider
{
    private readonly List<ManualTimer> _timers = [];
    private DateTimeOffset _utcNow = new(2025, 1, 1, 0, 0, 0, TimeSpan.Zero);

    public override DateTimeOffset GetUtcNow() => _utcNow;

    public override ITimer CreateTimer(TimerCallback callback, object? state, TimeSpan dueTime, TimeSpan period)
    {
        var timer = new ManualTimer(this, callback, state);
        timer.Change(dueTime, period);
        _timers.Add(timer);
        return timer;
    }

    /// <summary>Moves the clock forward and runs every timer that comes due, in the order they are due.</summary>
    public void Advance(TimeSpan amount)
    {
        var target = _utcNow + amount;

        while (true)
        {
            var next = _timers
                .Where(t => t.NextDue is not null && t.NextDue <= target)
                .OrderBy(t => t.NextDue)
                .FirstOrDefault();
            if (next is null)
            {
                break;
            }

            _utcNow = next.NextDue!.Value;
            next.Fire();
        }

        _utcNow = target;
    }

    private sealed class ManualTimer : ITimer
    {
        private readonly ManualTimeProvider _owner;
        private readonly TimerCallback _callback;
        private readonly object? _state;
        private TimeSpan _period = Timeout.InfiniteTimeSpan;

        public ManualTimer(ManualTimeProvider owner, TimerCallback callback, object? state)
        {
            _owner = owner;
            _callback = callback;
            _state = state;
        }

        public DateTimeOffset? NextDue { get; private set; }

        public bool Change(TimeSpan dueTime, TimeSpan period)
        {
            NextDue = dueTime == Timeout.InfiniteTimeSpan ? null : _owner._utcNow + dueTime;
            _period = period;
            return true;
        }

        public void Fire()
        {
            NextDue = _period == Timeout.InfiniteTimeSpan || _period <= TimeSpan.Zero ? null : _owner._utcNow + _period;
            _callback(_state);
        }

        public void Dispose()
        {
            NextDue = null;
            _owner._timers.Remove(this);
        }

        public ValueTask DisposeAsync()
        {
            Dispose();
            return ValueTask.CompletedTask;
        }
    }
}
