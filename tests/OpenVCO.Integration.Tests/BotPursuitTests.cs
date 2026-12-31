using OpenVCO.Bots;
using OpenVCO.Bots.Behaviours;
using OpenVCO.Bots.Knowledge;
using OpenVCO.Bots.Personas;
using OpenVCO.Client;
using OpenVCO.Protocol;
using VoyageCentury.Core.Configuration;
using VoyageCentury.Core.Data;
using VoyageCentury.Core.Hosting;
using VoyageCentury.Core.Persistence;
using VoyageCentury.Core.Population;
using VoyageCentury.Core.Sessions;
using Xunit;
using Xunit.Abstractions;

namespace OpenVCO.Integration.Tests;

/// <summary>
/// Bots take part in every player activity (docs/bots.md "Activity coverage"): treasure hunting (pieces put together at the
/// Treasure Hunter, the dig, art treasures authenticated), discoveries at sea, quests fought and hunted out, arena matches
/// between two characters, event turn-ins, and in the full tier the dig, the identifier and the fishing net bought at the
/// shipyard. 0.70 data (VCO_CLIENT_PATH = the 0.70 install). Ends with a 30-day population report of participation per activity.
/// </summary>
[Collection("server")]
public sealed class BotPursuitTests
{
    private readonly ITestOutputHelper _output;

    public BotPursuitTests(ITestOutputHelper output) => _output = output;

    private void Say(string line)
    {
        try { _output.WriteLine(line); } catch (InvalidOperationException) { }
    }

    private static async Task<EmbeddedServer> StartAsync(Action<PopulationSettings> configure, bool population = true)
    {
        string work = TestFolders.New("pursuit");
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
        settings.Population.Enabled = population;
        settings.Population.FullBots = false;
        settings.Population.MinBotsAroundPlayer = 0;
        settings.Population.InitialAgeDaysMax = 0;
        settings.Population.TickMilliseconds = 600_000;
        settings.Population.Seed = 7373;
        settings.Population.Guilds = false;
        configure(settings.Population);
        return await EmbeddedServer.StartAsync(settings, default, new EmbeddedServerOptions { ConfigureLogging = false });
    }

    private static T Locked<T>(EmbeddedServer server, Func<T> read)
    {
        lock (server.Context.World.Sync) return read();
    }

    /// <summary>Bot 0 as a fresh character of this persona with these skills and silver, online, doing <paramref name="activity"/> now.</summary>
    private static (PopulationBot Bot, CharacterRecord Record) Doing(EmbeddedServer server, int index, string persona, int money, PopulationActivity activity,
        params (string Skill, int Level)[] skills)
    {
        BotPopulation population = server.Population!;
        lock (server.Context.World.Sync)
        {
            PopulationBot bot = population.Bots[index];
            CharacterRecord record = population.Record(bot)!;
            bot.Persona = persona;
            record.HasEveryAchievement(server.Context);
            record.Money = money;
            record.Bank = 0;
            record.Items?.Clear();
            foreach ((string skill, int level) in skills) population.Progress.SetSkillLevel(record, skill, level);
            Begin(server, bot, activity);
            return (bot, record);
        }
    }

    private static void Begin(EmbeddedServer server, PopulationBot bot, PopulationActivity activity)
    {
        long now = server.Population!.Now;
        bot.Online = true;
        bot.SessionEnd = now + 6 * 3600;
        bot.NextPresenceCheck = now + 6 * 3600;
        bot.NextErrand = now + 6 * 3600;
        bot.NextUnload = now + 6 * 3600;
        bot.Clock = now;
        bot.Hp = 1;
        activity.Start = now;
        activity.End = now + 60;
        bot.Activity = activity;
    }

    private static PopulationActivity At(string kind, NpcDefinition npc, string target = "")
        => new() { Kind = kind, Scene = npc.Scene, X = npc.X, Z = npc.Z, ToX = npc.X, ToZ = npc.Z, Target = target };

