using System.Collections.Concurrent;
using OpenVCO.Bots.Knowledge;
using OpenVCO.Bots.Navigation;
using OpenVCO.Formats.Navigation;
using VoyageCentury.Core.Configuration;
using VoyageCentury.Core.Data;
using VoyageCentury.Core.Sessions;
using Xunit;
using Xunit.Abstractions;

namespace OpenVCO.Integration.Tests;

/// <summary>
/// Where the bounty boards hang and stand (data/game/bounty-boards.json, docs/design/bounty-boards.md "Places"). They are put up by
/// hand, one city at a time; this checks what a rule can check: both boards in every city, flat on a wall that is there over their
/// whole width, the sheets at eye level, a reader's place in front that the arrivals reach, clear of doors, people and guard loops.
/// </summary>
[Collection("server")]
public sealed class BountyBoardPlacementTests
{
    private const float FromPeople = 2f, FromDoors = 2.6f, FromLoops = 1.2f, Reader = 3.5f;
    private readonly ServerFixture _fixture;
    private readonly ITestOutputHelper _output;

    public BountyBoardPlacementTests(ServerFixture fixture, ITestOutputHelper output)
    {
        _fixture = fixture;
        _output = output;
    }

    private GameData Data => _fixture.Server!.Context.Data;
    private EmulatorSettings Settings => _fixture.Server!.Settings;

    internal static List<int> Cities(EmulatorSettings settings)
        => GeneratedContent.SceneSummaries(settings).Where(s => s.Value.Kind == "city" && s.Key % 1000 == 1).Select(s => s.Key).Order().ToList();

    private static float Distance(float ax, float az, float bx, float bz) => MathF.Sqrt((ax - bx) * (ax - bx) + (az - bz) * (az - bz));

    private static (float X, float Z) At(BountyBoardSpot b, float right, float ahead)
    {
        double a = b.Facing * Math.PI / 1800;
        float sin = (float)Math.Sin(a), cos = (float)Math.Cos(a);
        return (b.X + right * cos + ahead * sin, b.Z - right * sin + ahead * cos);
    }

