using OpenVCO.Client;
using OpenVCO.Protocol;
using VoyageCentury.Core.Configuration;
using VoyageCentury.Core.Data;
using VoyageCentury.Core.Hosting;
using VoyageCentury.Core.Logging;
using VoyageCentury.Core.Persistence;
using VoyageCentury.Core.Population;
using VoyageCentury.Core.Sessions;
using Xunit;
using Xunit.Abstractions;

namespace OpenVCO.Integration.Tests;

/// <summary>
/// Ephemeral bots for instanced PvP (docs/bots.md "Arena and battleground bots"), end to end: a headless real player queues
/// each mode (land 1v1, 2v2 and 5v5 alone, sea 1v1, an Honor cup, a team cup, the Roman Arena, a colony siege); the server
/// makes bots of the player's level band, the match starts with them, they fight by the mode's objective (damage, knock-outs,
/// kills), the match ends with a result and rewards, and the bots log out and vanish without being saved. Each test runs its
/// own server with a small population and full bots.
/// </summary>
[Collection("server")]
public sealed class ArenaBotTests
{
    private readonly ITestOutputHelper _output;

    public ArenaBotTests(ITestOutputHelper output) => _output = output;

    private void Say(string line)
    {
        try { _output.WriteLine(line); } catch (InvalidOperationException) { }
    }

    /// <summary>Game seconds per real second while a run's server is up: the fights, queues and fill timers all read the game
    /// clock, so a run sees the same game in a quarter of the wall time.</summary>
    private const double Speed = 4;

    private sealed record Run(EmbeddedServer Server, string Work, BotPopulation Population, ArenaDirectory Arenas, IDisposable Clock) : IAsyncDisposable
    {
        public ServerContext Context => Server.Context;

        public T Locked<T>(Func<T> read)
        {
            lock (Server.Context.World.Sync) return read();
        }

        public ClientSession Session(string name) => Server.Context.World.FindPlayer(name)!;

        public async ValueTask DisposeAsync()
        {
            Clock.Dispose();
            await Server.DisposeAsync();
        }
    }

    private static async Task<Run> StartAsync(Action<PopulationSettings>? configure = null)
    {
        string work = TestFolders.New("pvp");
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
        settings.Population.Size = 4;
        settings.Population.MinBotsAroundPlayer = 0;
        settings.Population.Seed = 777;
        settings.Population.Guilds = false;
        settings.Population.ArenaBots = true;
        settings.Population.ArenaFillSeconds = 2;
        settings.Population.RomanArenaBots = 3;
        settings.Population.CupFillTo = 4;
        settings.Population.CupFillLeadSeconds = 90;
        settings.Population.SiegeSideSize = 2;
        configure?.Invoke(settings.Population);
        if (Environment.GetEnvironmentVariable("VCO_POP_LOG") == "1") { Log.ConsoleLevel = LogLevel.Error; Log.Open(Path.Combine(work, "emulator.log")); settings.PlayerBots.Verbose = true; }
        EmbeddedServer server = await EmbeddedServer.StartAsync(settings, default, new EmbeddedServerOptions { ConfigureLogging = false });
        BotPopulation population = server.Population!;
        DateTime deadline = GameClock.UtcNow.AddSeconds(60);
        while (population.Host == null && GameClock.UtcNow < deadline) await Task.Delay(100);
        Assert.NotNull(population.Host);
        lock (server.Context.World.Sync)
            foreach (PopulationBot other in population.Bots) { other.Online = false; other.SessionEnd = 0; other.NextPresenceCheck = population.Now + 86400; }
        return new Run(server, work, population, ArenaDirectory.Of(server.Context), GameClock.Faster(Speed));
    }

    private static async Task<bool> WaitAsync(Func<bool> condition, TimeSpan timeout, params GameClient[] pump)
    {
        DateTime deadline = GameClock.UtcNow + timeout;
        while (GameClock.UtcNow < deadline)
        {
            foreach (GameClient client in pump) client.Pump();
            if (condition()) return true;
            await GameClock.Delay(100);
        }
        foreach (GameClient client in pump) client.Pump();
        return condition();
    }

    private static async Task<(GameClient Client, List<string> Heard)> JoinAsync(Run run, string account, string name)
    {
        var client = new GameClient(new GameClientOptions { ListPort = run.Server.ListPort, Account = account, Password = "pw" });
        var heard = new List<string>();
        client.SystemMessageReceived += message => { lock (heard) heard.Add(message.Text); };
        await client.JoinAsync(name);
        Assert.True(await client.PumpUntilAsync(() => client.World.Self.MoveCount > 0, TimeSpan.FromSeconds(15)), "not in the world");
        return (client, heard);
    }

    private static bool Heard(List<string> heard, string fragment)
    {
        lock (heard) return heard.Any(t => t.Contains(fragment, StringComparison.OrdinalIgnoreCase));
    }

