using OpenVCO.Bots.Autopilot;
using OpenVCO.Bots.Knowledge;
using OpenVCO.Client;
using OpenVCO.Protocol;
using VoyageCentury.Core.Data;
using VoyageCentury.Core.Persistence;
using VoyageCentury.Core.Sessions;
using Xunit;
using Xunit.Abstractions;

namespace OpenVCO.Integration.Tests;

/// <summary>
/// The player's autopilot (OpenVCO.Bots.Autopilot, driven by the Unity client): land auto farm, sea auto battle, trade
/// routes with carrying quests, and the server's partial delivery of carrying quests.
/// </summary>
[Collection("server")]
public sealed class AutopilotTests
{
    private static readonly TimeSpan Wait = TimeSpan.FromSeconds(10);
    private readonly ServerFixture _fixture;
    private readonly ITestOutputHelper _output;

    public AutopilotTests(ServerFixture fixture, ITestOutputHelper output)
    {
        _fixture = fixture;
        _output = output;
    }

    private static WorldAtlas Atlas => LazyAtlas.Value;
    private static readonly Lazy<WorldAtlas> LazyAtlas = new(() => WorldAtlas.Load(Path.Combine(TestEnvironment.RepositoryRoot, "data", "game"),
        OpenVCO.Formats.ClientVersion.GeneratedFolderName(OpenVCO.Formats.ClientVersion.Detect(TestEnvironment.ClientPath))));

    private World World => _fixture.Server!.Context.World;

    private void Say(string line)
    {
        try { _output.WriteLine($"{GameClock.Now:HH:mm:ss.f} {line}"); } catch (InvalidOperationException) { }
    }

    private async Task<GameClient> JoinAsync(string account)
    {
        var client = new GameClient(new GameClientOptions { Host = "127.0.0.1", ListPort = _fixture.Server!.ListPort, Account = account, Password = "secret" });
        client.SystemMessageReceived += message => Say("[sys] " + message.Text);
        await client.JoinAsync(account);
        Assert.True(await client.PumpUntilAsync(() => client.World.Self.MoveCount > 0 && client.World.Views.Count > 0, Wait), "not in the world");
        return client;
    }

    private static async Task GoAsync(GameClient client, int scene, bool ship = false)
    {
        client.Say((ship ? "/ship " : "/go ") + scene);
        Assert.True(await client.PumpUntilAsync(() => client.World.SceneId == scene && client.World.Self.MoveCount > 0, Wait), $"did not reach scene {scene}");
        await client.PumpUntilAsync(() => false, TimeSpan.FromMilliseconds(400));
    }

    private ClientSession Session(string name) => World.Sessions.Single(s => s.Name == name);

    private PlayerAutopilot Autopilot(GameClient client) => new(client, Atlas, TestEnvironment.ClientPath, line => Say(line), seed: 7);

    /// <summary>Ticks the autopilot every 100 ms of game time until the condition holds or the game-time timeout passes (a
    /// test that speeds up the GameClock drives it as many times faster in real time).</summary>
    private static async Task<bool> DriveAsync(GameClient client, PlayerAutopilot pilot, Func<bool> until, TimeSpan timeout, ClockGear? gear = null)
    {
        long deadline = GameClock.TickCount64 + (long)timeout.TotalMilliseconds;
        while (GameClock.TickCount64 < deadline)
        {
            client.Pump();
            pilot.Tick();
            if (until()) return true;
            gear?.Shift();
            await GameClock.Delay(100);
        }
        return until();
    }

    /// <summary>A fast clock while the autopilot's character or ship is under way.</summary>
    private static ClockGear Cruise(PlayerAutopilot pilot, double fast = 20) => new(fast, () => pilot.Context.See.IsMoving);

