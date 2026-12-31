using System.Text;
using OpenVCO.Bots.Autopilot;
using OpenVCO.Bots.Behaviours;
using OpenVCO.Bots.Knowledge;
using OpenVCO.Bots.Navigation;
using OpenVCO.Bots.Perception;
using OpenVCO.Client;
using OpenVCO.Formats.I18n;
using OpenVCO.Protocol;
using VoyageCentury.Core.Data;
using VoyageCentury.Core.Protocol;
using VoyageCentury.Core.Sessions;
using Xunit;
using Xunit.Abstractions;

namespace OpenVCO.Integration.Tests;

/// <summary>What the player's client does with the server's lines and answers when he does not play in English: a trade route takes and
/// hands in a task, a request to trade reaches the captain who made it, a whisper is no attack.</summary>
[Collection("server")]
public sealed class ServerWordsRouteTests(ServerFixture fixture, ITestOutputHelper output)
{
    private static readonly TimeSpan Wait = TimeSpan.FromSeconds(10);
    private static readonly Lazy<WorldAtlas> LazyAtlas = new(() => WorldAtlas.Load(Path.Combine(TestEnvironment.RepositoryRoot, "data", "game"),
        OpenVCO.Formats.ClientVersion.GeneratedFolderName(OpenVCO.Formats.ClientVersion.Detect(TestEnvironment.ClientPath))));

    private static WorldAtlas Atlas => LazyAtlas.Value;
    private World World => fixture.Server!.Context.World;

    private void Say(string line)
    {
        try { output.WriteLine($"{GameClock.Now:HH:mm:ss.f} {line}"); } catch (InvalidOperationException) { }
    }

    private T OnServer<T>(Func<T> read)
    {
        lock (World.Sync) return read();
    }

    private T On<T>(string name, Func<ClientSession, T> read)
    {
        lock (World.Sync) return read(World.Sessions.Single(s => s.Name == name));
    }

    /// <summary>Translation to English, as the game client makes it (Loc.ToEnglish).</summary>
    private static Func<string, string> BackToEnglish(string language)
    {
        var back = new Translator(language) { FromParts = false, ToEnglish = true };
        foreach (string name in new[] { "client-ui", "names", "system" })
        {
            var inverted = new Dictionary<string, string>(StringComparer.Ordinal);
            foreach ((string english, string own) in FlatJson.Parse(File.ReadAllText(Path.Combine(TestEnvironment.RepositoryRoot, "data", "i18n", language, name + ".json"), Encoding.UTF8)))
                if (own.Length > 0 && own != english) inverted.TryAdd(own, english);
            back.AddTable(inverted);
        }
        // the game reads UTF-8 lines as such (WireText.DecodeUtf8, one switch for the process, which hosts the server too)
        return text => back.TryTranslate(WireText.Decode(text), out string english) ? english : text;
    }

    private async Task<GameClient> JoinAsync(string name, string language)
    {
        var client = new GameClient(new GameClientOptions { Host = "127.0.0.1", ListPort = fixture.Server!.ListPort, Account = name, Password = "secret", Language = language });
        if (language != "en") client.ToEnglish = BackToEnglish(language);
        await client.JoinAsync(name);
        Assert.True(await client.PumpUntilAsync(() => client.World.Self.MoveCount > 0 && client.World.Views.Count > 0, Wait), "not in the world");
        return client;
    }

    private static async Task<bool> DriveAsync(GameClient client, PlayerAutopilot pilot, Func<bool> until, double gameSeconds)
    {
        DateTime end = GameClock.UtcNow.AddSeconds(gameSeconds);
        while (GameClock.UtcNow < end)
        {
            client.Pump();
            pilot.Tick();
            if (until()) return true;
            await Task.Delay(15);
        }
        return until();
    }

    /// <summary>The numbers of the marks are the ones in the dialogue; an older client reads the four columns it knows where they were.</summary>
    [Fact]
    public void The_number_of_a_task_stands_after_the_columns_an_older_client_reads()
        => Assert.Equal(["Npc", "Quest", "State", "Name", "Option"], ProgressTables.QuestOffers.Columns.Select(c => c.Name));

    [ClientInstallTheory]
    [InlineData("de", false)]
    [InlineData("tr", false)]
    [InlineData("zh", false)]
    [InlineData("en", true)]   // a server from before 2026-12-30 sends no number: the title is looked for
    public async Task A_route_takes_a_task_and_hands_its_goods_in(string language, bool olderServer)
    {
        string name = "itwords" + language;
        using GameClient client = await JoinAsync(name, language);
        (QuestDefinition Quest, AtlasNpc Npc) found = On(name, s =>
        {
            s.SetVocationLevel(15);
            return QuestBook.For(fixture.Server!.Context.Settings).Quests
                .Where(q => s.CarryingQuest(q) && q.Giver == q.ReturnTo && q.Count >= 30 && s.QuestAvailable(q))
                .Select(q => (q, Atlas.Npcs.FirstOrDefault(n => n.Id == q.ReturnTo)!)).First(f => f.Item2 != null && Atlas.KindOf(f.Item2.Scene) is SceneKind.City or SceneKind.Dock);
        });
        (QuestDefinition q, AtlasNpc npc) = found;
        Say($"{language}: {q.Id} {q.Name}, {q.Count} x {q.Item} at {npc}");
        client.Say("/money 100000");
        client.Say("/go " + npc.Scene);
        Assert.True(await client.PumpUntilAsync(() => client.World.SceneId == npc.Scene && client.World.Self.MoveCount > 0, Wait), "did not get there");
        await client.PumpUntilAsync(() => false, TimeSpan.FromMilliseconds(500));
        QuestMark mark = QuestMarks.From(client)!.Single(m => m.Quest == q.Id && m.Npc == npc.Id && m.State == QuestMarks.Available);
        Assert.True(mark.Option > 0);
        void Older()
        {
            if (!olderServer) return;
            List<object[]> rows = client.World.Table(QuestMarks.Table)!.Rows;
            for (int i = 0; i < rows.Count; i++) if (rows[i].Length > 4) rows[i] = rows[i].Take(4).ToArray();
        }
        Older();
        if (olderServer) Assert.Equal(0, QuestMarks.From(client)!.First(m => m.Quest == q.Id).Option);

        using var pilot = new PlayerAutopilot(client, Atlas, TestEnvironment.ClientPath, Say, seed: 11);
        TradeRoute Route(OrderKind kind)
        {
            var route = new TradeRoute { Name = "words", Rounds = 1, RepairBelow = 0, Bribe = BribePolicy.Pay };
            route.Stops.Add(new RouteStop { Port = WorldAtlas.PortOf(npc.Scene), Name = "giver", Orders = { new RouteOrder { Kind = kind, QuestId = q.Id } } });
            route.Stops.Add(new RouteStop { Port = WorldAtlas.PortOf(npc.Scene) == 1026 ? 1024 : 1026, Name = "next", Orders = { new RouteOrder { Kind = OrderKind.Sell, Goods = "IDName00003428" } } });
            return route;
        }
        using IDisposable faster = GameClock.Faster(5);
        Assert.True(pilot.StartRoute(Route(OrderKind.AcceptQuest)), pilot.LastEnd);
        Assert.True(await DriveAsync(client, pilot, () => { Older(); return On(name, s => s.QuestActive(q.Id)); }, 240),
            $"{language}: task not taken: {pilot.Status}, {pilot.LastEnd}\n" + string.Join("\n", pilot.Route.Journal));
        pilot.Stop();

        Assert.True(On(name, s => s.GiveItem(q.Item, 10)), "no room for the goods");
        await client.PumpUntilAsync(() => false, TimeSpan.FromMilliseconds(500));
        Assert.True(pilot.StartRoute(Route(OrderKind.DeliverQuest)), pilot.LastEnd);
        Assert.True(await DriveAsync(client, pilot, () => On(name, s => s.Character.Quests.Single(p => p.Id == q.Id).Delivered == 10), 240),
            $"{language}: goods not handed in: {pilot.Status}, {pilot.LastEnd}\n" + string.Join("\n", pilot.Route.Journal));
        pilot.Stop();
    }