    /// <summary>Statics of the arena rules the tests shorten (process-wide), restored afterwards.</summary>
    private sealed class ArenaClock : IDisposable
    {
        private readonly (int Prep, int Rounds, int Match, int Forfeit) _saved =
            (ArenaDirectory.PrepSeconds, ArenaDirectory.SoloRounds, ArenaDirectory.MatchSeconds, ArenaDirectory.CupForfeitSeconds);

        public ArenaClock(int prep, int rounds, int match)
        {
            ArenaDirectory.PrepSeconds = prep;
            ArenaDirectory.SoloRounds = rounds;
            ArenaDirectory.MatchSeconds = match;
            ArenaDirectory.CupForfeitSeconds = 120;
        }

        public void Dispose()
            => (ArenaDirectory.PrepSeconds, ArenaDirectory.SoloRounds, ArenaDirectory.MatchSeconds, ArenaDirectory.CupForfeitSeconds) = _saved;
    }

    /// <summary>The PvP bots of the run, with their sessions (in the world).</summary>
    private static List<string> PvpBots(Run run) => run.Locked(() => run.Arenas.PvpBots.Keys.ToList());

    /// <summary>The bots' brains' counters (attack clicks, potions, retreats, stunts, broadsides).</summary>
    private static string Stats(Run run, IEnumerable<string> names)
        => string.Join("; ", names.Select(n => run.Population.Host!.Handle(n)?.Context?.Stats is { } s
            ? $"{n}: swings {s.PvpSwings}, broadsides {s.Broadsides}, potions {s.PotionsUsed}, retreats {s.Retreats}, kites {s.Kites}, stunts {s.StuntsUsed}, doing {s.Behaviour}"
            : $"{n}: -"));

    private static int Swings(Run run, string name) => run.Population.Host!.Handle(name)?.Context?.Stats is { } s ? s.PvpSwings + s.Broadsides : 0;

    /// <summary>Every bot that was made is gone: no session, no population entry, no account, not in the saved files.</summary>
    private async Task AssertVanishedAsync(Run run, IReadOnlyCollection<string> bots, params GameClient[] pump)
    {
        Assert.True(await WaitAsync(() => run.Locked(() => bots.All(n => run.Context.World.FindPlayer(n) == null && run.Population.Bot(n) == null
                                                                         && run.Context.Accounts.FindCharacter(n) == null)), TimeSpan.FromSeconds(90), pump),
            "bots still around: " + string.Join(", ", run.Locked(() => bots.Where(n => run.Context.World.FindPlayer(n) != null || run.Population.Bot(n) != null)
                .Select(n => $"{n} (session {run.Context.World.FindPlayer(n)?.InWorld}, tier {run.Population.Bot(n)?.Tier}, running {run.Population.Host!.Running(n)}, duty {run.Arenas.PvpBots.GetValueOrDefault(n)}, {string.Join(" | ", run.Population.Bot(n)?.History ?? [])})").ToList())));
        run.Population.Save();
        run.Context.Accounts.Save();
        await Task.Delay(2500); // the account store coalesces writes (2 s)
        run.Context.Accounts.Save();
        string population = File.Exists(Path.Combine(run.Work, run.Context.Settings.Population.File)) ? File.ReadAllText(Path.Combine(run.Work, run.Context.Settings.Population.File)) : "";
        string accounts = File.Exists(Path.Combine(run.Work, "accounts.json")) ? File.ReadAllText(Path.Combine(run.Work, "accounts.json")) : "";
        foreach (string bot in bots)
        {
            Assert.DoesNotContain("\"" + bot + "\"", population);
            Assert.DoesNotContain("\"" + bot + "\"", accounts);
        }
        Assert.Empty(run.Locked(() => run.Arenas.PvpBots.Keys.ToList()));
        Say($"{bots.Count} bot(s) gone and not saved");
    }

