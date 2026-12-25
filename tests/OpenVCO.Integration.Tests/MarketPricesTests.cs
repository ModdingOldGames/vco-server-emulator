using OpenVCO.Bots.Knowledge;
using OpenVCO.Client;
using OpenVCO.Protocol;
using VoyageCentury.Core.Configuration;
using VoyageCentury.Core.Data;
using VoyageCentury.Core.Economy;
using VoyageCentury.Core.Hosting;
using VoyageCentury.Core.Persistence;
using VoyageCentury.Core.Population;
using VoyageCentury.Core.Sessions;
using Xunit;
using Xunit.Abstractions;

namespace OpenVCO.Integration.Tests;

/// <summary>
/// The OpenVCO market (docs/market-prices.md): trade recording, the Market Prices query, the provision ban, the NPC floor,
/// the convenience premium cap, supply and demand moving bot prices, and the market drive pulling producers to a price
/// spike in a 30-day population run.
/// </summary>
[Collection("server")]
public sealed class MarketPricesTests
{
    private static readonly TimeSpan Wait = TimeSpan.FromSeconds(10);
    // test articles: plants and fish no NPC shop sells, and the Olive, which shops sell
    private const string Mullet = "IDName00003527", Clove = "IDName00002725", Violet = "IDName00002794", Sage = "IDName00000255", Olive = "IDName00002706";
    private readonly ServerFixture _fixture;
    private readonly ITestOutputHelper _output;

    public MarketPricesTests(ServerFixture fixture, ITestOutputHelper output)
    {
        _fixture = fixture;
        _output = output;
    }

    private ServerContext Context => _fixture.Server!.Context;

    private void Say(string line)
    {
        try { _output.WriteLine(line); } catch (InvalidOperationException) { }
    }

    private async Task<GameClient> JoinAsync(string account)
    {
        var client = new GameClient(new GameClientOptions { Host = "127.0.0.1", ListPort = _fixture.Server!.ListPort, Account = account, Password = "secret" });
        await client.JoinAsync(account);
        Assert.True(await client.PumpUntilAsync(() => client.World.Self.MoveCount > 0 && client.World.Views.Count > 0, Wait), "not in the world");
        Assert.True(await client.PumpUntilAsync(() => Find(account) != null, Wait), "no session");
        return client;
    }

    private ClientSession? Find(string account)
    {
        lock (Context.World.Sync) return Context.World.Sessions.LastOrDefault(s => s.InWorld && s.Name.Equals(account, StringComparison.OrdinalIgnoreCase));
    }

    private T OnServer<T>(string account, Func<ClientSession, T> action)
    {
        lock (Context.World.Sync) return action(Find(account)!);
    }