    /// <summary>The yard's repair is chosen by its number.</summary>
    [ClientInstallFact]
    public async Task A_route_has_the_ship_repaired_without_a_word_of_English()
    {
        const string name = "itwordsfix";
        using GameClient client = await JoinAsync(name, "tr");
        client.ToEnglish = null;
        client.Say("/money 100000");
        client.Say("/go 1024002");
        Assert.True(await client.PumpUntilAsync(() => client.World.SceneId == 1024002 && client.World.Self.MoveCount > 0, Wait), "did not get there");
        On(name, s => { s.SetShipHull(s.ShipHullMax * 3 / 10); return true; });
        await client.PumpUntilAsync(() => false, TimeSpan.FromSeconds(1));
        using var pilot = new PlayerAutopilot(client, Atlas, TestEnvironment.ClientPath, Say, seed: 11);
        var route = new TradeRoute { Name = "worn", Rounds = 1, Bribe = BribePolicy.Pay };
        foreach ((int port, string town) in new[] { (1024, "Athens"), (1026, "Istanbul") }) route.Stops.Add(new RouteStop { Port = port, Name = town });
        Assert.True(pilot.StartRoute(route), pilot.LastEnd);
        using IDisposable faster = GameClock.Faster(5);
        Assert.True(await DriveAsync(client, pilot, () => On(name, s => s.ShipHull == s.ShipHullMax), 300), $"not repaired: {pilot.Status}, {pilot.LastEnd}");
    }

    /// <summary>The Shipyard Boss's "Sail off" has a number of his own: it was known by its English text only, so that after a repair, with
    /// him nearer than the Docker, the route never left the port (Codex, 2026-12-30, in German).</summary>
    [ClientInstallTheory]
    [InlineData("en")]
    [InlineData("de")]
    [InlineData("fr")]
    [InlineData("es")]
    [InlineData("tr")]
    [InlineData("zh")]
    public async Task After_the_repair_the_route_sails_and_trades_in_the_next_port(string language)
    {
        string name = "itwyard" + language;
        using GameClient client = await JoinAsync(name, language);
        client.Command("Talk window new");   // as the game client does
        client.Say("/money 100000");
        client.Say("/go 1024002");
        Assert.True(await client.PumpUntilAsync(() => client.World.SceneId == 1024002 && client.World.Self.MoveCount > 0, Wait), "did not get there");
        On(name, s => { s.SetShipHull(s.ShipHullMax * 3 / 10); return true; });
        await client.PumpUntilAsync(() => false, TimeSpan.FromSeconds(1));
        AtlasNpc yard = Atlas.NpcsIn(1024002).First(n => n.Shop.ContainsKey(ViewId.Shipyard));
        AtlasNpc trader = Atlas.Shops(ViewId.TradeGoods, 1026).First();
        string goods = trader.Shop[ViewId.TradeGoods].First();
        int lastTalk = 0, questions = 0;
        client.DialogueOpened += page => { if (client.World.SceneId == 1024002) lastTalk = page.ObjectId; };
        client.ScriptReceived += script => { if (script.Text.StartsWith("RepairShipInfo", StringComparison.Ordinal)) questions++; };

        using var pilot = new PlayerAutopilot(client, Atlas, TestEnvironment.ClientPath, Say, seed: 11);
        pilot.Route.ProvisionDays = 0;   // from the yard straight to sea: he stays the nearest who sails
        var route = new TradeRoute { Name = "yard", Rounds = 1, Bribe = BribePolicy.Pay };
        route.Stops.Add(new RouteStop { Port = 1024, Name = "Athens" });
        route.Stops.Add(new RouteStop { Port = 1026, Name = "Istanbul", Orders = { new RouteOrder { Kind = OrderKind.Buy, Goods = goods, Amount = 1 } } });
        Assert.True(pilot.StartRoute(route), pilot.LastEnd);
        using (ClockGear gear = new(20, () => pilot.Context.See.IsMoving))
        {
            long deadline = GameClock.TickCount64 + 900_000;
            while (pilot.Mode != AutopilotMode.Off && GameClock.TickCount64 < deadline)
            {
                client.Pump();
                pilot.Tick();
                gear.Shift();
                await GameClock.Delay(100);
            }
        }
        string told = $"{language}: {pilot.Status}, {pilot.LastEnd}, scene {client.World.SceneId}\n" + string.Join("\n", pilot.Route.Journal);
        Say(told);
        Assert.True(pilot.Route.RoundsDone == 1 && pilot.LastEnd.StartsWith("Route done", StringComparison.Ordinal), told);
        Assert.Equal(1026, WorldAtlas.PortOf(client.World.SceneId));
        Assert.True(On(name, s => s.Owned(goods)) >= 1, told);
        Assert.Single(pilot.Route.Journal, line => line.StartsWith("repaired the ship", StringComparison.Ordinal));
        Assert.Equal(yard.Id, lastTalk);
        Assert.Equal(0, questions);   // the player is not asked for the price of a repair the route has ordered
    }