    /// <summary>Waits for a match of the player, returns it; the other side is made of PvP bots.</summary>
    private async Task<ArenaDirectory.ArenaMatch> MatchAsync(Run run, string player, GameClient client, TimeSpan timeout)
    {
        var watch = System.Diagnostics.Stopwatch.StartNew();
        Assert.True(await WaitAsync(() => run.Locked(() => run.Arenas.MatchOf(run.Session(player)) != null), timeout, client), "no match started with bots");
        ArenaDirectory.ArenaMatch match = run.Locked(() => run.Arenas.MatchOf(run.Session(player))!);
        Say($"match started after {watch.Elapsed.TotalSeconds:F1} s: {string.Join(", ", match.FirstSide.Select(f => f.Name))} against {string.Join(", ", match.SecondSide.Select(f => f.Name))}");
        List<ClientSession> others = run.Locked(() => match.Fighters.Where(f => !f.Name.Equals(player, StringComparison.OrdinalIgnoreCase)).ToList());
        Assert.All(others, f => Assert.True(f.IsBot && run.Arenas.IsPvpBot(f.Name), $"{f.Name} is no PvP bot"));
        // the band rule of the crowd: bots of the player's total level +- the band
        (int level, int range) = run.Locked(() => run.Population.LevelBand(run.Session(player).Character));
        foreach (ClientSession bot in others)
        {
            int botLevel = run.Locked(() => run.Population.Progress.TotalLevel(bot.Character));
            Say($"{bot.Name}: level {botLevel} (player {level} +-{range}), weapon {run.Locked(() => run.Population.Progress.WornWeapon(bot.Character)) ?? "-"}, potions {run.Locked(() => bot.Character.Items?.Values.Where(s => run.Context.Data.HealOf(s.Name) > 0).Sum(s => s.Amount) ?? 0)}");
            Assert.True(botLevel >= Math.Max(1, level - range) && botLevel <= level + range,
                $"{bot.Name} level {botLevel} outside {level}+-{range}: {string.Join(" | ", run.Locked(() => run.Population.Bot(bot.Name)?.History ?? []))}");
            if (match.Sea) continue;
            // on land also his health and weapon skill (ARENA-01: 140 against 388 health at the same total level)
            (int hp, int skill, int botHp, int botSkill) = run.Locked(() =>
            {
                ClientSession me = run.Session(player);
                return (me.MaxHp, me.SkillLevel(me.FightingSkill()), bot.MaxHp, bot.SkillLevel(bot.FightingSkill()));
            });
            Say($"{bot.Name}: health {botHp} (player {hp}), weapon skill {botSkill} (player {skill})");
            Assert.InRange(botHp, hp * (1 - ActivitySimulator.FighterBand), hp * (1 + ActivitySimulator.FighterBand));
            Assert.InRange(botSkill, skill - Math.Max(1, skill * ActivitySimulator.FighterBand), skill + Math.Max(1, skill * ActivitySimulator.FighterBand));
        }
        return match;
    }

    /// <summary>Follows a match to its end, recording the damage each side dealt; returns (damage A, damage B).</summary>
    private static async Task<(long A, long B)> FollowAsync(Run run, ArenaDirectory.ArenaMatch match, TimeSpan timeout, GameClient client)
    {
        long a = 0, b = 0;
        Assert.True(await WaitAsync(() => run.Locked(() =>
        {
            a = Math.Max(a, match.DamageA);
            b = Math.Max(b, match.DamageB);
            return match.Over;
        }), timeout, client), "the match did not end");
        return (a, b);
    }

    [Client070InstallFact]
    public async Task Land_1v1_queue_alone_gets_a_bot_who_waits_out_the_preparation_and_fights()
    {
        using var clock = new ArenaClock(prep: 6, rounds: 1, match: 120);
        await using Run run = await StartAsync();
        (GameClient client, List<string> heard) = await JoinAsync(run, "pvpsolo1", "Gladius");
        using GameClient owner = client;
        int money = run.Locked(() => run.Session("Gladius").Money);
        client.Say("/cmd Arena land");
        Assert.True(await WaitAsync(() => Heard(heard, "wait for an opponent"), TimeSpan.FromSeconds(10), client), "not queued");
        ArenaDirectory.ArenaMatch match = await MatchAsync(run, "Gladius", client, TimeSpan.FromSeconds(120));
        string bot = run.Locked(() => match.OtherSide(run.Session("Gladius"))![0].Name);
        // the preparation: nobody lands a blow before FightFrom (the bot stands and tops up instead of attacking)
        Assert.True(await WaitAsync(() => run.Locked(() => GameClock.TickCount64 >= match.FightFrom), TimeSpan.FromSeconds(10), client));
        Assert.Equal(0, run.Locked(() => match.DamageA + match.DamageB));
        // a weakened player: the bot should finish him
        run.Locked(() => { ClientSession me = run.Session("Gladius"); me.SetHp(Math.Max(1, me.MaxHp / 4)); return 0; });
        (long mine, long theirs) = await FollowAsync(run, match, TimeSpan.FromSeconds(150), client);
        Say($"damage: player {mine}, bot {theirs}; {Stats(run, [bot])}");
        Assert.True(theirs > 0, "the bot dealt no damage");
        // the result: history and points / losses
        ArenaResult result = run.Locked(() => Systems070Directory.Of(run.Context).ArenaHistory.Last());
        Assert.Contains("Gladius", result.SideA.Concat(result.SideB));
        Assert.Contains(bot, result.SideA.Concat(result.SideB));
        Assert.Equal(0, result.Type);
        bool playerWon = result.Winner == (result.SideA.Contains("Gladius") ? 1 : 2);
        CharacterRecord me = run.Locked(() => run.Session("Gladius").Character);
        if (result.Winner == 0) Say("draw");
        else if (playerWon) Assert.Equal((ArenaDirectory.WinPoints, 1, money + ArenaDirectory.WinSilver), (me.ArenaPoints, me.ArenaWins, run.Locked(() => run.Session("Gladius").Money)));
        else Assert.Equal((0, 1), (me.ArenaPoints, me.ArenaLosses));
        Say($"winner side {result.Winner}: {(playerWon ? "the player" : "the bot")}");
        Assert.True(await WaitAsync(() => run.Locked(() => run.Session("Gladius").Copy == 0), TimeSpan.FromSeconds(10), client), "the player was not sent home");
        await AssertVanishedAsync(run, [bot], client);
    }

