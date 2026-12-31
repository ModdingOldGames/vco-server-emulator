using System.Text;
using OpenVCO.Bots;
using OpenVCO.Bots.Autopilot;
using OpenVCO.Bots.Behaviours;
using OpenVCO.Bots.Knowledge;
using OpenVCO.Bots.Navigation;
using OpenVCO.Bots.Personas;
using OpenVCO.Client;
using OpenVCO.Formats.I18n;
using OpenVCO.Protocol;
using VoyageCentury.Core.Sessions;
using Xunit;
using Xunit.Abstractions;

namespace OpenVCO.Integration.Tests;

/// <summary>
/// A bot whose ship was wrecked far from home (2026-12-29: sunk, brought ashore in London, it asked the Docker to sail about every
/// 1.4 seconds for ever, because the yard it wanted was the one in Athens). It uses the yard of the port it is in, the Docker
/// where there is none, pays what it can, and goes back to its hunt. Whatever else keeps a ship in port ends a plan after a few
/// refusals.
/// </summary>
[Collection("server")]
public sealed class BotWreckTests(ServerFixture fixture, ITestOutputHelper output)
{
    private const int AthensDock = 1024002, LondonDock = 1007002, London = 1007;
    private static readonly TimeSpan Wait = TimeSpan.FromSeconds(10);
    private readonly List<string> _log = [];

    private static WorldAtlas LoadAtlas() => WorldAtlas.Load(Path.Combine(TestEnvironment.RepositoryRoot, "data", "game"),
        OpenVCO.Formats.ClientVersion.GeneratedFolderName(OpenVCO.Formats.ClientVersion.Detect(TestEnvironment.ClientPath)));
    private static readonly Lazy<WorldAtlas> LazyAtlas = new(LoadAtlas);

    private World World => fixture.Server!.Context.World;

    private T On<T>(string name, Func<ClientSession, T> read)
    {
        lock (World.Sync) return read(World.Sessions.Single(s => s.Name == name));
    }

    private void Say(string line)
    {
        lock (_log) _log.Add(line);
        try { output.WriteLine($"{GameClock.Now:HH:mm:ss.f} {line}"); } catch (InvalidOperationException) { }
    }

    private int Lines(string fragment) { lock (_log) return _log.Count(l => l.Contains(fragment, StringComparison.Ordinal)); }

    /// <summary>Translation to English, as the game client makes it (Loc.ToEnglish).</summary>
    private static Func<string, string> BackToEnglish(string language)
    {
        var back = new Translator(language) { FromParts = false };
        foreach (string name in new[] { "client-ui", "system" })
        {
            var inverted = new Dictionary<string, string>(StringComparer.Ordinal);
            foreach ((string english, string own) in FlatJson.Parse(File.ReadAllText(Path.Combine(TestEnvironment.RepositoryRoot, "data", "i18n", language, name + ".json"), Encoding.UTF8)))
                if (own.Length > 0 && own != english) inverted.TryAdd(own, english);
            back.AddTable(inverted);
        }
        return text =>
        {
            // the game client reads Turkish and Chinese as UTF-8 (WireText.DecodeUtf8, one switch for the whole process); here the line is still Latin-1
            string read = text;
            try { read = new UTF8Encoding(false, true).GetString(Encoding.Latin1.GetBytes(text)); }
            catch (DecoderFallbackException) { }
            return back.TryTranslate(read, out string english) ? english : text;
        };
    }

    private async Task<GameClient> JoinAsync(string name, string language = "en")
    {
        var client = new GameClient(new GameClientOptions { Host = "127.0.0.1", ListPort = fixture.Server!.ListPort, Account = name, Password = "secret", Language = language });
        if (language != "en") client.ToEnglish = BackToEnglish(language);
        await client.JoinAsync(name);
        Assert.True(await client.PumpUntilAsync(() => client.World.Self.MoveCount > 0 && client.World.Views.Count > 0, Wait), "not in the world");
        return client;
    }

    private static async Task GoAsync(GameClient client, int scene)
    {
        client.Say("/go " + scene);
        Assert.True(await client.PumpUntilAsync(() => client.World.SceneId == scene && client.World.Self.MoveCount > 0, Wait), "did not reach " + scene);
        await client.PumpUntilAsync(() => false, TimeSpan.FromMilliseconds(400));
    }

    /// <summary>What a sinking leaves behind: a hull of one point, in the port the captain is brought to.</summary>
    private async Task WreckAsync(GameClient client, string name, int scene)
    {
        await GoAsync(client, scene);
        On(name, s => { s.SetShipHull(1); return true; });
        await client.PumpUntilAsync(() => false, TimeSpan.FromMilliseconds(400));
    }