    /// <summary>What the player's shop window does and the library alone does not: farther from the person than its reach it closes and says
    /// goodbye, which empties the shelves (ShopPanel.Tick). Ticks are short near him, as in the game, so the walk ends where it ends there.</summary>
    private static async Task<(bool Done, int Closed, float Farthest)> DriveWithShopWindowAsync(GameClient client, PlayerAutopilot pilot, float reach, Func<bool> until, double gameSeconds)
    {
        int talkingTo = 0, closed = 0;
        float farthest = 0;
        void Opened(NpcDialogueMessage page) => talkingTo = page.ObjectId;
        client.DialogueOpened += Opened;
        bool Near() => Atlas.NpcsIn(client.World.SceneId).Any(n => n.Shop.Count > 0 && pilot.Context.See.DistanceTo(n.X, n.Z) < 5f);
        try
        {
            using ClockGear gear = new(20, () => pilot.Context.See.IsMoving && !Near());
            long deadline = GameClock.TickCount64 + (long)(gameSeconds * 1000);
            while (GameClock.TickCount64 < deadline)
            {
                client.Pump();
                if (Shopping.AnyShelfOpen(pilot.Context) && client.World.Find(talkingTo) is { } person)
                {
                    float distance = pilot.Context.See.DistanceTo(person);
                    farthest = Math.Max(farthest, distance);
                    if (distance > reach)
                    {
                        client.ChooseOption(talkingTo, DialogueAction.Bye);
                        closed++;
                    }
                }
                pilot.Tick();
                if (until()) return (true, closed, farthest);
                if (pilot.Mode == AutopilotMode.Off) return (false, closed, farthest);
                gear.Shift();
                await Task.Delay(10);
            }
            return (until(), closed, farthest);
        }
        finally { client.DialogueOpened -= Opened; }
    }

    private static TradeRoute Restock(int port, string town)
    {
        var route = new TradeRoute { Name = "restock", Rounds = 1, Bribe = BribePolicy.Pay };
        route.Stops.Add(new RouteStop { Port = port, Name = town });
        // something to buy there: a stop without a task is passed over and the ship stays in port
        int next = port == 1022 ? 1018 : 1022;
        string goods = Atlas.Shops(ViewId.TradeGoods, next).First().Shop[ViewId.TradeGoods].First();
        route.Stops.Add(new RouteStop { Port = next, Name = "next", Orders = { new RouteOrder { Kind = OrderKind.Buy, Goods = goods, Amount = 1 } } });
        return route;
    }

    /// <summary>From Genoa City with a worn ship and too little to eat (Codex, 2026-12-30): repaired, provisions bought, put to sea.</summary>
    [ClientInstallTheory]
    [InlineData("en")]
    [InlineData("de")]
    [InlineData("tr")]
    [InlineData("zh")]
    public async Task A_route_buys_provisions_with_the_shop_window_open_and_sails(string language)
    {
        string name = "itwfood" + language;
        using GameClient client = await JoinAsync(name, language);
        client.Command("Talk window new");
        client.Say("/money 100000");
        client.Say("/go 1018001");
        Assert.True(await client.PumpUntilAsync(() => client.World.SceneId == 1018001 && client.World.Self.MoveCount > 0, Wait), "not in Genoa");
        On(name, s => { s.SetShipHull(s.ShipHullMax * 3 / 10); s.TakeOwned(TradeRouteBehaviour.ProvisionItem, 100_000, "(test)"); return true; });
        await client.PumpUntilAsync(() => false, TimeSpan.FromSeconds(1));
        using var pilot = new PlayerAutopilot(client, Atlas, TestEnvironment.ClientPath, Say, seed: 11);
        Assert.True(pilot.StartRoute(Restock(1018, "Genoa")), pilot.LastEnd);
        (bool done, int closed, float farthest) = await DriveWithShopWindowAsync(client, pilot, NpcFinder.WindowReach(true), () => client.World.SceneId == 1018003, 400);
        string told = $"{language}: {pilot.Status}, {pilot.LastEnd}, closed {closed}, {farthest:F2} m\n" + string.Join("\n", pilot.Route.Journal);
        Say(told);
        Assert.True(done, told);
        Assert.Equal(0, closed);
        Assert.Contains(pilot.Route.Journal, line => line.StartsWith("bought ", StringComparison.Ordinal) && line.Contains(" provisions (", StringComparison.Ordinal));
        Assert.True(On(name, s => s.ShipHull == s.ShipHullMax), told);
        pilot.Stop();
    }

    /// <summary>The fault itself: a window that closes at the talk distance empties the shelves, for the walk ends a little farther off.</summary>
    [ClientInstallFact]
    public async Task A_window_closing_at_the_talk_distance_would_leave_the_route_without_provisions()
    {
        const string name = "itwfoodold";
        using GameClient client = await JoinAsync(name, "en");
        client.Say("/money 100000");
        client.Say("/go 1018002");
        Assert.True(await client.PumpUntilAsync(() => client.World.SceneId == 1018002 && client.World.Self.MoveCount > 0, Wait), "not in the port");
        On(name, s => { s.TakeOwned(TradeRouteBehaviour.ProvisionItem, 100_000, "(test)"); return true; });
        await client.PumpUntilAsync(() => false, TimeSpan.FromMilliseconds(500));
        using var pilot = new PlayerAutopilot(client, Atlas, TestEnvironment.ClientPath, Say, seed: 11);
        Assert.True(pilot.StartRoute(Restock(1018, "Genoa")), pilot.LastEnd);
        (_, int closed, float farthest) = await DriveWithShopWindowAsync(client, pilot, NpcFinder.TalkDistance,
            () => pilot.Route.Journal.Any(line => line.Contains("provisions", StringComparison.Ordinal)), 200);
        string told = $"closed {closed}, {farthest:F2} m\n" + string.Join("\n", pilot.Route.Journal);
        Say(told);
        Assert.True(closed > 0 && farthest > NpcFinder.TalkDistance, told);
        Assert.Contains("no provisions on sale here", pilot.Route.Journal);
        pilot.Stop();
    }

