using OpenVCO.Bots.Behaviours;
using OpenVCO.Bots.Personas;
using OpenVCO.Client;
using OpenVCO.Protocol;
using VoyageCentury.Core.Configuration;
using VoyageCentury.Core.Data;
using VoyageCentury.Core.Economy;
using VoyageCentury.Core.Hosting;
using VoyageCentury.Core.Persistence;
using VoyageCentury.Core.Population;
using VoyageCentury.Core.Protocol;
using VoyageCentury.Core.Sessions;
using Xunit;
using Xunit.Abstractions;
using ViewId = OpenVCO.Protocol.ViewId;

namespace OpenVCO.Integration.Tests;

/// <summary>The optional shelves of profession outfits (WorldSettings.OutfitVendors, docs/outfit-vendors.md): off by default and then
/// without any trace; on, dear, spread over the cities, and bought by the captains of the population too.</summary>
[Collection("server")]
public sealed class OutfitVendorTests(ITestOutputHelper output)
{
    private static EmulatorSettings Settings(bool on)
    {
        string root = TestEnvironment.RepositoryRoot;
        EmulatorSettings settings = EmulatorSettings.Load(root, Path.Combine(root, "config", "emulator.json"));
        settings.ClientPath = TestEnvironment.ClientPath!;
        Assert.False(settings.World.OutfitVendors, "the setting must be off unless somebody chooses it");
        settings.World.OutfitVendors = on;
        return settings;
    }

    private static async Task<EmbeddedServer> StartAsync(bool on, bool playing = false)
    {
        string work = TestFolders.New("outfits");
        Directory.CreateDirectory(work);
        EmulatorSettings settings = Settings(on);
        settings.ListPort = settings.GamePort = 0;
        settings.Bots.Enabled = false;
        settings.PlayerBots.Count = 0;
        settings.SeaCombat.Encounters = false;
        settings.AccountsFile = Path.Combine(work, "accounts.json");
        settings.GuildsFile = Path.Combine(work, "guilds.json");
        settings.LegacyCharactersFile = Path.Combine(work, "none.json");
        settings.Logging.File = Path.Combine(work, "emulator.log");
        settings.Population.Enabled = true;
        settings.Population.Size = 3;
        settings.Population.FullBots = playing;
        settings.Population.MaxFullBots = 4;
        settings.Population.InitialAgeDaysMax = 0;
        settings.Population.TickMilliseconds = playing ? 500 : 600_000;
        settings.Population.MinBotsAroundPlayer = 0;
        settings.Population.Seed = 5151;
        settings.Population.Guilds = false;
        return await EmbeddedServer.StartAsync(settings, default, new EmbeddedServerOptions { ConfigureLogging = false });
    }

    private static IEnumerable<(int Npc, int View, string Item)> Shelves(GameData data)
        => data.Npcs.Values.Where(n => n.Shop != null).SelectMany(n => n.Shop!.SelectMany(page => page.Value.Select(item => (n.Id, page.Key, item))));

    [Client070InstallFact]
    public void Off_leaves_no_trace_and_on_adds_the_outfits_alone()
    {
        GameData off = GameData.Load(Settings(false)), on = GameData.Load(Settings(true));
        HashSet<string> outfits = OutfitVendors.Read(Settings(false)).Lines.SelectMany(l => l.Items).ToHashSet();
        Assert.Null(off.Outfits);
        Assert.DoesNotContain(Shelves(off), s => outfits.Contains(s.Item));
        Assert.All(outfits, item => Assert.Equal(off.PriceOf(item), off.ShopPriceOf(item)));

        Assert.True(outfits.SetEquals(on.Outfits!.Items), "an outfit of the table is unknown: " + string.Join(", ", outfits.Except(on.Outfits.Items)));
        Assert.Equal(Shelves(off), Shelves(on).Where(s => !outfits.Contains(s.Item)));
        Assert.Equal(off.Items.Goods.Count, on.Items.Goods.Count);
        foreach ((string item, GoodsDefinition goods) in off.Items.Goods)
        {
            Assert.Equal(goods.Price, on.PriceOf(item));
            Assert.Equal(off.SellBackOf(item), on.SellBackOf(item));
            if (!outfits.Contains(item)) Assert.Equal(goods.ShopPrice, on.Items.Goods[item].ShopPrice);
        }
    }

