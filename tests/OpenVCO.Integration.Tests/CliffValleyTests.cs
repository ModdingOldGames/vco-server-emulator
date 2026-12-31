using OpenVCO.Client;
using OpenVCO.Formats.Navigation;
using VoyageCentury.Core.Data;
using VoyageCentury.Core.Configuration;
using VoyageCentury.Core.Sessions;
using Xunit;
using Xunit.Abstractions;

namespace OpenVCO.Integration.Tests;

/// <summary>
/// The Cliff valley (Hurricane Island, floor 3) for a lone captain of a high level (owner decision 2026-12-30): seven kinds went from the
/// hit points of later videos to the estimate their neighbours have. The Barbarian Champion keeps the 240,000 of a guide of 2009.
/// </summary>
[Collection("server")]
public sealed class CliffValleyTests(ServerFixture fixture, ITestOutputHelper output)
{
    private const int Valley = 1601022;
    private const string Champion = "Barbarian Champion";
    private static readonly string[] Lowered =
        ["Cliff valley male lion", "Cliff valley female lion", "Grey-winged vulture", "Deinonychus", "Stegosaur", "Barbarian beast trainer", "Barbarian Witch"];

    private GameData Data => fixture.Server!.Context.Data;

    private List<MonsterDefinition> Floor => Data.Monsters.InScene(Valley).Where(m => m.Bounty == null && m.KillExp > 0).OrderBy(m => m.Id).ToList();

    [Client070InstallFact]
    public void Seven_kinds_have_the_hit_points_of_their_neighbours()
    {
        int neighbour = Floor.First(m => m.Name == "Giant vulture").Hp;
        foreach (string kind in Lowered)
        {
            MonsterDefinition m = Floor.First(f => f.Name == kind);
            output.WriteLine($"{kind} L{m.Level}: {m.Hp} HP");
            Assert.InRange(m.Hp / (double)neighbour, 0.95, 1.05);
        }
        Assert.All(Floor.Where(m => m.Name == Champion), m => Assert.Equal(120000, m.Hp));
    }

    [Client070InstallFact]
    public async Task A_lone_captain_beats_every_ordinary_monster_but_the_Champion()
    {
        using var client = new GameClient(new GameClientOptions { Host = "127.0.0.1", ListPort = fixture.Server!.ListPort, Account = "cliffalone", Password = "secret", ClientVersion = OpenVCO.Protocol.ProtocolVersion.V070 });
        await client.JoinAsync("cliffalone");
        Assert.True(await client.PumpUntilAsync(() => client.World.Self.MoveCount > 0, TimeSpan.FromSeconds(10)));
        var lost = new List<string>();
        lock (fixture.Server.Context.World.Sync)
        {
            ClientSession s = fixture.Server.Context.World.Sessions.Last(x => x.InWorld && x.Name.Equals("cliffalone", StringComparison.OrdinalIgnoreCase));
            var kinds = Floor.Where(m => m.Boss.Length == 0 && m.SummonedBy.Length == 0).GroupBy(m => m.Name).Select(g => g.First()).ToList();
            foreach (int level in new[] { 102, 112, 120 })
            {
                bool top = level == 120;
                InstanceBalanceTests.EquipFighter(s, top ? 3 : 0, top ? "SKILL_FALCHION" : "SKILL_SWORD", level, level - 5);
                SimFighter captain = Research070Helpers.Fighter(fixture.Server.Context, s, "melee");
                foreach (MonsterDefinition foe in kinds)
                    foreach (int men in foe.Name == Champion ? new[] { 1, 2, 3 } : new[] { 1 })
                    {
                        const int fights = 24;
                        int won = 0, seconds = 0;
                        double potions = 0;
                        for (int seed = 1; seed <= fights; seed++)
                        {
                            SimResult r = new BossFightSim(Data.Rules.Combat, Data.Rules.Character, seed).Run(foe, null, [],
                                Enumerable.Range(0, men).Select(i => captain.Fresh("fighter" + i)).ToList(), 1800);
                            if (r.Cleared && r.Deaths == 0) won++;
                            seconds += r.Seconds;
                            potions += r.PotionsUsed;
                        }
                        output.WriteLine($"captain {level}, {men} against {foe.Name} ({foe.Hp} HP, L{foe.Level}): {won} of {fights}, {seconds / fights} s, {potions / fights:0.0} potions");
                        if (men == 1 && foe.Name != Champion && !MonsterFollowTests.ForTeams.ContainsKey(foe.Id) && won < fights) lost.Add($"{foe.Name} at {level}: {won} of {fights}");
                    }
            }
        }
        Assert.True(lost.Count == 0, string.Join("; ", lost));
    }

