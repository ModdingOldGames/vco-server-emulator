using OpenVCO.Client;
using OpenVCO.Formats.Navigation;
using OpenVCO.Protocol;
using VoyageCentury.Core.Data;
using VoyageCentury.Core.Sessions;
using Xunit;
using Xunit.Abstractions;

namespace OpenVCO.Integration.Tests;

/// <summary>The weather of the cities (CityWeather, WeatherSpells, city-weather.json, RoofMap; docs/city-weather.md).</summary>
[Collection("server")]
public sealed class CityWeatherTests
{
    private static readonly TimeSpan Wait = TimeSpan.FromSeconds(10);
    private readonly ServerFixture _fixture;
    private readonly ITestOutputHelper _output;

    public CityWeatherTests(ServerFixture fixture, ITestOutputHelper output)
    {
        _fixture = fixture;
        _output = output;
    }

    private ServerContext Context => _fixture.Server!.Context;

    private static CityWeatherRules Rules() => System.Text.Json.JsonSerializer.Deserialize<CityWeatherRules>(
        File.ReadAllText(Path.Combine(TestEnvironment.RepositoryRoot, "data", "game", "city-weather.json")), VoyageCentury.Core.Configuration.EmulatorSettings.Json)!;

    private static CityWeather Weather(CityWeatherRules rules, bool snow = false)
        => new(() => rules, new ClockRules { HourSeconds = 60, Epoch = "2026-01-01" }, _ => "city", _ => snow);

    [Fact]
    public void Every_climate_is_complete_and_every_city_has_one()
    {
        CityWeatherRules rules = Rules();
        foreach ((string name, Climate climate) in rules.Climates)
        {
            Assert.True(climate.Rain.Length == 12, name);
            Assert.True(climate.Clouds.Length is 1 or 12, name);
            Assert.True(climate.Mist.Length is 1 or 12, name);
            Assert.True(climate.Showers.Length == 4 && climate.Showers.Sum() > 0, name);
            Assert.All(climate.Rain, share => Assert.InRange(share, 0, 22));
            // thunderstorms are rare: at most one shower in five
            Assert.True(climate.Showers[3] <= 0.2 * climate.Showers.Sum(), name);
        }
        foreach ((int group, CityClimate city) in rules.Cities) Assert.True(rules.ClimateOf(group) != null, city.Name);
    }

    /// <summary>A whole game year (six real days) of every city, sampled every ten seconds.</summary>
    [Fact]
    public void A_year_is_mostly_fair_and_follows_the_climate()
    {
        CityWeatherRules rules = Rules();
        CityWeather weather = Weather(rules);
        const double month = 30 * 24 * 60.0, step = 10;
        var year = new Dictionary<string, double>();
        var monsoon = new Dictionary<int, double>();
        foreach ((int group, CityClimate city) in rules.Cities)
        {
            int wet = 0, storm = 0, cloudy = 0, all = 0;
            for (int m = 0; m < 12; m++)
            {
                int wetMonth = 0, allMonth = 0;
                for (double t = m * month; t < (m + 1) * month; t += step)
                {
                    WeatherNow now = WeatherSpells.At(weather.SpellsAt(group, t), t);
                    all++; allMonth++;
                    if (now.Rain > 0.02f) { wet++; wetMonth++; }
                    if (now.Thunder > 0.5f) storm++;
                    if (now.Clouds > 0.3f) cloudy++;
                }
                if (city.Name == "Bombay") monsoon[m + 1] = 100.0 * wetMonth / allMonth;
            }
            year[city.Name] = 100.0 * wet / all;
            _output.WriteLine($"{city.Name,-12} rain {100.0 * wet / all,5:F1} %  thunder {100.0 * storm / all,4:F1} %  clouds {100.0 * cloudy / all,5:F1} %");
            Assert.True(year[city.Name] < 22, city.Name);
            Assert.True(100.0 * storm / all < 3.5, city.Name);
        }
        _output.WriteLine("Bombay by month: " + string.Join(' ', monsoon.Select(p => FormattableString.Invariant($"{p.Key}:{p.Value:F0}"))));
        Assert.InRange(year["London"], 9, 20);
        Assert.InRange(year["Hamburg"], 9, 20);
        Assert.True(year["Aden"] < 3);
        Assert.True(year["Suez"] < 3);
        Assert.True((monsoon[6] + monsoon[7] + monsoon[8]) / 3 > 10);
        Assert.Equal(0, monsoon[1] + monsoon[2], 3);
    }

