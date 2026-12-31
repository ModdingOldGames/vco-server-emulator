using OpenVCO.Bots.Behaviours;
using OpenVCO.Bots.Personas;
using OpenVCO.Client;
using OpenVCO.Protocol;
using VoyageCentury.Core.Configuration;
using VoyageCentury.Core.Data;
using VoyageCentury.Core.Hosting;
using VoyageCentury.Core.Population;
using VoyageCentury.Core.Sessions;
using Xunit;
using Xunit.Abstractions;

namespace OpenVCO.Integration.Tests;

/// <summary>
/// GM helpers for live checks in the original client (docs/bots.md "GM errands", docs/sea-combat.md) and the bots'
/// greeting manners: "/encounter armed raiding" (a rammer and a boarder), the colony siege flow with "/colonysiege",
/// "/botstall" (population bots open stalls around the GM), GreetingEtiquette (about one bot in four greets, once per player).
/// </summary>
[Collection("server")]
public sealed class GmErrandTests
{
    private static readonly TimeSpan Wait = TimeSpan.FromSeconds(10);

    private readonly ServerFixture _fixture;
    private readonly ITestOutputHelper _output;
    private readonly Dictionary<GameClient, List<string>> _log = new();

    public GmErrandTests(ServerFixture fixture, ITestOutputHelper output)
    {
        _fixture = fixture;
        _output = output;
    }

    private void Say(string line)
    {
        try { _output.WriteLine(line); } catch (InvalidOperationException) { }
    }

    private ServerContext Context => _fixture.Server!.Context;

    private World World => Context.World;

    private async Task<GameClient> JoinAsync(string account, int? listPort = null)
    {
        var client = new GameClient(new GameClientOptions { Host = "127.0.0.1", ListPort = listPort ?? _fixture.Server!.ListPort, Account = account, Password = "secret" });
        var log = new List<string>();
        client.SystemMessageReceived += message => { lock (log) log.Add(message.Text); };
        _log[client] = log;
        await client.JoinAsync(account);
        Assert.True(await client.PumpUntilAsync(() => client.World.Self.MoveCount > 0 && client.World.Views.Count > 0, Wait), "not in the world");
        return client;
    }

    private ClientSession Session(GameClient client, World? world = null)
        => (world ?? World).Sessions.First(s => s.Name.Equals(client.Options.Account, StringComparison.OrdinalIgnoreCase) && s.InWorld);

    private T OnServer<T>(Func<T> action, World? world = null)
    {
        lock ((world ?? World).Sync) return action();
    }

    private bool Heard(GameClient client, string fragment)
    {
        lock (_log[client]) return _log[client].Any(text => text.Contains(fragment, StringComparison.OrdinalIgnoreCase));
    }

    private static async Task Pump(GameClient client, int ms = 400) => await client.PumpUntilAsync(() => false, TimeSpan.FromMilliseconds(ms));

    [ClientInstallFact]
    public async Task Encounter_armed_raiding_brings_a_rammer_and_a_boarder_and_the_rammer_rams()
    {
        using GameClient client = await JoinAsync("gmram");
        client.Say("/ship 1024003");
        Assert.True(await client.PumpUntilAsync(() => client.World.SceneId == 1024003 && client.World.Self.MoveCount > 0, Wait), "not at sea");
        await Pump(client, 600);
        ClientSession session = Session(client);
        SeaWorld sea = SeaWorld.Of(Context);
        client.Say("/encounter armed raiding");
        Assert.True(await client.PumpUntilAsync(() => Heard(client, "Pirates!"), Wait), "no ambush");
        client.Command(SeaWorld.PirateAnswerCommand + " 0");
        Assert.True(await client.PumpUntilAsync(() => OnServer(() => sea.EncounterShipsOf(session).Count()) == 2, Wait), "not two pirate ships");
        List<SeaNpcState> ships = OnServer(() => sea.EncounterShipsOf(session).ToList());
        Assert.Contains(ships, s => s.Definition.Rams && s.Definition.Name.Contains("Armed"));
        Assert.Contains(ships, s => s.Definition.Boards && s.Definition.Name.Contains("Raiding"));
        OnServer(() => { session.SetShipHull(session.ShipHullMax); return 0; });
        Assert.True(await client.PumpUntilAsync(() => Heard(client, "rams your ship"), TimeSpan.FromSeconds(90)), "the Armed ship never rammed");
        client.Say("/encounter nonsense");
        Assert.True(await client.PumpUntilAsync(() => Heard(client, "no ship kind nonsense"), Wait) || Heard(client, "already under way"));
        OnServer(() => { foreach (SeaNpcState ship in sea.EncounterShipsOf(session).ToList()) sea.Despawn(ship.Definition.Id); return 0; });
    }