    /// <summary>The other side of the exception for the four strong ones: captains of level 120 who come with companions beat each of them, none
    /// of them falling. Two and three are printed, a full party of five must win (coordinator 2026-12-30).</summary>
    [Client070InstallFact]
    public async Task A_party_of_level_120_beats_each_of_the_four_strong_ones()
    {
        using var client = new GameClient(new GameClientOptions { Host = "127.0.0.1", ListPort = fixture.Server!.ListPort, Account = "cliffparty", Password = "secret", ClientVersion = OpenVCO.Protocol.ProtocolVersion.V070 });
        await client.JoinAsync("cliffparty");
        Assert.True(await client.PumpUntilAsync(() => client.World.Self.MoveCount > 0, TimeSpan.FromSeconds(10)));
        var lost = new List<string>();
        lock (fixture.Server.Context.World.Sync)
        {
            ClientSession s = fixture.Server.Context.World.Sessions.Last(x => x.InWorld && x.Name.Equals("cliffparty", StringComparison.OrdinalIgnoreCase));
            InstanceBalanceTests.EquipFighter(s, 3, "SKILL_FALCHION", 120, 115);
            SimFighter captain = Research070Helpers.Fighter(fixture.Server.Context, s, "melee");
            foreach (int id in MonsterFollowTests.ForTeams.Keys)
                foreach (int men in new[] { 2, 3, 5 })
                {
                    const int fights = 24;
                    MonsterDefinition foe = Data.Monsters[id];
                    List<SimResult> results = Enumerable.Range(1, fights).Select(seed => new BossFightSim(Data.Rules.Combat, Data.Rules.Character, seed).Run(foe, null, [],
                        Enumerable.Range(0, men).Select(i => captain.Fresh("fighter" + i)).ToList(), 1800)).ToList();
                    int won = results.Count(r => r.Cleared && r.Deaths == 0);
                    output.WriteLine($"{men} of level 120 against {foe.Name} ({foe.Hp} HP, L{foe.Level}): {won} of {fights}, {results.Average(r => r.Seconds):0} s, {results.Average(r => r.Deaths):0.0} deaths");
                    if (men == 5 && won < fights) lost.Add($"{foe.Name}: {won} of {fights}");
                }
        }
        Assert.True(lost.Count == 0, string.Join("; ", lost));
    }

