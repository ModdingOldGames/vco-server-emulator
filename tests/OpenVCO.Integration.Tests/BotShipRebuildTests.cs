using OpenVCO.Protocol;
using OpenVCO.Bots;
using OpenVCO.Bots.Behaviours;
using OpenVCO.Bots.Knowledge;
using OpenVCO.Bots.Personas;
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
/// Bots progress their ships under the players' rules (ShipRebuildRules, ClientSession.RebuildShip): shipyards sell only the
/// beginner ship, so the population's abstract captains and the playing bots rebuild the flagship level by level towards the
/// class of their role (traders merchant ships, sea fighters battle ships, explorers adventure ships), paying the yard's silver
/// and materials at a port that rebuilds the level, once the class's ship attribute (Structure / Military Equipment /
/// Maneuverability) has the level the step asks for.
/// </summary>
[Collection("server")]
public sealed class BotShipRebuildTests
{
    private readonly ServerFixture _fixture;
    private readonly ITestOutputHelper _output;

    public BotShipRebuildTests(ServerFixture fixture, ITestOutputHelper output)
    {
        _fixture = fixture;
        _output = output;
    }

    private void Say(string line)
    {
        try { _output.WriteLine(line); } catch (InvalidOperationException) { }
    }

    private static async Task<EmbeddedServer> StartPopulationAsync()
    {
        string work = TestFolders.New("ships");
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
        settings.Population.Size = 3;
        settings.Population.FullBots = false;
        settings.Population.InitialAgeDaysMax = 0;
        settings.Population.TickMilliseconds = 600_000;
        settings.Population.MinBotsAroundPlayer = 0;
        settings.Population.Seed = 5151;
        settings.Population.Guilds = false;
        return await EmbeddedServer.StartAsync(settings, default, new EmbeddedServerOptions { ConfigureLogging = false });
    }

    /// <summary>Makes a population bot a captain of <paramref name="persona"/> on <paramref name="model"/> with these skills
    /// and silver and an empty bag, and has it run an errand in <paramref name="port"/> that ends in a minute.</summary>
    private static (PopulationBot Bot, CharacterRecord Record) Captain(EmbeddedServer server, string persona, int model, int money, string port,
        params (string Skill, int Level)[] skills)
    {
        BotPopulation population = server.Population!;
        lock (server.Context.World.Sync)
        {
            PopulationBot bot = population.Bots[0];
            CharacterRecord record = population.Record(bot)!;
            bot.Persona = persona;
            record.Fleet = [new OwnedShip { Model = model, Port = port }];
            record.ActiveShip = 0;
            record.HasEveryAchievement(server.Context);
            record.Money = money;
            record.Bank = 0;
            record.Items?.Clear();
            record.WorkRoute = 0;
            foreach ((string skill, int level) in skills) population.Progress.SetSkillLevel(record, skill, level);
            Errand(server, bot, port);
            return (bot, record);
        }
    }

    private static void Errand(EmbeddedServer server, PopulationBot bot, string port)
    {
        BotPopulation population = server.Population!;
        lock (server.Context.World.Sync)
        {
            TradePort at = population.World.PortNamed(port) ?? throw new InvalidOperationException("no market port " + port);
            long now = population.Now;
            bot.Online = true;
            bot.SessionEnd = now + 6 * 3600;
            bot.NextPresenceCheck = now + 6 * 3600;
            bot.Clock = now;
            bot.Hp = 1;
            bot.Activity = new PopulationActivity
            {
                Kind = ActivitySimulator.Errand, Scene = at.Scene, X = at.X, Z = at.Z, ToX = at.X, ToZ = at.Z, Start = now, End = now + 60,
            };
        }
    }

