using OpenVCO.Client;
using VoyageCentury.Core.Data;
using VoyageCentury.Core.Population;
using VoyageCentury.Core.Sessions;
using Xunit;
using Xunit.Abstractions;

namespace OpenVCO.Integration.Tests;

/// <summary>Settled ground (owner decision 2026-12-21, docs/city-life.md "Settled ground"): townsfolk and guard patrols only in settled
/// towns and there clear of every monster's beat and aggro reach; none on wild islands such as Lemnos Isle.</summary>
[Collection("server")]
public sealed class TownLifeSettledTests
{
    private const int LemnosIsle = 1507001, AthensPort = 1024002;
    private static readonly TimeSpan Wait = TimeSpan.FromSeconds(10);
    private readonly ServerFixture _fixture;
    private readonly ITestOutputHelper _output;

    public TownLifeSettledTests(ServerFixture fixture, ITestOutputHelper output)
    {
        _fixture = fixture;
        _output = output;
    }

    private ServerContext Context => _fixture.Server!.Context;

    private static float Distance(float ax, float az, float bx, float bz) => MathF.Sqrt((ax - bx) * (ax - bx) + (az - bz) * (az - bz));

    /// <summary>The clear distance round a monster, worked out here on its own: beat, aggro reach and the margin.</summary>
    private float Clear(MonsterDefinition m)
    {
        CombatRuleSet rules = Context.Data.Rules.Combat;
        float beat = m.WanderRadius > 0f ? m.WanderRadius : m.WanderRadius < 0f ? 0f : rules.MonsterWanderRadius;
        return beat + rules.AggroRadius + MonsterZones.Margin;
    }

    private List<MonsterDefinition> MonstersIn(int scene)
        => Context.Data.Monsters.Values.Where(m => m.Scene == scene && !m.Guard && m.SummonedBy.Length == 0 && m.Hp > 0).ToList();

    private IEnumerable<int> LandScenes()
        => GeneratedContent.SceneSummaries(_fixture.Server!.Settings).Keys
            .Concat(Context.Data.Monsters.Values.Select(m => m.Scene)).Concat(Context.Data.Npcs.Values.Select(n => n.Scene))
            .Where(s => s is >= 1_000_000 and < 2_000_000).Distinct().OrderBy(s => s);

    [ClientInstallFact]
    public void Townsfolk_only_in_settled_towns_and_never_on_wild_islands()
    {
        var summaries = GeneratedContent.SceneSummaries(_fixture.Server!.Settings);
        int towns = 0, wild = 0;
        foreach (int scene in LandScenes())
        {
            string place = TownLife.PlaceOf(Context, scene, atSea: false);
            List<MonsterDefinition> monsters = MonstersIn(scene);
            string kind = summaries.TryGetValue(scene, out var s) ? s.Kind + " " + s.Name : "?";
            if (place == "wild") wild++;
            if (place is "city" or "dock" or "wild")
                _output.WriteLine($"{scene} {kind}: {place}, {monsters.Count} monsters, {Context.Data.Npcs.Values.Count(n => n.Scene == scene && n.Hidden.Length == 0)} NPCs");
            if (place is not ("city" or "dock" or "tavern")) continue;
            towns++;
            // a town is a city or dock of the scene list, never an island, suburb or the wilds
            if (summaries.TryGetValue(scene, out var summary) && summary.Kind.Length > 0)
                Assert.True(summary.Kind is "city" or "dock" or "interior", $"{scene} ({summary.Kind} {summary.Name}) has townsfolk");
            // every monster of a town lies in a zone the townsfolk keep out of, wide enough for its beat and aggro reach
            IReadOnlyList<MonsterZones.Zone> zones = MonsterZones.Of(Context.Data, scene);
            foreach (MonsterDefinition m in monsters)
                Assert.Contains(zones, z => Distance(z.X, z.Z, m.X, m.Z) < 0.01f && z.Radius >= Clear(m) - 0.01f);
            // and a city or dock keeps enough NPCs clear of them
            if (place != "tavern") Assert.True(Context.Data.Npcs.Values.Count(n => n.Scene == scene && n.Hidden.Length == 0 && n.Event.Length == 0
                && monsters.All(m => Distance(m.X, m.Z, n.X, n.Z) >= Clear(m))) >= TownLife.SettledNpcs, $"{scene} is no settled town");
        }
        _output.WriteLine($"{towns} towns with townsfolk, {wild} city or dock scenes left to the wild");
        Assert.Equal("wild", TownLife.PlaceOf(Context, LemnosIsle, atSea: false));
        Assert.NotEmpty(MonstersIn(LemnosIsle));
        Assert.Equal("dock", TownLife.PlaceOf(Context, AthensPort, atSea: false));
    }