    [Client070InstallFact]
    public async Task A_skill_strikes_the_arena_bot_and_not_the_monster_beside_him()
    {
        using var clock = new ArenaClock(prep: 2, rounds: 1, match: 600);
        await using Run run = await StartAsync();
        (GameClient client, _) = await JoinAsync(run, "pvpskill1", "Retiarius");
        using GameClient owner = client;
        client.Say("/cmd Arena land");
        ArenaDirectory.ArenaMatch match = await MatchAsync(run, "Retiarius", client, TimeSpan.FromSeconds(120));
        Assert.True(await WaitAsync(() => run.Locked(() => GameClock.TickCount64 >= match.FightFrom), TimeSpan.FromSeconds(20), client));
        ClientSession me = run.Session("Retiarius");
        (ClientSession bot, MonsterDefinition beast) = run.Locked(() =>
        {
            ClientSession rival = match.OtherSide(me)![0];
            (float x, float z) = rival.Mover!.Now();
            me.MoveTo(x + 1, z);
            LandSkillTests.Arm(me, "US_SWORD1");
            return (rival, LandSkillTests.MonsterBeside(run.Context, me, 899_100_002));
        });
        await WaitAsync(() => false, TimeSpan.FromSeconds(2), client);
        await LandSkillTests.StrikesFollowTheTargetAsync(client, me, bot, beast, run.Context.World);
    }

    /// <summary>ARENA-01: a player strong in body for his total level gets a rival like him; the battle track plays from "Fight!"
    /// to the end, not in the preparation.</summary>
    [Client070InstallFact]
    public async Task A_strong_land_fighter_gets_a_rival_of_his_health_and_battle_music_from_the_start()
    {
        using var clock = new ArenaClock(prep: 6, rounds: 1, match: 120);
        await using Run run = await StartAsync();
        (GameClient client, _) = await JoinAsync(run, "pvpfair1", "Brawny");
        using GameClient owner = client;
        run.Locked(() =>
        {
            ClientSession me = run.Session("Brawny");
            me.GrantSkill("SKILL_HAND", 28);
            me.GrantSkill("SKILL_SWORD", 12);
            me.GrantSkill("SKILL_MINING", 40);
            string sword = run.Population.World.Weapons.Where(w => w.Skill == "SKILL_SWORD" && w.Level <= 1).OrderBy(w => w.Price).First().Item;
            run.Population.Progress.Wear(me.Character, sword);
            me.RefreshStats();
            Assert.Equal("SKILL_SWORD", me.FightingSkill());
            Assert.True(me.MaxHp >= 380, $"health {me.MaxHp}");
            return 0;
        });
        client.Say("/cmd Arena land");
        ArenaDirectory.ArenaMatch match = await MatchAsync(run, "Brawny", client, TimeSpan.FromSeconds(150));
        string bot = run.Locked(() => match.OtherSide(run.Session("Brawny"))![0].Name);
        Assert.False(run.Locked(() => GameClock.TickCount64 < match.FightFrom - 1000 && run.Session("Brawny").BattleMusicOn), "battle music in the preparation");
        Assert.True(await WaitAsync(() => run.Locked(() => run.Session("Brawny").BattleMusicOn), TimeSpan.FromSeconds(12), client), "no battle music in the round");
        Assert.True(run.Locked(() => GameClock.TickCount64 >= match.FightFrom));
        client.Say("/cmd Arena leave");
        Assert.True(await WaitAsync(() => run.Locked(() => match.Over && !run.Session("Brawny").BattleMusicOn), TimeSpan.FromSeconds(15), client), "the battle music did not stop");
        await AssertVanishedAsync(run, [bot], client);
    }

    /// <summary>High-level fighters: the first skill cap (31) must not hold the rival down, nor a player's profession health.</summary>
    [Client070InstallFact]
    public async Task A_veteran_gets_a_rival_of_his_health()
    {
        await using Run run = await StartAsync();
        (GameClient client, _) = await JoinAsync(run, "pvpvet1", "Veteran");
        using GameClient owner = client;
        for (int i = 0; i < 4; i++) await RivalAsync(run, client, 380, 12, 0);
        await RivalAsync(run, client, 700, 60, 0);
        await RivalAsync(run, client, 2300, 100, 100);
    }

