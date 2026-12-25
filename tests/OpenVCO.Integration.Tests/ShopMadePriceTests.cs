using VoyageCentury.Core.Configuration;
using VoyageCentury.Core.Population;
using OpenVCO.Bots.Knowledge;
using OpenVCO.Client;
using OpenVCO.Protocol;
using VoyageCentury.Core.Data;
using VoyageCentury.Core.Economy;
using VoyageCentury.Core.Persistence;
using VoyageCentury.Core.Sessions;
using Xunit;

namespace OpenVCO.Integration.Tests;

/// <summary>What merchants pay for clothes and arms made of shop goods alone (ShopMadePrices).</summary>
[Collection("server")]
public sealed class ShopMadePriceTests(ServerFixture fixture, Xunit.Abstractions.ITestOutputHelper output)
{
    private const string TycoonDress = "IDName00000709";

    private List<(RecipeDefinition Recipe, long Materials)> ShopMade()
    {
        GameData data = fixture.Server!.Context.Data;
        MarketPricing pricing = MarketPricing.Of(fixture.Server.Context);
        return RecipeBook.For(fixture.Server.Settings).All
            .Where(r => ClientSession.Unstackable(r.Name) && r.Ingredients.Count > 0 && r.Ingredients.All(i => pricing.ShopSells(i.Name) && ItemCatalog.Number(i.Name, "ItemType") != 14))
            .Select(r => (r, r.Ingredients.Sum(i => (long)i.Amount * data.ShopPriceOf(i.Name)))).ToList();
    }

    /// <summary>Silver one try earns at a chance, after what a failure destroys.</summary>
    private double PerTry(RecipeBook book, RecipeDefinition r, double chance, long pays)
        => chance * pays * Math.Max(1, r.Amount) - ShopMadePrices.Used(book, r, fixture.Server!.Context.Data.ShopPriceOf, chance);

    [Client070InstallFact]
    public void Nothing_made_of_shop_goods_earns_more_an_hour_than_hunting_at_its_level()
    {
        GameData data = fixture.Server!.Context.Data;
        RecipeBook book = RecipeBook.For(fixture.Server.Settings);
        EconomyRules rules = data.Rules.Economy;
        var made = ShopMade();
        Assert.True(made.Count > 90, $"only {made.Count} recipes of shop goods");
        foreach ((RecipeDefinition r, long materials) in made)
        {
            double limit = ShopMadePrices.HourlyAt(rules, r.SkillLevel), tries = ShopMadePrices.TriesPerHour(book, r);
            int best = ShopMadePrices.BestChance(book, r);
            for (int chance = book.Chance(r, r.SkillLevel); chance <= best; chance++)
            {
                double earns = tries * PerTry(book, r, chance / 100.0, data.SellBackOf(r.Name));
                Assert.True(earns <= limit + 1, $"{data.NameOf(r.Name)} at {chance} %: {earns:N0} an hour, hunting {limit:N0}");
            }
            long half = data.PriceOf(r.Name) * (long)rules.SellBackPercent / 100;
            double p0 = book.Chance(r, r.SkillLevel) / 100.0, p1 = best / 100.0;
            output.WriteLine($"{data.NameOf(r.Name)}|{r.Category[6..]}|{r.SkillLevel}|{materials}|{half}|{data.SellBackOf(r.Name)}|{PerTry(book, r, p0, half):F0}|{PerTry(book, r, p1, half):F0}|{PerTry(book, r, p0, data.SellBackOf(r.Name)):F0}|{PerTry(book, r, p1, data.SellBackOf(r.Name)):F0}|{tries * PerTry(book, r, p1, half):F0}|{tries * PerTry(book, r, p1, data.SellBackOf(r.Name)):F0}|{limit:F0}|{best}|{book.Chance(r, r.SkillLevel)}|{ShopMadePrices.Used(book, r, data.ShopPriceOf, 0):F0}|{tries:F0}");
        }
    }