    /// <summary>In every port that sells provisions: from where one arrives, at the seller the route picks itself, with the window's closing.</summary>
    [ClientInstallFact]
    public async Task A_route_buys_provisions_in_every_port()
    {
        const string name = "itwfoodall";
        using GameClient client = await JoinAsync(name, "de");
        client.Command("Talk window new");
        var ports = Atlas.Npcs.Where(n => n.Shop.ContainsKey(ViewId.Provision) || n.Sells(TradeRouteBehaviour.ProvisionItem))
            .GroupBy(n => WorldAtlas.PortOf(n.Scene)).OrderBy(g => g.Key)
            .Select(g => (Port: g.Key, Scene: (g.FirstOrDefault(n => n.Name == "Docker") ?? g.First()).Scene)).ToList();
        Assert.True(ports.Count >= 30, $"only {ports.Count} ports");
        var failed = new List<string>();
        foreach ((int port, int scene) in ports)
        {
            client.Say("/money 100000");
            client.Say("/go " + scene);
            if (!await client.PumpUntilAsync(() => client.World.SceneId == scene && client.World.Self.MoveCount > 0, Wait)) { failed.Add($"{scene}: not there"); continue; }
            On(name, s => { s.TakeOwned(TradeRouteBehaviour.ProvisionItem, 100_000, "(test)"); return true; });
            await client.PumpUntilAsync(() => false, TimeSpan.FromMilliseconds(300));
            using var pilot = new PlayerAutopilot(client, Atlas, TestEnvironment.ClientPath, Say, seed: 11);
            if (!pilot.StartRoute(Restock(port, "here"))) { failed.Add($"{scene}: {pilot.LastEnd}"); continue; }
            (_, int closed, float farthest) = await DriveWithShopWindowAsync(client, pilot, NpcFinder.WindowReach(true),
                () => On(name, s => s.Owned(TradeRouteBehaviour.ProvisionItem)) > 0 || pilot.Route.Journal.Any(line => line.Contains("no provisions", StringComparison.Ordinal) || line.Contains(" failed", StringComparison.Ordinal)), 200);
            int bought = On(name, s => s.Owned(TradeRouteBehaviour.ProvisionItem));
            Say($"{port} in {scene}: {bought} provisions, {farthest:F2} m, closed {closed}");
            if (bought == 0 || closed > 0) failed.Add($"{port} in {scene}: {bought} bought, closed {closed}, {farthest:F2} m, {pilot.Status}: {string.Join(" / ", pilot.Route.Journal.TakeLast(3))}");
            pilot.Stop();
        }
        Assert.True(failed.Count == 0, $"{failed.Count} of {ports.Count}:\n" + string.Join("\n", failed));
    }

    /// <summary>From the market of Venice the Shipyard Boss is nearer than the Docker: with the goods aboard and nothing repaired the captain
    /// sails off beside him (Codex, 2026-12-30, in German: "the docker offers no way to sail").</summary>
    [ClientInstallTheory]
    [InlineData("en", "new")]
    [InlineData("de", "new")]
    [InlineData("tr", "classic")]
    [InlineData("zh", "new")]
    public async Task From_the_market_he_sails_off_at_the_nearer_Shipyard_Boss(string language, string window)
    {
        string name = "itwmarket" + language;
        const int port = 1022002, offshore = 1022003;
        const string orange = "IDName00003418";
        using GameClient client = await JoinAsync(name, language);
        client.Command("Talk window " + window);
        (NpcDefinition trader, NpcDefinition boss, NpcDefinition docker) = On(name, s =>
        {
            List<NpcDefinition> here = fixture.Server!.Context.Data.Npcs.Values.Where(n => n.Scene == port).ToList();
            NpcDefinition market = here.First(n => n.Shop?.ContainsKey(ViewId.TradeGoods) == true);
            s.Cargo[1] = new VoyageCentury.Core.Persistence.ItemStack { Name = orange, Amount = 60 };
            s.EnterScene(port, new System.Numerics.Vector3(market.X + 1.5f, market.Y, market.Z));
            return (market, here.First(n => n.Name == "Shipyard Boss"), here.First(n => n.Name == "Docker"));
        });
        static double Far(NpcDefinition a, NpcDefinition b) => Math.Sqrt((a.X - b.X) * (a.X - b.X) + (a.Z - b.Z) * (a.Z - b.Z));
        Assert.True(Far(trader, boss) + 10 < Far(trader, docker), "the Boss is not the nearer one any more: take another port");
        Assert.True(await client.PumpUntilAsync(() => client.World.SceneId == port && client.World.Find(boss.Id) != null, Wait), "not at the market");
        Assert.Equal(On(name, s => s.ShipHullMax), On(name, s => s.ShipHull));   // nothing to repair
        var asked = new HashSet<int>();
        client.DialogueOpened += page => asked.Add(page.ObjectId);
        var see = new BotPerception(client, Atlas, () => GameClient.Now);
        var nav = new Navigator(client, see, TestEnvironment.ClientPath, Say);
        using IDisposable faster = GameClock.Faster(5);
        nav.TravelTo(offshore);
        DateTime end = GameClock.UtcNow.AddSeconds(200);
        while (client.World.SceneId != offshore && nav.TravelStatus != NavStatus.Failed && GameClock.UtcNow < end)
        {
            client.Pump();
            nav.Update();
            await Task.Delay(15);
        }
        Assert.True(client.World.SceneId == offshore, $"{language}: still in Venice: {nav.LastFailure}");
        Assert.Equal([boss.Id], asked);
        Assert.Equal(60, On(name, s => s.Owned(orange)));
    }