    [Fact]
    public void Settings_round_trip_through_json()
    {
        var profile = new AutopilotProfile();
        profile.Farm.Radius = 33.5f;
        profile.Farm.Priority = TargetPriority.Weakest;
        profile.Sea.Strategy = SeaStrategy.Kite;
        profile.Rule(SupplyKind.Hp).Items.Add("IDName00000001");
        var route = new TradeRoute { Name = "Wine run \"A\"", Rounds = 3, Bribe = BribePolicy.PayUpTo };
        route.Stops.Add(new RouteStop { Port = 1024, Name = "Athens", Orders = { new RouteOrder { Kind = OrderKind.Buy, Goods = "IDName1", Amount = 40, PriceLimit = 90 } } });
        route.Stops.Add(new RouteStop { Port = 1026, Name = "Istanbul", Orders = { new RouteOrder { Kind = OrderKind.DeliverQuest, QuestId = 70101 } } });
        profile.Routes.Add(route);
        profile.Prices.Add(new PriceNote { Port = 1024, Goods = "IDName1", Buy = 55, Sell = 80, At = 12345678901 });
        string json = SettingsJson.Write(profile);
        _output.WriteLine(json);
        AutopilotProfile back = SettingsJson.Read<AutopilotProfile>(json);
        Assert.Equal(33.5f, back.Farm.Radius);
        Assert.Equal(TargetPriority.Weakest, back.Farm.Priority);
        Assert.Equal(SeaStrategy.Kite, back.Sea.Strategy);
        Assert.Equal("IDName00000001", back.Rule(SupplyKind.Hp).Items.Single());
        Assert.Equal(8, back.Supplies.Count);
        TradeRoute r = back.Routes.Single();
        Assert.Equal("Wine run \"A\"", r.Name);
        Assert.Equal(BribePolicy.PayUpTo, r.Bribe);
        Assert.Equal(2, r.Stops.Count);
        Assert.Equal(OrderKind.DeliverQuest, r.Stops[1].Orders.Single().Kind);
        Assert.Equal(90, r.Stops[0].Orders.Single().PriceLimit);
        Assert.Equal(12345678901, back.Prices.Single().At);
        Assert.Empty(r.Check());
        Assert.Contains("A route needs at least two stops.", new TradeRoute().Check());
    }

    /// <summary>A carrying quest (Bring of trade goods) whose giver is its hand-in NPC, and the nearest market of its goods.</summary>
    private (QuestDefinition Quest, AtlasNpc Npc, AtlasNpc Market)? CarryingQuestAndMarket(ClientSession session)
    {
        var book = QuestBook.For(_fixture.Server!.Context.Settings);
        var found = new List<(QuestDefinition, AtlasNpc, AtlasNpc, int)>();
        foreach (QuestDefinition q in book.Quests.Where(session.CarryingQuest))
        {
            AtlasNpc? npc = Atlas.Npcs.FirstOrDefault(n => n.Id == q.ReturnTo);
            if (npc == null || q.Giver != q.ReturnTo || q.Count < 30 || !session.QuestAvailable(q)) continue;
            foreach (AtlasNpc market in Atlas.Shops(ViewId.TradeGoods).Where(m => m.Shop[ViewId.TradeGoods].Contains(q.Item) && !m.Name.Contains("Black Market")))
            {
                List<RouteStep>? route = Atlas.Route(npc.Scene, market.Scene);
                // a plain voyage over the west chart (no battlefield or instance waters on the way)
                if (route != null && route.All(step => Atlas.KindOf(step.Scene) is SceneKind.Offshore or SceneKind.City or SceneKind.Dock or SceneKind.Suburb or SceneKind.Interior || step.Scene == 1000001)
                    && !route.Any(step => Atlas.SeaGrounds.Any(g => g.Scene == step.Scene)))
                    found.Add((q, npc, market, route.Count));
            }
        }
        if (found.Count == 0) return null;
        var best = found.OrderBy(f => f.Item4).ThenBy(f => f.Item1.Count).First();
        return (best.Item1, best.Item2, best.Item3);
    }

    [ClientInstallFact]
    public async Task A_carrying_quest_is_handed_in_over_several_trips()
    {
        using GameClient client = await JoinAsync("itapcarry");
        lock (World.Sync)
        {
            ClientSession s = Session("itapcarry");
            var book = QuestBook.For(_fixture.Server!.Context.Settings);
            QuestDefinition? q = book.Quests.Where(s.CarryingQuest).Where(x => x.Count >= 20 && s.QuestAvailable(x)).OrderBy(x => x.Count).FirstOrDefault();
            Assert.NotNull(q);
            Say($"quest {q!.Id} {q.Name}: {q.Count} x {q.Item}, hand in to {q.ReturnTo}");
            s.StartQuest(q);
            Assert.True(s.GiveItem(q.Item, q.Count / 2), "could not load the first half");
            int money = s.Money;
            s.OnNpcTalked(q.ReturnTo);
            QuestProgress p = s.Character.Quests.Single(x => x.Id == q.Id);
            Assert.Equal(q.Count / 2, p.Delivered);
            Assert.Equal(0, s.Owned(q.Item));
            Assert.Equal(money, s.Money);
            Assert.True(s.QuestActive(q.Id));
            // the second trip: the rest (a few more would pass the starter hold's Loading Capacity, SHIP-10)
            Assert.True(s.GiveItem(q.Item, q.Count - q.Count / 2));
            s.OnNpcTalked(q.ReturnTo);
            Assert.False(s.QuestActive(q.Id));
            Assert.True(s.QuestCompleted(q.Id));
            Assert.Equal(0, s.Owned(q.Item));
            Assert.Equal(money + q.Gold, s.Money);
        }
    }

