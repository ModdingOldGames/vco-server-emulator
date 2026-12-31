using OpenVCO.Bots;
using OpenVCO.Bots.Knowledge;
using OpenVCO.Bots.Personas;
using OpenVCO.Client;
using OpenVCO.Client.World;
using OpenVCO.Protocol;
using VoyageCentury.Core.Configuration;
using VoyageCentury.Core.Hosting;
using VoyageCentury.Core.Population;
using VoyageCentury.Core.Sessions;
using Xunit;
using Xunit.Abstractions;

namespace OpenVCO.Integration.Tests;

/// <summary>
/// Party "summon" (docs/bots.md "Party summon") and friend-list bots that stay online while their player is
/// (docs/bots.md "Friend-list bots stay online"). Each test runs its own server with a small population.
/// </summary>
[Collection("server")]
public sealed partial class PartySummonTests
{
    private readonly ITestOutputHelper _output;

    public PartySummonTests(ITestOutputHelper output) => _output = output;

    private void Say(string line)
    {
        try { _output.WriteLine(line); } catch (InvalidOperationException) { }
    }

    private static Action<EmulatorSettings>? _adjust;

    private static async Task<(EmbeddedServer Server, string Work)> StartAsync(Action<PopulationSettings> configure)
    {
        string work = TestFolders.New("summon");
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
        settings.Population.MinBotsAroundPlayer = 0;
        settings.Population.Seed = 5151;
        settings.Population.Guilds = false;
        configure(settings.Population);
        _adjust?.Invoke(settings);
        EmbeddedServer server = await EmbeddedServer.StartAsync(settings, default, new EmbeddedServerOptions { ConfigureLogging = false });
        return (server, work);
    }

    private static async Task<bool> WaitAsync(Func<bool> condition, TimeSpan timeout, GameClient? pump = null)
    {
        DateTime deadline = GameClock.UtcNow + timeout;
        while (GameClock.UtcNow < deadline)
        {
            pump?.Pump();
            if (condition()) return true;
            await Task.Delay(100);
        }
        pump?.Pump();
        return condition();
    }

    private static async Task<GameClient> JoinAsync(EmbeddedServer server, string account, string name)
    {
        var client = new GameClient(new GameClientOptions { ListPort = server.ListPort, Account = account, Password = "pw" });
        await client.JoinAsync(name);
        await client.PumpUntilAsync(() => client.World.Self.MoveCount > 0, TimeSpan.FromSeconds(15));
        return client;
    }

    private static T Locked<T>(EmbeddedServer server, Func<T> read)
    {
        lock (server.Context.World.Sync) return read();
    }

    private static void Pin(EmbeddedServer server, PopulationBot bot, int scene, float x, float z)
    {
        BotPopulation population = server.Population!;
        lock (server.Context.World.Sync)
        {
            long now = population.Now;
            bot.Online = true;
            bot.SessionEnd = now + 7200;
            bot.Clock = now;
            bot.Activity = new PopulationActivity { Kind = ActivitySimulator.Idle, Scene = scene, X = x, Z = z, ToX = x, ToZ = z, Start = now, End = now + 3600 };
        }
    }

    private static void AllOffline(EmbeddedServer server)
    {
        BotPopulation population = server.Population!;
        lock (server.Context.World.Sync)
            foreach (PopulationBot other in population.Bots) { other.Online = false; other.SessionEnd = 0; other.NextPresenceCheck = population.Now + 86400; }
    }

    private static double Apart(EmbeddedServer server, string a, string b) => Locked(server, () =>
    {
        ClientSession? x = server.Context.World.FindPlayer(a), y = server.Context.World.FindPlayer(b);
        if (x?.Mover == null || y?.Mover == null || x.Scene != y.Scene) return double.MaxValue;
        (float ax, float az) = x.Mover.Now();
        (float bx, float bz) = y.Mover.Now();
        return Math.Sqrt((ax - bx) * (ax - bx) + (az - bz) * (az - bz));
    });

