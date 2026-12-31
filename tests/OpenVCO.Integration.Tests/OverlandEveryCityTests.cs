using OpenVCO.Formats.Scenes;
using VoyageCentury.Core.Configuration;
using VoyageCentury.Core.Data;
using VoyageCentury.Core.Hosting;
using VoyageCentury.Core.Sessions;
using Xunit;

namespace OpenVCO.Integration.Tests;

/// <summary>The expedition of every city can be walked to its end: there is always a way on, and no talk comes to a dead end.</summary>
public sealed class OverlandEveryCityTests
{
    private static OverlandBook Shipped() => OverlandBook.For(EmulatorSettings.Load(TestEnvironment.RepositoryRoot, Path.Combine(TestEnvironment.RepositoryRoot, "config", "emulator.json")));

    /// <summary>Whatever is asked, tried and failed, in whatever order: the stop can still be settled, without silver and without an article.</summary>
    [Fact]
    public void No_talk_of_any_stop_comes_to_a_dead_end()
    {
        Dictionary<int, RoomFile> maps = Directory.GetFiles(Path.Combine(TestEnvironment.RepositoryRoot, "data", "game", "rooms", "trails"), "*.room").Select(f => RoomFile.Parse(File.ReadAllLines(f))).ToDictionary(r => r.Room);
        List<OverlandStop> stops = Shipped().Trips.SelectMany(t => t.Stops).DistinctBy(s => s.Key).ToList();
        Assert.True(stops.Count > 700, $"only {stops.Count} stops");
        Assert.Empty(stops.SelectMany(s => OverlandReach.Stuck(s, maps[s.Map]).Select(b => s.Key + ": " + b)));
    }

    private static RoomFile Map(string name) => RoomFile.Parse(File.ReadAllLines(Path.Combine(TestEnvironment.RepositoryRoot, "data", "game", "rooms", "trails", name + ".room")));

    /// <summary>Between the round logs of the raft one square in the middle was open: a captain walked into them up to the chest.</summary>
    [Fact]
    public void Nobody_walks_into_the_raft_of_Salinas()
    {
        RoomFile room = Map("salinas-raft");
        var whole = room.Grid(s => s == "raft" ? "whole" : room.Start(s));
        for (float x = -0.75f; x <= 2; x += 0.25f)
            for (float z = 5.75f; z <= 9.5f; z += 0.25f)
                Assert.False(whole.IsWalkable(x, z), $"one stands in the logs at {x} {z}");
        // the ford stays open beside it, and through the drifting logs
        var logs = room.Grid(s => s == "raft" ? "logs" : room.Start(s));
        Assert.True(whole.IsWalkable(4, 5) && logs.IsWalkable(4, 5));
    }

    /// <summary>The tide moved him to the nearest spot one can wade to, up to the knees in water, and there he stayed.</summary>
    [Theory]
    [InlineData(-7, 17)]
    [InlineData(-7, 24)]
    [InlineData(4, 20)]
    public void The_tide_of_Bombay_leaves_nobody_in_the_water(float x, float z)
    {
        RoomFile room = Map("bombay-mud");
        var ways = room.Grid(s => s == "tide" ? "in" : room.Start(s));
        Assert.True(room.Grid().IsWalkable(x, z) && !ways.IsWalkable(x, z), "the tide does not come here");
        bool[] home = OverlandReach.Home(ways, room.Place("entrance")!);
        (float X, float Z) dry = Enumerable.Range(0, home.Length).Where(i => home[i]).Select(i => ways.Center(i % ways.Width, i / ways.Width)).MinBy(c => (c.X - x) * (c.X - x) + (c.Z - z) * (c.Z - z));
        // Codex stood knee-deep at -7.3 15.8, with 0.6 m of water
        float water = room.HeightAt(-7.3f, 15.8f)!.Value + 0.6f;
        Assert.True(room.HeightAt(dry.X, dry.Z) >= water - 0.35f, $"left at {dry.X} {dry.Z} in {water - room.HeightAt(dry.X, dry.Z):0.00} m of water");
    }