    [ClientInstallFact]
    public async Task Auto_farm_fights_monsters_around_the_spot_and_drinks_potions()
    {
        using GameClient client = await JoinAsync("itapfarm");
        // the land scene with the weakest monsters that has a few of them
        int scene = Atlas.Monsters.Where(m => !WorldAtlas.IsSeaKind(Atlas.KindOf(m.Scene)) && m.Level <= 3)
            .GroupBy(m => m.Scene).Where(g => g.Count() >= 3).OrderBy(g => g.Min(m => m.Level)).Select(g => g.Key).First();
        AtlasMonster spawn = Atlas.Monsters.Where(m => m.Scene == scene).OrderBy(m => m.Level).First();
        Say($"farming in {Atlas.NameOf(scene)} ({scene}) near {spawn.Name} level {spawn.Level} at ({spawn.X:F0}, {spawn.Z:F0})");
        await GoAsync(client, scene);
        string heal;
        lock (World.Sync)
        {
            ClientSession s = Session("itapfarm");
            heal = _fixture.Server!.Context.Data.Items.Goods.Where(g => g.Value.Heal > 0).OrderBy(g => g.Value.Heal).Select(g => g.Key)
                .First(name => s.GiveItem(name, 5));
            s.GainSkillExperience(s.FightingSkill(), 20000);
            s.SetHp(s.MaxHp * 30 / 100);
        }
        using PlayerAutopilot pilot = Autopilot(client);
        pilot.Profile.Farm.Radius = 80f;
        pilot.Profile.Farm.LevelsAbove = 99;
        pilot.Profile.Farm.Rest = false;
        pilot.Profile.Farm.Flee = false;
        pilot.Profile.Rule(SupplyKind.Hp).Items.Add(heal);
        // walk to the monsters first, then farm from there
        pilot.Context.Nav.GoTo(spawn.X, spawn.Z, 4f);
        await DriveAsync(client, pilot, () => pilot.Context.Nav.Update() != OpenVCO.Bots.Navigation.NavStatus.Moving, TimeSpan.FromSeconds(60));
        Assert.True(pilot.StartFarm(), pilot.LastEnd);
        bool ok = await DriveAsync(client, pilot, () => pilot.Farm.Kills >= 2 || pilot.Mode == AutopilotMode.Off, TimeSpan.FromSeconds(150));
        Say($"farm: {pilot.Farm.Kills} kills, status '{pilot.Status}', end '{pilot.LastEnd}', supplies used {pilot.Supplies.Used} ({pilot.Supplies.LastUsed})");
        Assert.True(ok && pilot.Farm.Kills >= 2, $"only {pilot.Farm.Kills} kills: {pilot.Status} / {pilot.LastEnd}");
        Assert.True(pilot.Supplies.Used >= 1, "no potion was used at 30 % HP");
        pilot.Stop();
        Assert.Equal(AutopilotMode.Off, pilot.Mode);
    }