    private static async Task<bool> DriveAsync(GameClient client, PlayerAutopilot pilot, Action step, Func<bool> until, double gameSeconds)
    {
        DateTime end = GameClock.UtcNow.AddSeconds(gameSeconds);
        while (GameClock.UtcNow < end)
        {
            client.Pump();
            pilot.Tick();
            step();
            if (until()) return true;
            await Task.Delay(15);
        }
        return until();
    }

    /// <summary>A hunter whose home is Athens, wrecked in London: mended in London, and out to sea again.</summary>
    private async Task HuntsAgainAsync(string name, WorldAtlas atlas, int repairedIn)
    {
        using GameClient client = await JoinAsync(name);
        await GoAsync(client, AthensDock);
        using var pilot = new PlayerAutopilot(client, atlas, TestEnvironment.ClientPath, Say, seed: 11);
        BotContext c = pilot.Context;
        pilot.Tick();
        var hunter = new PirateBehaviour();
        hunter.Start(c);
        await WreckAsync(client, name, LondonDock);
        using IDisposable faster = GameClock.Faster(5);
        BehaviourResult last = BehaviourResult.Running;
        void Step() { last = hunter.Tick(c); if (last != BehaviourResult.Running) hunter.Start(c); }
        int at = 0;
        Assert.True(await DriveAsync(client, pilot, Step, () => On(name, s => { at = s.Scene; return s.ShipHull == s.ShipHullMax; }), 400), "the wreck was never repaired");
        Assert.Equal(repairedIn, at);
        Assert.True(await DriveAsync(client, pilot, Step, () => c.See.AtSea, 400), "it did not go back to sea");
        Assert.True(Lines("travel failed") <= 2, $"{Lines("travel failed")} refused sailings");
    }

    private static int YardOf(WorldAtlas atlas, int port) => atlas.Npcs.First(n => WorldAtlas.PortOf(n.Scene) == port && n.Shop.ContainsKey(ViewId.Shipyard)).Scene;

    [Client070InstallFact]
    public Task Wrecked_in_London_with_its_home_in_Athens_it_uses_the_yard_of_London()
        => HuntsAgainAsync("itwreckyard", LazyAtlas.Value, YardOf(LazyAtlas.Value, London));

    [Client070InstallFact]
    public Task In_a_port_without_a_yard_the_Docker_mends_the_wreck()
    {
        WorldAtlas atlas = LoadAtlas();
        foreach (AtlasNpc npc in atlas.Npcs.Where(n => WorldAtlas.PortOf(n.Scene) == London)) npc.Shop.Remove(ViewId.Shipyard);
        return HuntsAgainAsync("itwreckdocker", atlas, LondonDock);
    }

    /// <summary>A ship whose repair costs silver, and none in the purse: the yard patches her, the hunt waits, and with silver she is
    /// mended whole and sails out.</summary>
    [Client070InstallFact]
    public async Task Without_silver_the_yard_patches_her_and_the_hunt_waits_until_he_can_pay()
    {
        const string name = "itwreckpoor";
        using GameClient client = await JoinAsync(name);
        await GoAsync(client, AthensDock);
        On(name, s => { s.EnsureFleet(); return true; });
        client.Say("/company blackpennant 9");
        await client.PumpUntilAsync(() => false, TimeSpan.FromMilliseconds(500));
        client.Say("/companyship blackpennant 4");
        await client.PumpUntilAsync(() => false, TimeSpan.FromSeconds(1));
        On(name, s => { s.OpenDock(); s.ChangeShip(2); return true; });
        await client.PumpUntilAsync(() => false, TimeSpan.FromMilliseconds(500));
        Say(On(name, s => $"tier {s.ShipTier}, hull {s.ShipHullMax}, repair free {s.ShipRepairFree}"));
        Assert.False(On(name, s => s.ShipRepairFree), "the ship is mended for nothing: the test proves nothing");
        using var pilot = new PlayerAutopilot(client, LazyAtlas.Value, TestEnvironment.ClientPath, Say, seed: 11);
        BotContext c = pilot.Context;
        pilot.Tick();
        var hunter = new PirateBehaviour();
        hunter.Start(c);
        await WreckAsync(client, name, LondonDock);
        On(name, s => { s.SetMoney(0); return true; });
        using IDisposable faster = GameClock.Faster(5);
        BehaviourResult last = BehaviourResult.Running;
        Assert.True(await DriveAsync(client, pilot, () => { if (last == BehaviourResult.Running) last = hunter.Tick(c); }, () => last != BehaviourResult.Running && Lines("no hunting with this ship yet") > 0, 400),
            $"no word of the unpaid repair (last {last})");
        Assert.Equal(BehaviourResult.Failed, last);
        int hull = On(name, s => s.ShipHull), most = On(name, s => s.ShipHullMax);
        Assert.InRange(hull, 2, most / 2);
        Assert.False(c.See.AtSea);
        // food for the 200 men the yard hires him: the server tops up the world's own bots at the Docker, not a test's captain
        On(name, s => { s.SetMoney(5_000_000); Assert.True(s.GiveItem("IDName00004590", 1500), "no room for provisions"); return true; });
        hunter.Start(c);
        void Step() { if (hunter.Tick(c) != BehaviourResult.Running) hunter.Start(c); }
        Assert.True(await DriveAsync(client, pilot, Step, () => c.See.AtSea, 500), "it did not go back to sea");
        Assert.Equal(most, On(name, s => s.ShipHull));
    }