    /// <summary>He was stopped in the middle of a ford, a wet meadow, a pond and a ditch, all of them shallow and none with an edge one could see.</summary>
    [Theory]
    [InlineData("reykjavik-river", "water", "high", -0.3, 11.8, -0.3, 16)]
    [InlineData("reykjavik-river", "water", "low", -0.3, 11.8, -0.3, 16)]
    [InlineData("bombay-rain", "water", "runs", 9.8, -17.8, 9.8, -22)]
    [InlineData("san-diego-they-left-no-tracks", "lamp", "out", 1.8, 13.3, 1.8, 17)]
    [InlineData("sri-lanka-serpent", "sluice", "open", -10.8, -9.8, -14, -9.8)]
    public void One_wades_straight_through_shallow_water(string map, string state, string value, float x, float z, float toX, float toZ)
    {
        RoomFile room = Map(map);
        var ways = room.Grid(s => s == state ? value : room.Start(s));
        for (float t = 0; t <= 1; t += 0.05f) Assert.True(ways.IsWalkable(x + (toX - x) * t, z + (toZ - z) * t), $"stopped at {x + (toX - x) * t:0.0} {z + (toZ - z) * t:0.0}");
    }

    /// <summary>At every fork of every length one way at least asks for nothing, each road ends at a last stop, and every stop of a city comes up.</summary>
    [Fact]
    public void Every_city_has_a_way_on_at_every_fork_of_every_length()
    {
        var bad = new List<string>();
        List<OverlandTrip> trips = Shipped().Trips.Where(t => !t.IsFixed).ToList();
        Assert.Equal(50, trips.Count);
        foreach (OverlandTrip trip in trips)
        {
            HashSet<string> never = trip.Stops.Where(s => s.Kind != "camp").Select(s => s.Key).ToHashSet();
            foreach (int length in new[] { 5, 10, 15 })
                for (int seed = 1; seed <= 100; seed++)
                {
                    var choice = new Random(seed);
                    List<string> met = [];
                    for (int stop = 1; stop <= length; stop++)
                    {
                        List<OverlandStop> ways = OverlandDraw.Ways(trip, length, stop, seed, met, [], s => s.After.Length == 0);
                        never.ExceptWith(ways.Select(w => w.Key));
                        if (ways.All(w => w.Need != null)) { bad.Add($"{trip.Key}, {length} stops, seed {seed}: no free way to stop {stop}"); break; }
                        OverlandStop way = ways[choice.Next(ways.Count)];
                        if (way.Kind is not ("camp" or "last")) met.Add(way.Key);
                        if (stop == length && way.Kind != "last") bad.Add($"{trip.Key}, {length} stops, seed {seed}: ends at {way.Key}");
                    }
                }
            bad.AddRange(never.Select(s => $"{trip.Key}: {s} is never offered"));
        }
        Assert.Empty(bad);
    }
}

public sealed partial class OverlandTests
{
    /// <summary>Jens in Accra, asked where the wine is, had only a goodbye left for good. After a fight the question of the page nobody speaks was lost with the page.</summary>
    [ClientInstallFact]
    public async Task Whoever_was_asked_something_beside_the_point_can_be_asked_again()
    {
        await using EmbeddedServer server = await StartAsync(TestFolders.New("overland"), shipped: true);
        using Player p = await JoinAsync(server, "overlandagain");
        p.Client.Say("/overland start accra 5 accra-one-door");
        await Arrived(p);
        int jens = PersonOf(p, "jens");
        Assert.True(await p.Client.PumpUntilAsync(() => p.Client.World.Entities.ContainsKey(jens), Wait), "no Jens");
        await Choose(p, jens, await Talk(p, jens), "Where's the wine now?", () => p.Run!.Pages.GetValueOrDefault("jens") == "wine");
        Assert.Contains((await Talk(p, jens)).Entries, e => e.Text.StartsWith("The lady says no.", StringComparison.Ordinal));
        p.On(() => p.Session.OverlandEnds("early", travel: true));

        p.Client.Say("/overland start tripoli 5 tripoli-shot");
        await Arrived(p);
        p.On(() =>
        {
            p.Directory.SetState(p.Live, "fight", "won");
            typeof(ClientSession).GetMethod("OverlandPageOf", Any)!.Invoke(p.Session, [p.Live, "won"]);
            p.Session.CloseMenu();
        });
        int pack = PersonOf(p, "pack");
        Assert.True(await p.Client.PumpUntilAsync(() => p.Client.World.Entities.ContainsKey(pack), Wait), "no Packmaster");
        await Choose(p, pack, await Talk(p, pack), "Fetch the ball", () => p.Run!.Settled);
        Assert.Contains((await Talk(p, pack)).Entries, e => e.Text.StartsWith("I want to go home.", StringComparison.Ordinal));
    }
}