    [ClientInstallFact]
    public async Task Auto_farm_pauses_when_the_player_takes_the_wheel_and_resumes_at_its_spot()
    {
        using GameClient client = await JoinAsync("itapfarmpause");
        int scene = Atlas.Monsters.Where(m => !WorldAtlas.IsSeaKind(Atlas.KindOf(m.Scene)) && m.Level <= 3)
            .GroupBy(m => m.Scene).Where(g => g.Count() >= 3).OrderBy(g => g.Min(m => m.Level)).Select(g => g.Key).First();
        AtlasMonster spawn = Atlas.Monsters.Where(m => m.Scene == scene).OrderBy(m => m.Level).First();
        await GoAsync(client, scene);
        lock (World.Sync)
        {
            ClientSession s = Session("itapfarmpause");
            s.GainSkillExperience(s.FightingSkill(), 20000);
        }
        using PlayerAutopilot pilot = Autopilot(client);
        pilot.Profile.Farm.Radius = 40f;
        pilot.Profile.Farm.LevelsAbove = 99;
        pilot.Profile.Farm.Rest = false;
        pilot.Profile.Farm.Flee = false;
        Assert.False(pilot.Pause(), "nothing runs: nothing to pause");
        pilot.Context.Nav.GoTo(spawn.X, spawn.Z, 4f);
        await DriveAsync(client, pilot, () => pilot.Context.Nav.Update() != OpenVCO.Bots.Navigation.NavStatus.Moving, TimeSpan.FromSeconds(60));
        Assert.True(pilot.StartFarm(), pilot.LastEnd);
        (float X, float Z) anchor = pilot.Farm.Anchor;
        bool fought = await DriveAsync(client, pilot, () => pilot.Farm.Kills >= 1 || pilot.Mode == AutopilotMode.Off, TimeSpan.FromSeconds(150));
        Assert.True(fought && pilot.Farm.Kills >= 1, $"no kill before the pause: {pilot.Status} / {pilot.LastEnd}");
        int kills = pilot.Farm.Kills;

        // the player takes the wheel: the farm pauses, keeps its mode, spot and count, and does not tick
        Assert.True(pilot.Pause("you took the wheel"));
        Assert.False(pilot.Pause(), "paused twice");
        Assert.True(pilot.Paused);
        Assert.Equal(AutopilotMode.Farm, pilot.Mode);
        Assert.Equal("you took the wheel", pilot.PauseReason);
        string pausedStatus = pilot.Status;
        // ... and walks off, away from the farming spot (the first way that leads more than 20 m off)
        float far = 0;
        foreach ((float dx, float dz) in new[] { (30f, 0f), (-30f, 0f), (0f, 30f), (0f, -30f), (22f, 22f), (-22f, -22f) })
        {
            pilot.Context.Nav.GoTo(anchor.X + dx, anchor.Z + dz, 3f);
            await DriveAsync(client, pilot, () => pilot.Context.Nav.Update() != OpenVCO.Bots.Navigation.NavStatus.Moving, TimeSpan.FromSeconds(40));
            far = pilot.Context.See.DistanceTo(anchor.X, anchor.Z);
            if (far > 20f) break;
        }
        Say($"paused {far:F0} m from the spot, status '{pilot.Status}'");
        Assert.True(far > 20f, $"could not walk away from the spot ({far:F0} m)");
        Assert.True(pilot.Paused);
        Assert.Equal(pausedStatus, pilot.Status);
        Assert.Equal(anchor, pilot.Farm.Anchor);

        // Play: back to the same spot, the kill count goes on from where it was
        Assert.True(pilot.Resume());
        Assert.False(pilot.Paused);
        Assert.False(pilot.Resume(), "resumed twice");
        var statuses = new HashSet<string>();
        bool back = await DriveAsync(client, pilot, () =>
        {
            statuses.Add(pilot.Status);
            return pilot.Context.See.DistanceTo(anchor.X, anchor.Z) < 15f || pilot.Farm.Kills > kills || pilot.Mode == AutopilotMode.Off;
        }, TimeSpan.FromSeconds(90));
        Say($"resumed: {pilot.Context.See.DistanceTo(anchor.X, anchor.Z):F0} m from the spot, statuses {string.Join(" | ", statuses)}");
        Assert.True(back && pilot.Mode == AutopilotMode.Farm, $"did not go back to the spot: {pilot.Status} / {pilot.LastEnd}");
        Assert.Equal(anchor, pilot.Farm.Anchor);
        bool more = await DriveAsync(client, pilot, () => pilot.Farm.Kills > kills || pilot.Mode == AutopilotMode.Off, TimeSpan.FromSeconds(150));
        Assert.True(more && pilot.Farm.Kills > kills, $"no kill after Play: {pilot.Farm.Kills} (was {kills}): {pilot.Status} / {pilot.LastEnd}");

        // X while paused ends it for good
        Assert.True(pilot.Pause());
        pilot.Stop("Auto farm stopped");
        Assert.False(pilot.Paused);
        Assert.Equal(AutopilotMode.Off, pilot.Mode);
        Assert.False(pilot.Resume());
    }

    [ClientInstallFact]
    public async Task Sea_auto_battle_refuses_the_bribe_and_fights_the_pirates()
    {
        using GameClient client = await JoinAsync("itapsea");
        client.Say("/money 100000");
        await GoAsync(client, 1024003, ship: true);
        lock (World.Sync) Session("itapsea").GainSkillExperience("SKILL_SEABATTLE", 50000);
        using PlayerAutopilot pilot = Autopilot(client);
        pilot.Profile.Sea.Bribe = BribePolicy.Fight;
        pilot.Profile.Sea.Strategy = SeaStrategy.Broadside;
        pilot.Profile.Sea.HuntRadius = 0; // only fight what attacks
        pilot.Profile.Sea.RetreatHull = 5;
        Assert.True(pilot.StartSeaBattle(), pilot.LastEnd);
        await DriveAsync(client, pilot, () => false, TimeSpan.FromSeconds(1));
        client.Say("/encounter");
        bool fired = await DriveAsync(client, pilot, () => pilot.SeaBattle.Broadsides >= 3 || pilot.Mode == AutopilotMode.Off, TimeSpan.FromSeconds(120));
        Say($"sea: {pilot.SeaBattle.Broadsides} broadsides, {pilot.SeaBattle.Sinkings} sunk, status '{pilot.Status}', end '{pilot.LastEnd}', last event {pilot.Watch.LastEvent}");
        Assert.True(fired && pilot.SeaBattle.Broadsides >= 3, $"{pilot.SeaBattle.Broadsides} broadsides: {pilot.Status} / {pilot.LastEnd}");
        Assert.Equal(0, pilot.Watch.BribeDemand);
        pilot.Stop();
    }

