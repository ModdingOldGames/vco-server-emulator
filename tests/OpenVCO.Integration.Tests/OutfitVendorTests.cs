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
    public void Off_leaves_no_trace_and_on_adds_the_outfits_and_weapons_alone()
    {
        GameData off = GameData.Load(Settings(false)), on = GameData.Load(Settings(true));
        HashSet<string> outfits = OutfitVendors.Read(Settings(false)).Lines.SelectMany(l => l.Items).ToHashSet();
        WeaponVendorTable smiths = WeaponVendorTable.Read(Settings(false));
        HashSet<string> weapons = smiths.Lines.SelectMany(l => l.Items).ToHashSet();
        var more = smiths.More.SelectMany(l => l.Vendors.SelectMany(v => l.Items.Select(item => (v.Npc, Item: item)))).ToHashSet();
        Assert.Null(off.Outfits);
        Assert.True(weapons.SetEquals(on.Outfits!.Weapons), "a weapon of the table is unknown");
        Assert.True(weapons.SetEquals(off.OffTheShelves));
        Assert.Empty(on.OffTheShelves);
        Assert.DoesNotContain(Shelves(off), s => weapons.Contains(s.Item) || more.Contains((s.Npc, s.Item)));
        outfits.UnionWith(weapons);
        Assert.DoesNotContain(Shelves(off), s => outfits.Contains(s.Item));
        Assert.All(outfits, item => Assert.Equal(off.PriceOf(item), off.ShopPriceOf(item)));

        Assert.True(outfits.SetEquals(on.Outfits.Items.Concat(on.Outfits.Weapons)), "an outfit of the table is unknown: " + string.Join(", ", outfits.Except(on.Outfits.Items)));
        Assert.Equal(Shelves(off), Shelves(on).Where(s => !outfits.Contains(s.Item) && !more.Contains((s.Npc, s.Item))));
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
        Assert.Equal(15, table.Lines.SelectMany(l => l.Vendors).Select(v => v.Npc).Distinct().Count());
        // Athens dresses everybody at level 25 and 35 (owner, 2026-12-27)
        Assert.Equal([1, 2, 3, 4, 5], data.Outfits!.At(Athens).Select(x => x.Line.Route).Order());
        Assert.All(data.Outfits.At(Athens), x => Assert.Equal(x.Line.Route == 4 ? 55 : 35, x.Vendor.MaxLevel));
        foreach (OutfitLine line in table.Lines)
        {
            Assert.Contains(line.Profession, data.Research070.Profession(line.Route)!.Name);
            foreach (OutfitVendor vendor in line.Vendors)
            {
                NpcDefinition npc = data.Npcs[vendor.Npc];
                Assert.Contains(vendor.Place, CitiesOf(data, npc).Select(city => city + " " + npc.Name));
                Assert.True(npc.Event.Length == 0, vendor.Place);
                List<string> all = npc.Shop![ViewId.ShopEquip].Where(data.Outfits.Items.Contains).ToList();
                Assert.All(all, item => Assert.Contains(data.Outfits.At(npc.Id), x => x.Line.Route == data.Outfits.RouteOf(item)));
                List<string> own = all.Where(item => data.Outfits.RouteOf(item) == line.Route).ToList();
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

    /// <summary>The owner's rule of 2026-12-27: a shop weapon is dear and never better than what is made, found or earned at its level.</summary>
    [Client070InstallFact]
    public void The_smiths_additional_weapons_are_dear_and_never_better_than_ours()
    {
        EmulatorSettings settings = Settings(true);
        GameData data = GameData.Load(settings);
        WeaponVendorTable table = WeaponVendorTable.Read(settings);
        string[] weapons = data.Outfits!.Weapons.ToArray();
        Assert.Equal(17, weapons.Length);
        string[] others = ItemCatalog.Names.Where(n => ItemCatalog.Number(n, "Kind") is >= 5 and <= 8 && ItemCatalog.Number(n, "AddAT") > 1 && !weapons.Contains(n)).ToArray();
        var looks = others.Select(n => ItemCatalog.Number(n, "WearModel")).ToHashSet();
        var names = others.Select(data.NameOf).ToHashSet(StringComparer.OrdinalIgnoreCase);
        foreach (string item in weapons)
        {
            int kind = ItemCatalog.Number(item, "Kind"), level = OutfitVendorTable.LevelOf(item), attack = ItemCatalog.Number(item, "AddAT");
            // the grade: what needs this skill level or up to nine more (crafted steps between two grades)
            int[] grade = others.Where(n => ItemCatalog.Number(n, "Kind") == kind && OutfitVendorTable.LevelOf(n) is var l && l >= level && l < level + 10).Select(n => ItemCatalog.Number(n, "AddAT")).Order().ToArray();
            string plain = others.Where(n => ItemCatalog.Number(n, "Kind") == kind && OutfitVendorTable.LevelOf(n) == level && n.StartsWith("IDName", StringComparison.Ordinal)
                                             && data.Npcs.Values.Any(npc => npc.Shop != null && npc.Shop.Values.Any(shelf => shelf.Contains(n)))).MinBy(n => ItemCatalog.Number(n, "AddAT"))!;
            double median = (grade[(grade.Length - 1) / 2] + grade[grade.Length / 2]) / 2.0;
            output.WriteLine($"{data.NameOf(item)}: level {level}, attack {attack}, {data.NameOf(plain)} {ItemCatalog.Number(plain, "AddAT")}, median {median}, best {grade[^1]}, {data.ShopPriceOf(item):N0} silver");
            // more than the plain one, or nobody would pay the price; at level 51 and 61 crafted and plain ones are equal, so there the median
            // is no limit but 3.5 % over the plain one is (about 2 % more damage a minute; docs/outfit-vendors.md)
            int plainAttack = ItemCatalog.Number(plain, "AddAT");
            Assert.True(attack > plainAttack && attack <= Math.Max(median, plainAttack * 1.035) || level == 11 && attack == plainAttack + 1, $"{item}: attack {attack}");
            if (level > 11 && others.Where(n => n.StartsWith("ZZB005", StringComparison.Ordinal) && ItemCatalog.Number(n, "Kind") == kind && OutfitVendorTable.LevelOf(n) == level)
                    .Select(n => ItemCatalog.Number(n, "AddAT")).ToArray() is { Length: > 0 } quests)
                Assert.True(attack <= 0.8 * quests.Min(), $"{item}: attack {attack} is too near the quest weapon's {quests.Min()}");
            Assert.All(new[] { "AddHitRatio", "AddMaxHP", "AddDF", "Skill" }, property => Assert.Equal(0, ItemCatalog.Number(item, property)));
            Assert.All(new[] { "DFGMax", "Weight", "Level" }, property => Assert.Equal(ItemCatalog.Number(plain, property), ItemCatalog.Number(item, property)));
            Assert.Equal(data.PriceOf(plain), data.PriceOf(item));
            Assert.True(data.ShopPriceOf(item) >= 1.5 * data.PriceOf(item) && data.ShopPriceOf(item) >= 3 * data.SellBackOf(item), $"{item} is too cheap");
            Assert.Equal(table.PriceOf(item), data.ShopPriceOf(item));
            Assert.DoesNotContain(ItemCatalog.Number(item, "WearModel"), looks);
            Assert.DoesNotContain(data.NameOf(item), names);
            Assert.DoesNotContain("(", data.NameOf(item));
            Assert.NotEmpty(data.Outfits.MerchantsOf(item));
        }
        Assert.Equal(17, weapons.Select(data.NameOf).Distinct().Count());
        // one kind per city at level 51 and 61; the beginner's three cities have every kind of 11 and 21
        var dear = table.Lines.SelectMany(l => l.Vendors).Where(v => v.MinLevel == 51).Select(v => v.Npc).ToList();
        Assert.Equal((30, 30), (dear.Count, dear.Distinct().Count()));
        foreach (WeaponLine line in table.Lines.Concat(table.More))
            foreach (OutfitVendor vendor in line.Vendors)
            {
                NpcDefinition npc = data.Npcs[vendor.Npc];
                Assert.Contains(vendor.Place, CitiesOf(data, npc).Select(city => city + " " + npc.Name));
                List<string> shelf = npc.Shop![ViewId.ShopEquip];
                Assert.Equal(shelf.Count, shelf.Distinct().Count());
                Assert.All(line.Items.Where(vendor.HasLevelOf), item => Assert.Contains(item, shelf));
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

    private const int Athens = 106;

    /// <summary>What a merchant's city is called: its mark on the ocean map (Beijing and the New World have none, Tortue's says
    /// "Tortue City") or the name of his scene ("Alexander City" for Alexandria), without City, Port or Dock.</summary>
    private static string[] CitiesOf(GameData data, NpcDefinition npc)
        => new[] { data.CityKeyOf(npc.Scene), data.SceneNameKeyOf(npc.Scene) }.Where(key => key.Length > 0).Select(data.NameOf)
            .Select(name => name.Split(" City")[0].Split(" Port")[0].Split(" Dock")[0]).Where(name => name.Length > 0).Distinct().ToArray();

    /// <summary>What a player sees: he walks to each merchant of the table, opens the shop and reads the shelf his client was sent.</summary>
    [Client070InstallFact]
    public async Task Every_merchant_of_the_table_shows_all_his_outfits_and_says_where_the_others_are()
    {
        await using EmbeddedServer server = await StartAsync(on: true);
        GameData data = server.Context.Data;
        OutfitVendorTable table = OutfitVendors.Read(server.Context.Settings);
        using var client = new GameClient(new GameClientOptions { Host = "127.0.0.1", ListPort = server.ListPort, Account = "outfitwalker", Password = "secret", DrawsItemModels = true });
        var heard = new List<string>();
        client.SystemMessageReceived += message => { lock (heard) heard.Add(message.Text); };
        await client.JoinAsync("Outfitwalker");
        ClientSession? session = null;
        Assert.True(await client.PumpUntilAsync(() =>
        {
            lock (server.Context.World.Sync) session = server.Context.World.FindPlayer("Outfitwalker");
            return session != null && client.World.Self.MoveCount > 0 && client.World.View(ViewId.BagItems) != null;
        }, TimeSpan.FromSeconds(15)), "not in the world");

        int rows = 0, seen = 0;
        foreach (IGrouping<int, (OutfitLine Line, OutfitVendor Vendor)> merchant in table.Lines.SelectMany(l => l.Vendors.Select(v => (l, v))).GroupBy(x => x.v.Npc))
        {
            NpcDefinition npc = data.Npcs[merchant.Key];
            int own = merchant.First().Line.Route % 5 + 1; // a profession he does not dress, or not fully
            foreach (int route in new[] { own, 0 })
            {
                lock (heard) heard.Clear();
                lock (server.Context.World.Sync)
                {
                    session!.Character.WorkRoute = route;
                    session.CloseShop();
                    session.EnterScene(npc.Scene, new System.Numerics.Vector3(npc.X + 1, npc.Y, npc.Z));
                }
                Assert.True(await client.PumpUntilAsync(() => client.World.Entities.ContainsKey(npc.Id), TimeSpan.FromSeconds(15)), merchant.First().Vendor.Place + ": nobody there");
                await AnswerAsync(client, npc.Id, -1);
                await AnswerAsync(client, npc.Id, (int)DialogueAction.Trade);
                await client.PumpUntilAsync(() => { lock (heard) return heard.Any(t => t.Contains("My outfits are for")); }, TimeSpan.FromSeconds(10));
                await client.PumpForAsync(TimeSpan.FromMilliseconds(200));

                var shelf = client.World.View(ViewId.ShopEquip)!.Items.Values.ToDictionary(i => (string)i["Name"]!, i => Convert.ToInt32(i["Cost"]));
                foreach ((OutfitLine line, OutfitVendor vendor) in merchant)
                {
                    rows++;
                    int[] levels = line.Items.Select(OutfitVendorTable.LevelOf).Where(l => l >= vendor.MinLevel && l <= vendor.MaxLevel).Distinct().ToArray();
                    foreach (string item in line.Items.Where(i => levels.Contains(OutfitVendorTable.LevelOf(i))))
                    {
                        Assert.True(shelf.TryGetValue(item, out int cost), $"{vendor.Place} does not show {data.NameOf(item)}");
                        Assert.Equal(data.ShopPriceOf(item), cost);
                        seen++;
                    }
                    foreach (int level in levels)
                        foreach (int sex in new[] { ItemSex.Female, ItemSex.Male })
                            Assert.Contains(shelf.Keys, i => line.Items.Contains(i) && OutfitVendorTable.LevelOf(i) == level && ItemSex.Of(data.NameOf(i)) == sex);
                }
                string[] said;
                lock (heard) said = heard.Where(t => t.Contains("outfits", StringComparison.OrdinalIgnoreCase)).ToArray();
                output.WriteLine($"{merchant.First().Vendor.Place}, captain {route}: {string.Join(" / ", said)}");
                string first = Assert.Single(said, t => t.Contains("My outfits are for"));
                Assert.All(merchant, x => Assert.Contains($"{x.Line.Profession} (level {x.Vendor.MinLevel}-{x.Vendor.MaxLevel})", first));
                string second = Assert.Single(said, t => t != first);
                foreach (OutfitLine line in table.Lines.Where(l => route == 0 || l.Route == route))
                {
                    Assert.Contains(line.Profession, second);
                    Assert.All(line.Vendors.Where(v => route == 0 || v.Npc != npc.Id), v => Assert.Contains(CitiesOf(data, data.Npcs[v.Npc]), city => second.Contains(city + " (" + data.Npcs[v.Npc].Name, StringComparison.Ordinal)));
                }
            }
        }
        output.WriteLine($"{rows / 2} rows of the table, {seen / 2} articles seen on the shelves");
        Assert.Equal(table.Lines.Sum(l => l.Vendors.Count), rows / 2);
    }

    /// <summary>The same walk to every smith: his additional weapons are on the page of the usual ones, behind them, at the dear price.</summary>
    [Client070InstallFact]
    public async Task Every_smith_of_the_table_shows_his_additional_weapons()
    {
        await using EmbeddedServer server = await StartAsync(on: true);
        GameData data = server.Context.Data;
        WeaponVendorTable table = WeaponVendorTable.Read(server.Context.Settings);
        using var client = new GameClient(new GameClientOptions { Host = "127.0.0.1", ListPort = server.ListPort, Account = "smithwalker", Password = "secret", DrawsItemModels = true });
        await client.JoinAsync("Smithwalker");
        ClientSession? session = null;
        Assert.True(await client.PumpUntilAsync(() =>
        {
            lock (server.Context.World.Sync) session = server.Context.World.FindPlayer("Smithwalker");
            return session != null && client.World.Self.MoveCount > 0 && client.World.View(ViewId.BagItems) != null;
        }, TimeSpan.FromSeconds(15)), "not in the world");
        int smiths = 0, seen = 0;
        foreach (var smith in table.Lines.Concat(table.More).SelectMany(l => l.Vendors.Select(v => (Line: l, Vendor: v))).GroupBy(x => x.Vendor.Npc))
        {
            NpcDefinition npc = data.Npcs[smith.Key];
            string[] own = smith.SelectMany(x => x.Line.Items.Where(x.Vendor.HasLevelOf)).ToArray();
            Assert.NotEmpty(own);
            lock (server.Context.World.Sync)
            {
                session!.CloseShop();
                session.EnterScene(npc.Scene, new System.Numerics.Vector3(npc.X + 1, npc.Y, npc.Z));
            }
            string place = smith.First().Vendor.Place;
            Assert.True(await client.PumpUntilAsync(() => client.World.Entities.ContainsKey(npc.Id), TimeSpan.FromSeconds(15)), place + ": nobody there");
            await AnswerAsync(client, npc.Id, -1);
            await AnswerAsync(client, npc.Id, (int)DialogueAction.Trade);
            Dictionary<string, (int Slot, int Cost)> Shelf() => client.World.View(ViewId.ShopEquip) is { } view
                ? view.Items.ToDictionary(i => (string)i.Value["Name"]!, i => (i.Key, Convert.ToInt32(i.Value["Cost"]))) : [];
            Assert.True(await client.PumpUntilAsync(() => own.All(Shelf().ContainsKey), TimeSpan.FromSeconds(10)), $"{place} does not show {string.Join(", ", own.Except(Shelf().Keys).Select(data.NameOf))}");
            var shelf = Shelf();
            Assert.All(own, item => Assert.Equal(data.ShopPriceOf(item), shelf[item].Cost));
            string[] usual = shelf.Keys.Where(k => !own.Contains(k) && !data.Outfits!.Sells(k)).ToArray();
            Assert.NotEmpty(usual);
            Assert.True(usual.Max(k => shelf[k].Slot) < own.Min(k => shelf[k].Slot), place + ": the usual articles come first");
            smiths++;
            seen += own.Length;
        }
        output.WriteLine($"{smiths} smiths, {seen} articles seen");
        Assert.Equal(39, smiths);
    }

    /// <summary>A captain who pays for outfits pays for a better weapon too, one who never does keeps to the usual shops; with the setting
    /// off nobody can.</summary>
    [Client070InstallFact]
    public async Task Captains_buy_a_smiths_weapon_only_when_it_hits_harder()
    {
        await using (EmbeddedServer server = await StartAsync(on: true))
        {
            Assert.Equal("ZZB005048", Arm(server, 60_000_000, 51, Keen)); // Gold Long Blade 74, Hacking Falchion 69
            Assert.Equal("IDName00000414", Arm(server, 60_000_000, 51, Never));
            Assert.Equal("ZZB005020", Arm(server, 60_000_000, 51, Keen, wears: "ZZB005020")); // the quest's Gold Falchion, 95, is better
            Assert.NotEqual("ZZB005048", Arm(server, 1_100_000, 51, Keen)); // 600,000 is more than its share
            MarketPricing pricing = MarketPricing.Of(server.Context);
            Assert.All(server.Context.Data.Outfits!.Weapons, item => Assert.False(pricing.BotMayPay(item, server.Context.Data.ShopPriceOf(item), 1e9)));
            Assert.All(server.Context.Data.Outfits.Weapons, item => Assert.Equal(0, pricing.NpcSell(item)));
        }
        await using EmbeddedServer off = await StartAsync(on: false);
        Assert.Equal("IDName00000414", Arm(off, 60_000_000, 51, Keen));
        Assert.Empty(off.Population!.World.DearWeapons);
    }

    /// <summary>One errand of a captain with the falchion; what weapon it holds afterwards.</summary>
    private string? Arm(EmbeddedServer server, int money, int skill, int seed, string? wears = null)
    {
        lock (server.Context.World.Sync)
        {
            PopulationBot bot = server.Population!.Bots[0];
            bot.Weapon = "SKILL_FALCHION";
            server.Population.Progress.SetSkillLevel(server.Population.Record(bot)!, "SKILL_FALCHION", skill);
        }
        Dress(server, 2, money, 20, seed, wears);
        lock (server.Context.World.Sync)
        {
            string? held = server.Population!.Progress.WornWeapon(server.Population.Record(server.Population.Bots[0])!);
            output.WriteLine($"falchion {skill}, {money:N0} silver, seed {seed}: {(held == null ? "nothing" : server.Context.Data.NameOf(held))}");
            return held;
        }
    }

    /// <summary>The Codex names shop, city and price of every piece; the mentor names all merchants, the captain's own first.</summary>
    [Client070InstallFact]
    public async Task The_codex_and_the_mentor_know_the_shops()
    {
        await using EmbeddedServer server = await StartAsync(on: true);
        GameData data = server.Context.Data;
        VoyageCentury.Core.Data.Codex.CodexBook book = VoyageCentury.Core.Data.Codex.CodexBook.Wait(server.Context, TimeSpan.FromSeconds(60));
        foreach (string item in data.Outfits!.Items.Concat(data.Outfits.Weapons))
        {
            string page = book.PageJson("item", item);
            Assert.DoesNotContain(VoyageCentury.Core.Data.Codex.CodexBook.NoSource, page);
            Assert.Contains("Sold by", page);
            Assert.Contains($"({data.ShopPriceOf(item).ToString("N0", System.Globalization.CultureInfo.InvariantCulture)} silver)", page);
            foreach (int npc in data.Outfits.MerchantsOf(item))
            {
                Assert.Contains("npc:" + npc, page);
                Assert.Contains(CitiesOf(data, data.Npcs[npc]), city => page.Contains(city, StringComparison.Ordinal));
            }
        }

        using var client = new GameClient(new GameClientOptions { Host = "127.0.0.1", ListPort = server.ListPort, Account = "outfitasker", Password = "secret" });
        await client.JoinAsync("Outfitasker");
        ClientSession? session = null;
        Assert.True(await client.PumpUntilAsync(() =>
        {
            lock (server.Context.World.Sync) session = server.Context.World.FindPlayer("Outfitasker");
            return session != null && client.World.Self.MoveCount > 0;
        }, TimeSpan.FromSeconds(15)), "not in the world");
        NpcDefinition verne = data.Npcs[28047];
        lock (server.Context.World.Sync)
        {
            session!.Character.WorkRoute = 3;
            session.EnterScene(verne.Scene, new System.Numerics.Vector3(verne.X + 1, verne.Y, verne.Z));
        }
        Assert.True(await client.PumpUntilAsync(() => client.World.Entities.ContainsKey(verne.Id), TimeSpan.FromSeconds(15)), "no Verne");
        NpcDialogueMessage page1 = await AnswerAsync(client, verne.Id, -1);
        Assert.Contains(page1.Entries, e => e.Number == ClientSession.OutfitShopsOption);
        string[] lines = (await AnswerAsync(client, verne.Id, ClientSession.OutfitShopsOption)).Entries.Select(e => e.Text).Where(t => t.StartsWith("Outfits for the ")).ToArray();
        Assert.Equal(5, lines.Length);
        Assert.StartsWith("Outfits for the Caribbean Pirate: Tortue (Tailor, level 25-95), Algiers (Tailor, level 25-95)", lines[0]);

        // in the other languages nothing of it stays English
        foreach (string language in new[] { "de", "fr", "es", "tr", "zh" })
        {
            var t = VoyageCentury.Core.Localization.Localizer.For(server.Context.Settings, data.Strings).Of(language);
            foreach (string text in lines.Concat([$"Tailor: My outfits are for {data.Outfits.ProfessionsAt(Athens)}.", $"Where each profession buys its outfits: {data.Outfits.AllShops()}."]))
            {
                string shown = t.Translate(text);
                output.WriteLine(language + ": " + shown);
                foreach (string english in new[] { "Outfits", "outfits", "Tailor", "Items Store", "Blacksmith", "Royal", "Imperial", "Caribbean", "Hunter", "Businessman", "level" }) Assert.DoesNotContain(english, shown);
            }
        }
    }

    [Client070InstallFact]
    public async Task Without_the_setting_nobody_speaks_of_outfit_shops()
    {
        await using EmbeddedServer server = await StartAsync(on: false);
        using var client = new GameClient(new GameClientOptions { Host = "127.0.0.1", ListPort = server.ListPort, Account = "outfitnone", Password = "secret" });
        var heard = new List<string>();
        client.SystemMessageReceived += message => { lock (heard) heard.Add(message.Text); };
        await client.JoinAsync("Outfitnone");
        ClientSession? session = null;
        Assert.True(await client.PumpUntilAsync(() =>
        {
            lock (server.Context.World.Sync) session = server.Context.World.FindPlayer("Outfitnone");
            return session != null && client.World.Self.MoveCount > 0;
        }, TimeSpan.FromSeconds(15)), "not in the world");
        foreach ((int id, bool shop) in new[] { (28047, false), (Athens, true) })
        {
            NpcDefinition npc = server.Context.Data.Npcs[id];
            lock (server.Context.World.Sync) session!.EnterScene(npc.Scene, new System.Numerics.Vector3(npc.X + 1, npc.Y, npc.Z));
            Assert.True(await client.PumpUntilAsync(() => client.World.Entities.ContainsKey(id), TimeSpan.FromSeconds(15)), "nobody there");
            Assert.DoesNotContain((await AnswerAsync(client, id, -1)).Entries, e => e.Number == ClientSession.OutfitShopsOption);
            if (shop) await AnswerAsync(client, id, (int)DialogueAction.Trade);
        }
        await client.PumpForAsync(TimeSpan.FromMilliseconds(500));
        lock (heard) Assert.DoesNotContain(heard, t => t.Contains("outfits", StringComparison.OrdinalIgnoreCase));
    }

    private static async Task<NpcDialogueMessage> AnswerAsync(GameClient client, int npc, int option)
    {
        NpcDialogueMessage? answer = null;
        void Opened(NpcDialogueMessage message) { if (message.ObjectId == npc) answer = message; }
        client.DialogueOpened += Opened;
        try
        {
            if (option < 0) client.Interact(npc);
            else client.ChooseOption(npc, option);
            Assert.True(await client.PumpUntilAsync(() => answer != null, TimeSpan.FromSeconds(10)), $"NPC {npc} did not answer (option {option})");
            return answer!;
        }
        finally { client.DialogueOpened -= Opened; }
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