    [Client070InstallFact]
    public async Task Colony_siege_is_declared_started_fought_and_plunders_the_fund()
    {
        string tag = Guid.NewGuid().ToString("N")[..5];
        string attackers = "Atk" + tag, defenders = "Def" + tag;
        using GameClient attacker = await JoinAsync("sieger" + tag);
        using GameClient defender = await JoinAsync("keeper" + tag);
        ColonyDirectory colonies = ColonyDirectory.Of(Context);
        OnServer(() =>
        {
            GuildDirectory.Found(Context, attackers, new GuildMember { Name = Session(attacker).Name, Duty = GuildDuty.Leader }, "", 0);
            GuildDirectory.Found(Context, defenders, new GuildMember { Name = Session(defender).Name, Duty = GuildDuty.Leader }, "", 0);
            return 0;
        });
        attacker.Say("/colonysiege rival " + defenders);
        Assert.True(await attacker.PumpUntilAsync(() => Heard(attacker, "now belongs to " + defenders), Wait), "no rival colony");
        ColonyRecord colony = OnServer(() => colonies.OfGuild(defenders)!);
        long fund = colony.Fund;
        Assert.True(fund > 0);

        attacker.Say("/money 3000000");
        await Pump(attacker);
        Assert.Equal("Declaring a siege costs 1,000,000 silver coins. Do you pay?", await attacker.PayAsync(() => attacker.Say("/cmd Colony siege " + colony.Name)));
        Assert.True(await attacker.PumpUntilAsync(() => Heard(attacker, "lays siege to " + colony.Name), Wait), "siege not declared");
        Assert.Equal(attackers, colony.Besieger);
        string[] days = Enum.GetNames<DayOfWeek>();
        Assert.True(Heard(attacker, "starts now") || days.Any(d => Heard(attacker, "starts on " + d)), "the declaration names no English day");
        attacker.Say($"/colonysiege start {colony.Name} 5");
        Assert.True(await attacker.PumpUntilAsync(() => Heard(attacker, "The siege of " + colony.Name + " begins"), Wait), "no start announcement");
        Assert.True(await defender.PumpUntilAsync(() => Heard(defender, "The siege of " + colony.Name + " begins"), Wait), "the defenders did not hear it");

        // Both sides enter the colony (the besiegers may, locked or not) and may fight there.
        OnServer(() => { colony.Locked = true; return 0; });
        attacker.Say("/cmd Colony visit " + colony.Name);
        defender.Say("/cmd Colony visit " + colony.Name);
        int scene = OnServer(() => colonies.SceneOf(colony));
        Assert.True(await attacker.PumpUntilAsync(() => attacker.World.SceneId == scene, Wait), "the besieger is not in the colony");
        Assert.True(await defender.PumpUntilAsync(() => defender.World.SceneId == scene, Wait), "the owner is not in the colony");
        OnServer(() =>
        {
            ClientSession a = Session(attacker), d = Session(defender);
            Assert.NotNull(colonies.SiegeBetween(a, d));
            Assert.True(a.MayAttackPlayer(d, out _));
            colonies.SiegeKill(a, d);
            colonies.SiegeKill(a, d);
            colonies.SiegeKill(d, a);
            return 0;
        });
        Assert.Equal((2, 1), (colony.SiegeAttackerKills, colony.SiegeDefenderKills));
        int attackerFund = OnServer(() => GuildDirectory.Find(Context, attackers)!.Fund);
        attacker.Say("/colonysiege end " + colony.Name);
        Assert.True(await attacker.PumpUntilAsync(() => Heard(attacker, attackers + " wins the siege of " + colony.Name), Wait), "no result");
        long plunder = fund * ColonyDirectory.SiegePlunderPercent / 100;
        Assert.Equal(fund - plunder, colony.Fund);
        Assert.Equal(attackerFund + plunder, OnServer(() => GuildDirectory.Find(Context, attackers)!.Fund));
        Assert.Equal("", colony.Besieger);
        OnServer(() => { colonies.Remove(colony); return 0; });
    }

