using System.Text.Json;
using OpenVCO.Client;
using OpenVCO.Protocol;
using VoyageCentury.Core.Data;
using VoyageCentury.Core.Hosting;
using VoyageCentury.Core.Persistence;
using VoyageCentury.Core.Population;
using VoyageCentury.Core.Sessions;
using Xunit;

namespace OpenVCO.Integration.Tests;

/// <summary>
/// Half the list price for looted Wool, Pilose Antler, Hide, Rhinoceros Horn and Beer (owner's decision 2026-12-26). The mark
/// goes wherever the piece goes, the marked never mix with others, older saves keep the full price, and everybody sees the
/// Trader's price before a deal.
/// </summary>
[Collection("server")]
public sealed class FoundGoodsTests(ServerFixture fixture)
{
    private const string Wool = FoundGoods.Wool, Antler = "IDName00003480";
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

    private async Task<GameClient> JoinAsync(string account, bool openVco = true)
    {
        var client = new GameClient(new GameClientOptions { Host = "127.0.0.1", ListPort = fixture.Server!.ListPort, Account = account, Password = "secret", DrawsItemModels = openVco });
        await client.JoinAsync(account);
        Assert.True(await client.PumpUntilAsync(() => client.World.Self.MoveCount > 0 && client.World.View(ViewId.BagItems) != null && Find(account) != null, Wait), "not in the world");
        return client;
    }

    /// <summary>A stack as an older save has it: no mark.</summary>
    private static int PutOld(ClientSession s, int amount)
    {
        int slot = Enumerable.Range(1, s.BagCapacity).First(i => !s.Items.ContainsKey(i));
        s.Items[slot] = new ItemStack { Name = Wool, Photo = s.Context.Data.PhotoOf(Wool), Amount = amount };
        return slot;
    }

    private static int SlotOf(ClientSession s, bool found) => s.Items.Single(p => p.Value.Name == Wool && p.Value.Found == found).Key;

    /// <summary>Pieces in the bag: found, not found.</summary>
    private static (int Found, int Full) Bag(ClientSession s)
        => (s.Items.Values.Where(i => i.Name == Wool && i.Found).Sum(i => i.Amount), s.Items.Values.Where(i => i.Name == Wool && !i.Found).Sum(i => i.Amount));

    private static void OpenTrader(ClientSession s)
        => s.OpenShop(s.Context.Data.Npcs.Values.First(n => n.Scene / 1000 == 1024 && n.Shop?.ContainsKey(ViewId.TradeGoods) == true).Shop!);

    [Fact]
    public void A_found_piece_brings_half_the_list_price()
    {
        Assert.Equal(5, FoundGoods.Names.Count);
        Assert.All(FoundGoods.Names, name =>
        {
            Assert.True(RecordProgress.IsGoods(name));
            Assert.Equal(Context.Data.PriceOf(name), FoundGoods.ListPriceOf(name));
        });
        Assert.Equal([58, 96, 123, 188, 217], FoundGoods.Names.Select(FoundGoods.PriceOf).Order());
        Assert.Equal(0, FoundGoods.PriceOf("IDName00000266")); // Coffee grows on farms: untouched
    }