    /// <summary>Whether one gets from every way in to the floor's boss without coming near a Champion; and, printed, whether a lone captain gets to
    /// the boss, the Guardian and the other ways out without coming near a Champion or one of the four strong ones.</summary>
    [Client070InstallFact]
    public void The_Champions_can_be_walked_round()
    {
        EmulatorSettings settings = fixture.Server!.Context.Settings;
        NavGrid grid = SceneNavigation.ForLand(settings.ResourcePath, Valley)!;
        var zones = Floor.Where(m => m.Name == Champion && m.SummonedBy.Length == 0).Select(m => (m.X, m.Z, Radius: MonsterZones.RadiusOf(m, Data.Rules.Combat))).ToList();
        NavGrid without = grid.Without((x, z) => zones.Any(c => (x - c.X) * (x - c.X) + (z - c.Z) * (z - c.Z) < c.Radius * c.Radius));
        // the path leaves its start out: a straight way is one point long
        double Length(List<(float X, float Z)>? path, float sx, float sz) => path == null ? -1 : path.Prepend((X: sx, Z: sz)).Zip(path, (a, b) => Math.Sqrt((a.X - b.X) * (a.X - b.X) + (a.Z - b.Z) * (a.Z - b.Z))).Sum();
        foreach (var (x, z, radius) in zones) output.WriteLine($"Champion at ({x:0}, {z:0}), kept {radius:0} m away");
        var blocked = new List<string>();
        var strong = zones.Concat(MonsterFollowTests.ForTeams.Keys.Select(id => Data.Monsters[id]).Select(m => (m.X, m.Z, Radius: MonsterZones.RadiusOf(m, Data.Rules.Combat)))).ToList();
        NavGrid withoutStrong = grid.Without((x, z) => strong.Any(c => (x - c.X) * (x - c.X) + (z - c.Z) * (z - c.Z) < c.Radius * c.Radius));
        List<(float X, float Z)> entries = MonsterGround.Entries(settings, Valley);
        List<(string Name, float X, float Z)> aims = Floor.Where(m => m.SummonedBy.Length == 0 && (m.Boss.Length > 0 || m.Name == "Cliff Valley Guardian")).Select(m => (m.Name, m.X, m.Z))
            .Concat(entries.Select(e => ("the way out", e.X, e.Z))).ToList();
        foreach (var (x, z, radius) in strong.Skip(zones.Count)) output.WriteLine($"strong one at ({x:0}, {z:0}), kept {radius:0} m away");
        foreach ((float ex, float ez) in entries)
            foreach ((string name, float ax, float az) in aims.Where(a => (a.X, a.Z) != (ex, ez)))
                output.WriteLine($"from ({ex:0}, {ez:0}) to {name} ({ax:0}, {az:0}): {Length(grid.FindPath(ex, ez, ax, az), ex, ez):0} m, round the Champions and the four {Length(withoutStrong.FindPath(ex, ez, ax, az), ex, ez):0} m (-1 = no way)");
        foreach ((float ex, float ez) in entries)
            foreach (MonsterDefinition goal in Floor.Where(m => m.SummonedBy.Length == 0 && (m.Boss.Length > 0 || m.Name is "Cliff Valley Guardian" || m.Name.EndsWith(" king", StringComparison.Ordinal))))
            {
                double free = Length(grid.FindPath(ex, ez, goal.X, goal.Z), ex, ez), round = Length(without.FindPath(ex, ez, goal.X, goal.Z), ex, ez);
                output.WriteLine($"from ({ex:0}, {ez:0}) to {goal.Name}: {free:0} m, round the Champions {round:0} m");
                if (goal.Boss.Length > 0 && free > 0 && round < 0) blocked.Add($"({ex:0}, {ez:0})");
            }
        Assert.True(blocked.Count == 0, "no way to the boss round the Champions from " + string.Join(", ", blocked));
    }

    /// <summary>Every monster that stands on the floor can be reached on foot from every way in: a way that ends beside it, and
    /// its spot is on the ground connected with the entries.</summary>
    [Client070InstallFact]
    public void Every_monster_of_the_floor_can_be_reached_on_foot()
    {
        EmulatorSettings settings = fixture.Server!.Context.Settings;
        NavGrid grid = SceneNavigation.ForLand(settings.ResourcePath, Valley)!;
        SpawnGround ground = MonsterGround.Of(settings, Valley)!;
        var lost = new List<string>();
        foreach ((float ex, float ez) in MonsterGround.Entries(settings, Valley))
            foreach (MonsterDefinition m in Floor.Where(m => m.SummonedBy.Length == 0))
            {
                List<(float X, float Z)>? path = grid.FindPath(ex, ez, m.X, m.Z);
                double Far(float ax, float az, float bx, float bz) => Math.Sqrt((ax - bx) * (ax - bx) + (az - bz) * (az - bz));
                double length = 0, straight = Far(ex, ez, m.X, m.Z), left = path is { Count: > 0 } ? Far(path[^1].X, path[^1].Z, m.X, m.Z) : double.NaN;
                (float X, float Z) at = (ex, ez);
                foreach ((float x, float z) in path ?? []) { length += Far(at.X, at.Z, x, z); at = (x, z); }
                bool connected = ground.Reachable(m.X, m.Z);
                if (MonsterFollowTests.ForTeams.ContainsKey(m.Id) || m.Boss.Length > 0 || m.Name == Champion)
                    output.WriteLine($"from ({ex:0}, {ez:0}) to {m.Name} ({m.Id}) at ({m.X:0}, {m.Z:0}): {path?.Count ?? -1} points, {length:0} m on foot, {straight:0} m straight, ends {left:0.0} m from it, connected {connected}");
                if (!connected || !(left <= 2)) lost.Add($"{m.Name} ({m.Id}) from ({ex:0}, {ez:0})");
            }
        Assert.True(lost.Count == 0, "not to be reached: " + string.Join(", ", lost));
    }
}