    [Client070InstallFact]
    public void Every_ordinary_outfit_is_sold_by_the_right_merchants_at_a_price_nobody_profits_from()
    {
        EmulatorSettings settings = Settings(true);
        GameData data = GameData.Load(settings);
        OutfitVendorTable table = OutfitVendors.Read(settings);
        // every piece of the five lines that has values in 0.70; the Carol Robe belongs to no profession
        string[] worn = data.Items.Goods.Keys.Where(k => k.StartsWith("ZZB001", StringComparison.Ordinal) && ItemCatalog.Number(k, "AddDF") > 0
                                                         && !data.NameOf(k).Contains("Carol Robe")).Order().ToArray();
        Assert.Equal(worn, data.Outfits!.Items.Order());
        Assert.Equal([1, 2, 3, 4, 5], table.Lines.Select(l => l.Route).Order());
        Assert.Equal(table.Lines.Count * 3, table.Lines.SelectMany(l => l.Vendors).Select(v => v.Npc).Distinct().Count());
        foreach (OutfitLine line in table.Lines)
        {
            Assert.Contains(line.Profession, data.Research070.Profession(line.Route)!.Name);
            foreach (OutfitVendor vendor in line.Vendors)
            {
                NpcDefinition npc = data.Npcs[vendor.Npc];
                Assert.Contains(npc.Name, vendor.Place);
                Assert.True(npc.Event.Length == 0, vendor.Place);
                List<string> own = npc.Shop![ViewId.ShopEquip].Where(data.Outfits.Sells).ToList();
                Assert.All(own, item => Assert.Equal(line.Route, data.Outfits.RouteOf(item)));
                Assert.Equal(own.Count, own.Distinct().Count());
                foreach (bool female in new[] { false, true })
                    Assert.Contains(own, item => ItemSex.Of(data.NameOf(item)) == (female ? ItemSex.Female : ItemSex.Male));
            }
            foreach (string item in line.Items)
            {
                Assert.True(line.Vendors.Count(v => data.Npcs[v.Npc].Shop![ViewId.ShopEquip].Contains(item)) >= 2, item + " is sold in fewer than two cities");
                int price = data.ShopPriceOf(item);
                Assert.True(price >= 3 * data.PriceOf(item), $"{item}: {price} is too cheap");
                Assert.True(data.SellBackOf(item, fullPrice: true) * 2 <= price);
                Assert.Equal(price, table.Lines.SelectMany(l => l.Items)
                    .Where(o => ItemCatalog.Number(o, "Kind") == ItemCatalog.Number(item, "Kind") && OutfitVendorTable.LevelOf(o) == OutfitVendorTable.LevelOf(item))
                    .Select(data.ShopPriceOf).Distinct().Single());
            }
        }
    }

    [Fact]
    public void The_launchers_switch_is_read_and_anything_else_is_off()
    {
        string path = Path.Combine(Directory.CreateDirectory(TestFolders.New("outfit-switch")).FullName, "openvco.json");
        Assert.False(EmulatorSettings.FileSwitch(path, "OutfitVendors"));
        foreach ((string text, bool on) in new[] { ("{}", false), ("{\"OutfitVendors\": false}", false), ("{\"OutfitVendors\": \"true\"}", false),
                     ("{\"Password\": \"x\", \"OutfitVendors\": true}", true), ("{\"OutfitVendors\": tr", false), ("[]", false) })
        {
            File.WriteAllText(path, text);
            Assert.Equal(on, EmulatorSettings.FileSwitch(path, "OutfitVendors"));
        }
    }

    [Client070InstallFact]
    public async Task A_player_buys_one_and_loses_by_selling_it()
    {
        await using EmbeddedServer server = await StartAsync(on: true);
        using var client = new GameClient(new GameClientOptions { Host = "127.0.0.1", ListPort = server.ListPort, Account = "outfitbuyer", Password = "secret", DrawsItemModels = true });
        await client.JoinAsync("Outfitbuyer");
        ClientSession? session = null;
        Assert.True(await client.PumpUntilAsync(() =>
        {
            lock (server.Context.World.Sync) session = server.Context.World.FindPlayer("Outfitbuyer");
            return session != null && client.World.Self.MoveCount > 0 && client.World.View(ViewId.BagItems) != null;
        }, TimeSpan.FromSeconds(15)), "not in the world");
        GameData data = server.Context.Data;
        const string coat = "ZZB001017"; // Steel Tooth Ship Captain's Uniform, sold in Tortue
        int slot;
        lock (server.Context.World.Sync)
        {
            session!.Items.Clear();
            session.SetMoney(200_000);
            Dictionary<int, List<string>> shop = data.Npcs[20559].Shop!;
            slot = shop[ViewId.ShopEquip].IndexOf(coat) + 1;
            session.OpenShop(shop);
        }
        client.Command(TextCommands.Buy(ViewId.ShopEquip, slot, 1) + " " + coat);
        Assert.True(await client.PumpUntilAsync(() => { lock (server.Context.World.Sync) return session.Money < 200_000; }, TimeSpan.FromSeconds(10)), "not bought");
        lock (server.Context.World.Sync)
        {
            Assert.Equal(200_000 - 154_200, session.Money);
            ItemStack own = session.Character.Items!.Values.Concat(session.Character.Bags!.Values.SelectMany(b => b.Values)).Single(i => i.Name == coat);
            Assert.Equal(data.SellBackOf(coat, fullPrice: true), session.SalePrice(own));
            Assert.InRange(session.SalePrice(own), 1, 154_200 / 3);
        }
    }