    [ClientInstallFact]
    public async Task Stall_sales_buy_stall_fills_and_auction_sales_are_recorded_and_charted()
    {
        using GameClient seller = await JoinAsync("mktseller");
        using GameClient buyer = await JoinAsync("mktbuyer");
        var sellerGains = new List<string>();
        var buyerGains = new List<string>();
        seller.SystemMessageReceived += msg => { if (msg.Kind == SystemMessageKind.SaleGain) sellerGains.Add(msg.Text); };
        buyer.SystemMessageReceived += msg => { if (msg.Kind == SystemMessageKind.SaleGain) buyerGains.Add(msg.Text); };
        MarketLedger ledger = MarketLedger.Of(Context);
        int before = ledger.Trades.Count;
        // the seller lists 5 Mullet at 61 and wants Clove at 33
        OnServer("mktseller", s =>
        {
            Assert.True(s.GiveItem(Mullet, 5));
            int slot = s.Bags[ViewId.BagArticle].First(p => p.Value.Name == Mullet).Key;
            s.StallSell(ViewId.BagArticle, slot, 5, 61);
            s.CheckStallBuy(3, Context.Data.NameOf(Clove));
            s.StallBuy(3, 4, 33);
            s.SetMoney(10_000);
            s.StartStall(0, "market test");
            return 0;
        });
        Assert.True(OnServer("mktseller", s => s.StallOpen), "stall not open");
        OnServer("mktbuyer", s =>
        {
            ClientSession owner = Find("mktseller")!;
            s.SetMoney(10_000);
            s.OnPlayerClicked(owner, 0);
            int index = owner.StallOffers.First(o => o.Item == Mullet).Slot;
            s.BuyFromStall(index, 2);
            Assert.True(s.GiveItem(Clove, 3));
            int clove = s.Bags[ViewId.BagArticle].First(p => p.Value.Name == Clove).Key;
            s.SellToStall(ViewId.BagArticle, clove, 3);
            return 0;
        });
        Assert.True(await seller.PumpUntilAsync(() => sellerGains.Count > 0, Wait));
        Assert.True(await buyer.PumpUntilAsync(() => buyerGains.Count > 0, Wait));
        Assert.Equal("+122 silver coins. Sold 2 to mktbuyer.", Assert.Single(sellerGains));
        Assert.Equal("+99 silver coins. Sold 3 to mktseller.", Assert.Single(buyerGains));
        // an auction sale
        Systems070Directory house = Systems070Directory.Of(Context);
        AuctionLot lot = OnServer("mktseller", _ => house.List("mktseller", Mullet, 0, 4, 70));
        OnServer("mktbuyer", _ => { house.Sell(lot, 3, buyer: "mktbuyer"); house.Remove(lot); return 0; });

        List<MarketTrade> mine = ledger.Trades.Skip(before).Where(t => t.Seller is "mktseller" or "mktbuyer").ToList();
        foreach (MarketTrade t in mine) Say($"{t.Kind} {t.Item} {t.Amount} x {t.Unit} scene {t.Scene} {t.Seller} -> {t.Buyer}");
        int scene = OnServer("mktseller", s => s.Scene);
        Assert.Contains(mine, t => t.Kind == MarketLedger.Stall && t.Item == Mullet && t.Amount == 2 && t.Unit == 61 && t.Scene == scene && t.Buyer == "mktbuyer");
        Assert.Contains(mine, t => t.Kind == MarketLedger.BuyStall && t.Item == Clove && t.Amount == 3 && t.Unit == 33 && t.Seller == "mktbuyer" && t.Buyer == "mktseller");
        Assert.Contains(mine, t => t.Kind == MarketLedger.Auction && t.Item == Mullet && t.Amount == 3 && t.Unit == 70 && t.Scene == 0);

        // the Market Prices window's query over the protocol
        var scripts = new List<string>();
        buyer.ScriptReceived += m => { lock (scripts) scripts.Add(m.Text); };
        buyer.Command("MarketPrices Item " + Mullet + " 1");
        Assert.True(await buyer.PumpUntilAsync(() => { lock (scripts) return scripts.Any(s => s.StartsWith("MarketPrices ", StringComparison.Ordinal)); }, Wait), "no chart");
        string chart;
        lock (scripts) chart = scripts.Last(s => s.StartsWith("MarketPrices ", StringComparison.Ordinal));
        Say(chart.Replace("\n", " | "));
        string[] lines = chart.Split('\n');
        Assert.StartsWith("MarketPrices " + Mullet + " ", lines[0]);
        Assert.Equal(24, lines.Count(l => l.StartsWith("p ", StringComparison.Ordinal)));
        string[] last = lines.Last(l => l.StartsWith("p ", StringComparison.Ordinal)).Split(' ');
        Assert.True(int.Parse(last[2]) >= 2, "the hour's trades are missing");
        Assert.Equal((2 * 61 + 3 * 70) / 5.0, long.Parse(last[4]), 0); // 66 = (122 + 210) / 5 rounded
        string[] m = lines.First(l => l.StartsWith("m ", StringComparison.Ordinal)).Split(' ');
        Assert.Equal(0, long.Parse(m[4])); // no NPC shop sells Mullet
        Assert.Equal(Context.Data.PriceOf(Mullet) / 2, long.Parse(m[5]));
        Assert.Contains(lines, l => l.StartsWith("o S 61 3 mktseller ", StringComparison.Ordinal));

        // suggestions and the tooltip quote
        buyer.Command("MarketPrices Search Mul");
        buyer.Command("MarketPrices Quote " + Mullet + " " + Olive);
        Assert.True(await buyer.PumpUntilAsync(() => { lock (scripts) return scripts.Any(s => s.StartsWith("MarketItems ", StringComparison.Ordinal)) && scripts.Any(s => s.StartsWith("MarketQuote ", StringComparison.Ordinal)); }, Wait), "no search / quote");
        lock (scripts)
        {
            Say(scripts.Last(s => s.StartsWith("MarketItems ", StringComparison.Ordinal)));
            Say(scripts.Last(s => s.StartsWith("MarketQuote ", StringComparison.Ordinal)));
            Assert.Contains(" " + Mullet + " ", scripts.Last(s => s.StartsWith("MarketItems ", StringComparison.Ordinal)) + " ");
            string[] q = scripts.Last(s => s.StartsWith("MarketQuote ", StringComparison.Ordinal)).Split(' ');
            Assert.Equal(Mullet, q[1]);
            Assert.True(int.Parse(q[3]) >= 2);
            Assert.Equal(Olive, q[7]);   // six words a key: key, price, trades, seen, markup, quality
        }
        OnServer("mktseller", s => { s.StopStall(); return 0; });
    }

