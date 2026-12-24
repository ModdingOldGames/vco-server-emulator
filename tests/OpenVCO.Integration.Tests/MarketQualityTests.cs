using OpenVCO.Bots.Knowledge;
using OpenVCO.Client;
using VoyageCentury.Core.Data;
using VoyageCentury.Core.Economy;
using VoyageCentury.Core.Persistence;
using VoyageCentury.Core.Sessions;
using OpenVCO.Protocol;
using Xunit;
using Xunit.Abstractions;

namespace OpenVCO.Integration.Tests;

/// <summary>
/// Item quality on the market (docs/market-prices.md "Item quality"): a crafted copy's "Fine work" bonus survives stalls, the
/// auction house and player trade; its trades go into the ledger normalised to the plain article with the price paid and the
/// quality beside it; its value, the bots' asks and bids and the tooltip quote add the quality markup within the rules.
/// </summary>
[Collection("server")]
public sealed class MarketQualityTests
{
    private static readonly TimeSpan Wait = TimeSpan.FromSeconds(10);
    private readonly ServerFixture _fixture;
    private readonly ITestOutputHelper _output;

    public MarketQualityTests(ServerFixture fixture, ITestOutputHelper output)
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

    /// <summary>A shop weapon with a durability and a few attack points (a Cutlass-like blade).</summary>
    private string Blade()
    {
        MarketPricing pricing = MarketPricing.Of(Context);
        return ItemCatalog.Names.Where(n => ItemCatalog.Number(n, "Kind") == 5 && ItemCatalog.Number(n, "AddAT") is >= 4 and <= 6
                                            && ItemCatalog.Number(n, "DFGMax") > 0 && Context.Data.PriceOf(n) >= 1000 && pricing.ShopSells(n))
            .OrderBy(n => Context.Data.PriceOf(n)).First();
    }

    private static ItemStack Crafted(string item, int attack) => new() { Name = item, Amount = 1, Bonus = new() { ["AddAT"] = attack } };

    /// <summary>Every copy of the article the session holds in its bag tabs.</summary>
    private static List<ItemStack> Held(ClientSession s, string item)
        => s.Items.Values.Concat(s.Bags[ViewId.BagEquip].Values).Concat(s.Bags[ViewId.BagArticle].Values).Where(i => i.Name == item).ToList();

    private static int PutInItemTab(ClientSession s, ItemStack copy)
    {
        int slot = Enumerable.Range(1, ViewId.BagBaseSlots).First(i => !s.Items.ContainsKey(i));
        copy.Photo = s.Context.Data.PhotoOf(copy.Name);
        s.Items[slot] = copy;
        return slot;
    }

