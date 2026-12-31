using OpenVCO.Bots;
using OpenVCO.Bots.Knowledge;
using OpenVCO.Bots.Navigation;
using OpenVCO.Formats.Navigation;
using OpenVCO.Bots.Personas;
using OpenVCO.Client;
using OpenVCO.Client.World;
using OpenVCO.Protocol;
using VoyageCentury.Core.Sessions;
using Xunit;
using Xunit.Abstractions;

namespace OpenVCO.Integration.Tests;

/// <summary>Playerbots (persona brains on headless clients) against the embedded server: they must make real progress.</summary>
[Collection("server")]
public sealed class PlayerBotTests
{
    private readonly ServerFixture _fixture;
    private readonly ITestOutputHelper _output;

    public PlayerBotTests(ServerFixture fixture, ITestOutputHelper output)
    {
        _fixture = fixture;
        _output = output;
    }

    private static WorldAtlas Atlas => LazyAtlas.Value;
    private static readonly Lazy<WorldAtlas> LazyAtlas = new(() => WorldAtlas.Load(Path.Combine(TestEnvironment.RepositoryRoot, "data", "game"),
        OpenVCO.Formats.ClientVersion.GeneratedFolderName(OpenVCO.Formats.ClientVersion.Detect(TestEnvironment.ClientPath))));

    private BotRunner Runner(string prefix, IReadOnlyList<Persona> personas, int seed)
    {
        var server = _fixture.Server!;
        for (int i = 0; i < personas.Count; i++)
            server.Settings.Bots.CharacterNames[BotRunner.AccountName(prefix, i + 1)] = personas[i].CharacterName;
        var runner = new BotRunner(new BotRunnerOptions
        {
            ListPort = server.ListPort,
            AccountPrefix = prefix,
            Seed = seed,
            ClientPath = TestEnvironment.ClientPath,
            Atlas = Atlas,
        }, i => PersonaBrain.Create(personas[i]));
        string logFile = Path.Combine(_fixture.WorkDirectory, prefix + "-bots.log");
        _output.WriteLine("bot log: " + logFile);
        runner.Log += line =>
        {
            string stamped = $"{GameClock.Now:HH:mm:ss.f} {line}";
            lock (runner) File.AppendAllText(logFile, stamped + Environment.NewLine);
            try { _output.WriteLine(stamped); } catch (InvalidOperationException) { }
        };
        return runner;
    }

    /// <summary>Logs the account in once (auto-provisioned), lets the test shape the character on the server, saves, logs out.</summary>
    private async Task PrepareCharacterAsync(string account, string name, Action<ClientSession> shape)
    {
        var server = _fixture.Server!;
        server.Settings.Bots.CharacterNames[account] = name;
        using (var client = new GameClient(new GameClientOptions { ListPort = server.ListPort, Account = account, Password = "bot" }))
        {
            await client.JoinAsync(name);
            await client.PumpUntilAsync(() => client.World.Self.MoveCount > 0, TimeSpan.FromSeconds(10));
            lock (server.Context.World.Sync)
            {
                ClientSession session = server.Context.World.Sessions.Single(s => s.Name == name);
                shape(session);
                session.Save();
            }
            client.Disconnect();
        }
        Assert.True(await WaitAsync(() => { lock (server.Context.World.Sync) return server.Context.World.Sessions.All(s => s.Name != name); }, TimeSpan.FromSeconds(10)));
    }

    /// <summary>Polls until the condition holds or a span of game time passes.</summary>
    private static Task<bool> WaitAsync(Func<bool> condition, TimeSpan timeout) => GameWait.UntilAsync(condition, timeout);

    [ClientInstallFact]
    public void Atlas_knows_the_way_from_Athens_City_to_another_port_by_sea()
    {
        Assert.DoesNotContain(Atlas.Problems, problem => !problem.StartsWith("missing", StringComparison.Ordinal));
        Assert.NotEmpty(Atlas.Links);
        Assert.Contains(Atlas.Npcs, npc => npc.Scene == 1024001 && npc.Shop.ContainsKey(ViewId.TradeGoods));
        List<RouteStep>? route = Atlas.Route(1024001, 1026002);
        Assert.NotNull(route);
        _output.WriteLine(string.Join(" > ", route!.Select(step => step.ToString())));
        Assert.Contains(route, step => step.Link != null && step.Link.Sail);
        Assert.Contains(route, step => Atlas.KindOf(step.Scene) == SceneKind.Ocean);
        Assert.Equal(1026002, route[^1].Scene);
        Assert.Null(Atlas.Route(1024001, 1026002, allowSea: false));
    }

