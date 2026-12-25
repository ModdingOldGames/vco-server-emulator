using OpenVCO.Bots.Knowledge;
using OpenVCO.Client;
using OpenVCO.Protocol;
using VoyageCentury.Core.Data;
using VoyageCentury.Core.Economy;
using VoyageCentury.Core.Persistence;
using VoyageCentury.Core.Population;
using VoyageCentury.Core.Sessions;
using Xunit;

namespace OpenVCO.Integration.Tests;

/// <summary>What shops pay for command weapon drawings (EconomyRules.CommandDrawingSellBack).</summary>
[Collection("server")]
public sealed class CommandDrawingPriceTests(ServerFixture fixture, Xunit.Abstractions.ITestOutputHelper output)
{
    [ClientInstallFact]
    public void A_shop_pays_the_level_1_price_for_every_command_weapon_drawing()
    {
        var context = fixture.Server!.Context;
        MarketPricing pricing = MarketPricing.Of(context);
        for (int level = 1; level <= 10; level++)
            foreach (string drawing in SeaWorld.CaptainDrawings(level))
            {
                if (!context.Data.Items.Goods.TryGetValue(drawing, out var goods)) continue;
                Assert.Equal(975, context.Data.SellBackOf(drawing));
                Assert.Equal(975, pricing.NpcBuyBack(drawing));
                Assert.Equal(goods.Price, context.Data.PriceOf(drawing)); // the price itself stays
                Assert.True(level == 1 || goods.Price > 1950);
            }
        // the neighbours in the list and other articles are paid as before
        foreach (string other in new[] { "IDName_XDJ001049", "IDName_XZB000010" })
            Assert.Equal(context.Data.PriceOf(other) / 2, context.Data.SellBackOf(other));
    }

    private static IEnumerable<string> Drawings => Enumerable.Range(1, 10).SelectMany(level => SeaWorld.CaptainDrawings(level));

    private const long Worth = 1950;

    /// <summary>Bots pay at most the level 1 price for any of the 40, and ask the full price for one of their own: nobody gains by
    /// buying from one and selling to another, or to a shop.</summary>
    [ClientInstallFact]
    public void Bots_pay_little_for_a_command_weapon_drawing_and_never_give_one_away()
    {
        var context = fixture.Server!.Context;
        MarketPricing pricing = MarketPricing.Of(context);
        MarketLedger ledger = MarketLedger.Of(context);
        Assert.Equal(40, Drawings.Distinct().Count());
        lock (context.World.Sync)
            foreach (string drawing in Drawings)
            {
                long price = context.Data.PriceOf(drawing);
                Assert.Equal(Worth, pricing.Reference(drawing));
                Assert.True(pricing.BotMayPay(drawing, Worth, price));
                Assert.False(pricing.BotMayPay(drawing, Worth + 1, price * 3));
                foreach (TraderKind kind in Enum.GetValues<TraderKind>())
                {
                    Assert.InRange(ledger.BotBid(drawing, kind), 1, Worth);
                    // the most hurried seller, after a week without a buyer
                    long ask = ledger.BotAsk(drawing, kind, 0, true, 7 * 86400);
                    Assert.True(ask >= price && ask >= Worth, $"{drawing}: a bot asks {ask}, the article costs {price}");
                }
            }
        // the full bots at a booth know only the base price
        Assert.True(MarketPriceRules.MayPayForDrawing("IDName_XDJ001048", "Drawing", 1_800_000, Worth));
        Assert.False(MarketPriceRules.MayPayForDrawing("IDName_XDJ001048", "Drawing", 1_800_000, Worth + 1));
        Assert.True(MarketPriceRules.MayPayForDrawing("IDName_XDJ000001", "Drawing", 1_800_000, 900_000));
        Assert.False(MarketPriceRules.MayPayForDrawing("IDName_XDJ000001", "Drawing", 1_800_000, 900_001));
        Assert.True(MarketPriceRules.MayPayForDrawing("IDName00003406", "Tool", 80, 1_000_000)); // not this rule's business
        Assert.Equal(MarketPriceRules.CommandDrawingWorth, pricing.Reference("IDName_XDJ001048"));
    }

    /// <summary>Every other drawing no shop sells: a bot pays no more than a shop, and asks the full price.</summary>
    [Client070InstallFact]
    public void Bots_pay_no_more_than_a_shop_for_any_drawing_no_shop_sells()
    {
        var context = fixture.Server!.Context;
        MarketPricing pricing = MarketPricing.Of(context);
        MarketLedger ledger = MarketLedger.Of(context);
        RecipeBook book = RecipeBook.For(context.Settings);
        var spoils = context.Data.Items.Goods.Keys.Where(k => book.IsDrawing(k) && !pricing.ShopSells(k)).ToList();
        Assert.True(spoils.Count > 40, $"only {spoils.Count} drawings no shop sells");
        lock (context.World.Sync)
            foreach (string drawing in spoils)
            {
                long price = context.Data.PriceOf(drawing), shop = pricing.NpcBuyBack(drawing), most = Math.Max(shop, Worth);
                Assert.True(pricing.CappedDrawing(drawing));
                Assert.InRange(pricing.Cap(drawing), 1, most);
                Assert.False(pricing.BotMayPay(drawing, most + 1, price * 3));
                foreach (TraderKind kind in Enum.GetValues<TraderKind>())
                {
                    Assert.InRange(ledger.BotBid(drawing, kind), 1, most);
                    long ask = ledger.BotAsk(drawing, kind, 0, true, 7 * 86400);
                    Assert.True(ask >= price && ask >= shop && ask >= pricing.Cap(drawing), $"{context.Data.NameOf(drawing)}: a bot asks {ask}, the article costs {price}, a shop pays {shop}");
                }
            }
        // one a shop sells keeps the ordinary rules
        string sold = context.Data.Items.Goods.Keys.First(k => book.IsDrawing(k) && pricing.ShopSells(k));
        Assert.False(pricing.CappedDrawing(sold));
        Assert.Equal(context.Data.PriceOf(sold), pricing.Reference(sold));
        foreach (string dear in spoils.OrderByDescending(k => pricing.Cap(k)).Take(12))
            output.WriteLine($"{context.Data.NameOf(dear)} ({dear}): price {context.Data.PriceOf(dear)}, shop {pricing.NpcBuyBack(dear)}, bots at most {pricing.Cap(dear)}");
        output.WriteLine($"{spoils.Count} drawings no shop sells");
    }