    [ClientInstallFact]
    public void Guard_patrols_keep_clear_of_every_monster_and_out_of_the_wild()
    {
        foreach (PatrolRoute route in Context.Data.PatrolReport.Routes)
        {
            Assert.True(TownLife.PlaceOf(Context, route.Scene, atSea: false) is "city" or "dock", $"a patrol in {route.Scene}, no settled town");
            List<MonsterDefinition> monsters = MonstersIn(route.Scene);
            for (float s = 0; s < route.Length; s += 0.5f)
            {
                (float x, float z) = route.Position(s);
                MonsterDefinition? near = monsters.FirstOrDefault(m => Distance(m.X, m.Z, x, z) < Clear(m));
                Assert.True(near == null, near == null ? "" : $"patrol {route.Id} in {route.Scene} passes ({x:0.0}, {z:0.0}) within {Clear(near):0} m of {near.Name} {near.Id}");
            }
        }
    }

    [ClientInstallFact]
    public async Task The_client_hears_where_the_townsfolk_must_not_go_and_that_lemnos_is_wild()
    {
        using var client = new GameClient(new GameClientOptions { Host = "127.0.0.1", ListPort = _fixture.Server!.ListPort, Account = "itsettled", Password = "secret" });
        var scripts = new List<string>();
        client.ScriptReceived += m => { lock (scripts) scripts.Add(m.Text ?? ""); };
        await client.JoinAsync("Itsettled");
        Assert.True(await client.PumpUntilAsync(() => client.World.Self.MoveCount > 0, Wait));
        foreach ((int scene, string place) in new[] { (AthensPort, "dock"), (LemnosIsle, "wild") })
        {
            client.Say("/go " + scene);
            Assert.True(await client.PumpUntilAsync(() => client.World.SceneId == scene && client.World.Self.MoveCount > 0, Wait), $"did not reach {scene}");
            lock (scripts) scripts.Clear();
            client.Command("TownLife Gossip");
            client.Command("TownLife Zones");
            Assert.True(await client.PumpUntilAsync(() => { lock (scripts) return scripts.Any(t => t.StartsWith("TownZones")) && scripts.Any(t => t.StartsWith("TownGossip")); }, Wait), "no reply");
            string gossip, zones;
            lock (scripts) { gossip = scripts.First(t => t.StartsWith("TownGossip")); zones = scripts.First(t => t.StartsWith("TownZones")); }
            Assert.Equal(place, gossip.Split(' ')[2]);
            string[] w = zones.Split(' ');
            Assert.Equal(scene.ToString(), w[1]);
            int count = int.Parse(w[2]);
            Assert.Equal(MonsterZones.Of(Context.Data, scene).Count, count);
            Assert.Equal(3 + 3 * count, w.Length);
            // every monster of the scene is inside one of the zones sent
            var sent = Enumerable.Range(0, count).Select(i => (X: float.Parse(w[3 + 3 * i], System.Globalization.CultureInfo.InvariantCulture),
                Z: float.Parse(w[4 + 3 * i], System.Globalization.CultureInfo.InvariantCulture), R: float.Parse(w[5 + 3 * i], System.Globalization.CultureInfo.InvariantCulture))).ToList();
            foreach (MonsterDefinition m in MonstersIn(scene))
                Assert.Contains(sent, z => Distance(z.X, z.Z, m.X, m.Z) < 0.02f && z.R >= Clear(m) - 0.02f);
        }
    }
}