    /// <summary>
    /// A party bot in another scene is summoned by "all summon" in team chat: it is placed next to the leader at once (the
    /// FollowSummonSeconds fallback is set far away). Asked again while close, it only answers. Summoned while fighting the
    /// leader's target, it says it is finishing a fight first and comes when the fight is over.
    /// </summary>
    [ClientInstallFact]
    public async Task Party_summon_brings_the_bot_to_the_leader_and_waits_for_the_end_of_a_fight()
    {
        (EmbeddedServer server, _) = await StartAsync(p =>
        {
            p.Size = 4;
            p.MaxFullBots = 4;
            p.InitialAgeDaysMax = 2;
            p.FollowSummonSeconds = 900;
        });
        await using EmbeddedServer owner = server;
        BotPopulation population = server.Population!;
        Assert.True(await WaitAsync(() => population.Host != null, TimeSpan.FromSeconds(60)));
        AllOffline(server);
        PopulationBot bot = population.Bots[0];
        lock (server.Context.World.Sync) bot.Persona = "grinder";
        var city = server.Context.Data.Npcs.Values.First(n => n.Scene == 1024001);
        Pin(server, bot, 1024001, city.X + 2, city.Z + 2);
        using GameClient player = await JoinAsync(server, "summoner", "Summoner");
        var team = new List<(DateTime At, string Text)>();
        player.ChatReceived += line => { if (line.Kind == ChatKind.Channel && line.Channel == (int)ChatChannel.Team && line.Speaker == bot.Name) lock (team) team.Add((GameClock.UtcNow, line.Text)); };
        int home = player.World.SceneId;
        Assert.NotEqual(1024001, home);

        player.Command("TeamInvite " + bot.Name);
        Assert.True(await WaitAsync(() => Locked(server, () => server.Context.World.FindPlayer(bot.Name)?.Team?.Members.Any(m => m.Name == "Summoner") == true), TimeSpan.FromSeconds(45), player),
            $"{bot.Name} did not join the team ({bot.Tier})");
        await WaitAsync(() => false, TimeSpan.FromSeconds(3), player); // its party reflex sees the leader
        Say($"{bot.Name} joined in scene {Locked(server, () => server.Context.World.FindPlayer(bot.Name)?.Scene)}");

        // "all summon": placed next to the leader
        DateTime asked = GameClock.UtcNow;
        player.SayOn(ChatChannel.Team, "all summon");
        Assert.True(await WaitAsync(() => Apart(server, bot.Name, "Summoner") <= 5, TimeSpan.FromSeconds(10), player), $"{bot.Name} was not summoned (apart {Apart(server, bot.Name, "Summoner"):F1})");
        Assert.True(await WaitAsync(() => { lock (team) return team.Any(t => t.At >= asked); }, TimeSpan.FromSeconds(5), player), "no answer in team chat");
        Say($"summoned: {Apart(server, bot.Name, "Summoner"):F1} m from the leader; said {string.Join(" / ", team.Where(t => t.At >= asked).Select(t => t.Text))}");
        Assert.Equal(1, population.Host!.Handle(bot.Name)?.Stats?.Summoned);

        // asked again when close: an answer, no teleport. The team channel takes one line a second from a player (ClientSession.ChatAllowed).
        await WaitAsync(() => false, TimeSpan.FromSeconds(1.2), player);
        asked = GameClock.UtcNow;
        player.SayOn(ChatChannel.Team, bot.Name + " summon");
        Assert.True(await WaitAsync(() => { lock (team) return team.Any(t => t.At >= asked); }, TimeSpan.FromSeconds(5), player), "no answer when close");
        lock (team) Say("close: " + team.Last().Text);
        lock (team) Assert.Contains("here", team.Last().Text, StringComparison.OrdinalIgnoreCase);
        Assert.Equal(1, population.Host!.Handle(bot.Name)?.Stats?.Summoned);

        // a fight: the leader takes the party to a hunting ground and attacks; the bot assists
        HuntingGround ground = population.World.Grounds.Where(g => g.Scene != home && g.Scene / 1000 == 1024).OrderBy(g => g.MinLevel).FirstOrDefault()
                               ?? population.World.Grounds.Where(g => g.Scene != home).OrderBy(g => g.MinLevel).First();
        player.Say("/go " + ground.Scene);
        Assert.True(await WaitAsync(() => player.World.SceneId == ground.Scene, TimeSpan.FromSeconds(15), player));
        await WaitAsync(() => false, TimeSpan.FromSeconds(1.5), player);
        player.SayOn(ChatChannel.Team, "summon");
        Assert.True(await WaitAsync(() => Apart(server, bot.Name, "Summoner") <= 5, TimeSpan.FromSeconds(10), player), "not summoned into the hunting ground");
        bool fighting = false;
        for (int round = 0; round < 4 && !fighting; round++)
        {
            Entity? monster = player.World.Monsters.Where(m => m.Visible && m.Int("HP", 1) > 0)
                .OrderBy(m => Dist(m.PositionAt(GameClient.Now), player.World.Self.PositionAt(GameClient.Now))).FirstOrDefault();
            Assert.NotNull(monster);
            player.SayOn(ChatChannel.Team, "attack");
            player.Attack(monster!.Id);
            fighting = await WaitAsync(() =>
            {
                lock (server.Context.World.Sync)
                {
                    ClientSession? me = server.Context.World.FindPlayer("Summoner");
                    if (me != null) me.SetHp(me.MaxHp);
                    return server.Context.World.FindPlayer(bot.Name)?.AutoAttackTarget == monster.Id;
                }
            }, TimeSpan.FromSeconds(30), player);
        }
        Assert.True(fighting, $"{bot.Name} never joined the fight");
        // the leader leaves at once and summons: the bot finishes the fight first, then comes
        player.Say("/go " + home);
        Assert.True(await WaitAsync(() => player.World.SceneId == home, TimeSpan.FromSeconds(15), player));
        asked = GameClock.UtcNow;
        player.SayOn(ChatChannel.Team, "all summon");
        Assert.True(await WaitAsync(() => { lock (team) return team.Any(t => t.At >= asked); }, TimeSpan.FromSeconds(6), player), "no answer to the summon in a fight");
        string first;
        lock (team) first = team.First(t => t.At >= asked).Text;
        Say("in a fight: " + first);
        Assert.True(first.Contains("fight", StringComparison.OrdinalIgnoreCase) || first.Contains("killing", StringComparison.OrdinalIgnoreCase)
                    || first.Contains("dead", StringComparison.OrdinalIgnoreCase), $"the bot did not say it was finishing a fight: {first}");
        Assert.True(await WaitAsync(() => Apart(server, bot.Name, "Summoner") <= 5, TimeSpan.FromSeconds(PartyReflexLimit + 15), player), "the bot never came after its fight");
        lock (team) Say("after the fight: " + string.Join(" / ", team.Where(t => t.At >= asked).Select(t => t.Text)));
        player.Disconnect();
    }