    [Client070InstallFact]
    public async Task An_abstract_bot_goes_on_expeditions_of_its_own_by_the_players_rules()
    {
        await using EmbeddedServer server = await StartAsync(p => p.Size = 4);
        BotPopulation population = server.Population!;
        OverlandBook book = OverlandBook.For(server.Context.Settings);
        OverlandTrip trip = book.Trip("athens")!;
        Assert.True(trip.Open, string.Join("; ", trip.Problems));
        PopulationActivity Out(int stops) => new() { Kind = ActivitySimulator.Overland, Scene = trip.Waymaster.Scene, X = trip.Waymaster.X, Z = trip.Waymaster.Z, ToX = trip.Waymaster.X, ToZ = trip.Waymaster.Z, Target = $"out|athens|{stops}" };
        (PopulationBot bot, CharacterRecord record) = Doing(server, 0, "adventurer", 500_000, Out(5), ("SKILL_SWORD", 18), ("SKILL_HAND", 18));
        // dressed as a captain of level 18 is; without a sword it would fight with the pistol it woke up with
        foreach ((string part, string? skill, string stat) in new[] { ("RightHand", "SKILL_SWORD", "AddAT"), ("BodyType", null, "AddDF"), ("Hat", (string?)null, "AddDF") })
            if (InstanceBalanceTests.Best(part, skill, 18, n => ItemCatalog.Number(n, stat)) is { Length: > 0 } gear) Locked(server, () => population.Progress.Wear(record, gear));
        long money = 500_000;
        bool away = false;
        int roads = 0, finished = 0, lost = 0;
        for (; roads < 12; roads++)
        {
            int length = roads % 3 == 0 ? 5 : roads % 3 == 1 ? 10 : 15;
            lock (server.Context.World.Sync) { bot.Hp = 1; Begin(server, bot, Out(length)); }
            for (int minute = 0; minute < 200; minute++)
            {
                population.Advance(TimeSpan.FromMinutes(1), TimeSpan.FromMinutes(1));
                (bool road, bool over) = Locked(server, () => (ActivitySimulator.IsAway(bot.Activity), bot.Activity?.Kind != ActivitySimulator.Overland || bot.Activity.Target.StartsWith("back")));
                away |= road;
                if (road) Assert.True(Locked(server, () => bot.Tier == BotTier.Abstract), "nobody meets it on the road");
                if (over) break;
            }
            (finished, lost) = Locked(server, () => ((int)bot.Tally.GetValueOrDefault("road finished"), (int)bot.Tally.GetValueOrDefault("road lost")));
        }
        OverlandPast past = record.OverlandDone["athens"];
        Say($"{roads} roads: {finished} finished, {lost} lost; {past.Pieces.Count} pieces, silver {record.Money - money}, sword {population.Progress.SkillLevel(record, "SKILL_SWORD")}");
        foreach (string line in Locked(server, () => bot.History.ToList())) Say(line);
        Assert.True(away);
        Assert.Equal(roads, (int)bot.Tally.GetValueOrDefault("road begun"));
        Assert.Equal(roads, past.Runs);
        Assert.Equal(finished, past.Treasures);
        Assert.True(finished >= roads / 3, $"only {finished} of {roads} finished");
        Assert.True(past.Last.Count <= 2 && past.Pieces.Count == past.Pieces.Distinct().Count());
        Assert.Null(record.Overland); // what a session would go on with
        Assert.DoesNotContain(record.Buffs, b => book.Effects.Find(b.Key)?.Debuff == true);
    }

