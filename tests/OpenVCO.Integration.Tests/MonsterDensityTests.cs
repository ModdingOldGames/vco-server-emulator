using System.Text.Json;
using OpenVCO.Formats.Navigation;
using VoyageCentury.Core.Data;
using Xunit;

namespace OpenVCO.Integration.Tests;

/// <summary>
/// The fuller dungeons and suburbs (owner's decision 2026-12-26; data/game/monster-density.json, ContentGen's
/// Generator.MonsterDensity070): the planned numbers stand there, on empty ground, away from gates and people; elites and bosses
/// stay as they were; and the table that gives the server the monsters of one scene stays right while some come and go.
/// </summary>
[Collection("server")]
public sealed class MonsterDensityTests
{
    private const string Mark = "for a further group on empty ground";
    private readonly ServerFixture _fixture;

    public MonsterDensityTests(ServerFixture fixture) => _fixture = fixture;

    private sealed record Spawn(int Id, int Scene, string Name, float X, float Z, string Source);

    private static string GameFile(params string[] path) => Path.Combine([TestEnvironment.RepositoryRoot, "data", "game", .. path]);

    private static List<Spawn> Generated()
    {
        using JsonDocument document = JsonDocument.Parse(File.ReadAllText(GameFile("generated", "monsters.json")));
        return document.RootElement.GetProperty("Spawns").Deserialize<List<Spawn>>()!;
    }

    private static List<JsonElement> Plans()
    {
        using JsonDocument document = JsonDocument.Parse(File.ReadAllText(GameFile("monster-density.json")));
        return document.RootElement.Clone().GetProperty("Scenes").EnumerateArray().ToList();
    }

    [Client070InstallFact]
    public void Every_planned_scene_has_its_numbers()
    {
        GameData data = _fixture.Server!.Context.Data;
        var wrong = new List<string>();
        foreach (JsonElement plan in Plans())
        {
            int scene = plan.GetProperty("Scene").GetInt32();
            foreach (JsonProperty kind in plan.GetProperty("Kinds").EnumerateObject())
            {
                int stand = data.Monsters.InScene(scene).Count(m => m.Name == kind.Name && m.SummonedBy.Length == 0 && m.Bounty == null && m.Boss.Length == 0);
                if (stand != kind.Value.GetInt32()) wrong.Add($"{scene} {plan.GetProperty("Name").GetString()}: {stand} {kind.Name}, planned {kind.Value}");
            }
        }
        Assert.True(wrong.Count == 0, string.Join('\n', wrong));
    }

    [Client070InstallFact]
    public void Further_groups_keep_clear_of_gates_and_people()
    {
        GameData data = _fixture.Server!.Context.Data;
        Dictionary<int, JsonElement> plans = Plans().ToDictionary(p => p.GetProperty("Scene").GetInt32());
        HashSet<int> added = Generated().Where(s => s.Source.Contains(Mark, StringComparison.Ordinal)).Select(s => s.Id).ToHashSet();
        Assert.NotEmpty(added);
        SceneLinkData links = SceneLinks.Load(_fixture.Server.Context.Settings);
        var near = new List<string>();
        foreach (MonsterDefinition monster in data.Monsters.Values.Where(m => added.Contains(m.Id)))
        {
            JsonElement plan = plans[monster.Scene];
            // the middle of a group keeps the distance, its members stand up to the group's radius from it
            float radius = (plan.TryGetProperty("Radius", out JsonElement r) ? r.GetSingle() : 6f) + 1f;
            float gates = plan.GetProperty("Gates").GetSingle() - radius, people = plan.GetProperty("People").GetSingle() - radius;
            foreach (NpcDefinition npc in data.Npcs.Values.Where(n => n.Scene == monster.Scene && Distance(n.X, n.Z, monster) < people))
                near.Add($"{monster.Scene} {monster.Name} {monster.Id}: {Distance(npc.X, npc.Z, monster):0} m from {npc.Name}");
            foreach (SceneLink link in links.Links)
                if (link.Scene == monster.Scene && Distance(link.X, link.Z, monster) < gates || link.TargetScene == monster.Scene && Distance(link.TargetX, link.TargetZ, monster) < gates)
                    near.Add($"{monster.Scene} {monster.Name} {monster.Id}: near gate {link.Id}");
        }
        Assert.True(near.Count == 0, string.Join('\n', near.Take(40)));
    }

    [Client070InstallFact]
    public void Elites_and_bosses_are_not_multiplied()
        => Assert.All(Generated().Where(s => s.Source.Contains(Mark, StringComparison.Ordinal)),
            s => Assert.False(_fixture.Server!.Context.Data.Monsters[s.Id].Boss.Length > 0 || _fixture.Server.Context.Data.Monsters[s.Id].RespawnSeconds >= 300, $"{s.Id} {s.Name}"));

    [Client070InstallFact]
    public void Fury_wolves_live_in_jejudo_in_pairs()
    {
        GameData data = _fixture.Server!.Context.Data;
        List<MonsterDefinition> wolves = data.Monsters.InScene(1059999).Where(m => m.Name.StartsWith("Fury ", StringComparison.Ordinal)).ToList();
        Assert.Equal(["Fury Grey Wolf 8", "Fury Silver Wolf 8", "Fury White Wolf 8"], wolves.GroupBy(w => w.Name).Select(g => $"{g.Key} {g.Count()}").Order(StringComparer.Ordinal));
        Assert.All(wolves, w =>
        {
            Assert.Equal((97, 5000, 3300028), (w.Level, w.Hp, w.Model));
            Assert.InRange(w.KillExp, 24000, 24400);
            Assert.Contains(wolves, o => o != w && o.Name == w.Name && Distance(o.X, o.Z, w) < 9f);
            Assert.True(Distance(-147.98f, 477.14f, w) > 60f, $"{w.Id} stands at the gate");
        });
    }

    [Fact]
    public void The_monster_table_knows_the_monsters_of_each_scene()
    {
        var table = new MonsterTable(new Dictionary<int, MonsterDefinition>
        {
            [1] = new() { Id = 1, Scene = 10 }, [2] = new() { Id = 2, Scene = 20 }, [3] = new() { Id = 3, Scene = 10 },
        });
        Assert.Equal([1, 3], table.InScene(10).Select(m => m.Id));
        Assert.Empty(table.InScene(30));
        // a loop over a scene may add and remove monsters
        foreach (MonsterDefinition monster in table.InScene(10))
        {
            table.Remove(monster.Id);
            table[monster.Id + 100] = new MonsterDefinition { Id = monster.Id + 100, Scene = 30 };
        }
        Assert.Empty(table.InScene(10));
        Assert.Equal([101, 103], table.InScene(30).Select(m => m.Id));
        // the same id in another scene leaves the old one
        table[2] = new MonsterDefinition { Id = 2, Scene = 30 };
        Assert.Empty(table.InScene(20));
        Assert.Equal([101, 103, 2], table.InScene(30).Select(m => m.Id));
        Assert.Equal(3, table.Count);
        Assert.False(table.Remove(1));
    }

    private static float Distance(float x, float z, MonsterDefinition m) => MathF.Sqrt((m.X - x) * (m.X - x) + (m.Z - z) * (m.Z - z));
}