    /// <summary>
    /// Marco and Helena answered "Coming to you." and never came (Codex, 2026-12-30): the server's fixed playerbots had no summon. One of them joins
    /// from another scene and is summoned, comes along when the captain changes the map, stays out of a dungeon it is too low for, goes back to its
    /// place and its own work when the party is over, and also when the server stops. No population here: they don't need it.
    /// </summary>
    [ClientInstallFact]
    public async Task A_fixed_playerbot_is_summoned_fetched_and_goes_back_to_its_place()
    {
        const int own = 1024001, open = 1503001, hurricane = 1601020;
        (EmbeddedServer server, _) = await StartAsync(p => { p.Enabled = false; p.FollowSummonSeconds = 4; });
        await using EmbeddedServer owner = server;
        string account = BotRunner.AccountName(server.Context.Settings.Bots.AccountPrefix, 1);
        Persona persona = PersonaCatalog.ForIndex(0, ["socialite"]);
        foreach (string key in persona.Weights.Keys.ToList()) persona.Weights[key] = key is "Defend" or "Rest" ? persona.Weights[key] : 0;
        string marco = persona.CharacterName;
        server.Context.Settings.Bots.CharacterNames[account] = marco;
        var atlas = WorldAtlas.Load(server.Context.Settings.Resolve(Path.Combine("data", "game")), Path.GetFileName(VoyageCentury.Core.Data.GeneratedContent.Folder(server.Context.Settings)));
        var runner = new BotRunner(new BotRunnerOptions { ListPort = server.ListPort, GamePort = server.GamePort, ClientPath = TestEnvironment.ClientPath, Atlas = atlas, Seed = 5 }, _ => PersonaBrain.Create(persona));
        var parties = new PlayerBotParties(server.Context);
        using var stop = new CancellationTokenSource();
        Task bots = runner.RunAsync(1, stop.Token, parties.Attach);
        Task ticks = Task.Run(async () => { while (!stop.IsCancellationRequested) { parties.Tick(); await Task.Delay(500); } });
        ClientSession? Bot() => server.Context.World.FindPlayer(marco);
        try
        {
            Assert.True(await WaitAsync(() => runner.Bots.Count > 0 && runner.Bots[0].Status == BotStatus.Running && Locked(server, () => Bot()?.InWorld == true), TimeSpan.FromSeconds(60)), "the bot did not come into the world");
            var city = server.Context.Data.Npcs.Values.First(n => n.Scene == own);
            Locked(server, () => { ClientSession s = Bot()!; Assert.True(s.IsBot); s.Travel(own); s.TeleportTo(city.X + 2, city.Z + 2); return 0; });
            await WaitAsync(() => false, TimeSpan.FromSeconds(4));
            Assert.Equal(own, Locked(server, () => Bot()!.Scene));
            using GameClient player = await JoinAsync(server, "fixedcaptain", "Fixedcaptain");
            Assert.NotEqual(own, player.World.SceneId);

            async Task JoinPartyAsync()
            {
                player.Command("TeamInvite " + marco);
                Assert.True(await WaitAsync(() => Locked(server, () => Bot()?.Team?.Members.Any(m => m.Name == "Fixedcaptain") == true), TimeSpan.FromSeconds(45), player), "it did not join the party");
                await WaitAsync(() => false, TimeSpan.FromSeconds(1.5), player);
                player.SayOn(ChatChannel.Team, "all summon");
                Assert.True(await WaitAsync(() => Apart(server, marco, "Fixedcaptain") <= 5, TimeSpan.FromSeconds(20), player), $"not summoned (apart {Apart(server, marco, "Fixedcaptain"):F1})");
            }

            await JoinPartyAsync();
            // it comes along without being called
            player.Say("/go " + open);
            Assert.True(await WaitAsync(() => player.World.SceneId == open, TimeSpan.FromSeconds(15), player));
            Assert.True(await WaitAsync(() => Locked(server, () => Bot()!.Scene) == open, TimeSpan.FromSeconds(30), player), $"it stayed in {Locked(server, () => Bot()!.Scene)}");
            // the same limits as for every other bot: Hurricane Island asks for bare hands 91, which only the captain has
            Locked(server, () =>
            {
                ClientSession captain = server.Context.World.FindPlayer("Fixedcaptain")!;
                captain.GrantSkill("SKILL_HAND", 91);
                Assert.True(captain.GiveItem("Prop00017", 1));
                Assert.True(InstanceDirectory.Of(server.Context).Admit(captain, hurricane));
                captain.Travel(hurricane);
                Assert.Equal(hurricane, captain.Scene);
                Assert.Equal("cannot enter", PartyFetch.Now(server.Context.World, marco));
                Assert.Equal(open, Bot()!.Scene);
                captain.Travel(open);
                Assert.Equal(open, captain.Scene);
                return 0;
            });
            // out of the party: back at its place, and its own master again
            player.Command("FallOut");
            Assert.True(await WaitAsync(() => Locked(server, () => Bot()?.Team == null), TimeSpan.FromSeconds(10), player), "still in the party");
            Assert.True(await WaitAsync(() => Locked(server, () => Bot()!.Scene) == own, TimeSpan.FromSeconds(70), player), "it did not go back");
            (float x, float z) = Locked(server, () => Bot()!.Mover!.Now());
            Assert.True(Dist((x, z), (city.X + 2, city.Z + 2)) < 30, $"back at {x:F0} {z:F0}, not at {city.X + 2:F0} {city.Z + 2:F0}");
            Assert.True(await WaitAsync(() => runner.Bots[0].Context!.Orders.PartyLeader == null && runner.Bots[0].Stats!.Behaviour != "Party", TimeSpan.FromSeconds(15), player), "it still thinks itself in the party");
            // the server stops while it is away with him
            player.Say("/go " + open);
            Assert.True(await WaitAsync(() => player.World.SceneId == open, TimeSpan.FromSeconds(15), player));
            await JoinPartyAsync();
            Assert.Equal(open, Locked(server, () => Bot()!.Scene));
            parties.BringBack();
            Assert.Equal(own, Locked(server, () => Bot()!.Scene));
            player.Disconnect();
        }
        finally
        {
            stop.Cancel();
            try { await Task.WhenAll(bots, ticks); } catch (OperationCanceledException) { }
        }
    }