    [ClientInstallFact]
    public void Navigation_grid_of_Athens_Port_routes_around_obstacles()
    {
        NavGrid? grid = NavGridCache.Get(TestEnvironment.ClientPath, 1024002);
        Assert.NotNull(grid);
        _output.WriteLine($"grid {grid!.Width}x{grid.Height} cell {grid.CellSize:F2} from ({grid.MinX:F0}, {grid.MinZ:F0}), {grid.OpenCells} open, source {grid.Source}");
        Assert.Equal("walk_patch", grid.Source);
        Assert.True(grid.IsWalkable(45.4f, -16.2f), "the start point of Athens Port is not walkable");
        Assert.True(grid.OpenCells > 1000);
        // Start point to the docker and to the city exit: paths exist and every waypoint is walkable.
        foreach ((float x, float z) in new[] { (-17f, -40f), (71f, -78f), (83f, -43f) })
        {
            List<(float X, float Z)>? path = grid.FindPath(45.4f, -16.2f, x, z);
            Assert.NotNull(path);
            _output.WriteLine($"to ({x}, {z}): {path!.Count} waypoints: " + string.Join(" ", path.Select(p => $"({p.X:F0},{p.Z:F0})")));
            Assert.All(path, point => Assert.True(grid.NearestWalkable(point.X, point.Z, 1) != null));
            (float fromX, float fromZ) = (45.4f, -16.2f);
            foreach ((float X, float Z) point in path)
            {
                Assert.True(grid.LineOfSight(fromX, fromZ, point.X, point.Z) || Distance(fromX, fromZ, point.X, point.Z) < 3f,
                    $"segment ({fromX:F1},{fromZ:F1})-({point.X:F1},{point.Z:F1}) crosses blocked cells");
                (fromX, fromZ) = point;
            }
        }
        // A blocked cell exists inside the grid's bounds (walls, water): the grid is not all open.
        Assert.True(grid.OpenCells < grid.Width * grid.Height);
    }

    private static float Distance(float ax, float az, float bx, float bz) => MathF.Sqrt((ax - bx) * (ax - bx) + (az - bz) * (az - bz));