    [Client070InstallFact]
    public void Both_boards_hang_or_stand_well_in_every_city()
    {
        var names = GeneratedContent.SceneSummaries(Settings);
        List<BountyBoardCity> boards = BountyBoards.Load(Settings);
        SceneLinkData links = SceneLinks.Load(Settings);
        var faults = new ConcurrentBag<string>();
        var lines = new ConcurrentDictionary<int, string>();
        Parallel.ForEach(Cities(Settings), new ParallelOptions { MaxDegreeOfParallelism = 6 }, scene =>
        {
            if (boards.FirstOrDefault(b => b.Scene == scene) is not { } city) { faults.Add($"{scene} {names[scene].Name}: no boards"); return; }
            SpawnGround ground = MonsterGround.Of(Settings, scene)!;
            var shape = new TownSeatPlacementTests.Geometry(Settings.ResourcePath!, scene);
            List<NpcDefinition> people = Data.Npcs.Values.Where(n => n.Scene == scene && n.Hidden.Length == 0 && n.Board.Length == 0).ToList();
            List<PatrolRoute> loops = Data.Monsters.Values.Where(m => m.Scene == scene && m.Patrol != null).Select(m => m.Patrol!).Distinct().ToList();
            foreach ((string board, BountyBoardSpot at) in new[] { (BountyBoards.Combat, city.Combat), (BountyBoards.Crafting, city.Crafting) })
            {
                void fault(string what) => faults.Add($"{scene} {city.City} {board} at {at.X},{at.Z}: {what}");
                // the reader: open ground in front of the board that the arrivals reach
                float read = -1;
                for (float ahead = 0.8f; ahead <= Reader && read < 0; ahead += 0.2f)
                    if (At(at, 0, ahead) is var (rx, rz) && ground.Grid.IsWalkable(rx, rz) && ground.Reachable(rx, rz) && shape.Walk(rx, rz, at.Y - (at.Wall ? 0.6f : 0)) != null) read = ahead;
                if (read < 0) { fault("nobody can stand before it"); continue; }
                (float px, float pz) = At(at, 0, read);
                float floor = shape.Walk(px, pz, at.Y - (at.Wall ? 0.6f : 0)) ?? float.NaN;
                if (at.Wall)
                {
                    if (!(at.Y - floor is >= 0.3f and <= 1f)) fault($"its lower edge is {at.Y - floor:F2} m above the reader's feet");
                    foreach (float right in new[] { -0.95f, -0.5f, 0f, 0.5f, 0.95f })
                        foreach (float up in new[] { 0.5f, 1.1f, 1.5f })
                        {
                            // from 60 cm before the board back to the wall (the board itself is 24 cm deep)
                            (float sx, float sz) = At(at, right, 0.6f);
                            float wall = shape.Sight(sx, at.Y + up, sz, at.Facing + 1800, 1.5f) - 0.6f;
                            if (wall is < -0.2f or > 0.3f) fault($"the wall is {wall:F2} m behind it at {right:F2} right, {up:F1} up");
                        }
                }
                else if (!(MathF.Abs(at.Y - floor) < 0.35f)) fault($"it stands {at.Y - floor:F2} m above the reader's feet");
                foreach (NpcDefinition n in people.Where(n => Distance(n.X, n.Z, at.X, at.Z) < FromPeople || Distance(n.X, n.Z, px, pz) < 1.2f)) fault($"{n.Name} stands before it");
                foreach (SceneLink d in links.InScene(scene).Where(d => Distance(d.X, d.Z, at.X, at.Z) < FromDoors)) fault($"door {d.Name}");
                foreach (PatrolRoute loop in loops)
                    for (float s = 0; s < loop.Length; s += 0.5f)
                        if (loop.Position(s) is var (lx, lz) && Distance(lx, lz, at.X, at.Z) < FromLoops) { fault("a guard loop"); break; }
                if (board == BountyBoards.Combat) lines[scene] = $"{city.City}: bounties by {at.Near}, reader {read:F1} m";
                else lines[scene] += $"; orders by {at.Near}, reader {read:F1} m";
            }
        });
        foreach (string line in lines.OrderBy(l => l.Key).Select(l => l.Value)) _output.WriteLine(line);
        Assert.True(faults.IsEmpty, string.Join("\n", faults.Order()));
    }

    [Client070InstallFact]
    public void Every_city_lists_both_boards_for_Find_NPC_and_a_way_leads_to_them()
    {
        WorldAtlas atlas = WorldAtlas.Load(Path.Combine(TestEnvironment.RepositoryRoot, "data", "game"), Path.GetFileName(TestEnvironment.GeneratedFolder));
        foreach (int scene in Cities(Settings))
        {
            foreach (string board in new[] { BountyBoards.Combat, BountyBoards.Crafting })
            {
                int id = BountyBoards.IdOf(scene, board);
                NpcDefinition npc = Data.Npcs[id];
                Assert.Equal((scene, board), (npc.Scene, npc.Board));
                Assert.Equal(npc.Model is >= 4990011 and <= 4990016, BountyBoards.Load(Settings).Single(b => b.Scene == scene) is var city && (board == BountyBoards.Combat ? city.Combat : city.Crafting).Wall);
                AtlasNpc known = Assert.Single(atlas.Npcs, n => n.Id == id);
                Assert.Equal((npc.Name, npc.X, npc.Z), (known.Name, known.X, known.Z));
                NpcListing listing = Assert.Single(NpcDirectory.Build(atlas, scene, atlas.Scenes[scene].SpawnX, atlas.Scenes[scene].SpawnZ), l => l.Npc.Id == id);
                Assert.Equal((NpcGroup.QuestGivers, board == BountyBoards.Combat ? "Bounties" : "Craft orders"), (listing.Group, listing.Service));
                Assert.True(listing.Reachable);
                NavGrid grid = SceneNavigation.ForLand(TestEnvironment.ClientPath!, scene)!;
                double a = npc.Facing * Math.PI / 1800;
                Assert.NotNull(grid.FindPath(atlas.Scenes[scene].SpawnX, atlas.Scenes[scene].SpawnZ, npc.X + 2 * (float)Math.Sin(a), npc.Z + 2 * (float)Math.Cos(a)));
            }
        }
    }
}