    private async Task RivalAsync(Run run, GameClient client, int hp, int weapon, int profession)
    {
        var made = new TaskCompletionSource<PopulationBot?>(TaskCreationOptions.RunContinuationsAsynchronously);
        var world = run.Context.Settings.World;
        run.Population.SpawnEphemeral(new BotPopulation.EphemeralOrder
        {
            For = "Veteran", Level = 40, Like = new FighterMark(hp, weapon, 20, profession),
            Place = () => (world.StartScene, world.StartX, world.StartY, world.StartZ), Done = bot => made.TrySetResult(bot),
        });
        PopulationBot? rival = await made.Task.WaitAsync(TimeSpan.FromMinutes(3));
        Assert.NotNull(rival);
        Assert.True(await WaitAsync(() => run.Locked(() => run.Context.World.FindPlayer(rival.Name) is { InWorld: true }), TimeSpan.FromSeconds(30), client), "the rival did not log in");
        (int botHp, int skill) = run.Locked(() => { ClientSession s = run.Session(rival.Name); return (s.MaxHp, s.SkillLevel(s.FightingSkill())); });
        Say($"{rival.Name}: health {botHp} (wanted {hp}), weapon skill {skill} (wanted {weapon})");
        run.Locked(() => { run.Population.Dismiss(rival.Name); return 0; });
        Assert.InRange(botHp, hp * (1 - ActivitySimulator.FighterBand), hp * (1 + ActivitySimulator.FighterBand));
        Assert.InRange(skill, weapon * (1 - ActivitySimulator.FighterBand), weapon * (1 + ActivitySimulator.FighterBand));
    }

    [Client070InstallFact]
    public async Task Sea_1v1_bot_captain_fights_with_broadsides_and_the_match_ends_with_a_result()
    {
        using var clock = new ArenaClock(prep: 0, rounds: 1, match: 75);
        await using Run run = await StartAsync();
        (GameClient client, List<string> heard) = await JoinAsync(run, "pvpsea1", "Corsair");
        using GameClient owner = client;
        client.Say("/cmd Arena sea");
        ArenaDirectory.ArenaMatch match = await MatchAsync(run, "Corsair", client, TimeSpan.FromSeconds(120));
        Assert.True(match.Sea);
        string bot = run.Locked(() => match.OtherSide(run.Session("Corsair"))![0].Name);
        Assert.True(await WaitAsync(() => run.Locked(() => run.Session("Corsair").AtSea && run.Session(bot).AtSea), TimeSpan.FromSeconds(15), client), "not both at sea");
        run.Locked(() => { ClientSession me = run.Session("Corsair"); me.SetShipHull(Math.Max(1, me.ShipHullMax / 6)); return 0; });
        (long mine, long theirs) = await FollowAsync(run, match, TimeSpan.FromSeconds(120), client);
        Say($"damage: player {mine}, bot {theirs}; {Stats(run, [bot])}");
        Assert.True(theirs > 0, "the bot's broadsides did no damage");
        Assert.True(run.Population.Host!.Handle(bot) == null || Swings(run, bot) > 0);
        ArenaResult result = run.Locked(() => Systems070Directory.Of(run.Context).ArenaHistory.Last());
        Assert.Equal(1, result.Type);
        Assert.Contains(bot, result.SideA.Concat(result.SideB));
        await AssertVanishedAsync(run, [bot], client);
    }

    [Client070InstallFact]
    public async Task Team_2v2_alone_gets_a_bot_mate_and_a_bot_party_that_focus_fire()
        => await TeamAsync(2, "pvpteam2", "Duo");

    [Client070InstallFact]
    public async Task Team_5v5_alone_gets_four_bot_mates_and_a_bot_party()
        => await TeamAsync(5, "pvpteam5", "Penta");