    [ClientInstallFact]
    public void Provisions_are_never_sold_by_bots_and_the_rules_hold_the_npc_floor_and_the_premium_cap()
    {
        MarketPricing pricing = MarketPricing.Of(Context);
        MarketLedger ledger = MarketLedger.Of(Context);
        // provisions and cannon balls are voyage provisions
        Assert.True(pricing.IsProvision(ClientSession.ProvisionItem));
        Assert.True(pricing.IsProvision("IDName00000333"));
        Assert.False(pricing.IsProvision(Mullet));
        // the NPC floor: however low the market goes, however long a lot waits, a bot asks at least the NPC buy-back price
        long floor = pricing.NpcBuyBack(Sage);
        Assert.Equal(Context.Data.PriceOf(Sage) * Context.Data.Rules.Economy.SellBackPercent / 100, floor);
        foreach (TraderKind kind in Enum.GetValues<TraderKind>())
        {
            Assert.True(MarketPriceRules.Ask(1, kind, 0, true, 30 * 86400, floor, 0) >= floor);
            Assert.True(ledger.BotAsk(Sage, kind, 0, true, 30 * 86400) >= floor, $"{kind} under the floor");
        }
        // the premium cap: a shop article is never asked, nor bought, above the shop price + 20 %
        Assert.True(pricing.ShopSells(Olive), "Olive is on a shop shelf");
        long npcSell = pricing.NpcSell(Olive), cap = pricing.Cap(Olive);
        Assert.Equal((long)Math.Floor(npcSell * 1.2), cap);
        foreach (TraderKind kind in Enum.GetValues<TraderKind>())
        {
            Assert.True(MarketPriceRules.Ask(npcSell * 5, kind, 1, false, 0, pricing.NpcBuyBack(Olive), npcSell) <= cap, $"{kind} over the cap");
            Assert.True(MarketPriceRules.Bid(npcSell * 5, kind, npcSell) <= cap);
        }
        Assert.True(pricing.BotMayPay(Olive, cap, npcSell * 3));
        Assert.False(pricing.BotMayPay(Olive, cap + 1, npcSell * 3));
        // a gatherable no shop sells (bot-economy only, OpenVCO design): capped at twice its reference, floored at the buy-back
        Assert.True(pricing.IsGatherable(Mullet));
        Assert.Equal(2 * pricing.Reference(Mullet), pricing.Cap(Mullet));
        Assert.True(pricing.BotMayPay(Mullet, Context.Data.PriceOf(Mullet) * 2, Context.Data.PriceOf(Mullet) * 1.5));
    }

    /// <summary>A stub population: every name starting "bot" is a bot (Balanced, mid roll), and a set number of units wanted.</summary>
    private sealed class StubParticipants : IMarketParticipants
    {
        public Dictionary<string, double> Wanted { get; } = [];
        public bool IsBot(string name) => name.StartsWith("bot", StringComparison.OrdinalIgnoreCase);
        public (double Units, double AverageBid) Demand(string item, double price) => (Wanted.GetValueOrDefault(item), Wanted.ContainsKey(item) ? price * 1.05 : 0);
        public IEnumerable<string> Interests() => Wanted.Keys;
        public (TraderKind Kind, double Roll, bool NeedsSilver)? Seller(string name) => IsBot(name) ? (TraderKind.Balanced, 0.5, false) : null;
    }