    [ClientInstallFact]
    public async Task The_booth_price_box_names_the_new_value()
    {
        var context = fixture.Server!.Context;
        const string account = "drawingbooth";
        using var client = new GameClient(new GameClientOptions { Host = "127.0.0.1", ListPort = fixture.Server!.ListPort, Account = account, Password = "secret" });
        await client.JoinAsync(account);
        ClientSession? session = null;
        Assert.True(await client.PumpUntilAsync(() =>
        {
            lock (context.World.Sync) session = context.World.Sessions.LastOrDefault(s => s.InWorld && s.Name.Equals(account, StringComparison.OrdinalIgnoreCase));
            return session != null && client.World.Views.Count > 0;
        }, TimeSpan.FromSeconds(10)), "not in the world");
        string answer = "";
        client.ScriptReceived += message => { if (message.Text.StartsWith("BoothPrice")) answer = message.Text; };
        string drawing = SeaWorld.CaptainDrawings(10)[0];
        PopulationSettings population = context.Settings.Population;
        (bool enabled, double demand) = (population.Enabled, population.StallDemand);
        (population.Enabled, population.StallDemand) = (true, 1);
        try
        {
            int view, slot;
            lock (context.World.Sync)
            {
                Assert.True(session!.GiveItem(drawing, 1));
                (view, slot) = (ViewId.BagItems, session.Items.Single(i => i.Value.Name == drawing).Key);
            }
            client.Command($"BoothPrice {view} {slot}");
            Assert.True(await client.PumpUntilAsync(() => answer.Length > 0, TimeSpan.FromSeconds(10)), "no answer");
            Assert.Equal($"BoothPrice {view} {slot} {Worth}", answer);
        }
        finally
        {
            (population.Enabled, population.StallDemand) = (enabled, demand);
        }
    }

    private sealed class Sellers : IMarketParticipants
    {
        public bool IsBot(string name) => name.StartsWith("bot", StringComparison.Ordinal);
        public (double Units, double AverageBid) Demand(string item, double price) => (1000, price);
        public IEnumerable<string> Interests() => [];
        public (TraderKind Kind, double Roll, bool NeedsSilver)? Seller(string name) => IsBot(name) ? (TraderKind.Balanced, 0, true) : null;
    }

    /// <summary>A server that ran with the old prices: the saved market price comes down, a bot's running lot is not cut to the new
    /// value, and demand does not lift the price again.</summary>
    [ClientInstallFact]
    public void A_saved_market_and_running_lots_with_the_old_prices_bring_nobody_a_gain()
    {
        var context = fixture.Server!.Context;
        MarketLedger ledger = MarketLedger.Of(context);
        string drawing = SeaWorld.CaptainDrawings(10)[1];
        long price = context.Data.PriceOf(drawing);
        var rebase = typeof(MarketLedger).GetMethod("Rebase", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!;
        foreach (long reference in new[] { 0, price })
            foreach (double saved in new[] { price * 0.35, price, price * 3.0 })
            {
                var state = new MarketItemState { Price = saved, Reference = reference, Updated = 5 };
                rebase.Invoke(ledger, [drawing, state]);
                Assert.InRange(state.Price, 975, Worth);
            }

        Systems070Directory house = Systems070Directory.Of(context);
        (Func<long> clock, IMarketParticipants? participants) = (ledger.Clock, ledger.Participants);
        long now = OpenVCO.Protocol.GameClock.UnixSeconds;
        var lots = new List<AuctionLot>();
        lock (context.World.Sync)
            try
            {
                (ledger.Clock, ledger.Participants) = (() => now, new Sellers());
                lots.Add(house.List("botdrawing1", drawing, 0, 1, price * 2, save: false));
                lots.Add(house.List("botdrawing2", drawing, 0, 1, price / 2, save: false)); // the old floor
                for (int step = 0; step < 72 * 6; step++) { now += 600; ledger.Tick(now); }
                Assert.InRange(lots[0].Price, price, price * 2);
                Assert.Equal(price / 2, lots[1].Price);
                Assert.InRange(ledger.PriceOf(drawing), 975, Worth);
            }
            finally
            {
                foreach (AuctionLot lot in lots) house.Remove(lot);
                (ledger.Clock, ledger.Participants) = (clock, participants);
            }
    }
}