    [Fact]
    public async Task Loot_is_marked_and_kept_apart_and_the_trader_pays_each_its_price()
    {
        using GameClient client = await JoinAsync("foundsell");
        On("foundsell", s =>
        {
            int old = PutOld(s, 5);
            Assert.True(s.GiveItem(Wool, 3));
            Assert.True(s.GiveItem(Wool, 4));
            Assert.Equal((7, 5), Bag(s));
            Assert.Equal(2, s.Items.Values.Count(i => i.Name == Wool));
            int found = SlotOf(s, true);
            Assert.True(s.MoveBagItem(ViewId.BagItems, found, old, Wool)); // dropped onto the other stack they change places
            Assert.Equal((7, 5), Bag(s));
            OpenTrader(s);
            Assert.Equal(96, s.SalePrice(s.Items[SlotOf(s, true)]));
            Assert.Equal(s.SalePrice(Wool), s.SalePrice(s.Items[SlotOf(s, false)]));
            Assert.True(s.SalePrice(Wool) > 96);
            Assert.Equal(188, s.SalePrice(new ItemStack { Name = Antler, Found = true }));
            s.SetMoney(0);
            s.SellToShop(ViewId.TradeGoods, ViewId.BagItems, SlotOf(s, true), 7);
            Assert.Equal((7 * 96, (0, 5)), (s.Money, Bag(s)));
            int full = s.SalePrice(Wool);
            s.SellToShop(ViewId.TradeGoods, ViewId.BagItems, SlotOf(s, false), 5);
            Assert.Equal((7 * 96 + 5 * full, (0, 0)), (s.Money, Bag(s)));

            // a task takes the found pieces first
            PutOld(s, 5);
            Assert.True(s.GiveItem(Wool, 3));
            s.TakeOwned(Wool, 4, "(test)");
            Assert.Equal((0, 4), Bag(s));
            return 0;
        });
    }

    [Fact]
    public async Task The_mark_survives_warehouse_cabin_mail_and_trade()
    {
        using GameClient a = await JoinAsync("foundway");
        using GameClient b = await JoinAsync("foundwayb");
        On("foundway", s =>
        {
            PutOld(s, 5);
            Assert.True(s.GiveItem(Wool, 3));
            s.OpenWarehouse(0);
            s.OnWarehouseSelect(ViewId.BagItems, 0, SlotOf(s, true));
            s.OnWarehouseSelect(ViewId.BagItems, 0, SlotOf(s, false));
            Assert.Equal((0, 0), Bag(s));
            Assert.Equal([(3, true), (5, false)], s.Character.Warehouse.Values.Where(i => i.Name == Wool).Select(i => (i.Amount, i.Found)).Order());
            foreach (int box in s.Character.Warehouse.Where(p => p.Value.Name == Wool).Select(p => p.Key).ToList()) s.WarehouseTake(box, int.MaxValue);
            s.CloseWarehouse();
            Assert.Equal((3, 5), Bag(s));

            // out of the cabin, where the original client's Trader window puts them
            NpcDefinition docker = Context.Data.Npcs.Values.First(n => n.Scene == s.Scene && n.Options.Any(o => o.Action == DialogueAction.Sail));
            s.TeleportTo(docker.X, docker.Z);
            s.Cargo[1] = new ItemStack { Name = Wool, Amount = 2, Found = true };
            Assert.True(s.TakeFromCabin(ViewId.Cargo, 1));
            Assert.Equal((5, 5), Bag(s));

            s.SendParcel(ViewId.BagItems, SlotOf(s, true), 2, "foundwayb", "");
            s.SendParcel(ViewId.BagItems, SlotOf(s, false), 1, "foundwayb", "");
            Assert.Equal((3, 4), Bag(s));
            return 0;
        });
        On("foundwayb", s =>
        {
            s.TakeParcel(1, 1);
            s.TakeParcel(1, 1);
            Assert.Equal((2, 1), Bag(s));
            ClientSession giver = Find("foundway")!;
            (float x, float z) = giver.Mover!.Now();
            s.TeleportTo(x, z);
            giver.RequestTrade(s);
            s.RequestTrade(giver);
            Assert.True(giver.Trading, "no trade");
            giver.OfferTradeItem(ViewId.BagItems, SlotOf(giver, true), 3);
            giver.OfferTradeItem(ViewId.BagItems, SlotOf(giver, false), 4);
            giver.SetTradeReady(true);
            s.SetTradeReady(true);
            giver.ConfirmTrade();
            s.ConfirmTrade();
            Assert.Equal(((5, 5), (0, 0)), (Bag(s), Bag(giver)));
            return 0;
        });
    }

