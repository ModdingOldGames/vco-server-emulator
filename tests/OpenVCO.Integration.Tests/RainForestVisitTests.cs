using System.Reflection;
using OpenVCO.Bots.Knowledge;
using OpenVCO.Client;
using OpenVCO.Formats.Navigation;
using OpenVCO.Protocol;
using VoyageCentury.Core.Data;
using VoyageCentury.Core.Persistence;
using VoyageCentury.Core.Sessions;
using Xunit;
using Xunit.Abstractions;

namespace OpenVCO.Integration.Tests;

/// <summary>
/// Quest 787 "The New World" in the Rain Forest Relic (approved by the owner on 2026-12-30). Its captain of 20
/// gets into a copy of the first floor of the Mayan Instance where only the four Small Wildmen live, by the gate from Salinas, and nowhere
/// else; for everybody else level and Crystal Stone stay.
/// </summary>
[Collection("server")]
public sealed class RainForestVisitTests(ServerFixture fixture, ITestOutputHelper output)
{
    private const int Quest = 787, Forest = 1602101, DeepForest = 1602102, GraveCity = 1602104, Salinas = 1603003, Cruz = 1603002;
    private static readonly TimeSpan Wait = TimeSpan.FromSeconds(10);
    private static readonly PropertyInfo TeamOf = typeof(ClientSession).GetProperty(nameof(ClientSession.Team))!;

    private ServerContext Context => fixture.Server!.Context;
    private InstanceDirectory Instances => InstanceDirectory.Of(Context);
    private InstanceDefinition Maya => Instances.Data.Find("maya")!;

    private async Task<(GameClient Client, ClientSession Session)> JoinAsync(string name, int level, bool quest)
    {
        var client = new GameClient(new GameClientOptions { Host = "127.0.0.1", ListPort = fixture.Server!.ListPort, Account = name, Password = "secret", ClientVersion = ProtocolVersion.V070 });
        await client.JoinAsync(name);
        Assert.True(await client.PumpUntilAsync(() => client.World.Self.MoveCount > 0, Wait), "not in the world");
        lock (Context.World.Sync)
        {
            ClientSession s = Context.World.FindPlayer(name)!;
            s.SetVocationLevel(level);
            if (quest) s.Character.Quests.Add(new QuestProgress { Id = Quest });
            return (client, s);
        }
    }

    private static void Together(params ClientSession[] members)
    {
        var team = new Team(787, members[0]);
        team.Members.AddRange(members.Skip(1));
        foreach (ClientSession s in members) TeamOf.SetValue(s, team);
    }

    private async Task EnterAsync(GameClient client, ClientSession s)
    {
        lock (Context.World.Sync)
        {
            Assert.True(Instances.Admit(s, Forest), $"{s.Name} was refused");
            s.Travel(Forest);
        }
        Assert.True(await client.PumpUntilAsync(() => { lock (Context.World.Sync) return s.InWorld && s.Scene == Forest && s.Copy != 0; }, Wait), "not in the forest");
    }

    [Client070InstallFact]
    public async Task The_quest_alone_opens_the_first_floor_and_costs_nothing()
    {
        (GameClient client, ClientSession s) = await JoinAsync("forestvisit", 20, quest: false);
        using GameClient _ = client;
        lock (Context.World.Sync)
        {
            Assert.Equal(120, Maya.MinLevel);
            Assert.Equal([Quest], Maya.FreeFor);
            Assert.True(s.GiveItem(Maya.EntryItem, 1));
            Assert.False(Instances.Admit(s, Forest), "without the quest, at level 20");
            s.SetVocationLevel(120);
            s.TakeOwnedAnywhere(Maya.EntryItem, 1);
            Assert.False(Instances.Admit(s, Forest), "without the quest and without the stone");
            s.SetVocationLevel(20);
            Assert.True(s.GiveItem(Maya.EntryItem, 1));
            s.Character.Quests.Add(new QuestProgress { Id = Quest });
            foreach (int deeper in Maya.Floors.Skip(1)) Assert.False(Instances.Admit(s, deeper), $"from outside into {deeper}");
        }
        await EnterAsync(client, s);
        lock (Context.World.Sync)
        {
            Assert.True(Instances.Copy(s.Copy)!.Visit);
            Assert.Equal(1, s.OwnedAnywhereOf(Maya.EntryItem));
            Assert.Equal(0, s.InstanceEntriesToday(Maya.Key));
            // nothing opens the deeper floors to him, neither the dead boss nor the stone in his bag
            MonsterDefinition boss = Instances.BossOf(Forest)!;
            Assert.Equal("Evil Mage Image", boss.Name);
            Assert.True(Context.World.Monster(boss, s.Copy).Dead);
            foreach (int deeper in Maya.Floors.Skip(1)) Assert.False(Instances.Admit(s, deeper), $"from the forest into {deeper}");
            Assert.Equal(1, s.OwnedAnywhereOf(Maya.EntryItem));
        }
    }