    private sealed class Stubborn : Behaviour
    {
        public int Ticks;
        public override double Score(BotContext c) => 1;
        public override BehaviourResult Tick(BotContext c)
        {
            Ticks++;
            c.Nav.TravelTo(1000001);
            c.Nav.Update();
            return BehaviourResult.Running;
        }
    }

    private sealed class Ashore : Behaviour
    {
        public int Ticks;
        public override double Score(BotContext c) => 0.1;
        public override BehaviourResult Tick(BotContext c) { Ticks++; return BehaviourResult.Running; }
    }

    /// <summary>The guard for every behaviour: refused a few times in a row the plan is given up with one line, and another gets its turn.</summary>
    [Client070InstallFact]
    public async Task A_plan_that_is_refused_the_sea_again_and_again_is_given_up()
    {
        const string name = "itwreckguard";
        using GameClient client = await JoinAsync(name);
        await WreckAsync(client, name, LondonDock);
        using var pilot = new PlayerAutopilot(client, LazyAtlas.Value, TestEnvironment.ClientPath, Say, seed: 11);
        BotContext c = pilot.Context;
        var stubborn = new Stubborn();
        var ashore = new Ashore();
        UtilityBrain brain = new UtilityBrain().Add(stubborn, 1.0).Add(ashore, 1.0);
        using IDisposable faster = GameClock.Faster(5);
        await DriveAsync(client, pilot, () => brain.Tick(c), () => ashore.Ticks > 5, 200);
        Assert.True(ashore.Ticks > 5, $"nothing else got its turn; {Lines("travel failed")} refused sailings");
        Assert.InRange(Lines("travel failed"), 1, 5);
        Assert.Equal(1, Lines("the ship could not put to sea"));
    }

    /// <summary>Whole brains, as the world's bots have them: each gets its wreck mended where it is.</summary>
    [Client070InstallFact]
    public Task An_ordinary_pirate_has_its_wreck_mended_in_the_port_it_is_in() => MendedWhereItIsAsync("pirate", "itwreckbra");

    [Client070InstallFact]
    public Task An_ordinary_trader_has_its_wreck_mended_in_the_port_it_is_in() => MendedWhereItIsAsync("trader", "itwreckbrb");

    /// <summary>This persona does not care for repairs: only a wreck is mended.</summary>
    [Client070InstallFact]
    public Task An_ordinary_gatherer_has_its_wreck_mended_in_the_port_it_is_in() => MendedWhereItIsAsync("gatherer", "itwreckbrc");

    private async Task MendedWhereItIsAsync(string key, string name)
    {
        using GameClient client = await JoinAsync(name);
        await GoAsync(client, AthensDock);
        On(name, s => { s.SetMoney(20_000); return true; });
        using var pilot = new PlayerAutopilot(client, LazyAtlas.Value, TestEnvironment.ClientPath, Say, seed: 11);
        BotContext c = pilot.Context;
        Persona persona = PersonaCatalog.ByKey(key);
        c.Persona = persona;
        PersonaBrain brain = PersonaBrain.Create(persona);
        pilot.Tick();
        // the Docker of London has just refused him
        await WreckAsync(client, name, LondonDock);
        c.See.ShipWrecked = true;
        using IDisposable faster = GameClock.Faster(5);
        int at = 0;
        bool mended = await DriveAsync(client, pilot, () => brain.Tick(c), () => On(name, s => { at = s.Scene; return s.ShipHull > 1; }), 900);
        Say($"{key}: mended {mended} in {at}, {Lines("travel failed")} refused sailings, {brain.Brain.Current?.Name}");
        Assert.True(mended, $"{key}: never repaired, {Lines("travel failed")} refused sailings");
        Assert.Equal(London, WorldAtlas.PortOf(at));
        Assert.True(Lines("travel failed") <= 5, $"{Lines("travel failed")} refused sailings");
    }