    [ClientInstallFact]
    public async Task Persona_bots_grind_trade_craft_and_sail_with_real_progress()
    {
        var personas = new List<Persona>
        {
            PersonaCatalog.Grinder().Clone("Grindus"),
            PersonaCatalog.Trader().Clone("Tradia"),
            PersonaCatalog.Crafter().Clone("Craftor"),
            PersonaCatalog.Pirate().Clone("Piratus"),
            PersonaCatalog.Gatherer().Clone("Gatherix"),
        };
        foreach (Persona persona in personas) persona.Weights["Socialize"] = 0;
        personas[2].Weights["Gather"] = 0;
        personas[2].Weights["Trade"] = 0;
        personas[2].Weights["Grind"] = 0;
        personas[4].Weights["Craft"] = 0;
        personas[4].Weights["Grind"] = 0;
        personas[4].Weights["Trade"] = 0;
        // A crafter that already learned Foundry (lessons need a gathering skill first), and a gatherer with savings for a lesson.
        // Its own Pig Iron too: since ef44d6b the smith sells Pig Iron at the BBO price (2,000 silver), more than the crafter's 1,000,
        // and this crafter neither gathers nor trades, so without metal of its own it could make nothing.
        await PrepareCharacterAsync("ovbotit03", "Craftor", session =>
        {
            session.Character.LearnedSkills["SKILL_FOUNDRY"] = 1;
            Assert.True(session.GiveItem("IDName00003823", 6), "no Pig Iron");
        });
        await PrepareCharacterAsync("ovbotit05", "Gatherix", session => session.SetMoney(7000));
        BotRunner runner = Runner("ovbotit", personas, 7);
        // The trader's loop crosses the high seas from Athens to Istanbul and back to a counter: at the world-map speed of d71d216
        // (WorldMapCoordinateSpeed) that alone takes about 4.5 minutes, so the budget is 400 s (it was 200).
        using var stop = GameWait.Timeout(TimeSpan.FromSeconds(400));
        Task running = runner.RunAsync(personas.Count, stop.Token);
        Assert.True(await WaitAsync(() => runner.Bots.Count == personas.Count && runner.Bots.All(b => b.Status == BotStatus.Running), TimeSpan.FromSeconds(20)),
            "bots did not enter the world: " + string.Join(", ", runner.Bots.Select(b => $"{b.Name}={b.Status} {b.Error?.Message}")));
        // the bots' game minutes (voyages, walks, work) on a game clock four times faster
        using IDisposable faster = GameClock.Faster(4);
        BotStats Stats(int i) => runner.Bots[i].Stats!;

        bool Grinder() => Stats(0).Kills >= 1 && Stats(0).ExperienceGained > 0 && Stats(0).GoldLooted > 0;
        bool Trader() => Stats(1).TradeLoops >= 1 || (Stats(1).ItemsBought > 0 && Stats(1).Voyages >= 1 && Stats(1).PortsVisited >= 1);
        bool Crafter() => Stats(2).Crafted >= 1;
        bool Pirate() => Stats(3).Voyages >= 1 && Stats(3).Broadsides >= 1;
        string[] gathering = { "SKILL_MINING", "SKILL_LUMBER", "SKILL_PLANTING" };
        // With gathering districts in the content the gatherer must learn a gathering skill and work one; without them it searches.
        bool districts = Atlas.Nodes.Any(node => node.Scene / 1000 == 1024 && node.Scene % 1000 != 3);
        bool Gatherer() => Stats(4).Searches >= 3 && (!districts || gathering.Any(skill => runner.Bots[4].Context!.See.SkillLevel(skill) > 0));
        await WaitAsync(() => Grinder() && Trader() && Crafter() && Pirate() && Gatherer() && Stats(4).Gathered > 0, TimeSpan.FromSeconds(390));
        stop.Cancel();
        try { await running; } catch (OperationCanceledException) { }

        for (int i = 0; i < personas.Count; i++)
        {
            BotHandle bot = runner.Bots[i];
            _output.WriteLine($"{personas[i].CharacterName} ({personas[i].Key}) {bot.Status}: {bot.Stats}; nav: {bot.Context?.Nav.MovesIssued} moves, " +
                              $"{bot.Context?.Nav.GridPaths}/{bot.Context?.Nav.PathsPlanned} grid paths, {bot.Context?.Nav.LinksTaken} links, last failure '{bot.Context?.Nav.LastFailure}'");
            if (bot.Brain is PersonaBrain brain)
                _output.WriteLine("  " + string.Join(", ", brain.Brain.TimeIn.Select(t => $"{t.Key} {t.Value:F0}s")) + " | " + string.Join(" | ", brain.Brain.History.TakeLast(12)));
            Assert.NotEqual(BotStatus.Failed, bot.Status);
        }
        Assert.True(Grinder(), $"grinder made no progress: {Stats(0)}");
        Assert.True(Trader(), $"trader did not complete a buy and a sail to another port: {Stats(1)}");
        Assert.True(Crafter(), $"crafter crafted nothing: {Stats(2)}");
        Assert.True(Pirate(), $"pirate did not sail out and fire: {Stats(3)}");
        Assert.True(Gatherer(), $"gatherer did not learn a gathering skill and work a district: {Stats(4)}");
        Assert.True(Stats(1).ItemsBought > 0 && Stats(1).Money > 0);
        Assert.True(Stats(0).Money >= Stats(0).StartMoney, "the grinder lost money");
    }

