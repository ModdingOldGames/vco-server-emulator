using OpenVCO.Bots.Behaviours;
using OpenVCO.Client;
using OpenVCO.Protocol;
using VoyageCentury.Core.Data;
using VoyageCentury.Core.Persistence;
using VoyageCentury.Core.Sessions;
using Xunit;
using Xunit.Abstractions;

namespace OpenVCO.Integration.Tests;

/// <summary>
/// The work and trade stunts that had no effect (docs/special-skills.md): Urgent Repair in a boarding fight, Vendition's
/// booth limits, Ore Study / Lumber Study's material levels, the fishing nets and Fishing Net Maintenance, Poisoning's longer
/// poison and antidote, and Blood Rage's longer Incitantia.
/// </summary>
[Collection("server")]
public sealed class ProfessionStuntTests
{
    private static readonly TimeSpan Wait = TimeSpan.FromSeconds(10);

    private readonly ServerFixture _fixture;
    private readonly ITestOutputHelper _output;
    private readonly Dictionary<GameClient, List<string>> _notices = new();

    public ProfessionStuntTests(ServerFixture fixture, ITestOutputHelper output)
    {
        _fixture = fixture;
        _output = output;
    }

    private World World => _fixture.Server!.Context.World;

    private GameData Data => _fixture.Server!.Context.Data;

    private GameplayData Gameplay => GameplayData.For(_fixture.Server!.Settings);

    private async Task<GameClient> JoinAsync(string account)
    {
        var client = new GameClient(new GameClientOptions { Host = "127.0.0.1", ListPort = _fixture.Server!.ListPort, Account = account, Password = "secret" });
        var notices = new List<string>();
        client.SystemMessageReceived += message => { lock (notices) notices.Add(message.Text); };
        _notices[client] = notices;
        await client.JoinAsync(Name(account));
        Assert.True(await client.PumpUntilAsync(() => client.World.Self.MoveCount > 0 && client.World.Views.Count > 0, Wait), "not in the world");
        return client;
    }

    private static string Name(string account) => account[..1].ToUpperInvariant() + account[1..];

    private T OnServer<T>(GameClient client, Func<ClientSession, T> action)
    {
        lock (World.Sync) return action(World.Sessions.First(s => s.Name == Name(client.Options.Account)));
    }

    private bool Heard(GameClient client, string fragment)
    {
        lock (_notices[client]) return _notices[client].Any(text => text.Contains(fragment, StringComparison.OrdinalIgnoreCase));
    }

    private static async Task Pump(GameClient client, int ms = 400) => await client.PumpUntilAsync(() => false, TimeSpan.FromMilliseconds(ms));

    private static int Row(ClientSession s, string key) => s.Character.UniqueSkills.FindIndex(e => e.Key == key);

    private static void Learn(ClientSession s, string key, int level)
    {
        UniqueSkillEntry? entry = s.Character.UniqueSkills.FirstOrDefault(e => e.Key == key);
        if (entry == null) s.Character.UniqueSkills.Add(new UniqueSkillEntry { Key = key, Level = level });
        else entry.Level = level;
    }

    [ClientInstallFact]
    public async Task Urgent_Repair_mends_the_hull_only_in_a_boarding_fight()
    {
        using GameClient client = await JoinAsync("itpsurgent");
        client.Say("/ship 1024003");
        Assert.True(await client.PumpUntilAsync(() => client.World.SceneId == 1024003 && client.World.Self.MoveCount > 0, Wait), "not at sea");
        await Pump(client);
        OnServer(client, s =>
        {
            s.GrantSkill("SKILL_SHIPBUILDING", 60);
            Learn(s, "US_SHIPBUILDING4", 1);
            s.SetSp(s.MaxSp);
            s.SetShipHull(s.ShipHullMax / 2);
            s.UseUniqueSkill(Row(s, "US_SHIPBUILDING4"));
            return 0;
        });
        Assert.True(await client.PumpUntilAsync(() => Heard(client, "boarding fight"), Wait), "Urgent Repair worked outside a boarding fight");
        int half = OnServer(client, s => s.ShipHull);

        // grappling hooks fly: the boarding fight starts and Urgent Repair mends 5 % of the hull a second
        (int max, int sp) = OnServer(client, s =>
        {
            s.MarkBoardingFight();
            Assert.True(s.InBoardingFight);
            s.SetSp(s.MaxSp);
            int before = s.Sp;
            s.UseUniqueSkill(Row(s, "US_SHIPBUILDING4"));
            return (s.ShipHullMax, before - s.Sp);
        });
        Assert.Equal(100, sp);
        Assert.True(await client.PumpUntilAsync(() => OnServer(client, s => s.ShipHull) >= half + 2 * max * 5 / 100, TimeSpan.FromSeconds(6)), "the hull did not mend");
        int mended = OnServer(client, s => s.ShipHull) - half;
        _output.WriteLine($"hull {half}/{max} -> +{mended} after a few seconds");
        Assert.True(mended <= ClientSession.UrgentRepairSeconds * max * ClientSession.UrgentRepairPermille(1) / 1000 + 1);
        Assert.Equal(55, ClientSession.UrgentRepairPermille(2));
        Assert.NotNull(BotCombatSkills.Info("US_SHIPBUILDING4"));
    }