    [Fact]
    public async Task A_booth_shows_the_traders_price_and_buying_there_does_not_wash_the_mark_off()
    {
        using GameClient owner = await JoinAsync("foundbooth");
        using GameClient guest = await JoinAsync("foundguest");
        On("foundbooth", s =>
        {
            Assert.True(s.GiveItem(Wool, 4));
            s.StallSell(ViewId.BagItems, SlotOf(s, true), 4, 150);
            s.CheckStallBuy(9, Wool);
            s.StallBuy(9, 10, 80);
            s.SetMoney(10_000);
            s.StartStall(0, "wool");
            Assert.True(s.StallOpen);
            Assert.Single(s.StallWants); // Wool may stand on a purchase list
            return 0;
        });
        int sale = On("foundbooth", s => s.StallOffers.Single().Slot);
        On("foundguest", s =>
        {
            s.SetMoney(10_000);
            PutOld(s, 6);
            s.OnPlayerClicked(Find("foundbooth")!, 0);
            return 0;
        });
        Assert.True(await guest.PumpUntilAsync(() => guest.World.View(ViewId.Booth)?.Items.Count == 2, Wait), "no booth");
        foreach (var shown in guest.World.View(ViewId.Booth)!.Items.Values)
            Assert.Equal((96, 0), (Convert.ToInt32(shown["CostIn"]), Convert.ToInt32(shown["IsOk"])));
        On("foundguest", s =>
        {
            s.BuyFromStall(sale, 3);
            Assert.Equal((3, 6), Bag(s));
            s.SellToStall(ViewId.BagItems, SlotOf(s, true), 2);
            return 0;
        });
        Assert.Equal((3, 0), On("foundbooth", Bag)); // 1 left of its own and 2 bought: all found
        On("foundbooth", s => { s.StopStall(); return 0; });
        // the guest's old stack shows the full price
        Assert.True(await guest.PumpUntilAsync(() => guest.World.View(ViewId.BagItems)!.Items.Values.Any(i => i.TryGetValue("IsOk", out object? ok) && Convert.ToInt32(ok) == 0
            && Convert.ToInt32(i["CostIn"]) == 96), Wait), "the bag does not name the price");
    }

    [Fact]
    public async Task A_listed_stack_cannot_be_swapped_for_a_found_one()
    {
        using GameClient owner = await JoinAsync("foundswap");
        On("foundswap", s =>
        {
            int slot = PutOld(s, 4);
            s.StallSell(ViewId.BagItems, slot, 4, 150);
            s.Items[slot] = new ItemStack { Name = Wool, Amount = 4, Found = true };
            s.StartStall(0, "swap");
            Assert.False(s.StallOpen && s.StallOffers.Count > 0, "the booth still offers the full-price stack");
            return 0;
        });
    }

    [Fact]
    public async Task The_auction_house_keeps_the_mark_for_buyer_and_seller()
    {
        using GameClient seller = await JoinAsync("foundlot");
        using GameClient buyer = await JoinAsync("foundlotb");
        On("foundlot", s =>
        {
            Assert.True(s.GiveItem(Wool, 6));
            s.AuctionCommand("AskPostSellOpen", []);
            s.AuctionCommand("AskPostSellPut", [ViewId.BagItems.ToString(), SlotOf(s, true).ToString()]);
            s.AuctionCommand("AskPostSellSell", ["1", "90", "24"]);
            Assert.Equal((0, 0), Bag(s));
            return 0;
        });
        AuctionLot lot = Systems070Directory.Of(Context).Lots.Single(l => l.Seller == "foundlot");
        Assert.True(lot.Found);
        Assert.True(JsonSerializer.Deserialize<AuctionLot>(JsonSerializer.Serialize(lot))!.Copy(1).Found);
        On("foundlotb", s =>
        {
            s.SetMoney(10_000);
            PutOld(s, 5);
            s.AuctionCommand("AskPostSellOpen", []);
            s.AuctionCommand("AskPostSellSearch", ["0", "Wool"]);
            return 0;
        });
        Assert.True(await buyer.PumpUntilAsync(() => buyer.World.View(39)?.Items.Values.Any(i => Convert.ToString(i["Name"]) == Wool) == true, Wait), "the lot is not listed");
        var row = buyer.World.View(39)!.Items.First(p => Convert.ToString(p.Value["Name"]) == Wool);
        Assert.Equal((96, 0), (Convert.ToInt32(row.Value["CostIn"]), Convert.ToInt32(row.Value["IsOk"])));
        On("foundlotb", s =>
        {
            s.AuctionCommand("AskPostSellBuy", [row.Key.ToString(), "2"]);
            Assert.Equal((2, 5), Bag(s));
            return 0;
        });
        On("foundlot", s =>
        {
            s.AuctionCommand("AskPostSellPageSell", []);
            s.AuctionCommand("AskPostSellUnSell", ["1"]);
            Assert.Equal((4, 0), Bag(s));
            return 0;
        });
    }

