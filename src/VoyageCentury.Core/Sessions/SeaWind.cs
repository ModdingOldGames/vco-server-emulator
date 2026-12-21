using System.Runtime.CompilerServices;
using VoyageCentury.Core.Data;

namespace VoyageCentury.Core.Sessions;

/// <summary>The wind of one high-seas map: its level (BBO 5-9) and the direction it blows towards, in degrees on the
/// protocol's compass (heading tenths / 10: 0 = +Z, 90 = +X).</summary>
public sealed class OceanWind
{
    public int Level { get; set; }
    public float Degrees { get; set; }
    public long NextLevelAt { get; set; }
    public long NextDirectionAt { get; set; }
}

/// <summary>
/// The server's wind model (WindRules; docs/research/bbo-deep/sea.md section 4). The high seas (scenes 1000xxx) have a
/// wind that drifts a level every minute or two and turns every few hours; every other sea map has a fixed level and
/// direction of its own. A ship's speed is her rated speed x (level / ReferenceLevel, high seas only) x
/// (1 + HeadingBonus x (1 - angle from the wind / 90 deg)). The client is told through the scene state (WindLevel,
/// WindOrient in radians), sent again to everyone on a high-seas map when its wind changes.
/// </summary>
public sealed class SeaWind
{
    private static readonly ConditionalWeakTable<ServerContext, SeaWind> Winds = new();
    private readonly Func<WindRules> _rules;
    private readonly Func<long> _clock;
    private readonly Random _random;
    private readonly Dictionary<int, OceanWind> _oceans = [];
    private readonly object _gate = new();

    public SeaWind(Func<WindRules> rules, Func<long>? clock = null, Random? random = null)
    {
        _rules = rules;
        _clock = clock ?? (() => GameClock.TickCount64);
        _random = random ?? new Random();
    }

    public static SeaWind Of(ServerContext context) => Winds.GetValue(context, c => new SeaWind(() => SeaWorld.Of(c).Data.Rules.Wind));

    public WindRules Rules => _rules();

    /// <summary>The high seas (the world maps 1000001 / 1000003): the drifting wind.</summary>
    public static bool IsOcean(int scene) => scene / 1000 == 1000;

    /// <summary>The wind on a sea map now.</summary>
    public (int Level, float Degrees) At(int scene)
    {
        WindRules rules = Rules;
        if (!IsOcean(scene)) return (rules.OffshoreLevel, FixedDegrees(scene));
        lock (_gate)
        {
            OceanWind wind = Ocean(scene, rules);
            return (wind.Level, wind.Degrees);
        }
    }

    /// <summary>The factor on a ship's speed sailing on this heading (tenths of a degree) in this scene.</summary>
    public float SpeedFactor(int scene, int heading)
    {
        WindRules rules = Rules;
        if (!rules.Enabled) return 1f;
        (int level, float degrees) = At(scene);
        float factor = HeadingFactor(rules, Relative(heading, degrees));
        return IsOcean(scene) ? factor * LevelFactor(rules, level) : factor;
    }

    /// <summary>1 + HeadingBonus with the wind (0 deg), 1 across it (90), 1 - HeadingBonus against it (180).</summary>
    public static float HeadingFactor(WindRules rules, float relativeDegrees)
        => 1f + rules.HeadingBonus * (1f - Math.Clamp(MathF.Abs(relativeDegrees), 0f, 180f) / 90f);

    /// <summary>Level / ReferenceLevel, no faster above SpeedCapLevel.</summary>
    public static float LevelFactor(WindRules rules, int level)
        => Math.Clamp(level, 0, Math.Max(1, rules.SpeedCapLevel)) / (float)Math.Max(1, rules.ReferenceLevel);

    /// <summary>The angle between a heading (tenths) and the direction the wind blows towards: 0-180 degrees.</summary>
    public static float Relative(int heading, float windDegrees)
    {
        float difference = ((heading / 10f - windDegrees) % 360f + 360f) % 360f;
        return difference > 180f ? 360f - difference : difference;
    }

    /// <summary>The fixed direction of an offshore or battle map (BBO: one per map), the same on every start.</summary>
    public static float FixedDegrees(int scene) => (uint)scene * 2654435761u % 360u;

    /// <summary>Sets a high-seas wind (GM, tests); it then drifts on from there.</summary>
    public void Set(int scene, int level, float degrees)
    {
        if (!IsOcean(scene)) return;
        lock (_gate)
        {
            OceanWind wind = Ocean(scene, Rules);
            wind.Level = level;
            wind.Degrees = (degrees % 360f + 360f) % 360f;
            long now = _clock();
            wind.NextLevelAt = now + LevelHold(Rules);
            wind.NextDirectionAt = now + DirectionHold(Rules);
        }
    }

