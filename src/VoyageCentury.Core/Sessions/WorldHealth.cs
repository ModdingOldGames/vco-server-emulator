using System.Diagnostics;
using System.Globalization;
using System.Text;

namespace VoyageCentury.Core.Sessions;

/// <summary>
/// What holds the world lock and for how long, and what waited for it: summed per name for the server's health line once a
/// minute (BotPopulation, "Population health"). A hold costs two clock reads, two reads of the thread's allocation counter and
/// one dictionary entry; the names are the kinds of work ("world tick", "client Move"), never a player or a file. The
/// allocations per name show who makes the garbage collector work (server speed, 2026-12-29: 1 GB heap against 0.3 GB).
/// </summary>
public sealed class WorldHealth
{
    private readonly object _gate = new();
    private volatile string _holder = "";
    private Dictionary<string, (int Count, double Milliseconds, long Bytes)> _held = new(StringComparer.Ordinal);
    private Dictionary<string, (int Count, double Milliseconds, double Most)> _waits = new(StringComparer.Ordinal);

    /// <summary>The kind of work that holds the lock now ("" when nobody or work without a name).</summary>
    public string Holder => _holder;

    /// <summary>Call right after taking the lock; the time until Dispose counts for this name.</summary>
    public Hold Enter(string who) => new(this, who);

    /// <summary>A part of a hold (monsters inside the world tick, the bots inside the population tick).</summary>
    public void Add(string part, double milliseconds, long bytes = 0)
    {
        lock (_gate)
        {
            (int count, double total, long allocated) = _held.GetValueOrDefault(part);
            _held[part] = (count + 1, total + milliseconds, allocated + bytes);
        }
    }

    /// <summary>Somebody waited this long while this work held the lock.</summary>
    public void Waited(string holder, double milliseconds)
    {
        string name = holder.Length > 0 ? holder : "other";
        lock (_gate)
        {
            (int count, double total, double most) = _waits.GetValueOrDefault(name);
            _waits[name] = (count + 1, total + milliseconds, Math.Max(most, milliseconds));
        }
    }

    /// <summary>The sums since the last call, the biggest first, as "name 12.3 s (40)"; the sums start again.</summary>
    public (string Held, string Waits, int WaitCount, double WaitMost, string Allocated) TakeMinute(int most = 8)
    {
        Dictionary<string, (int Count, double Milliseconds, long Bytes)> held;
        Dictionary<string, (int Count, double Milliseconds, double Most)> waits;
        lock (_gate)
        {
            (held, _held) = (_held, new(StringComparer.Ordinal));
            (waits, _waits) = (_waits, new(StringComparer.Ordinal));
        }
        string Seconds(double ms) => (ms / 1000).ToString("0.0", CultureInfo.InvariantCulture);
        string heldText = string.Join(", ", held.OrderByDescending(p => p.Value.Milliseconds).Take(most).Select(p => $"{p.Key} {Seconds(p.Value.Milliseconds)} s ({p.Value.Count})"));
        string waitText = string.Join(", ", waits.OrderByDescending(p => p.Value.Milliseconds).Take(most).Select(p => $"{p.Key} {p.Value.Count}"));
        string allocatedText = string.Join(", ", held.Where(p => p.Value.Bytes >= 1048576).OrderByDescending(p => p.Value.Bytes).Take(most)
            .Select(p => $"{p.Key} {(p.Value.Bytes / 1048576.0).ToString("0", CultureInfo.InvariantCulture)} MB"));
        return (heldText, waitText, waits.Values.Sum(w => w.Count), waits.Count == 0 ? 0 : waits.Values.Max(w => w.Most), allocatedText);
    }

    public readonly struct Hold : IDisposable
    {
        private readonly WorldHealth? _health;
        private readonly string _who, _before;
        private readonly long _start, _bytes;

        internal Hold(WorldHealth health, string who)
        {
            _health = health;
            _who = who;
            _before = health._holder;
            health._holder = who;
            _start = Stopwatch.GetTimestamp();
            _bytes = GC.GetAllocatedBytesForCurrentThread();
        }

        public void Dispose()
        {
            if (_health == null) return;
            _health.Add(_who, Stopwatch.GetElapsedTime(_start).TotalMilliseconds, GC.GetAllocatedBytesForCurrentThread() - _bytes);
            _health._holder = _before;
        }
    }
}
