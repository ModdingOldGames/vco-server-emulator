using System;
using System.Diagnostics;
using System.Threading;
using System.Threading.Tasks;

namespace OpenVCO.Protocol
{
    /// <summary>
    /// The game's clock, shared by the server, the headless client and the bots: movement, cooldowns, timers, ticks and
    /// expiries read it instead of the system clock.
    /// <para>
    /// It runs at real time. Until <see cref="Speed"/> is changed every reading is exactly the system value
    /// (<see cref="Environment.TickCount64"/>, <see cref="Stopwatch.GetTimestamp"/>, <see cref="DateTime.UtcNow"/>), so a
    /// server or client that never touches it behaves exactly as before. Tests speed it up (<see cref="Faster"/>) to run
    /// long simulations (voyages, crop growth, bot schedules) in a fraction of the wall time, or jump it forward
    /// (<see cref="Advance"/>); game time then runs ahead of real time but stays monotonic and continuous.
    /// </para>
    /// <para>
    /// Upper-bound waits of a test (how long to wait for a packet) stay in real time; only game durations scale.
    /// </para>
    /// </summary>
    public static class GameClock
    {
        private static readonly object Gate = new object();

        /// <summary>Immutable: game time = real time + Lead(now); Lead grows by (Speed - 1) per real tick after RealAnchor.</summary>
        private sealed class State
        {
            public State(double speed, long realAnchor, long leadAtAnchor, bool real)
            {
                Speed = speed;
                RealAnchor = realAnchor;
                LeadAtAnchor = leadAtAnchor;
                Real = real;
            }

            public double Speed { get; }

            public long RealAnchor { get; }

            public long LeadAtAnchor { get; }

            /// <summary>Never changed: pass the system values through untouched.</summary>
            public bool Real { get; }

            public long Lead(long realNow) => Real ? 0 : LeadAtAnchor + (long)((realNow - RealAnchor) * (Speed - 1.0));
        }

        private static volatile State _state = new State(1.0, 0, 0, true);

        private static TaskCompletionSource<bool> _changed = NewSignal();

        /// <summary>Raised after the speed changes or the clock jumps (timers re-arm on it).</summary>
        public static event Action? Changed;

        /// <summary>Game seconds per real second (1 = real time).</summary>
        public static double Speed => _state.Speed;

        /// <summary>Ticks per second of <see cref="Timestamp"/> (that of <see cref="Stopwatch"/>).</summary>
        public static long Frequency => Stopwatch.Frequency;

        /// <summary>Game-time <see cref="Stopwatch.GetTimestamp"/>.</summary>
        public static long Timestamp
        {
            get
            {
                State s = _state;
                long real = Stopwatch.GetTimestamp();
                return s.Real ? real : real + s.Lead(real);
            }
        }

        /// <summary>Game-time milliseconds on a monotonic counter (what Environment.TickCount64 was used for: only differences
        /// between two readings mean anything).</summary>
        public static long TickCount64 => (long)(Timestamp * MillisecondsPerTick);

        private static readonly double MillisecondsPerTick = 1000.0 / Stopwatch.Frequency;

        /// <summary>Game-time <see cref="DateTime.UtcNow"/>.</summary>
        public static DateTime UtcNow
        {
            get
            {
                State s = _state;
                return s.Real ? DateTime.UtcNow : DateTime.UtcNow + LeadSpan(s);
            }
        }

        /// <summary>Game-time <see cref="DateTime.Now"/>.</summary>
        public static DateTime Now
        {
            get
            {
                State s = _state;
                return s.Real ? DateTime.Now : DateTime.Now + LeadSpan(s);
            }
        }

        /// <summary>Game-time <see cref="DateTimeOffset.UtcNow"/> in Unix seconds.</summary>
        public static long UnixSeconds
        {
            get
            {
                State s = _state;
                return s.Real ? DateTimeOffset.UtcNow.ToUnixTimeSeconds() : (DateTimeOffset.UtcNow + LeadSpan(s)).ToUnixTimeSeconds();
            }
        }

