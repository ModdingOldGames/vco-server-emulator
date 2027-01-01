using OpenVCO.Client;
using OpenVCO.Client.World;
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
/// The living population (docs/bots.md "Population"): abstract progress over simulated days, the abstract/full handover,
/// party bots, stalls, and (VCO_SOAK_MINUTES) a soak run with 200 abstract and 10 full bots. Each test runs its own server.
/// </summary>
[Collection("server")]
public sealed class PopulationTests
{
    private readonly ITestOutputHelper _output;

    public PopulationTests(ITestOutputHelper output) => _output = output;

    private void Say(string line)
    {
        try { _output.WriteLine(line); } catch (InvalidOperationException) { }
    }

    private static async Task<(EmbeddedServer Server, string Work)> StartAsync(Action<PopulationSettings> configure)
    {
        string work = TestFolders.New("pop");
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
        settings.Population.Seed = 4242;
        settings.Population.Guilds = false; // GuildDirectory is process-wide; the other tests count guilds
        configure(settings.Population);
        if (Environment.GetEnvironmentVariable("VCO_POP_LOG") == "1") { Log.ConsoleLevel = LogLevel.Error; Log.Open(Path.Combine(work, "emulator.log")); settings.PlayerBots.Verbose = true; }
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

    [ClientInstallFact]
    public async Task A_town_with_a_player_keeps_five_bots_around_who_arrive_out_of_sight_and_walk_in()
    {
        (EmbeddedServer server, string work) = await StartAsync(p => { p.Size = 30; p.MinBotsAroundPlayer = 5; });
        await using EmbeddedServer owner = server;
        BotPopulation population = server.Population!;
        Assert.True(await WaitAsync(() => population.Host != null, TimeSpan.FromSeconds(60)), "full-bot host not ready");
        // Nobody online anywhere: the crowd has to be brought in from the offline population.
        lock (server.Context.World.Sync)
            foreach (PopulationBot other in population.Bots) { other.Online = false; other.SessionEnd = 0; other.NextPresenceCheck = population.Now + 86400; }

        using GameClient player = await JoinAsync(server, "popcrowd1", "Townsman");
        int scene = player.World.SceneId;
        (float X, float Z) me = (player.World.Self.X, player.World.Self.Z);
        var firstSeen = new Dictionary<string, (float X, float Z)>();
        bool Crowd()
        {
            lock (server.Context.World.Sync)
                foreach (ClientSession s in server.Context.World.Sessions.Where(s => s.IsBot && s.InWorld && s.Scene == scene && s.Mover != null))
                    if (!firstSeen.ContainsKey(s.Name)) firstSeen[s.Name] = s.Mover!.Now();
            return Locked(server, () => server.Context.World.Sessions.Count(s => s.IsBot && s.InWorld && s.Scene == scene)) >= 5;
        }
        Assert.True(await WaitAsync(Crowd, TimeSpan.FromSeconds(60), player), $"only {firstSeen.Count} bot(s) in scene {scene}");
        IReadOnlyList<(float X, float Z)> arrivals = TownPlacement.Of(server.Context).Arrivals(scene);
        foreach ((string name, (float X, float Z) at) in firstSeen)
        {
            double gate = arrivals.Min(a => Distance(at, a));
            Say($"{name} appeared {Distance(at, me):F0} m away, {gate:F0} m from the nearest arrival point");
            Assert.True(Distance(at, me) >= 45, $"{name} appeared {Distance(at, me):F0} m from the player");
            Assert.True(gate >= TownPlacement.ArrivalClearance, $"{name} appeared {gate:F0} m from an arrival point");
        }
        // Spread over the town, not in one heap: no two crowd bots appeared on top of each other.
        List<(float X, float Z)> spots = firstSeen.Values.ToList();
        for (int i = 0; i < spots.Count; i++)
            for (int j = i + 1; j < spots.Count; j++)
                Assert.True(Distance(spots[i], spots[j]) >= 4, $"two bots appeared {Distance(spots[i], spots[j]):F1} m apart");
        // Each goes about its own business at a place of the town (a shop, an NPC, a building), not at the gate.
        List<PopulationBot> hanging = Locked(server, () => population.Bots.Where(b => b.Errand == BotPopulation.HangAroundErrand && b.HangAnchor.Scene == scene).ToList());
        Assert.True(hanging.Count >= 5, $"{hanging.Count} crowd bot(s) with a place to go");
        Assert.True(hanging.Select(b => ((int)b.HangAnchor.X, (int)b.HangAnchor.Z)).Distinct().Count() >= 4, "the crowd all heads for the same place");
        foreach (PopulationBot bot in hanging)
            Assert.True(arrivals.Min(a => Distance((bot.HangAnchor.X, bot.HangAnchor.Z), a)) >= 12, $"{bot.Name} hangs around an arrival point");
        // They walk off to their places: some are seen moving away from where they appeared.
        Assert.True(await WaitAsync(() => Locked(server, () => server.Context.World.Sessions
            .Count(s => s.IsBot && s.InWorld && s.Scene == scene && s.Mover != null && firstSeen.TryGetValue(s.Name, out var first) && Distance(s.Mover.Now(), first) > 5)) >= 3, TimeSpan.FromSeconds(90), player),
            "the crowd stands still where it appeared");
        // The crowd is ephemeral, of the player's level band, and not saved with the population.
        List<PopulationBot> crowd = Locked(server, () => population.Bots.Where(b => b.Ephemeral).ToList());
        Assert.True(crowd.Count >= 5, $"{crowd.Count} ephemeral bot(s)");
        (int level, int range) = Locked(server, () => population.LevelBand(server.Context.World.FindPlayer("Townsman")!.Character));
        foreach (PopulationBot bot in crowd)
        {
            int botLevel = Locked(server, () => population.Progress.TotalLevel(population.Record(bot)!));
            Say($"{bot.Name} level {botLevel} (player {level} +-{range}) {string.Join(" | ", bot.History)}");
            Assert.True(botLevel >= level - range && botLevel <= level + range, $"{bot.Name} is level {botLevel}, player {level} +-{range}");
        }
        Assert.Equal(30, Locked(server, () => population.Bots.Count(b => !b.Ephemeral)));
        // Befriending one keeps it: it is persistent from then on and saved.
        PopulationBot friend = crowd[0];
        Locked(server, () => { server.Context.World.FindPlayer("Townsman")!.ChangeFriend(friend.Name, add: true, blacklist: false); return 0; });
        Assert.False(friend.Ephemeral);
        population.Save();
        string saved = File.ReadAllText(Path.Combine(work, server.Context.Settings.Population.File));
        Assert.Contains(friend.Name, saved);
        Assert.DoesNotContain(crowd[1].Name, saved);
    }

    [ClientInstallFact]
    public async Task Town_spawn_spots_are_spread_over_the_town_away_from_the_players_arrival()
    {
        (EmbeddedServer server, _) = await StartAsync(p => { p.Size = 5; p.FullBots = false; });
        await using EmbeddedServer owner = server;
        TownPlacement towns = TownPlacement.Of(server.Context);
        var world = server.Context.Settings.World;
        int checkedScenes = 0;
        foreach (int scene in new[] { world.StartScene }.Concat(server.Context.Data.Npcs.Values.Select(n => n.Scene).Distinct().Where(towns.IsTown).Order().Take(6)).Distinct())
        {
            if (!towns.IsTown(scene) || towns.Candidates(scene) == 0) continue;
            IReadOnlyList<(float X, float Z)> arrivals = towns.Arrivals(scene);
            // the player has just come in through the first arrival point
            (float X, float Z) me = scene == world.StartScene ? (world.StartX, world.StartZ) : arrivals[0];
            var watchers = new List<(float X, float Z)> { me };
            var taken = new List<(float X, float Z)>();
            var random = new Random(scene);
            for (int i = 0; i < 8; i++)
            {
                System.Numerics.Vector3? spot = Locked(server, () => towns.Spot(scene, watchers, taken, random));
                Assert.NotNull(spot);
                taken.Add((spot.Value.X, spot.Value.Z));
            }
            double nearestArrival = taken.Min(t => arrivals.Concat(watchers).Min(a => Distance(t, a)));
            double closestPair = taken.SelectMany((a, i) => taken.Skip(i + 1).Select(b => Distance(a, b))).Min();
            double width = taken.SelectMany((a, i) => taken.Skip(i + 1).Select(b => Distance(a, b))).Max();
            Say($"scene {scene}: {towns.Candidates(scene)} candidate cells, {towns.Places(scene).Count} places; 8 spawns >= {nearestArrival:F0} m from the arrivals, "
                + $"closest pair {closestPair:F0} m, spread over {width:F0} m");
            foreach (TownPlace p in towns.Places(scene))
                Say($"  {p.What} at ({p.X:F0}, {p.Z:F0}), {arrivals.Min(a => Distance((p.X, p.Z), a)):F0} m from the nearest arrival");
            Assert.True(nearestArrival >= TownPlacement.ArrivalClearance, $"scene {scene}: a bot spawns {nearestArrival:F0} m from an arrival point");
            Assert.True(closestPair >= TownPlacement.Spacing, $"scene {scene}: two bots spawn {closestPair:F0} m apart");
            Assert.True(width >= 40, $"scene {scene}: all spawns within {width:F0} m");
            // Destinations: different places for different bots, none at a gate.
            var claimed = new List<(float X, float Z)>();
            for (int i = 0; i < 5 && towns.Places(scene).Count > 0; i++)
            {
                TownPlace? place = towns.Destination(scene, me, claimed, random);
                Assert.NotNull(place);
                claimed.Add((place!.X, place.Z));
            }
            if (towns.Places(scene).Count >= 3)
                Assert.True(claimed.Select(c => ((int)c.X, (int)c.Z)).Distinct().Count() >= 3, $"scene {scene}: five bots head for {claimed.Distinct().Count()} place(s)");
            checkedScenes++;
        }
        Assert.True(checkedScenes >= 3, $"only {checkedScenes} town scene(s) checked");
    }

    [ClientInstallFact]
    public async Task A_playerbot_logging_in_where_the_player_arrived_appears_elsewhere_in_town()
    {
        (EmbeddedServer server, _) = await StartAsync(p => { p.Size = 5; p.FullBots = false; });
        await using EmbeddedServer owner = server;
        using GameClient player = await JoinAsync(server, "popspread1", "Arriver");
        int scene = player.World.SceneId;
        (float X, float Z) me = (player.World.Self.X, player.World.Self.Z);
        Assert.True(TownPlacement.Of(server.Context).IsTown(scene), $"start scene {scene} is no town");
        string account = server.Context.Settings.Bots.AccountPrefix + "spread1";
        var placed = new List<(float X, float Z)>();
        var bots = new List<GameClient>();
        try
        {
        for (int i = 0; i < 3; i++)
        {
            GameClient bot = await JoinAsync(server, account + i, "Spreadbot" + i);
            bots.Add(bot);
            ClientSession session = Locked(server, () => server.Context.World.Sessions.First(s => s.IsBot && s.InWorld && s.Account.Contains(account + i, StringComparison.OrdinalIgnoreCase)));
            (float X, float Z) at = Locked(server, () => session.Mover!.Now());
            Say($"{session.Name} arrived {Distance(at, me):F0} m from the player");
            Assert.Equal(scene, Locked(server, () => session.Scene));
            Assert.True(Distance(at, me) >= TownPlacement.ArrivalClearance, $"{session.Name} arrived {Distance(at, me):F0} m from the player");
            Assert.True(TownPlacement.Of(server.Context).Arrivals(scene).All(a => Distance(at, a) >= TownPlacement.ArrivalClearance), $"{session.Name} arrived at an arrival point");
            placed.Add(at);
        }
        }
        finally
        {
            foreach (GameClient bot in bots) bot.Dispose();
        }
        Assert.True(placed.SelectMany((a, i) => placed.Skip(i + 1).Select(b => Distance(a, b))).Min() >= TownPlacement.Spacing, "two bots arrived on top of each other");
    }

    [ClientInstallFact]
    public async Task The_ephemeral_crowd_of_a_high_level_player_is_grown_to_that_level()
    {
        (EmbeddedServer server, _) = await StartAsync(p => { p.Size = 10; p.MinBotsAroundPlayer = 5; });
        await using EmbeddedServer owner = server;
        BotPopulation population = server.Population!;
        Assert.True(await WaitAsync(() => population.Host != null, TimeSpan.FromSeconds(60)), "full-bot host not ready");
        using GameClient player = await JoinAsync(server, "popcrowd2", "Veteran");
        int level = 0, range = 0;
        lock (server.Context.World.Sync)
        {
            CharacterRecord me = server.Context.World.FindPlayer("Veteran")!.Character;
            foreach ((string key, int value) in new[] { ("SKILL_SWORD", 30), ("SKILL_HAND", 20), ("SKILL_NAVIGATE", 15), ("SKILL_MINING", 12) })
                population.Progress.SetSkillLevel(me, key, value);
            (level, range) = population.LevelBand(me);
        }
        var watch = System.Diagnostics.Stopwatch.StartNew();
        int InBand() => Locked(server, () => server.Context.World.Sessions.Count(s => s.IsBot && s.InWorld && s.Scene == player.World.SceneId
                                                                                     && Math.Abs(population.Progress.TotalLevel(s.Character) - level) <= range));
        Assert.True(await WaitAsync(() => InBand() >= 5, TimeSpan.FromSeconds(120), player), $"{InBand()} bot(s) of level {level} +-{range}");
        Say($"5 crowd bots of level {level} +-{range} in {watch.Elapsed.TotalSeconds:F1} s");
        foreach (PopulationBot bot in Locked(server, () => population.Bots.Where(b => b.Ephemeral).ToList()))
            Say($"{bot.Name} {bot.Persona}: {string.Join(" | ", bot.History.TakeLast(3))}");
    }

    [ClientInstallFact]
    public async Task At_most_MaxOnline_population_characters_are_logged_in_and_who_is_online_rotates()
    {
        (EmbeddedServer server, string work) = await StartAsync(p =>
        {
            p.Size = 40;
            p.FullBots = false;
            p.InitialAgeDaysMax = 0;
            p.TickMilliseconds = 60_000;
            p.MaxOnline = 6;
            p.PresenceCurve = Enumerable.Repeat(0.9, 24).ToArray();
        });
        await using EmbeddedServer owner = server;
        BotPopulation population = server.Population!;
        var seen = new HashSet<string>();
        int most = 0;
        for (int hour = 0; hour < 36; hour++)
        {
            population.Advance(TimeSpan.FromHours(1));
            int online = Locked(server, () => population.Bots.Count(b => b.Online));
            most = Math.Max(most, online);
            Locked(server, () => { foreach (PopulationBot b in population.Bots.Where(b => b.Online)) seen.Add(b.Name); return 0; });
        }
        Say($"most online {most}, {seen.Count} different characters online over 36 h");
        Assert.True(most <= 6, $"{most} online");
        Assert.True(most >= 4, $"only {most} online at the busiest hour");
        Assert.True(seen.Count > 12, $"only {seen.Count} characters took turns");
    }

    /// <summary>Puts an online abstract bot at a spot doing nothing in particular for an hour.</summary>
    private static void Pin(EmbeddedServer server, PopulationBot bot, int scene, float x, float z, string kind = ActivitySimulator.Idle, bool atSea = false)
    {
        BotPopulation population = server.Population!;
        lock (server.Context.World.Sync)
        {
            long now = population.Now;
            bot.Online = true;
            bot.SessionEnd = now + 7200;
            bot.Clock = now;
            bot.Activity = new PopulationActivity { Kind = kind, Scene = scene, X = x, Z = z, ToX = x, ToZ = z, AtSea = atSea, Start = now, End = now + 3600 };
        }
    }

    [ClientInstallFact]
    public async Task Abstract_bots_gain_levels_and_money_over_simulated_days()
    {
        (EmbeddedServer server, string work) = await StartAsync(p =>
        {
            p.Size = 24;
            p.FullBots = false;
            p.InitialAgeDaysMax = 0;
            p.TickMilliseconds = 60_000;
        });
        await using EmbeddedServer owner = server;
        BotPopulation population = server.Population!;
        Assert.Equal(24, population.Bots.Count);
        var before = Locked(server, () => population.Bots.ToDictionary(b => b.Name, b =>
        {
            CharacterRecord record = population.Record(b)!;
            return (Level: population.Progress.TotalLevel(record), Money: record.Money);
        }));
        Say($"world: {population.World.Grounds.Count} grounds, {population.World.Ports.Count} ports, {population.World.Quests.Count} quests, {population.World.Nodes.Count} nodes, " +
            $"{population.World.Recipes.Count} recipes, {population.World.Weapons.Count} weapons, {population.World.Ships.Count} ships, {population.World.Lessons.Count} lessons");
        var watch = System.Diagnostics.Stopwatch.StartNew();
        population.Advance(TimeSpan.FromDays(3), TimeSpan.FromMinutes(10));
        Say($"3 simulated days for 24 bots in {watch.ElapsedMilliseconds} ms; abstract tick {population.Health.SimTick}");
        var rows = Locked(server, () => population.Bots.Select(b =>
        {
            CharacterRecord record = population.Record(b)!;
            return (Bot: b, Level: population.Progress.TotalLevel(record), Money: (long)record.Money + record.Bank, Record: record);
        }).ToList());
        foreach (var row in rows.OrderBy(r => r.Bot.Persona))
            Say($"{row.Bot.Name,-16} {row.Bot.Persona,-10} level {before[row.Bot.Name].Level,3} -> {row.Level,3}, silver {before[row.Bot.Name].Money,7} -> {row.Money,8}; " +
                $"kills {row.Bot.Kills}, quests {row.Bot.QuestsDone}, voyages {row.Bot.Voyages}, gathered {row.Bot.Gathered}, crafted {row.Bot.Crafted}, lessons {row.Bot.LessonsTaken}, " +
                $"gear {row.Bot.GearBought}, ships {row.Bot.ShipsBought}, lots {row.Bot.LotsListed}, deaths {row.Bot.Deaths}, profit {row.Bot.TradeProfit}");
        foreach (var row in rows)
            Say($"{row.Bot.Name,-16} wears {string.Join(", ", (row.Record.Bags?.GetValueOrDefault(ViewId.Equipped)?.Values ?? Enumerable.Empty<ItemStack>()).Select(i => server.Context.Data.NameOf(i.Name)))}; " +
                $"load {population.Progress.Load(row.Record):F0}/{population.Progress.LoadMax(row.Record):F0}, warehouse {row.Record.Warehouse.Count}; heaviest " +
                string.Join(", ", (row.Record.Items?.Values ?? Enumerable.Empty<ItemStack>()).Concat(row.Record.Bags?.Where(p => p.Key != ViewId.Cargo).SelectMany(p => p.Value.Values) ?? Enumerable.Empty<ItemStack>())
                    .OrderByDescending(RecordProgress.Weight).Take(3).Select(i => $"{i.Name} x{i.Amount} ({RecordProgress.Weight(i)})")) + $" next unload {row.Bot.NextUnload}; " +
                string.Join(" / ", row.Bot.History.Where(h => h.Contains("unloaded")).TakeLast(2)));
        double gained = rows.Average(r => r.Level - before[r.Bot.Name].Level);
        // Gear: players dress up as they earn; bots buy clothes and hats (better than the starter shirt) as well as weapons,
        // and get rid of a heavy bag (auction house, shop, warehouse) instead of walking about overloaded.
        int dressed = rows.Count(r => population.Progress.WornDefence(r.Record, 2) > 1 || population.Progress.WornDefence(r.Record, 3) > 0);
        Say($"{dressed} of {rows.Count} bots wear bought clothes or a hat");
        Assert.True(dressed >= rows.Count / 3, "most bots should have bought clothes or a hat");
        // (a single drop can take a bag from light to past the run load; the bot unloads at its next decision)
        Assert.True(rows.Count(r => population.Progress.Load(r.Record) * 100 > population.Progress.LoadMax(r.Record) * server.Context.Data.Rules.Character.RunLoadPercent) <= rows.Count / 8, "bots walk about overloaded");
        Assert.All(rows, r => Assert.True((r.Record.Bags?.GetValueOrDefault(ViewId.Equipped)?.Values ?? Enumerable.Empty<ItemStack>())
            .GroupBy(i => RecordProgress.GearClass(i.Name)).Where(g => g.Key != 0).All(g => g.Count() == 1), r.Bot.Name + " wears two of a kind"));
        Say($"average total level gain {gained:F1}");
        // Plausible pacing: three days of a player's evenings take a fresh character well past the novice levels, not to the cap.
        Assert.InRange(gained, 8, 400);
        Assert.True(rows.Count(r => r.Level > before[r.Bot.Name].Level) >= rows.Count * 3 / 4, "most bots must have gained levels");
        Assert.True(rows.Count(r => r.Money > before[r.Bot.Name].Money) >= rows.Count / 2, "at least half the bots must have more silver");
        Assert.True(rows.Sum(r => r.Bot.Kills) > 0 && rows.Sum(r => r.Bot.QuestsDone) > 0 && rows.Sum(r => r.Bot.Voyages) > 0);
        Assert.True(rows.Max(r => r.Level) < population.Progress.Rules.TotalLevelCap);
        // Real characters: in the account store (rankings read it), and the online ones in /who.
        Assert.All(rows, r => Assert.NotNull(server.Context.Accounts.FindCharacter(r.Bot.Name)));
        Assert.Equal(rows.Count(r => r.Bot.Online), Locked(server, () => population.OnlineAbstractNames().Count()));
        Assert.True(population.Health.SimTick.P99 < 250, $"abstract tick too slow: {population.Health.SimTick}");
    }

    /// <summary>
    /// The profession outfits of the dungeon bosses (outfit-drops.json) and the simulated bots: how many pieces 96 bots bring home
    /// (VCO_OUTFIT_DAYS, 3 days without it), beside the hours they spend at those bosses.
    /// </summary>
    [ClientInstallFact]
    public async Task Bots_do_not_flood_the_market_with_dungeon_outfits()
    {
        (EmbeddedServer server, string work) = await StartAsync(p =>
        {
            p.Size = 96;
            p.FullBots = false;
            p.TickMilliseconds = 60_000;
        });
        await using EmbeddedServer owner = server;
        BotPopulation population = server.Population!;
        GameplayData gameplay = GameplayData.For(server.Settings);
        var pieces = gameplay.Outfits.SelectMany(o => o.Items).ToHashSet();
        foreach (OutfitDrop drop in gameplay.Outfits)
            Say($"{drop.Monster}: on a hunting ground of the simulator: {population.World.Grounds.Any(g => g.Scene == drop.Scene && g.Monsters.Any(m => m.Name == drop.Monster))}");
        int Held(CharacterRecord r) => (r.Items?.Values ?? Enumerable.Empty<ItemStack>()).Concat(r.Bags?.Values.SelectMany(v => v.Values) ?? []).Concat(r.Warehouse.Values).Where(i => pieces.Contains(i.Name)).Sum(i => Math.Max(1, i.Amount));
        var before = Locked(server, () => population.Bots.ToDictionary(b => b.Name, b => Held(population.Record(b)!)));
        int start = before.Values.Sum(), found = 0, bossHours = 0, grindHours = 0;
        int days = int.TryParse(Environment.GetEnvironmentVariable("VCO_OUTFIT_DAYS"), out int set) ? set : 3; // measured 2026-12-24 over 30
        for (int hour = 0; hour < days * 24; hour++)
        {
            population.Advance(TimeSpan.FromHours(1), TimeSpan.FromMinutes(10));
            Locked(server, () =>
            {
                foreach (PopulationBot b in population.Bots)
                {
                    int now = Held(population.Record(b)!);
                    found += Math.Max(0, now - before.GetValueOrDefault(b.Name));
                    before[b.Name] = now;
                    if (b.Activity is not { Kind: ActivitySimulator.Grind } a) continue;
                    grindHours++;
                    if (int.TryParse(a.Target, out int id) && server.Context.Data.Monsters.TryGetValue(id, out MonsterDefinition? prey) && gameplay.OutfitsOf(prey) != null) bossHours++;
                }
                return 0;
            });
        }
        double each = found / (double)population.Bots.Count / days;
        Say($"{population.Bots.Count} bots, {days} days: {start} pieces held at the start, {found} came in, {before.Values.Sum()} held at the end ({each:F4} a bot and day); {bossHours} of {grindHours} hunting hours at the four bosses");
        Assert.True(each < 0.05, $"{each:F3} outfit pieces a bot and day");
    }

    /// <summary>
    /// Diagnostics: 48 abstract bots over 30 simulated days, sampled every hour. Writes a report (progression per day,
    /// plateaus, gear, the activity mix, how alike the bots' paths are) to the test output and to
    /// %TEMP%/openvco-progression.txt. The asserts are loose: the report is what this is for.
    /// </summary>
    [ClientInstallFact]
    public async Task Long_run_progression_report()
    {
        (EmbeddedServer server, string work) = await StartAsync(p =>
        {
            p.Size = 96;
            p.FullBots = false;
            p.InitialAgeDaysMax = 0;
            p.TickMilliseconds = 60_000;
            // VCO_POP_NO_IDLE=1: without idle spells, to compare progression
            p.IdleSpells = Environment.GetEnvironmentVariable("VCO_POP_NO_IDLE") != "1";
        });
        bool idleSpells = server.Settings.Population.IdleSpells;
        await using EmbeddedServer owner = server;
        BotPopulation population = server.Population!;
        var report = new System.Text.StringBuilder();
        void Line(string s) { report.AppendLine(s); Say(s); }
        const int days = 30;
        var levels = new Dictionary<string, List<int>>();
        var money = new Dictionary<string, List<long>>();
        var paths = population.Bots.ToDictionary(b => b.Name, _ => new List<string>());
        var kinds = population.Bots.ToDictionary(b => b.Name, _ => new List<(int Day, string Kind)>());
        var targetsByHour = new List<Dictionary<string, int>>();
        var idleReasons = new List<string>();
        foreach (PopulationBot b in population.Bots) { levels[b.Name] = []; money[b.Name] = []; }
        var defence = new List<double>();
        var attack = new List<double>();
        var watch = System.Diagnostics.Stopwatch.StartNew();
        for (int hour = 0; hour < days * 24; hour++)
        {
            population.Advance(TimeSpan.FromHours(1), TimeSpan.FromMinutes(10));
            Locked(server, () =>
            {
                var here = new Dictionary<string, int>();
                foreach (PopulationBot b in population.Bots)
                {
                    PopulationActivity? a = b.Activity;
                    string step = a == null ? "-" : a.Kind + ":" + a.Target;
                    if (a != null && (paths[b.Name].Count == 0 || paths[b.Name][^1] != step)) paths[b.Name].Add(step);
                    kinds[b.Name].Add((hour / 24, a?.Kind ?? "-"));
                    if (a?.Kind == ActivitySimulator.Idle) idleReasons.Add(a.Target);
                    if (a != null && a.Kind is ActivitySimulator.Grind or ActivitySimulator.Gather or ActivitySimulator.Quest)
                        here[step] = here.GetValueOrDefault(step) + 1;
                }
                targetsByHour.Add(here);
                if (hour % 24 == 23)
                {
                    defence.Add(population.Bots.Average(b => population.Progress.WornDefence(population.Record(b)!, 2) + population.Progress.WornDefence(population.Record(b)!, 3)));
                    attack.Add(population.Bots.Average(b => population.Progress.WeaponAttack(population.Record(b)!)));
                }
                if (hour % 24 == 23)
                    foreach (PopulationBot b in population.Bots)
                    {
                        CharacterRecord r = population.Record(b)!;
                        levels[b.Name].Add(population.Progress.TotalLevel(r));
                        money[b.Name].Add((long)r.Money + r.Bank);
                    }
                return 0;
            });
        }
        Line($"{days} simulated days for {population.Bots.Count} bots in {watch.Elapsed.TotalSeconds:F0} s");
        Line("day | level avg / min / max | silver median | defence avg | attack avg");
        var bots = population.Bots.ToList();
        for (int d = 0; d < days; d += 3)
        {
            var lv = bots.Select(b => levels[b.Name][d]).OrderBy(x => x).ToList();
            var mo = bots.Select(b => money[b.Name][d]).OrderBy(x => x).ToList();
            Line($"{d + 1,3} | {lv.Average(),5:F0} / {lv[0],3} / {lv[^1],3} | {mo[mo.Count / 2],10} | {defence[d]:F1} | {attack[d]:F1}");
        }
        var final = Locked(server, () => bots.Select(b =>
        {
            CharacterRecord r = population.Record(b)!;
            var skills = population.Progress.SkillKeys(r).Select(k => (k, population.Progress.SkillLevel(r, k))).Where(x => x.Item2 > 1).OrderByDescending(x => x.Item2).Take(4);
            return (Bot: b, Record: r, Skills: string.Join(" ", skills.Select(s => $"{s.k.Replace("SKILL_", "")}{s.Item2}")),
                Worn: string.Join(", ", (r.Bags?.GetValueOrDefault(ViewId.Equipped)?.Values ?? Enumerable.Empty<ItemStack>()).Select(i => server.Context.Data.NameOf(i.Name))),
                Attack: population.Progress.WeaponAttack(r), Defence: population.Progress.WornDefence(r, 2) + population.Progress.WornDefence(r, 3),
                Ship: r.Fleet?.Count > 0 ? r.Fleet[r.ActiveShip].Model : 0, Rank: r.Rank, Quests: r.CompletedQuests.Count);
        }).ToList());
        Line("");
        Line("bot | persona | level d1 > d10 > d20 > d30 | flat since day | silver | atk/def | ship | rank | quests | top skills | last-5-day mix");
        foreach (var f in final.OrderBy(f => f.Bot.Persona).ThenBy(f => f.Bot.Name))
        {
            List<int> l = levels[f.Bot.Name];
            int flat = days;
            while (flat > 1 && l[flat - 2] == l[^1]) flat--;
            string mix = string.Join(" ", kinds[f.Bot.Name].Where(k => k.Day >= days - 5).GroupBy(k => k.Kind).OrderByDescending(g => g.Count()).Take(4).Select(g => $"{g.Key}{g.Count() * 100 / (5 * 24)}%"));
            Line($"{f.Bot.Name,-15} {f.Bot.Persona,-10} {l[0],3} > {l[9],3} > {l[19],3} > {l[^1],3} | {(flat < days ? flat.ToString() : "-"),3} | {money[f.Bot.Name][^1],9} | {f.Attack}/{f.Defence} | {f.Ship} | {f.Rank} | {f.Quests} | {f.Skills} | {mix}");
        }
        Line("");
        Locked(server, () =>
        {
            foreach (var f in final.OrderBy(f => f.Bot.Persona).ThenBy(f => f.Bot.Name))
                Line($"ship {f.Bot.Name,-15} {f.Bot.Persona,-10} rebuilt {f.Bot.ShipsRebuilt}: {population.Simulator.ShipOutlook(f.Bot, f.Record)}");
            return 0;
        });
        // plateaus: no total level gained over the last 7 days
        var stuck = final.Where(f => levels[f.Bot.Name][^1] == levels[f.Bot.Name][days - 8]).ToList();
        Line("");
        Line($"flat for the last 7 days: {stuck.Count} of {final.Count}: {string.Join(", ", stuck.Select(f => f.Bot.Name + "(" + levels[f.Bot.Name][^1] + ")"))}");
        // idle time: the share of online hours (hourly samples) spent idle in town (ActivitySimulator.Idle), by persona
        var online = kinds.SelectMany(k => k.Value.Select(v => (Bot: k.Key, v.Kind))).Where(s => s.Kind is not ("-" or ActivitySimulator.Offline)).ToList();
        double idleShare = online.Count == 0 ? 0 : online.Count(s => s.Kind == ActivitySimulator.Idle) / (double)online.Count;
        Line($"idle share of online time: {idleShare:P0} (rest {online.Count(s => s.Kind == ActivitySimulator.Rest) / (double)Math.Max(1, online.Count):P0}); by persona: " +
             string.Join(", ", online.GroupBy(s => bots.First(b => b.Name == s.Bot).Persona).OrderBy(g => g.Key)
                 .Select(g => $"{g.Key} {g.Count(s => s.Kind == ActivitySimulator.Idle) / (double)g.Count():P0}")));
        Line("idle by reason (share of online time): " + string.Join(", ", idleReasons.GroupBy(r => r).OrderByDescending(g => g.Count())
            .Select(g => $"{(g.Key.Length == 0 ? "-" : g.Key)} {g.Count() / (double)Math.Max(1, online.Count):P0}")));
        Line($"average total level on day 30: {final.Average(f => levels[f.Bot.Name][^1]):F1}");
        // players are not efficient all the time: idle spells take a moderate share of online time (docs/bots.md "Idle time")
        if (idleSpells) Assert.InRange(idleShare, 0.12, 0.35);
        // sameness: the first 12 steps of each path; how many bots share their first 3 / 6 steps with another bot
        var prefixes = paths.ToDictionary(p => p.Key, p => p.Value.Take(12).ToList());
        int Share(int n) => prefixes.Count(p => p.Value.Count >= n && prefixes.Any(o => o.Key != p.Key && o.Value.Count >= n && o.Value.Take(n).SequenceEqual(p.Value.Take(n))));
        Line($"paths: bots sharing their first 3 steps with another bot: {Share(3)}, first 6: {Share(6)}");
        double crowd = targetsByHour.Where(h => h.Count > 0).Average(h => h.Values.Max());
        Line($"busiest single grind/gather/quest target per hour, average bots: {crowd:F1}; most common targets overall: " +
             string.Join("; ", targetsByHour.SelectMany(h => h).GroupBy(p => p.Key).OrderByDescending(g => g.Sum(p => p.Value)).Take(6).Select(g => $"{g.Key} {g.Sum(p => p.Value)}")));
        foreach (var p in paths.Take(6)) Line($"path {p.Key}: {string.Join(" > ", p.Value.Take(10))}");
        Locked(server, () =>
        {
            var lots = Systems070Directory.Of(server.Context).Lots;
            Line($"market: {bots.Sum(b => b.Crafted)} crafted, {bots.Sum(b => b.History.Count(h => h.Contains("at the auction house")))} gear bought at the auction house (last notes), " +
                 $"lots up {lots.Count}: weapons {lots.Count(l => RecordProgress.GearClass(l.Item) == 1)}, clothes {lots.Count(l => RecordProgress.GearClass(l.Item) == 2)}, hats {lots.Count(l => RecordProgress.GearClass(l.Item) == 3)}");
            Line("crafters: " + string.Join(", ", bots.Where(b => b.Crafted > 0).Select(b => $"{b.Name} {b.Craft.Replace("SKILL_", "")} {b.Crafted}")));
            Line("tailors: " + string.Join(", ", bots.Select(b => (b, population.Progress.SkillLevel(population.Record(b)!, "SKILL_SEWING"))).Where(x => x.Item2 > 0).Select(x => $"{x.b.Name} {x.Item2}")));
            Line("worn clothes / hats: " + string.Join("; ", bots.SelectMany(b => population.Record(b)!.Bags?.GetValueOrDefault(ViewId.Equipped)?.Values ?? Enumerable.Empty<ItemStack>())
                .Where(i => RecordProgress.GearClass(i.Name) is 2 or 3).GroupBy(i => server.Context.Data.NameOf(i.Name)).OrderByDescending(g => g.Count()).Take(10).Select(g => $"{g.Key} {g.Count()}")));
            Line("worn weapons: " + string.Join("; ", bots.SelectMany(b => population.Record(b)!.Bags?.GetValueOrDefault(ViewId.Equipped)?.Values ?? Enumerable.Empty<ItemStack>())
                .Where(i => RecordProgress.GearClass(i.Name) == 1).GroupBy(i => server.Context.Data.NameOf(i.Name)).OrderByDescending(g => g.Count()).Take(10).Select(g => $"{g.Key} {g.Count()}")));
            return 0;
        });
        File.WriteAllText(Path.Combine(Path.GetTempPath(), "openvco-progression.txt"), report.ToString());
        Assert.True(final.Average(f => levels[f.Bot.Name][^1]) > final.Average(f => levels[f.Bot.Name][0]));
    }

    [ClientInstallFact]
    public async Task Promotion_and_demotion_hand_over_the_bots_state()
    {
        (EmbeddedServer server, _) = await StartAsync(p =>
        {
            p.Size = 6;
            p.MaxFullBots = 4;
            p.DemoteGraceSeconds = 4;
            p.InitialAgeDaysMax = 5;
        });
        await using EmbeddedServer owner = server;
        BotPopulation population = server.Population!;
        Assert.True(await WaitAsync(() => population.Host != null, TimeSpan.FromSeconds(60)), "full-bot host not ready");
        // Everybody offline except the two the test places.
        lock (server.Context.World.Sync)
            foreach (PopulationBot other in population.Bots) { other.Online = false; other.SessionEnd = 0; other.NextPresenceCheck = population.Now + 86400; }
        PopulationBot land = population.Bots[0], sea = population.Bots[1];
        WorldSettings world = server.Settings.World;
        Pin(server, land, world.StartScene, world.StartX + 3, world.StartZ + 2);
        lock (server.Context.World.Sync) land.Hp = 0.6;
        TradePort port = population.World.Ports.First();
        Pin(server, sea, port.Market.Map, port.Market.X + 20, port.Market.Z + 20, ActivitySimulator.SeaHunt, atSea: true);
        var landBefore = Locked(server, () => { CharacterRecord r = population.Record(land)!; return (Level: population.Progress.TotalLevel(r), r.Money); });
        Say($"land bot {land.Name} lv {landBefore.Level} silver {landBefore.Money}; sea bot {sea.Name} on {port.Market.Map}");

        using GameClient player = await JoinAsync(server, "popplayer1", "Watcher");
        Assert.True(await WaitAsync(() => land.Tier == BotTier.Full && Locked(server, () => server.Context.World.FindPlayer(land.Name) != null), TimeSpan.FromSeconds(40), player),
            $"{land.Name} was not promoted ({land.Tier})");
        ClientSession session = Locked(server, () => server.Context.World.FindPlayer(land.Name)!);
        var full = Locked(server, () => (session.Scene, Position: session.Mover!.Now(), Hp: session.Hp / (double)session.MaxHp, session.Money, Level: session.TotalSkillLevel, session.IsBot));
        Say($"full: scene {full.Scene} at {full.Position} hp {full.Hp:F2} silver {full.Money} lv {full.Level}");
        Assert.Equal(world.StartScene, full.Scene);
        // Pinned on the world start, where the player has just arrived: it appears elsewhere in town instead (TownPlacement).
        Assert.True(Distance(full.Position, (world.StartX, world.StartZ)) >= TownPlacement.ArrivalClearance, $"spawned at {full.Position}, on the player's arrival point");
        Assert.InRange(full.Hp, 0.5, 0.75);
        Assert.Equal(landBefore.Money, full.Money);
        Assert.Equal(landBefore.Level, full.Level);
        Assert.True(full.IsBot);
        Assert.True(await WaitAsync(() => player.World.Players.Any(p => p.Name == land.Name), TimeSpan.FromSeconds(10), player), "the player does not see the bot");
        Assert.NotEqual(BotTier.Full, sea.Tier); // nobody watches the sea

        // The player sails out onto the world map where the sea bot is hunting: it comes up as a ship at its spot.
        player.Say("/ship " + port.Market.Map);
        Assert.True(await WaitAsync(() => sea.Tier == BotTier.Full && Locked(server, () => server.Context.World.FindPlayer(sea.Name)?.AtSea == true), TimeSpan.FromSeconds(40), player),
            $"{sea.Name} was not promoted at sea ({sea.Tier})");
        var seaFull = Locked(server, () => { ClientSession s = server.Context.World.FindPlayer(sea.Name)!; return (s.Scene, Position: s.Mover!.Now(), s.AtSea); });
        Say($"sea bot full: scene {seaFull.Scene} at {seaFull.Position} at sea {seaFull.AtSea}");
        Assert.Equal(port.Market.Map, seaFull.Scene);
        Assert.True(Distance(seaFull.Position, (port.Market.X + 20, port.Market.Z + 20)) < 40, $"sea bot at {seaFull.Position}");

        // The land bot is left alone: it goes back to abstract where its session left it, with the same silver and levels.
        Assert.True(await WaitAsync(() => land.Tier == BotTier.Abstract, TimeSpan.FromSeconds(40), player), $"{land.Name} was not demoted ({land.Tier})");
        var after = Locked(server, () =>
        {
            CharacterRecord r = population.Record(land)!;
            return (r.Scene, Position: (r.Position![0], r.Position[2]), r.Money, Level: population.Progress.TotalLevel(r), Activity: land.Activity!);
        });
        Say($"abstract again: record scene {after.Scene} at {after.Position}, activity {after.Activity.Kind} in {after.Activity.Scene} at ({after.Activity.X:F1}, {after.Activity.Z:F1}), silver {after.Money}, lv {after.Level}");
        Assert.Equal(ActivitySimulator.Settle, after.Activity.Kind);
        // Its own brain may have taken it to sea meanwhile (it no longer stands at the gate next to the player): a body at
        // sea keeps its port as the record's scene (ClientSession.MoveSavedSeaPositionAshore).
        if (!after.Activity.AtSea)
        {
            Assert.Equal(after.Scene, after.Activity.Scene);
            Assert.True(Distance(after.Position, (after.Activity.X, after.Activity.Z)) < 6, "the abstract body does not continue where the session stopped");
        }
        Assert.True(after.Money >= landBefore.Money && after.Level >= landBefore.Level);
        Assert.True(land.Promotions >= 1);
        player.Disconnect();
    }

    private static double Distance((float X, float Z) a, (float X, float Z) b) => Math.Sqrt((a.X - b.X) * (a.X - b.X) + (a.Z - b.Z) * (a.Z - b.Z));

    [ClientInstallFact]
    public async Task Invited_party_bot_follows_across_scenes_and_attacks_the_players_target()
    {
        (EmbeddedServer server, _) = await StartAsync(p =>
        {
            p.Size = 4;
            p.MaxFullBots = 4;
            p.InitialAgeDaysMax = 2;
            p.FollowSummonSeconds = int.TryParse(Environment.GetEnvironmentVariable("VCO_POP_SUMMON"), out int summon) ? summon : 300; // long: the bot must walk after the leader itself
        });
        await using EmbeddedServer owner = server;
        BotPopulation population = server.Population!;
        Assert.True(await WaitAsync(() => population.Host != null, TimeSpan.FromSeconds(60)));
        lock (server.Context.World.Sync)
            foreach (PopulationBot other in population.Bots) { other.Online = false; other.SessionEnd = 0; other.NextPresenceCheck = population.Now + 86400; }
        PopulationBot bot = population.Bots[0];
        lock (server.Context.World.Sync) bot.Persona = "socialite";
        // The bot is abstract in Athens City; the player in Athens Port.
        var city = server.Context.Data.Npcs.Values.First(n => n.Scene == 1024001);
        Pin(server, bot, 1024001, city.X + 2, city.Z + 2);
        using GameClient player = await JoinAsync(server, "popplayer2", "Leader");
        int playerScene = player.World.SceneId;
        Assert.NotEqual(1024001, playerScene);
        Assert.NotEqual(BotTier.Full, bot.Tier);

        // Invite by name: the bot is promoted, the invitation follows, the bot accepts.
        player.Command("TeamInvite " + bot.Name);
        Assert.True(await WaitAsync(() => Locked(server, () => server.Context.World.FindPlayer(bot.Name)?.Team?.Members.Any(m => m.Name == "Leader") == true), TimeSpan.FromSeconds(45), player),
            $"{bot.Name} did not join the team ({bot.Tier})");
        Say($"{bot.Name} joined the team in scene {Locked(server, () => server.Context.World.FindPlayer(bot.Name)?.Scene)}");
        // It comes to the leader's scene.
        Assert.True(await WaitAsync(() => Locked(server, () => server.Context.World.FindPlayer(bot.Name)?.Scene == playerScene), TimeSpan.FromSeconds(90), player),
            $"{bot.Name} did not come to {playerScene}");
        Say($"{bot.Name} reached the leader in {playerScene} (walked through {population.Host!.Handle(bot.Name)?.Stats?.ScenesFollowed ?? 0} scene change(s) itself)");

        // The leader changes scene to a hunting ground: the bot follows.
        HuntingGround ground = population.World.Grounds.Where(g => g.Scene != playerScene && g.Scene / 1000 == 1024).OrderBy(g => g.MinLevel).FirstOrDefault()
                               ?? population.World.Grounds.Where(g => g.Scene != playerScene).OrderBy(g => g.MinLevel).First();
        player.Say("/go " + ground.Scene);
        Assert.True(await WaitAsync(() => player.World.SceneId == ground.Scene, TimeSpan.FromSeconds(15), player));
        Assert.True(await WaitAsync(() => Locked(server, () => server.Context.World.FindPlayer(bot.Name)?.Scene == ground.Scene), TimeSpan.FromSeconds(90), player),
            $"{bot.Name} did not follow into {ground.Scene}");
        OpenVCO.Bots.BotHandle? handle = population.Host!.Handle(bot.Name);
        await WaitAsync(() => (handle?.Stats?.ScenesFollowed ?? 0) >= 2, TimeSpan.FromSeconds(3), player);
        int followed = handle?.Stats?.ScenesFollowed ?? 0;
        if (handle?.Brain is OpenVCO.Bots.Personas.PersonaBrain brain) Say("brain: " + string.Join(" | ", brain.Brain.History.TakeLast(25)));
        Say($"promotions {bot.Promotions}; stats {handle?.Stats}");
        Say($"{bot.Name} followed into {ground.Scene} (walked through {followed} scene change(s) itself)");
        Assert.True(followed >= 2, "the bot was carried, it did not walk after the leader");

        // The leader attacks a monster: the bot attacks the same one.
        bool assisted = false;
        for (int round = 0; round < 4 && !assisted; round++)
        {
            Entity? monster = player.World.Monsters.Where(m => m.Visible && m.Int("HP", 1) > 0)
                .OrderBy(m => Distance(m.PositionAt(GameClient.Now), player.World.Self.PositionAt(GameClient.Now))).FirstOrDefault();
            Assert.NotNull(monster);
            Say($"leader attacks {monster!.Name} ({monster.Id})");
            player.Attack(monster.Id);
            assisted = await WaitAsync(() =>
            {
                lock (server.Context.World.Sync)
                {
                    ClientSession? me = server.Context.World.FindPlayer("Leader");
                    if (me != null) me.SetHp(me.MaxHp);
                    return server.Context.World.FindPlayer(bot.Name)?.AutoAttackTarget == monster.Id;
                }
            }, TimeSpan.FromSeconds(30), player);
        }
        Assert.True(assisted, $"{bot.Name} never attacked the leader's target");
        Say($"{bot.Name} attacks the leader's target");
        player.Disconnect();
    }

    [ClientInstallFact]
    public async Task Stall_bot_sells_an_article_to_a_headless_player()
    {
        (EmbeddedServer server, _) = await StartAsync(p =>
        {
            p.Size = 3;
            p.MaxFullBots = 3;
            p.InitialAgeDaysMax = 0;
            p.PersonaMix = new Dictionary<string, double> { ["trader"] = 1 };
        });
        await using EmbeddedServer owner = server;
        BotPopulation population = server.Population!;
        Assert.True(await WaitAsync(() => population.Host != null, TimeSpan.FromSeconds(60)));
        lock (server.Context.World.Sync)
            foreach (PopulationBot other in population.Bots) { other.Online = false; other.SessionEnd = 0; other.NextPresenceCheck = population.Now + 86400; }
        PopulationBot bot = population.Bots[0];
        const string ware = "IDName00003655"; // Low-level Antidote: not a starter article
        lock (server.Context.World.Sync)
        {
            CharacterRecord record = population.Record(bot)!;
            record.Items!.Clear();
            population.Progress.AddItem(record, ware, 5);
            record.Money = 50; // nothing to trade with: the stall is the thing to do
            record.HasEveryAchievement(server.Context); // the silver of a new achievement would send it trading instead
        }
        var city = server.Context.Data.Npcs.Values.First(n => n.Scene == 1024001);
        Pin(server, bot, 1024001, city.X + 3, city.Z, ActivitySimulator.Auction);
        using GameClient player = await JoinAsync(server, "popplayer3", "Shopper");
        player.Say("/go 1024001");
        Assert.True(await WaitAsync(() => player.World.SceneId == 1024001, TimeSpan.FromSeconds(15), player));
        Assert.True(await WaitAsync(() => Locked(server, () => server.Context.World.FindPlayer(bot.Name)?.StallOpen == true), TimeSpan.FromSeconds(90), player),
            $"{bot.Name} opened no stall ({bot.Tier})");
        ClientSession seller = Locked(server, () => server.Context.World.FindPlayer(bot.Name)!);
        int sellerMoney = Locked(server, () => { seller.SetMoney(50); return seller.Money; });
        Say($"{bot.Name} opened a stall");
        bool seen = await WaitAsync(() => player.World.Players.Any(p => p.Name == bot.Name), TimeSpan.FromSeconds(10), player);
        Assert.True(seen, Locked(server, () => $"the stall of {bot.Name} is not seen: seller in {seller.Scene} copy {seller.Copy} at {seller.Mover?.Now()}, in the world {seller.InWorld}, stall open {seller.StallOpen}; "
            + (server.Context.World.FindPlayer("Shopper") is { } s ? $"shopper in {s.Scene} copy {s.Copy} at {s.Mover?.Now()}" : "shopper gone") + $"; he sees {string.Join(", ", player.World.Players.Select(p => p.Name))}"));
        Entity stallOwner = player.World.Players.First(p => p.Name == bot.Name);
        lock (server.Context.World.Sync) server.Context.World.FindPlayer("Shopper")!.SetMoney(100_000);
        int paid = 0, sellerAt = 0, shopperBefore = Locked(server, () => server.Context.World.FindPlayer("Shopper")!.Money);
        int owned = Locked(server, () => server.Context.World.FindPlayer("Shopper")!.Items.Values.Where(i => i.Name == ware).Sum(i => i.Amount));
        bool bought = false;
        for (int attempt = 0; attempt < 3 && !bought; attempt++)
        {
            player.Interact(stallOwner.Id);
            if (!await WaitAsync(() => player.World.View(ViewId.Booth)?.Items.Count > 0, TimeSpan.FromSeconds(10), player)) continue;
            int index = player.World.View(ViewId.Booth)!.Items.Keys.First();
            player.Command(TextCommands.Select(ViewId.Booth, 0, index));
            // Read both purses in the same lock as the article arriving: the sale pays the stall at once (the bot may spend it later).
            bought = await WaitAsync(() => Locked(server, () =>
            {
                ClientSession shopper = server.Context.World.FindPlayer("Shopper")!;
                if (shopper.Items.Values.Where(i => i.Name == ware).Sum(i => i.Amount) <= owned) return false;
                paid = shopperBefore - shopper.Money;
                sellerAt = seller.Money;
                return true;
            }), TimeSpan.FromSeconds(10), player);
        }
        Assert.True(bought, "the player did not get the article");
        Say($"bought 1 x {ware} for {paid}; {bot.Name} has {sellerAt} silver (was {sellerMoney})");
        Assert.True(paid >= server.Context.Data.PriceOf(ware), $"the stall asked only {paid} for an article worth {server.Context.Data.PriceOf(ware)} (market-aware price)");
        Assert.True(sellerAt >= sellerMoney + paid, "the bot was not paid");
        player.Disconnect();
    }

    [ClientInstallFact]
    public async Task Abstract_bots_buy_a_fairly_priced_article_at_a_players_stall_but_not_an_overpriced_one()
    {
        (EmbeddedServer server, _) = await StartAsync(p =>
        {
            p.Size = 20;
            p.FullBots = false;
            p.InitialAgeDaysMax = 3;
            p.TickMilliseconds = 60_000;
        });
        await using EmbeddedServer owner = server;
        BotPopulation population = server.Population!;
        await population.WarmUp.WaitAsync(TimeSpan.FromMinutes(2)); // the population may build in the background
        WorldSettings world = server.Settings.World;
        foreach (PopulationBot bot in population.Bots) Pin(server, bot, world.StartScene, world.StartX + 5, world.StartZ + 5);
        using GameClient player = await JoinAsync(server, "popstall", "Merchant");
        var notices = new List<string>();
        // the sale receipt "+800 silver coins. Sold 4 to <buyer>." (59aaa15; it was "<buyer> bought 4 of your articles")
        player.SystemMessageReceived += message => { if (message.Text.Contains(" Sold ")) notices.Add(message.Text); };
        const string fair = "IDName00003637", dear = "IDName00013050"; // potions: base 200 and 300 silver
        int fairPrice = server.Context.Data.PriceOf(fair), dearPrice = server.Context.Data.PriceOf(dear) * 3;
        lock (server.Context.World.Sync)
        {
            ClientSession me = server.Context.World.FindPlayer("Merchant")!;
            me.Items.Clear();
            me.Items[1] = new ItemStack { Name = fair, Photo = server.Context.Data.PhotoOf(fair), Amount = 4 };
            me.Items[2] = new ItemStack { Name = dear, Photo = server.Context.Data.PhotoOf(dear), Amount = 4 };
            me.StallSell(ViewId.BagItems, 1, 4, fairPrice);
            me.StallSell(ViewId.BagItems, 2, 4, dearPrice);
            me.StartStall(0, "Potions");
            Assert.True(me.StallOpen);
        }
        // without the silver of achievements: a sale can finish one
        long moneyBefore = Locked(server, () => server.Context.World.FindPlayer("Merchant")!.MoneyWithoutAchievements());
        population.Advance(TimeSpan.FromMinutes(30), TimeSpan.FromMinutes(1));
        await WaitAsync(() => notices.Count > 0, TimeSpan.FromSeconds(3), player);
        var left = Locked(server, () =>
        {
            ClientSession me = server.Context.World.FindPlayer("Merchant")!;
            return (Fair: me.Items.Values.Where(i => i.Name == fair).Sum(i => i.Amount), Dear: me.Items.Values.Where(i => i.Name == dear).Sum(i => i.Amount), Money: me.MoneyWithoutAchievements());
        });
        Say($"after 30 simulated minutes: {4 - left.Fair} of 4 fair potions sold, {4 - left.Dear} of 4 overpriced ones; silver {moneyBefore} -> {left.Money}; " +
            $"{population.Stalls.Purchases} purchase(s); notices: {string.Join(" | ", notices.Take(3))}");
        Assert.True(left.Fair < 4, "no bot bought the fairly priced potion");
        Assert.Equal(4, left.Dear);
        Assert.Equal(moneyBefore + (4 - left.Fair) * fairPrice, left.Money);
        Assert.NotEmpty(notices);
        Assert.Contains(population.Bots, b => b.StallPurchases > 0 && population.Record(b)!.Items!.Values.Any(i => i.Name == fair));
        player.Disconnect();
    }

    [ClientInstallFact]
    public async Task Full_bot_browses_a_players_stall_and_buys_a_fair_offer()
    {
        (EmbeddedServer server, _) = await StartAsync(p =>
        {
            p.Size = 3;
            p.MaxFullBots = 3;
            p.InitialAgeDaysMax = 2;
            p.StallDemand = 0; // only the client-driven bot shops here
            p.PersonaMix = new Dictionary<string, double> { ["grinder"] = 1 };
        });
        await using EmbeddedServer owner = server;
        BotPopulation population = server.Population!;
        Assert.True(await WaitAsync(() => population.Host != null, TimeSpan.FromSeconds(60)));
        lock (server.Context.World.Sync)
            foreach (PopulationBot other in population.Bots) { other.Online = false; other.SessionEnd = 0; other.NextPresenceCheck = population.Now + 86400; }
        PopulationBot bot = population.Bots[0];
        const string fair = "IDName00003637";
        int price = server.Context.Data.PriceOf(fair);
        // two articles made of shop goods, bargains by their list price: one a silver over what a merchant pays, one at just that
        GameData data = server.Context.Data;
        string[] made = data.ShopMadeCaps.Where(c => c.Value + 1 <= data.PriceOf(c.Key) * 0.7).OrderBy(c => c.Value).Take(2).Select(c => c.Key).ToArray();
        Assert.Equal(2, made.Length);
        lock (server.Context.World.Sync)
        {
            population.Record(bot)!.Money = Math.Max(20_000, data.ShopMadeCaps[made[1]] * 10);
            bot.Hp = 1; // its simulated past (by the hour of the run) may end wounded, and a wounded bot rests for minutes first
        }
        using GameClient player = await JoinAsync(server, "popbooth", "Booth");
        player.Say("/go 1024001");
        Assert.True(await WaitAsync(() => player.World.SceneId == 1024001, TimeSpan.FromSeconds(15), player));
        lock (server.Context.World.Sync)
        {
            ClientSession me = server.Context.World.FindPlayer("Booth")!;
            me.Items.Clear();
            me.Items[1] = new ItemStack { Name = fair, Photo = server.Context.Data.PhotoOf(fair), Amount = 3 };
            for (int i = 0; i < 2; i++)
            {
                Assert.True(me.GiveItem(made[i], 1));
                me.StallSell(ViewId.BagEquip, me.Bags[ViewId.BagEquip].Single(p => p.Value.Name == made[i]).Key, 1, data.ShopMadeCaps[made[i]] + 1 - i);
            }
            me.StallSell(ViewId.BagItems, 1, 3, price);
            me.StartStall(0, "Potions");
            Assert.Equal(3, me.StallOffers.Count);
        }
        (float px, float pz) = Locked(server, () => server.Context.World.FindPlayer("Booth")!.Mover!.Now());
        Pin(server, bot, 1024001, px + 4, pz + 4);
        Assert.True(await WaitAsync(() => Locked(server, () => server.Context.World.FindPlayer("Booth")!.Items.Values.Where(i => i.Name == fair).Sum(i => i.Amount)) < 3,
            TimeSpan.FromSeconds(120), player), $"{bot.Name} bought nothing ({bot.Tier})");
        int Kept(string item) => Locked(server, () => server.Context.World.FindPlayer("Booth")!.Bags[ViewId.BagEquip].Values.Count(i => i.Name == item));
        Assert.True(await WaitAsync(() => Kept(made[1]) == 0, TimeSpan.FromSeconds(30), player), "a bot refuses the merchant's price");
        Assert.Equal(1, Kept(made[0]));
        Say($"{bot.Name} bought at the player's stall: {population.Host!.Handle(bot.Name)?.Stats?.StallBuys} purchase(s)");
        player.Disconnect();
    }

    /// <summary>
    /// Soak: 200 abstract bots and 10 full ones (three headless players in Athens keep bots near them) for
    /// VCO_SOAK_MINUTES minutes (skipped when unset): no errors logged, the world lock never kept anyone waiting long,
    /// the abstract tick stays cheap.
    /// </summary>
    [ClientInstallFact]
    public async Task Soak_200_abstract_and_10_full_bots()
    {
        if (!int.TryParse(Environment.GetEnvironmentVariable("VCO_SOAK_MINUTES"), out int minutes) || minutes <= 0)
        {
            Say("VCO_SOAK_MINUTES not set: soak skipped");
            return;
        }
        (EmbeddedServer server, string work) = await StartAsync(p =>
        {
            p.Size = 200;
            p.MaxFullBots = 10;
            p.InitialAgeDaysMax = 14;
            p.DemoteGraceSeconds = 30;
        });
        await using EmbeddedServer owner = server;
        Log.Open(Path.Combine(work, "soak.log"));
        BotPopulation population = server.Population!;
        Assert.True(await WaitAsync(() => population.Host != null, TimeSpan.FromSeconds(60)));
        var players = new List<GameClient>();
        for (int i = 0; i < 3; i++) players.Add(await JoinAsync(server, "soakplayer" + i, "Soaker" + (char)('A' + i)));
        players[1].Say("/go 1024001");
        int[] scenes = [server.Settings.World.StartScene, 1024001, server.Settings.World.StartScene];
        DateTime end = GameClock.UtcNow.AddMinutes(minutes);
        DateTime nextPin = DateTime.MinValue, nextReport = GameClock.UtcNow.AddMinutes(1);
        int maxFull = 0, errors = 0;
        var random = new Random(5);
        while (GameClock.UtcNow < end)
        {
            foreach (GameClient player in players) player.Pump();
            if (GameClock.UtcNow >= nextPin)
            {
                // Keep about ten bots around the players (others come and go on their own).
                nextPin = GameClock.UtcNow.AddMinutes(4);
                List<PopulationBot> idle = Locked(server, () => population.Bots.Where(b => b.Tier == BotTier.Abstract).OrderBy(_ => random.Next()).Take(10).ToList());
                for (int i = 0; i < idle.Count; i++)
                {
                    int scene = scenes[i % scenes.Length];
                    var spot = server.Context.Data.Npcs.Values.First(n => n.Scene == scene);
                    Pin(server, idle[i], scene, spot.X + random.Next(-5, 6), spot.Z + random.Next(-5, 6));
                }
            }
            int full = Locked(server, () => population.Bots.Count(b => b.Tier == BotTier.Full));
            maxFull = Math.Max(maxFull, full);
            if (GameClock.UtcNow >= nextReport)
            {
                nextReport = GameClock.UtcNow.AddMinutes(1);
                Say($"{GameClock.Now:HH:mm:ss} full {full}, online {population.OnlineCount}, sessions {server.OnlineCount}; {population.Health.Describe()}");
            }
            await Task.Delay(100);
        }
        foreach (string line in population.Describe(15)) Say(line);
        string log = Path.Combine(work, "soak.log");
        foreach (GameClient player in players) player.Disconnect();
        await Task.Delay(500);
        string[] lines = [];
        if (File.Exists(log))
        {
            using var stream = new FileStream(log, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            using var reader = new StreamReader(stream);
            lines = reader.ReadToEnd().Split(Environment.NewLine);
        }
        errors = lines.Count(l => l.Length > 13 && l.Substring(13).StartsWith("ERROR", StringComparison.Ordinal));
        foreach (string line in lines.Where(l => l.Length > 13 && l.Substring(13).StartsWith("ERROR", StringComparison.Ordinal)).Take(20)) Say(line);
        TickHealth.Stats lockWait = population.Health.LockWait, sim = population.Health.SimTick;
        Say($"soak {minutes} min: max full {maxFull}, errors {errors}, lock wait {lockWait}, abstract tick {sim}");
        Assert.Equal(0, errors);
        Assert.True(maxFull >= 10, $"only {maxFull} full bots at most");
        Assert.True(lockWait.P99 < 50, $"world lock wait p99 {lockWait.P99:F1} ms");
        Assert.True(sim.P99 < 100, $"abstract tick p99 {sim.P99:F1} ms");
    }

    /// <summary>Simulated bots earn the players' achievements at the players' pay (docs/design/achievements.md section 11); a bot
    /// from before gets the marks its save and its counters prove, without the pay.</summary>
    [ClientInstallFact]
    public async Task Simulated_bots_earn_achievements_and_old_ones_get_the_marks_alone()
    {
        (EmbeddedServer server, string _) = await StartAsync(p => { p.Size = 12; p.InitialAgeDaysMax = 40; });
        await using EmbeddedServer owner = server;
        BotPopulation population = server.Population!;
        ServerContext context = server.Context;
        Assert.True(await WaitAsync(() => Locked(server, () => population.Bots.Count >= 12), TimeSpan.FromSeconds(120)));
        lock (context.World.Sync)
        {
            AchievementBook book = AchievementBook.For(context.Settings);
            AchievementRules pay = context.Data.Rules.Achievements;
            int steps = 0;
            foreach (PopulationBot bot in population.Bots)
            {
                CharacterRecord record = population.Record(bot)!;
                long earned = record.Achieved.Values.Sum(done => done.Exp);
                Say($"{bot.Name} ({bot.Persona}): {record.Achieved.Count} steps, {earned:N0} of {record.VocationExp:N0} vocation experience, kills {bot.Kills}, crafted {bot.Crafted}, voyages {bot.Voyages}, {record.DeedSets.Values.Sum(set => set.Count)} things met");
                steps += record.Achieved.Count;
                Assert.Equal(AchievementBook.CurrentVersion, record.AchievementsVersion);
                Assert.DoesNotContain(record.Achieved.Values, done => done.New || done.Old);
                // the same numbers on both counters: the abstract tier's own and the players'
                if (bot.Promotions == 0) Assert.Equal((bot.Kills, bot.Crafted), (record.Deeds.GetValueOrDefault("kill"), record.Deeds.GetValueOrDefault("craft")));
                foreach ((AchievementDefinition line, int step) in book.Achievements.SelectMany(line => line.Steps.Select((_, step) => (line, step))))
                    if (record.Achieved.TryGetValue(line.StepId(step), out AchievedStep? done))
                    {
                        Assert.Equal(pay.SilverOf(line.Steps[step].Level, line.Steps[step].Big), done.Silver);
                        Assert.True(context.Achievements.Of(record, line.Measure) >= line.Steps[step].Goal || line.Measure is "purse", $"{bot.Name} has {line.StepId(step)} with {context.Achievements.Of(record, line.Measure)}");
                    }
            }
            Assert.True(steps > 0, "no simulated bot reached anything");

            PopulationBot veteran = population.Bots[0];
            CharacterRecord old = population.Record(veteran)!;
            old.Achieved.Clear();
            old.Deeds.Clear();
            old.DeedSets.Clear();
            old.AchievementsVersion = 0;
            veteran.Kills = 1_000;
            (long money, long experience) = (old.Money, old.VocationExp);
            Assert.True(population.Simulator.CreditOldDeeds(veteran, old));
            Assert.True(old.Achieved["land.kills.1"].Old && old.Achieved.ContainsKey("land.kills.2"));
            Assert.Equal((money, experience), (old.Money, old.VocationExp));
            Assert.False(population.Simulator.CreditOldDeeds(veteran, old));
        }
    }
}