    /// <summary>Nobody pays for his work: at the recipe's own level and its usual chance a crafter at least gets his materials back.</summary>
    [Client070InstallFact]
    public void At_the_recipes_own_level_the_limit_leaves_no_loss()
    {
        GameData data = fixture.Server!.Context.Data;
        RecipeBook book = RecipeBook.For(fixture.Server.Settings);
        foreach (string item in data.ShopMadeCaps.Keys)
        {
            RecipeDefinition r = book.ByName[item];
            Assert.Equal(0, book.FailureLossPercent(r));
            double earns = PerTry(book, r, book.Chance(r, r.SkillLevel) / 100.0, data.SellBackOf(item));
            Assert.True(earns > 0, $"{data.NameOf(item)}: {earns:N0} a try");
        }
        // other crafts spoil what they did
        Assert.Equal(book.Rules.FailureLossPercent, book.FailureLossPercent(book.All.First(r => r.Category == "SKILL_SEWING" && !book.MadeOfShopGoods.Contains(r.Name))));
    }

    /// <summary>A recipe that earned no more than the limit keeps its price, so none of them turns into a loss; nor does any other article change.</summary>
    [Client070InstallFact]
    public void Only_the_recipes_that_earned_more_than_that_are_paid_less()
    {
        GameData data = fixture.Server!.Context.Data;
        RecipeBook book = RecipeBook.For(fixture.Server.Settings);
        var made = ShopMade().ToDictionary(m => m.Recipe.Name);
        Assert.NotEmpty(data.ShopMadeCaps);
        foreach (string item in data.Items.Goods.Keys)
        {
            long half = (long)data.PriceOf(item) * data.Rules.Economy.SellBackPercent / 100;
            Assert.Equal(GameData.IsCommandDrawing(item) ? Math.Min(975, half) : half, data.SellBackOf(item, fullPrice: true));
            if (!data.ShopMadeCaps.TryGetValue(item, out int cap)) { Assert.Equal(data.SellBackOf(item, fullPrice: true), data.SellBackOf(item)); continue; }
            (RecipeDefinition r, long materials) = made[item];
            Assert.True(cap < half);
            Assert.True(PerTry(book, r, ShopMadePrices.BestChance(book, r) / 100.0, half) > ShopMadePrices.Wage(data.Rules.Economy, book, r));
            Assert.True(cap >= materials / Math.Max(1, r.Amount), $"{data.NameOf(item)}: {cap} for {materials} of materials");
        }
    }