    [ClientInstallFact]
    public async Task An_overloaded_bot_unloads_before_it_logs_off_and_a_closed_events_article_goes_too()
    {
        await using EmbeddedServer server = await StartPopulationAsync();
        BotPopulation population = server.Population!;
        ShipDefinition freighter = Ship(ShipCatalog.Load(server.Context.Settings), ShipRebuildRules.Merchant, 1);
        (PopulationBot bot, CharacterRecord record) = Captain(server, "grinder", freighter.Model, 5_000, "Genoa");
        GameData data = server.Context.Data;
        QuestBook book = QuestBook.For(server.Context.Settings);
        // an article only a quest of an event that is not on asks for (whatever day the test runs)
        string item = book.Quests.First(q => q.Event.Length > 0 && !ClientSession.EventWindowOpen(data.Rules.Pvp, q.Event, GameClock.Now)
            && q.Drops.Any(d => ItemCatalog.Weight(d.Item) > 0 && data.PriceOf(d.Item) > 0
                && !book.Quests.Any(o => (o.Event.Length == 0 || ClientSession.EventWindowOpen(data.Rules.Pvp, o.Event, GameClock.Now)) && o.Drops.Any(x => x.Item == d.Item))))
            .Drops.First(d => ItemCatalog.Weight(d.Item) > 0 && data.PriceOf(d.Item) > 0).Item;
        lock (server.Context.World.Sync)
        {
            int many = (int)(population.Progress.LoadMax(record) * 0.95f / ItemCatalog.Weight(item));
            record.Items = new() { [1] = new ItemStack { Name = item, Photo = data.PhotoOf(item), Amount = many } };
            Assert.True(population.Progress.Load(record) * 100 > population.Progress.LoadMax(record) * data.Rules.Character.RunLoadPercent, "not overloaded");
            // in the middle of a hunt when the session ends
            bot.Activity!.Kind = ActivitySimulator.Idle;
            bot.Activity.End = population.Now + 3600;
            bot.SessionEnd = population.Now + 60;
        }
        population.Advance(TimeSpan.FromMinutes(20), TimeSpan.FromMinutes(1));
        lock (server.Context.World.Sync)
        {
            List<string> history = bot.History.ToList();
            foreach (string line in history) Say(line);
            Say($"{item}: {population.Progress.Count(record, item)} left, load {population.Progress.Load(record)}/{population.Progress.LoadMax(record)}");
            int unloaded = history.FindIndex(h => h.Contains("unloaded the bag")), off = history.FindIndex(h => h.Contains("logs off"));
            Assert.True(unloaded >= 0 && off > unloaded, "logged off without unloading");
            Assert.False(bot.Online, "still online");
            Assert.True(population.Progress.Load(record) <= population.Progress.LoadMax(record) * ActivitySimulator.UnloadTo, "the event's article stayed in the bag");
        }
    }

    private static ShipDefinition Ship(ShipCatalogData yard, int kind, int tier) => yard.FindAll(kind, tier).First(s => s.Profession == 0);

    private static T Locked<T>(EmbeddedServer server, Func<T> read)
    {
        lock (server.Context.World.Sync) return read();
    }

    private const string PigIron = "IDName00003823", Timber1 = "IDName00003846";

    /// <summary>The yard's level 1 timber and metal cost what the smith charges (the BBO live price, docs/market-prices.md
    /// section 8): the first rebuild at the yard alone is 500 silver + 2 x 2,000 + 2 x 2,000 + a mast and a helm.</summary>
    [ClientInstallFact]
    public async Task The_yards_timber_and_metal_cost_what_the_smith_charges()
    {
        await using EmbeddedServer server = await StartPopulationAsync();
        ShipCatalogData yard = ShipCatalog.Load(server.Context.Settings);
        foreach (string item in new[] { PigIron, Timber1 })
        {
            Assert.Equal(server.Context.Data.ShopPriceOf(item), yard.FindSupply(item)!.Price);
            Assert.Equal(2000, yard.FindSupply(item)!.Price);
        }
        long first = yard.FindRebuild(1)!.Silver + ShipRebuildRules.Materials(yard.Rules, server.Context.Data, yard.FindRebuild(1)!, 1)
            .Sum(m => (long)(yard.FindSupply(m.Key)?.Price ?? server.Context.Data.ShopPriceOf(m.Key)) * m.Value);
        Say($"first rebuild bought entirely at the yard: {first} silver");
        Assert.InRange(first, 8500, 10_000);
    }