    [ClientInstallFact]
    public async Task Sea_auto_battle_with_the_boarding_strategy_closes_in_and_throws_the_grappling_hooks()
    {
        using GameClient client = await JoinAsync("itapboard");
        int boarded = 0;
        client.SystemMessageReceived += m => { if (m.Text.Contains("Grappling hooks fly", StringComparison.Ordinal) || m.Text.StartsWith("Boarding:", StringComparison.Ordinal)) boarded++; };
        client.Say("/money 100000");
        await GoAsync(client, 1024003, ship: true);
        lock (World.Sync)
        {
            ClientSession s = Session("itapboard");
            s.GainSkillExperience("SKILL_SEABATTLE", 50000);
            s.Character.UniqueSkills.Add(new UniqueSkillEntry { Key = "US_HOOK", Level = 1 });
            s.Character.ShipHook = "IDName00003584"; // a grappling hook (generated items.json GoodsType Hook)
            s.SendSkillState();
        }
        using PlayerAutopilot pilot = Autopilot(client);
        pilot.Profile.Sea.Bribe = BribePolicy.Fight;
        pilot.Profile.Sea.Strategy = SeaStrategy.Boarding;
        pilot.Profile.Sea.BoardMinCrew = 0;
        pilot.Profile.Sea.HuntRadius = 0;
        pilot.Profile.Sea.RetreatHull = 5;
        pilot.Profile.Sea.RetreatSailors = 0;
        Assert.True(pilot.StartSeaBattle(), pilot.LastEnd);
        await DriveAsync(client, pilot, () => false, TimeSpan.FromSeconds(1));
        client.Say("/encounter");
        bool ok = await DriveAsync(client, pilot, () => boarded > 0 || pilot.Mode == AutopilotMode.Off, TimeSpan.FromSeconds(150));
        Say($"sea: {pilot.SeaBattle.Boardings} grapples, {pilot.SeaBattle.Broadsides} broadsides, {boarded} boarding messages, status '{pilot.Status}', end '{pilot.LastEnd}'");
        Assert.True(ok && boarded > 0, $"no boarding: {pilot.Status} / {pilot.LastEnd}");
        pilot.Stop();
    }

    [ClientInstallFact]
    public async Task A_quest_route_buys_and_delivers_a_carrying_quest_over_two_rounds()
    {
        using GameClient client = await JoinAsync("itapqroute");
        client.Say("/money 200000");
        (QuestDefinition Quest, AtlasNpc Npc, AtlasNpc Market)? found;
        lock (World.Sync)
        {
            ClientSession s = Session("itapqroute");
            // the Merchant Guild's goods tasks have a profession level since a3ffc00 (71801 Delicious Orange Juice: 13)
            s.SetVocationLevel(15);
            found = CarryingQuestAndMarket(s);
        }
        Assert.True(found != null, "no carrying quest with a reachable market for its goods");
        (QuestDefinition q, AtlasNpc npc, AtlasNpc market) = found!.Value;
        Say($"quest {q.Id} {q.Name}: {q.Count} x {q.Item} at {npc} (market {market}, route {string.Join(" > ", Atlas.Route(npc.Scene, market.Scene)!.Select(s => s.Scene))})");
        await GoAsync(client, npc.Scene);
        using PlayerAutopilot pilot = Autopilot(client);
        // round 1: take the quest here, buy 10 at the market, hand them in here; round 2: 10 more
        var route = new TradeRoute { Name = "quest run", Rounds = 2, SilverReserve = 0, RepairBelow = 0, Bribe = BribePolicy.Pay };
        route.Stops.Add(new RouteStop { Port = WorldAtlas.PortOf(npc.Scene), Name = "quest NPC", Orders =
        {
            new RouteOrder { Kind = OrderKind.DeliverQuest, QuestId = q.Id },
            new RouteOrder { Kind = OrderKind.AcceptQuest, QuestId = q.Id },
        } });
        route.Stops.Add(new RouteStop { Port = WorldAtlas.PortOf(market.Scene), Name = "market", Orders = { new RouteOrder { Kind = OrderKind.BuyForQuest, QuestId = q.Id, Amount = 10 } } });
        Assert.True(pilot.StartRoute(route), pilot.LastEnd);
        // four world-map legs of 5-8 min each since the high-seas pace of d71d216 (about 35 min of game time for both rounds),
        // sailed on a game clock running 20 times faster
        bool done;
        using (ClockGear gear = Cruise(pilot)) done = await DriveAsync(client, pilot, () => pilot.Mode == AutopilotMode.Off, TimeSpan.FromSeconds(3000), gear);
        foreach (string line in pilot.Route.Journal) Say("journal: " + line);
        Assert.True(done, $"route still running: {pilot.Status}");
        Assert.StartsWith("Route done", pilot.LastEnd);
        lock (World.Sync)
        {
            ClientSession s = Session("itapqroute");
            QuestProgress? p = s.Character.Quests.SingleOrDefault(x => x.Id == q.Id);
            Assert.NotNull(p);
            Assert.Equal(20, p!.Delivered);
            Assert.Equal(0, s.Owned(q.Item));
        }
    }