    private async Task TeamAsync(int size, string account, string name)
    {
        using var clock = new ArenaClock(prep: 0, rounds: 1, match: 70);
        await using Run run = await StartAsync();
        (GameClient client, List<string> heard) = await JoinAsync(run, account, name);
        using GameClient owner = client;
        client.Say($"/cmd Arena team land {size}");
        Assert.True(await WaitAsync(() => Heard(heard, "Looking for"), TimeSpan.FromSeconds(10), client), "no team fill");
        Assert.True(await WaitAsync(() => run.Locked(() => run.Session(name).Team?.Members.Count == size), TimeSpan.FromSeconds(150), client), "the party was not completed");
        ArenaDirectory.ArenaMatch match = await MatchAsync(run, name, client, TimeSpan.FromSeconds(150));
        Assert.True(match.Team);
        Assert.Equal((size, size), (match.FirstSide.Count, match.SecondSide.Count));
        List<string> bots = PvpBots(run);
        Assert.Equal(2 * size - 1, bots.Count);
        // focus fire: the side's focus is one foe at a time, and the bots attack (both sides deal damage)
        var foci = new HashSet<string>();
        long a = 0, b = 0;
        Assert.True(await WaitAsync(() => run.Locked(() =>
        {
            a = Math.Max(a, match.DamageA);
            b = Math.Max(b, match.DamageB);
            if (!match.Over)
                foreach (ClientSession bot in match.Fighters.Where(f => f.IsBot && match.Standing(f)))
                    if (bot.AutoAttackPlayer is { } aimed) foci.Add((match.FirstSide.Contains(bot) ? "A>" : "B>") + aimed.Name);
            return match.Over;
        }), TimeSpan.FromSeconds(140), client), "the team match did not end");
        Say($"damage A {a}, B {b}; targets seen {string.Join(", ", foci)}; {Stats(run, bots)}");
        Assert.True(a > 0 && b > 0, "a side dealt no damage");
        ArenaResult result = run.Locked(() => Systems070Directory.Of(run.Context).ArenaHistory.Last());
        Assert.Equal(2, result.Type);
        Assert.Equal(size, result.SideA.Count);
        Say($"result: winner {result.Winner}, knock-outs {result.KnockOutsA}:{result.KnockOutsB}");
        if (result.Winner != 0)
        {
            List<string> winners = result.Winner == 1 ? result.SideA : result.SideB;
            if (winners.Contains(name)) Assert.Equal(ArenaDirectory.TeamWinPoints, run.Locked(() => run.Session(name).Character.ArenaPoints));
        }
        await AssertVanishedAsync(run, bots, client);
        Assert.Null(run.Locked(() => run.Session(name).Team));
    }

    [Client070InstallFact]
    public async Task Honor_cup_is_filled_with_bots_played_out_and_crowned()
    {
        using var clock = new ArenaClock(prep: 0, rounds: 1, match: 45);
        await using Run run = await StartAsync();
        HonorArenaRule honor = run.Context.Data.Research070.Arenas.Honor;
        (int minLevel, long fee) = (honor.MinLevel, honor.Fee);
        honor.MinLevel = 0;
        honor.Fee = 1000;
        try
        {
            (GameClient client, List<string> heard) = await JoinAsync(run, "pvpcup1", "Laurel");
            using GameClient owner = client;
            await client.PayAsync(() => client.Say("/cmd Arena cup land"));
            Assert.True(await WaitAsync(() => Heard(heard, "is entered for the land arena cup"), TimeSpan.FromSeconds(10), client), "not entered");
            ArenaCup cup = run.Locked(() => run.Arenas.OpenCup(0)!);
            run.Locked(() => cup.StartsAt = GameClock.UnixSeconds + 3);
            Assert.True(await WaitAsync(() => run.Locked(() => cup.Entrants.Count >= 4), TimeSpan.FromSeconds(150), client), "the cup was not filled");
            List<string> bots = PvpBots(run);
            Say($"entrants: {string.Join(", ", run.Locked(() => cup.Entrants.Select(e => e.Label).ToList()))}");
            Assert.Equal(3, bots.Count);
            Assert.True(await WaitAsync(() => run.Locked(() => cup.State == ArenaCup.Done), TimeSpan.FromSeconds(400), client), $"the cup did not finish ({run.Locked(() => run.Arenas.CupStatus(0))})");
            Say($"champion {cup.Champion}, runner-up {cup.RunnerUp}, third {cup.Third}, fourth {cup.Fourth}; {Stats(run, bots)}");
            Assert.NotEqual("", cup.Champion);
            // The crowning is sent with the last result: give the client time to read it (the state is seen on the server first).
            Assert.True(await WaitAsync(() => Heard(heard, $"{cup.Champion} wins the land arena cup"), TimeSpan.FromSeconds(10), client), "no crowning announced");
            Assert.True(cup.Units.Skip(1).All(u => u.A.Length == 0 && u.B.Length == 0 || u.Winner != 0));
            Assert.True(cup.Units.Skip(1).Count(u => u.Winner != 0 && !u.Walkover) >= 3, "pairings were walkovers, not fights");
            if (cup.Champion == "Laurel") Assert.True(run.Locked(() => run.Session("Laurel").Character.ArenaPoints) >= ArenaDirectory.CupChampionPoints);
            await AssertVanishedAsync(run, bots, client);
        }
        finally
        {
            (honor.MinLevel, honor.Fee) = (minLevel, fee);
        }
    }

