using OpenVCO.Client;
using OpenVCO.Protocol;
using VoyageCentury.Core.Data;
using VoyageCentury.Core.Economy;
using VoyageCentury.Core.Hosting;
using VoyageCentury.Core.Persistence;
using VoyageCentury.Core.Population;
using VoyageCentury.Core.Protocol;
using VoyageCentury.Core.Sessions;
using Xunit;

namespace OpenVCO.Integration.Tests;

/// <summary>
/// Found high-level weapons and clothes bring a tenth of the normal piece's price (owner's decision 2026-12-26, as in BBO), at
/// least a full repair and never more than before. Made, bought and older pieces keep their price; bots pay no more than a shop.
/// </summary>
[Collection("server")]
public sealed class FoundGearTests(ServerFixture fixture)
{
    private const string Axe = "IDName00000462"; // High-Level Panheaded Axe, from the Gorilla
    private static readonly TimeSpan Wait = TimeSpan.FromSeconds(10);

    private ServerContext Context => fixture.Server!.Context;

    private ClientSession? Find(string name)
    {
        lock (Context.World.Sync) return Context.World.Sessions.LastOrDefault(s => s.InWorld && s.Name == name);
    }

    private T On<T>(string name, Func<ClientSession, T> action)
    {
        lock (Context.World.Sync) return action(Find(name)!);
    }

    private async Task<GameClient> JoinAsync(string account)
    {
        var client = new GameClient(new GameClientOptions { Host = "127.0.0.1", ListPort = fixture.Server!.ListPort, Account = account, Password = "secret", DrawsItemModels = true });
        await client.JoinAsync(account);
        Assert.True(await client.PumpUntilAsync(() => client.World.Self.MoveCount > 0 && client.World.View(ViewId.BagEquip) != null && Find(account) != null, Wait), "not in the world");
        return client;
    }

    private static List<ItemStack> Axes(ClientSession s) => s.Bags[ViewId.BagEquip].Values.Where(i => i.Name == Axe).ToList();

    private static int SlotOf(ClientSession s, bool found) => s.Bags[ViewId.BagEquip].Single(p => p.Value.Name == Axe && p.Value.Found == found).Key;

    /// <summary>A piece as an older save has it (no mark), or one a crafter made.</summary>
    private static ItemStack Put(ClientSession s, bool fullPrice)
    {
        int slot = Enumerable.Range(1, s.BagCapacity).First(i => !s.Bags[ViewId.BagEquip].ContainsKey(i));
        return s.Bags[ViewId.BagEquip][slot] = new ItemStack { Name = Axe, Photo = s.Context.Data.PhotoOf(Axe), Amount = 1, FullPrice = fullPrice };
    }

    private int FullRepair(string name) => ItemCatalog.Number(name, "DFGMax") * ShipCatalog.Load(Context.Settings).Rules.RepairPricePerPoint;

    [Fact]
    public void A_shop_pays_a_tenth_at_least_a_repair_and_never_more_than_before()
    {
        Assert.Equal(59, FoundGoods.GearNames.Count);
        Assert.All(FoundGoods.GearNames, name =>
        {
            Assert.True(ClientSession.Unstackable(name), name);
            int before = Context.Data.SellBackOf(name, fullPrice: true), normal = FoundGoods.NormalPriceOf(name), pays = FoundGoods.PriceOf(name);
            Assert.InRange(normal, 1, Context.Data.PriceOf(name));
            Assert.True(pays == Math.Min(before, Math.Max(normal * FoundGoods.GearPercent / 100, FullRepair(name))), $"{Context.Data.NameOf(name)}: {pays}");
        });
        Assert.Equal(58_500, FoundGoods.PriceOf(Axe));
    }

    /// <summary>No level range where mending a find costs more than it brings, unless it did so before (the very first weapons).</summary>
    [Fact]
    public void Every_dropped_piece_is_worth_its_repair()
    {
        var dropped = GameplayData.For(Context.Settings).LootTables.Values.SelectMany(l => l).Select(d => d.Item).Where(FoundGoods.IsGear).Distinct().ToList();
        Assert.Equal(49, dropped.Count);
        var dear = dropped.Where(name => FoundGoods.PriceOf(name) < FullRepair(name)).ToList();
        Assert.Equal(3, dear.Count);
        Assert.All(dear, name => Assert.Equal(Context.Data.SellBackOf(name, fullPrice: true), FoundGoods.PriceOf(name)));
    }

    /// <summary>Every high-level weapon or piece of clothing that a monster drops is on the list.</summary>
    [Fact]
    public void No_dropped_high_level_piece_is_forgotten()
    {
        var missing = GameplayData.For(Context.Settings).LootTables.Values.SelectMany(l => l).Select(d => d.Item).Distinct()
            .Where(name => Context.Data.NameOf(name).StartsWith("High-level ", StringComparison.OrdinalIgnoreCase) && ItemQuality.BonusStat(name).Length > 0 && !FoundGoods.IsGear(name))
            .Select(Context.Data.NameOf).ToList();
        Assert.Empty(missing);
    }

    [Fact]
    public void Nothing_can_be_bought_cheaper_than_it_sells()
    {
        PopulationSettings population = Context.Settings.Population;
        (bool enabled, double demand) = (population.Enabled, population.StallDemand);
        lock (Context.World.Sync)
            try
            {
                (population.Enabled, population.StallDemand) = (true, 1);
                Assert.All(FoundGoods.GearNames, name =>
                {
                    int pays = FoundGoods.PriceOf(name);
                    // a bot never pays more for a find than a shop, at a booth and in the auction house
                    Assert.InRange(StallVisits.HighestPrice(Context, new ItemStack { Name = name, Found = true }), 1, pays);
                    Assert.True(FoundGoods.BotMayPay(name, true, pays) && !FoundGoods.BotMayPay(name, true, pays + 1) && FoundGoods.BotMayPay(name, false, pays + 1));
                    // what a shop asks, and the least a bot asks, is never under what a shop pays for a find
                    Assert.True(Context.Data.ShopPriceOf(name) >= pays, name);
                    Assert.True(Context.Data.SellBackOf(name, fullPrice: true) >= pays, name);
                });
            }
            finally
            {
                (population.Enabled, population.StallDemand) = (enabled, demand);
            }
    }

