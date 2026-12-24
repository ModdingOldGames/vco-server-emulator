namespace VoyageCentury.Core.Data;

/// <summary>
/// The climate of the cities (data/game/city-weather.json, docs/city-weather.md): how much it rains by month and how. 0.70 has
/// no weather in its cities; every figure is our estimate from the general climate of the region [estimate].
/// </summary>
public sealed class CityWeatherRules
{
    public bool Enabled { get; set; } = true;
    /// <summary>A change gives every city another calendar.</summary>
    public int Seed { get; set; } = 1500;
    /// <summary>Each stretch of this many real minutes holds at most one shower or cloudy spell.</summary>
    public int SlotMinutes { get; set; } = 32;
    public double ShowerMinMinutes { get; set; } = 4;
    public double ShowerMaxMinutes { get; set; } = 12;
    /// <summary>Most of the time that rain may take in any month.</summary>
    public double MostRain { get; set; } = 0.22;
    public Dictionary<string, Climate> Climates { get; set; } = [];
    /// <summary>City by scene group (scene id / 1000).</summary>
    public Dictionary<int, CityClimate> Cities { get; set; } = [];

    public Climate? ClimateOf(int group) => Cities.TryGetValue(group, out CityClimate? city) ? Climates.GetValueOrDefault(city.Climate) : null;
}

public sealed class CityClimate
{
    /// <summary>English name, for GM commands and logs.</summary>
    public string Name { get; set; } = "";
    public string Climate { get; set; } = "";
}

public sealed class Climate
{
    /// <summary>Percent of the time it rains, January to December.</summary>
    public double[] Rain { get; set; } = [];
    /// <summary>Percent of the dry stretches that are cloudy, January to December (one value: all year).</summary>
    public double[] Clouds { get; set; } = [];
    /// <summary>Percent of the mornings with mist, January to December (one value: all year).</summary>
    public double[] Mist { get; set; } = [];
    /// <summary>Weights of the kinds of shower: drizzle, rain, heavy rain, thunderstorm.</summary>
    public double[] Showers { get; set; } = [];

    /// <summary>The value of a month (1-12); a list of one holds all year, an empty one is 0.</summary>
    public static double Of(double[] values, int month) => values.Length == 0 ? 0 : values[Math.Clamp(month - 1, 0, values.Length - 1)];
}