    [Fact]
    public void Showers_last_minutes_and_nothing_jumps()
    {
        CityWeatherRules rules = Rules();
        CityWeather weather = Weather(rules);
        double begun = -1;
        int showers = 0;
        WeatherNow before = default;
        for (double t = 0; t < 4 * 86400; t += 1)
        {
            WeatherNow now = WeatherSpells.At(weather.SpellsAt(1007, t), t);
            if (t > 0)
            {
                Assert.True(Math.Abs(now.Rain - before.Rain) < 0.05f && Math.Abs(now.Clouds - before.Clouds) < 0.05f && Math.Abs(now.Wet - before.Wet) < 0.05f
                    && Math.Abs(now.Mist - before.Mist) < 0.05f && Math.Abs(now.Wind - before.Wind) < 0.05f, $"jump at {t}");
                if (now.Rain > 0f && before.Rain <= 0f)
                {
                    begun = t;
                    showers++;
                    Assert.InRange(before.RainIn, 0f, 2f);
                    Assert.True(now.Clouds > 0.6f, "rain out of a clear sky");
                }
                if (now.Rain <= 0f && before.Rain > 0f && begun >= 0)
                {
                    Assert.InRange(t - begun, 4 * 60 - 3, 12 * 60 + 3);
                    Assert.True(now.Wet > 0.3f, "dry at once");
                }
            }
            before = now;
        }
        Assert.True(showers > 20, $"{showers} showers");
    }

    [Fact]
    public void The_property_reads_back_to_the_same_weather()
    {
        CityWeather weather = Weather(Rules());
        int longest = 0;
        for (double t = 0; t < 86400; t += 97)
        {
            List<WeatherSpell> spells = weather.SpellsAt(1050, t);
            string text = WeatherSpells.Write(spells, t);
            longest = Math.Max(longest, text.Length);
            List<WeatherSpell> read = WeatherSpells.Read(text)!;
            // what a client works out until the next scene state (60 s) is what the server works out then
            foreach (double later in new[] { 0.0, 30, 65 })
            {
                WeatherNow here = WeatherSpells.At(weather.SpellsAt(1050, t + later), t + later), there = WeatherSpells.At(read, later);
                Assert.True(Math.Abs(here.Rain - there.Rain) < 0.02f && Math.Abs(here.Clouds - there.Clouds) < 0.02f && Math.Abs(here.Wet - there.Wet) < 0.02f, $"{t}+{later}");
                // (times go in tenths of a second, strengths in percent: a state may begin a moment earlier or later)
                Assert.True(here.State == there.State || WeatherSpells.At(read, later - 2).State != WeatherSpells.At(read, later + 2).State, $"{t}+{later}: {here.State} {there.State}");
            }
        }
        Assert.InRange(longest, 10, 250);
        Assert.Null(WeatherSpells.Read(""));
        Assert.Null(WeatherSpells.Read("2;1,2,3,4,5"));
        Assert.Null(WeatherSpells.Read("1;9,2,3,4,5"));
        Assert.Null(WeatherSpells.Read("1;rain"));
        Assert.Empty(WeatherSpells.Read("1")!);
    }

    [Fact]
    public void A_thunderstorm_draws_near_and_moves_off()
    {
        var spells = new List<WeatherSpell> { new(WeatherKind.Thunderstorm, 1f, 100, 700, 1234) };
        List<LightningStroke> strokes = WeatherSpells.Strokes(spells, 0, 900).ToList();
        Assert.InRange(strokes.Count, 15, 60);
        Assert.True(strokes[0].Metres > 3000 && strokes[^1].Metres > 3000);
        Assert.True(strokes.Min(s => s.Metres) < 1500);
        Assert.All(strokes, s => Assert.InRange(s.ThunderDelay, 1f, 22f));
        // asked in steps, the same strokes come once each
        var steps = new List<LightningStroke>();
        for (double t = 0; t < 900; t += 0.7) steps.AddRange(WeatherSpells.Strokes(spells, t, Math.Min(900, t + 0.7)));
        Assert.Equal(strokes.Select(s => s.At), steps.Select(s => s.At));
    }