    [ClientInstallTheory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Done_or_given_up_inside_he_walks_out_and_the_gate_is_shut_again(bool button)
    {
        (GameClient client, ClientSession s) = await JoinAsync(button ? "forestdonea" : "forestdoneb", 20, quest: true);
        using GameClient _ = client;
        await EnterAsync(client, s);
        lock (Context.World.Sync)
        {
            s.Character.Quests.RemoveAll(q => q.Id == Quest);
            Assert.False(s.QuestActive(Quest));
            Assert.Equal(Forest, s.Scene);
            Assert.False(Instances.Admit(s, DeepForest));
            SceneLink home = SceneLinks.Load(Context.Settings).Links.Single(l => l.Scene == Forest && l.TargetScene == Salinas);
            if (button) Assert.True(Instances.Leave(s));
            else typeof(ClientSession).GetMethod("UseLink", BindingFlags.Instance | BindingFlags.NonPublic, [typeof(SceneLink), typeof(int)])!.Invoke(s, [home, 0]);
        }
        Assert.True(await client.PumpUntilAsync(() => { lock (Context.World.Sync) return s.InWorld && s.Scene == Salinas && s.Copy == 0; }, Wait), "not back in Salinas");
        lock (Context.World.Sync) Assert.False(Instances.Admit(s, Forest), "in again without the quest");
    }

    [Client070InstallFact]
    public async Task A_team_opens_no_deeper_floor_to_him_and_he_opens_nothing_to_his_team()
    {
        (GameClient a, ClientSession captain) = await JoinAsync("forestteama", 20, quest: true);
        (GameClient b, ClientSession strong) = await JoinAsync("forestteamb", 120, quest: false);
        (GameClient c, ClientSession weak) = await JoinAsync("forestteamc", 20, quest: false);
        using GameClient _a = a, _b = b, _c = c;
        try
        {
            // he leads: his copy lets nobody else in
            lock (Context.World.Sync) Together(captain, strong, weak);
            await EnterAsync(a, captain);
            lock (Context.World.Sync)
            {
                Assert.False(Instances.Admit(strong, Forest), "a teammate without the stone");
                Assert.False(Instances.Admit(weak, Forest), "a teammate of 20 without the quest");
                Assert.True(strong.GiveItem(Maya.EntryItem, 1));
            }
            await EnterAsync(b, strong);
            lock (Context.World.Sync)
            {
                Assert.Equal(0, strong.OwnedAnywhereOf(Maya.EntryItem));
                Assert.NotEqual(captain.Copy, strong.Copy);
                Assert.False(Instances.Copy(strong.Copy)!.Visit);
                // the team's copy, its boss dead and a teammate on the next floor: no way for him, from inside or outside
                Context.World.Monster(Instances.BossOf(Forest)!, strong.Copy).Dead = true;
                Assert.True(Instances.Admit(strong, DeepForest), "the teammate himself");
                Assert.Equal(strong.Copy, Instances.CopyFor(strong, DeepForest));
                Assert.False(Instances.Admit(captain, DeepForest));
                Assert.False(Instances.Admit(captain, GraveCity));
                Assert.False(Instances.Admit(weak, Forest));
                // breaking up the team does not put him out of a copy that was his alone
                int own = captain.Copy;
                Instances.LeftTeam(captain);
                Assert.Equal((Forest, own), (captain.Scene, captain.Copy));
                Assert.True(Instances.Leave(captain));
            }
            Assert.True(await a.PumpUntilAsync(() => { lock (Context.World.Sync) return captain.InWorld && captain.Scene == Salinas; }, Wait));
            lock (Context.World.Sync)
            {
                // from outside again, the team's copy open: still his own
                Assert.False(Instances.Admit(captain, DeepForest));
                Assert.True(Instances.Admit(captain, Forest));
                Assert.NotEqual(strong.Copy, Instances.CopyFor(captain, Forest));
            }
        }
        finally
        {
            lock (Context.World.Sync) foreach (ClientSession s in new[] { captain, strong, weak }) TeamOf.SetValue(s, null);
        }
    }

    [ClientInstallTheory]
    [InlineData(20, true)]
    [InlineData(20, false)]
    [InlineData(119, true)]
    [InlineData(119, false)]
    [InlineData(120, true)]
    [InlineData(120, false)]
    public async Task Only_the_four_live_in_a_free_copy_and_120_with_a_stone_goes_by_the_usual_rule(int level, bool stone)
    {
        (GameClient client, ClientSession s) = await JoinAsync($"forest{level}{(stone ? "a" : "b")}", level, quest: true);
        using GameClient _ = client;
        lock (Context.World.Sync) if (stone) Assert.True(s.GiveItem(Maya.EntryItem, 1));
        await EnterAsync(client, s);
        bool usual = level >= 120 && stone;
        lock (Context.World.Sync)
        {
            InstanceCopy copy = Instances.Copy(s.Copy)!;
            Assert.Equal(!usual, copy.Visit);
            Assert.Equal(stone && !usual ? 1 : 0, s.OwnedAnywhereOf(Maya.EntryItem));
            Assert.Equal(usual ? 1 : 0, s.InstanceEntriesToday(Maya.Key));
            foreach (MonsterDefinition m in Context.Data.Monsters.InScene(Forest).Where(m => m.SummonedBy.Length == 0))
                Assert.Equal(!usual && m.Name != "Small Wildman", Context.World.Monster(m, s.Copy).Dead);
            Assert.Equal(usual ? 30 : 4, Context.World.Alive(Forest, s.Copy));
            if (usual)
            {
                // the four stand in the usual copy too, and count: the stone is not spent for nothing
                s.OnMonsterKilled(Context.Data.Monsters.InScene(Forest).First(m => m.Name == "Small Wildman").Id);
                Assert.Equal(1, s.Character.Quests.Single(p => p.Id == Quest).Count);
                return;
            }
            // no way deeper from a free copy, also with the stone in the bag
            if (!stone) Assert.True(s.GiveItem(Maya.EntryItem, 1));
            Assert.False(Instances.Admit(s, DeepForest));
            Assert.Equal(1, s.OwnedAnywhereOf(Maya.EntryItem));
            if (level < 120) return;
            Assert.True(Instances.Leave(s));
        }
        Assert.True(await client.PumpUntilAsync(() => { lock (Context.World.Sync) return s.InWorld && s.Scene == Salinas; }, Wait));
        await EnterAsync(client, s);
        lock (Context.World.Sync)
        {
            Assert.False(Instances.Copy(s.Copy)!.Visit);
            Assert.Equal(0, s.OwnedAnywhereOf(Maya.EntryItem));
        }
    }

    [Client070InstallFact]
    public async Task Who_reaches_120_before_he_is_done_can_still_finish()
    {
        (GameClient client, ClientSession s) = await JoinAsync("forestgrows", 119, quest: true);
        using GameClient _ = client;
        QuestDefinition q = QuestBook.For(Context.Settings).Find(Quest)!;
        List<MonsterDefinition> four = Context.Data.Monsters.InScene(Forest).Where(m => m.Name == "Small Wildman").ToList();
        await EnterAsync(client, s);
        lock (Context.World.Sync)
        {
            for (int i = 0; i < 4; i++) s.OnMonsterKilled(four[i].Id);
            int copy = s.Copy;
            s.SetVocationLevel(120);
            Assert.Equal((Forest, copy), (s.Scene, s.Copy));
            Assert.All(four, m => Assert.False(Context.World.Monster(m, s.Copy).Dead));
            Assert.False(Instances.Admit(s, DeepForest));
            Assert.True(Instances.Leave(s));
        }
        Assert.True(await client.PumpUntilAsync(() => { lock (Context.World.Sync) return s.InWorld && s.Scene == Salinas; }, Wait));
        await EnterAsync(client, s); // without a stone
        lock (Context.World.Sync)
        {
            Assert.True(Instances.Copy(s.Copy)!.Visit);
            Assert.Equal(4, Context.World.Alive(Forest, s.Copy));
            Assert.All(four, m => Assert.False(Context.World.Monster(m, s.Copy).Dead));
            for (int i = 4; i < q.Count; i++) s.OnMonsterKilled(four[i % 4].Id);
            Assert.Equal(q.Count, s.Character.Quests.Single(p => p.Id == Quest).Count);
        }
    }

    [Client070InstallFact]
    public async Task The_four_come_back_and_nobody_else_does()
    {
        (GameClient client, ClientSession s) = await JoinAsync("forestback", 20, quest: true);
        using GameClient _ = client;
        await EnterAsync(client, s);
        MonsterDefinition one = Context.Data.Monsters.InScene(Forest).First(m => m.Name == "Small Wildman"), strong = Context.Data.Monsters.InScene(Forest).First(m => m.Level >= 120 && m.SummonedBy.Length == 0);
        int seconds = one.RespawnSeconds;
        try
        {
            lock (Context.World.Sync)
            {
                one.RespawnSeconds = 1;
                foreach (MonsterDefinition m in new[] { one, strong })
                {
                    Context.World.Monster(m, s.Copy).Dead = true;
                    Context.World.ScheduleRespawn(m, s.Copy);
                }
            }
            Assert.True(await client.PumpUntilAsync(() => { lock (Context.World.Sync) return !Context.World.Monster(one, s.Copy).Dead; }, Wait), "he did not come back");
            lock (Context.World.Sync) Assert.Equal(4, Context.World.Alive(Forest, s.Copy));
        }
        finally { one.RespawnSeconds = seconds; }
    }

    /// <summary>What else he could take home from a free copy.</summary>
    [Client070InstallFact]
    public void Nothing_to_gather_or_open_stands_in_the_forest()
    {
        WorldAtlas atlas = WorldAtlas.Load(Path.Combine(TestEnvironment.RepositoryRoot, "data", "game"));
        Assert.DoesNotContain(atlas.Nodes, n => n.Scene == Forest);
        Assert.DoesNotContain(TreasureBook.For(Context.Settings).Spots.Values, t => t.Scene == Forest);
    }

    [Client070InstallFact]
    public async Task The_four_stand_by_the_gate_far_from_the_strong_and_are_beaten_alone()
    {
        (GameClient client, ClientSession s) = await JoinAsync("forestfour", 20, quest: true);
        using GameClient _ = client;
        lock (Context.World.Sync)
        {
            List<MonsterDefinition> all = Context.Data.Monsters.InScene(Forest).ToList(), four = all.Where(m => m.Name == "Small Wildman").ToList(), strong = all.Except(four).ToList();
            Assert.Equal(4, four.Count);
            Assert.DoesNotContain(Context.Data.Monsters.Values, m => m.Name == "Small Wildman" && m.Scene != Forest);
            Assert.Contains(strong, m => m.Level >= 120);
            Assert.All(four, m => Assert.True(m is { Hp: 124, Attack: 32, Level: 20, RespawnInCopies: true } && m.CountsFor(Quest)));
            SceneLink gate = SceneLinks.Load(Context.Settings).Links.Single(l => l.Scene == Salinas && l.TargetScene == Forest);
            NavGrid grid = SceneNavigation.ForMovement(TestEnvironment.ClientPath, Forest, false)!;
            var places = new List<(float X, float Z)> { (gate.TargetX, gate.TargetZ) };
            places.AddRange(four.Select(m => (m.X, m.Z)));
            float closest = float.MaxValue;
            foreach (var from in places)
                foreach (var to in places.Where(p => p != from))
                {
                    var path = grid.FindPath(from.X, from.Z, to.X, to.Z);
                    Assert.True(path is { Count: > 0 } && QuestAudit.Far(path[^1].X, path[^1].Z, to.X, to.Z) < 2f, $"no way {from} to {to}");
                    (float x, float z) = from;
                    foreach (var next in path!)
                    {
                        int steps = Math.Max(1, (int)QuestAudit.Far(x, z, next.X, next.Z));
                        for (int i = 0; i <= steps; i++)
                            closest = Math.Min(closest, strong.Min(m => QuestAudit.Far(m.X, m.Z, x + (next.X - x) * i / steps, z + (next.Z - z) * i / steps)));
                        (x, z) = (next.X, next.Z);
                    }
                }
            foreach (MonsterDefinition m in four)
                output.WriteLine($"{m.Id} at {m.X}, {m.Z}: {QuestAudit.Far(m.X, m.Z, gate.TargetX, gate.TargetZ):F1} m from the gate, {strong.Min(o => QuestAudit.Far(m.X, m.Z, o.X, o.Z)):F1} m from the nearest strong one");
            output.WriteLine($"the ways: never nearer than {closest:F1} m");
            Assert.All(four, m => Assert.InRange(QuestAudit.Far(m.X, m.Z, gate.TargetX, gate.TargetZ), 17.5f, 56f));
            Assert.True(closest >= 25f, $"{closest:F1} m"); // they notice at 10 and stroll 7
            // one that rises again while the next is fought: he wins against two as well
            var audit = new QuestAudit(Context, s);
            foreach (string weapon in new[] { "SKILL_SWORD", "SKILL_FALCHION", "SKILL_AXE", "SKILL_SHOT" })
            {
                int two = audit.Wins(four[0], weapon, 20, 10, true, beside: [four[1]]);
                output.WriteLine($"{weapon}: two at once {two} %");
                Assert.True(two >= 80, $"{weapon}: {two} %");
            }
        }
    }

    [Client070InstallFact]
    public void The_marked_way_leads_through_Salinas_and_never_deeper()
    {
        WorldAtlas atlas = WorldAtlas.Load(Path.Combine(TestEnvironment.RepositoryRoot, "data", "game"));
        int[] Scenes(int from, int to) => atlas.Route(from, to)!.Select(step => step.Scene).ToArray();
        int[] deeper = Maya.Floors.Skip(1).ToArray();
        foreach (int from in new[] { 1001002, 1003001, Cruz })
        {
            int[] way = Scenes(from, Forest);
            output.WriteLine(string.Join(" > ", way.Select(atlas.NameOf)));
            Assert.Equal([Salinas, Forest], way[^2..]);
        }
        foreach ((int from, int to) in new[] { (Salinas, Cruz), (Cruz, Salinas), (Forest, Cruz) }) Assert.Empty(Scenes(from, to).Intersect(deeper));
        // inside, a run still finds its way down and out
        Assert.Equal([Forest, DeepForest], Scenes(Forest, DeepForest));
        Assert.Equal([DeepForest, Forest, Salinas], Scenes(DeepForest, Salinas));
        Assert.Equal([GraveCity, Cruz], Scenes(GraveCity, Cruz));
        Assert.Equal([1601002, 1601022], Scenes(1601002, 1601022)); // Hurricane Island has a door of its own to every floor
    }
}
