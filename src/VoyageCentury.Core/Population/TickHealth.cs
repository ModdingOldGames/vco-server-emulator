namespace VoyageCentury.Core.Population;

/// <summary>
/// Tick health of the server with a population: how long the abstract simulation's ticks take, and how long anything that
/// needs the world lock (every client message, the 1 s world tick, the 250 ms combat tick) has to wait for it, measured by a
/// probe that takes the lock every 100 ms. Rolling windows of the last samples; read by the console and the soak test.
/// </summary>
public sealed class TickHealth
{
    private readonly object _gate = new();
    private readonly Window _simTick = new(3600);
    private readonly Window _lockWait = new(36000);
    private readonly Window _fullTick = new(3600);

    public void AddSimTick(double milliseconds) { lock (_gate) _simTick.Add(milliseconds); }
    public void AddLockWait(double milliseconds) { lock (_gate) _lockWait.Add(milliseconds); }
    public void AddFullBotCycle(double milliseconds) { lock (_gate) _fullTick.Add(milliseconds); }

    public Stats SimTick { get { lock (_gate) return _simTick.Stats(); } }
    public Stats LockWait { get { lock (_gate) return _lockWait.Stats(); } }

    public readonly record struct Stats(int Count, double Average, double P99, double Max, long Total)
    {
        public override string ToString() => $"n={Count} avg={Average:F2} ms p99={P99:F2} ms max={Max:F2} ms";
    }

    public string Describe() => $"abstract tick {SimTick}; world lock wait {LockWait}";

    private sealed class Window(int size)
    {
        private readonly double[] _samples = new double[size];
        private int _count;
        private int _next;
        private long _total;
        private double _max;

        public void Add(double value)
        {
            _samples[_next] = value;
            _next = (_next + 1) % _samples.Length;
            _count = Math.Min(_count + 1, _samples.Length);
            _total++;
            _max = Math.Max(_max, value);
        }

        public Stats Stats()
        {
            if (_count == 0) return new Stats(0, 0, 0, 0, _total);
            double[] sorted = _samples.Take(_count).Order().ToArray();
            return new Stats(_count, sorted.Average(), sorted[Math.Min(sorted.Length - 1, (int)Math.Ceiling(sorted.Length * 0.99) - 1)], _max, _total);
        }
    }
}