    [ClientInstallFact]
    public async Task A_crafted_bonus_survives_stall_trade_and_auction_and_trades_are_charted_at_the_base_price()
    {
        using GameClient a = await JoinAsync("qualsell");
        using GameClient b = await JoinAsync("qualbuy");
        string blade = Blade();
        MarketLedger ledger = MarketLedger.Of(Context);
        int before = ledger.Trades.Count;

        // 1. stall: a +2 attack copy sold at its value
        CopyValue value = OnServer("qualsell", _ => ledger.ValueOf(Crafted(blade, 2)));
        Say($"{Context.Data.NameOf(blade)} AT {ItemCatalog.Number(blade, "AddAT")}: base {value.Base} + {value.Markup} ({value.Label}) = {value.Total}");
        OnServer("qualsell", s =>
        {
            int slot = PutInItemTab(s, Crafted(blade, 2));
            s.StallSell(ViewId.BagItems, slot, 1, (int)value.Total);
            s.SetMoney(100_000);
            s.StartStall(0, "quality test");
            return 0;
        });
        OnServer("qualbuy", s =>
        {
            ClientSession owner = Find("qualsell")!;
            s.SetMoney(100_000);
            s.OnPlayerClicked(owner, 0);
            s.BuyFromStall(owner.StallOffers.First(o => o.Item == blade).Slot, 1);
            s.CloseBooth();
            return 0;
        });
        ItemStack bought = OnServer("qualbuy", s => Held(s, blade).Single());
        Assert.Equal(2, bought.Bonus?.GetValueOrDefault("AddAT"));
        MarketTrade stallSale = ledger.Trades.Skip(before).Single(t => t.Kind == MarketLedger.Stall && t.Item == blade);
        Say($"stall: paid {stallSale.Paid}, charted {stallSale.Unit} ({stallSale.Quality})");
        Assert.Equal(value.Total, stallSale.Paid);
        Assert.InRange(stallSale.Unit, value.Base - 1, value.Base + 1);
        Assert.Contains("+2 attack", stallSale.Quality);
        OnServer("qualsell", s => { s.StopStall(); return 0; });

        // 2. player trade: the buyer hands the copy back
        OnServer("qualbuy", s =>
        {
            ClientSession other = Find("qualsell")!;
            // gear arrives in the equipment tab; the trade window takes the item tab
            int from = s.Bags[ViewId.BagEquip].FirstOrDefault(p => p.Value.Name == blade).Key;
            if (from != 0)
            {
                ItemStack copy = s.Bags[ViewId.BagEquip][from];
                s.Bags[ViewId.BagEquip].Remove(from);
                PutInItemTab(s, copy);
            }
            s.RequestTrade(other);
            other.RequestTrade(s);
            Assert.True(s.Trading, "no trade");
            s.OfferTradeItem(ViewId.BagItems, s.Items.First(p => p.Value.Name == blade).Key, 1);
            s.SetTradeReady(true);
            other.SetTradeReady(true);
            s.ConfirmTrade();
            other.ConfirmTrade();
            return 0;
        });
        ItemStack back = OnServer("qualsell", s => Held(s, blade).Single());
        Assert.Equal(2, back.Bonus?.GetValueOrDefault("AddAT"));
        Assert.Empty(OnServer("qualbuy", s => Held(s, blade)));

        // 3. auction house: consigned, listed, bought - the lot and the buyer's copy keep the bonus
        OnServer("qualsell", s =>
        {
            (int view, int slot) = new[] { ViewId.BagItems, ViewId.BagEquip }.SelectMany(v => (v == ViewId.BagItems ? s.Items : s.Bags[v])
                .Where(p => p.Value.Name == blade).Select(p => (v, p.Key))).First();
            s.AuctionCommand("AskPostSellOpen", []);
            s.AuctionCommand("AskPostSellPut", [view.ToString(), slot.ToString()]);
            Say(s.AuctionCommand("AskPostSellSell", ["1", value.Total.ToString(), "24"]));
            return 0;
        });
        AuctionLot lot = OnServer("qualsell", _ => Systems070Directory.Of(Context).Lots.Last(l => l.Item == blade && l.Seller == "qualsell"));
        Assert.Equal(2, lot.Bonus?.GetValueOrDefault("AddAT"));
        Assert.Contains(ledger.Offers(blade), o => o.Who == "qualsell" && o.Quality > 1.05);
        OnServer("qualbuy", s =>
        {
            s.AuctionCommand("AskPostSellOpen", []);
            s.AuctionCommand("AskPostSellPageSearch", []);
            var rows = (Dictionary<int, int>)typeof(ClientSession).GetField("_auctionResults", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)!.GetValue(s)!;
            int row = rows.First(p => p.Value == lot.Id).Key;
            Say(s.AuctionCommand("AskPostSellBuy", [row.ToString(), "1"]));
            s.AuctionCommand("AskPostSellClose", []);
            return 0;
        });
        Assert.Equal(2, OnServer("qualbuy", s => Held(s, blade).Single().Bonus?.GetValueOrDefault("AddAT")));
        MarketTrade auctionSale = ledger.Trades.Skip(before).Single(t => t.Kind == MarketLedger.Auction && t.Item == blade);
        Assert.Equal(value.Total, auctionSale.Paid);
        Assert.InRange(auctionSale.Unit, value.Base - 1, value.Base + 1);

        // the chart answer carries the paid price and the quality, and the quality premium table
        var scripts = new List<string>();
        b.ScriptReceived += m => { lock (scripts) scripts.Add(m.Text); };
        b.Command("MarketPrices Item " + blade + " 1");
        Assert.True(await b.PumpUntilAsync(() => { lock (scripts) return scripts.Any(s => s.StartsWith("MarketPrices ", StringComparison.Ordinal)); }, Wait), "no chart");
        string chart;
        lock (scripts) chart = scripts.Last(s => s.StartsWith("MarketPrices ", StringComparison.Ordinal));
        Say(chart.Replace("\n", " | "));
        string[] lines = chart.Split('\n');
        Assert.Contains(lines, l => l.StartsWith("t ", StringComparison.Ordinal) && l.Split(' ')[8] == value.Total.ToString());
        Assert.Equal(5, lines.Count(l => l.StartsWith("q ", StringComparison.Ordinal)));   // +1, +2, +3, +5, worn
        Assert.Contains(lines, l => l.StartsWith("Q ", StringComparison.Ordinal));
    }

