using System.Globalization;
using OpenVCO.Client;
using OpenVCO.Protocol;
using VoyageCentury.Core.Data;
using VoyageCentury.Core.Sessions;
using Xunit;
using Xunit.Abstractions;

namespace OpenVCO.Integration.Tests;

/// <summary>
/// The wind model (SeaWind, WindRules; docs/research/bbo-deep/sea.md section 4), from the field research log checkpoint
/// 20261221T1420Z: on the high seas speed x level / 6 (no faster above 8) x (1 + 0.23 x (1 - angle from the wind / 90)),
/// the level walking 5-9 about every 100 s, the direction holding for hours; offshore maps one level (7) and direction each,
/// the heading curve only. The scene state carries WindLevel and WindOrient (radians) to the client.
/// </summary>
[Collection("server")]
public sealed class SeaWindTests
{
    private static readonly TimeSpan Wait = TimeSpan.FromSeconds(10);
    private readonly ServerFixture _fixture;
    private readonly ITestOutputHelper _output;

    public SeaWindTests(ServerFixture fixture, ITestOutputHelper output)
    {
        _fixture = fixture;
        _output = output;
    }

    private World World => _fixture.Server!.Context.World;

    private SeaWind Wind => SeaWind.Of(_fixture.Server!.Context);

    [Fact]
    public void The_heading_curve_and_the_level_follow_BBO()
    {
        var rules = new WindRules();
        // BBO reversals: with the wind 1.59 x against it; across it the ship's rated speed
        Assert.Equal(1.23f, SeaWind.HeadingFactor(rules, 0f), 3);
        Assert.Equal(1f, SeaWind.HeadingFactor(rules, 90f), 3);
        Assert.Equal(0.77f, SeaWind.HeadingFactor(rules, 180f), 3);
        Assert.InRange(SeaWind.HeadingFactor(rules, 0f) / SeaWind.HeadingFactor(rules, 180f), 1.55f, 1.65f);
        // linear: 45 degrees off the wind is halfway
        Assert.Equal(1.115f, SeaWind.HeadingFactor(rules, 45f), 3);
        // BBO back-to-back readings: 5 -> 6 x1.20, 6 -> 7 x1.167, 5 -> 7 x1.40; 8 and 9 no faster than 8
        Assert.Equal(1.2f, SeaWind.LevelFactor(rules, 6) / SeaWind.LevelFactor(rules, 5), 3);
        Assert.Equal(7f / 6f, SeaWind.LevelFactor(rules, 7) / SeaWind.LevelFactor(rules, 6), 3);
        Assert.Equal(1f, SeaWind.LevelFactor(rules, 6), 3);
        Assert.Equal(SeaWind.LevelFactor(rules, 8), SeaWind.LevelFactor(rules, 9));
        // the protocol compass: heading tenths / 10 against the direction the wind blows towards, either way round
        Assert.Equal(0f, SeaWind.Relative(2280, 228f), 3);
        Assert.Equal(51.5f, SeaWind.Relative(2795, 228f), 2);
        Assert.Equal(10f, SeaWind.Relative(3550, 5f), 3);
        Assert.Equal(180f, SeaWind.Relative(0, 180f), 3);
    }

    /// <summary>The owner's bound: voyages are not much longer on average than before the wind (all courses alike, the level
    /// drawn from BBO's readings). Today's speeds are those of level 6, across the wind.</summary>
    [Fact]
    public void Voyages_take_about_as_long_on_average_as_before()
    {
        (double speed, double time) = SeaWind.Averages(new WindRules());
        _output.WriteLine(FormattableString.Invariant($"mean speed x{speed:F3}, mean voyage time x{time:F3}"));
        Assert.InRange(speed, 1.0, 1.06);
        Assert.InRange(time, 0.98, 1.03);
        // the extremes: against a level-5 wind 0.64 of today's speed, before a level-8 one 1.64
        var rules = new WindRules();
        Assert.Equal(0.642f, SeaWind.LevelFactor(rules, 5) * SeaWind.HeadingFactor(rules, 180f), 2);
        Assert.Equal(1.64f, SeaWind.LevelFactor(rules, 8) * SeaWind.HeadingFactor(rules, 0f), 2);
    }

    [Fact]
    public void The_level_walks_one_step_at_a_time_in_BBOs_shares_and_the_direction_holds_for_hours()
    {
        var rules = new WindRules();
        long now = 0;
        var wind = new SeaWind(() => rules, () => now, new Random(7));
        (int level, float degrees) = wind.At(1000001);
        Assert.Contains(level, rules.OceanLevels);
        var seen = new Dictionary<int, long>();
        int changes = 0, turns = 0;
        long lastTurn = 0;
        var holds = new List<double>();
        // 60 days of wind, one second at a time is too slow: step to the next change
        for (int i = 0; i < 400_000; i++)
        {
            now += 10_000;
            int before = wind.At(1000001).Level;
            float direction = wind.At(1000001).Degrees;
            if (wind.Tick().Contains(1000001))
            {
                (int after, float turned) = wind.At(1000001);
                Assert.True(Math.Abs(after - before) <= 1, $"{before} -> {after}");
                if (after != before) changes++;
                if (turned != direction)
                {
                    if (turns++ > 0) holds.Add((now - lastTurn) / 3_600_000.0);
                    lastTurn = now;
                }
            }
            seen[wind.At(1000001).Level] = seen.GetValueOrDefault(wind.At(1000001).Level) + 1;
        }
        double total = seen.Values.Sum();
        string shares = string.Join(", ", seen.OrderBy(p => p.Key).Select(p => FormattableString.Invariant($"{p.Key}: {100 * p.Value / total:F1} %")));
        _output.WriteLine($"{changes} level changes, {turns} turns of the wind (holds {holds.Min():F1}-{holds.Max():F1} h); {shares}");
        double weights = rules.LevelWeights.Sum();
        for (int i = 0; i < rules.OceanLevels.Count; i++)
            Assert.InRange(100 * seen.GetValueOrDefault(rules.OceanLevels[i]) / total, 100 * rules.LevelWeights[i] / weights - 3, 100 * rules.LevelWeights[i] / weights + 3);
        Assert.All(holds, h => Assert.InRange(h, rules.DirectionHoldMinHours - 0.01, rules.DirectionHoldMaxHours + 0.01));
        Assert.True(turns > 50, $"{turns} turns");
    }