    [ClientInstallFact]
    public async Task A_trade_route_buys_in_Athens_sails_and_sells_in_Istanbul()
    {
        using GameClient client = await JoinAsync("itaproute");
        client.Say("/money 100000");
        await GoAsync(client, 1024001);
        AtlasNpc athens = Atlas.Shops(ViewId.TradeGoods, 1024).First();
        AtlasNpc istanbul = Atlas.Shops(ViewId.TradeGoods, 1026).First();
        string goods = athens.Shop[ViewId.TradeGoods].First(g => !istanbul.Shop[ViewId.TradeGoods].Contains(g));
        Say($"carrying {goods} from {athens} to {istanbul}");
        using PlayerAutopilot pilot = Autopilot(client);
        // a game day for the crew (48 meals of one provision): more than the 30 a new character carries, so a stop restocks
        pilot.Route.ProvisionDays = 1;
        int provisionsBefore = pilot.Context.See.CountOf(TradeRouteBehaviour.ProvisionItem);
        var route = new TradeRoute { Name = "Athens - Istanbul", Rounds = 1, Bribe = BribePolicy.Pay, SilverReserve = 1000 };
        route.Stops.Add(new RouteStop { Port = 1024, Name = "Athens", Orders = { new RouteOrder { Kind = OrderKind.Buy, Goods = goods, Amount = 10 } } });
        route.Stops.Add(new RouteStop { Port = 1026, Name = "Istanbul", Orders = { new RouteOrder { Kind = OrderKind.Sell, Goods = goods } } });
        Assert.True(pilot.StartRoute(route), pilot.LastEnd);
        bool done;
        using (ClockGear gear = Cruise(pilot)) done = await DriveAsync(client, pilot, () => pilot.Mode == AutopilotMode.Off, TimeSpan.FromSeconds(900), gear);
        foreach (string line in pilot.Route.Journal) Say("journal: " + line);
        Assert.True(done, $"route still running: {pilot.Status} (scene {client.World.SceneId})");
        Assert.StartsWith("Route done", pilot.LastEnd);
        Assert.Contains(pilot.Route.Journal, line => line.StartsWith("sold ", StringComparison.Ordinal) && line.Contains(goods));
        Assert.NotNull(pilot.Prices.Get(1024, goods));
        Assert.True(pilot.Prices.Get(1026, goods)?.Sell > 0, "no sale price noted in Istanbul");
        Assert.Contains(pilot.Route.Journal, line => line.StartsWith("bought ", StringComparison.Ordinal) && line.Contains("provisions"));
        Assert.True(pilot.Context.See.CountOf(TradeRouteBehaviour.ProvisionItem) > provisionsBefore, "no provisions bought");
    }

    [Fact]
    public void Saved_routes_find_the_New_World_port_they_were_made_for()
    {
        // as saved before 2026-12-27: the scene group for all six, the chosen port only in the name
        const string old = "{\"Routes\":[{\"Name\":\"West\",\"Stops\":[{\"Port\":1603,\"Name\":\"Cruz\"},{\"Port\":1603,\"Name\":\"San Diego\"},"
            + "{\"Port\":1603,\"Name\":\"?\"},{\"Port\":1024,\"Name\":\"Athens\"}]}],\"Prices\":[{\"Port\":1603,\"Goods\":\"IDName1\",\"Buy\":5},{\"Port\":1024,\"Goods\":\"IDName1\",\"Buy\":6}]}";
        AutopilotProfile profile = SettingsJson.Read<AutopilotProfile>(old);
        profile.Upgrade();
        Assert.Equal([1603002, 1603012, 1603002, 1024], profile.Routes.Single().Stops.Select(s => s.Port));
        Assert.Equal(1024, profile.Prices.Single().Port);
        AutopilotProfile back = SettingsJson.Read<AutopilotProfile>(SettingsJson.Write(profile));
        back.Upgrade();
        Assert.Equal([1603002, 1603012, 1603002, 1024], back.Routes.Single().Stops.Select(s => s.Port));
    }

