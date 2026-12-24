using System.Runtime.CompilerServices;
using VoyageCentury.Core.Data;
using VoyageCentury.Core.Logging;

namespace VoyageCentury.Core.Sessions;

/// <summary>
/// The weather of the cities (docs/city-weather.md): for looks and sound only, it touches no rule of the game. Every city (scene
/// group) has a calendar worked out from its climate, the date and a fixed seed, so all its districts and all players share it
/// and it goes on through a scene change, a new login or a server restart. A GM can hold a state (/weather).
/// </summary>
public sealed class CityWeather
{
    public enum Reach
    {
        None,
        /// <summary>The sea in front of the city: its clouds only.</summary>
        Sky,
        Full,
    }

    private static readonly ConditionalWeakTable<ServerContext, CityWeather> Directories = new();
    private readonly Func<CityWeatherRules> _rules;
    private readonly ClockRules _clock;
    private readonly Func<int, string> _kindOf;
    private readonly Func<int, bool> _snows;
    private readonly Dictionary<int, List<WeatherSpell>> _held = [];
    private readonly Dictionary<int, int> _typeShown = [];
    private readonly object _gate = new();

    public CityWeather(Func<CityWeatherRules> rules, ClockRules clock, Func<int, string> kindOf, Func<int, bool>? snows = null)
    {
        _rules = rules;
        _clock = clock;
        _kindOf = kindOf;
        _snows = snows ?? (_ => false);
    }

    public static CityWeather Of(ServerContext context) => Directories.GetValue(context, c =>
    {
        Dictionary<int, string> kinds = GeneratedContent.SceneSummaries(c.Settings).ToDictionary(pair => pair.Key, pair => pair.Value.Kind);
        return new CityWeather(() => c.Data.CityWeather, c.Data.Rules.Clock, scene => kinds.GetValueOrDefault(scene, ""),
            group => group == ClientSession.HolidaySnowScene / 1000 && EventDirectory.Of(c).Active(ClientSession.HolidaySnowEvent));
    });

    public CityWeatherRules Rules => _rules();

    /// <summary>The seconds of the calendar: real time since the game clock's epoch.</summary>
    public double Now => (GameClock.UtcNow - Epoch).TotalSeconds;

    private DateTime Epoch => DateTime.TryParse(_clock.Epoch, System.Globalization.CultureInfo.InvariantCulture,
        System.Globalization.DateTimeStyles.AssumeUniversal | System.Globalization.DateTimeStyles.AdjustToUniversal, out DateTime parsed)
        ? parsed : new DateTime(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc);

    /// <summary>How a scene takes part: a city's streets, port, suburb and interiors fully, its offshore map with the clouds only;
    /// instances, wild islands, colonies, arenas and the world map not at all.</summary>
    public Reach ReachOf(int scene, int copy = 0)
    {
        CityWeatherRules rules = Rules;
        if (!rules.Enabled || copy != 0 || rules.ClimateOf(scene / 1000) == null) return Reach.None;
        return _kindOf(scene) switch
        {
            "city" or "dock" or "suburb" or "interior" => Reach.Full,
            "offshore" => Reach.Sky,
            _ => Reach.None,
        };
    }

    /// <summary>The spells that matter around a moment: what still dries, what is on, what gathers within the next minutes.</summary>
    public List<WeatherSpell> SpellsAt(int group, double t)
    {
        CityWeatherRules rules = Rules;
        List<WeatherSpell>? held;
        lock (_gate) held = _held.TryGetValue(group, out List<WeatherSpell>? list) ? list : null;
        IEnumerable<WeatherSpell> all = held ?? Calendar(rules, group, t);
        if (_snows(group)) all = all.Select(spell => spell.Dry());
        return all.Where(s => s.End + WeatherSpells.DrySeconds > t && s.Start - WeatherSpells.GatherSeconds < t + Ahead)
            .OrderBy(s => s.Start).Take(WeatherSpells.Most).ToList();
    }

    /// <summary>The scene state is sent once a game minute-hour (60 s); what it says reaches a little further.</summary>
    private const double Ahead = 200;

    private IEnumerable<WeatherSpell> Calendar(CityWeatherRules rules, int group, double t)
    {
        double slot = SlotSeconds(rules);
        long n = SlotOf(rules, group, t);
        for (long i = n - 1; i <= n + 1; i++)
            if (SlotSpell(rules, group, i) is { } spell) yield return spell;
        double day = 24.0 * Math.Max(1, _clock.HourSeconds);
        long today = (long)Math.Floor(t / day);
        for (long d = today; d <= today + 1; d++)
            if (MorningMist(rules, group, d) is { } mist) yield return mist;
    }

    private static double SlotSeconds(CityWeatherRules rules) => Math.Max(20, rules.SlotMinutes) * 60.0;