    [Client070InstallFact]
    public async Task Captains_buy_the_outfit_of_their_own_profession_with_silver_to_spare()
    {
        await using EmbeddedServer server = await StartAsync(on: true);
        GameData data = server.Context.Data;
        MarketPricing pricing = MarketPricing.Of(server.Context);
        // nobody pays more on the market than the merchant takes, so nothing is won by carrying outfits there
        Assert.All(data.Outfits!.Items, item => Assert.False(pricing.BotMayPay(item, data.ShopPriceOf(item), 1e9)));
        Assert.All(data.Outfits.Items, item => Assert.Equal(0, pricing.NpcSell(item)));

        int keen = Keen, never = Never;
        for (int route = 1; route <= 5; route++)
        {
            Assert.Equal(route, data.Outfits.RouteOf(Dress(server, route, 60_000_000, 60, keen)!));
            Assert.Equal(0, data.Outfits.RouteOf(Dress(server, route, 60_000_000, 60, never) ?? ""));
        }
        Assert.Equal(0, data.Outfits.RouteOf(Dress(server, 3, 300_000, 25, keen) ?? "")); // the coat costs 154,200: nobody buys it with less than twice that
        Assert.Equal(0, data.Outfits.RouteOf(Dress(server, 3, 60_000_000, 10, keen) ?? "")); // may not wear it yet

        double[] shares = Enumerable.Range(1, 4000).Select(seed => ActivitySimulator.OutfitShare(new PopulationBot { Seed = seed * 7919 })).ToArray();
        Assert.InRange(shares.Count(s => s == 0) / 40.0, ActivitySimulator.NoOutfitPercent - 4, ActivitySimulator.NoOutfitPercent + 4);
        Assert.InRange(shares.Where(s => s > 0).Min(), 0.2, 0.25);
        Assert.InRange(shares.Max(), 0.45, 0.5);
    }

    [Client070InstallFact]
    public async Task Without_the_setting_no_captain_buys_one_and_an_owned_one_stays()
    {
        await using EmbeddedServer server = await StartAsync(on: false);
        HashSet<string> outfits = OutfitVendors.Read(server.Context.Settings).Lines.SelectMany(l => l.Items).ToHashSet();
        Assert.Empty(server.Population!.World.Outfits);
        for (int seed = 1; seed <= 12; seed++)
            Assert.DoesNotContain(Dress(server, seed % 5 + 1, 60_000_000, 60, seed) ?? "", outfits);
        // bought while it was on, worn after it was switched off: the best clothes there are for that skill
        string kept = "ZZB001203";
        Assert.Equal(kept, Dress(server, 2, 0, 65, 1, wears: kept));
    }

    [Client070InstallFact]
    public async Task A_captain_dressed_by_an_errand_shows_his_outfit_when_he_plays()
    {
        await using EmbeddedServer server = await StartAsync(on: true, playing: true);
        PopulationBot bot = await OnlyAsync(server);
        string coat = Dress(server, 2, 60_000_000, 60, Keen)!;
        Assert.Equal(2, server.Context.Data.Outfits!.RouteOf(coat));
        lock (server.Context.World.Sync) server.Population!.Record(bot)!.Money = 5_000; // nothing more to buy
        ClientSession session = await PlayAsync(server, bot, 1018001, 4, -20);
        lock (server.Context.World.Sync)
        {
            Assert.Equal(coat, Clothes(session.Character));
            Assert.Equal(ItemCatalog.Number(coat, CharacterSex.IsFemale(session.Character) ? "WearModelF" : "WearModel"), session.Properties.Int("BodyType"));
        }
    }