    /// <summary>In every port with a Shipyard Boss he is the nearer one from somewhere (from the goods trader in 32 of 34): asked beside him,
    /// without a talk and without a repair, each of them opens the sea.</summary>
    [ClientInstallFact]
    public async Task Every_Shipyard_Boss_lets_the_captain_sail_without_a_talk()
    {
        const string name = "itwbosses";
        using GameClient client = await JoinAsync(name, "de");
        client.Command("Talk window new");
        List<NpcDefinition> bosses = OnServer(() => fixture.Server!.Context.Data.Npcs.Values
            .Where(n => n.Shop?.ContainsKey(ViewId.Shipyard) == true && n.Options.Any(o => o.Action == DialogueAction.Sail))
            // the harbours of the three colonies have no way to sea: no route leads through them
            .Where(n => n.Scene is not (1701003 or 1702003 or 1703003)).OrderBy(n => n.Id).ToList());
        Assert.True(bosses.Count >= 57, $"only {bosses.Count} Shipyard Bosses");
        // the atlas sends the autopilot to nobody who does not offer it on the server
        HashSet<int> offers = OnServer(() => fixture.Server!.Context.Data.Npcs.Values.Where(n => n.Options.Any(o => o.Action == DialogueAction.Sail)).Select(n => n.Id).ToHashSet());
        Assert.Empty(Atlas.Npcs.Where(n => n.Options.Contains("Sail") && n.Shop.ContainsKey(ViewId.Shipyard) && !offers.Contains(n.Id)).Select(n => $"{n.Id} in {n.Scene}"));
        NpcDialogueMessage? page = null;
        client.DialogueOpened += p => page = p;
        var silent = new List<string>();
        foreach (NpcDefinition boss in bosses)
        {
            On(name, s => { s.EnterScene(boss.Scene, new System.Numerics.Vector3(boss.X + 1.5f, boss.Y, boss.Z)); return true; });
            Assert.True(await client.PumpUntilAsync(() => client.World.SceneId == boss.Scene && client.World.Find(boss.Id) != null, Wait), $"not beside {boss.Id} in {boss.Scene}");
            page = null;
            client.ChooseOption(boss.Id, (int)DialogueAction.Sail);
            bool open = await client.PumpUntilAsync(() => client.World.SceneId != boss.Scene || page?.ObjectId == boss.Id
                && page.Entries.Any(line => line.Number is (int)DialogueAction.SailOffshore or (int)DialogueAction.SailHighSea), TimeSpan.FromSeconds(3));
            if (!open) silent.Add($"{boss.Id} in {boss.Scene}");
        }
        Assert.True(silent.Count == 0, string.Join(", ", silent));
    }

    /// <summary>What a talk could change: silver, experience, the open and the finished tasks, and everything in the bags.</summary>
    private string Belongings(string name) => On(name, s => System.Text.Json.JsonSerializer.Serialize(new
    {
        s.Money, s.Character.Skills, s.Character.SkillExperience, s.Character.LearnedSkills, s.Character.Titles, s.Character.Reputation,
        Open = s.Character.Quests.Select(q => (object)new { q.Id, q.Count }), Done = s.Character.CompletedQuests.Select(q => q.Id),
        s.Character.Items, s.Character.Bags,
    }));

    /// <summary>A task that ends with the Docker: the autopilot sails without a talk, which would hand it in (200,000 silver, experience and
    /// the next task) with nobody reading. The player hands it in himself, by a click as always.</summary>
    [ClientInstallTheory]
    [InlineData("new")]
    [InlineData("classic")]
    public async Task Sailing_off_hands_in_no_task_that_ends_with_the_Docker(string window)
    {
        string name = "itwdock" + window;
        const int dock = 1018002, offshore = 1018003, quest = 1067;
        using GameClient client = await JoinAsync(name, "de");
        client.Command("Talk window " + window);
        int docker = On(name, s =>
        {
            NpcDefinition npc = fixture.Server!.Context.Data.Npcs.Values.First(n => n.Scene == dock && n.Name == "Docker");
            Assert.Equal(npc.Id, QuestBook.For(fixture.Server!.Context.Settings).Quests.First(q => q.Id == quest).ReturnTo);
            s.Character.Quests.Add(new VoyageCentury.Core.Persistence.QuestProgress { Id = quest, Date = "2026-12-20", Terms = VoyageCentury.Core.Persistence.QuestProgress.CurrentTerms });
            s.EnterScene(dock, new System.Numerics.Vector3(npc.X + 1.5f, npc.Y, npc.Z));
            return npc.Id;
        });
        Assert.True(await client.PumpUntilAsync(() => client.World.SceneId == dock && client.World.Find(docker) != null, Wait), "not at the dock");
        await client.PumpUntilAsync(() => false, TimeSpan.FromMilliseconds(500));
        string before = Belongings(name);
        var see = new BotPerception(client, Atlas, () => GameClient.Now);
        var nav = new Navigator(client, see, TestEnvironment.ClientPath, Say);
        nav.TravelTo(offshore);
        DateTime end = GameClock.UtcNow.AddSeconds(60);
        while (client.World.SceneId != offshore && nav.TravelStatus != NavStatus.Failed && GameClock.UtcNow < end)
        {
            client.Pump();
            nav.Update();
            await Task.Delay(30);
        }
        Assert.True(client.World.SceneId == offshore, $"still in port: {nav.LastFailure}");
        Assert.Equal(before, Belongings(name));
        Assert.True(On(name, s => s.QuestActive(quest)));

        // the click hands it in, so the comparison above means something
        On(name, s => { NpcDefinition npc = fixture.Server!.Context.Data.Npcs[docker]; s.EnterScene(dock, new System.Numerics.Vector3(npc.X + 1.5f, npc.Y, npc.Z)); return true; });
        Assert.True(await client.PumpUntilAsync(() => client.World.SceneId == dock && client.World.Find(docker) != null, Wait), "not back at the dock");
        client.Interact(docker);
        Assert.True(await client.PumpUntilAsync(() => !On(name, s => s.QuestActive(quest)), Wait), "the click hands nothing in");
        Assert.NotEqual(before, Belongings(name));
    }