    [Fact]
    public void Athens_stays_dry_under_the_holiday_snow()
    {
        CityWeatherRules rules = Rules();
        CityWeather snow = Weather(rules, snow: true), plain = Weather(rules);
        bool wetOtherwise = false, clouds = false;
        for (double t = 0; t < 6 * 86400; t += 30)
        {
            WeatherNow now = WeatherSpells.At(snow.SpellsAt(1024, t), t);
            Assert.True(now.Rain == 0f && now.Wet == 0f && now.Thunder == 0f);
            clouds |= now.Clouds > 0.6f;
            wetOtherwise |= WeatherSpells.At(plain.SpellsAt(1024, t), t).Rain > 0.3f;
        }
        Assert.True(wetOtherwise && clouds);
    }

    private async Task<GameClient> JoinAsync(string account)
    {
        var client = new GameClient(new GameClientOptions { Host = "127.0.0.1", ListPort = _fixture.Server!.ListPort, Account = account, Password = "secret" });
        await client.JoinAsync(account);
        Assert.True(await client.PumpUntilAsync(() => client.World.Self.MoveCount > 0 && client.World.Views.Count > 0, Wait), "not in the world");
        return client;
    }

    private static async Task GoAsync(GameClient client, int scene, bool ship = false)
    {
        client.Say((ship ? "/ship " : "/go ") + scene);
        Assert.True(await client.PumpUntilAsync(() => client.World.SceneId == scene, Wait), $"did not reach {scene}");
        await client.PumpUntilAsync(() => false, TimeSpan.FromMilliseconds(400));
    }

    [ClientInstallFact]
    public async Task All_districts_and_players_of_a_city_share_the_weather()
    {
        using GameClient first = await JoinAsync("weatherone");
        using GameClient second = await JoinAsync("weathertwo");
        try
        {
            await GoAsync(first, 1007001);
            await GoAsync(second, 1007004);
            first.Say("/weather heavy");
            Assert.True(await second.PumpUntilAsync(() => second.World.WeatherNow.State == WeatherState.HeavyRain, Wait), "the tavern guest hears nothing");
            foreach (int scene in new[] { 1007002, 1007004, 1007006, 1007999, 1007001 })
            {
                await GoAsync(first, scene);
                Assert.Equal(WeatherState.HeavyRain, first.World.WeatherNow.State);
                Assert.Equal("5", first.World.SceneText("WeatherType"));
            }
            int hp;
            lock (Context.World.Sync) hp = Context.World.Sessions.First(s => s.Name.Equals("weatherone", StringComparison.OrdinalIgnoreCase)).Hp;
            // the sea off the city: its clouds, no rain, its own WeatherType
            await GoAsync(first, 1007003, ship: true);
            Assert.True(first.World.WeatherNow.Clouds > 0.8f && first.World.WeatherNow.Rain == 0f);
            Assert.Equal("3", first.World.SceneText("WeatherType"));
            await GoAsync(first, 1000001, ship: true);
            Assert.Null(first.World.Weather);
            // another city has its own
            lock (Context.World.Sync) CityWeather.Of(Context).Hold(1003, "clear");
            await GoAsync(first, 1003001);
            Assert.Equal(WeatherState.Clear, first.World.WeatherNow.State);
            // a new login finds the same rain
            using GameClient third = await JoinAsync("weatherthree");
            await GoAsync(third, 1007001);
            Assert.Equal(WeatherState.HeavyRain, third.World.WeatherNow.State);
            lock (Context.World.Sync) Assert.Equal(hp, Context.World.Sessions.First(s => s.Name.Equals("weatherone", StringComparison.OrdinalIgnoreCase)).Hp);
        }
        finally
        {
            CityWeather.Of(Context).Release(1007);
            CityWeather.Of(Context).Release(1003);
        }
    }