    [Client070InstallFact]
    public async Task A_playing_bot_goes_to_the_merchant_buys_its_outfit_and_puts_it_on()
    {
        await using EmbeddedServer server = await StartAsync(on: true, playing: true);
        PopulationBot bot = await OnlyAsync(server);
        Prepare(server, bot, 1, 60_000_000, 60, Keen);
        NpcDefinition merchant = server.Context.Data.Npcs[20047]; // London's Items Store sells the Royal Military Officer's outfit
        ClientSession session = await PlayAsync(server, bot, merchant.Scene, merchant.X + 12, merchant.Z + 6);
        Assert.NotNull(server.Population!.NextOutfit(bot.Name));
        await UntilAsync(() => server.Population.Host!.Handle(bot.Name)?.Context != null, 30, "the bot has no view of the world");
        UtilityBrain brain = ((PersonaBrain)server.Population.Host!.Handle(bot.Name)!.Brain).Brain;
        // its other work would come first; here only the errand is looked at. A new list, as the bot's own thread may be walking through the
        // old one: changed under its feet, it stops the bot
        typeof(UtilityBrain).GetField("_behaviours", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)!
            .SetValue(brain, brain.Behaviours.Where(b => b.Behaviour is OutfitBehaviour).ToList());
        brain.Find<OutfitBehaviour>()!.LookEvery = 2;
        int before;
        lock (server.Context.World.Sync) before = session.Money;
        bool dressed = await WaitAsync(() => { lock (server.Context.World.Sync) return server.Context.Data.Outfits!.RouteOf(Clothes(session.Character) ?? "") == 1; }, 120);
        output.WriteLine(string.Join(" > ", brain.History) + " | failures " + string.Join(", ", brain.Failures.Select(f => $"{f.Key} {f.Value}")));
        lock (server.Context.World.Sync) output.WriteLine($"wish {server.Population.NextOutfit(bot.Name)?.Item ?? "none"}, silver {session.Money:N0}, health {session.Hp}, scene {session.Scene}, wears {Clothes(session.Character)}, in the world {session.InWorld}, playing {server.Population.Host!.Handle(bot.Name)?.Context != null}");
        Assert.True(dressed, "it did not dress");
        lock (server.Context.World.Sync)
        {
            string coat = Clothes(session.Character)!;
            output.WriteLine($"{bot.Name} wears {server.Context.Data.NameOf(coat)}, {before - session.Money:N0} silver spent");
            Assert.True(before - session.Money >= server.Context.Data.ShopPriceOf(coat) * 9 / 10);
            Assert.Equal(ItemCatalog.Number(coat, CharacterSex.IsFemale(session.Character) ? "WearModelF" : "WearModel"), session.Properties.Int("BodyType"));
        }
    }

    [Client070InstallFact]
    public async Task A_playing_bot_wishes_for_none_without_the_setting_without_silver_or_in_the_never_group()
    {
        await using (EmbeddedServer off = await StartAsync(on: false))
        {
            Prepare(off, off.Population!.Bots[0], 1, 60_000_000, 60, Keen);
            Assert.Null(off.Population.NextOutfit(off.Population.Bots[0].Name));
        }
        await using EmbeddedServer server = await StartAsync(on: true);
        PopulationBot bot = server.Population!.Bots[0];
        Prepare(server, bot, 1, 60_000_000, 60, Never);
        Assert.Null(server.Population.NextOutfit(bot.Name));
        Prepare(server, bot, 1, 200_000, 60, Keen);
        Assert.Null(server.Population.NextOutfit(bot.Name));
        Prepare(server, bot, 1, 200_000, 60, Keen);
        lock (server.Context.World.Sync) server.Population.Record(bot)!.Bank = 60_000_000; // in the bank, not in the pocket
        Assert.Null(server.Population.NextOutfit(bot.Name));
        Prepare(server, bot, 1, 60_000_000, 60, Keen);
        OutfitWish wish = server.Population.NextOutfit(bot.Name)!;
        Assert.Equal(1, server.Context.Data.Outfits!.RouteOf(wish.Item));
        Assert.Contains(20047, wish.Vendors);
    }

    private static readonly int Keen = Enumerable.Range(1, 500).First(seed => ActivitySimulator.OutfitShare(new PopulationBot { Seed = seed }) > 0.3);
    private static readonly int Never = Enumerable.Range(1, 500).First(seed => ActivitySimulator.OutfitShare(new PopulationBot { Seed = seed }) == 0);