    [ClientInstallFact]
    public void A_supply_glut_lowers_bot_asks_and_demand_raises_them_within_the_rules()
    {
        MarketLedger ledger = MarketLedger.Of(Context);
        MarketPricing pricing = MarketPricing.Of(Context);
        Systems070Directory house = Systems070Directory.Of(Context);
        Func<long> clock = ledger.Clock;
        IMarketParticipants? participants = ledger.Participants;
        var stub = new StubParticipants();
        long now = GameClock.UnixSeconds;
        var lots = new List<AuctionLot>();
        try
        {
            lock (Context.World.Sync)
            {
                ledger.Clock = () => now;
                ledger.Participants = stub;
                double reference = pricing.Reference(Clove);
                // glut: 40 lots of 10 Clove at the reference price, nobody wants Clove
                for (int i = 0; i < 40; i++) lots.Add(house.List("botglut" + i, Clove, 0, 10, (long)reference, save: false));
                long freshAsk0 = ledger.BotAsk(Clove, TraderKind.Balanced, 0.5, false);
                var trace = new List<string>();
                for (int step = 0; step < 48 * 6; step++)
                {
                    now += 600;
                    ledger.Tick(now);
                    if (step % 36 == 0) trace.Add($"{step / 6}h {ledger.PriceOf(Clove):F1}");
                }
                double glut = ledger.PriceOf(Clove);
                long glutAsk = ledger.BotAsk(Clove, TraderKind.Balanced, 0.5, false);
                Say($"Clove reference {reference}, after a 2-day glut of 400 on offer: market {glut:F1}, fresh bot ask {freshAsk0} -> {glutAsk}; {string.Join(", ", trace)}");
                Assert.True(glut < reference * 0.8, $"glut price {glut:F1} not under 80 % of {reference}");
                Assert.True(glutAsk < freshAsk0, "the glut did not lower the bots' ask");
                Assert.True(glutAsk >= pricing.NpcBuyBack(Clove), "under the NPC floor");
                // the bots' own lots came down as they aged, never under the floor
                Assert.All(lots, l => Assert.InRange(l.Price, pricing.NpcBuyBack(Clove), (long)reference - 1));
                foreach (AuctionLot l in lots) house.Remove(l);
                lots.Clear();

                // demand: 300 Violet wanted, none on offer
                double violetRef = pricing.Reference(Violet);
                long violetAsk0 = ledger.BotAsk(Violet, TraderKind.Balanced, 0.5, false);
                stub.Wanted[Violet] = 300;
                for (int step = 0; step < 48 * 6; step++) { now += 600; ledger.Tick(now); }
                double wanted = ledger.PriceOf(Violet);
                long violetAsk = ledger.BotAsk(Violet, TraderKind.Balanced, 0.5, false);
                Say($"Violet reference {violetRef}, after 2 days of 300 wanted: market {wanted:F1}, bot ask {violetAsk0} -> {violetAsk}");
                Assert.True(wanted > violetRef * 1.5, $"demand price {wanted:F1}");
                Assert.True(violetAsk > violetAsk0);

                // demand on a shop article stops at the premium cap
                stub.Wanted[Olive] = 1000;
                for (int step = 0; step < 72 * 6; step++) { now += 600; ledger.Tick(now); }
                Say($"Olive shop price {pricing.NpcSell(Olive)}: market {ledger.PriceOf(Olive):F1}, cap {pricing.Cap(Olive)}");
                Assert.True(ledger.PriceOf(Olive) <= pricing.Cap(Olive));
                Assert.True(ledger.BotAsk(Olive, TraderKind.Greedy, 1, false) <= pricing.Cap(Olive));
                stub.Wanted.Clear();
            }
        }
        finally
        {
            lock (Context.World.Sync)
            {
                foreach (AuctionLot l in lots) house.Remove(l);
                ledger.Clock = clock;
                ledger.Participants = participants;
            }
        }
    }

    // ---------------------------------------------------------------- population runs (their own servers)

    private static async Task<(EmbeddedServer Server, string Work)> StartPopulationAsync(Action<PopulationSettings> configure)
    {
        string work = TestFolders.New("mkt");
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
        settings.Population.MaxFullBots = 0;
        settings.Population.Seed = 4242;
        settings.Population.Guilds = false;
        configure(settings.Population);
        EmbeddedServer server = await EmbeddedServer.StartAsync(settings, default, new EmbeddedServerOptions { ConfigureLogging = false, StartBots = false });
        return (server, work);
    }