    [ClientInstallFact]
    public async Task Gm_can_hold_every_state()
    {
        using GameClient client = await JoinAsync("weathergm");
        try
        {
            await GoAsync(client, 1011001);
            foreach ((string word, WeatherState state) in new[] { ("clear", WeatherState.Clear), ("cloudy", WeatherState.Cloudy), ("gathering", WeatherState.Gathering),
                ("drizzle", WeatherState.Drizzle), ("rain", WeatherState.Rain), ("heavy", WeatherState.HeavyRain), ("thunder", WeatherState.Thunderstorm),
                ("clearing", WeatherState.Clearing), ("mist", WeatherState.Mist) })
            {
                client.Say("/weather " + word);
                Assert.True(await client.PumpUntilAsync(() => client.World.WeatherNow.State == state, Wait), $"{word}: {client.World.WeatherNow.State}");
            }
            // the old form fixes the original client's WeatherType for this player only
            client.Say("/weather 4 1 22");
            Assert.True(await client.PumpUntilAsync(() => client.World.SceneText("WeatherType") == "4" && client.World.SceneText("Hour") == "22" && client.World.Weather == null, Wait));
            client.Say("/weather off");
            Assert.True(await client.PumpUntilAsync(() => client.World.Weather != null, Wait));
        }
        finally
        {
            CityWeather.Of(Context).Release(1011);
        }
    }

    [ClientInstallFact]
    public void Only_settled_cities_take_part()
    {
        CityWeather weather = CityWeather.Of(Context);
        foreach (int scene in new[] { 1024001, 1024002, 1024004, 1024005, 1024006, 1024999, 1040999, 1054007, 1521001 }) Assert.Equal(CityWeather.Reach.Full, weather.ReachOf(scene));
        Assert.Equal(CityWeather.Reach.Sky, weather.ReachOf(1024003));
        Assert.Equal(CityWeather.Reach.None, weather.ReachOf(1024001, copy: 1));
        foreach (int scene in new[] { 1000001, 1018008, 1016013, 1507001, 1505002, 1602101, 1602401, 1603001, 1701001, 1900022, 1099006 }) Assert.Equal(CityWeather.Reach.None, weather.ReachOf(scene));
    }

    /// <summary>The roofs of every city street and port: quick to make, and neither no roofs nor nothing but roofs.</summary>
    [ClientInstallFact]
    public void Roofs_are_known_in_every_town()
    {
        string resource = Context.Settings.ResourcePath;
        var bad = new List<string>();
        foreach (int group in Context.Data.CityWeather.Cities.Keys)
            foreach (int scene in new[] { group * 1000 + 1, group * 1000 + 2 })
            {
                if (!Context.Data.Scenes.Exists(scene)) continue;
                var watch = System.Diagnostics.Stopwatch.StartNew();
                RoofMap? roofs = RoofMap.Get(resource, scene);
                long ms = watch.ElapsedMilliseconds;
                StandingGround? ground = SeatFinder.GroundOf(resource, scene);
                NavGrid? grid = SceneNavigation.ForLand(resource, scene);
                if (roofs == null || ground == null || grid == null) { bad.Add($"{scene}: no map"); continue; }
                int open = 0, dry = 0;
                for (int z = 0; z < grid.Height; z += 2)
                    for (int x = 0; x < grid.Width; x += 2)
                    {
                        (float px, float pz) = grid.Center(x, z);
                        if (!grid.IsWalkable(px, pz) || ground.FloorAt(px, pz) is not { } floor) continue;
                        if (roofs.Sheltered(px, floor, pz)) dry++; else open++;
                    }
                double share = 100.0 * dry / Math.Max(1, dry + open);
                _output.WriteLine($"{scene} {Context.Data.NameOf(Context.Data.SceneNameKeyOf(scene)),-22} {roofs.Width}x{roofs.Height} {ms,5} ms, {share,5:F1} % of the ways under a roof");
                if (share > 60 || open == 0) bad.Add($"{scene}: {share:F0} % under roofs");
            }
        Assert.True(bad.Count == 0, string.Join("; ", bad));
    }
}