    [ClientInstallFact]
    public async Task On_the_high_seas_a_ship_sails_faster_with_the_wind_and_the_client_is_told_of_it()
    {
        using GameClient client = await JoinAsync("itwindsea");
        await GoAsync(client, 1000001, ship: true);
        ClientSession session = Session(client);
        OnServer(() => { Wind.Set(1000001, 6, 90f); session.OnWindChanged(World.Time); return 0; });
        // the scene state: BBO's level and its direction in radians (0.70 HUD "Wind Power Level 6" and the wind arrow)
        Assert.True(await client.PumpUntilAsync(() => Scene(client, "WindLevel") == 6f && MathF.Abs(Scene(client, "WindOrient") - MathF.PI / 2f) < 1e-3f, Wait),
            $"WindLevel {Scene(client, "WindLevel")}, WindOrient {Scene(client, "WindOrient")}");

        (float x, float z) = (client.World.Self.X, client.World.Self.Z);
        float Sail(float dx)
        {
            return OnServer(() =>
            {
                session.MoveTo(x + dx, z);
                return session.Mover!.Speed;
            });
        }
        float rated = OnServer(() => session.ShipSpeed);
        float with = Sail(40f), withHeading = OnServer(() => session.Mover!.Heading);
        float against = Sail(-40f), againstHeading = OnServer(() => session.Mover!.Heading);
        _output.WriteLine(FormattableString.Invariant($"rated {rated:F3}, with the wind {with:F3} (heading {withHeading}), against {against:F3} (heading {againstHeading})"));
        var rules = Wind.Rules;
        Assert.Equal(rated * SeaWind.HeadingFactor(rules, SeaWind.Relative((int)withHeading, 90f)), with, 3);
        Assert.Equal(rated * SeaWind.HeadingFactor(rules, SeaWind.Relative((int)againstHeading, 90f)), against, 3);
        Assert.True(with > rated && against < rated, $"{with} / {rated} / {against}");

        // the wind freshens to 8 while she sails: she goes on at the new speed, and the client hears of it
        float before = OnServer(() => session.Mover!.Speed);
        OnServer(() => { Wind.Set(1000001, 8, 90f); session.OnWindChanged(World.Time); return 0; });
        Assert.True(await client.PumpUntilAsync(() => Scene(client, "WindLevel") == 8f, Wait), "no new scene state");
        float after = OnServer(() => session.Mover!.Speed);
        Assert.Equal(before * 8f / 6f, after, 2);
        OnServer(() => { session.StopAt(client.World.Self.X, client.World.Self.Z); return 0; });
    }

    [ClientInstallFact]
    public async Task Offshore_the_wind_is_fixed_and_only_the_heading_counts()
    {
        using GameClient client = await JoinAsync("itwindoff");
        await GoAsync(client, 1024003, ship: true);
        ClientSession session = Session(client);
        Assert.True(await client.PumpUntilAsync(() => Scene(client, "WindLevel") == Wind.Rules.OffshoreLevel, Wait), $"WindLevel {Scene(client, "WindLevel")}");
        float degrees = SeaWind.FixedDegrees(1024003);
        Assert.Equal(degrees * MathF.PI / 180f, Scene(client, "WindOrient"), 3);
        Assert.Equal((Wind.Rules.OffshoreLevel, degrees), Wind.At(1024003));
        // a heading straight down the wind: x1.23, not x1.23 x 7/6
        Assert.Equal(1.23f, Wind.SpeedFactor(1024003, (int)MathF.Round(degrees * 10f)), 3);
        // on land: a breeze, 3 on the 0-12 scale
        Assert.Equal(1f, OnServer(() => session.WindSpeed(1f, 0) / Wind.SpeedFactor(1024003, 0)), 3);
    }

    private static float Scene(GameClient client, string name)
        => client.World.SceneProperties.TryGetValue(name, out object? value) ? Convert.ToSingle(value, CultureInfo.InvariantCulture) : float.NaN;

    private async Task<GameClient> JoinAsync(string account)
    {
        var client = new GameClient(new GameClientOptions { Host = "127.0.0.1", ListPort = _fixture.Server!.ListPort, Account = account, Password = "secret" });
        await client.JoinAsync(account);
        Assert.True(await client.PumpUntilAsync(() => client.World.Self.MoveCount > 0 && client.World.Views.Count > 0, Wait), "not in the world");
        return client;
    }

    private ClientSession Session(GameClient client)
    {
        lock (World.Sync) return World.Sessions.First(s => s.Name == client.Options.Account);
    }

    private T OnServer<T>(Func<T> action)
    {
        lock (World.Sync) return action();
    }

    private static async Task GoAsync(GameClient client, int scene, bool ship = false)
    {
        client.Say((ship ? "/ship " : "/go ") + scene);
        Assert.True(await client.PumpUntilAsync(() => client.World.SceneId == scene && client.World.Self.MoveCount > 0, Wait), $"did not reach scene {scene}");
        await client.PumpUntilAsync(() => false, TimeSpan.FromMilliseconds(300));
    }
}