    [ClientInstallFact]
    public async Task Vendition_raises_the_booth_limits_the_client_counts()
    {
        using GameClient client = await JoinAsync("itpsvendition");
        Assert.Equal(ClientSession.StallBaseLimit, OnServer(client, s => s.StallSellLimit));
        OnServer(client, s =>
        {
            s.GrantSkill("SKILL_SPEECHCRAFT", 50);
            Learn(s, "US_STALL", 3);
            s.SendSkillState();
            return 0;
        });
        Assert.True(await client.PumpUntilAsync(() => client.World.Self.Int("StallSellMax") == 7 && client.World.Self.Int("StallBuyMax") == 7, Wait), "the booth limits did not reach the client");
        Assert.Equal((7, 7), OnServer(client, s => (s.StallSellLimit, s.StallBuyLimit)));
        OnServer(client, s => { Learn(s, "US_STALL", 30); return 0; });
        Assert.Equal(ClientSession.StallSlots, OnServer(client, s => s.StallSellLimit));
    }

    [ClientInstallFact]
    public async Task Ore_Study_opens_the_ore_levels_one_by_one()
    {
        using GameClient client = await JoinAsync("itpsorestudy");
        ResourceNode node = Gameplay.Nodes.Where(n => n.Skill == "SKILL_MINING" && n.Yields.Any(y => y.Level == 1) && n.Yields.Any(y => y.Level > 1)).First();
        HashSet<string> above = node.Yields.Where(y => y.Level > 1).Select(y => y.Item).ToHashSet();
        GatheringRules rules = Gameplay.Gathering;
        (int cooldown, int spCost) = (rules.CooldownMilliseconds, rules.SpCost);
        try
        {
            rules.CooldownMilliseconds = 0;
            rules.SpCost = 0;
            OnServer(client, s =>
            {
                s.GrantSkill("SKILL_MINING", 100);
                s.Character.UniqueSkills.RemoveAll(e => e.Key == "US_MINING2");
                s.GiveItem(node.Tools.Last(), 1);
                int view = s.Items.Any(p => p.Value.Name == node.Tools.Last()) ? ViewId.BagItems : ViewId.BagEquip;
                Dictionary<int, ItemStack> bag = view == ViewId.BagItems ? s.Items : s.Bags[ViewId.BagEquip];
                s.MoveGear(view, bag.First(p => p.Value.Name == node.Tools.Last()).Key);
                Assert.Equal(1, s.GatherStudyLevel("SKILL_MINING"));
                for (int i = 0; i < 60; i++) s.TryGatherAt(node);
                // ores are Materials: they land in the Article tab since 1e56372
                IEnumerable<ItemStack> Carried() => s.Items.Values.Concat(s.Bags[ViewId.BagEquip].Values).Concat(s.Bags[ViewId.BagArticle].Values);
                Assert.True(Carried().Any(i => !above.Contains(i.Name) && node.Yields.Any(y => y.Item == i.Name)), "no level-1 ore mined");
                Assert.False(Carried().Any(i => above.Contains(i.Name)), "ore above level 1 without Ore Study");
                Learn(s, "US_MINING2", 10);
                for (int i = 0; i < 120; i++) s.TryGatherAt(node);
                Assert.True(Carried().Any(i => above.Contains(i.Name)), "Ore Study 10 found no better ore");
                return 0;
            });
            Assert.Equal("US_LUMBER2", ClientSession.StudyStunt("SKILL_LUMBER"));
            Assert.Null(ClientSession.StudyStunt("SKILL_HALIEUTICS"));
        }
        finally
        {
            rules.CooldownMilliseconds = cooldown;
            rules.SpCost = spCost;
        }
        await Pump(client);
    }