    [ClientInstallFact]
    public async Task A_trader_bot_buys_its_timber_and_metal_from_the_gatherers_and_rebuilds_into_the_level_one_merchant_ship()
    {
        await using EmbeddedServer server = await StartPopulationAsync();
        BotPopulation population = server.Population!;
        ShipCatalogData yard = ShipCatalog.Load(server.Context.Settings);
        ShipDefinition freighter = Ship(yard, ShipRebuildRules.Merchant, 1);
        // The gathering skills that make a ship's timber and metal (50e7b56) are learned already: an errand pays for its lessons
        // before the rebuild and lessons are not held back for the ship (ActivitySimulator), so a trader without Mining spent
        // 1,300 of its 2,500 silver on the lesson and was 100 short of the rebuild (c87ffa0 diagnosis).
        (PopulationBot bot, CharacterRecord record) = Captain(server, "trader", server.Context.Settings.World.ShipModel, 2500, "Athens",
            ("SKILL_NAVIGATE", 1), ("SKILL_MINING", 1), ("SKILL_LUMBER", 1));
        // nobody sells timber or metal at the auction house yet: 2,500 silver do not cover the yard's prices, the bot saves
        population.Advance(TimeSpan.FromMinutes(3), TimeSpan.FromMinutes(1));
        Assert.Equal(0, Locked(server, () => bot.ShipsRebuilt));
        Assert.Equal(0, Locked(server, () => population.Progress.Count(record, PigIron) + population.Progress.Count(record, Timber1)));
        // gatherers list Pig Iron and Level 1 Timber well under the merchant (within the bot cap, twice the base price)
        Systems070Directory house = Systems070Directory.Of(server.Context);
        AuctionLot iron, timber;
        lock (server.Context.World.Sync)
        {
            record.Money = 2500; // (lessons may have taken some of it meanwhile)
            iron = house.List("SomeMiner", PigIron, server.Context.Data.PhotoOf(PigIron), 5, 150, listedAt: population.Now, save: false);
            timber = house.List("SomeLogger", Timber1, server.Context.Data.PhotoOf(Timber1), 5, 100, listedAt: population.Now, save: false);
        }
        Errand(server, bot, "Athens");
        population.Advance(TimeSpan.FromMinutes(3), TimeSpan.FromMinutes(1));
        var after = Locked(server, () => (Model: record.Fleet![record.ActiveShip].Model, bot.ShipsRebuilt, record.Money, History: bot.History.ToList()));
        foreach (string line in after.History) Say(line);
        Assert.Equal(1, after.ShipsRebuilt);
        Assert.Equal(freighter.Model, after.Model);
        Assert.Contains(after.History, line => line.Contains("rebuilt the") && line.Contains(freighter.Label));
        // two of each from the lots (not the yard's 2,000), the yard's 500 silver and a level 1 mast and helm
        Assert.Equal(3, Locked(server, () => iron.Amount));
        Assert.Equal(3, Locked(server, () => timber.Amount));
        Assert.True(after.Money <= 2500 - 500 - 2 * 150 - 2 * 100, $"silver left {after.Money}");
        Assert.True(after.Money >= 2500 - 500 - 2 * 150 - 2 * 100 - 2 * 2000, $"silver left {after.Money}: paid the yard for the parts?");
        // nothing left over: the materials went into the ship
        Assert.True(Locked(server, () => ShipRebuildRules.Materials(yard.Rules, server.Context.Data, yard.FindRebuild(1)!, 1)
            .All(m => population.Progress.Count(record, m.Key) == 0)));
    }

    [ClientInstallFact]
    public async Task A_trader_bot_with_no_gatherers_about_saves_up_and_pays_the_yards_price()
    {
        await using EmbeddedServer server = await StartPopulationAsync();
        BotPopulation population = server.Population!;
        ShipCatalogData yard = ShipCatalog.Load(server.Context.Settings);
        ShipDefinition freighter = Ship(yard, ShipRebuildRules.Merchant, 1);
        (PopulationBot bot, CharacterRecord record) = Captain(server, "trader", server.Context.Settings.World.ShipModel, 12_000, "Athens",
            ("SKILL_NAVIGATE", 1));
        population.Advance(TimeSpan.FromMinutes(3), TimeSpan.FromMinutes(1));
        var after = Locked(server, () => (Model: record.Fleet![record.ActiveShip].Model, bot.ShipsRebuilt, record.Money));
        Assert.Equal(1, after.ShipsRebuilt);
        Assert.Equal(freighter.Model, after.Model);
        Assert.True(after.Money <= 12_000 - 500 - 4 * 2000, $"silver left {after.Money}");
    }

    [ClientInstallFact]
    public async Task A_bot_rebuilds_only_when_the_ship_attribute_of_its_class_has_the_steps_level()
    {
        await using EmbeddedServer server = await StartPopulationAsync();
        BotPopulation population = server.Population!;
        ShipCatalogData yard = ShipCatalog.Load(server.Context.Settings);
        RebuildStep two = yard.FindRebuild(2)!;
        ShipDefinition freighter = Ship(yard, ShipRebuildRules.Merchant, 1), merchant = Ship(yard, ShipRebuildRules.Merchant, 2);
        // a level 1 merchant ship whose Military Equipment is high but whose Structure is one short, in Genoa (level 2 yard)
        (PopulationBot bot, CharacterRecord record) = Captain(server, "trader", freighter.Model, 300_000, "Genoa",
            ("SKILL_NAVIGATE", merchant.Voyage + 2), ("SKILL_SPEECHCRAFT", merchant.SecondSkill + 2), ("SKILL_SEABATTLE", 20));
        lock (server.Context.World.Sync)
        {
            OwnedShip owned = record.Fleet![0];
            owned.LevelFight = two.AttributeLevel + 1;
            owned.LevelLoad = two.AttributeLevel - 1;
        }
        bool quiet = population.Simulator.Quiet;
        population.Simulator.Quiet = true; // the level 2 timber and pure iron come from "other players" (no auction lots here)
        try
        {
            population.Advance(TimeSpan.FromMinutes(3), TimeSpan.FromMinutes(1));
            Assert.Equal(freighter.Model, Locked(server, () => record.Fleet![record.ActiveShip].Model));
            Assert.Equal(0, bot.ShipsRebuilt);
            // Structure comes with Eloquence experience (a share of it), as for a player's flagship
            lock (server.Context.World.Sync)
            {
                OwnedShip owned = record.Fleet![record.ActiveShip];
                int before = owned.LevelLoad;
                population.Progress.GainShipExperience(record, ShipAttribute.Load, population.Progress.Rules.ExperienceToNext(before));
                Assert.Equal(before + 1, owned.LevelLoad);
                Assert.Equal(two.AttributeLevel + 1, owned.LevelFight);
            }
            Errand(server, bot, "Genoa");
            population.Advance(TimeSpan.FromMinutes(3), TimeSpan.FromMinutes(1));
        }
        finally
        {
            population.Simulator.Quiet = quiet;
        }
        var after = Locked(server, () => (Model: record.Fleet![record.ActiveShip].Model, bot.ShipsRebuilt, History: bot.History.ToList()));
        foreach (string line in after.History) Say(line);
        Assert.Equal(merchant.Model, after.Model);
        Assert.Equal(1, after.ShipsRebuilt);
    }