    [ClientInstallFact]
    public async Task Colonysiege_guild_founds_a_level_five_guild_for_the_gm()
    {
        string tag = Guid.NewGuid().ToString("N")[..5];
        using GameClient gm = await JoinAsync("gmguild" + tag);
        gm.Say("/colonysiege guild Gm" + tag);
        Assert.True(await gm.PumpUntilAsync(() => Heard(gm, "Gm" + tag + " founded (level 5"), Wait), "no guild");
        OnServer(() =>
        {
            Guild guild = GuildDirectory.Find(Context, "Gm" + tag)!;
            Assert.Equal(5, guild.Level);
            Assert.Equal(guild, Session(gm).Guild);
            return 0;
        });
        Assert.True(await gm.PumpUntilAsync(() => gm.World.Self.Properties.TryGetValue("ConsName", out object? n) && (string)n == "Gm" + tag, Wait), "ConsName not sent");
    }

    [Fact]
    public void About_one_bot_in_four_greets_and_each_greets_a_player_once()
    {
        GreetingEtiquette.Reset();
        DateTime now = new DateTime(2026, 12, 6, 12, 0, 0, DateTimeKind.Utc);
        Func<DateTime> clock = GreetingEtiquette.Clock;
        GreetingEtiquette.Clock = () => now;
        try
        {
            int greeters = 0, bots = 0;
            for (int i = 0; i < 700; i++)
            {
                Persona persona = PersonaCatalog.ByKey(PersonaCatalog.Keys[i % PersonaCatalog.Keys.Length]);
                if (GreetingEtiquette.IsGreeter(PersonaCatalog.NameFor(i) + i, persona)) greeters++;
                bots++;
            }
            double share = greeters / (double)bots;
            Say($"{greeters} of {bots} bots greet ({share:P0})");
            Assert.InRange(share, 0.18, 0.32);
            Assert.True(GreetingEtiquette.IsGreeter("Anyone", new Persona { GreetChance = 1 }));
            Assert.False(GreetingEtiquette.IsGreeter("Anyone", new Persona { GreetChance = 0 }));

            var always = new Persona { GreetChance = 1 };
            Assert.True(GreetingEtiquette.TryGreet("Marco", always, "Hero", 1024002));
            Assert.False(GreetingEtiquette.TryGreet("Marco", always, "Hero", 1024002));   // once per player
            Assert.False(GreetingEtiquette.TryGreet("Helena", always, "Hero", 1024002));  // the quay is quiet for a while
            now = now.AddSeconds(21);
            Assert.True(GreetingEtiquette.TryGreet("Helena", always, "Hero", 1024002));
            now = now.AddHours(1);
            Assert.False(GreetingEtiquette.TryGreet("Marco", always, "Hero", 1024002));   // still the same session
            GreetingEtiquette.RegisterBot("Diego");
            Assert.False(GreetingEtiquette.TryGreet("Marco", always, "Diego", 1024002));  // bots do not greet bots
            Assert.True(GreetingEtiquette.MayAnswerGreeting("Hero", 1024002));
            Assert.False(GreetingEtiquette.MayAnswerGreeting("Hero", 1024002));           // one answer to a "hi"
            Assert.False(GreetingEtiquette.MayAnswerGreeting("Diego", 1024002));          // nobody answers a bot's "hi"
            now = now.AddSeconds(31);
            Assert.True(GreetingEtiquette.MayAnswerGreeting("Hero", 1024002));
            Assert.True(GreetingEtiquette.MayChatter(1024002));
            Assert.False(GreetingEtiquette.MayChatter(1024002));                          // one idle line per scene at a time
            Assert.True(GreetingEtiquette.MayChatter(1024001));
            now = now.AddSeconds(16);
            Assert.True(GreetingEtiquette.MayChatter(1024002));
        }
        finally
        {
            GreetingEtiquette.Clock = clock;
            GreetingEtiquette.Reset();
        }
    }