    /// <summary>Steps every high-seas wind that is due; the scenes whose wind changed.</summary>
    public List<int> Tick()
    {
        var changed = new List<int>();
        WindRules rules = Rules;
        long now = _clock();
        lock (_gate)
        {
            foreach ((int scene, OceanWind wind) in _oceans)
            {
                bool moved = false;
                if (now >= wind.NextLevelAt)
                {
                    int next = Step(rules, wind.Level);
                    moved |= next != wind.Level;
                    wind.Level = next;
                    wind.NextLevelAt = now + LevelHold(rules);
                }
                if (now >= wind.NextDirectionAt)
                {
                    wind.Degrees = (float)(_random.NextDouble() * 360.0);
                    wind.NextDirectionAt = now + DirectionHold(rules);
                    moved = true;
                }
                if (moved) changed.Add(scene);
            }
        }
        return changed;
    }

    /// <summary>One step of the level's walk: up or down by one, kept to the weights of BBO's readings (Metropolis: the walk
    /// spends the weighted share of its time on each level).</summary>
    public int Step(WindRules rules, int level)
    {
        int index = rules.OceanLevels.IndexOf(level);
        if (index < 0) return Pick(rules);
        int target = index + (_random.Next(2) == 0 ? -1 : 1);
        if (target < 0 || target >= rules.OceanLevels.Count) return level;
        double from = Weight(rules, index), to = Weight(rules, target);
        return to >= from || _random.NextDouble() < to / Math.Max(1e-9, from) ? rules.OceanLevels[target] : level;
    }

    /// <summary>The mean speed factor and the mean time factor (1 / speed) of a voyage on a random heading, the level drawn
    /// from the weights: how much faster and how much longer voyages are on average than with no wind (time 1.008 with the
    /// defaults: 0.8 % longer).</summary>
    public static (double MeanSpeed, double MeanTime) Averages(WindRules rules)
    {
        double total = 0, speed = 0, time = 0;
        for (int i = 0; i < rules.OceanLevels.Count; i++)
        {
            double weight = Weight(rules, i);
            double level = LevelFactor(rules, rules.OceanLevels[i]);
            total += weight;
            speed += weight * level;
            time += weight / Math.Max(1e-6, level);
        }
        double b = Math.Clamp(rules.HeadingBonus, 0.0, 0.95);
        // uniform heading: the heading factor runs linearly from 1 - b to 1 + b, so its mean is 1 and its mean inverse
        // ln((1 + b) / (1 - b)) / 2b
        double inverse = b < 1e-6 ? 1.0 : Math.Log((1 + b) / (1 - b)) / (2 * b);
        return (speed / Math.Max(1e-9, total), time / Math.Max(1e-9, total) * inverse);
    }

    private static double Weight(WindRules rules, int index) => index < rules.LevelWeights.Count ? Math.Max(0, rules.LevelWeights[index]) : 1;

    private OceanWind Ocean(int scene, WindRules rules)
    {
        if (_oceans.TryGetValue(scene, out OceanWind? wind)) return wind;
        long now = _clock();
        wind = new OceanWind
        {
            Level = Pick(rules),
            Degrees = (float)(_random.NextDouble() * 360.0),
            NextLevelAt = now + LevelHold(rules),
            NextDirectionAt = now + DirectionHold(rules),
        };
        _oceans[scene] = wind;
        return wind;
    }

    private int Pick(WindRules rules)
    {
        if (rules.OceanLevels.Count == 0) return rules.ReferenceLevel;
        double total = 0;
        for (int i = 0; i < rules.OceanLevels.Count; i++) total += Weight(rules, i);
        double roll = _random.NextDouble() * total;
        for (int i = 0; i < rules.OceanLevels.Count; i++)
        {
            roll -= Weight(rules, i);
            if (roll < 0) return rules.OceanLevels[i];
        }
        return rules.OceanLevels[^1];
    }

    private long LevelHold(WindRules rules)
    {
        int min = Math.Max(1, rules.LevelChangeMinSeconds), max = Math.Max(min, rules.LevelChangeMaxSeconds);
        return (long)(min + _random.NextDouble() * (max - min)) * 1000L;
    }

    private long DirectionHold(WindRules rules)
    {
        double min = Math.Max(0.01, rules.DirectionHoldMinHours), max = Math.Max(min, rules.DirectionHoldMaxHours);
        return (long)((min + _random.NextDouble() * (max - min)) * 3_600_000.0);
    }
}