    /// <summary>
    /// Level 2 takes 10 Level 2 Timber and 10 Pure Iron, which no shop sells: a trader with neither skill and nobody selling
    /// them learns Lumber and Mining, trains them at the districts (Level 2 Timber: Lumber 11 and level 2 logs; Pure Iron:
    /// Mining 11 and Iron Ore, level 2), saws and smelts the raw logs and ore himself and rebuilds:
    /// weeks of play, not an afternoon.
    /// </summary>
    [ClientInstallFact]
    public async Task A_trader_with_no_materials_for_sale_learns_lumber_and_mining_and_makes_his_level_two_materials_himself()
    {
        await using EmbeddedServer server = await StartPopulationAsync();
        BotPopulation population = server.Population!;
        ShipCatalogData yard = ShipCatalog.Load(server.Context.Settings);
        RebuildStep two = yard.FindRebuild(2)!;
        ShipDefinition freighter = Ship(yard, ShipRebuildRules.Merchant, 1), merchant = Ship(yard, ShipRebuildRules.Merchant, 2);
        (PopulationBot bot, CharacterRecord record) = Captain(server, "trader", freighter.Model, 300_000, "Genoa",
            ("SKILL_NAVIGATE", merchant.Voyage + 2), ("SKILL_SPEECHCRAFT", merchant.SecondSkill + 2));
        lock (server.Context.World.Sync)
        {
            bot.Seed = 1; // one who would rather work for his materials than wait (ShipSkillsWanted: 2 in 3 traders)
            record.Fleet![0].LevelLoad = two.AttributeLevel + 1;
            Assert.Equal(0, population.Progress.SkillLevel(record, "SKILL_LUMBER"));
            Assert.Equal(0, population.Progress.SkillLevel(record, "SKILL_MINING"));
        }
        var history = new List<string>();
        int day = 0;
        for (; day < 120 && Locked(server, () => bot.ShipsRebuilt) == 0; day++)
        {
            population.Advance(TimeSpan.FromDays(1), TimeSpan.FromMinutes(10));
            lock (server.Context.World.Sync)
            {
                record.Fleet![record.ActiveShip].LevelLoad = Math.Max(record.Fleet[record.ActiveShip].LevelLoad, two.AttributeLevel + 1);
                foreach (string line in bot.History) if (!history.Contains(line)) history.Add(line);
            }
        }
        var after = Locked(server, () => (Model: record.Fleet![record.ActiveShip].Model, bot.ShipsRebuilt,
            Lumber: population.Progress.SkillLevel(record, "SKILL_LUMBER"), Mining: population.Progress.SkillLevel(record, "SKILL_MINING")));
        foreach (string line in history.Where(l => l.Contains("learned") || l.Contains("rebuilt") || l.Contains("bought a"))) Say(line);
        Say($"day {day}: Lumber {after.Lumber}, Mining {after.Mining}, rebuilt {after.ShipsRebuilt}; " + Locked(server, () => population.Simulator.ShipOutlook(bot, record)));
        Say(Locked(server, () => $"gathered {bot.Gathered}, crafted {bot.Crafted}; bag/warehouse: " + string.Join(", ",
            new[] { "IDName00004602", "IDName00004604", "IDName00004591", "IDName00004592", "IDName00004593", "IDName00003847", "IDName00003824" }
                .Select(k => $"{server.Context.Data.NameOf(k)} {population.Progress.Count(record, k)}/{record.Warehouse?.Values.Where(s => s.Name == k).Sum(s => s.Amount) ?? 0}"))
            + "; stunts " + string.Join(" ", record.UniqueSkills.Select(u => u.Key + ":" + u.Level))));
        Assert.True(after.Lumber >= 11 && after.Mining >= 11, $"Lumber {after.Lumber}, Mining {after.Mining}");
        Assert.Equal(merchant.Model, after.Model);
        Assert.Equal(1, after.ShipsRebuilt);
        // the slow game: days of work, not an afternoon. His dice follow the clock: 23 of 24 runs on 2026-12-22 took 5-14
        // days (median 10); the other never did, his bag full of odd finds (ActivitySimulator.Crowded)
        Assert.True(day >= 3, $"rebuilt on day {day}");
    }