    /// <summary>Bought cloth can be sewn, a bought trade good cannot: it stays in the ship's cabin. What needs one is not limited.</summary>
    [Client070InstallFact]
    public async Task Shop_cloth_makes_a_dress_and_a_bought_trade_good_makes_nothing()
    {
        const string Laborer = "IDName00000762", Hide = "IDName00003468";
        GameData data = fixture.Server!.Context.Data;
        RecipeBook book = RecipeBook.For(fixture.Server.Settings);
        Assert.False(data.ShopMadeCaps.ContainsKey(Laborer));
        Assert.Equal(data.PriceOf(Laborer) / 2, data.SellBackOf(Laborer));
        Assert.Equal(book.Rules.FailureLossPercent, book.FailureLossPercent(book.ByName[Laborer]));
        using GameClient client = await Join("Shopmade");
        int half = data.PriceOf(TycoonDress) / 2, cap = data.ShopMadeCaps[TycoonDress];
        On("Shopmade", s =>
        {
            s.GrantSkill("SKILL_SEWING", 60); s.GrantSkill("SKILL_SPEECHCRAFT", 60);
            s.Character.UniqueSkills.Add(new UniqueSkillEntry { Key = "US_TRADE", Level = 10 });
            s.Character.Drawings.Add(book.ByName[TycoonDress].Drawing);
            string kit = RecipeBook.ToolsOf("SKILL_SEWING").First(t => book.ToolFits(t, book.ByName[TycoonDress]));
            s.GiveItem(kit, 1); s.MoveGear(ViewId.BagEquip, s.Bags[ViewId.BagEquip].First(p => p.Value.Name == kit).Key);
            s.SetMoney(1_000_000);
            return 0;
        });
        await Buy(client, "Shopmade", ViewId.TradeGoods, Hide, 1);
        await Buy(client, "Shopmade", ViewId.BagArticle, "IDName00003835", 48);
        Assert.Equal((1, 0), On("Shopmade", s => (s.Cargo.Values.Where(i => i.Name == Hide).Sum(i => i.Amount), InBag(s, Hide))));
        Assert.Equal(48, On("Shopmade", s => InBag(s, "IDName00003835")));
        string refusal = "";
        client.SystemMessageReceived += m => { if (m.Text.Contains("not enough resources")) refusal = m.Text; };
        client.Command("MakingItem " + Laborer);
        await client.PumpUntilAsync(() => refusal.Length > 0, TimeSpan.FromSeconds(10));
        Assert.Contains("Hide", refusal);

        foreach (RecipeIngredient i in book.ByName[TycoonDress].Ingredients) await Buy(client, "Shopmade", ViewId.BagArticle, i.Name, i.Amount);
        int spent = 0, failures = 0;
        client.ScriptReceived += m => { if (m.Text.StartsWith("MakingItemOK")) spent = 1; else if (m.Text.StartsWith("MakingItemFailed")) { failures++; spent = -1; } };
        while (spent != 1 && failures < 20)
        {
            spent = 0;
            client.Command("MakingItem " + TycoonDress);
            Assert.True(await client.PumpUntilAsync(() => spent != 0, TimeSpan.FromSeconds(15))); // a failure left all the cloth
        }
        Assert.Equal(1, spent);

        // the made dress brings its cloth and a wage, a bought and a found one half the price
        await Buy(client, "Shopmade", ViewId.BagEquip, TycoonDress, 1);
        On("Shopmade", s => s.GiveItem(TycoonDress, 1)); // as spoils and rewards come
        var pieces = On("Shopmade", s => s.Bags[ViewId.BagEquip].Where(p => p.Value.Name == TycoonDress).Select(p => (p.Key, p.Value.FullPrice, Pays: s.SalePrice(p.Value), Copy: s.SalePrice(p.Value.Clone()))).ToList());
        Assert.Equal(new[] { cap, half, half }, pieces.Select(p => p.Pays).Order());
        foreach (var piece in pieces)
        {
            Assert.Equal(piece.Pays, piece.Copy);
            int before = On("Shopmade", s => s.Money);
            client.Command(TextCommands.Sell(ViewId.BagEquip, ViewId.BagEquip, piece.Key, 1));
            await client.PumpUntilAsync(() => On("Shopmade", s => s.Money) != before, TimeSpan.FromSeconds(10));
            Assert.Equal(piece.Pays, On("Shopmade", s => s.Money) - before);
        }
        string json = System.Text.Json.JsonSerializer.Serialize(new ItemStack { Name = TycoonDress, FullPrice = true });
        Assert.True(System.Text.Json.JsonSerializer.Deserialize<ItemStack>(json)!.FullPrice);
    }

    /// <summary>Handing a home-made piece to a friend does not turn it into a full-price one; a found piece stays one.</summary>
    [Client070InstallFact]
    public async Task A_gift_between_players_does_not_change_what_a_shop_pays()
    {
        using GameClient a = await Join("Capgiver"), b = await Join("Captaker");
        GameData data = fixture.Server!.Context.Data;
        foreach (bool full in new[] { false, true })
        {
            var copy = new ItemStack { Name = TycoonDress, Photo = data.PhotoOf(TycoonDress), FullPrice = full };
            var receive = typeof(ClientSession).GetMethod("ReceiveIntoBag", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)!;
            On("Captaker", s => receive.Invoke(s, [copy.Name, copy.Photo, 1, "(traded item)", copy]));
        }
        Assert.Equal(new[] { false, true }, On("Captaker", s => s.Bags[ViewId.BagEquip].Values.Where(i => i.Name == TycoonDress).Select(i => i.FullPrice).Order().ToArray()));
    }