    // the cities' stretches start at different moments, so it does not begin to rain everywhere at once
    private static double Offset(CityWeatherRules rules, int group) => WeatherSpells.Unit(WeatherSpells.Hash((ulong)rules.Seed, (ulong)group, 1)) * SlotSeconds(rules);

    private static long SlotOf(CityWeatherRules rules, int group, double t) => (long)Math.Floor((t + Offset(rules, group)) / SlotSeconds(rules));

    /// <summary>The month (1-12) of the game's calendar at a moment (GameTime.Now).</summary>
    private int MonthAt(double t) => (int)(Math.Max(0, (long)(t / Math.Max(1, _clock.HourSeconds))) / (24 * 30) % 12) + 1;

    /// <summary>The shower or cloudy spell of one stretch of a city's calendar, or null for fair weather.</summary>
    public WeatherSpell? SlotSpell(CityWeatherRules rules, int group, long n)
    {
        if (rules.ClimateOf(group) is not { } climate) return null;
        double slot = SlotSeconds(rules), begin = n * slot - Offset(rules, group);
        ulong key = WeatherSpells.Hash((ulong)rules.Seed, (ulong)group, unchecked((ulong)n));
        double Roll(ulong i) => WeatherSpells.Unit(WeatherSpells.Hash(key, i, 2));
        int seed = (int)(key & 0xffffff);
        int month = MonthAt(begin + slot / 2);
        double least = Math.Max(1, rules.ShowerMinMinutes) * 60, most = Math.Max(least, rules.ShowerMaxMinutes * 60);
        // a shower with its clouds stays inside its stretch
        double room = slot - WeatherSpells.GatherSeconds - WeatherSpells.ClearSeconds;
        most = Math.Min(most, room);
        least = Math.Min(least, most);
        double share = Math.Clamp(Climate.Of(climate.Rain, month) / 100.0, 0, rules.MostRain);
        double chance = Math.Min(1.0, share * slot / ((least + most) / 2));
        if (Roll(0) < chance)
        {
            double length = least + (most - least) * Roll(1);
            double start = begin + WeatherSpells.GatherSeconds + (room - length) * Roll(2);
            WeatherKind kind = PickShower(climate, Roll(3));
            float strength = (float)Roll(4);
            float peak = kind switch
            {
                WeatherKind.Drizzle => 0.17f + 0.08f * strength,
                WeatherKind.Rain => 0.42f + 0.2f * strength,
                WeatherKind.HeavyRain => 0.8f + 0.15f * strength,
                _ => 0.86f + 0.14f * strength,
            };
            return new WeatherSpell(kind, peak, start, start + length, seed);
        }
        if (Roll(5) * 100.0 >= Climate.Of(climate.Clouds, month)) return null;
        double clouded = Math.Min(slot, 60.0 * (9 + 14 * Roll(6)));
        double from = begin + (slot - clouded) * Roll(7);
        return new WeatherSpell(WeatherKind.Clouds, 0.45f + 0.35f * (float)Roll(8), from, from + clouded, seed);
    }

    private static WeatherKind PickShower(Climate climate, double roll)
    {
        double total = climate.Showers.Take(4).Sum(w => Math.Max(0, w));
        if (total <= 0) return WeatherKind.Rain;
        double at = roll * total;
        for (int i = 0; i < Math.Min(4, climate.Showers.Length); i++)
        {
            at -= Math.Max(0, climate.Showers[i]);
            if (at < 0) return WeatherKind.Drizzle + i;
        }
        return WeatherKind.Rain;
    }

    /// <summary>Mist from about 3:30 to 9:30 of a game day (six real minutes).</summary>
    private WeatherSpell? MorningMist(CityWeatherRules rules, int group, long day)
    {
        if (rules.ClimateOf(group) is not { } climate) return null;
        double hour = Math.Max(1, _clock.HourSeconds), begin = day * 24 * hour;
        ulong key = WeatherSpells.Hash((ulong)rules.Seed, (ulong)group + 7919, unchecked((ulong)day));
        if (WeatherSpells.Unit(key) * 100.0 >= Climate.Of(climate.Mist, MonthAt(begin))) return null;
        double u = WeatherSpells.Unit(WeatherSpells.Hash(key, 1, 2));
        return new WeatherSpell(WeatherKind.Mist, 0.6f + 0.4f * (float)u, begin + (3.2 + 0.8 * u) * hour, begin + (8.8 + 1.4 * u) * hour, (int)(key & 0xffffff));
    }

    /// <summary>The weather of a city now.</summary>
    public WeatherNow At(int group)
    {
        double t = Now;
        return WeatherSpells.At(SpellsAt(group, t), t);
    }