    [ClientInstallFact]
    public async Task Botstall_brings_bots_that_open_stalls_around_the_gm()
    {
        string work = TestFolders.New("botstall");
        Directory.CreateDirectory(work);
        string root = TestEnvironment.RepositoryRoot;
        EmulatorSettings settings = EmulatorSettings.Load(root, Path.Combine(root, "config", "emulator.json"));
        settings.Admin.AllAccountsAreAdmins = true; // GM / QA commands drive the test
        settings.ClientPath = TestEnvironment.ClientPath!;
        settings.ListPort = 0;
        settings.GamePort = 0;
        settings.Bots.Enabled = false;
        settings.PlayerBots.Count = 0;
        settings.SeaCombat.Encounters = false;
        settings.AccountsFile = Path.Combine(work, "accounts.json");
        settings.GuildsFile = Path.Combine(work, "guilds.json");
        settings.LegacyCharactersFile = Path.Combine(work, "none.json");
        settings.Logging.File = Path.Combine(work, "emulator.log");
        settings.Population.Enabled = true;
        settings.Population.MinBotsAroundPlayer = 0; // the town crowd adds bots; the tests that count bots place their own
        settings.Population.Seed = 777;
        settings.Population.Guilds = false;
        settings.Population.Size = 4;
        settings.Population.MaxFullBots = 0; // nobody is promoted except by the GM errand
        settings.Population.InitialAgeDaysMax = 3;
        await using EmbeddedServer server = await EmbeddedServer.StartAsync(settings, default, new EmbeddedServerOptions { ConfigureLogging = false });
        BotPopulation population = server.Population!;
        DateTime deadline = GameClock.UtcNow.AddSeconds(60);
        while (population.Host == null && GameClock.UtcNow < deadline) await Task.Delay(100);
        Assert.NotNull(population.Host);
        using GameClient gm = await JoinAsync("stallgm", server.ListPort);
        // Athens Port (the live check: brains left the quay to grind before the server opened the stalls itself)
        gm.Say("/go 1024002");
        Assert.True(await gm.PumpUntilAsync(() => gm.World.SceneId == 1024002 && gm.World.Self.MoveCount > 0, Wait), "not in Athens Port");
        await Pump(gm, 800);
        gm.Say("/botstall 2 10");
        Assert.True(await gm.PumpUntilAsync(() => Heard(gm, "will open stalls here"), Wait), "no reply");
        List<ClientSession> stalls = new();
        Assert.True(await gm.PumpUntilAsync(() =>
        {
            stalls = OnServer(() => server.Context.World.Sessions.Where(s => s.InWorld && s.IsBot && s.Scene == 1024002 && s.StallOpen).ToList(), server.Context.World);
            return stalls.Count >= 2;
        }, TimeSpan.FromSeconds(90)), $"{stalls.Count} stall(s) open");
        (float x, float z) = OnServer(() => Session(gm, server.Context.World).Mover!.Now(), server.Context.World);
        foreach (ClientSession stall in stalls)
        {
            (float sx, float sz) = OnServer(() => stall.Mover!.Now(), server.Context.World);
            float distance = MathF.Sqrt((sx - x) * (sx - x) + (sz - z) * (sz - z));
            Say($"{stall.Name} opened a stall {distance:F1} m away");
            Assert.True(distance < 15f, $"{stall.Name} is {distance:F1} m away");
        }
        // the GM's client sees them (their entities may arrive a pump after the stalls opened on the server)
        Assert.True(await gm.PumpUntilAsync(() => gm.World.Players.Any(p => stalls.Any(s => s.Name == p.Name)), Wait), "the GM does not see the stall bots");
        // The booth finder (dlgFindBooth) lists their articles: an empty name lists every open stall, the bots' among them.
        gm.Command("FindSellItem ");
        Assert.True(await gm.PumpUntilAsync(() => gm.World.View(ClientSession.FindBoothView)?.Items.Values
            .Any(r => stalls.Any(s => s.Name == r["StallPlayerName"]?.ToString())) == true, Wait), "the booth finder does not list the bots' stalls");
        foreach (var row in gm.World.View(ClientSession.FindBoothView)!.Items.Values)
            Say($"finder: {row["StallPlayerName"]} {row["Name"]} x{row["Amount"]} at {row["ShowPrice"]} ({row["StallPlayerPosX"]},{row["StallPlayerPosZ"]})");
        // They stay: still open and still near half a minute later.
        await Pump(gm, 30_000);
        Assert.All(stalls, s => Assert.True(OnServer(() => s.InWorld && s.StallOpen && s.Scene == 1024002, server.Context.World), $"{s.Name} closed or left"));
        gm.Disconnect();
    }
}