    [Client070InstallFact]
    public async Task An_abstract_treasure_hunter_pays_the_hunter_digs_the_treasure_and_has_the_art_authenticated()
    {
        await using EmbeddedServer server = await StartAsync(p => p.Size = 4);
        BotPopulation population = server.Population!;
        TreasureBook book = TreasureBook.For(server.Context.Settings);
        Assert.True(book.Present);
        NpcDefinition hunter = server.Context.Data.Npcs[book.Npcs.Hunter];
        string piece = book.Rules.PieceItems[0];
        (PopulationBot bot, CharacterRecord record) = Doing(server, 0, "adventurer", 2_000_000, At(ActivitySimulator.TreasureMap, hunter, "combine:0"), ("SKILL_SWORD", 40), ("SKILL_HAND", 40));
        Locked(server, () => population.Progress.AddItem(record, piece, 15));
        population.Advance(TimeSpan.FromMinutes(2), TimeSpan.FromMinutes(1));
        var made = Locked(server, () => (Maps: record.TreasureMaps.ToList(), Pieces: population.Progress.Count(record, piece), record.Money, Made: bot.Tally.GetValueOrDefault("map made"),
            MapItems: book.Rules.MapItems.Sum(item => population.Progress.Count(record, item))));
        foreach (string line in Locked(server, () => bot.History.ToList())) Say(line);
        Assert.Equal(1, made.Made);
        Assert.Equal(0, made.Pieces);
        Assert.Single(made.Maps);
        Assert.Equal(1, made.MapItems);
        // the guide's price: 1,500 x 15^2 = 337,500 (and 200,000 more if a level 2+ map was read straight away)
        Assert.True(made.Money <= 2_000_000 - book.Rules.Cost(15), $"silver {made.Money}");

        // the dig: an unguarded spot in the Athens suburb, map read
        TreasureSpot spot = book.Spots.Values.First(s => !s.Guarded && s.Scene / 1000 == 1024);
        lock (server.Context.World.Sync)
        {
            TreasureMapRecord map = record.TreasureMaps[0];
            map.Spot = spot.Id;
            map.Treasure = spot.Treasure;
            map.Authenticated = true;
            Begin(server, bot, new PopulationActivity { Kind = ActivitySimulator.Dig, Scene = spot.Scene, X = spot.X, Z = spot.Z, ToX = spot.X, ToZ = spot.Z, Target = spot.Id.ToString() });
        }
        population.Advance(TimeSpan.FromMinutes(2), TimeSpan.FromMinutes(1));
        var dug = Locked(server, () => (Maps: record.TreasureMaps.Count, Treasure: population.Progress.Count(record, spot.Treasure) + (record.Discoveries.Contains(book.ByKey[spot.Treasure].Discovery) ? 1 : 0),
            Dug: bot.Tally.GetValueOrDefault("treasure dug")));
        foreach (string line in Locked(server, () => bot.History.ToList())) Say(line);
        Assert.Equal(1, dug.Dug);
        Assert.Equal(0, dug.Maps);
        Assert.True(dug.Treasure >= 1);

        // the identifier: the art treasure and a discovery logbook for the guide's silver and reputation
        TreasureDefinition art = book.Treasures.First(t => t.Kind == "art" && t.Silver > 0);
        DiscoveryBook discoveries = DiscoveryBook.For(server.Context.Settings);
        DiscoveryDefinition temple = discoveries.ById[5000001];
        string logbook = temple.Item;
        NpcDefinition identifier = server.Context.Data.Npcs.Values.First(n => ClientSession.IsIdentifier(n) && n.Event.Length == 0 && n.Scene / 1000 == 1024);
        long before = 0, fame = 0;
        lock (server.Context.World.Sync)
        {
            record.Items?.Clear();
            population.Progress.AddItem(record, art.Key, 1);
            population.Progress.AddItem(record, logbook, 1);
            record.AuthenticatedDiscoveries = [];
            record.Discoveries.Add(temple.Id);
            before = bot.SilverEarned;
            fame = record.Reputation;
            Begin(server, bot, At(ActivitySimulator.Appraise, identifier));
        }
        population.Advance(TimeSpan.FromMinutes(2), TimeSpan.FromMinutes(1));
        foreach (string line in Locked(server, () => bot.History.ToList())) Say(line);
        Say(Locked(server, () => string.Join(", ", record.Items!.Values.Select(s => s.Name + " x" + s.Amount))));
        (int silver, int reputation) = DiscoveryBook.AuthenticationWorth(temple);
        Assert.Contains(temple.Id, record.AuthenticatedDiscoveries!);
        var paid = Locked(server, () => (Silver: bot.SilverEarned - before, Reputation: record.Reputation - fame, Left: population.Progress.Count(record, art.Key) + population.Progress.Count(record, logbook)));
        Assert.Equal(0, paid.Left);
        Assert.True(paid.Silver >= art.Silver + silver, $"paid {paid.Silver}");
        Assert.True(paid.Reputation >= art.Reputation + reputation, $"reputation {paid.Reputation}");
    }