    [ClientInstallFact]
    public async Task Bots_never_put_provisions_on_the_market_and_price_inside_the_rules()
    {
        (EmbeddedServer server, _) = await StartPopulationAsync(p => { p.Size = 30; p.InitialAgeDaysMax = 10; });
        await using EmbeddedServer owner = server;
        BotPopulation population = server.Population!;
        lock (server.Context.World.Sync)
            foreach (PopulationBot bot in population.Bots)
                if (population.Record(bot) is { } record)
                {
                    population.Progress.AddItem(record, ClientSession.ProvisionItem, 60);
                    population.Progress.AddItem(record, "IDName00000333", 40);
                }
        population.Advance(TimeSpan.FromDays(3));
        MarketPricing pricing = MarketPricing.Of(server.Context);
        lock (server.Context.World.Sync)
        {
            var botLots = Systems070Directory.Of(server.Context).Lots.Where(l => population.Bot(l.Seller) != null).ToList();
            var trades = MarketLedger.Of(server.Context).Trades.ToList();
            Say($"bot lots up {botLots.Count}, trades {trades.Count} ({trades.Count(t => t.BotSeller && t.BotBuyer)} bot to bot)");
            Assert.NotEmpty(botLots);
            Assert.DoesNotContain(botLots, l => pricing.IsProvision(l.Item));
            Assert.DoesNotContain(trades, t => t.BotSeller && pricing.IsProvision(t.Item));
            foreach (AuctionLot lot in botLots)
            {
                Assert.True(lot.Price >= pricing.NpcBuyBack(lot.Item), $"{lot.Item} at {lot.Price} under the NPC floor {pricing.NpcBuyBack(lot.Item)}");
                // a drawing no shop sells, clothes and arms made of shop goods: bots pay little for one and ask its full price
                // (CommandDrawingPriceTests, ShopMadePriceTests)
                if (pricing.CappedDrawing(lot.Item) || pricing.ShopMade(lot.Item)) Assert.True(lot.Price >= Context.Data.PriceOf(lot.Item), $"{lot.Item} given away at {lot.Price}");
                else Assert.True(lot.Price <= pricing.Cap(lot.Item), $"{lot.Item} at {lot.Price} over the cap {pricing.Cap(lot.Item)}");
            }
            Assert.All(trades.Where(t => t.BotBuyer && pricing.ShopSells(t.Item)), t => Assert.True(t.Unit <= pricing.Cap(t.Item), $"a bot paid {t.Unit} for {t.Item}"));
        }
    }