    [Client070InstallFact]
    public async Task Team_cup_alone_gets_a_mate_and_bot_teams_and_is_played_out()
    {
        using var clock = new ArenaClock(prep: 0, rounds: 1, match: 45);
        await using Run run = await StartAsync();
        (GameClient client, List<string> heard) = await JoinAsync(run, "pvpcup2", "Banner");
        using GameClient owner = client;
        client.Say("/cmd Arena cup team land");
        Assert.True(await WaitAsync(() => Heard(heard, "is entered for the team land arena cup"), TimeSpan.FromSeconds(150), client), "the team was not entered");
        ArenaCup cup = run.Locked(() => run.Arenas.OpenCup(2)!);
        run.Locked(() => cup.StartsAt = GameClock.UnixSeconds + 3);
        Assert.True(await WaitAsync(() => run.Locked(() => cup.Entrants.Count >= 4), TimeSpan.FromSeconds(150), client), "the team cup was not filled");
        List<string> bots = PvpBots(run);
        Say($"entrants: {string.Join(", ", run.Locked(() => cup.Entrants.Select(e => e.Label).ToList()))}");
        Assert.Equal(7, bots.Count);
        Assert.True(await WaitAsync(() => run.Locked(() => cup.State == ArenaCup.Done), TimeSpan.FromSeconds(420), client), $"the team cup did not finish ({run.Locked(() => run.Arenas.CupStatus(2))})");
        Say($"champion {cup.Champion}, runner-up {cup.RunnerUp}; {Stats(run, bots)}");
        Assert.NotEqual("", cup.Champion);
        Assert.True(cup.Units.Skip(1).Count(u => u.Winner != 0 && !u.Walkover) >= 3, "pairings were walkovers, not fights");
        // The crowning is sent with the last result: give the client time to read it (the state is seen on the server first).
        Assert.True(await WaitAsync(() => Heard(heard, "wins the team land arena cup"), TimeSpan.FromSeconds(10), client), "no crowning announced");
        await AssertVanishedAsync(run, bots, client);
    }

    [Client070InstallFact]
    public async Task Roman_arena_bots_hunt_for_knock_outs_and_leave_when_it_closes()
    {
        // equal bots with eight potions each can trade blows for many minutes: one potion each keeps the test short
        int potions = ArenaDirectory.BotPotions;
        ArenaDirectory.BotPotions = 1;
        try { await RomanAsync(); }
        finally { ArenaDirectory.BotPotions = potions; }
    }

    private async Task RomanAsync()
    {
        await using Run run = await StartAsync();
        (GameClient client, List<string> heard) = await JoinAsync(run, "pvproman1", "Maximus");
        using GameClient owner = client;
        // a seasoned fighter, so the crowd is of his band: with BBO's attack (the weapon skill adds nothing below 11) and no
        // recovery in a fight, fresh characters land 1-2 HP a blow and level up (a full refill) faster than anyone falls
        run.Locked(() =>
        {
            ClientSession me = run.Session("Maximus");
            Research070Helpers.SetSkill(run.Context, me, "SKILL_SWORD", 24);
            Research070Helpers.SetSkill(run.Context, me, "SKILL_HAND", 16);
            me.RefreshStats();
            return 0;
        });
        Say($"Maximus: total level {run.Locked(() => run.Population.Progress.TotalLevel(run.Session("Maximus").Character))}");
        run.Locked(() => run.Arenas.OpenRoman(true));
        client.Say("/cmd Arena roman");
        Assert.True(await WaitAsync(() => run.Locked(() => run.Arenas.InRoman(run.Session("Maximus"))), TimeSpan.FromSeconds(10), client), "not in the Roman Arena");
        Assert.True(await WaitAsync(() => run.Locked(() => run.Context.World.Sessions.Count(s => s.IsBot && run.Arenas.InRoman(s))) >= 3, TimeSpan.FromSeconds(150), client), "no bots in the Roman Arena");
        List<string> bots = PvpBots(run);
        Say($"Roman Arena bots: {string.Join(", ", bots)}");
        // the kit is the number of potions BotPotions says, not what a bot gathered on top (it brought 5 to 23)
        Assert.All(bots, b => Assert.InRange(run.Locked(() => run.Session(b).Character.Items!.Values.Where(s => run.Context.Data.HealOf(s.Name) > 0).Sum(s => s.Amount)), 0, ArenaDirectory.BotPotions));
        // a weakened fighter is the prey the others should pick
        string prey = bots[0];
        run.Locked(() => { ClientSession s = run.Session(prey); s.SetHp(Math.Max(1, s.MaxHp / 5)); return 0; });
        long nextSnapshot = 0;
        Assert.True(await WaitAsync(() => run.Locked(() =>
            {
                if (GameClock.TickCount64 >= nextSnapshot)
                {
                    nextSnapshot = GameClock.TickCount64 + 15000;
                    Say(string.Join("; ", run.Context.World.Sessions.Where(s => run.Arenas.InRoman(s)).Select(s =>
                    {
                        ClientSession? t = s.AutoAttackPlayer;
                        string far = t?.Mover != null && s.Mover != null ? $"{MathF.Sqrt(MathF.Pow(t.Mover.Now().X - s.Mover.Now().X, 2) + MathF.Pow(t.Mover.Now().Z - s.Mover.Now().Z, 2)):F1} m" : "-";
                        return $"{s.Name} {s.Hp}/{s.MaxHp} -> {t?.Name ?? "-"} {far}";
                    })));
                }
                return run.Arenas.Roman!.Kills.Where(k => bots.Contains(k.Key)).Sum(k => k.Value);
            }) >= 1, TimeSpan.FromSeconds(420), client), // low levels come fast, and a level-up refills HP: knock-outs take minutes
            $"the bots knocked nobody out: {Stats(run, bots)}");
        Say($"ranking: {string.Join(", ", run.Locked(() => run.Arenas.RomanRanking().Select(r => $"{r.Name} {r.Kills}").ToList()))}; {Stats(run, bots)}");
        string closing = run.Locked(() => run.Arenas.CloseRoman());
        Say(closing);
        Assert.Contains("European War God", closing);
        Assert.True(await WaitAsync(() => run.Locked(() => !run.Arenas.InRoman(run.Session("Maximus"))), TimeSpan.FromSeconds(10), client));
        await AssertVanishedAsync(run, bots, client);
    }

