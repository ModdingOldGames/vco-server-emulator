using System.Text.Json;
using OpenVCO.Client;
using OpenVCO.Formats.Navigation;
using VoyageCentury.Core.Data;
using VoyageCentury.Core.Configuration;
using VoyageCentury.Core.Sessions;
using Xunit;
using Xunit.Abstractions;

namespace OpenVCO.Integration.Tests;

/// <summary>More monsters as on BBO, but not for beginners, who have no companions yet (coordinator 2026-12-30): what a quest below level 20
/// asks for in Athens Suburb and Port, Sicily Inland and Crete Inland is won alone at least as often as before.</summary>
[Collection("server")]
public sealed class BeginnerGroundTests(ServerFixture fixture, ITestOutputHelper output)
{
    private const int AthensSuburb = 1024999, AthensPort = 1024002, SicilyInland = 1508001, CreteInland = 1505999;
    /// <summary>Aggro radius 10 and wander radius 7: who stands farther off never notices a captain at that place.</summary>
    private const float Comes = 17f;

    private GameData Data => fixture.Server!.Context.Data;
    private List<MonsterDefinition> Hostile(int scene) => Data.Monsters.InScene(scene).Where(m => m.Aggressive && m.SummonedBy.Length == 0).ToList();
    private static float Far(MonsterDefinition a, MonsterDefinition b) => QuestAudit.Far(a.X, a.Z, b.X, b.Z);

    [Client070InstallFact]
    public void One_poet_at_a_time_and_nobody_else_attacks_by_Athens()
    {
        List<MonsterDefinition> poets = Hostile(AthensSuburb);
        output.WriteLine($"attack by themselves: Athens Suburb {poets.Count} of {Data.Monsters.InScene(AthensSuburb).Count}, Athens Port {Hostile(AthensPort).Count} of {Data.Monsters.InScene(AthensPort).Count}; poets at {string.Join(", ", poets.Select(p => $"{p.X:0}/{p.Z:0}"))}");
        Assert.Equal(3, poets.Count);
        Assert.All(poets, p => Assert.Equal("Depressed Poet", p.Name));
        Assert.Empty(Hostile(AthensPort));
        // the captain fights beside a poet who may have strolled 7 m
        foreach (MonsterDefinition p in poets)
            Assert.All(poets.Where(o => o.Id != p.Id), o => Assert.True(Far(p, o) >= Comes + 9, $"poets {p.Id} and {o.Id} stand {Far(p, o):0.0} m apart"));
        // and none of them watches over an animal, a plant or another find that beginners come for
        foreach (MonsterDefinition m in Data.Monsters.InScene(AthensSuburb).Where(m => !m.Aggressive))
            Assert.All(poets, p => Assert.True(Far(p, m) > Comes, $"{m.Name} {m.Id} is {Far(p, m):0} m from a poet"));
        int hand = QuestBook.For(fixture.Server!.Context.Settings).Find(62409)!.Target;
        foreach (WildPlantSpot plant in GameplayData.For(fixture.Server.Context.Settings).WildPlants.Where(w => w.Scene == AthensSuburb))
            Assert.All(poets.Where(p => p.Id != hand), p => Assert.True(QuestAudit.Far(p.X, p.Z, plant.X, plant.Z) > Comes, $"a plant at {plant.X:0}/{plant.Z:0} is within reach of poet {p.Id}"));
    }

    /// <summary>The monsters of a scene as they stood before (OPENVCO_DENSITY_BEFORE names that monsters.json); empty without the file.</summary>
    private static List<(string Name, float X, float Z)> Before(int scene)
    {
        if (Environment.GetEnvironmentVariable("OPENVCO_DENSITY_BEFORE") is not { Length: > 0 } file) return [];
        using JsonDocument old = JsonDocument.Parse(File.ReadAllText(file));
        return old.RootElement.GetProperty("Spawns").EnumerateArray()
            .Where(m => m.GetProperty("Scene").GetInt32() == scene && !(m.TryGetProperty("SummonedBy", out JsonElement by) && by.ValueKind == JsonValueKind.Array && by.GetArrayLength() > 0))
            .Select(m => (m.GetProperty("Name").GetString()!, m.GetProperty("X").GetSingle(), m.GetProperty("Z").GetSingle())).ToList();
    }