    private const double PartyReflexLimit = OpenVCO.Bots.Behaviours.PartyReflex.SummonFightLimitSeconds;

    private static double Dist((float X, float Z) a, (float X, float Z) b) => Math.Sqrt((a.X - b.X) * (a.X - b.X) + (a.Z - b.Z) * (a.Z - b.Z));

    /// <summary>
    /// A bot on a player's friend list comes online (in the world) when the player logs in, wherever it is, stays online
    /// though nobody watches it and its session should have ended, and returns to the normal rotation after the grace once
    /// the player has logged out.
    /// </summary>
    [ClientInstallFact]
    public async Task Friend_list_bots_come_online_with_their_player_and_stay_until_after_the_player_leaves()
    {
        (EmbeddedServer server, _) = await StartAsync(p =>
        {
            p.Size = 4;
            p.MaxFullBots = 2;
            p.InitialAgeDaysMax = 1;
            p.DemoteGraceSeconds = 3;
            p.FriendGraceSeconds = 6;
        });
        await using EmbeddedServer owner = server;
        BotPopulation population = server.Population!;
        Assert.True(await WaitAsync(() => population.Host != null, TimeSpan.FromSeconds(60)));
        AllOffline(server);
        PopulationBot bot = population.Bots[1];
        var city = server.Context.Data.Npcs.Values.First(n => n.Scene == 1024001);
        lock (server.Context.World.Sync)
        {
            // offline, in another scene than the player will be
            bot.Activity = new PopulationActivity { Kind = ActivitySimulator.Offline, Scene = 1024001, X = city.X + 3, Z = city.Z, ToX = city.X + 3, ToZ = city.Z, Start = population.Now, End = population.Now + 3600 };
        }
        using (GameClient player = await JoinAsync(server, "palaccount", "Pal"))
        {
            Assert.NotEqual(1024001, player.World.SceneId);
            Assert.Null(Locked(server, () => server.Context.World.FindPlayer(bot.Name)));
            Locked(server, () => { server.Context.World.FindPlayer("Pal")!.ChangeFriend(bot.Name, add: true, blacklist: false); return 0; });
            Assert.True(await WaitAsync(() => Locked(server, () => server.Context.World.FindPlayer(bot.Name)?.InWorld == true), TimeSpan.FromSeconds(60), player),
                $"{bot.Name} did not come online ({bot.Tier}, online {bot.Online})");
            Assert.True(population.KeptForFriend(bot.Name));
            int scene = Locked(server, () => server.Context.World.FindPlayer(bot.Name)!.Scene);
            Say($"{bot.Name} came online in scene {scene} ({bot.Tier}); {string.Join(" | ", bot.History.TakeLast(3))}");
            // the friend list shows it online
            Assert.True(Locked(server, () => server.Context.World.FindPlayer("Pal")!.FriendRows().Any(r => (string)r[0] == bot.Name && ((int)r[1] & 1) != 0)),
                "the friend list does not show the bot online");
            // its session "ends" (bedtime) and nobody watches its scene: it stays anyway
            lock (server.Context.World.Sync) bot.SessionEnd = population.Now;
            await WaitAsync(() => false, TimeSpan.FromSeconds(10), player);
            Assert.True(Locked(server, () => server.Context.World.FindPlayer(bot.Name)?.InWorld == true), $"{bot.Name} logged off while its friend is online ({bot.Tier})");
            Assert.True(bot.Online);
            player.Disconnect();
        }
        // the player is gone: after the grace the bot is back in the normal rotation (demoted to the abstract tier)
        Assert.True(await WaitAsync(() => !population.KeptForFriend(bot.Name), TimeSpan.FromSeconds(20)), "still kept after the grace");
        Assert.True(await WaitAsync(() => Locked(server, () => server.Context.World.FindPlayer(bot.Name) == null && bot.Tier == BotTier.Abstract), TimeSpan.FromSeconds(40)),
            $"{bot.Name} stayed in the world after the grace ({bot.Tier})");
        Assert.True(bot.SessionEnd <= population.Now + 1800, "the session end was not handed back to the rotation");
        Say($"{bot.Name} back to the rotation: {string.Join(" | ", bot.History.TakeLast(3))}");
    }
}