    /// <summary>The player's own trade route with a wreck: it ends and says why, instead of running through its stops without a voyage.</summary>
    [Client070InstallFact]
    public Task A_players_trade_route_with_a_wreck_ends_and_says_why() => WreckedRouteAsync("itwreckroute", "en");

    /// <summary>The server's refusal comes in the player's language: a German captain asked the Docker again and again (Codex, 2026-12-30).</summary>
    [ClientInstallTheory]
    [InlineData("de")]
    [InlineData("tr")]
    [InlineData("zh")]
    public Task A_wrecked_route_ends_in_every_language(string language) => WreckedRouteAsync("itwreckro" + language, language);

    /// <summary>The yard's "Repair hull" option is found by its English words too.</summary>
    [ClientInstallTheory]
    [InlineData("de")]
    [InlineData("tr")]
    [InlineData("zh")]
    public async Task A_route_has_the_ship_repaired_in_every_language(string language)
    {
        string name = "itwreckfix" + language;
        using GameClient client = await JoinAsync(name, language);
        await GoAsync(client, AthensDock);
        On(name, s => { s.SetShipHull(s.ShipHullMax * 3 / 10); return true; });
        using var pilot = new PlayerAutopilot(client, LazyAtlas.Value, TestEnvironment.ClientPath, Say, seed: 11);
        var route = new TradeRoute { Name = "worn", Rounds = 1, Bribe = BribePolicy.Pay };
        foreach ((int port, string town) in new[] { (1024, "Athens"), (1026, "Istanbul") }) route.Stops.Add(new RouteStop { Port = port, Name = town });
        client.Say("/money 100000");
        await client.PumpUntilAsync(() => false, TimeSpan.FromMilliseconds(400));
        Assert.True(pilot.StartRoute(route), pilot.LastEnd);
        using IDisposable faster = GameClock.Faster(5);
        Assert.True(await DriveAsync(client, pilot, () => { }, () => On(name, s => s.ShipHull == s.ShipHullMax), 300), $"not repaired: {pilot.Status}, {pilot.LastEnd}");
    }

    /// <summary>A route without any order counted more than a thousand rounds in port within seconds (Codex, 2026-12-30).</summary>
    [Client070InstallFact]
    public async Task A_route_with_nothing_to_do_ends_and_says_so()
    {
        using GameClient client = await JoinAsync("itidleroute");
        await GoAsync(client, AthensDock);
        using var pilot = new PlayerAutopilot(client, LazyAtlas.Value, TestEnvironment.ClientPath, Say, seed: 11);
        var route = new TradeRoute { Name = "idle", Rounds = 0, RepairBelow = 0 };
        foreach ((int port, string town) in new[] { (1024, "Athens"), (1026, "Istanbul") }) route.Stops.Add(new RouteStop { Port = port, Name = town });
        Assert.True(pilot.StartRoute(route), pilot.LastEnd);
        Assert.True(await DriveAsync(client, pilot, () => { }, () => pilot.Mode == AutopilotMode.Off, 60), $"still running: {pilot.Route.RoundsDone} rounds");
        Assert.StartsWith("The route has nothing to do", pilot.LastEnd);
        Assert.InRange(pilot.Route.RoundsDone, 0, 1);
    }

    private async Task WreckedRouteAsync(string name, string language)
    {
        using GameClient client = await JoinAsync(name, language);
        await WreckAsync(client, name, LondonDock);
        using var pilot = new PlayerAutopilot(client, LazyAtlas.Value, TestEnvironment.ClientPath, Say, seed: 11);
        var route = new TradeRoute { Name = "wrecked", Rounds = 0, RepairBelow = 0, Bribe = BribePolicy.Pay };
        foreach ((int port, string town) in new[] { (1024, "Athens"), (1026, "Istanbul") })
            route.Stops.Add(new RouteStop { Port = port, Name = town, Orders = { new RouteOrder { Kind = OrderKind.Sell, Goods = "IDName00003428" } } });
        Assert.True(pilot.StartRoute(route), pilot.LastEnd);
        using IDisposable faster = GameClock.Faster(5);
        bool ended = await DriveAsync(client, pilot, () => { }, () => pilot.Mode == AutopilotMode.Off, 200);
        Assert.True(ended, $"still running: {pilot.Status}, {pilot.Route.RoundsDone} rounds without a voyage, {Lines("travel failed")} refused sailings");
        Assert.StartsWith("The ship is a wreck", pilot.LastEnd);
        Assert.Equal(0, pilot.Route.RoundsDone);
    }
}