    [ClientInstallFact]
    public async Task Socialite_answers_whispers_challenges_to_a_duel_follows_and_invites()
    {
        var server = _fixture.Server!;
        Persona persona = PersonaCatalog.Socialite().Clone("Sociala");
        persona.Weights["Grind"] = 0;
        BotRunner runner = Runner("ovbotso", new[] { persona }, 11);
        using var stop = new CancellationTokenSource(TimeSpan.FromSeconds(150));
        Task running = runner.RunAsync(1, stop.Token);

        using var human = new GameClient(new GameClientOptions { ListPort = server.ListPort, Account = "ittalker", Password = "pw" });
        var whispers = new List<ChatLine>();
        var scripts = new List<string>();
        // Incoming whispers arrive as private-channel chat (channel 5); channel 0 lines are the echoes of our own.
        human.ChatReceived += line => { if (line.Kind == ChatKind.Channel && line.Channel == (int)ChatChannel.Private) whispers.Add(line); };
        human.ScriptReceived += message => scripts.Add(message.Text);
        await human.JoinAsync("Talker");
        Assert.True(await human.PumpUntilAsync(() => human.World.Players.Any(p => p.Name == "Sociala"), TimeSpan.FromSeconds(20)), "the socialite never showed up");

        async Task<ChatLine?> AskAsync(string text, Func<ChatLine, bool>? match = null)
        {
            int before = whispers.Count;
            await human.PumpUntilAsync(() => false, TimeSpan.FromSeconds(1.2)); // the server's whisper interval
            human.Whisper("Sociala", text);
            ChatLine? reply = null;
            await human.PumpUntilAsync(() =>
            {
                reply = whispers.Skip(before).FirstOrDefault(line => line.Speaker == "Sociala" && (match == null || match(line)));
                return reply != null;
            }, TimeSpan.FromSeconds(10));
            _output.WriteLine($"Talker: {text} -> Sociala: {reply?.Text ?? "(nothing)"}");
            return reply;
        }

        Assert.NotNull(await AskAsync("hello there"));
        ChatLine? help = await AskAsync("help");
        Assert.NotNull(help);
        Assert.Contains("follow", help!.Text);
        // Duel: the bot challenges the player (a ShowQBox with the DuelAnswer commands); the player declines here.
        int beforeDuel = scripts.Count;
        ChatLine? duel = await AskAsync("duel", line => line.Text.Contains("duel", StringComparison.OrdinalIgnoreCase));
        Assert.NotNull(duel);
        Assert.True(await human.PumpUntilAsync(() => scripts.Skip(beforeDuel).Any(s => s.StartsWith("ShowQBox", StringComparison.Ordinal) && s.Contains("DuelAnswer 1")), TimeSpan.FromSeconds(10)),
            "no duel challenge from the bot");
        human.Command("DuelAnswer 0");

        // the player's settings refuse invitations and trades: the bot says so instead of claiming that it sent one
        human.Command("Switch Team");
        human.Command("Switch Exchange");
        foreach (string words in new[] { "party", "want to party up with me?" })
        {
            ChatLine? refused = await AskAsync(words);
            Assert.Equal("Your settings refuse team invitations (Ctrl+Q).", refused?.Text);
        }
        ChatLine? noTrade = null;
        for (int i = 0; i < 3 && noTrade?.Text.StartsWith("Your settings", StringComparison.Ordinal) != true; i++) noTrade = await AskAsync("trade");
        Assert.Equal("Your settings refuse trade requests (Ctrl+Q).", noTrade?.Text);
        human.Command("Switch Team");
        human.Command("Switch Exchange");

        // Party: the bot invites the player, who accepts the question box.
        int scriptCount = scripts.Count;
        Assert.NotNull(await AskAsync("party", line => line.Text.Contains("invit")));
        Assert.True(await human.PumpUntilAsync(() => scripts.Skip(scriptCount).Any(s => s.StartsWith("ShowQBox", StringComparison.Ordinal) && s.Contains("Sociala")), TimeSpan.FromSeconds(10)),
            "no team invitation from the bot");
        human.Command("Team 1");
        Assert.True(await human.PumpUntilAsync(() => human.World.Table("Team")?.Rows.Any(row => row.Length > 0 && Equals(row[0], "Sociala")) == true, TimeSpan.FromSeconds(10)),
            "the bot is not in the player's team");

        // Follow: the player walks away, the bot catches up.
        Assert.NotNull(await AskAsync("follow", line => line.Text.Contains("follow") || line.Text.Contains("behind")));
        (float x, float z) = (human.World.Self.X, human.World.Self.Z);
        (float tx, float tz) = (x + 7f, z - 5f);
        NavGrid? grid = NavGridCache.Get(TestEnvironment.ClientPath, human.World.SceneId);
        (float X, float Z)? open = grid?.NearestWalkable(tx, tz, 8);
        if (open != null) (tx, tz) = open.Value;
        human.MoveTo(tx, tz);
        await human.PumpUntilAsync(() => false, TimeSpan.FromSeconds(3));
        Entity bot = human.World.Players.Single(p => p.Name == "Sociala");
        Assert.True(await human.PumpUntilAsync(() =>
        {
            (float bx, float bz) = bot.PositionAt(GameClient.Now);
            return MathF.Sqrt((bx - tx) * (bx - tx) + (bz - tz) * (bz - tz)) < 4.5f;
        }, TimeSpan.FromSeconds(15)), "the bot did not follow");
        Assert.NotNull(await AskAsync("stop", line => line.Text.Contains("stay")));

        stop.Cancel();
        try { await running; } catch (OperationCanceledException) { }
        BotStats stats = runner.Bots[0].Stats!;
        _output.WriteLine("socialite: " + stats);
        Assert.True(stats.WhispersAnswered >= 6);
        Assert.True(stats.CommandsObeyed >= 4);
        Assert.True(stats.InvitesSent >= 1);
    }

