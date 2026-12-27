using OpenVCO.Formats.Navigation;
using VoyageCentury.Core.Data;
using VoyageCentury.Core.Sessions;
using Xunit;
using Xunit.Abstractions;

namespace OpenVCO.Integration.Tests;

/// <summary>
/// The NPCs that give and take quests stand where a player can walk to them (QuestCompletability, docs/research/
/// bbo-wiki-crossref-quests.md section 8): on open ground of the scene's walk grid (or within 3 m of it: counters, steps)
/// and joined by a walkable path to the scene's spawn point. Slow (builds the walk grid of every quest scene): trait Slow.
/// </summary>
[Collection("server")]
public sealed class QuestNpcReachabilityTests
{
    private readonly ServerFixture _fixture;
    private readonly ITestOutputHelper _output;

    public QuestNpcReachabilityTests(ServerFixture fixture, ITestOutputHelper output)
    {
        _fixture = fixture;
        _output = output;
    }

    private void Say(string line)
    {
        try { _output.WriteLine(line); } catch (InvalidOperationException) { }
    }

    [ClientInstallFact]
    [Trait("Category", "Slow")]
    public void Quest_npcs_stand_on_walkable_ground_a_player_can_reach()
    {
        ServerContext context = _fixture.Server!.Context;
        QuestBook book = QuestBook.For(context.Settings);
        var npcIds = book.Quests.Where(q => !book.IsHidden(q.Id))
            .SelectMany(q => new[] { q.Giver, q.Kind is QuestKind.Talk or QuestKind.Deliver or QuestKind.Bring ? q.Target : 0 })
            .Where(id => id != 0).ToHashSet();
        var problems = new List<string>();
        int checkedNpcs = 0, noGrid = 0, onOpen = 0, pathed = 0;
        var sources = new Dictionary<string, int>();
        foreach (NpcDefinition npc in npcIds.Select(id => context.Data.Npcs.GetValueOrDefault(id)).OfType<NpcDefinition>().OrderBy(n => n.Scene))
        {
            if (context.Data.Scenes.IsSea(npc.Scene)) continue;
            // behind a door or a wall of stones that the story opens; both are talked to through it or after it (docs/design/company-quests-facts.md)
            if (npc.Id is 898021 or 898112) continue;
            NavGrid? grid = NavGridCache.Get(context.Settings.ResourcePath, npc.Scene);
            if (grid == null || grid.OpenCells == 0) { noGrid++; continue; }
            checkedNpcs++;
            sources[grid.Source.Split(':')[0]] = sources.GetValueOrDefault(grid.Source.Split(':')[0]) + 1;
            if (grid.IsWalkable(npc.X, npc.Z)) onOpen++;
            (float X, float Z)? stand = grid.IsWalkable(npc.X, npc.Z) ? (npc.X, npc.Z) : grid.NearestWalkable(npc.X, npc.Z, 3);
            if (stand == null) { problems.Add($"{npc.Id} {npc.Name} (scene {npc.Scene} {npc.X:F0},{npc.Z:F0}): no walkable ground within 3 m"); continue; }
            System.Numerics.Vector3 spawn = context.Data.Scenes.SpawnPoint(npc.Scene);
            (float X, float Z)? start = grid.IsWalkable(spawn.X, spawn.Z) ? (spawn.X, spawn.Z) : grid.NearestWalkable(spawn.X, spawn.Z, 16);
            if (start == null) continue; // the scene's spawn point is off the grid: nothing to measure from
            if (grid.FindPath(start.Value.X, start.Value.Z, stand.Value.X, stand.Value.Z, 400000, 3) == null)
                problems.Add($"{npc.Id} {npc.Name} (scene {npc.Scene} {npc.X:F0},{npc.Z:F0}): no walkable path from the scene's spawn point");
            else pathed++;
        }
        Say($"{checkedNpcs} quest NPCs checked on walk grids, {noGrid} in scenes without one, {problems.Count} unreachable; {onOpen} stand on open cells, {pathed} pathed from the spawn point; grids: {string.Join(", ", sources.Select(s => $"{s.Key} {s.Value}"))}");
        foreach (string p in problems) Say("  " + p);
        string path = Path.Combine(TestEnvironment.RepositoryRoot, "data", "game", "quest-hidden.csv");
        var known = File.Exists(path) ? File.ReadAllText(path) : "";
        var unlisted = problems.Where(p => !known.Contains("npc " + p.Split(' ')[0] + " ", StringComparison.Ordinal)).ToList();
        Assert.True(unlisted.Count == 0, $"{unlisted.Count} quest NPC(s) a player cannot walk to: " + string.Join("; ", unlisted.Take(20)));
    }
}
