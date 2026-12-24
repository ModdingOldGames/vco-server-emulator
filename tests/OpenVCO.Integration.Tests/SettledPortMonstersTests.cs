using VoyageCentury.Core.Data;
using VoyageCentury.Core.Hosting;
using VoyageCentury.Core.Population;
using Xunit;
using Xunit.Abstractions;

namespace OpenVCO.Integration.Tests;

/// <summary>
/// Ports and cities are settled (docs/city-life.md "Settled ground"): no hostile monster lives in a settled town, no event
/// creature in a city or dock, and in every port and city of the scene list (not a beach or a bandit camp) no monster's beat
/// (a hostile one's beat and aggro reach) comes within <see cref="ArrivalClear"/> m of an arrival point: the scene's spawn
/// point, where a login or a /go lands, and the arrival of every link into it. The passive harbour creatures (the crabs and
/// turtles of Istanbul, Beirut and Alexandria) stay, away from the arrival points. rc10: four Killer Bees and four Wild Boars
/// lived in the Madeira dock (0.70 names it "Madeira Suburb" like the suburb, and the ebook monster list took the dock);
/// the Killer Bee by the Athens Port arrival point was a bot's pet (BotPetTests: a bot keeps its pet in the whistle in town).
/// Istanbul Port keeps no monster at all (owner 2026-12-22: its crabs and turtles are gone; Beirut and Alexandria keep theirs).
/// </summary>
[Collection("server")]
public sealed class SettledPortMonstersTests
{
    /// <summary>Metres between an arrival point and the edge of a monster's beat (a hostile one's aggro reach).</summary>
    private const float ArrivalClear = 10f;

    private readonly ServerFixture _fixture;
    private readonly ITestOutputHelper _output;

    public SettledPortMonstersTests(ServerFixture fixture, ITestOutputHelper output)
    {
        _fixture = fixture;
        _output = output;
    }

    private EmbeddedServer Server => _fixture.Server!;

    private static bool PortOrCity(GeneratedContent.SceneSummary s)
        => s.Kind is "city" or "dock" && !s.Name.Contains("Beach", StringComparison.OrdinalIgnoreCase) && !s.Name.Contains("Camp", StringComparison.OrdinalIgnoreCase);

    [ClientInstallFact]
    public void No_hostile_monster_or_event_creature_lives_in_a_port_or_city()
    {
        GameData data = Server.Context.Data;
        Dictionary<int, GeneratedContent.SceneSummary> scenes = GeneratedContent.SceneSummaries(Server.Settings);
        var problems = new List<string>();
        int towns = 0;
        foreach (int scene in scenes.Keys.Concat(data.Monsters.Values.Select(m => m.Scene)).Distinct().OrderBy(s => s))
        {
            bool settled = TownLife.PlaceOf(Server.Context, scene, atSea: false) is "city" or "dock";
            bool town = settled || (scenes.TryGetValue(scene, out var summary) && PortOrCity(summary));
            if (!town) continue;
            towns++;
            foreach (MonsterDefinition m in data.Monsters.Values.Where(m => m.Scene == scene).OrderBy(m => m.Id))
            {
                if (m.SummonedBy.StartsWith("event:", StringComparison.Ordinal)) problems.Add($"{scene} event creature {m.Name} ({m.Id})");
                else if (settled && MonsterZones.Counts(m) && m.Aggressive) problems.Add($"{scene} hostile {m.Name} ({m.Id}) at ({m.X:F1}, {m.Z:F1})");
            }
        }
        _output.WriteLine($"{towns} ports and cities");
        foreach (string p in problems.Take(40)) _output.WriteLine(p);
        Assert.True(towns >= 60, $"only {towns} ports and cities");
        Assert.Empty(problems);
        // the Madeira suburb keeps its bees and boars; the Madeira dock has none
        Assert.Contains(data.Monsters.Values, m => m.Scene == 1036999 && m.Name == "Killer Bee");
        Assert.DoesNotContain(data.Monsters.Values, m => m.Scene == 1036002 && MonsterZones.Counts(m));
        // Istanbul Port: no crabs, turtles or anything else; Beirut Port keeps its harbour crabs
        Assert.DoesNotContain(data.Monsters.Values, m => m.Scene == 1026002 && !m.Guard);
        Assert.Contains(data.Monsters.Values, m => m.Scene == 1030002 && m.Name == "Crab");
    }

    [ClientInstallFact]
    public void No_monster_reaches_an_arrival_point_of_a_port_or_city()
    {
        GameData data = Server.Context.Data;
        CombatRuleSet rules = data.Rules.Combat;
        Dictionary<int, GeneratedContent.SceneSummary> scenes = GeneratedContent.SceneSummaries(Server.Settings);
        SceneLinkData links = SceneLinks.Load(Server.Settings);
        var files = new SceneFiles(Server.Settings.ResourcePath);
        var problems = new List<string>();
        int checkedScenes = 0, monsters = 0;
        foreach (var scene in data.Monsters.Values.Where(MonsterZones.Counts).GroupBy(m => m.Scene).OrderBy(g => g.Key))
        {
            if (!scenes.TryGetValue(scene.Key, out var summary) || !PortOrCity(summary)) continue;
            checkedScenes++;
            System.Numerics.Vector3 spawn = files.SpawnPoint(scene.Key);
            var arrivals = new List<(float X, float Z, string What)> { (spawn.X, spawn.Z, "spawn point") };
            foreach (SceneLink link in links.Links.Where(l => l.TargetScene == scene.Key && (l.TargetX != 0f || l.TargetZ != 0f)))
                arrivals.Add((link.TargetX, link.TargetZ, $"arrival from {link.Scene} '{link.Name}'"));
            foreach (MonsterDefinition m in scene)
            {
                monsters++;
                float beat = m.WanderRadius > 0f ? m.WanderRadius : m.WanderRadius < 0f ? 0f : rules.MonsterWanderRadius;
                float reach = beat + (m.Aggressive ? rules.AggroRadius : 0f) + ArrivalClear;
                foreach ((float x, float z, string what) in arrivals)
                {
                    float d = MathF.Sqrt((m.X - x) * (m.X - x) + (m.Z - z) * (m.Z - z));
                    if (d < reach) problems.Add($"{scene.Key} {summary.Name}: {m.Name} ({m.Id}{(m.Aggressive ? ", hostile" : "")}) {d:F1} m from the {what} (needs {reach:F0} m)");
                }
            }
        }
        _output.WriteLine($"{monsters} monsters in {checkedScenes} ports and cities");
        foreach (string p in problems.Take(40)) _output.WriteLine(p);
        Assert.Empty(problems);
    }
}