    private static int InBag(ClientSession s, string item) => s.Items.Values.Concat(s.Bags[ViewId.BagArticle].Values).Where(i => i.Name == item).Sum(i => i.Amount);

    private T On<T>(string name, Func<ClientSession, T> f) { var w = fixture.Server!.Context.World; lock (w.Sync) return f(w.Sessions.First(s => s.Name == name)); }

    private async Task<GameClient> Join(string name)
    {
        var client = new GameClient(new GameClientOptions { Host = "127.0.0.1", ListPort = fixture.Server!.ListPort, Account = name.ToLowerInvariant(), Password = "secret", DrawsItemModels = true });
        await client.JoinAsync(name);
        await client.PumpUntilAsync(() => client.World.Self.MoveCount > 0, TimeSpan.FromSeconds(15));
        return client;
    }

    private async Task Buy(GameClient client, string who, int view, string item, int amount)
    {
        On(who, s => { s.OpenShop(new() { [view] = [item] }); return 0; });
        int before = On(who, s => s.Money);
        client.BuyItem(view, 1, amount);
        Assert.True(await client.PumpUntilAsync(() => On(who, s => s.Money) < before, TimeSpan.FromSeconds(10)), $"{item} not bought");
    }

    /// <summary>Booths and the auction house are no way round it: a bot pays what a merchant pays for a made piece and not one silver
    /// more, whatever its crafted bonus or the market price an older server saved, and asks the full price for its own.</summary>
    [Client070InstallFact]
    public void Bots_pay_for_a_made_piece_what_a_merchant_pays_and_no_more()
    {
        var context = fixture.Server!.Context;
        GameData data = context.Data;
        MarketPricing pricing = MarketPricing.Of(context);
        MarketLedger ledger = MarketLedger.Of(context);
        PopulationSettings population = context.Settings.Population;
        (bool enabled, double demand) = (population.Enabled, population.StallDemand);
        var rebase = typeof(MarketLedger).GetMethod("Rebase", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!;
        lock (context.World.Sync)
            try
            {
                (population.Enabled, population.StallDemand) = (true, 1);
                Assert.NotEmpty(data.ShopMadeCaps);
                foreach ((string item, int cap) in data.ShopMadeCaps)
                {
                    long price = data.PriceOf(item);
                    var fine = new ItemStack { Name = item, Amount = 1, Bonus = new() { ["AddDF"] = 500, ["AddAT"] = 500 } };
                    Assert.True(pricing.BotMayPay(item, cap, price), $"{item}: a bot refuses the merchant's {cap}");
                    Assert.False(pricing.BotMayPay(item, cap + 1, price * 3));
                    Assert.Equal(cap, StallVisits.HighestPrice(context, new ItemStack { Name = item, Amount = 1 }));
                    Assert.Equal(cap, StallVisits.HighestPrice(context, fine));
                    var state = new MarketItemState { Price = price * 2.0, Reference = price, Updated = 5 };
                    rebase.Invoke(ledger, [item, state]);
                    Assert.InRange(state.Price, 1, cap);
                    foreach (TraderKind kind in Enum.GetValues<TraderKind>())
                    {
                        Assert.InRange(ledger.BotBid(item, kind, fine), 1, cap);
                        Assert.True(ledger.BotAsk(item, kind, 0, true, 7 * 86400) >= price);
                    }
                    Assert.InRange(BountyDirectory.Of(context).OrderSilver(item, 1), 1, cap);
                }
            }
            finally
            {
                (population.Enabled, population.StallDemand) = (enabled, demand);
            }
    }
}