    /// <summary>"Set sail" without a talk is taken only beside a person who offers it; a wreck stays in port as ever, and an autopilot
    /// nobody answers gives up with a reason.</summary>
    [ClientInstallFact]
    public async Task Set_sail_without_a_talk_needs_the_person_beside_the_captain()
    {
        const string name = "itwreach";
        const int dock = 1018002, offshore = 1018003;
        using GameClient client = await JoinAsync(name, "fr");
        client.Command("Talk window new");
        NpcDefinition docker = On(name, s => fixture.Server!.Context.Data.Npcs.Values.First(n => n.Scene == dock && n.Name == "Docker"));
        NpcDefinition other = On(name, s => fixture.Server!.Context.Data.Npcs.Values.First(n => n.Scene / 1000 == 1024 && n.Shop != null
            && !fixture.Server!.Context.Data.Scenes.IsSea(n.Scene) && n.Options.All(o => o.Action != DialogueAction.Sail)));
        async Task PlaceAsync(NpcDefinition npc, float off)
        {
            On(name, s => { s.EnterScene(npc.Scene, new System.Numerics.Vector3(npc.X + off, npc.Y, npc.Z)); return true; });
            Assert.True(await client.PumpUntilAsync(() => client.World.SceneId == npc.Scene && client.World.Self.MoveCount > 0, Wait), "not placed");
            await client.PumpUntilAsync(() => false, TimeSpan.FromMilliseconds(500));
        }
        int pages = 0;
        client.DialogueOpened += _ => pages++;
        async Task RefusedAsync(NpcDefinition npc, string why)
        {
            pages = 0;
            int stood = client.World.SceneId;
            client.ChooseOption(npc.Id, (int)DialogueAction.Sail);
            client.ChooseOption(npc.Id, (int)DialogueAction.SailOffshore);
            await client.PumpUntilAsync(() => false, TimeSpan.FromSeconds(1));
            Assert.True(pages == 0 && client.World.SceneId == stood && On(name, s => s.TalkingTo) == 0, $"{why}: {pages} pages, scene {client.World.SceneId}");
        }

        await PlaceAsync(docker, ClientSession.TalkReach + 3f);
        Assert.False(On(name, s => s.InTalkReach(docker.X, docker.Z)));
        await RefusedAsync(docker, "sailed off from far away");
        await PlaceAsync(other, 1f);
        await RefusedAsync(other, $"{other.Name} offers no way to sea");
        await RefusedAsync(docker, "sailed off from another scene");

        await PlaceAsync(docker, 1.5f);
        int hull = On(name, s => { int full = s.ShipHull; s.SetShipHull(0); return full; });
        client.ChooseOption(docker.Id, (int)DialogueAction.Sail);
        Assert.True(await client.PumpUntilAsync(() => pages > 0, Wait), "the Docker beside him does not answer");
        client.ChooseOption(docker.Id, (int)DialogueAction.SailOffshore);
        await client.PumpUntilAsync(() => false, TimeSpan.FromSeconds(1));
        Assert.Equal(dock, client.World.SceneId);   // a wreck
        On(name, s => { s.SetShipHull(hull); s.MarkAttacked(); return true; });
        client.ChooseOption(docker.Id, (int)DialogueAction.Sail);
        client.ChooseOption(docker.Id, (int)DialogueAction.SailOffshore);
        await client.PumpUntilAsync(() => false, TimeSpan.FromSeconds(1));
        Assert.Equal(dock, client.World.SceneId);   // in battle

        // an older client talks first, then chooses: as ever
        await PlaceAsync(docker, 1.5f);
        client.Interact(docker.Id);
        Assert.True(await client.PumpUntilAsync(() => client.World.Dialogue?.Entries.Any(line => line.Number == (int)DialogueAction.Sail) == true, Wait), "no menu");
        client.ChooseOption(docker.Id, (int)DialogueAction.Sail);
        client.ChooseOption(docker.Id, (int)DialogueAction.SailOffshore);
        Assert.True(await client.PumpUntilAsync(() => client.World.SceneId == offshore, Wait), "an older client does not get to sea");

        // a server that does not take the option without a talk: the autopilot asks three times and says why it stops
        List<DialogueOption> offered = On(name, _ => { var was = docker.Options.ToList(); docker.Options.RemoveAll(o => o.Action == DialogueAction.Sail); return was; });
        try
        {
            await PlaceAsync(docker, 1.5f);
            var see = new BotPerception(client, Atlas, () => GameClient.Now);
            var nav = new Navigator(client, see, TestEnvironment.ClientPath, Say);
            nav.TravelTo(offshore);
            DateTime end = GameClock.UtcNow.AddSeconds(60);
            while (nav.TravelStatus != NavStatus.Failed && GameClock.UtcNow < end)
            {
                client.Pump();
                nav.Update();
                await Task.Delay(30);
            }
            Assert.Equal((NavStatus.Failed, Navigator.NoAnswer, 3), (nav.TravelStatus, nav.LastFailure, nav.SailOffs));
        }
        finally { On(name, _ => { docker.Options.Clear(); docker.Options.AddRange(offered); return true; }); }
    }

    /// <summary>A finished task handed in by a visit (the click is the same for the autopilot and the player): with a full bag it stays open
    /// and nothing is lost, with room the chat names the task and what came. No shopkeeper's task offers a choice of reward.</summary>
    [ClientInstallFact]
    public async Task A_task_handed_in_on_a_visit_needs_room_and_is_told_in_the_chat()
    {
        const string name = "itwreward";
        const int quest = 1099;
        QuestBook book = OnServer(() => QuestBook.For(fixture.Server!.Context.Settings));
        Assert.DoesNotContain(book.Quests, q => q.RewardChoice && fixture.Server!.Context.Data.Npcs.TryGetValue(q.ReturnTo, out NpcDefinition? n)
            && (n.Shop != null || n.Options.Any(o => o.Action is DialogueAction.Sail or DialogueAction.Trade)));
        QuestDefinition task = book.Quests.First(q => q.Id == quest);
        QuestItem reward = Assert.Single(task.RewardItems);
        using GameClient client = await JoinAsync(name, "en");
        client.Command("Talk window new");
        var said = new List<string>();
        client.SystemMessageReceived += m => said.Add(m.Text);
        NpcDefinition keeper = On(name, s =>
        {
            NpcDefinition npc = fixture.Server!.Context.Data.Npcs[task.ReturnTo];
            s.Character.Quests.Add(new VoyageCentury.Core.Persistence.QuestProgress { Id = quest, Date = "2026-12-20", Terms = VoyageCentury.Core.Persistence.QuestProgress.CurrentTerms });
            for (int slot = 1; slot <= 300; slot++) s.Items.TryAdd(slot, new VoyageCentury.Core.Persistence.ItemStack { Name = "DJ007069" });
            s.EnterScene(npc.Scene, new System.Numerics.Vector3(npc.X + 1.5f, npc.Y, npc.Z));
            return npc;
        });
        Assert.NotNull(keeper.Shop);
        Assert.True(await client.PumpUntilAsync(() => client.World.SceneId == keeper.Scene && client.World.Find(keeper.Id) != null, Wait), "not there");
        await client.PumpUntilAsync(() => false, TimeSpan.FromMilliseconds(500));
        string before = Belongings(name);
        client.Interact(keeper.Id);
        Assert.True(await client.PumpUntilAsync(() => said.Any(l => l.Contains("no room for the reward", StringComparison.Ordinal)), Wait), string.Join(" / ", said));
        Assert.Equal(before, Belongings(name));
        Assert.True(On(name, s => s.QuestActive(quest)));

        On(name, s => s.Items.Remove(1));
        said.Clear();
        client.Interact(keeper.Id);
        Assert.True(await client.PumpUntilAsync(() => said.Any(l => l.StartsWith("Task completed: ", StringComparison.Ordinal)) && said.Any(l => l.StartsWith($"You receive {reward.Amount} [", StringComparison.Ordinal)), Wait),
            string.Join(" / ", said));
        Assert.False(On(name, s => s.QuestActive(quest)));
        Assert.Equal(reward.Amount, On(name, s => s.Owned(reward.Name)));
    }