    [Client070InstallFact]
    public async Task An_abstract_explorer_finds_a_discovery_at_sea_and_a_flashing_place_gives_map_pieces()
    {
        await using EmbeddedServer server = await StartAsync(p => p.Size = 4);
        BotPopulation population = server.Population!;
        DiscoveryBook discoveries = DiscoveryBook.For(server.Context.Settings);
        TradePort athens = population.World.PortNamed("Athens")!;
        DiscoveryDefinition spot = discoveries.ByScene[athens.Market.Map].Where(s => s.Grade == 1).OrderBy(s => (s.X - athens.Market.X) * (s.X - athens.Market.X) + (s.Z - athens.Market.Z) * (s.Z - athens.Market.Z)).First();
        var cruise = new PopulationActivity { Kind = ActivitySimulator.Explore, Scene = athens.Market.Map, X = athens.Market.X, Z = athens.Market.Z, ToX = spot.X, ToZ = spot.Z, AtSea = true, ToScene = athens.Scene, Target = "d" + spot.Id };
        (PopulationBot bot, CharacterRecord record) = Doing(server, 0, "adventurer", 5000, cruise, ("SKILL_NAVIGATE", 60));
        long xp = Locked(server, () => record.SkillExperience.GetValueOrDefault("SKILL_NAVIGATE"));
        for (int attempt = 0; attempt < 8 && !Locked(server, () => record.Discoveries.Contains(spot.Id)); attempt++)
        {
            if (attempt > 0) Begin(server, bot, cruise);
            population.Advance(TimeSpan.FromMinutes(2), TimeSpan.FromMinutes(1));
        }
        foreach (string line in Locked(server, () => bot.History.ToList())) Say(line);
        Assert.True(Locked(server, () => record.Discoveries.Contains(spot.Id)), "no discovery");
        Assert.True(Locked(server, () => population.Progress.Count(record, spot.Item.Length > 0 ? spot.Item : spot.Key)) >= 1, "no logbook");

        TreasurePieceSpot place = TreasureBook.For(server.Context.Settings).PieceSpots.First(p => p.Scene == athens.Market.Map);
        lock (server.Context.World.Sync)
            Begin(server, bot, new PopulationActivity { Kind = ActivitySimulator.Explore, Scene = place.Scene, X = athens.Market.X, Z = athens.Market.Z, ToX = place.X, ToZ = place.Z, AtSea = true, ToScene = athens.Scene, Target = "p" + place.Id });
        population.Advance(TimeSpan.FromMinutes(2), TimeSpan.FromMinutes(1));
        TreasureRules rules = TreasureBook.For(server.Context.Settings).Rules;
        Assert.True(Locked(server, () => rules.PieceItems.Sum(p => population.Progress.Count(record, p))) >= 1, "no pieces");
        Assert.True(Locked(server, () => record.TreasurePieceSpots.ContainsKey(place.Id)), "the place does not rest");
    }