    [Client070InstallFact]
    public async Task Colony_siege_gets_mercenaries_on_both_sides_who_fight_for_kills()
    {
        await using Run run = await StartAsync();
        string tag = Guid.NewGuid().ToString("N")[..5];
        string attackers = "Atk" + tag, defenders = "Def" + tag;
        (GameClient client, List<string> heard) = await JoinAsync(run, "pvpsiege" + tag, "Sieger" + tag);
        using GameClient owner = client;
        string me = "Sieger" + tag;
        ColonyDirectory colonies = ColonyDirectory.Of(run.Context);
        run.Locked(() =>
        {
            GuildDirectory.Found(run.Context, attackers, new GuildMember { Name = me, Duty = GuildDuty.Leader }, "", 0);
            GuildDirectory.Found(run.Context, defenders, new GuildMember { Name = "Keeper" + tag, Duty = GuildDuty.Leader }, "", 0);
            return 0;
        });
        client.Say("/colonysiege rival " + defenders);
        Assert.True(await WaitAsync(() => Heard(heard, "now belongs to " + defenders), TimeSpan.FromSeconds(10), client), "no rival colony");
        ColonyRecord colony = run.Locked(() => colonies.OfGuild(defenders)!);
        try
        {
            client.Say("/money 3000000");
            await Task.Delay(300);
            await client.PayAsync(() => client.Say("/cmd Colony siege " + colony.Name));
            Assert.True(await WaitAsync(() => Heard(heard, "lays siege to " + colony.Name), TimeSpan.FromSeconds(10), client), "siege not declared");
            client.Say($"/colonysiege start {colony.Name} 10");
            Assert.True(await WaitAsync(() => Heard(heard, "The siege of " + colony.Name + " begins"), TimeSpan.FromSeconds(10), client), "the siege did not begin");
            client.Say("/cmd Colony visit " + colony.Name);
            Assert.True(await WaitAsync(() => run.Locked(() => colonies.ColonyAt(run.Session(me)) == colony), TimeSpan.FromSeconds(10), client), "not in the colony");
            // mercenaries arrive: one more besieger beside the player, two defenders
            Assert.True(await WaitAsync(() => run.Locked(() => colonies.InColony(colony).Count(s => s.IsBot)) >= 3, TimeSpan.FromSeconds(150), client), "no mercenaries in the colony");
            List<string> bots = PvpBots(run);
            var sides = run.Locked(() => colonies.InColony(colony).Where(s => s.IsBot).Select(s => $"{s.Name}:{colonies.SideOf(s)}").ToList());
            Say("mercenaries: " + string.Join(", ", sides));
            Assert.Contains(sides, s => s.EndsWith(":" + defenders));
            Assert.Contains(sides, s => s.EndsWith(":" + attackers));
            // the player is weak: the defenders should take him down; the mercenaries fight each other too
            run.Locked(() => { ClientSession s = run.Session(me); s.SetHp(Math.Max(1, s.MaxHp / 4)); return 0; });
            Assert.True(await WaitAsync(() => run.Locked(() => colony.SiegeAttackerKills + colony.SiegeDefenderKills) >= 1, TimeSpan.FromSeconds(240), client),
                $"no kills in the siege: {Stats(run, PvpBots(run))}");
            Say($"kills {colony.SiegeAttackerKills}:{colony.SiegeDefenderKills}; {Stats(run, PvpBots(run))}");
            bots = bots.Union(PvpBots(run)).ToList();
            client.Say("/colonysiege end " + colony.Name);
            Assert.True(await WaitAsync(() => Heard(heard, "siege of " + colony.Name) && (Heard(heard, "wins the siege") || Heard(heard, "holds " + colony.Name)), TimeSpan.FromSeconds(15), client), "no siege result");
            await AssertVanishedAsync(run, bots, client);
            Assert.Empty(run.Locked(() => colonies.Mercenaries.Keys.ToList()));
        }
        finally
        {
            run.Locked(() => { colonies.Remove(colony); return 0; });
        }
    }
}