    [ClientInstallFact]
    public async Task Server_exe_hosts_playerbots_with_the_playerbots_option()
    {
        string bin = Path.Combine(TestEnvironment.RepositoryRoot, "src", "VoyageCentury.Server", "bin");
        string? dll = Directory.Exists(bin)
            ? Directory.GetFiles(bin, "VoyageCentury.Server.dll", SearchOption.AllDirectories)
                .Where(path => !path.Contains(Path.DirectorySeparatorChar + "publish" + Path.DirectorySeparatorChar))
                .OrderByDescending(File.GetLastWriteTimeUtc).FirstOrDefault()
            : null;
        if (dll == null)
        {
            _output.WriteLine("VoyageCentury.Server.dll not built; nothing to spawn");
            return;
        }
        string work = TestFolders.New("pb");
        Directory.CreateDirectory(work);
        string config = Path.Combine(work, "emulator.json");
        await File.WriteAllTextAsync(config, System.Text.Json.JsonSerializer.Serialize(new
        {
            AccountsFile = Path.Combine(work, "accounts.json"),
            GuildsFile = Path.Combine(work, "guilds.json"),
            LegacyCharactersFile = Path.Combine(work, "none.json"),
            Logging = new { ConsoleLevel = "Info", File = Path.Combine(work, "emulator.log") },
            Admin = new { AllAccountsAreAdmins = true },
            Bots = new { Enabled = false },
        }));
        using var process = await OpenVCO.Client.Hosting.ServerProcess.StartAsync(new OpenVCO.Client.Hosting.ServerProcessOptions
        {
            ServerPath = dll,
            Root = TestEnvironment.RepositoryRoot,
            ClientPath = TestEnvironment.ClientPath,
            ExtraArguments = "--config \"" + config + "\" --playerbots 2 --personas socialite,grinder",
        });
        using var client = new GameClient(new GameClientOptions { ListPort = process.ListPort, Account = "pbwatcher", Password = "pw" });
        await client.JoinAsync("PbWatcher");
        string online = "";
        client.SystemMessageReceived += message => { if (message.Text.StartsWith("Online:", StringComparison.Ordinal)) online = message.Text; };
        DateTime deadline = GameClock.UtcNow.AddSeconds(25);
        while (GameClock.UtcNow < deadline && !(online.Contains("Marco") && online.Contains("Helena")))
        {
            client.Command("/who");
            await client.PumpUntilAsync(() => false, TimeSpan.FromSeconds(1));
        }
        _output.WriteLine(online);
        Assert.Contains("Marco", online);
        Assert.Contains("Helena", online);
        client.Disconnect();
        process.Stop();
        string accounts = await File.ReadAllTextAsync(Path.Combine(work, "accounts.json"));
        Assert.Contains("Marco", accounts);
        Assert.Contains("Helena", accounts);
    }