    [ClientInstallFact]
    public void The_autopilot_tells_the_six_New_World_ports_apart()
    {
        foreach ((int scene, string place) in new[] { (1603001, "Seward"), (1603002, "Cruz"), (1603003, "Salinas"), (1603004, "Magellan Supply Station"),
                     (1603011, "San Francisco"), (1603012, "San Diego") })
        {
            int port = WorldAtlas.PortOf(scene);
            Assert.Equal(place, Atlas.MarketOf(port)?.Place);
            Assert.All(Atlas.Shops(ViewId.TradeGoods, port), n => Assert.Equal(scene, n.Scene));
            Assert.NotEmpty(Atlas.Shops(ViewId.TradeGoods, port));
            // a stop made before the update is saved under the name the ports have on the chart
            OpenVCO.Bots.Navigation.PortDestination chart = OpenVCO.Bots.Navigation.PortDirectory.Build(Atlas).Single(p => p.DockScene == scene);
            var stop = new RouteStop { Port = WorldAtlas.NewWorldGroup, Name = chart.Name };
            stop.Upgrade();
            Assert.Equal(port, stop.Port);
        }
        Assert.Equal(1024, WorldAtlas.PortOf(1024002));
    }

    [ClientInstallFact]
    public async Task A_trade_route_saved_before_goes_from_Seward_to_San_Francisco()
    {
        using GameClient client = await JoinAsync("itapnewworld");
        client.Say("/money 100000");
        lock (World.Sync) Session("itapnewworld").Character.UniqueSkills.Add(new UniqueSkillEntry { Key = "US_TRADE", Level = 12 }); // buys goods of any level
        await GoAsync(client, 1603001);
        AtlasNpc seward = Atlas.Shops(ViewId.TradeGoods, 1603001).First(), francisco = Atlas.Shops(ViewId.TradeGoods, 1603011).First();
        string goods = seward.Shop[ViewId.TradeGoods].First(g => !francisco.Shop[ViewId.TradeGoods].Contains(g));
        using PlayerAutopilot pilot = Autopilot(client);
        var route = new TradeRoute { Name = "West coast", Rounds = 1, Bribe = BribePolicy.Pay, SilverReserve = 1000 };
        route.Stops.Add(new RouteStop { Port = 1603, Name = "Seward", Orders = { new RouteOrder { Kind = OrderKind.Buy, Goods = goods, Amount = 5 } } });
        route.Stops.Add(new RouteStop { Port = 1603, Name = "San Francisco", Orders = { new RouteOrder { Kind = OrderKind.Sell, Goods = goods } } });
        Assert.True(pilot.StartRoute(route), pilot.LastEnd);
        bool done;
        // the voyage alone takes 9 to 13 minutes of the game, by wind and encounters
        using (ClockGear gear = Cruise(pilot)) done = await DriveAsync(client, pilot, () => pilot.Mode == AutopilotMode.Off, TimeSpan.FromSeconds(1500), gear);
        foreach (string line in pilot.Route.Journal) Say("journal: " + line);
        Assert.True(done, $"route still running: {pilot.Status} (scene {client.World.SceneId})");
        Assert.StartsWith("Route done", pilot.LastEnd);
        Assert.Contains(pilot.Route.Journal, line => line.StartsWith("sold ", StringComparison.Ordinal) && line.Contains(goods));
        Assert.NotNull(pilot.Prices.Get(1603001, goods));
        Assert.True(pilot.Prices.Get(1603011, goods)?.Sell > 0, "not sold in San Francisco");
    }