    /// <summary>A person who shows a task first: "Back" leads to his menu, and the task offered behind "Go on" is not taken.</summary>
    [ClientInstallFact]
    public async Task Back_leads_from_a_finished_task_to_the_menu_and_accepts_nothing()
    {
        const string name = "itwback";
        const int city = 1035001, quest = 1055;
        using GameClient client = await JoinAsync(name, "tr");
        client.Command("Talk window new");
        int trader = On(name, s =>
        {
            NpcDefinition npc = fixture.Server!.Context.Data.Npcs[QuestBook.For(fixture.Server!.Context.Settings).Quests.First(q => q.Id == quest).ReturnTo];
            Assert.Equal(city, npc.Scene);
            s.Character.Quests.Add(new VoyageCentury.Core.Persistence.QuestProgress { Id = quest, Date = "2026-12-20", Terms = VoyageCentury.Core.Persistence.QuestProgress.CurrentTerms });
            s.EnterScene(city, new System.Numerics.Vector3(npc.X + 1.5f, npc.Y, npc.Z));
            return npc.Id;
        });
        Assert.True(await client.PumpUntilAsync(() => client.World.SceneId == city && client.World.Find(trader) != null, Wait), "not in the city");
        NpcDialogueMessage? page = null;
        client.DialogueOpened += p => page = p;
        client.Interact(trader);
        Assert.True(await client.PumpUntilAsync(() => page != null, Wait), "no page");
        Assert.Contains(page!.Entries, line => line.Number == NpcVisit.GoOnOption);
        Assert.DoesNotContain(page.Entries, line => line.Number == (int)DialogueAction.Trade);
        On(name, s => { s.CheckAchievements(); return true; }); // paid once a second (here 1,000 silver for the task just handed in): not between the two looks
        string before = Belongings(name);
        page = null;
        client.ChooseOption(trader, NpcVisit.BackOption);
        Assert.True(await client.PumpUntilAsync(() => page != null, Wait), "no menu");
        Assert.Contains(page!.Entries, line => line.Number == (int)DialogueAction.Trade);
        Assert.Equal(before, Belongings(name));
    }

    /// <summary>The numbers the libraries choose by are written down there a second time: they must be the server's.</summary>
    [Fact]
    public void Every_option_number_of_the_libraries_is_the_servers()
    {
        static int Number(string type, string field) => (int)typeof(Navigator).Assembly.GetType("OpenVCO.Bots.Behaviours." + type, throwOnError: true)!
            .GetField(field, System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static)!.GetRawConstantValue()!;
        Assert.Equal(ShipyardOption.Buy, Number("ToolShops", "YardShopOption"));
        Assert.Equal(ShipyardOption.Buy, Number("ShipRebuildBehaviour", "YardShopOption"));
        Assert.Equal(ShipyardOption.Repair, Number("ErrandBehaviour", "RepairHullOption"));
        Assert.Equal(FleetOption.Rebuild, Number("ShipRebuildBehaviour", "RebuildOption"));
        Assert.Equal(FleetOption.Supplies, Number("ShipRebuildBehaviour", "SuppliesOption"));
        Assert.Equal(FleetOption.Menu, Number("ShipRebuildBehaviour", "RefitOption"));
        Assert.Equal(FleetOption.FitMast, Number("ShipRebuildBehaviour", "FitMastOption"));
        Assert.Equal(FleetOption.FitHelm, Number("ShipRebuildBehaviour", "FitHelmOption"));
        Assert.Equal(ClientSession.AuthenticateDiscoveriesOption, Number("AppraiseBehaviour", "AuthenticateOption"));
        Assert.Equal(ClientSession.AuctionOption, Number("UnloadBehaviour", "AuctionOption"));
        Assert.Equal(ClientSession.FirstQuestOption, Number("QuestDialogue", "FirstTask"));
        Assert.Equal(ClientSession.FirstAcceptOption, Number("QuestDialogue", "FirstAccept"));
        Assert.Equal(ClientSession.FirstQuestPageOption, Number("QuestDialogue", "FirstPage"));
        Assert.Equal(ClientSession.TalkNextOption, NpcVisit.GoOnOption);
        Assert.Equal(ClientSession.TalkMenuOption, NpcVisit.BackOption);
    }

