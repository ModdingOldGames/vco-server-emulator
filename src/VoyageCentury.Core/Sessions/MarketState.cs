using VoyageCentury.Core.Data;

namespace VoyageCentury.Core.Sessions;

/// <summary>
/// Supply and demand per (port, good), shared by all players: selling a good pushes its price at that port down,
/// buying pushes it up; the pressure decays over real time (see <see cref="MarketRules"/>). In memory only.
/// </summary>
public sealed class MarketState
{
    private readonly object _gate = new();
    private readonly Dictionary<(string Place, string Item), (double Units, long At)> _pressure = [];

    /// <summary>Signed pressure: positive after sales (price falls), negative after purchases (price rises).</summary>
    public double Pressure(string place, string item, MarketRules rules)
    {
        lock (_gate) return Decayed(place, item, rules);
    }

    public void Add(string place, string item, double units, MarketRules rules)
    {
        lock (_gate) _pressure[(place, item)] = (Decayed(place, item, rules) + units, Environment.TickCount64);
    }

    public void Clear()
    {
        lock (_gate) _pressure.Clear();
    }

    /// <summary>Price factor in permille: 1000 - pressure * rules.SaturationPermillePerUnit, clamped to +-SaturationMaxPercent.</summary>
    public int FactorPermille(string place, string item, MarketRules rules)
    {
        double shift = Pressure(place, item, rules) * rules.SaturationPermillePerUnit;
        double max = rules.SaturationMaxPercent * 10.0;
        return (int)Math.Round(1000 - Math.Clamp(shift, -max, max));
    }

    private double Decayed(string place, string item, MarketRules rules)
    {
        if (!_pressure.TryGetValue((place, item), out var entry)) return 0;
        double minutes = (Environment.TickCount64 - entry.At) / 60000.0;
        double decay = minutes * rules.RecoveryUnitsPerMinute;
        double units = entry.Units > 0 ? Math.Max(0, entry.Units - decay) : Math.Min(0, entry.Units + decay);
        return units;
    }
}