    [Client070InstallFact]
    public async Task Abstract_quests_fight_their_kills_and_level_steps_are_handed_in()
    {
        await using EmbeddedServer server = await StartAsync(p => p.Size = 4);
        BotPopulation population = server.Population!;
        QuestBook quests = QuestBook.For(server.Context.Settings);
        QuestDefinition? kill = population.World.Quests.Select(q => q.Quest)
            .Where(q => q.Kind == QuestKind.Kill && q.Prerequisites.Count == 0 && q.MinSkills.Count == 0 && q.Event.Length == 0 && q.MaxLevel == 0 && q.Count is > 1 and <= 10 && q.Targets.Count == 0)
            .FirstOrDefault(q => population.World.Grounds.Any(g => g.Monsters.Any(m => QuestNames.Matches(q.TargetName, m.Name) && m.Level <= 10)));
        Assert.NotNull(kill);
        var giver = population.World.Quests.First(q => q.Quest.Id == kill!.Id);
        var activity = new PopulationActivity { Kind = ActivitySimulator.Quest, Scene = giver.Scene, X = giver.X, Z = giver.Z, ToX = giver.X, ToZ = giver.Z, Target = kill!.Id.ToString() };
        (PopulationBot bot, CharacterRecord record) = Doing(server, 0, "grinder", 5000, activity, ("SKILL_SWORD", 80), ("SKILL_HAND", 80), ("SKILL_LEECHCRAFT", 40));
        int kills = Locked(server, () => bot.Kills);
        population.Advance(TimeSpan.FromMinutes(2), TimeSpan.FromMinutes(1));
        foreach (string line in Locked(server, () => bot.History.ToList())) Say(line);
        Assert.True(Locked(server, () => record.CompletedQuests.Any(q => q.Id == kill.Id)), $"kill quest {kill.Id} not done");
        Assert.True(Locked(server, () => bot.Kills) - kills >= kill.Count, "the quest's kills were not fought");

        // every 0.70 "reach level N" step is retired or a hunt now (quest-hidden.csv, docs/design/quest-gaps.md): nothing left to hand in
        QuestDefinition? level = quests.Quests.FirstOrDefault(q => q.Kind == QuestKind.Level && q.Skill != "TOTAL" && q.Prerequisites.Count == 0 && q.Event.Length == 0 && q.Giver != 0 && !quests.IsHidden(q.Id)
                                                         && population.World.Quests.Any(w => w.Quest.Id == q.Id) && q.MinSkills.Count == 0);
        if (level == null) return;
        var at = population.World.Quests.First(q => q.Quest.Id == level.Id);
        lock (server.Context.World.Sync)
        {
            population.Progress.SetSkillLevel(record, "SKILL_SWORD", Math.Max(level.Count, level.MinLevel));
            // a profession Level step reads the vocation level (docs/systems-070.md)
            record.VocationExp = server.Context.Data.Rules.Vocation.TotalAt(Math.Max(level.Count, level.MinLevel));
            Begin(server, bot, new PopulationActivity { Kind = ActivitySimulator.Quest, Scene = at.Scene, X = at.X, Z = at.Z, ToX = at.X, ToZ = at.Z, Target = level.Id.ToString() });
        }
        population.Advance(TimeSpan.FromMinutes(2), TimeSpan.FromMinutes(1));
        Assert.True(Locked(server, () => record.CompletedQuests.Any(q => q.Id == level.Id)), $"level quest {level.Id} not handed in");
    }

    [Client070InstallFact]
    public async Task An_abstract_arena_match_is_fought_against_another_character_by_the_arena_rules()
    {
        await using EmbeddedServer server = await StartAsync(p => p.Size = 4);
        BotPopulation population = server.Population!;
        NpcDefinition npc = server.Context.Data.Npcs.Values.First(n => n.Scene == server.Context.Settings.World.StartScene && n.Event.Length == 0);
        (PopulationBot a, CharacterRecord ra) = Doing(server, 0, "grinder", 1000, At(ActivitySimulator.Arena, npc), ("SKILL_SWORD", 30), ("SKILL_HAND", 30));
        (PopulationBot b, CharacterRecord rb) = Doing(server, 1, "pirate", 1000, new PopulationActivity { Kind = ActivitySimulator.Rest, Scene = npc.Scene, X = npc.X, Z = npc.Z }, ("SKILL_SWORD", 30), ("SKILL_HAND", 30));
        lock (server.Context.World.Sync)
        {
            b.Activity!.End = population.Now + 3600;
            foreach (PopulationBot other in population.Bots.Skip(2)) { other.Online = false; other.NextPresenceCheck = population.Now + 86400; other.SessionEnd = 0; }
        }
        population.Advance(TimeSpan.FromMinutes(2), TimeSpan.FromMinutes(1));
        var result = Locked(server, () => (ra.ArenaWins, ra.ArenaLosses, rb.ArenaWins, rb.ArenaLosses, ra.ArenaPoints, rb.ArenaPoints, ra.Money, rb.Money));
        Say(result.ToString());
        Assert.Equal(1, result.Item1 + result.Item2);
        Assert.Equal(result.Item1, result.Item4);
        Assert.Equal(result.Item2, result.Item3);
        Assert.Equal(ArenaDirectory.WinPoints, result.Item5 + result.Item6);
        Assert.True(result.Item7 + result.Item8 >= 2000 + ArenaDirectory.WinSilver, "the winner's silver");
    }

