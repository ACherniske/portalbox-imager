namespace PortalBoxImager.Tests.Fakes;

/// <summary>
/// A <see cref="TimeProvider"/> that moves only when told to. Timers (and so
/// <c>Task.Delay(span, time, ct)</c>) fire inside <see cref="Advance"/> once their due time has passed.
/// </summary>
public sealed class ManualTime : TimeProvider
{
    private readonly object gate = new();
    private readonly List<ManualTimer> timers = [];
    private long ticks;

    public TimeSpan Elapsed => TimeSpan.FromTicks(Interlocked.Read(ref ticks));

    /// <summary>
    /// When set, a timer with a due time moves the clock there itself (on the thread pool), so a
    /// <c>Task.Delay</c> in code under test finishes at once while the clock still shows it waited.
    /// </summary>
    public bool AutoAdvance { get; set; }

    /// <summary>The local time zone code under test sees; null for this PC's.</summary>
    public TimeZoneInfo? Zone { get; set; }

    public override TimeZoneInfo LocalTimeZone => Zone ?? base.LocalTimeZone;

    public void Advance(TimeSpan by)
    {
        var now = Interlocked.Add(ref ticks, by.Ticks);
        while (true)
        {
            ManualTimer? due;
            lock (gate)
                due = timers.Where(t => t.DueAt <= now).MinBy(t => t.DueAt);
            if (due is null)
                return;
            due.Fire();
        }
    }

    public override long TimestampFrequency => TimeSpan.TicksPerSecond;

    public override long GetTimestamp() => Interlocked.Read(ref ticks);

    public override DateTimeOffset GetUtcNow() => new DateTimeOffset(2026, 11, 24, 12, 0, 0, TimeSpan.Zero) + Elapsed;

    public override ITimer CreateTimer(TimerCallback callback, object? state, TimeSpan dueTime, TimeSpan period)
    {
        var timer = new ManualTimer(this, callback, state);
        timer.Change(dueTime, period);
        return timer;
    }

    private void Schedule(ManualTimer timer, bool on)
    {
        lock (gate)
        {
            timers.Remove(timer);
            if (on)
                timers.Add(timer);
        }
    }

    private sealed class ManualTimer(ManualTime owner, TimerCallback callback, object? state) : ITimer
    {
        private TimeSpan period = Timeout.InfiniteTimeSpan;

        public long DueAt { get; private set; }

        public bool Change(TimeSpan dueTime, TimeSpan period)
        {
            this.period = period;
            if (dueTime == Timeout.InfiniteTimeSpan)
            {
                owner.Schedule(this, on: false);
                return true;
            }

            DueAt = owner.GetTimestamp() + dueTime.Ticks;
            owner.Schedule(this, on: true);
            if (owner.AutoAdvance)
            {
                var due = DueAt;
                ThreadPool.QueueUserWorkItem(_ =>
                {
                    var left = due - owner.GetTimestamp();
                    owner.Advance(TimeSpan.FromTicks(Math.Max(0, left)));
                });
            }

            return true;
        }

        public void Fire()
        {
            if (period == Timeout.InfiniteTimeSpan || period == TimeSpan.Zero)
                owner.Schedule(this, on: false);
            else
                DueAt += period.Ticks;
            callback(state);
        }

        public void Dispose() => owner.Schedule(this, on: false);

        public ValueTask DisposeAsync()
        {
            Dispose();
            return ValueTask.CompletedTask;
        }
    }
}