        /// <summary>Seconds of game time since the process started counting (monotonic).</summary>
        public static double Seconds => Timestamp / (double)Stopwatch.Frequency;

        private static TimeSpan LeadSpan(State s) => TimeSpan.FromTicks((long)(s.Lead(Stopwatch.GetTimestamp()) * (TimeSpan.TicksPerSecond / (double)Stopwatch.Frequency)));

        /// <summary>The real time a span of game time takes at the current speed.</summary>
        public static TimeSpan ToReal(TimeSpan game)
        {
            if (game == Timeout.InfiniteTimeSpan || game <= TimeSpan.Zero) return game;
            double speed = _state.Speed;
            return speed == 1.0 ? game : TimeSpan.FromTicks(Math.Max(1L, (long)Math.Ceiling(game.Ticks / speed)));
        }

        /// <summary>Sets the speed (game seconds per real second, &gt; 0). Game time stays continuous.</summary>
        public static void SetSpeed(double speed)
        {
            if (!(speed > 0) || double.IsInfinity(speed)) throw new ArgumentOutOfRangeException(nameof(speed));
            lock (Gate)
            {
                long real = Stopwatch.GetTimestamp();
                State s = _state;
                _state = new State(speed, real, s.Lead(real), false);
            }
            Signal();
        }

        /// <summary>Runs the game clock <paramref name="speed"/> times faster until the returned scope is disposed.</summary>
        public static IDisposable Faster(double speed)
        {
            double before = Speed;
            SetSpeed(speed);
            return new Restore(before);
        }

        /// <summary>Jumps game time forward: due timers and delays fire.</summary>
        public static void Advance(TimeSpan by)
        {
            if (by <= TimeSpan.Zero) return;
            lock (Gate)
            {
                long real = Stopwatch.GetTimestamp();
                State s = _state;
                long jump = (long)(by.Ticks * (Stopwatch.Frequency / (double)TimeSpan.TicksPerSecond));
                _state = new State(s.Speed, real, s.Lead(real) + jump, false);
            }
            Signal();
        }

        /// <summary>Waits a span of game time (follows speed changes and jumps while it waits).</summary>
        public static Task Delay(TimeSpan game, CancellationToken cancellationToken = default)
        {
            if (game <= TimeSpan.Zero) return Task.CompletedTask;
            if (_state.Real) return Task.Delay(game, cancellationToken);
            return DelayScaled(game, cancellationToken);
        }

        /// <summary>Waits game milliseconds.</summary>
        public static Task Delay(int milliseconds, CancellationToken cancellationToken = default)
            => milliseconds == Timeout.Infinite ? Task.Delay(Timeout.Infinite, cancellationToken) : Delay(TimeSpan.FromMilliseconds(milliseconds), cancellationToken);

        private static async Task DelayScaled(TimeSpan game, CancellationToken cancellationToken)
        {
            long due = Timestamp + (long)(game.Ticks * (Stopwatch.Frequency / (double)TimeSpan.TicksPerSecond));
            while (true)
            {
                cancellationToken.ThrowIfCancellationRequested();
                long left = due - Timestamp;
                if (left <= 0) return;
                Task changed = _changed.Task;
                double realSeconds = left / (double)Stopwatch.Frequency / _state.Speed;
                // a little over the computed time so the check above sees it due
                var wait = TimeSpan.FromMilliseconds(Math.Ceiling(realSeconds * 1000.0) + 1);
                await Task.WhenAny(Task.Delay(wait, cancellationToken), changed).ConfigureAwait(false);
            }
        }

        private static void Signal()
        {
            TaskCompletionSource<bool> old = Interlocked.Exchange(ref _changed, NewSignal());
            old.TrySetResult(true);
            Changed?.Invoke();
        }

        private static TaskCompletionSource<bool> NewSignal() => new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);

        private sealed class Restore : IDisposable
        {
            private readonly double _speed;
            private int _done;

            public Restore(double speed) => _speed = speed;

            public void Dispose()
            {
                if (Interlocked.Exchange(ref _done, 1) == 0) SetSpeed(_speed);
            }
        }
    }
}