    /// <summary>Captains of level 10 visit Samaris in Crete Inland: no more pirates by the shortest ways to him than before.</summary>
    [Client070InstallFact]
    public void The_ways_to_Samaris_have_no_more_pirates_than_before()
    {
        EmulatorSettings settings = fixture.Server!.Context.Settings;
        NavGrid grid = SceneNavigation.ForLand(settings.ResourcePath, CreteInland)!;
        NpcDefinition samaris = Data.Npcs.Values.First(n => n.Scene == CreteInland && n.Name == "Samaris");
        List<(string Name, float X, float Z)> now = Hostile(CreteInland).Select(m => (m.Name, m.X, m.Z)).ToList(), before = Before(CreteInland);
        HashSet<(string, float, float)> near = [], had = [];
        foreach ((float ex, float ez) in MonsterGround.Entries(settings, CreteInland))
        {
            List<(float X, float Z)>? path = grid.FindPath(ex, ez, samaris.X, samaris.Z);
            Assert.True(path != null, $"no way from {ex:0}/{ez:0}");
            (float X, float Z) at = (ex, ez);
            foreach ((float X, float Z) next in path!)
            {
                int steps = Math.Max(1, (int)(QuestAudit.Far(at.X, at.Z, next.X, next.Z) / 2));
                for (int i = 0; i <= steps; i++)
                {
                    float x = at.X + (next.X - at.X) * i / steps, z = at.Z + (next.Z - at.Z) * i / steps;
                    near.UnionWith(now.Where(m => QuestAudit.Far(x, z, m.X, m.Z) <= Comes));
                    had.UnionWith(before.Where(m => QuestAudit.Far(x, z, m.X, m.Z) <= Comes));
                }
                at = next;
            }
        }
        output.WriteLine($"by the ways to Samaris: {near.Count} now, {had.Count} before: {string.Join("; ", near.Select(m => $"{m.Item1} {m.Item2:0}/{m.Item3:0}"))}");
        if (before.Count > 0) Assert.True(near.Count <= had.Count, $"{near.Count} pirates by the ways, {had.Count} before");
    }

    /// <summary>Quests 226 and 227 (level 18) and 61201 (weapon skill 21) in Sicily Inland, 60402 (weapon skill 41, any level) in Crete Inland:
    /// the nearest ones of the kind from each entrance, as many as the quest asks for, in ordinary gear with everything beside them. OPENVCO_DENSITY_BEFORE names the monsters.json to compare with.</summary>
    [Client070InstallFact]
    public async Task What_early_quests_ask_for_in_Sicily_and_Crete_is_no_harder()
    {
        using var client = new GameClient(new GameClientOptions { Host = "127.0.0.1", ListPort = fixture.Server!.ListPort, Account = "beginner", Password = "secret", ClientVersion = OpenVCO.Protocol.ProtocolVersion.V070 });
        await client.JoinAsync("beginner");
        Assert.True(await client.PumpUntilAsync(() => client.World.Self.MoveCount > 0, TimeSpan.FromSeconds(10)));
        ServerContext context = fixture.Server.Context;
        var places = new[] { SicilyInland, CreteInland }.ToDictionary(s => s, s => (Kinds: Hostile(s).GroupBy(m => m.Name).ToDictionary(g => g.Key, g => g.First()),
            Stand: Hostile(s).Select(m => (m.Name, m.X, m.Z)).ToList(), Before: Before(s)));
        lock (context.World.Sync)
        {
            var audit = new QuestAudit(context, context.World.FindPlayer("beginner")!);
            string[] weapons = ["SKILL_SWORD", "SKILL_FALCHION", "SKILL_AXE", "SKILL_SHOT"];
            var harder = new List<string>();
            foreach ((int quest, int scene, string kind, int level, int count) in new[] { (226, SicilyInland, "Killer Bee", 18, 15), (227, SicilyInland, "Wild Boar", 18, 15),
                (61201, SicilyInland, "Killer Bee", 21, 15), (61201, SicilyInland, "Poison Stinger", 21, 15), (60402, CreteInland, "Pirate Saberer", 41, 5) })
                foreach ((float ex, float ez) in MonsterGround.Entries(context.Settings, scene))
                    foreach (float reach in new[] { 10f, Comes })
                    {
                        (Dictionary<string, MonsterDefinition> kinds, List<(string Name, float X, float Z)> stand, List<(string Name, float X, float Z)> before) = places[scene];
                        double Won(List<(string Name, float X, float Z)> all) => all.Where(m => m.Name == kind).OrderBy(m => QuestAudit.Far(m.X, m.Z, ex, ez)).Take(count).Average(m =>
                        {
                            List<MonsterDefinition> beside = all.Where(o => o != m && QuestAudit.Far(o.X, o.Z, m.X, m.Z) <= reach).Select(o => kinds[o.Name]).ToList();
                            return weapons.Average(w => audit.Wins(kinds[kind], w, level, level - 10, alone: false, fights: 20, beside: beside));
                        });
                        double today = Won(stand), was = before.Count > 0 ? Won(before) : -1;
                        output.WriteLine($"{quest} {kind}, level {level}, from {ex:0}/{ez:0}, all within {reach:0} m: won {today:0.0} %, before {was:0.0} %");
                        if (reach <= 10 && today < was - 2) harder.Add($"{quest} {kind} from {ex:0}/{ez:0}: {today:0.0} % after {was:0.0} %");
                    }
            Assert.True(harder.Count == 0, string.Join("; ", harder));
        }
    }
}