    /// <summary>A round in which no order could be carried out does not count, and three of them end the route.</summary>
    [ClientInstallTheory]
    [InlineData(true)]
    [InlineData(false)]   // the giver of a festival's task, who is not there now
    public async Task Rounds_without_an_order_carried_out_do_not_count(bool giverThere)
    {
        string name = "itwempty" + giverThere;
        using GameClient client = await JoinAsync(name, "en");
        client.Say("/go 1024002");
        Assert.True(await client.PumpUntilAsync(() => client.World.SceneId == 1024002 && client.World.Self.MoveCount > 0, Wait), "did not get there");
        await client.PumpUntilAsync(() => false, TimeSpan.FromMilliseconds(500));
        // a task its giver does not offer to this captain
        QuestDefinition quest = On(name, s => QuestBook.For(fixture.Server!.Context.Settings).Quests
            .First(q => !s.QuestAvailable(q) && !s.QuestActive(q.Id) && Atlas.Npcs.Any(n => n.Id == q.Giver && n.Scene == 1024002)
                && fixture.Server!.Context.Data.Npcs.TryGetValue(q.Giver, out NpcDefinition? giver) && EventDirectory.Of(fixture.Server!.Context).Visible(giver) == giverThere));
        using var pilot = new PlayerAutopilot(client, Atlas, TestEnvironment.ClientPath, Say, seed: 11);
        pilot.Route.ProvisionDays = 0;
        var route = new TradeRoute { Name = "empty", Rounds = 1, RepairBelow = 0 };
        for (int i = 0; i < 2; i++) route.Stops.Add(new RouteStop { Port = 1024, Name = "Athens", Orders = { new RouteOrder { Kind = OrderKind.AcceptQuest, QuestId = quest.Id } } });
        Assert.True(pilot.StartRoute(route), pilot.LastEnd);
        using IDisposable faster = GameClock.Faster(5);
        bool ended = await DriveAsync(client, pilot, () => pilot.Mode == AutopilotMode.Off, 300);
        string told = $"{pilot.Status}, {pilot.LastEnd}\n" + string.Join("\n", pilot.Route.Journal);
        Assert.True(ended, told);
        // all it has are quests nobody gives him: it does not sail on for two more rounds
        Assert.Equal(TradeRouteBehaviour.NoQuestReason, pilot.LastEnd);
        Assert.Equal(0, pilot.Route.RoundsDone);
    }

    /// <summary>marco is Spanish for a picture frame: the answer went to a captain "Frame".</summary>
    [ClientInstallFact]
    public async Task A_captain_named_like_a_word_gets_the_answer_to_his_trade_request()
    {
        using GameClient marco = await JoinAsync("Marco", "en");
        using GameClient client = await JoinAsync("itwordses", "es");
        string? asked = null;
        client.SystemMessageReceived += m => { if (client.English(m.Text) is var text && text.Contains(" wants to trade with you. ")) asked = text; };
        marco.RequestTrade("itwordses");
        Assert.True(await client.PumpUntilAsync(() => { marco.Pump(); return asked != null; }, Wait), "no request");
        Assert.Equal("Marco wants to trade with you. Select Marco and click Exchange to accept.", asked);
    }

    [ClientInstallFact]
    public async Task A_whisper_with_the_words_of_an_attack_is_no_event()
    {
        using GameClient client = await JoinAsync("itwordswh", "de");
        Assert.Equal("", client.Notice("[Whisper] Marco: The Crete Raider engages you!"));
        Assert.Equal("", client.Notice("[Flüstern] Marco: You were killed by a Wolf."));
        Assert.NotEqual("", client.Notice("Ihr braucht 12 Silber."));
    }

    /// <summary>The harbours of the three colonies have no way to sea: "Sail" says so and leaves the captain where he stands.</summary>
    [ClientInstallTheory]
    [InlineData(1701003)]
    [InlineData(1702003)]
    [InlineData(1703003)]
    public async Task Nobody_sails_from_the_harbour_of_a_colony(int harbour)
    {
        string name = "itwcolony" + harbour;
        using GameClient client = await JoinAsync(name, "en");
        client.Command("Talk window new");
        foreach (string who in new[] { "Docker", "Shipyard Boss" })
        {
            NpcDefinition npc = OnServer(() => fixture.Server!.Context.Data.Npcs.Values.First(n => n.Scene == harbour && n.Name == who));
            On(name, s => { s.EnterScene(harbour, new System.Numerics.Vector3(npc.X + 1.5f, npc.Y, npc.Z)); return true; });
            Assert.True(await client.PumpUntilAsync(() => client.World.SceneId == harbour && client.World.Find(npc.Id) != null, Wait), $"not beside the {who}");
            await client.PumpUntilAsync(() => false, TimeSpan.FromMilliseconds(500));
            int entered = 0;
            bool told = false;
            void Entered(int scene) => entered++;
            void Heard(SystemTextMessage m) => told |= m.Text.Contains("There is nowhere to sail from here.");
            client.SceneEntered += Entered;
            client.SystemMessageReceived += Heard;
            client.ChooseOption(npc.Id, (int)DialogueAction.Sail);
            await client.PumpUntilAsync(() => told || entered > 0, TimeSpan.FromSeconds(3));
            await client.PumpUntilAsync(() => false, TimeSpan.FromMilliseconds(500));
            client.SceneEntered -= Entered;
            client.SystemMessageReceived -= Heard;
            Assert.True(told && entered == 0 && client.World.SceneId == harbour, $"{who}: told {told}, scenes entered {entered}, now in {client.World.SceneId}");
        }
    }

    /// <summary>Out of a colony the way to sea leads through its gate to Athens Port; Auto Navigate itself starts at sea only and says so.</summary>
    [ClientInstallFact]
    public async Task From_a_colony_the_autopilot_leaves_by_the_gate_to_Athens_Port()
    {
        const string name = "itwcolonyout";
        const int harbour = 1701003, athens = 1024002, offshore = 1024003;
        using GameClient client = await JoinAsync(name, "de");
        client.Say("/go " + harbour);
        Assert.True(await client.PumpUntilAsync(() => client.World.SceneId == harbour && client.World.Self.MoveCount > 0, Wait), "not in the colony");
        await client.PumpUntilAsync(() => false, TimeSpan.FromMilliseconds(500));
        var see = new BotPerception(client, Atlas, () => GameClient.Now);
        var nav = new Navigator(client, see, TestEnvironment.ClientPath, Say);
        using (var voyage = new VoyagePilot(client, see, nav, Say))
        {
            Assert.False(voyage.Start(PortDirectory.Build(Atlas).Single(port => port.Name == "Istanbul")));
            Assert.Equal("Auto Navigate works only at sea.", voyage.Reason);
        }
        var visited = new List<int>();
        client.SceneEntered += visited.Add;
        nav.TravelTo(offshore);
        using IDisposable faster = GameClock.Faster(5);
        DateTime end = GameClock.UtcNow.AddSeconds(300);
        while (client.World.SceneId != offshore && nav.TravelStatus != NavStatus.Failed && GameClock.UtcNow < end)
        {
            client.Pump();
            nav.Update();
            await Task.Delay(15);
        }
        Assert.True(client.World.SceneId == offshore, $"in {client.World.SceneId}, {nav.TravelStatus}, {nav.LastFailure}");
        Assert.Equal(new[] { athens, offshore }, visited.Distinct().ToArray());
    }
}
