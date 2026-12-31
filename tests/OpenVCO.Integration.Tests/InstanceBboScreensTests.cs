using System.Reflection;
using OpenVCO.Client;
using VoyageCentury.Core.Data;
using VoyageCentury.Core.Sessions;
using Xunit;

namespace OpenVCO.Integration.Tests;

/// <summary>
/// rc10 owner request: the BBO "Instance Description" screenshots (data/game/research-070/bbo/instances_bbo_screens.csv,
/// docs/research/instances-bbo-screens.md) against our instances. The 0.70 entry levels stay; the window's "Chances Left"
/// are recorded only (owner decision 2026-12-19: no daily limit); the Imperial Mausoleum takes its Royal Tomb Admission (sold by Juice); the old copies' own loot
/// (the 0.70 e-book's rare gold) comes from the floor bosses of a team copy - there is no end chest; BBO's instance lists put
/// no prize on ordinary monsters.
/// </summary>
[Collection("server")]
public sealed class InstanceBboScreensTests
{
    private const string RareGold = "DJ007069";
    private static readonly TimeSpan Wait = TimeSpan.FromSeconds(10);
    private readonly ServerFixture _fixture;

    public InstanceBboScreensTests(ServerFixture fixture) => _fixture = fixture;

    private ServerContext Context => _fixture.Server!.Context;

    private async Task<GameClient> JoinAsync(string account)
    {
        var client = new GameClient(new GameClientOptions { Host = "127.0.0.1", ListPort = _fixture.Server!.ListPort, Account = account, Password = "secret" });
        await client.JoinAsync(account);
        Assert.True(await client.PumpUntilAsync(() => client.World.Self.MoveCount > 0, Wait), "not in the world");
        return client;
    }

    private ClientSession Session(GameClient client)
        => Context.World.Sessions.Last(s => s.InWorld && s.Name.Equals(client.Options.Account, StringComparison.OrdinalIgnoreCase));

    [Client070InstallFact]
    public void Entry_rules_keep_the_070_levels_and_no_daily_limit()
    {
        InstanceData data = InstanceDirectory.Of(Context).Data;
        // BBO list: requirement shown; the 0.70 e-book levels (EB040701-EB040706) win where they say more; BBO's Chances Left
        // (3, Hurricane 5) are not enforced
        foreach ((string key, int min, int max, string skill, int daily) in new[]
        {
            ("mallorca", 1, 0, "", 0), ("crete", 1, 0, "", 0), ("madagascar", 50, 0, "", 0), ("tajmahal", 50, 0, "", 0), // no upper level: owner 2026-12-29
            ("mausoleum", 80, 0, "", 0), ("hurricane", 91, 0, "SKILL_HAND", 0), ("maya", 120, 0, "", 0),
        })
        {
            InstanceDefinition instance = data.Find(key)!;
            Assert.Equal(min, instance.MinLevel);
            Assert.Equal(max, instance.MaxLevel);
            Assert.Equal(skill, instance.Skill);
            Assert.Equal(daily, instance.DailyEntries);
        }
        InstanceDefinition tomb = data.Find("mausoleum")!;
        Assert.Equal("Prop00254", tomb.EntryItem);
        Assert.True(tomb.ConsumeEntryItem);
        Assert.Equal(2_000_000, Context.Data.PriceOf("Prop00254"));
        NpcDefinition juice = Assert.Single(Context.Data.Npcs.Values, n => n.Name == "Juice" && n.Scene == tomb.Entry);
        Assert.Contains("Prop00254", juice.Shop!.Values.SelectMany(stock => stock));
    }

    [Client070InstallFact]
    public async Task The_mausoleum_portal_takes_the_Royal_Tomb_Admission()
    {
        using GameClient a = await JoinAsync("ittombticketa");
        using GameClient b = await JoinAsync("ittombticketb");
        PropertyInfo teamProperty = typeof(ClientSession).GetProperty(nameof(ClientSession.Team))!;
        var instances = InstanceDirectory.Of(Context);
        InstanceDefinition tomb = instances.Data.Find("mausoleum")!;
        ClientSession leader, mate;
        lock (Context.World.Sync)
        {
            leader = Session(a);
            mate = Session(b);
            leader.SetVocationLevel(90);
            var team = new Team(993, leader);
            team.Members.Add(mate);
            teamProperty.SetValue(leader, team);
            teamProperty.SetValue(mate, team);
        }
        try
        {
            lock (Context.World.Sync)
            {
                Assert.False(instances.Admit(leader, tomb.Floors[0], tomb.Key), "entered without the Royal Tomb Admission");
                Assert.Equal(0, leader.InstanceEntriesToday(tomb.Key));
                Assert.True(leader.GiveItem(tomb.EntryItem, 1));
                Assert.True(instances.Admit(leader, tomb.Floors[0], tomb.Key), "refused with the ticket");
                Assert.Equal(0, leader.OwnedAnywhereOf(tomb.EntryItem));
                Assert.Equal(1, leader.InstanceEntriesToday(tomb.Key));
            }
        }
        finally
        {
            lock (Context.World.Sync)
            {
                teamProperty.SetValue(leader, null);
                teamProperty.SetValue(mate, null);
            }
        }
    }