    /// <summary>
    /// The game's own auto battle on the world map: a peaceful merchant is never prey, however wide the hunt radius; a pirate
    /// and a bounty target beside it are; and once a battle that moved off the world map is over and the captain is back on it,
    /// the auto battle stops instead of turning on the traffic (a7c220 / coordinator 2026-12-27).
    /// </summary>
    [ClientInstallFact]
    public async Task Sea_auto_battle_hunts_pirates_and_bounty_targets_but_never_peaceful_traffic_and_stops_when_its_battle_is_over()
    {
        using GameClient client = await JoinAsync("itapnotraffic");
        await GoAsync(client, 1024003, ship: true);
        await GoAsync(client, 1000001, ship: true);
        SeaWorld sea = SeaWorld.Of(_fixture.Server!.Context);
        ClientSession session = Session("itapnotraffic");
        SeaNpcState merchant;
        lock (World.Sync)
        {
            // open water away from the world map's pirate flagships and bosses, a peaceful trading ship beside him
            session.TeleportTo(0f, 300f);
            (float x, float z) = session.Mover!.Now();
            SeaNpcDefinition trader = SeaContent.Pirate(sea.Combat, 979_300, 1000001, sea.Combat.OpenSeaPrefix, 1, "Raiding", x + 30f, z, "Test Trader");
            trader.Traffic = "Merchant";
            trader.TrafficHostile = false;
            trader.Transient = true;
            trader.RespawnSeconds = 0;
            merchant = sea.Spawn(trader);
            Assert.True(SeaWorld.IsTraffic(trader) && !SeaWorld.TrafficHostileTo(trader, session));
            Assert.False(session.HostileToMe(trader));
        }
        await client.PumpUntilAsync(() => false, TimeSpan.FromSeconds(1));
        using PlayerAutopilot pilot = Autopilot(client);
        pilot.Profile.Sea.Bribe = BribePolicy.Fight;
        pilot.Profile.Sea.Strategy = SeaStrategy.Broadside;
        pilot.Profile.Sea.HuntRadius = 150;
        pilot.Profile.Sea.LevelsAbove = 200;
        pilot.Profile.Sea.AvoidStronger = false; // the world map's famous captains sail by: running from them is not the point here
        var targets = new HashSet<int>();
        Assert.True(pilot.StartSeaBattle(), pilot.LastEnd);
        await DriveAsync(client, pilot, () => { targets.Add(pilot.SeaBattle.Target); return pilot.Mode == AutopilotMode.Off; }, TimeSpan.FromSeconds(20));
        Say($"world map: scene {client.World.SceneId}, targets {string.Join(",", targets)}, status '{pilot.Status}', merchant {merchant.Definition.Id}");
        Assert.DoesNotContain(merchant.Definition.Id, targets);

        // a pirate beside the merchant is prey: a wild pirate, then one of his bounty targets
        foreach (bool bounty in new[] { false, true })
        {
            if (pilot.Mode == AutopilotMode.Off) Assert.True(pilot.StartSeaBattle(), pilot.LastEnd);
            SeaNpcState pirate;
            lock (World.Sync)
            {
                (float x, float z) = session.Mover!.Now();
                SeaNpcDefinition definition = SeaContent.Pirate(sea.Combat, bounty ? 0 : 979_301, 1000001, sea.Combat.OpenSeaPrefix, 1, "Raiding", x - 40f, z);
                definition.Transient = true;
                definition.RespawnSeconds = 0;
                pirate = bounty ? sea.SpawnBounty(definition, session) : sea.Spawn(definition);
                Assert.True(session.HostileToMe(definition));
            }
            bool hunted = await DriveAsync(client, pilot, () => { targets.Add(pilot.SeaBattle.Target); return pilot.SeaBattle.Target == pirate.Definition.Id || client.World.SceneId != 1000001; }, TimeSpan.FromSeconds(40));
            Say($"{(bounty ? "bounty target" : "pirate")}: target {pilot.SeaBattle.Target} (pirate {pirate.Definition.Id}), scene {client.World.SceneId}, status '{pilot.Status}'");
            Assert.True(hunted, $"the {(bounty ? "bounty target" : "pirate")} was not hunted: {pilot.Status} / {pilot.LastEnd}");
            if (client.World.SceneId != 1000001)
            {
                lock (World.Sync) sea.LeaveOpenSeaBattle(session, clear: true);
                await DriveAsync(client, pilot, () => client.World.SceneId == 1000001, TimeSpan.FromSeconds(20));
            }
            lock (World.Sync) if (!pirate.Gone) sea.Despawn(pirate.Definition.Id);
            pilot.Stop();
            await client.PumpUntilAsync(() => false, TimeSpan.FromSeconds(1));
        }

        // a fight moves off the world map; when it is over and he is back on the map, the auto battle ends
        Assert.True(pilot.StartSeaBattle(), pilot.LastEnd);
        client.Say("/skill SKILL_SEABATTLE 1");
        client.Say("/encounter");
        Assert.True(await DriveAsync(client, pilot, () => client.World.SceneId != 1000001, TimeSpan.FromSeconds(40)), $"no encounter: {pilot.Status}");
        lock (World.Sync) sea.LeaveOpenSeaBattle(session, clear: true);
        Assert.True(await DriveAsync(client, pilot, () => pilot.Mode == AutopilotMode.Off, TimeSpan.FromSeconds(40)), $"still on: {pilot.Status}");
        Say($"back: scene {client.World.SceneId}, end '{pilot.LastEnd}'");
        Assert.Equal(1000001, client.World.SceneId);
        Assert.Contains("battle is over", pilot.LastEnd);
        Assert.DoesNotContain(merchant.Definition.Id, targets);
    }
}