    [Fact]
    public async Task Finds_are_marked_and_made_or_older_pieces_keep_their_price()
    {
        using GameClient client = await JoinAsync("gearfind");
        On("gearfind", s =>
        {
            int before = Context.Data.SellBackOf(Axe, fullPrice: true), made = Math.Max(1, Context.Data.SellBackOf(Axe));
            Assert.Equal(585_000, before);
            Assert.Equal(before, s.SalePrice(Put(s, fullPrice: true)));
            Assert.Equal(made, s.SalePrice(Put(s, fullPrice: false)));
            Assert.True(s.GiveItem(Axe, 1));
            ItemStack found = Assert.Single(Axes(s), i => i.Found);
            Assert.Equal(58_500, s.SalePrice(found));
            found.Wear = 100; // worn, it is still a find
            Assert.Equal(58_500, s.SalePrice(found));
            PropertyBag shown = ClientSession.ItemProperties(found, 1);
            Assert.Equal((58_500, 2), (Convert.ToInt32(shown["CostIn"]), Convert.ToInt32(shown["IsOk"])));
            Assert.All(Axes(s).Where(i => !i.Found), i => Assert.False(ClientSession.ItemProperties(i, 1).ContainsKey("CostIn")));
            return 0;
        });
    }

    [Fact]
    public async Task The_mark_goes_along_through_mail_and_trade_worn_or_not()
    {
        using GameClient a = await JoinAsync("gearway");
        using GameClient b = await JoinAsync("gearwayb");
        On("gearway", s =>
        {
            Assert.True(s.GiveItem(Axe, 1));
            Put(s, fullPrice: true);
            s.OpenWarehouse(0);
            s.OnWarehouseSelect(ViewId.BagEquip, 0, SlotOf(s, true));
            int box = s.Character.Warehouse.Single(p => p.Value.Name == Axe).Key;
            Assert.True(s.Character.Warehouse[box].Found);
            s.WarehouseTake(box, int.MaxValue);
            s.CloseWarehouse();
            s.SendParcel(ViewId.BagEquip, SlotOf(s, true), 1, "gearwayb", "");
            Assert.False(Assert.Single(Axes(s)).Found);
            return 0;
        });
        On("gearwayb", s =>
        {
            s.TakeParcel(1, 1);
            Assert.True(Assert.Single(Axes(s)).Found);
            Axes(s)[0].Wear = 7;
            ClientSession other = Find("gearway")!;
            (float x, float z) = other.Mover!.Now();
            s.TeleportTo(x, z);
            other.RequestTrade(s);
            s.RequestTrade(other);
            Assert.True(other.Trading, "no trade");
            s.OfferTradeItem(ViewId.BagEquip, SlotOf(s, true), 1);
            other.OfferTradeItem(ViewId.BagEquip, SlotOf(other, false), 1);
            other.SetTradeReady(true);
            s.SetTradeReady(true);
            other.ConfirmTrade();
            s.ConfirmTrade();
            Assert.Equal((true, 7), (Assert.Single(Axes(other)).Found, Axes(other)[0].Wear));
            Assert.Equal((false, true), (Assert.Single(Axes(s)).Found, Axes(s)[0].FullPrice)); // an older piece stays one
            return 0;
        });
    }

    [Fact]
    public async Task A_booth_names_the_price_and_buying_there_does_not_wash_the_mark_off()
    {
        using GameClient owner = await JoinAsync("gearbooth");
        using GameClient guest = await JoinAsync("gearguest");
        int sale = On("gearbooth", s =>
        {
            Assert.True(s.GiveItem(Axe, 1));
            s.StallSell(ViewId.BagEquip, SlotOf(s, true), 1, 70_000);
            s.StartStall(0, "axe");
            Assert.True(s.StallOpen);
            return s.StallOffers.Single().Slot;
        });
        On("gearguest", s =>
        {
            s.SetMoney(100_000);
            s.OnPlayerClicked(Find("gearbooth")!, 0);
            return 0;
        });
        Assert.True(await guest.PumpUntilAsync(() => guest.World.View(ViewId.Booth)?.Items.Count == 1, Wait), "no booth");
        var shown = guest.World.View(ViewId.Booth)!.Items.Values.Single();
        Assert.Equal((58_500, 2), (Convert.ToInt32(shown["CostIn"]), Convert.ToInt32(shown["IsOk"])));
        On("gearguest", s =>
        {
            s.BuyFromStall(sale, 1);
            Assert.True(Assert.Single(Axes(s)).Found);
            return 0;
        });
        On("gearbooth", s => { s.StopStall(); return 0; });
    }

    [Fact]
    public void A_bot_marks_loot_only_and_keeps_the_mark_when_it_wears_it()
    {
        var progress = new RecordProgress(Context.Data, v070: true);
        var record = new CharacterRecord { Name = "gearbot" };
        progress.EnsureBags(record);
        Assert.True(progress.AddItem(record, Axe, 1)); // made or bought
        Assert.False(record.Items!.Values.Single().Found);
        Assert.True(progress.AddItem(record, Axe, 1, FoundGoods.Is(Axe))); // looted
        Assert.Single(record.Items.Values, i => i.Found);
    }
}