    [Fact]
    public async Task The_original_clients_cabin_keeps_the_two_kinds_apart()
    {
        using GameClient client = await JoinAsync("found070", openVco: false);
        On("found070", s =>
        {
            PutOld(s, 2);
            Assert.True(s.GiveItem(Wool, 3));
            OpenTrader(s);
            Assert.Equal([(2, false), (3, true)], s.Cargo.Values.Where(i => i.Name == Wool).Select(i => (i.Amount, i.Found)).Order());
            return 0;
        });
    }

    private const string Gold = "IDName00003507"; // a Trader's bale of 125 and the metal of level 8

    private static float Property(ClientSession s, string key) => Convert.ToSingle(s.Properties[key]);

    private static int Held(ClientSession s, string item)
        => s.Items.Values.Concat(s.Bags[ViewId.BagArticle].Values).Where(i => i.Name == item).Sum(i => i.Amount);

    /// <summary>What a ship rebuild takes from the bag can be carried and stored, smelted Gold with it, and comes back whole.</summary>
    [Theory]
    [InlineData(8, 150)]
    [InlineData(9, 170)]
    [InlineData(10, 200)]
    [InlineData(10, 0, true)] // the 10.5 ships of Tortue: a step of their own, 300 of two materials and no Gold
    public async Task The_materials_of_a_rebuild_can_be_carried_and_stored(int tier, int gold, bool half = false)
    {
        string name = "foundyard" + tier + (half ? "half" : "");
        using GameClient client = await JoinAsync(name);
        ShipCatalogData yard = ShipCatalog.Load(Context.Settings);
        ShipDefinition target = yard.Ships.First(s => s.Tier == tier && s.Half == half && s.Profession == 0);
        List<KeyValuePair<string, int>> materials = ShipRebuildRules.Materials(yard.Rules, Context.Data, yard.FindRebuild(target)!, tier);
        Assert.Equal(gold, materials.Where(m => m.Key == Gold).Sum(m => m.Value));
        if (half) Assert.Equal(2, materials.Count(m => m.Value == 300));
        float weight = materials.Sum(m => ItemCatalog.CarriedWeight(m.Key) * m.Value);
        Assert.InRange(weight, 1, 1500); // with Gold at a bale's weight 19,000 and more

        void AllThere(ClientSession s)
        {
            List<string> needs = s.RebuildNeeds(target);
            Assert.All(materials, m => Assert.Contains(needs, line => line.StartsWith($"+{m.Value} x {Context.Data.NameOf(m.Key)} (")));
        }

        On(name, s =>
        {
            float before = Property(s, "Load");
            foreach ((string item, int count) in materials) Assert.True(s.GiveItem(item, count), item);
            s.RefreshLoad();
            Assert.Equal(before + weight, Property(s, "Load"), 1f);
            AllThere(s);
            s.OpenWarehouse(0, shared: true);
            return 0;
        });
        foreach ((string item, _) in materials)
        {
            (int view, int slot) = On(name, s => s.Items.Where(p => p.Value.Name == item).Select(p => (ViewId.BagItems, p.Key))
                .Concat(s.Bags[ViewId.BagArticle].Where(p => p.Value.Name == item).Select(p => (ViewId.BagArticle, p.Key))).First());
            client.Command($"Select {view} 0 {slot}");
        }
        Assert.True(await client.PumpUntilAsync(() => On(name, s => materials.All(m => Held(s, m.Key) == 0)), Wait), "not all stored");
        On(name, s =>
        {
            Assert.Equal(weight, Property(s, "BoxLoad"), 1f);
            foreach ((string item, int count) in materials) s.WarehouseTake(s.SharedStorage.Single(p => p.Value.Name == item).Key, count);
            AllThere(s);
            return 0;
        });
    }