    private static string? Clothes(CharacterRecord record)
        => record.Bags![ViewId.Equipped].Values.FirstOrDefault(i => ItemCatalog.Number(i.Name, "Kind") == 3)?.Name;

    private static async Task<bool> WaitAsync(Func<bool> condition, int seconds)
    {
        for (DateTime end = DateTime.UtcNow.AddSeconds(seconds); DateTime.UtcNow < end; await Task.Delay(100))
            if (condition()) return true;
        return condition();
    }

    private static async Task UntilAsync(Func<bool> condition, int seconds, string otherwise) => Assert.True(await WaitAsync(condition, seconds), otherwise);

    /// <summary>The population's first captain, with the others at home and the host of the playing bots ready.</summary>
    private static async Task<PopulationBot> OnlyAsync(EmbeddedServer server)
    {
        BotPopulation population = server.Population!;
        await UntilAsync(() => population.Host != null, 60, "full-bot host not ready");
        lock (server.Context.World.Sync)
            foreach (PopulationBot other in population.Bots.Skip(1)) { other.Online = false; other.SessionEnd = 0; other.NextPresenceCheck = population.Now + 86400; }
        return population.Bots[0];
    }

    private static async Task<ClientSession> PlayAsync(EmbeddedServer server, PopulationBot bot, int scene, float x, float z)
    {
        BotPopulation population = server.Population!;
        lock (server.Context.World.Sync)
        {
            long now = population.Now;
            bot.Online = true;
            bot.Clock = now;
            bot.SessionEnd = bot.NextPresenceCheck = now + 7200;
            bot.Activity = new PopulationActivity { Kind = ActivitySimulator.Idle, Scene = scene, X = x, Z = z, ToX = x, ToZ = z, Start = now, End = now + 3600 };
        }
        Assert.True(population.RequestPromotion(bot.Name, ""), "not promoted");
        ClientSession? session = null;
        await UntilAsync(() => { lock (server.Context.World.Sync) return (session = server.Context.World.FindPlayer(bot.Name)) is { InWorld: true }; }, 60, "the bot did not come into the world");
        return session!;
    }

    private static void Prepare(EmbeddedServer server, PopulationBot bot, int route, int money, int skill, int seed)
    {
        BotPopulation population = server.Population!;
        lock (server.Context.World.Sync)
        {
            CharacterRecord record = population.Record(bot)!;
            bot.Persona = "grinder";
            bot.Seed = seed;
            bot.Profession = route;
            record.WorkRoute = route;
            record.Money = money;
            record.Bank = 0;
            record.Items?.Clear();
            record.Bags?[ViewId.Equipped].Clear();
            foreach (string key in new[] { "SKILL_NAVIGATE", "SKILL_HAND", "SKILL_SPEECHCRAFT", "SKILL_SEABATTLE" }) population.Progress.SetSkillLevel(record, key, skill);
        }
    }

    /// <summary>One errand in Genoa of a captain with this profession, silver and skill; what clothes it wears afterwards.</summary>
    private string? Dress(EmbeddedServer server, int route, int money, int skill, int seed, string? wears = null)
    {
        BotPopulation population = server.Population!;
        PopulationBot bot = population.Bots[0];
        CharacterRecord record;
        Prepare(server, bot, route, money, skill, seed);
        lock (server.Context.World.Sync)
        {
            record = population.Record(bot)!;
            if (wears != null) population.Progress.Wear(record, wears);
            TradePort at = population.World.PortNamed("Genoa")!;
            long now = population.Now;
            bot.Online = true;
            bot.SessionEnd = bot.NextPresenceCheck = now + 6 * 3600;
            bot.Clock = now;
            bot.Hp = 1;
            bot.Activity = new PopulationActivity { Kind = ActivitySimulator.Errand, Scene = at.Scene, X = at.X, Z = at.Z, ToX = at.X, ToZ = at.Z, Start = now, End = now + 60 };
        }
        population.Advance(TimeSpan.FromMinutes(3), TimeSpan.FromMinutes(1));
        lock (server.Context.World.Sync)
        {
            string? clothes = Clothes(record);
            output.WriteLine($"route {route}, skill {skill}, seed {seed}: {(clothes == null ? "nothing" : server.Context.Data.NameOf(clothes))}, {record.Money:N0} left of {money:N0}");
            return clothes;
        }
    }
}