    [Client070InstallFact]
    public async Task An_abstract_fisher_turns_in_its_catch_at_the_fishing_envoy()
    {
        await using EmbeddedServer server = await StartAsync(p => p.Size = 4);
        BotPopulation population = server.Population!;
        GameEventDefinition fishing = server.Context.Data.Events.Events.First(e => e.Key == "fishing");
        lock (server.Context.World.Sync) EventDirectory.Of(server.Context).Force(fishing.Key, true);
        EventTurnIn turnIn = fishing.TurnIns[0];
        NpcDefinition envoy = server.Context.Data.Npcs.Values.First(n => n.Event == fishing.Key);
        (PopulationBot bot, CharacterRecord record) = Doing(server, 0, "gatherer", 1000, At(ActivitySimulator.Event, envoy), ("SKILL_HALIEUTICS", 20));
        lock (server.Context.World.Sync)
            foreach ((string item, int count) in turnIn.Needs) population.Progress.AddItem(record, item, count);
        population.Advance(TimeSpan.FromMinutes(2), TimeSpan.FromMinutes(1));
        foreach (string line in Locked(server, () => bot.History.ToList())) Say(line);
        Assert.Equal(1, Locked(server, () => bot.Tally.GetValueOrDefault("event turn-in")));
        // the catch handed over and the envoy's silver paid (SilverEarned: what the bot spends afterwards does not count)
        Assert.True(Locked(server, () => turnIn.Needs.All(n => population.Progress.Count(record, n.Key) == 0)), "the catch was not handed over");
        Assert.True(Locked(server, () => bot.SilverEarned) >= turnIn.Silver, $"silver earned {Locked(server, () => bot.SilverEarned)}, turn-in pays {turnIn.Silver}");
    }

    // ---------------------------------------------------------------- full tier

    private static readonly Lazy<WorldAtlas> LazyAtlas = new(() => WorldAtlas.Load(Path.Combine(TestEnvironment.RepositoryRoot, "data", "game"),
        OpenVCO.Formats.ClientVersion.GeneratedFolderName(OpenVCO.Formats.ClientVersion.Detect(TestEnvironment.ClientPath))));

    private static Persona Only(Persona persona, string name, params string[] keep)
    {
        foreach (string key in persona.Weights.Keys.ToList())
            if (!keep.Contains(key) && key is not ("Defend" or "Rest")) persona.Weights[key] = 0;
        foreach (string pursuit in new[] { "Treasure", "Appraise", "Fish", "Loiter", "Browse", "Unload" })
            if (!keep.Contains(pursuit)) persona.Weights[pursuit] = 0;
        foreach (string pursuit in keep) persona.Weights[pursuit] = Math.Max(1, persona.Weight(pursuit));
        return persona.Clone(name);
    }

    private BotRunner Runner(EmbeddedServer server, string prefix, Persona persona)
    {
        server.Settings.Bots.CharacterNames[BotRunner.AccountName(prefix, 1)] = persona.CharacterName;
        var runner = new BotRunner(new BotRunnerOptions
        {
            ListPort = server.ListPort, AccountPrefix = prefix, Seed = 5, ClientPath = TestEnvironment.ClientPath, Atlas = LazyAtlas.Value,
        }, _ => PersonaBrain.Create(persona));
        runner.Log += line => Say($"{GameClock.Now:HH:mm:ss.f} {line}");
        return runner;
    }

    private static async Task<bool> WaitAsync(Func<bool> condition, TimeSpan timeout)
    {
        DateTime deadline = GameClock.UtcNow + timeout;
        while (GameClock.UtcNow < deadline)
        {
            if (condition()) return true;
            await GameClock.Delay(250);
        }
        return condition();
    }

    private static async Task StopAsync(CancellationTokenSource stop, Task running)
    {
        stop.Cancel();
        try { await running; } catch (OperationCanceledException) { }
    }

    private static ClientSession? Session(EmbeddedServer server, string name)
    {
        lock (server.Context.World.Sync) return server.Context.World.FindPlayer(name);
    }