    /// <summary>Boxes filled before the change: nothing is lost or refused, and they only have more room than before.</summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Goods_in_a_storage_weigh_what_they_weigh_in_the_bag(bool shared)
    {
        string name = shared ? "foundbox2" : "foundbox1";
        int stored = shared ? 500 : 20; // at 125 each more than the box may hold
        using GameClient client = await JoinAsync(name);
        int slot = On(name, s =>
        {
            (shared ? s.SharedStorage : s.Character.Warehouse)[3] = new ItemStack { Name = Gold, Photo = s.Context.Data.PhotoOf(Gold), Amount = stored };
            Assert.True(s.GiveItem(Gold, 150));
            s.OpenWarehouse(0, shared);
            Assert.Equal(stored * ItemCatalog.FoundGoodsWeight, Property(s, "BoxLoad"), 1f);
            return s.Items.First(p => p.Value.Name == Gold).Key;
        });
        Assert.True(await client.PumpUntilAsync(() => client.World.View(ViewId.Warehouse)?.Items.GetValueOrDefault(3) is { } shown
            && Convert.ToSingle(shown.GetValueOrDefault("Weight")) == ItemCatalog.FoundGoodsWeight, Wait), "the box shows a bale's weight");
        client.Command($"Select {ViewId.BagItems} 0 {slot}");
        Assert.True(await client.PumpUntilAsync(() => On(name, s => Held(s, Gold)) == 0, Wait), "not stored");
        On(name, s =>
        {
            s.WarehouseTake(3, int.MaxValue);
            Assert.Equal(stored + 150, Held(s, Gold));
            Assert.Equal(0, Property(s, "BoxLoad"), 1f);
            return 0;
        });
    }

    /// <summary>Bought Gold stays in the cabin at its full weight whatever its owner tries, so it is never light nor a material.</summary>
    [Fact]
    public async Task Bought_gold_never_becomes_light_gold()
    {
        using GameClient client = await JoinAsync("foundgold");
        On("foundgold", s =>
        {
            float before = s.ShipLoad;
            s.Cargo[1] = new ItemStack { Name = Gold, Photo = s.Context.Data.PhotoOf(Gold), Amount = 2, Cost = 100 };
            Assert.Equal(before + 250, s.ShipLoad, 1f);
            NpcDefinition docker = s.Context.Data.Npcs.Values.First(n => n.Scene == s.Scene && n.Options.Any(o => o.Action == DialogueAction.Sail));
            s.TeleportTo(docker.X, docker.Z);
            Assert.True(s.NearOwnShip());
            return 0;
        });
        foreach (bool? box in new bool?[] { null, false, true })
        {
            if (box is { } shared) On("foundgold", s => { s.OpenWarehouse(0, shared); return 0; });
            foreach (string command in new[]
            {
                $"Select {ViewId.Cargo} 0 1", $"Select {ViewId.Cargo} 2 1", $"TakeUp {ViewId.Cargo} 1 2", $"Select {ViewId.Warehouse} 0 1",
                $"MoveShipItem {ViewId.Cargo} 1 0", $"MoveShipItem {ViewId.Cargo} 1 {ViewId.BagItems}",
            }) client.Command(command);
            await client.PumpUntilAsync(() => false, TimeSpan.FromMilliseconds(500));
        }
        On("foundgold", s =>
        {
            Assert.Equal(2, s.Cargo[1].Amount);
            Assert.Equal(0, Held(s, Gold));
            Assert.DoesNotContain(s.Character.Warehouse.Values.Concat(s.SharedStorage.Values), i => i.Name == Gold);
            return 0;
        });
    }