    [ClientInstallFact]
    public async Task A_bonus_copy_is_priced_base_plus_markup_within_the_rules_and_the_tooltip_quote_shows_it()
    {
        using GameClient a = await JoinAsync("qualquote");
        string blade = Blade();
        MarketLedger ledger = MarketLedger.Of(Context);
        MarketPricing pricing = MarketPricing.Of(Context);
        int at = ItemCatalog.Number(blade, "AddAT"), max = ItemCatalog.Number(blade, "DFGMax");
        lock (Context.World.Sync)
        {
            // the value: base x ((AT + p) / AT) ^ 1.6, the bonus part capped at +100 %
            double basePrice = ledger.PriceOf(blade);
            CopyValue two = ledger.ValueOf(Crafted(blade, 2));
            double expected = basePrice * Math.Min(1 + ItemQuality.MaxBonusMarkup, Math.Pow((at + 2.0) / at, ItemQuality.AttackExponent));
            Say($"{Context.Data.NameOf(blade)} AT {at}, market {basePrice:F0}: +2 attack {two.Base} + {two.Markup} = {two.Total} (expected {expected:F0})");
            Assert.InRange(two.Total, (long)expected - 2, (long)expected + 2);
            Assert.True(two.Markup > 0);
            Assert.Equal("Fine work, +2 attack", two.Label);
            CopyValue huge = ledger.ValueOf(Crafted(blade, 20));
            Assert.InRange(huge.Total, two.Total, (long)Math.Round(basePrice * (1 + ItemQuality.MaxBonusMarkup)) + 1);

            // wear takes value off, linear to half at 0 durability
            CopyValue worn = ledger.ValueOf(new ItemStack { Name = blade, Wear = max / 2 });
            Assert.True(worn.Markup < 0, "a worn copy is worth less");
            Assert.InRange(worn.Total, (long)(basePrice * 0.74), (long)(basePrice * 0.76) + 1);
            Assert.Contains("worn 50 %", worn.Label);

            // bots: a bonus copy asks the lawful plain ask times its factor; a worn one never under the NPC buy-back
            foreach (TraderKind kind in Enum.GetValues<TraderKind>())
            {
                long plain = ledger.BotAsk(blade, kind, 0.5, false);
                long bonus = ledger.BotAsk(blade, kind, 0.5, false, copy: Crafted(blade, 2));
                long broken = ledger.BotAsk(blade, kind, 0.5, true, 7 * 86400, new ItemStack { Name = blade, Wear = max });
                Say($"{kind}: plain {plain}, +2 attack {bonus}, broken {broken} (NPC buy-back {pricing.NpcBuyBack(blade)}, cap {pricing.Cap(blade)})");
                Assert.True(plain <= pricing.Cap(blade), "plain ask over the premium cap");
                Assert.InRange(bonus, (long)(plain * two.Factor) - 1, (long)(plain * two.Factor) + 1);
                Assert.True(bonus > pricing.Cap(blade) || two.Factor * plain <= pricing.Cap(blade), "the bonus markup lifts the ask over the base cap");
                Assert.True(broken >= pricing.NpcBuyBack(blade), "under the NPC buy-back floor");
                long bid = ledger.BotBid(blade, kind, Crafted(blade, 2));
                Assert.True(bid > ledger.BotBid(blade, kind), "a bot pays more for a bonus copy");
                Assert.True(bid <= (long)Math.Ceiling(pricing.Cap(blade) * two.Factor) + 1, "bid over the base cap plus the quality markup");
            }

            // observed premiums teach the markup: copies selling over their estimate raise the article's QualityRatio
            double ratioBefore = ledger.Items.TryGetValue(blade, out MarketItemState? s0) ? s0.QualityRatio : 1;
            for (int i = 0; i < 5; i++)
                ledger.Record(MarketLedger.Auction, blade, 1, (long)(two.Base + 1.5 * two.Markup), 0, "x", "y", copy: Crafted(blade, 2));
            double ratioAfter = ledger.Items[blade].QualityRatio;
            Say($"QualityRatio {ratioBefore:F2} -> {ratioAfter:F2}");
            Assert.True(ratioAfter > ratioBefore + 0.1, "the observed premium did not feed back");
            for (int i = 0; i < 5; i++)
                ledger.Record(MarketLedger.Auction, blade, 1, two.Base, 0, "x", "y", copy: Crafted(blade, 2));
            Assert.True(ledger.Items[blade].QualityRatio < ratioAfter, "a sale at the plain price lowers the ratio");
        }

        // the tooltip quote: a copy as its tip shows it (AT with the bonus, DFG / DFGMax) and the plain article
        var scripts = new List<string>();
        a.ScriptReceived += m => { lock (scripts) scripts.Add(m.Text); };
        string key = $"{blade}~{at + 3}.0.{max}.{max}";
        a.Command($"MarketPrices Quote {blade} {key}");
        Assert.True(await a.PumpUntilAsync(() => { lock (scripts) return scripts.Any(s => s.StartsWith("MarketQuote ", StringComparison.Ordinal)); }, Wait), "no quote");
        string quote;
        lock (scripts) quote = scripts.Last(s => s.StartsWith("MarketQuote ", StringComparison.Ordinal));
        Say(quote);
        string[] w = quote.Split(' ');
        Assert.Equal(1 + 2 * 6, w.Length);
        Assert.Equal(blade, w[1]);
        Assert.Equal("0", w[5]);
        Assert.Equal("-", w[6]);
        Assert.Equal(key, w[7]);
        Assert.True(long.Parse(w[11]) > 0, "no markup for a +3 copy");
        Assert.Contains("+3", w[12].Replace('\u0003', ' '));
    }
}