    /// <summary>
    /// 30 simulated days: a demand shock on Level 1 logs from day 3 to day 12 (a buyer takes 150 logs every 6 hours at the
    /// cheapest asks, plus 600 wanted) drains the glut and lifts the market price; profit-driven lumberjacks take up the logs
    /// while it pays; after the shock the price comes down from its peak. Prints the daily price, supply and producers, a few
    /// other articles' prices and the lumberjacks' state (the report in docs/market-prices.md).
    /// </summary>
    [ClientInstallFact]
    public async Task A_price_spike_draws_producers_and_decays_over_thirty_days()
    {
        const string log = "IDName00004602";
        (EmbeddedServer server, _) = await StartPopulationAsync(p => { p.Size = 60; p.InitialAgeDaysMax = 20; });
        await using EmbeddedServer owner = server;
        BotPopulation population = server.Population!;
        MarketLedger ledger = MarketLedger.Of(server.Context);
        var watch = new[] { log, "IDName00004591", "IDName00003523", "IDName00002706" };
        double reference = MarketPricing.Of(server.Context).Reference(log);
        var rows = new List<(int Day, double Price, double Supply, int Producers)>();
        int lumber = 0;
        lock (server.Context.World.Sync)
        {
            // a quarter of the bots can fell timber (the shock needs producers who can answer it)
            foreach (PopulationBot bot in population.Bots.Where((_, i) => i % 4 == 0))
                if (population.Record(bot) is { } record && population.Progress.SkillLevel(record, "SKILL_LUMBER") == 0)
                {
                    population.Progress.SetSkillLevel(record, "SKILL_LUMBER", 5);
                    population.Progress.AddItem(record, "IDName00003400", 1); // Inferior Timber-felling Axe
                }
            lumber = population.Bots.Count(b => population.Record(b) is { } r && population.Progress.SkillLevel(r, "SKILL_LUMBER") > 0);
        }
        Systems070Directory house = Systems070Directory.Of(server.Context);
        int bought = 0;
        for (int day = 0; day < 30; day++)
        {
            lock (server.Context.World.Sync)
            {
                if (day == 3) ledger.ExtraDemand[log] = 600;
                if (day == 12) ledger.ExtraDemand.Remove(log);
            }
            for (int quarter = 0; quarter < 4; quarter++)
            {
                population.Advance(TimeSpan.FromHours(6));
                if (day < 3 || day >= 12) continue;
                // the shock: a buyer (a shipyard, say) takes up to 150 logs every 6 hours at the cheapest asks, up to three times
                // the reference value; the asks left climb as the cheap lots go
                lock (server.Context.World.Sync)
                {
                    int want = 150;
                    foreach (AuctionLot lot in house.Lots.Where(l => l.Item == log && l.Price <= reference * 3).OrderBy(l => l.Price).ToList())
                    {
                        int take = Math.Min(want, lot.Amount);
                        house.Sell(lot, take, save: false, buyer: "shipyard", at: population.Now);
                        want -= take;
                        bought += take;
                        if (want <= 0) break;
                    }
                }
            }
            lock (server.Context.World.Sync)
            {
                long now = population.Now;
                rows.Add((day + 1, ledger.PriceOf(log), ledger.Items.TryGetValue(log, out MarketItemState? s) ? s.Supply : 0, population.Simulator.Producers(log, now)));
                Say($"day {day + 1,2}: log {ledger.PriceOf(log),6:F1} (ref {reference}) supply {rows[^1].Supply,5:F0} producers {rows[^1].Producers,2}   " +
                    string.Join("  ", watch.Skip(1).Select(w => $"{server.Context.Data.NameOf(w)} {ledger.PriceOf(w):F1}")));
            }
        }
        lock (server.Context.World.Sync)
        {
            var trades = ledger.Trades.ToList();
            Say($"lumber-capable bots {lumber}; the shock bought {bought} logs; trades {trades.Count}, {trades.Count(t => t.Item == log)} of logs; focus notes: " +
                string.Join(" | ", population.Bots.SelectMany(b => b.History.Where(h => h.Contains("market:") && h.Contains(server.Context.Data.NameOf(log)))).Take(6)));
        }
        lock (server.Context.World.Sync)
            foreach (PopulationBot bot in population.Bots.Where(b => population.Record(b) is { } r && population.Progress.SkillLevel(r, "SKILL_LUMBER") > 0).Take(12))
            {
                CharacterRecord r = population.Record(bot)!;
                Say($"  {bot.Name}: lumber {population.Progress.SkillLevel(r, "SKILL_LUMBER")}, logs {population.Progress.Count(r, log)}, L2 logs {population.Progress.Count(r, "IDName00004604")}, " +
                    $"focus {bot.MarketFocusKind} {server.Context.Data.NameOf(bot.MarketFocus)}, {string.Join(",", bot.Tally.OrderByDescending(t => t.Value).Take(6).Select(t => t.Key + "=" + t.Value))}");
            }
        double before = rows.Take(3).Average(r => r.Price);
        var shock = rows.Skip(3).Take(9).ToList();
        double peak = shock.Max(r => r.Price);
        int peakDay = shock.First(r => r.Price == peak).Day;
        Say($"before {before:F1}, peak {peak:F1} on day {peakDay}, day 12 {rows[11].Price:F1}, day 30 {rows[^1].Price:F1}; producers before {rows.Take(3).Max(r => r.Producers)}, during {shock.Max(r => r.Producers)}");
        Assert.True(peak > before * 1.3, "the demand shock did not lift the price");
        Assert.True(shock.Max(r => r.Producers) > rows.Take(3).Max(r => r.Producers), "no producers answered the spike");
        // After the shock the price comes off its peak and does not climb back. How far it falls is not the test: captains
        // keep wanting logs for their own Level 2 Timber and ship timber (50e7b56 / ef44d6b, 700e06a), a standing demand
        // the shock did not create, so by design the log price can stay near the cap. The population is seeded (Seed 4242)
        // but its clock is real time plus the advanced span and each bot's dice are seeded from that clock, so the depth
        // varies from run to run (day 30 between 25.6 and 39.1 in twelve runs, 2026-12-22): the assertions hold for all of
        // them. The last post-shock week averages below the peak, and no higher than the first one.
        double firstWeek = rows.Skip(12).Take(7).Average(r => r.Price), lastWeek = rows.Skip(23).Average(r => r.Price);
        Say($"after the shock: first week {firstWeek:F1}, last week {lastWeek:F1}");
        Assert.True(lastWeek < peak * 0.98, $"the price did not come off its peak (last week {lastWeek:F1}, peak {peak:F1})");
        Assert.True(lastWeek <= firstWeek + 1.5, $"the price climbed back after the shock (first week {firstWeek:F1}, last week {lastWeek:F1})");
    }
}