    // Audit 2, 31.6: a trade the player opens must be confirmed by the bot however long the player takes to fill it in
    // (the bot used to give up 60 s after the window opened and only confirmed after another "trade" whisper).
    [ClientInstallFact]
    public async Task Bot_confirms_a_trade_the_player_opened_even_after_a_minute()
    {
        var server = _fixture.Server!;
        Persona persona = PersonaCatalog.Socialite().Clone("Tradebot");
        foreach (string key in persona.Weights.Keys.ToList()) persona.Weights[key] = 0;
        BotRunner runner = Runner("ovbottr", new[] { persona }, 21);
        using var stop = GameWait.Timeout(TimeSpan.FromSeconds(150));
        Task running = runner.RunAsync(1, stop.Token);

        using var human = new GameClient(new GameClientOptions { ListPort = server.ListPort, Account = "ittrader2", Password = "pw" });
        var notices = new List<string>();
        human.SystemMessageReceived += message => { lock (notices) notices.Add(message.Text); };
        await human.JoinAsync("Trademan");
        Assert.True(await human.PumpUntilAsync(() => human.World.Players.Any(p => p.Name == "Tradebot"), TimeSpan.FromSeconds(20)), "the bot never showed up");
        human.Say("/bring Tradebot");
        await human.PumpUntilAsync(() => false, TimeSpan.FromSeconds(1));

        human.Command("Exchange Tradebot");
        Assert.True(await human.PumpUntilAsync(() => human.World.View(ViewId.TradeMine) != null, TimeSpan.FromSeconds(10)), "the bot did not accept the trade request");
        // The player takes longer than a minute (of game time, run fast: nobody acts meanwhile) before offering anything.
        using (GameClock.Faster(20)) await human.PumpForAsync(TimeSpan.FromSeconds(62));
        Assert.NotNull(human.World.View(ViewId.TradeMine));
        int slot = human.World.View(ViewId.BagItems)!.Items.Keys.First();
        human.Command($"SetExchange {ViewId.BagItems} {slot} 1");
        Assert.True(await human.PumpUntilAsync(() => human.World.View(ViewId.TradeMine)?.Items.Count > 0, TimeSpan.FromSeconds(5)), "offer not shown");
        human.Command("SureExchange");
        Assert.True(await human.PumpUntilAsync(() => human.World.View(ViewId.TradeTheirs)?.Properties.TryGetValue("IsReady", out object? r) == true && Convert.ToInt32(r) == 1,
            TimeSpan.FromSeconds(10)), "the bot did not tick Confirm after the offer changed");
        human.Command("DoExchange");
        bool done = await human.PumpUntilAsync(() => { lock (notices) return notices.Any(n => n.Contains("The trade with Tradebot is complete")); }, TimeSpan.FromSeconds(10));
        lock (notices) _output.WriteLine(string.Join(" | ", notices));
        Assert.True(done, "the bot did not complete the trade the player opened");
        stop.Cancel();
        try { await running; } catch (OperationCanceledException) { }
    }

    // Audit 2, 31.12: a pirate bot whose ship is a wreck asked the Shipyard Boss to sail off every 6 s forever. It must have
    // the ship repaired (Repair hull and sail + RepairShip) and stop pestering the docker.
    [ClientInstallFact]
    public async Task Pirate_bot_with_a_wrecked_ship_gets_it_repaired_instead_of_looping_on_sail_off()
    {
        var server = _fixture.Server!;
        Persona persona = PersonaCatalog.Pirate().Clone("Wrecka");
        string account = BotRunner.AccountName("ovbotwr", 1);
        int sunk = 0;
        await PrepareCharacterAsync(account, "Wrecka", session =>
        {
            session.EnsureShipState();
            sunk = VoyageCentury.Core.Sessions.SeaWorld.Of(server.Context).Data.Rules.SunkDurability;
            session.Character.ShipHull = sunk;
            session.Character.Money = 50000;
        });
        BotRunner runner = Runner("ovbotwr", new[] { persona }, 31);
        using var stop = new CancellationTokenSource(TimeSpan.FromSeconds(120));
        Task running = runner.RunAsync(1, stop.Token);
        bool repaired = await WaitAsync(() =>
        {
            lock (server.Context.World.Sync)
                return server.Context.World.Sessions.FirstOrDefault(s => s.Name == "Wrecka") is { } s && s.ShipHull > sunk;
        }, TimeSpan.FromSeconds(90));
        await Task.Delay(TimeSpan.FromSeconds(5));
        stop.Cancel();
        try { await running; } catch (OperationCanceledException) { }
        await using var stream = new FileStream(_fixture.LogFile, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
        using var reader = new StreamReader(stream);
        string log = await reader.ReadToEndAsync();
        int asks = log.Split('\n').Count(line => line.Contains("Wrecka picks dialogue option 4 of ") || line.Contains("Wrecka picks dialogue option 126 "));
        _output.WriteLine($"repaired {repaired}, sail-off asks {asks}");
        Assert.True(repaired, "the wrecked ship was never repaired");
        Assert.True(asks <= 4, $"the bot asked to sail off {asks} times");
    }
}