    /// <summary>A pet's bag counts trade goods as its owner's does, and gives them back whole, mark and all.</summary>
    [Fact]
    public async Task Goods_in_a_pets_bag_weigh_what_they_weigh_in_the_owners()
    {
        using GameClient client = await JoinAsync("foundpet");
        On("foundpet", s =>
        {
            PetRecord pet = s.GivePet("IDName_Pet0030")!;
            pet.BagSlots = 2;
            Assert.True(s.SummonPet(pet));
            Assert.True(s.GiveItem(Gold, 150));
            Assert.True(s.GiveItem(Wool, 10));
            Assert.True(s.PetBagPut(s.Items.First(p => p.Value.Name == Gold).Key));
            Assert.Equal(75, ClientSession.PetLoad(pet));
            Assert.True(s.PetBagPut(SlotOf(s, found: true)));
            Assert.Equal(80, ClientSession.PetLoad(pet));
            Assert.True(s.PetBagTake(1));
            Assert.True(s.PetBagTake(2));
            Assert.Equal(0, ClientSession.PetLoad(pet));
            Assert.Equal((150, (10, 0)), (Held(s, Gold), Bag(s)));
            return 0;
        });
    }

    /// <summary>A bot's warehouse counts as a player's.</summary>
    [Fact]
    public void A_bot_stores_gold_at_its_bag_weight()
    {
        var progress = new RecordProgress(Context.Data, v070: true);
        var record = new CharacterRecord { Name = "foundstore" };
        progress.EnsureBags(record);
        Assert.True(progress.AddItem(record, Gold, 150));
        Assert.True(progress.Store(record, record.Items!.First(p => p.Value.Name == Gold).Key));
        Assert.Equal(150, record.Warehouse.Values.Single(i => i.Name == Gold).Amount);
    }

    [Fact]
    public void A_save_keeps_the_mark_and_an_old_one_has_none()
    {
        var stack = new ItemStack { Name = Wool, Amount = 2, Found = true };
        Assert.True(stack.Clone().Found);
        Assert.True(JsonSerializer.Deserialize<ItemStack>(JsonSerializer.Serialize(stack))!.Found);
        Assert.False(JsonSerializer.Deserialize<ItemStack>("{\"Name\":\"IDName00000248\",\"Amount\":2}")!.Found);
    }

    [Fact]
    public void Bots_mark_their_finds_and_pay_no_more_than_a_trader()
    {
        var progress = new RecordProgress(Context.Data, v070: true);
        var record = new CharacterRecord { Name = "foundbot" };
        progress.EnsureBags(record);
        Assert.True(progress.AddItem(record, Wool, 3));
        Assert.True(progress.AddCopy(record, new ItemStack { Name = Wool, Amount = 2 }));
        Assert.True(progress.AddCopy(record, new ItemStack { Name = Wool, Amount = 4, Found = true }));
        Assert.Equal([(2, false), (7, true)], record.Items!.Values.Select(i => (i.Amount, i.Found)).Order());

        PopulationSettings population = Context.Settings.Population;
        (bool enabled, double demand) = (population.Enabled, population.StallDemand);
        lock (Context.World.Sync)
            try
            {
                (population.Enabled, population.StallDemand) = (true, 1);
                foreach (string name in FoundGoods.Names)
                    Assert.InRange(StallVisits.HighestPrice(Context, new ItemStack { Name = name, Found = true }), 1, FoundGoods.PriceOf(name));
            }
            finally
            {
                (population.Enabled, population.StallDemand) = (enabled, demand);
            }
    }
}