    [Client070InstallFact]
    public async Task A_playing_bot_reads_its_map_walks_to_the_mark_digs_the_treasure_and_has_it_authenticated()
    {
        await using EmbeddedServer server = await StartAsync(_ => { }, population: false);
        TreasureBook book = TreasureBook.For(server.Context.Settings);
        TreasureSpot spot = book.Spots.Values.Where(s => !s.Guarded && s.Scene == 1024999 && book.Art(s.Treasure) != null).OrderBy(s => s.Id).First();
        Persona persona = Only(PersonaCatalog.Adventurer(), "Digger", "Treasure", "Appraise");
        BotRunner runner = Runner(server, "ovbotdig", persona);
        using var stop = GameWait.Timeout(TimeSpan.FromSeconds(460));
        Task running = runner.RunAsync(1, stop.Token);
        // the bot's game minutes (walks, voyages, work) on a game clock four times faster
        using IDisposable faster = GameClock.Faster(4);
        Assert.True(await WaitAsync(() => Session(server, "Digger") is { InWorld: true }, TimeSpan.FromSeconds(40)), "the bot did not log in");
        lock (server.Context.World.Sync)
        {
            ClientSession digger = server.Context.World.FindPlayer("Digger")!;
            digger.Character.TreasureMaps.Add(new TreasureMapRecord { Level = 1, Material = 0, Treasure = spot.Treasure, Spot = spot.Id, Authenticated = true });
            digger.GiveItem(book.Rules.MapItems[0], 1);
        }
        bool dug = await WaitAsync(() => Locked(server, () => Session(server, "Digger")?.Character.Discoveries.Contains(book.ByKey[spot.Treasure].Discovery) == true), TimeSpan.FromSeconds(200));
        Assert.True(dug, "the bot did not dig up the treasure");
        long silver = Locked(server, () => Session(server, "Digger")!.Money);
        bool appraised = await WaitAsync(() => Locked(server, () => Session(server, "Digger") is { } s && s.Money >= silver + book.ByKey[spot.Treasure].Silver), TimeSpan.FromSeconds(200));
        await StopAsync(stop, running);
        Assert.True(appraised, "the art treasure was not authenticated");
    }

    [Client070InstallFact]
    public async Task A_fishing_bot_without_a_net_buys_one_at_the_shipyard_item_tab()
    {
        await using EmbeddedServer server = await StartAsync(_ => { }, population: false);
        Persona persona = Only(PersonaCatalog.Gatherer(), "Netter", "Fish");
        BotRunner runner = Runner(server, "ovbotnet", persona);
        using var stop = GameWait.Timeout(TimeSpan.FromSeconds(200));
        Task running = runner.RunAsync(1, stop.Token);
        // the bot's game minutes (walks, voyages, work) on a game clock four times faster
        using IDisposable faster = GameClock.Faster(4);
        Assert.True(await WaitAsync(() => Session(server, "Netter") is { InWorld: true }, TimeSpan.FromSeconds(40)), "the bot did not log in");
        lock (server.Context.World.Sync)
        {
            ClientSession netter = server.Context.World.FindPlayer("Netter")!;
            netter.SetMoney(20000);
            new RecordProgress(server.Context.Data, server.Context.Settings.EffectiveClientVersion == "0.70").SetSkillLevel(netter.Character, "SKILL_HALIEUTICS", 5);
            foreach (string net in ClientSession.FishingNets) while (netter.Owned(net) > 0) netter.TakeOwned(net, 1, "(test)");
            netter.SendSkillState();
        }
        // a net bought at the shipyard is fitted to the ship at once (SHIP-09)
        bool bought = await WaitAsync(() => Locked(server, () => Session(server, "Netter") is { } s && (s.Character.ShipNet != null || ClientSession.FishingNets.Any(net => s.Owned(net) > 0))), TimeSpan.FromSeconds(150));
        await StopAsync(stop, running);
        Assert.True(bought, "the bot bought no fishing net");
    }

    // ---------------------------------------------------------------- the 30-day report