    [Client070InstallFact]
    public async Task Old_copy_floor_bosses_drop_rare_gold_to_a_team_in_its_copy()
    {
        using GameClient a = await JoinAsync("itcopylootera");
        using GameClient b = await JoinAsync("itcopylooterb");
        using GameClient c = await JoinAsync("itcopylooterc");
        PropertyInfo teamProperty = typeof(ClientSession).GetProperty(nameof(ClientSession.Team))!;
        var instances = InstanceDirectory.Of(Context);
        InstanceDefinition crete = instances.Data.Find("crete")!;
        LootDrop rare = Assert.Single(crete.FloorBossLoot);
        Assert.Equal(RareGold, rare.Item);
        Assert.InRange(rare.ChancePercent, 1, 30);
        foreach (InstanceDefinition old in instances.Data.Instances.Where(i => i.SharedFloors))
            Assert.Contains(old.FloorBossLoot, d => d.Item == RareGold);
        PropertyInfo copyProperty = typeof(ClientSession).GetProperty(nameof(ClientSession.Copy))!;
        PropertyInfo sceneProperty = typeof(ClientSession).GetProperty(nameof(ClientSession.Scene))!;
        int home = 0, homeCopy = 0;
        ClientSession leader, mate, outsider;
        lock (Context.World.Sync)
        {
            leader = Session(a);
            mate = Session(b);
            outsider = Session(c);
            leader.SetVocationLevel(30);
            var team = new Team(994, leader);
            team.Members.Add(mate);
            teamProperty.SetValue(leader, team);
            teamProperty.SetValue(mate, team);
            Assert.True(instances.Admit(leader, crete.Floors[0], crete.Key), "a team was refused");
            leader.Travel(crete.Floors[0]);
        }
        try
        {
            Assert.True(await a.PumpUntilAsync(() => { lock (Context.World.Sync) return leader.Copy != 0; }, Wait), "not in a copy");
            lock (Context.World.Sync)
            {
                MonsterDefinition boss = instances.BossOf(crete.Floors[0])!;
                MonsterDefinition minion = Context.Data.Monsters.Values.First(m => m.Scene == crete.Floors[0] && m.Id != boss.Id
                    && m.Name != boss.Name && GameplayData.For(Context.Settings).LootFor(m).All(d => d.Item != RareGold));
                Assert.DoesNotContain(GameplayData.For(Context.Settings).LootFor(boss), d => d.Item == RareGold);
                int Rolls(ClientSession who, MonsterDefinition m) => Enumerable.Range(0, 400).Count(_ => who.RollLoot(m).Any(d => d.Item == RareGold));
                // the mate shares the floor of the copy (InstanceDirectory.Companions)
                (home, homeCopy) = (mate.Scene, mate.Copy);
                copyProperty.SetValue(mate, leader.Copy);
                sceneProperty.SetValue(mate, leader.Scene);
                instances.Copy(leader.Copy)!.Present[leader.Name] = instances.Copy(leader.Copy)!.Present[mate.Name] = 600;
                int bossGold = Rolls(leader, boss);
                // 20 % a kill: 400 kills give about 80
                Assert.InRange(bossGold, 30, 160);
                Assert.Equal(0, Rolls(leader, minion));
                // the shared open-world floor (no copy): the boss keeps its own table only
                Assert.Equal(0, outsider.Copy);
                Assert.Equal(0, Rolls(outsider, boss));
            }
        }
        finally
        {
            lock (Context.World.Sync)
            {
                if (home != 0)
                {
                    copyProperty.SetValue(mate, homeCopy);
                    sceneProperty.SetValue(mate, home);
                }
                leader.Travel(crete.Entry);
                teamProperty.SetValue(leader, null);
                teamProperty.SetValue(mate, null);
            }
        }
    }

    [Client070InstallFact]
    public void BBO_instance_lists_put_no_prize_on_ordinary_monsters()
    {
        GameplayData gameplay = GameplayData.For(Context.Settings);
        var bboTables = gameplay.LootTables.Where(t => t.Key.StartsWith("bbo:", StringComparison.Ordinal)).ToList();
        Assert.NotEmpty(bboTables);
        foreach ((string name, List<LootDrop> table) in bboTables)
        {
            Assert.DoesNotContain(table, d => d.Item == "DJ006639"); // Flawless diamond, 1,000,000 silver
            foreach (string candidate in new[] { "DJ006609", "DJ006611", "DJ006612" }) // Blood, Amethyst, Holy Spirit Stone
                Assert.All(table.Where(d => d.Item == candidate), d => Assert.Equal(1, d.ChancePercent));
        }
        // the old copies keep their sourced tables: BBO's list is not used there
        var oldFloors = InstanceDirectory.Of(Context).Data.Instances.Where(i => i.SharedFloors).SelectMany(i => i.Floors).ToHashSet();
        Assert.DoesNotContain(Context.Data.Monsters.Values, m => oldFloors.Contains(m.Scene) && (m.Loot ?? "").StartsWith("bbo:", StringComparison.Ordinal));
    }
}
