using VoyageCentury.Core.Configuration;
using VoyageCentury.Core.Data;
using VoyageCentury.Core.Hosting;
using OpenVCO.Formats.Navigation;
using Xunit;
using Xunit.Abstractions;

namespace OpenVCO.Integration.Tests;

/// <summary>
/// Monster placement on land (docs/spawns.md): no monster off its scene's walk grid, in a town scene or on a town's clear
/// ground; the per-scene spawn report is regenerated from the loaded content with OPENVCO_WRITE_SPAWNS=1.
/// </summary>
[Collection("server")]
public sealed class SpawnPlacementTests
{
    private readonly ServerFixture _fixture;
    private readonly ITestOutputHelper _output;

    public SpawnPlacementTests(ServerFixture fixture, ITestOutputHelper output)
    {
        _fixture = fixture;
        _output = output;
    }

    private EmbeddedServer Server => _fixture.Server!;

    [ClientInstallFact]
    public void Land_monsters_stand_on_open_ground_outside_towns()
    {
        GameData data = Server.Context.Data;
        EmulatorSettings settings = Server.Settings;
        Dictionary<int, GeneratedContent.SceneSummary> scenes = GeneratedContent.SceneSummaries(settings);
        SceneLinkData links = SceneLinks.Load(settings);
        var problems = new List<string>();
        int checkedScenes = 0, monsters = 0;
        foreach (var scene in data.Monsters.Values.Where(m => !data.Scenes.IsSea(m.Scene)).GroupBy(m => m.Scene))
        {
            string kind = scenes.TryGetValue(scene.Key, out var summary) ? summary.Kind : "?";
            // no creature in a town; the town guards stand there on purpose (CityGuards town posts, docs/research/town-guards.md)
            // the Bay Raiders of Bella Fortuna's last quest have landed on Tortue's beach, below the town's guards; nothing else may
            int creatures = scene.Count(m => !(m.TownGuard && PvpRules.Default.Guarded(m.Scene, pirate: false)) && !(m.Scene == 1521001 && m.Name == "Bay Raider"));
            if (kind is "city" or "interior" && creatures > 0) problems.Add($"{scene.Key} is a {kind}: {creatures} monsters");
            NavGrid? grid = ContentFixes.LandGrid(settings, scene.Key);
            // our own rooms are no towns: their people and enemies stand where the story has them (a prisoner beside his warders), RoomTests
            if (OpenVCO.Formats.Scenes.RoomFile.IsRoom(scene.Key)) { monsters += scene.Count(); continue; }
            List<ContentFixes.TownSpot> town = ContentFixes.TownSpots(scene.Key, data.Npcs.Values, links, scenes);
            if (grid != null) checkedScenes++;
            foreach (MonsterDefinition m in scene)
            {
                monsters++;
                if (grid != null && !grid.IsWalkable(m.X, m.Z)) problems.Add($"{scene.Key} {m.Name} ({m.Id}) off the walk grid at ({m.X:F1}, {m.Z:F1})");
                // treasure guardians only rise around their dig spot when it is dug, wherever it lies (ContentFixes.KeepPacksOut)
                // the city guards stand at the town's gate on purpose (CityGuards)
                if (!m.Guard && !m.SummonedBy.StartsWith("treasure:", StringComparison.Ordinal) && ContentFixes.InTown(town, m.X, m.Z) is { } spot) problems.Add($"{scene.Key} {m.Name} ({m.Id}) at ({m.X:F1}, {m.Z:F1}) in town: {spot.What}");
            }
        }
        _output.WriteLine($"{monsters} land monsters in {checkedScenes} scenes with a walk grid; {data.PlacementFixes.Count} load-time repairs");
        foreach (string problem in problems.Take(40)) _output.WriteLine(problem);
        Assert.Empty(problems);
    }

    [ClientInstallFact]
    public void Spawn_report_lists_every_land_scene_with_monsters()
    {
        GameData data = Server.Context.Data;
        string report = SpawnReport.Build(data, Server.Settings);
        foreach (int scene in data.Monsters.Values.Where(m => !data.Scenes.IsSea(m.Scene)).Select(m => m.Scene).Distinct())
            Assert.Contains($"| {scene} |", report);
        string path = Path.Combine(TestEnvironment.RepositoryRoot, "docs", SpawnReport.FileName(Server.Settings));
        if (Environment.GetEnvironmentVariable("OPENVCO_WRITE_SPAWNS") == "1")
        {
            File.WriteAllText(path, report);
            _output.WriteLine("written " + path);
        }
        else _output.WriteLine($"report not written ({path}); set OPENVCO_WRITE_SPAWNS=1 to regenerate it");
    }
}