    /// <summary>
    /// 96 abstract bots over 30 simulated days: how many took part in each activity (and how often), and whether progression
    /// stays healthy (levels and silver rise, deaths stay rare). Written to the test output and %TEMP%/openvco-activity-coverage.txt.
    /// </summary>
    [Client070InstallFact]
    public async Task Thirty_day_population_takes_part_in_every_activity()
    {
        await using EmbeddedServer server = await StartAsync(p => { p.Size = 96; p.TickMilliseconds = 60_000; });
        BotPopulation population = server.Population!;
        var start = Locked(server, () => population.Bots.ToDictionary(b => b.Name, b => (Level: population.Progress.TotalLevel(population.Record(b)!), Money: population.Record(b)!.Money)));
        var watch = System.Diagnostics.Stopwatch.StartNew();
        string progress = Path.Combine(Path.GetTempPath(), "openvco-activity-coverage.progress");
        File.WriteAllText(progress, "");
        for (int day = 0; day < 30; day++)
        {
            population.Advance(TimeSpan.FromDays(1), TimeSpan.FromMinutes(10));
            File.AppendAllText(progress, $"day {day + 1}: {watch.Elapsed.TotalSeconds:F0} s\n");
        }
        var report = new System.Text.StringBuilder();
        void Line(string s) { report.AppendLine(s); Say(s); }
        Line($"30 simulated days, {population.Bots.Count} bots, {watch.Elapsed.TotalSeconds:F0} s");
        lock (server.Context.World.Sync)
        {
            var keys = population.Bots.SelectMany(b => b.Tally.Keys).Distinct().OrderBy(k => k, StringComparer.Ordinal).ToList();
            Line("activity / outcome | bots | times | by persona (bots)");
            foreach (string key in keys)
            {
                var doing = population.Bots.Where(b => b.Tally.GetValueOrDefault(key) > 0).ToList();
                string personas = string.Join(", ", doing.GroupBy(b => b.Persona).OrderBy(g => g.Key).Select(g => $"{g.Key} {g.Count()}"));
                Line($"{key} | {doing.Count} | {doing.Sum(b => b.Tally[key])} | {personas}");
            }
            var gains = population.Bots.Select(b => population.Progress.TotalLevel(population.Record(b)!) - start[b.Name].Level).OrderBy(g => g).ToList();
            var silver = population.Bots.Select(b => population.Record(b)!.Money).OrderBy(m => m).ToList();
            Line($"total level gain: min {gains[0]}, median {gains[gains.Count / 2]}, max {gains[^1]}, average {gains.Average():F0}");
            Line($"silver: median {silver[silver.Count / 2]:N0}, max {silver[^1]:N0}");
            Line($"kills {population.Bots.Sum(b => b.Kills)}, quests {population.Bots.Sum(b => b.QuestsDone)}, deaths {population.Bots.Sum(b => b.Deaths)}, sinkings {population.Bots.Sum(b => b.Sinkings)}");
            Line($"discoveries {population.Bots.Sum(b => population.Record(b)!.Discoveries.Count)}, arena points {population.Bots.Sum(b => population.Record(b)!.ArenaPoints)}, nobles {population.Bots.Count(b => population.Record(b)!.Rank > 0)}");
            TreasureRules rules = TreasureBook.For(server.Context.Settings).Rules;
            foreach (var group in population.Bots.GroupBy(b => b.Persona).OrderBy(g => g.Key))
                Line($"{group.Key}: map pieces held {group.Average(b => rules.PieceItems.Sum(p => population.Progress.Count(population.Record(b)!, p))):F1}, maps {group.Average(b => population.Record(b)!.TreasureMaps.Count):F1}, "
                     + $"free bag slots {group.Average(b => population.Progress.FreeSlots(population.Record(b)!)):F1}, discoveries {group.Average(b => population.Record(b)!.Discoveries.Count):F1}, "
                     + $"silver median {group.Select(b => population.Record(b)!.Money).OrderBy(m => m).ElementAt(group.Count() / 2):N0}");
            File.WriteAllText(Path.Combine(Path.GetTempPath(), "openvco-activity-coverage.txt"), report.ToString());
            int Bots(string key) => population.Bots.Count(b => b.Tally.GetValueOrDefault(key) > 0);
            foreach (string key in new[] { ActivitySimulator.Grind, ActivitySimulator.Quest, ActivitySimulator.Gather, ActivitySimulator.Craft, ActivitySimulator.TradeSell,
                         ActivitySimulator.SeaHunt, ActivitySimulator.Auction, ActivitySimulator.Arena, ActivitySimulator.Explore, "discovery", "map piece", ActivitySimulator.Appraise })
                Assert.True(Bots(key) > 0, $"nobody did {key}");
            Assert.True(gains.Count(g => g > 0) >= gains.Count * 9 / 10, "a tenth of the bots did not progress");
            Assert.True(population.Bots.Sum(b => b.Deaths) < population.Bots.Sum(b => b.Kills) / 50, "too many deaths");
            // spread by role: not everyone does everything
            Assert.True(Bots(ActivitySimulator.Explore) < population.Bots.Count, "every bot explores");
        }
    }
}
