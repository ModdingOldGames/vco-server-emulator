using System.Diagnostics;

namespace VoyageCentury.Core.Hosting;

/// <summary>
/// A <see cref="TimeProvider"/> on the game clock (<see cref="GameClock"/>): the server's periodic ticks and delays
/// (<see cref="PeriodicTimer"/>, <see cref="Task.Delay(TimeSpan, TimeProvider)"/>) run in game time, so they keep pace when
/// a test speeds the clock up. At real time (production) its timers fire exactly when the system ones would.
/// </summary>
public sealed class GameTimeProvider : TimeProvider
{
    public static GameTimeProvider Instance { get; } = new();

    private GameTimeProvider()
    {
    }

    public override long GetTimestamp() => GameClock.Timestamp;

    public override long TimestampFrequency => GameClock.Frequency;

    public override DateTimeOffset GetUtcNow() => new(GameClock.UtcNow, TimeSpan.Zero);

    public override ITimer CreateTimer(TimerCallback callback, object? state, TimeSpan dueTime, TimeSpan period)
        => new GameTimer(callback, state, dueTime, period);

    /// <summary>A game-time timer: a one-shot system timer re-armed for the next due game time, and again whenever the
    /// clock changes speed or jumps.</summary>
    private sealed class GameTimer : ITimer
    {
        private readonly TimerCallback _callback;
        private readonly object? _state;
        private readonly Timer _timer;
        private readonly object _gate = new();
        private long _due = long.MaxValue;
        private long _period;
        private bool _disposed;

        public GameTimer(TimerCallback callback, object? state, TimeSpan dueTime, TimeSpan period)
        {
            _callback = callback;
            _state = state;
            _timer = new Timer(static self => ((GameTimer)self!).Fire(), this, Timeout.Infinite, Timeout.Infinite);
            GameClock.Changed += Rearm;
            Change(dueTime, period);
        }

        private static long ToTicks(TimeSpan span) => (long)(span.Ticks * (Stopwatch.Frequency / (double)TimeSpan.TicksPerSecond));

        public bool Change(TimeSpan dueTime, TimeSpan period)
        {
            lock (_gate)
            {
                if (_disposed) return false;
                _period = period == Timeout.InfiniteTimeSpan || period <= TimeSpan.Zero ? 0 : ToTicks(period);
                _due = dueTime == Timeout.InfiniteTimeSpan ? long.MaxValue : GameClock.Timestamp + ToTicks(dueTime < TimeSpan.Zero ? TimeSpan.Zero : dueTime);
                Arm();
            }
            return true;
        }

        private void Rearm()
        {
            lock (_gate)
            {
                if (!_disposed) Arm();
            }
        }

        private void Arm()
        {
            if (_due == long.MaxValue)
            {
                _timer.Change(Timeout.Infinite, Timeout.Infinite);
                return;
            }
            long left = _due - GameClock.Timestamp;
            if (left <= 0)
            {
                _timer.Change(0, Timeout.Infinite);
                return;
            }
            double milliseconds = left * 1000.0 / Stopwatch.Frequency / GameClock.Speed;
            _timer.Change((long)Math.Min(Math.Ceiling(milliseconds), 0xfffffffeL), Timeout.Infinite);
        }

        private void Fire()
        {
            lock (_gate)
            {
                if (_disposed || _due == long.MaxValue) return;
                long now = GameClock.Timestamp;
                if (now < _due)
                {
                    // woke a hair early (rounding) or the clock slowed down
                    Arm();
                    return;
                }
                if (_period > 0)
                {
                    _due += _period;
                    // like a system timer: no burst of catch-up ticks after a stall or a jump
                    if (_due <= now) _due = now + _period;
                }
                else
                {
                    _due = long.MaxValue;
                }
                Arm();
            }
            _callback(_state);
        }

        public void Dispose()
        {
            lock (_gate)
            {
                if (_disposed) return;
                _disposed = true;
            }
            GameClock.Changed -= Rearm;
            _timer.Dispose();
        }

        public ValueTask DisposeAsync()
        {
            Dispose();
            return ValueTask.CompletedTask;
        }
    }
}
