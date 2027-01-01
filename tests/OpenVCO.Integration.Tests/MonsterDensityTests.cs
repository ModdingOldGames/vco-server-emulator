using System.Text.Json;
using OpenVCO.Client;
using OpenVCO.Formats.Navigation;
using OpenVCO.Protocol;
using VoyageCentury.Core.Data;
using VoyageCentury.Core.Hosting;
using VoyageCentury.Core.Sessions;
using Xunit;
using Xunit.Abstractions;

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
    private readonly ITestOutputHelper _output;

    public MonsterDensityTests(ServerFixture fixture, ITestOutputHelper output) => (_fixture, _output) = (fixture, output);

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

    /// <summary>A Wolf Lord in Algiers stood 0.95 m from a wolf that was there before him (found 2026-12-30).</summary>
    [Client070InstallFact]
    public void No_two_monsters_start_in_each_other()
    {
        foreach (IGrouping<int, MonsterDefinition> scene in _fixture.Server!.Context.Data.Monsters.Values.Where(m => m.SummonedBy.Length == 0 && m.Bounty == null).GroupBy(m => m.Scene))
        {
            List<MonsterDefinition> all = [.. scene];
            for (int i = 0; i < all.Count; i++)
                for (int j = i + 1; j < all.Count; j++)
                    Assert.True(QuestAudit.Far(all[i].X, all[i].Z, all[j].X, all[j].Z) >= 1.25f, $"{scene.Key}: {all[i].Name} {all[i].Id} and {all[j].Name} {all[j].Id} start at the same place");
        }
    }

    [Client070InstallFact]
    public void Elites_and_bosses_are_not_multiplied()
        => Assert.All(Generated().Where(s => s.Source.Contains(Mark, StringComparison.Ordinal)),
            s => Assert.False(_fixture.Server!.Context.Data.Monsters[s.Id].Boss.Length > 0 || _fixture.Server.Context.Data.Monsters[s.Id].RespawnSeconds >= 300, $"{s.Id} {s.Name}"));

    /// <summary>Owner's decision 2026-12-29, "the amount of monsters close to what is being scanned in bbo": BBO's numbers, ordinary and strong, near
    /// BBO's spots, on ground that can be reached and off the gates. How many can come at a captain at one place, however they stroll, is only
    /// written down: there is no limit (owner 2026-12-30).</summary>
    [Client070InstallFact]
    public void Monsters_stand_as_on_bbo_and_come_a_few_at_a_time()
    {
        GameData data = _fixture.Server!.Context.Data;
        SceneLinkData links = SceneLinks.Load(_fixture.Server.Context.Settings);
        string[] placed = ["stands near a spot of BBO's", "stands at a spot of ours, an estimate"];
        HashSet<int> mine = Generated().Where(s => placed.Any(p => s.Source.Contains(p, StringComparison.Ordinal))).Select(s => s.Id).ToHashSet();
        float comes = data.Rules.Combat.AggroRadius + data.Rules.Combat.MonsterWanderRadius;
        var wrong = new List<string>();
        foreach (JsonElement plan in Plans().Where(p => p.TryGetProperty("Spots", out _)))
        {
            int scene = plan.GetProperty("Scene").GetInt32();
            foreach (JsonProperty strong in plan.TryGetProperty("Strong", out JsonElement strongOnes) ? strongOnes.EnumerateObject().ToArray() : [])
            {
                int stand = data.Monsters.InScene(scene).Count(m => m.Name == strong.Name && m.SummonedBy.Length == 0 && m.Bounty == null);
                if (stand != strong.Value.GetInt32()) wrong.Add($"{scene}: {stand} {strong.Name}, planned {strong.Value}");
            }
            SpawnGround ground = MonsterGround.Of(_fixture.Server.Context.Settings, scene)!;
            List<MonsterDefinition> here = data.Monsters.InScene(scene).Where(m => m.SummonedBy.Length == 0 && m.Bounty == null && m.Aggressive).ToList();
            List<MonsterDefinition> new_ = here.Where(m => mine.Contains(m.Id)).ToList();
            foreach (MonsterDefinition m in new_)
            {
                if (ground.Check(m.X, m.Z, m.Y, 1f) is var fault && fault != SpawnGround.Fault.None) wrong.Add($"{scene} {m.Id} {m.Name}: {fault}");
                float gate = plan.GetProperty("Gates").GetSingle() - 0.1f;
                foreach (SceneLink link in links.Links)
                    if (link.Scene == scene && Distance(link.X, link.Z, m) < gate || link.TargetScene == scene && Distance(link.TargetX, link.TargetZ, m) < gate) wrong.Add($"{scene} {m.Id} {m.Name}: at gate {link.Id}");
            }
            var crowds = new SortedDictionary<int, int>();
            for (int cz = 0; cz < ground.Grid.Height; cz += 2)
            for (int cx = 0; cx < ground.Grid.Width; cx += 2)
            {
                (float x, float z) = ground.Grid.Center(cx, cz);
                List<MonsterDefinition> near = here.Where(m => Distance(x, z, m) <= comes).ToList();
                if (near.Count == 0 || !ground.Reachable(x, z)) continue;
                near.RemoveAll(m => !World.Reaches(ground, m.X, m.Z, x, z));
                crowds[near.Count] = crowds.GetValueOrDefault(near.Count) + 1;
            }
            _output.WriteLine($"{scene} {plan.GetProperty("Name").GetString()}: {new_.Count} placed by spots; at most {crowds.Keys.DefaultIfEmpty(0).Max()} can come at one place; places by how many: " + string.Join(", ", crowds.Select(c => $"{c.Key}: {c.Value}")));
            // Seville's ten wolves are BBO's number, but not its pack of seven: the suburb is for lower levels (coordinator 2026-12-31)
            if (scene == 1012999 && crowds.Keys.DefaultIfEmpty(0).Max() > 4) wrong.Add($"{scene}: {crowds.Keys.Max()} can come at a captain at once");
        }
        Assert.True(wrong.Count == 0, string.Join('\n', wrong.Distinct().Take(60)));
    }

    /// <summary>The strong ones added on 2026-12-29 find weapons at BBO's chance; everything else they carry, and all that the ones from before
    /// carry, is as it was.</summary>
    [Client070InstallFact]
    public void Added_strong_monsters_carry_weapons_less_often_and_the_old_ones_as_before()
    {
        GameData data = _fixture.Server!.Context.Data;
        GameplayData gameplay = GameplayData.For(_fixture.Server.Context.Settings);
        using JsonDocument document = JsonDocument.Parse(File.ReadAllText(GameFile("monster-density.json")));
        JsonElement rule = document.RootElement.GetProperty("StrongWeapons");
        int percent = rule.GetProperty("ChancePercent").GetInt32();
        HashSet<string> weapons = rule.GetProperty("Items").EnumerateArray().Select(i => i.GetString()!).ToHashSet();
        HashSet<string> strong = Plans().Where(p => p.TryGetProperty("Strong", out _)).SelectMany(p => p.GetProperty("Strong").EnumerateObject()).Select(k => k.Name).ToHashSet();
        HashSet<int> added = Generated().Where(s => strong.Contains(s.Name) && s.Source.Contains("one more as BBO has them", StringComparison.Ordinal)).Select(s => s.Id).ToHashSet();
        var seen = new HashSet<string>();
        foreach (string kind in strong)
        {
            List<MonsterDefinition> all = data.Monsters.Values.Where(m => m.Name == kind && m.SummonedBy.Length == 0 && m.Bounty == null).ToList();
            List<MonsterDefinition> fresh = all.Where(m => added.Contains(m.Id)).ToList(), old = all.Except(fresh).ToList();
            Assert.NotEmpty(fresh);
            Assert.NotEmpty(old);
            List<LootDrop> before = gameplay.LootTables["research:" + kind];
            Assert.All(old, m => Assert.Same(before, gameplay.LootFor(m)));
            Assert.Contains(before, d => weapons.Contains(d.Item));
            Assert.All(before.Where(d => weapons.Contains(d.Item)), d => Assert.Equal(30, d.ChancePercent));
            foreach (MonsterDefinition m in fresh)
                Assert.Equal(before.Select(d => (d.Item, d.Amount, d.AmountMax, weapons.Contains(d.Item) ? percent : d.ChancePercent)),
                    gameplay.LootFor(m).Select(d => (d.Item, d.Amount, d.AmountMax, d.ChancePercent)));
            seen.UnionWith(before.Select(d => d.Item));
        }
        Assert.Empty(weapons.Except(seen));
    }

    /// <summary>The dungeons a lone captain gets through: Crete Maze, Goree Island Dungeon, Sicily Caves, Mallorca Caves, Madagascar Cave, Taj Mahal.</summary>
    private static readonly int[] Singly = [1505005, 1505006, 1505007, 1038020, 1508008, 1508018, 1503018, 1048020];

    /// <summary>Owner 2026-12-30: about twice as many as before in the Taj Mahal and the Mallorca Caves, our estimate without a BBO scan, spread over
    /// the whole floor without large empty ground. Group sizes and how many come at once are only written down.</summary>
    [Client070InstallFact]
    public void Dungeon_monsters_stand_singly_over_the_whole_floor()
    {
        GameData data = _fixture.Server!.Context.Data;
        SceneLinkData links = SceneLinks.Load(_fixture.Server.Context.Settings);
        var wrong = new List<string>();
        HashSet<int> ids = Generated().Select(s => s.Id).ToHashSet();
        foreach ((int scene, int count, float farthest) in new[] { (1508018, 68, 40f), (1048020, 49, 40f) }) // with the bosses and the Vampire Bats
        {
            SpawnGround ground = MonsterGround.Of(_fixture.Server.Context.Settings, scene)!;
            // those of the generated table; what else stands there (wild pets) is named in the output and counts for the crowd below
            List<MonsterDefinition> all = data.Monsters.InScene(scene).Where(m => ids.Contains(m.Id) && m.SummonedBy.Length == 0).ToList();
            _output.WriteLine($"{scene} besides them: " + string.Join(", ", data.Monsters.InScene(scene).Except(all).Select(m => $"{m.Name} {m.Id} ({m.X:0}, {m.Z:0}) {m.SummonedBy}")));
            Assert.Equal(count, all.Count);
            List<float> next = all.Select(m => all.Where(o => o != m).Min(o => Distance(o.X, o.Z, m))).Order().ToList();
            // groups as they were measured: each within 8 m of the next
            int group = 0;
            var left = new HashSet<MonsterDefinition>(all);
            while (left.Count > 0)
            {
                var open = new Queue<MonsterDefinition>([left.First()]);
                left.Remove(open.Peek());
                int size = 0;
                while (open.TryDequeue(out MonsterDefinition? one))
                {
                    size++;
                    foreach (MonsterDefinition near in left.Where(o => Distance(o.X, o.Z, one) <= 8f).ToList()) { left.Remove(near); open.Enqueue(near); }
                }
                group = Math.Max(group, size);
            }
            foreach (MonsterDefinition m in all.Where(Ordinary))
            {
                if (ground.Check(m.X, m.Z, m.Y, 1f) is var fault && fault != SpawnGround.Fault.None) wrong.Add($"{scene} {m.Id} {m.Name}: {fault}");
                foreach (SceneLink link in links.Links)
                    if (link.Scene == scene && Distance(link.X, link.Z, m) < 26f || link.TargetScene == scene && Distance(link.TargetX, link.TargetZ, m) < 26f) wrong.Add($"{scene} {m.Id} {m.Name}: at gate {link.Id}");
            }
            float empty = 0f;
            int crowd = 0, roaming = 0;
            float notice = data.Rules.Combat.AggroRadius;
            List<MonsterDefinition> withGuardians = data.Monsters.InScene(scene).Where(m => m.Bounty == null && m.Aggressive).ToList();
            // tamable animals and the people of the companies' stories: nobody else roams up to whoever tames or fights there
            foreach (MonsterDefinition other in data.Monsters.InScene(scene).Except(all).Where(m => m.SummonedBy.Length == 0 && m.Bounty == null))
                if (all.Where(Ordinary).Min(m => Distance(other.X, other.Z, m)) is < 17f and float away) wrong.Add($"{scene}: a monster {away:0} m from {other.Name} {other.Id}");
            for (int cz = 0; cz < ground.Grid.Height; cz += 2)
            for (int cx = 0; cx < ground.Grid.Width; cx += 2)
            {
                (float x, float z) = ground.Grid.Center(cx, cz);
                if (!ground.Reachable(x, z)) continue;
                empty = MathF.Max(empty, all.Min(m => Distance(x, z, m)));
                List<MonsterDefinition> near = withGuardians.Where(m => Distance(x, z, m) <= notice).ToList();
                crowd = Math.Max(crowd, near.Count);
                // they roam: whoever lives this near can come to notice him from here
                roaming = Math.Max(roaming, all.Count(m => Ordinary(m) && Distance(x, z, m) <= notice + data.Rules.Combat.MonsterWanderRadius && World.Reaches(ground, m.X, m.Z, x, z)));
            }
            _output.WriteLine($"{scene}: {all.Count} monsters, largest group {group}, next {next[0]:0.0}/{next[next.Count / 2]:0.0}/{next[^1]:0.0} m, farthest walkable ground {empty:0} m from one, at most {crowd} notice a captain at one place, {roaming} when all roam towards him");
            if (empty > farthest) wrong.Add($"{scene}: empty ground, {empty:0} m to the nearest monster");
        }
        Assert.True(wrong.Count == 0, string.Join('\n', wrong));
    }

    private static bool Ordinary(MonsterDefinition m) => m.SummonedBy.Length == 0 && m.Boss.Length == 0 && m.RespawnSeconds < 300 && m.Name != "Minotaur" && m.Id < PetCatalog.FirstTamableId;

    [Theory]
    [InlineData(100662, -155.35f, -1.75f)] // Skeleton Swordsman, floor 1
    [InlineData(100675, -124.53f, -129.45f)] // Black Spider, floor 2
    [InlineData(101958, 120.35f, -139.04f)] // the guardians of the treasure, floor 2
    [InlineData(101959, 114.35f, -135.58f)]
    [InlineData(101960, 114.35f, -142.5f)]
    [InlineData(100688, 115.92f, -12.54f)] // Skeletal Knight, floor 3
    [InlineData(100689, 67.44f, -60.69f)] // Minotaur
    [InlineData(100435, -185.3f, -52.87f)] // Wardenry, Goree
    [InlineData(101892, -181.3f, -52.87f)] // the guardians of the treasure, Goree
    [InlineData(101893, -187.3f, -49.41f)]
    [InlineData(101894, -187.3f, -56.33f)]
    [InlineData(100778, 10.86f, -228.64f)] // Gobbling Frog, Sicily
    [InlineData(100779, -65.28f, -268.28f)] // Mutant Frog
    [InlineData(100818, -57.54f, -95.57f)] // Vampire Bat, Mallorca
    [InlineData(100831, -243.06f, 332.83f)] // Giant Lizard
    [InlineData(100832, -195.61f, 384.96f)] // Dragon Lizard
    public void Bosses_and_guardians_kept_their_places(int id, float x, float z)
    {
        Spawn spawn = Generated().Single(s => s.Id == id);
        Assert.Contains(spawn.Scene, Singly);
        Assert.Equal((x, z), (spawn.X, spawn.Z));
    }

    /// <summary>Alone, of the floor's level, in gear ten levels behind and without a potion he wins against any one of them. Against two to four at
    /// once (counted harder than it is: all strike until the last falls) it is only written down; for more there are the bots (owner 2026-12-30).</summary>
    [Client070InstallFact]
    public async Task A_lone_captain_of_the_level_gets_through_the_dungeons()
    {
        using var client = new GameClient(new GameClientOptions
        {
            Host = "127.0.0.1", ListPort = _fixture.Server!.ListPort, Account = "mazealone", Password = "secret", ClientVersion = ProtocolVersion.V070,
        });
        await client.JoinAsync("mazealone");
        ServerContext context = _fixture.Server.Context;
        Assert.True(await client.PumpUntilAsync(() => { lock (context.World.Sync) return context.World.Sessions.Any(s => s.InWorld && s.Name == "mazealone"); }, TimeSpan.FromSeconds(10)), "not in the world");
        var lost = new List<string>();
        foreach (int scene in Singly)
        foreach (MonsterDefinition monster in context.Data.Monsters.InScene(scene).Where(Ordinary).DistinctBy(m => m.Name).ToList())
        {
            int level = context.Data.Monsters.InScene(scene).Where(Ordinary).Min(m => m.Level); // Mallorca has bats of 38 and lizards of 41
            SimFighter captain;
            lock (context.World.Sync)
            {
                ClientSession session = context.World.Sessions.Last(s => s.InWorld && s.Name == "mazealone");
                InstanceBalanceTests.EquipFighter(session, 0, "SKILL_SWORD", level, level - 10);
                captain = Research070Helpers.Fighter(context, session, "melee", potions: false);
            }
            foreach (int many in new[] { 1, 2, 3, 4 })
            {
                var both = (MonsterDefinition)typeof(object).GetMethod("MemberwiseClone", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)!.Invoke(monster, null)!;
                both.Hp = monster.Hp * many;
                both.BlowEveryMs = CombatRules.MonsterAttackMilliseconds(context.Data.Rules.Combat, monster) / many;
                int won = 0;
                for (int seed = 1; seed <= 20; seed++)
                {
                    SimResult r = new BossFightSim(context.Data.Rules.Combat, context.Data.Rules.Character, seed).Run(both, null, [], [captain.Fresh()], 600);
                    if (r.Cleared && r.Deaths == 0) won++;
                }
                _output.WriteLine($"{scene} {monster.Name} x{many}: level {level} captain, {captain.MaxHp} HP, wins {won} of 20");
                if (many == 1 && won < 20) lost.Add($"{monster.Name}: {won} of 20");
            }
        }
        Assert.True(lost.Count == 0, string.Join('\n', lost));
    }

    /// <summary>For information (owner 2026-12-29: he knows that levelling gets quicker): weapon experience and silver an hour before and after, by the
    /// nearest monster next, 5 m/s, fights as simulated, ActivitySimulator's 8 s between two. OPENVCO_DENSITY_BEFORE = the monsters.json to compare with.</summary>
    [Client070InstallFact]
    public async Task Pace_before_and_after()
    {
        if (Environment.GetEnvironmentVariable("OPENVCO_DENSITY_BEFORE") is not { Length: > 0 } old) return;
        using JsonDocument before = JsonDocument.Parse(File.ReadAllText(old));
        // the hand-made ones stand in a file of their own and have not moved
        using JsonDocument byHand = JsonDocument.Parse(File.ReadAllText(GameFile("monsters.json")));
        List<Spawn> then = before.RootElement.GetProperty("Spawns").EnumerateArray().Concat(byHand.RootElement.EnumerateArray()).Where(s => !s.TryGetProperty("SummonedBy", out JsonElement by) || by.ValueKind != JsonValueKind.String)
            .Select(s => s.Deserialize<Spawn>()!).ToList();
        using var client = new GameClient(new GameClientOptions { Host = "127.0.0.1", ListPort = _fixture.Server!.ListPort, Account = "mazepace", Password = "secret", ClientVersion = ProtocolVersion.V070 });
        await client.JoinAsync("mazepace");
        ServerContext context = _fixture.Server.Context;
        Assert.True(await client.PumpUntilAsync(() => { lock (context.World.Sync) return context.World.Sessions.Any(s => s.InWorld && s.Name == "mazepace"); }, TimeSpan.FromSeconds(10)), "not in the world");
        foreach (JsonElement plan in Plans().Where(p => p.TryGetProperty("Spots", out _)))
        {
            int scene = plan.GetProperty("Scene").GetInt32();
            List<MonsterDefinition> now = context.Data.Monsters.InScene(scene).Where(m => m.SummonedBy.Length == 0 && m.Bounty == null && m.KillExp > 0).ToList();
            int level = now.GroupBy(m => m.Level).MaxBy(g => g.Count())!.Key;
            SimFighter captain;
            lock (context.World.Sync)
            {
                ClientSession session = context.World.Sessions.Last(s => s.InWorld && s.Name == "mazepace");
                InstanceBalanceTests.EquipFighter(session, 0, "SKILL_SWORD", level, Math.Max(1, level - 10));
                captain = Research070Helpers.Fighter(context, session, "melee", potions: false);
            }
            var fight = new Dictionary<string, double>();
            foreach (MonsterDefinition kind in now.DistinctBy(m => m.Name))
            {
                int won = 0;
                double seconds = 0;
                for (int seed = 1; seed <= 10; seed++)
                {
                    SimResult r = new BossFightSim(context.Data.Rules.Combat, context.Data.Rules.Character, seed).Run(kind, null, [], [captain.Fresh()], 600);
                    if (r.Cleared && r.Deaths == 0) (won, seconds) = (won + 1, seconds + r.Milliseconds / 1000.0);
                }
                if (won == 10) fight[kind.Name] = seconds / 10;
                if (kind.RespawnSeconds >= 300) _output.WriteLine($"{scene} strong {kind.Name}: level {level} captain wins {won} of 10 in {(won > 0 ? seconds / won : 0):0} s, pays {2 * kind.KillExp} XP");
            }
            (double Xp, double Silver, double Strong) Hour(List<(string Name, float X, float Z)> stand)
            {
                Dictionary<string, MonsterDefinition> kinds = now.GroupBy(m => m.Name).ToDictionary(g => g.Key, g => g.First());
                var back = new double[stand.Count];
                (float x, float z, double time, double xp, double silver, double strong) = (stand[0].X, stand[0].Z, 0, 0, 0, 0);
                while (time < 3600)
                {
                    int next = Enumerable.Range(0, stand.Count).MinBy(i => Math.Max(back[i], time + 1.3 * Math.Sqrt((stand[i].X - x) * (stand[i].X - x) + (stand[i].Z - z) * (stand[i].Z - z)) / 5));
                    MonsterDefinition m = kinds[stand[next].Name];
                    time = Math.Max(back[next], time + 1.3 * Math.Sqrt((stand[next].X - x) * (stand[next].X - x) + (stand[next].Z - z) * (stand[next].Z - z)) / 5) + fight[m.Name] + 8;
                    (x, z) = (stand[next].X, stand[next].Z);
                    back[next] = time + Math.Max(m.RespawnSeconds, 1);
                    (xp, silver) = (xp + 2.0 * m.KillExp, silver + (m.Gold + m.GoldMax) / 2.0);
                    if (m.RespawnSeconds >= 300) strong += 2.0 * m.KillExp;
                }
                return (xp, silver, strong);
            }
            var was = then.Where(s => s.Scene == scene && fight.ContainsKey(s.Name)).Select(s => (s.Name, s.X, s.Z)).ToList();
            var nowThere = now.Where(m => fight.ContainsKey(m.Name)).Select(m => (m.Name, m.X, m.Z)).ToList();
            if (was.Count == 0 || nowThere.Count == 0) { _output.WriteLine($"{scene}: nothing to compare"); continue; }
            (double Xp, double Silver, double Strong) a = Hour(was), b = Hour(nowThere);
            _output.WriteLine($"{scene} {plan.GetProperty("Name").GetString()} level {level}: {was.Count} -> {nowThere.Count} he can beat, XP an hour {a.Xp / 1000:0}k -> {b.Xp / 1000:0}k ({100 * b.Xp / a.Xp - 100:+0;-0} %), of it strong {a.Strong / 1000:0}k -> {b.Strong / 1000:0}k, silver {a.Silver:0} -> {b.Silver:0}");
            if (scene != 1024999) continue;
            // Who chooses his prey, the autopilot in its circle of 40 m (FarmSettings.Radius, the average over every place where worthwhile prey
            // stands), and a beginner bot, who fights only up to a sixth of his skills' sum (Fighting.MaxMonsterLevel), with this captain's blows
            string[] worth = ["Goat", "Bellwether", "Reindeer"];
            (double Xp, double Silver) Circle(List<(string Name, float X, float Z)> stand)
            {
                var hours = stand.Where(s => worth.Contains(s.Name)).Select(at => Hour(stand.Where(s => Math.Sqrt((s.X - at.X) * (s.X - at.X) + (s.Z - at.Z) * (s.Z - at.Z)) <= 40)
                    .OrderBy(s => s == at ? 0 : 1).ToList())).ToList();
                return (hours.Average(h => h.Xp), hours.Average(h => h.Silver));
            }
            Dictionary<string, int> levels = now.GroupBy(m => m.Name).ToDictionary(g => g.Key, g => g.Max(m => m.Level));
            void Tell(string who, (double Xp, double Silver) x, (double Xp, double Silver) y)
                => _output.WriteLine($"{scene} {who}: XP an hour {x.Xp / 1000:0}k -> {y.Xp / 1000:0}k ({100 * y.Xp / x.Xp - 100:+0;-0} %), silver {x.Silver:0} -> {y.Silver:0}");
            (double Xp, double Silver) Only(List<(string Name, float X, float Z)> stand, Func<string, bool> prey) => Hour(stand.Where(s => prey(s.Name)).ToList()) is var h ? (h.Xp, h.Silver) : default;
            Tell("only goats, bellwethers and reindeer", Only(was, worth.Contains), Only(nowThere, worth.Contains));
            Tell("autopilot, 40 m round worthwhile prey", Circle(was), Circle(nowThere));
            Tell("beginner bot, prey up to level 9", Only(was, n => levels[n] <= 9), Only(nowThere, n => levels[n] <= 9));
        }
    }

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

    /// <summary>A bot's hunt lies in the save. The added monsters get other numbers when a scene gains or loses some: the hunt must not go on
    /// with another animal (integrator 2026-12-31).</summary>
    [Fact]
    public void A_saved_hunt_never_turns_to_another_monster()
    {
        var table = new MonsterTable(new Dictionary<int, MonsterDefinition>
        {
            [240] = new() { Id = 240, Scene = 10, Name = "Goat" },
            [102400] = new() { Id = 102400, Scene = 10, Name = "Pirate King", Further = true },
            [102401] = new() { Id = 102401, Scene = 10, Name = "Goat", Further = true },
            [102402] = new() { Id = 102402, Scene = 20, Name = "Hare", Further = true },
        });
        string? Prey(string number, string name, int scene) => VoyageCentury.Core.Population.ActivitySimulator.PreyOf(table, new() { Kind = "Grind", Target = number, Prey = name, Scene = scene })?.Name;
        Assert.Equal("Goat", Prey("102401", "Goat", 10));
        Assert.Equal("Goat", Prey("102400", "Goat", 10)); // the number is the Pirate King's now
        Assert.Equal("Goat", Prey("999999", "Goat", 10)); // nobody's any more
        Assert.Null(Prey("102400", "Wolf", 10)); // none of its kind left there
        // older saves have the number only
        Assert.Equal("Goat", Prey("240", "", 10));
        Assert.Null(Prey("102400", "", 10));
        Assert.Null(Prey("240", "", 20));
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