    [ClientInstallFact]
    public async Task Fishing_needs_a_net_that_wears_and_Net_Maintenance_spares_it()
    {
        using GameClient client = await JoinAsync("itpsfishnet");
        ResourceNode node = Gameplay.Nodes.First(n => n.Scene == 1024003 && n.Skill == "SKILL_HALIEUTICS");
        Assert.Equal(ClientSession.FishingNets, node.Tools);
        GatheringRules rules = Gameplay.Gathering;
        (int cooldown, int spCost) = (rules.CooldownMilliseconds, rules.SpCost);
        try
        {
            rules.CooldownMilliseconds = 0;
            rules.SpCost = 0;
            // learning Fishing hands out the Inferior Fishing Net (17173 FAQ)
            OnServer(client, s => { s.GrantSkill("SKILL_HALIEUTICS", 30); return 0; });
            string net = ClientSession.FishingNets[0];
            Assert.True(OnServer(client, s => s.Items.Values.Concat(s.Bags[ViewId.BagEquip].Values).Any(i => i.Name == net)), "no free net with Fishing");
            int wear = OnServer(client, s =>
            {
                for (int i = 0; i < 40; i++) s.TryGatherAt(node);
                return s.Items.Values.Concat(s.Bags[ViewId.BagEquip].Values).First(i => i.Name == net).Wear;
            });
            Assert.Equal(40, wear);

            // Fishing Net Maintenance 10: half the casts cost the net nothing
            int spared = OnServer(client, s =>
            {
                Learn(s, "US_HALIEUTICS3", 10);
                ItemStack stack = s.Items.Values.Concat(s.Bags[ViewId.BagEquip].Values).First(i => i.Name == net);
                stack.Wear = 0;
                for (int i = 0; i < 100; i++) s.TryGatherAt(node);
                return stack.Wear;
            });
            _output.WriteLine($"net wear over 100 casts with Net Maintenance 10: {spared}");
            Assert.InRange(spared, 25, 75);

            // without any net: refused
            OnServer(client, s =>
            {
                foreach (int slot in s.Items.Where(p => ClientSession.FishingNet(p.Value.Name)).Select(p => p.Key).ToList()) s.Items.Remove(slot);
                foreach (int slot in s.Bags[ViewId.BagEquip].Where(p => ClientSession.FishingNet(p.Value.Name)).Select(p => p.Key).ToList()) s.Bags[ViewId.BagEquip].Remove(slot);
                s.TryGatherAt(node);
                return 0;
            });
            Assert.True(await client.PumpUntilAsync(() => Heard(client, "You need a"), Wait), "fished without a net");
            Assert.Equal(1, ItemCatalog.Number(net, "Unrepairable"));
        }
        finally
        {
            rules.CooldownMilliseconds = cooldown;
            rules.SpCost = spCost;
        }
    }