    /// <summary>A simulated captain in a port with a shipyard has the mast he holds fitted at once, a helm from the auction house now
    /// and then, and keeps both until the next rebuild (Data/ShipParts.cs).</summary>
    [ClientInstallFact]
    public async Task A_captain_has_the_mast_he_holds_fitted_and_buys_a_helm_now_and_then()
    {
        await using EmbeddedServer server = await StartPopulationAsync();
        BotPopulation population = server.Population!;
        GameData data = server.Context.Data;
        ShipDefinition ship = Ship(ShipCatalog.Load(server.Context.Settings), ShipRebuildRules.Battle, 3);
        (PopulationBot bot, CharacterRecord record) = Captain(server, "pirate", ship.Model, 60_000, "Genoa");
        string mast = ShipParts.KeyFor(data, ShipParts.Mast, 3)!, helm = ShipParts.KeyFor(data, ShipParts.Helm, 3)!;
        AuctionLot lot;
        lock (server.Context.World.Sync)
        {
            Assert.True(population.Progress.AddItem(record, mast, 2));
            lot = Systems070Directory.Of(server.Context).List("SomeBuilder", helm, data.PhotoOf(helm), 5, data.PriceOf(helm), listedAt: population.Now, save: false);
        }
        for (int visit = 0; visit < 40 && Locked(server, () => record.Fleet![record.ActiveShip].Helm) == 0; visit++)
        {
            Locked(server, () => { record.Money = 60_000; return 0; });
            Errand(server, bot, "Genoa");
            population.Advance(TimeSpan.FromMinutes(2), TimeSpan.FromMinutes(1));
            if (visit == 0) Assert.Equal((3, 1), Locked(server, () => (record.Fleet![record.ActiveShip].Mast, population.Progress.Count(record, mast) + (record.Warehouse?.Values.Where(s => s.Name == mast).Sum(s => s.Amount) ?? 0))));
        }
        foreach (string line in Locked(server, () => bot.History.ToList())) Say(line);
        Assert.Equal((3, 3, 4), Locked(server, () => (record.Fleet![record.ActiveShip].Mast, record.Fleet[record.ActiveShip].Helm, lot.Amount)));
    }