    /// <summary>What the scene state carries: the OpenVCO property (empty: no city weather here) and the original client's
    /// WeatherType (null: the world's own).</summary>
    public (string Text, int? Type) SceneState(int scene, int copy = 0)
    {
        Reach reach = ReachOf(scene, copy);
        if (reach == Reach.None) return ("", null);
        double t = Now;
        List<WeatherSpell> spells = SpellsAt(scene / 1000, t);
        // offshore the type stays the sea's own: sea battles, waves and the original client see no change there
        if (reach == Reach.Sky) return (WeatherSpells.Write(spells.Select(spell => spell.Dry()), t), null);
        return (WeatherSpells.Write(spells, t), WeatherSpells.OriginalType(WeatherSpells.At(spells, t)));
    }

    // ---- GM ---------------------------------------------------------------------------------------------------------------

    /// <summary>The words of /weather and what they hold.</summary>
    public static readonly string[] Words = ["clear", "cloudy", "gathering", "drizzle", "rain", "heavy", "thunder", "clearing", "mist"];

    /// <summary>Holds a state over a city until /weather auto; false for an unknown word.</summary>
    public bool Hold(int group, string word)
    {
        const double ever = 30 * 86400.0;
        double t = Now;
        int seed = (int)(WeatherSpells.Hash((ulong)group, (ulong)t, 5) & 0xffffff);
        // long begun and far from over: the full strength at once
        WeatherSpell Full(WeatherKind kind, float peak) => new(kind, peak, t - 600, t + ever, seed);
        List<WeatherSpell>? spells = word switch
        {
            "clear" => [],
            "cloudy" => [Full(WeatherKind.Clouds, 0.7f)],
            // a whole shower from its first clouds on, then fair weather
            "gathering" => [new(WeatherKind.Rain, 0.55f, t + 100, t + 400, seed)],
            "drizzle" => [Full(WeatherKind.Drizzle, 0.22f)],
            "rain" => [Full(WeatherKind.Rain, 0.55f)],
            "heavy" => [Full(WeatherKind.HeavyRain, 0.95f)],
            // from the middle of a storm of 40 minutes: near strokes, moving off later
            "thunder" => [new(WeatherKind.Thunderstorm, 1f, t - 1200, t + 1200, seed)],
            "clearing" => [new(WeatherKind.Rain, 0.6f, t - 500, t - 5, seed)],
            "mist" => [Full(WeatherKind.Mist, 1f)],
            _ => null,
        };
        if (spells == null) return false;
        lock (_gate) _held[group] = spells;
        return true;
    }

    public void Release(int group)
    {
        lock (_gate) _held.Remove(group);
    }

    public bool Held(int group)
    {
        lock (_gate) return _held.ContainsKey(group);
    }

    /// <summary>The city of a name as in city-weather.json (its first letters are enough), or null.</summary>
    public int? Find(string name)
    {
        if (name.Length < 3) return null;
        string wanted = name.Replace("_", " ");
        foreach ((int group, CityClimate city) in Rules.Cities)
            if (city.Name.StartsWith(wanted, StringComparison.OrdinalIgnoreCase)) return group;
        return null;
    }

    /// <summary>A line for the GM: "London: rain (rain 0.55, clouds 0.82, wet 0.85), calendar".</summary>
    public string Describe(int group)
    {
        WeatherNow now = At(group);
        string soon = now.RainIn > 0 ? FormattableString.Invariant($", rain in {now.RainIn:F0} s") : "";
        return FormattableString.Invariant($"{Rules.Cities[group].Name}: {now.State} (rain {now.Rain:F2}, clouds {now.Clouds:F2}, wet {now.Wet:F2}, mist {now.Mist:F2}{soon}), {(Held(group) ? "held by a GM" : "calendar")}");
    }

    // ---- telling the players ------------------------------------------------------------------------------------------------

    /// <summary>Once a second: a city whose WeatherType for the original client changed tells the players in it. (The OpenVCO
    /// client follows the spells by itself.)</summary>
    public void Tick(World world)
    {
        foreach (IGrouping<int, ClientSession> city in world.Sessions.Where(s => s.InWorld && ReachOf(s.Scene, s.Copy) == Reach.Full).GroupBy(s => s.Scene / 1000).ToList())
        {
            int type = WeatherSpells.OriginalType(At(city.Key));
            bool known = _typeShown.TryGetValue(city.Key, out int shown);
            _typeShown[city.Key] = type;
            if (known && shown != type) Tell(world, city.Key);
        }
    }

    /// <summary>Sends the scene state to everybody in the city and off its coast.</summary>
    public void Tell(World world, int group)
    {
        foreach (ClientSession session in world.Sessions.Where(s => s.InWorld && s.Scene / 1000 == group).ToList())
        {
            try
            {
                session.SendSceneState(world.Time);
            }
            catch (Exception exception)
            {
                Log.Error(session.Tag, exception);
            }
        }
    }
}