    /// <summary>A felled log takes three strokes (Cod, 2026-12-24): the pause between two finds is filled with them. The first log
    /// comes at the first stroke and the next one after the same interval as ever.</summary>
    [ClientInstallFact]
    public async Task Felling_strikes_three_times_a_log_and_gives_it_no_later()
    {
        using GameClient client = await JoinAsync("itpsstrokes");
        GatheringRules rules = Gameplay.Gathering;
        (int cooldown, int floor) = (rules.CooldownMilliseconds, rules.MinChancePercent);
        var strokes = new List<DateTime>();
        var finds = new List<DateTime>();
        ResourceNode? node = null;
        List<NodeYield> yields = [];
        try
        {
            // every attempt finds its log: no failure, no grade above the worker's study
            (rules.CooldownMilliseconds, rules.MinChancePercent) = (6000, 100);
            GatherSpot tree = OnServer(client, s =>
            {
                s.GrantSkill("SKILL_LUMBER", 60);
                s.Bags.TryAdd(ViewId.Equipped, []);
                GatherSpot found = s.GatherSpots.First(p => p.Node.Scene == 1024999 && p.Node.Skill == "SKILL_LUMBER");
                s.Bags[ViewId.Equipped][5] = new ItemStack { Name = found.Node.Tools[0], Amount = 1 };
                (node, yields) = (found.Node, found.Node.Yields);
                node.Yields = [yields.MinBy(y => y.Level)!];
                return found;
            });
            client.Say("/go 1024999");
            Assert.True(await client.PumpUntilAsync(() => client.World.SceneId == 1024999 && client.World.Self.MoveCount > 0, Wait), "not in the suburb");
            client.Say(FormattableString.Invariant($"/tp {tree.X + 1.5f} {tree.Z}"));
            Assert.True(await client.PumpUntilAsync(() => client.World.Find(tree.Id) != null, Wait), "the tree is not shown");
            client.ActionPlayed += a => { if (a.ObjectId == OpenVCO.Protocol.ProtocolConstants.SelfObjectId) strokes.Add(GameClock.UtcNow); };
            int held = -1;
            client.Interact(tree.Id);
            DateTime until = GameClock.UtcNow.AddSeconds(27);
            while (GameClock.UtcNow < until && (finds.Count < 3 || strokes.Count < 7))
            {
                await Pump(client, 100);
                int now = OnServer(client, s => tree.Node.Yields.Select(y => y.Item).Distinct().Sum(s.Owned));
                if (held >= 0 && now > held) finds.Add(GameClock.UtcNow);
                held = now;
                Assert.True(OnServer(client, s => s.Gathering), "stopped felling");
            }
        }
        finally
        {
            rules.CooldownMilliseconds = cooldown;
            rules.MinChancePercent = floor;
            if (node != null) node.Yields = yields;
        }
        _output.WriteLine($"strokes {string.Join(" ", strokes.Select(t => (t - strokes[0]).TotalSeconds.ToString("F1")))}; finds {string.Join(" ", finds.Select(t => (t - strokes[0]).TotalSeconds.ToString("F1")))}");
        Assert.True(finds.Count >= 2, "fewer than two logs");
        // from one attempt to the next: two strokes between, about 2 s apart
        Assert.True(strokes.Count >= 7, $"{strokes.Count} strokes");
        for (int i = 1; i < strokes.Count; i++) Assert.InRange((strokes[i] - strokes[i - 1]).TotalSeconds, 1.2, 3.2);
        // a find comes with the first stroke of its attempt, never later
        Assert.All(finds, f => Assert.Contains(Enumerable.Range(0, strokes.Count).Where(i => i % ClientSession.StrokesPerFind == 0), i => (f - strokes[i]).TotalSeconds is > -0.6 and < 0.8));
    }

    [ClientInstallFact]
    public async Task Poisoning_lengthens_poison_and_antidotes_and_Blood_Rage_lengthens_Incitantia()
    {
        using GameClient client = await JoinAsync("itpsmedicine");
        Assert.Equal(ClientSession.PoisonTicks, ClientSession.PoisonTicksFor(0));
        Assert.Equal(2 * ClientSession.PoisonTicks, ClientSession.PoisonTicksFor(10));
        string poison = Data.Buffs.ByKey.Values.First(b => b.Debuff && b.Has("Poison")).Key;
        OnServer(client, s =>
        {
            // an antidote without Poisoning only cures
            Assert.True(s.GiveItem("IDName00003655", 1));
            s.UseItem(s.Items.First(p => p.Value.Name == "IDName00003655").Key);
            Assert.False(s.Detoxed);
            Assert.True(s.ApplyBuff(poison, 10, "test"));
            return 0;
        });
        await Pump(client, 1200);   // the antidote's cooling
        OnServer(client, s =>
        {
            Learn(s, "US_TOXIC", 2);
            Assert.True(s.GiveItem("IDName00003655", 1));
            s.UseItem(s.Items.First(p => p.Value.Name == "IDName00003655").Key);
            Assert.False(s.HasBuff(poison), "the antidote did not cure");
            Assert.True(s.Detoxed, "Poisoning 2 gave the antidote no ward");
            Assert.False(s.ApplyBuff(poison, 10, "test"), "poison took during the antidote's ward");
            return 0;
        });

        // Blood Rage 2: a small Incitantia lasts 60 + 20 s (the Incitantia buff is in the 0.70 buff table, not the 1.21 one)
        if (Data.Buffs.ForItem("IDName00003661") == null)
        {
            _output.WriteLine("no Incitantia buff in this client's data: Blood Rage not checked");
            return;
        }
        // the Incitantia buff only: the seasonal event buffs (ClientSession.Buffs EventBuffSeconds, e.g. VIP001 at Valentine's) also run
        string incitantia = Data.Buffs.ForItem("IDName00003661")!.Key;
        int seconds = OnServer(client, s =>
        {
            Learn(s, "US_EXCITE", 2);
            Assert.True(s.GiveItem("IDName00003661", 1));
            s.UseItem(s.Items.First(p => p.Value.Name == "IDName00003661").Key);
            return s.BuffSecondsLeft(incitantia);
        });
        _output.WriteLine($"Incitantia with Blood Rage 2: {seconds} s");
        Assert.InRange(seconds, 78, 80);
    }
}