    /// <summary>What a bot carries for an open quest is not worked up: three Impure Minerals make a Pig Iron, unless quest 12
    /// asks for them; what it holds beyond the quest's need it may smelt.</summary>
    [ClientInstallFact]
    public async Task A_bot_does_not_smelt_the_ore_its_quest_asks_for()
    {
        await using EmbeddedServer server = await StartPopulationAsync();
        BotPopulation population = server.Population!;
        ShipDefinition freighter = Ship(ShipCatalog.Load(server.Context.Settings), ShipRebuildRules.Merchant, 1);
        (PopulationBot bot, CharacterRecord record) = Captain(server, "gatherer", freighter.Model, 5_000, "Genoa", ("SKILL_MINING", 5));
        const string ore = "IDName00004591";
        QuestDefinition quest = QuestBook.For(server.Context.Settings).Find(12)!;
        Assert.Equal((QuestKind.Bring, ore, 60), (quest.Kind, quest.Item, quest.Count));
        var work = typeof(ActivitySimulator).GetMethod("ProcessHarvest", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!;
        lock (server.Context.World.Sync)
        {
            void Smelt() => work.Invoke(population.Simulator, [bot, record, population.Now, new Random(5)]);
            void Carry(int amount) => record.Items = new() { [1] = new ItemStack { Name = ore, Photo = server.Context.Data.PhotoOf(ore), Amount = amount } };
            record.Quests.Clear();
            Carry(3);
            Smelt();
            Assert.True(population.Progress.Count(record, ore) < 3, "nothing was smelted without a quest: the test proves nothing");
            record.Quests.Add(new QuestProgress { Id = quest.Id });
            Carry(60);
            Smelt();
            Assert.Equal(60, population.Progress.Count(record, ore));
            Carry(90);
            Smelt();
            Assert.InRange(population.Progress.Count(record, ore), 60, 89);
        }
    }

    /// <summary>
    /// Single odd finds take every slot of a light bag: the bot unloads it all the same (sold, stored or thrown away), keeps
    /// his tools, the articles of an open quest and his pet, and goes on gathering. A bag of kept articles only stays full, and
    /// he does not run back to town with it all day.
    /// </summary>
    [ClientInstallFact]
    public async Task A_light_bag_full_of_odd_finds_is_unloaded_and_one_of_kept_articles_does_not_loop()
    {
        await using EmbeddedServer server = await StartPopulationAsync();
        BotPopulation population = server.Population!;
        ShipCatalogData yard = ShipCatalog.Load(server.Context.Settings);
        ShipDefinition freighter = Ship(yard, ShipRebuildRules.Merchant, 1);
        (PopulationBot bot, CharacterRecord record) = Captain(server, "gatherer", freighter.Model, 5_000, "Genoa", ("SKILL_LUMBER", 5), ("SKILL_MINING", 5));
        GameData data = server.Context.Data;
        string[] tools = [server.Context.Data.Rules.Skills.GrantedTools["SKILL_LUMBER"], server.Context.Data.Rules.Skills.GrantedTools["SKILL_MINING"]];
        QuestDefinition quest = QuestBook.For(server.Context.Settings).Quests.First(q => q.Kind == QuestKind.Bring && q.Requires.Count == 0 && ItemCatalog.Weight(q.Item) is > 0 and <= 1 && !RecordProgress.IsGoods(q.Item));
        List<string> odd = ItemCatalog.Names.Where(n => ItemCatalog.Weight(n) <= 1 && !RecordProgress.IsGoods(n) && n != quest.Item && n.StartsWith("IDName0", StringComparison.Ordinal)
            && ItemCatalog.Text(n, "GoodsType") is not ("Medicine" or "Provision") && ItemCatalog.Text(n, "GatherSkill").Length == 0 && ItemCatalog.Text(n, "CraftSkill").Length == 0).ToList();
        void Fill(IEnumerable<string> names)
        {
            record.Items = names.Select((n, i) => (n, i)).ToDictionary(x => x.i + 1, x => new ItemStack { Name = x.n, Photo = data.PhotoOf(x.n), Amount = 1 });
        }
        int Unloads() => bot.History.Count(h => h.Contains("unloaded the bag"));
        lock (server.Context.World.Sync)
        {
            record.Quests.Add(new QuestProgress { Id = quest.Id });
            var worthless = odd.Where(n => data.PriceOf(n) <= 0).Take(7).ToList(); // no shop takes these: stored or thrown away
            Fill(tools.Append(quest.Item).Concat(worthless).Concat(odd.Where(n => data.PriceOf(n) > 0)).Take(ViewId.BagBaseSlots));
            Assert.Equal(0, population.Progress.FreeSlots(record));
            Assert.True(population.Progress.Load(record) < population.Progress.LoadMax(record) * ActivitySimulator.HeavyShare, "the bag is heavy, not only full");
            Errand(server, bot, "Genoa");
        }
        population.Advance(TimeSpan.FromMinutes(30), TimeSpan.FromMinutes(1));
        lock (server.Context.World.Sync)
        {
            foreach (string line in bot.History) Say(line);
            Assert.True(Unloads() >= 1, "a full light bag was not unloaded");
            Assert.True(population.Progress.FreeSlots(record) > ActivitySimulator.CrowdedSlots, "still full");
            Assert.All(tools, tool => Assert.True(population.Progress.Count(record, tool) > 0, "a tool in use went"));
            Assert.True(population.Progress.Count(record, quest.Item) > 0, "a quest article went");

            // eighteen treasure map pieces and tools: nothing he would part with
            Fill(Enumerable.Repeat(TreasureBook.For(server.Context.Settings).Rules.PieceItems[0], ViewId.BagBaseSlots));
            bot.NextUnload = 0;
            bot.Tally.Clear();
            Errand(server, bot, "Genoa");
        }
        int before = Locked(server, Unloads);
        int seen = 0;
        var notes = new HashSet<string>();
        for (int hour = 0; hour < 12; hour++)
        {
            population.Advance(TimeSpan.FromHours(1), TimeSpan.FromMinutes(5));
            lock (server.Context.World.Sync) foreach (string h in bot.History.Where(h => h.Contains("unloaded the bag"))) notes.Add(h);
        }
        seen = notes.Count - before;
        Say($"{seen} unload(s) in twelve hours with a bag of kept articles");
        Assert.True(seen <= 3, $"{seen} unloads in twelve hours");
    }

    [ClientInstallFact]
    public async Task A_sea_fighter_ready_in_a_port_that_cannot_rebuild_the_level_sails_to_one_that_can()
    {
        await using EmbeddedServer server = await StartPopulationAsync();
        BotPopulation population = server.Population!;
        ShipCatalogData yard = ShipCatalog.Load(server.Context.Settings);
        RebuildStep two = yard.FindRebuild(2)!;
        // the Almanac bands (SHIP-15): the starting ports rebuild levels 1-4, Seville 5-8, so a level-2 rebuild waits for a
        // port of the 1-4 / 2-5 rings
        Assert.DoesNotContain("Seville", two.Cities);
        ShipDefinition armed = Ship(yard, ShipRebuildRules.Battle, 1), patrol = Ship(yard, ShipRebuildRules.Battle, 2);
        (PopulationBot bot, CharacterRecord record) = Captain(server, "pirate", armed.Model, 300_000, "Seville",
            ("SKILL_NAVIGATE", patrol.Voyage + 2), ("SKILL_SEABATTLE", patrol.SecondSkill + 2));
        lock (server.Context.World.Sync)
        {
            // a pirate by trade whose plan is the battle ship: the bot was born with another persona, its plan with it
            VocationRules rules = server.Context.Data.Rules.Vocation;
            do
            {
                bot.Seed++;
                BotProfession.Draw(bot, rules);
            }
            while (BotProfession.ShipClass(bot, rules) != ShipClasses.Battle);
            record.Fleet![0].LevelFight = two.AttributeLevel;
            // everything the yard takes is in the bag already (gathered and processed, bought earlier)
            foreach ((string item, int count) in ShipRebuildRules.Materials(yard.Rules, server.Context.Data, two, 2))
                Assert.True(population.Progress.AddItem(record, item, count));
        }
        // the bot's notes keep the last 16 lines: collect them as the hours pass
        var history = new List<string>();
        for (int i = 0; i < 16 && Locked(server, () => bot.ShipsRebuilt) == 0; i++)
        {
            population.Advance(TimeSpan.FromMinutes(15), TimeSpan.FromMinutes(1));
            foreach (string line in Locked(server, () => bot.History.ToList()))
                if (!history.Contains(line)) history.Add(line);
        }
        var after = Locked(server, () => (Model: record.Fleet![record.ActiveShip].Model, bot.ShipsRebuilt));
        foreach (string line in history) Say(line);
        // level 2 rebuilds in the 1-4 and 2-5 rings (Athens ... Genoa), not in Seville
        Assert.Contains(history, line => two.Cities.Any(city => line.Contains("sails for " + city)));
        Assert.Equal(patrol.Model, after.Model);
        Assert.Contains(history, line => line.Contains("rebuilt the") && two.Cities.Any(city => line.Contains("in " + city)));
    }

    [ClientInstallFact]
    public async Task Bots_ship_classes_follow_their_role_and_ship_experience_follows_the_captains_work()
    {
        Assert.Equal(ShipClasses.Merchant, ShipClasses.ForPersona("trader", 1));
        Assert.Equal(ShipClasses.Battle, ShipClasses.ForPersona("pirate", 1));
        Assert.Equal(ShipClasses.Adventure, ShipClasses.ForPersona("adventurer", 1));
        Assert.Equal(ShipRebuildRules.Merchant, ShipClasses.Merchant);
        Assert.Equal(ShipRebuildRules.Battle, ShipClasses.Battle);
        Assert.Equal(ShipRebuildRules.Adventure, ShipClasses.Adventure);
        await using EmbeddedServer server = await StartPopulationAsync();
        BotPopulation population = server.Population!;
        lock (server.Context.World.Sync)
        {
            CharacterRecord record = population.Record(population.Bots[1])!;
            record.Fleet = null;
            population.Progress.SetSkillLevel(record, "SKILL_SEABATTLE", 5);
            population.Progress.GainExperience(record, "SKILL_SEABATTLE", population.Progress.Rules.ExperienceToNext(1) * 3);
            OwnedShip owned = record.Fleet![record.ActiveShip];
            Assert.Equal(server.Context.Settings.World.ShipModel, owned.Model);
            Assert.True(owned.LevelFight > 1, "Sea Battle experience raises Military Equipment");
            // a level of it mends hull and sails; a wreck stays one
            (record.ShipHull, record.ShipSail) = (50, 60);
            population.Progress.GainShipExperience(record, ShipAttribute.Fight, population.Progress.Rules.ExperienceToNext(owned.LevelFight));
            Assert.Equal((-1, -1), (record.ShipHull, record.ShipSail));
            (record.ShipHull, record.ShipSail) = (1, 60);
            population.Progress.GainShipExperience(record, ShipAttribute.Fight, population.Progress.Rules.ExperienceToNext(owned.LevelFight));
            Assert.Equal((1, 60), (record.ShipHull, record.ShipSail));
            Assert.Equal(1, owned.LevelLoad);
            // a beginner ship's attributes stop at the cap of its level
            population.Progress.GainShipExperience(record, ShipAttribute.Move, long.MaxValue / 4);
            Assert.Equal(ShipRebuildRules.AttributeCap(ShipCatalog.Load(server.Context.Settings).Rules, 0), owned.LevelMove);
        }
    }

    private static readonly Lazy<WorldAtlas> LazyAtlas = new(() => WorldAtlas.Load(Path.Combine(TestEnvironment.RepositoryRoot, "data", "game"),
        OpenVCO.Formats.ClientVersion.GeneratedFolderName(OpenVCO.Formats.ClientVersion.Detect(TestEnvironment.ClientPath))));

    [ClientInstallFact]
    public async Task A_playing_trader_bot_buys_the_materials_at_the_shipyard_and_rebuilds_into_a_merchant_ship()
    {
        EmbeddedServer server = _fixture.Server!;
        Persona persona = PersonaCatalog.Trader();
        foreach (string key in persona.Weights.Keys.ToList())
            if (key is not ("Rebuild" or "Defend" or "Rest")) persona.Weights[key] = 0;
        persona = persona.Clone("Rebuilda");
        const string prefix = "ovbotrb";
        server.Settings.Bots.CharacterNames[BotRunner.AccountName(prefix, 1)] = persona.CharacterName;
        var runner = new BotRunner(new BotRunnerOptions
        {
            ListPort = server.ListPort, AccountPrefix = prefix, Seed = 61, ClientPath = TestEnvironment.ClientPath, Atlas = LazyAtlas.Value,
        }, _ => PersonaBrain.Create(persona));
        runner.Log += line => Say($"{GameClock.Now:HH:mm:ss.f} {line}");
        using var stop = GameWait.Timeout(TimeSpan.FromSeconds(180));
        Task running = runner.RunAsync(1, stop.Token);
        ClientSession? Session() { lock (server.Context.World.Sync) return server.Context.World.FindPlayer("Rebuilda"); }
        DateTime deadline = GameClock.UtcNow.AddSeconds(60);
        while (Session() is not { InWorld: true } && GameClock.UtcNow < deadline) await Task.Delay(250);
        ClientSession session = Session() ?? throw new InvalidOperationException("the bot did not log in");
        ShipCatalogData yard = ShipCatalog.Load(server.Context.Settings);
        ShipDefinition freighter = Ship(yard, ShipRebuildRules.Merchant, 1);
        lock (server.Context.World.Sync)
        {
            session.Character.HasEveryAchievement(server.Context);
            session.SetMoney(12_000); // 500 silver + 2 x 2,000 timber + 2 x 2,000 pig iron + mast and helm at the yard
            session.Character.Fleet = [new OwnedShip { Model = server.Context.Settings.World.ShipModel, Port = "Athens" }];
            session.Character.ActiveShip = 0;
            // and a mast he came by: the shipwright fits it onto the new ship before the bot leaves
            Assert.True(session.GiveItem(ShipParts.KeyFor(server.Context.Data, ShipParts.Mast, 1)!, 1));
        }
        bool rebuilt = false;
        deadline = GameClock.UtcNow.AddSeconds(150);
        while (!rebuilt && GameClock.UtcNow < deadline)
        {
            await Task.Delay(500);
            lock (server.Context.World.Sync) rebuilt = session.ActiveShipModel == freighter.Model;
        }
        // the server rebuilds before the bot reads the answer: give it a moment to count the rebuild
        for (int i = 0; rebuilt && i < 40 && (runner.Bots[0].Stats?.ShipsRebuilt ?? 0) == 0; i++) await Task.Delay(250);
        int mast = 0;
        for (int i = 0; rebuilt && i < 60 && mast == 0; i++)
        {
            await Task.Delay(250);
            lock (server.Context.World.Sync) mast = session.ActiveShip.Mast;
        }
        stop.Cancel();
        try { await running; } catch (OperationCanceledException) { }
        Say("stats: " + runner.Bots[0].Stats);
        Assert.True(rebuilt, "the bot did not rebuild its ship");
        Assert.True(runner.Bots[0].Stats!.ShipsRebuilt >= 1);
        Assert.Equal(1, mast);
        // timber and pig iron, two of each (a rebuild asks for no mast or helm since SHIP-11)
        Assert.True(runner.Bots[0].Stats!.ShipMaterialsBought >= 4, "the bot should have bought timber and pig iron");
        lock (server.Context.World.Sync) Assert.True(session.Money <= 12_000 - 500 - 4 * 2000, $"silver left {session.Money}: the yard's timber and metal cost 2,000 each");
    }
}
