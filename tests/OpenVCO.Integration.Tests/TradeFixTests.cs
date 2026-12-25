using OpenVCO.Client;
using OpenVCO.Protocol;
using VoyageCentury.Core.Data;
using VoyageCentury.Core.Persistence;
using VoyageCentury.Core.Sessions;
using Xunit;

namespace OpenVCO.Integration.Tests;

/// <summary>
/// Player reports of 2026-12-24 (TRADE-01): Repair at Blacksmith and Tailor did nothing, a booth took no price for gear and
/// did not start. Gear arrives on the Equipment page, which neither the booth nor the player trade accepted.
/// </summary>
[Collection("server")]
public sealed class TradeFixTests
{
    private static readonly TimeSpan Wait = TimeSpan.FromSeconds(10);
    private readonly ServerFixture _fixture;

    public TradeFixTests(ServerFixture fixture) => _fixture = fixture;

    private ServerContext Context => _fixture.Server!.Context;

    private async Task<GameClient> JoinAsync(string account)
    {
        var client = new GameClient(new GameClientOptions { Host = "127.0.0.1", ListPort = _fixture.Server!.ListPort, Account = account, Password = "secret" });
        await client.JoinAsync(account);
        Assert.True(await client.PumpUntilAsync(() => client.World.Self.MoveCount > 0 && client.World.Views.Count > 0 && Find(account) != null, Wait), "not in the world");
        return client;
    }

    private ClientSession? Find(string account)
    {
        lock (Context.World.Sync) return Context.World.Sessions.LastOrDefault(s => s.InWorld && s.Name.Equals(account, StringComparison.OrdinalIgnoreCase));
    }

    private T On<T>(string account, Func<ClientSession, T> action)
    {
        lock (Context.World.Sync) return action(Find(account)!);
    }

    private string Blade() => ItemCatalog.Names.Where(n => ItemCatalog.Number(n, "Kind") == 5 && ItemCatalog.Number(n, "DFGMax") > 40
        && ItemCatalog.Number(n, "Unrepairable") == 0 && Context.Data.PriceOf(n) >= 1000).OrderBy(n => Context.Data.PriceOf(n)).First();

    private static int Put(ClientSession s, int view, ItemStack copy)
    {
        int slot = Enumerable.Range(1, ViewId.BagBaseSlots).First(i => !s.Bags[view].ContainsKey(i));
        copy.Photo = s.Context.Data.PhotoOf(copy.Name);
        s.Bags[view][slot] = copy;
        return slot;
    }

    private static int Gear(ClientSession s, string name) => s.Bags[ViewId.BagEquip].Values.Count(i => i.Name == name);

    [ClientInstallFact]
    public async Task The_repair_click_names_the_price_and_repairs_only_on_yes()
    {
        using GameClient client = await JoinAsync("tradefixrep");
        string blade = Blade();
        int slot = On("tradefixrep", s =>
        {
            s.SetMoney(10_000);
            s.OpenShop(new Dictionary<int, List<string>> { [ViewId.ShopEquip] = [blade] });
            return Put(s, ViewId.BagEquip, new ItemStack { Name = blade, Amount = 1, Wear = 20 });
        });
        int price = 20 * ShipCatalog.Load(_fixture.Server!.Settings).Rules.RepairPricePerPoint;

        client.Command($"AskRepair {ViewId.BagEquip} {slot}");
        Assert.True(await client.PumpUntilAsync(() => On("tradefixrep", s => s.Answer(false)), Wait), "no question");
        Assert.Equal((20, 10_000), On("tradefixrep", s => (s.Bags[ViewId.BagEquip][slot].Wear, s.Money)));

        client.Command($"AskRepair {ViewId.BagEquip} {slot}");
        Assert.True(await client.PumpUntilAsync(() => On("tradefixrep", s => s.Answer(true)), Wait), "no question");
        Assert.Equal((0, 1, 10_000 - price), On("tradefixrep", s => (s.Bags[ViewId.BagEquip][slot].Wear, s.Bags[ViewId.BagEquip][slot].MaxLoss, s.Money)));

        // more wear between the question and the answer: nothing is charged
        On("tradefixrep", s =>
        {
            s.Bags[ViewId.BagEquip][slot].Wear = 5;
            s.AskRepair(ViewId.BagEquip, slot);
            s.Bags[ViewId.BagEquip][slot].Wear = 9;
            return s.Answer(true);
        });
        Assert.Equal((9, 10_000 - price), On("tradefixrep", s => (s.Bags[ViewId.BagEquip][slot].Wear, s.Money)));
    }

    [ClientInstallFact]
    public async Task A_booth_sells_gear_from_the_equipment_page()
    {
        using GameClient owner = await JoinAsync("tradefixsell");
        using GameClient buyer = await JoinAsync("tradefixbuy");
        string blade = Blade();
        (int slot, int before) = On("tradefixsell", s => (Put(s, ViewId.BagEquip, new ItemStack { Name = blade, Amount = 1, Bonus = new() { ["AddAT"] = 2 } }), s.Money));

        owner.Command($"StallSell {ViewId.BagEquip} {slot} 1 1234");
        Assert.True(await owner.PumpUntilAsync(() => owner.World.Views.TryGetValue(ClientSession.StallView, out var view) && view.Items.Count == 1, Wait), "not listed");
        owner.Command("StartStall 0 blades");
        Assert.True(await owner.PumpUntilAsync(() => On("tradefixsell", s => s.StallOpen), Wait), "the booth did not start");

        On("tradefixbuy", s =>
        {
            s.SetMoney(5000);
            s.OnPlayerClicked(Find("tradefixsell")!, 0);
            s.BuyFromStall(Find("tradefixsell")!.StallOffers.Single().Slot, 1);
            return 0;
        });
        Assert.Equal((2, 5000 - 1234), On("tradefixbuy", s => (s.Bags[ViewId.BagEquip].Values.Single(i => i.Name == blade).Bonus!["AddAT"], s.Money)));
        Assert.Equal((0, before + 1234), On("tradefixsell", s => (Gear(s, blade), s.Money)));
        On("tradefixsell", s => { s.StopStall(); return 0; });
    }

    [ClientInstallFact]
    public async Task Another_copy_laid_into_the_slot_is_not_sold_as_the_one_offered()
    {
        using GameClient owner = await JoinAsync("tradefixswap");
        using GameClient buyer = await JoinAsync("tradefixswapb");
        string blade = Blade();
        On("tradefixswap", s =>
        {
            int slot = Put(s, ViewId.BagEquip, new ItemStack { Name = blade, Amount = 1, Bonus = new() { ["AddAT"] = 2 } });
            s.StallSell(ViewId.BagEquip, slot, 1, 100);
            s.StartStall(0, "swap");
            s.Bags[ViewId.BagEquip][slot] = new ItemStack { Name = blade, Amount = 1, Wear = 30 };
            return 0;
        });
        On("tradefixswapb", s =>
        {
            s.SetMoney(5000);
            s.OnPlayerClicked(Find("tradefixswap")!, 0);
            s.BuyFromStall(Find("tradefixswap")!.StallOffers.Single().Slot, 1);
            return 0;
        });
        Assert.Equal((0, 5000), On("tradefixswapb", s => (Gear(s, blade), s.Money)));
        On("tradefixswap", s => { s.StopStall(); return 0; });
    }

    [ClientInstallFact]
    public async Task Gear_is_traded_from_the_equipment_page_and_never_lost_on_a_full_one()
    {
        using GameClient a = await JoinAsync("tradefixa");
        using GameClient b = await JoinAsync("tradefixb");
        string blade = Blade();
        int slot = On("tradefixa", s => Put(s, ViewId.BagEquip, new ItemStack { Name = blade, Amount = 1 }));
        int filled = On("tradefixb", s =>
        {
            int n = 0;
            for (int i = 1; i <= BagSpace.Capacity(s.Character, ViewId.BagEquip); i++)
                if (s.Bags[ViewId.BagEquip].TryAdd(i, new ItemStack { Name = blade, Amount = 1, Wear = 3 })) n = i;
            return n;
        });
        int held = On("tradefixb", s => Gear(s, blade));

        void Trade(bool swap) => On("tradefixa", s =>
        {
            ClientSession other = Find("tradefixb")!;
            s.RequestTrade(other);
            other.RequestTrade(s);
            Assert.True(s.Trading, "no trade");
            s.OfferTradeItem(ViewId.BagEquip, slot, 1);
            if (swap) other.OfferTradeItem(ViewId.BagEquip, filled, 1);
            s.SetTradeReady(true);
            other.SetTradeReady(true);
            s.ConfirmTrade();
            other.ConfirmTrade();
            return 0;
        });

        Trade(swap: false);
        Assert.Equal((1, held), (On("tradefixa", s => Gear(s, blade)), On("tradefixb", s => Gear(s, blade))));
        On("tradefixa", s => { s.CancelTrade(); return 0; });

        Trade(swap: true);
        Assert.Equal(3, On("tradefixa", s => s.Bags[ViewId.BagEquip].Values.Single(i => i.Name == blade).Wear));
        Assert.Equal((held, 1), On("tradefixb", s => (Gear(s, blade), s.Bags[ViewId.BagEquip].Values.Count(i => i.Name == blade && i.Wear == 0))));
    }

    /// <summary>A tamed pet lives in its whistle (docs/pets.md): mail, the warehouse and the auction house handed on an empty
    /// whistle, and the pet was gone.</summary>
    [ClientInstallFact]
    public async Task A_pet_travels_with_its_whistle_through_warehouse_mail_and_auction()
    {
        using GameClient a = await JoinAsync("tradefixpet");
        using GameClient b = await JoinAsync("tradefixpetb");
        string id = On("tradefixpet", s =>
        {
            s.SetMoney(100_000);
            PetRecord pet = s.GivePet("IDName_Pet0030", 7)!;
            Assert.True(s.SummonPet(pet));
            int out_ = Whistle(s, pet.Id);
            s.SendParcel(ViewId.BagItems, out_, 1, "tradefixpetb", "");
            Assert.Equal(out_, Whistle(s, pet.Id)); // the pet that is out stays
            s.DismissPet("(test)");

            s.OpenWarehouse(0);
            s.OnWarehouseSelect(ViewId.BagItems, 0, out_);
            Assert.Equal(0, Whistle(s, pet.Id));
            s.WarehouseTake(s.Character.Warehouse.Single(p => p.Value.Pet?.Id == pet.Id).Key, 1);
            s.CloseWarehouse();
            Assert.NotEqual(0, Whistle(s, pet.Id));

            s.SendParcel(ViewId.BagItems, Whistle(s, pet.Id), 1, "tradefixpetb", "");
            Assert.Equal(0, Whistle(s, pet.Id));
            return pet.Id;
        });
        On("tradefixpetb", s =>
        {
            Assert.Equal(id, s.Character.Parcels.Single().Item!.Pet?.Id);
            ItemStack whistle = s.Character.Parcels.Single().Item!;
            AuctionLot lot = Systems070Directory.Of(Context).List("tradefixpetb", whistle.Name, whistle.Photo, 1, 10, copy: whistle);
            Assert.Equal((id, 7), (lot.Copy(1).Pet?.Id, lot.Copy(1).Pet!.Level));
            Systems070Directory.Of(Context).Remove(lot);
            return 0;
        });
    }

    /// <summary>Cancelled, or left by a partner who logs out with both sides confirming: everyone keeps their own gear.</summary>
    [ClientInstallFact]
    public async Task A_trade_broken_off_leaves_both_with_their_gear()
    {
        using GameClient a = await JoinAsync("tradefixoff");
        GameClient b = await JoinAsync("tradefixoffb");
        string blade = Blade();
        int slot = On("tradefixoff", s => Put(s, ViewId.BagEquip, new ItemStack { Name = blade, Amount = 1, Wear = 2 }));
        int other = On("tradefixoffb", s => Put(s, ViewId.BagEquip, new ItemStack { Name = blade, Amount = 1, Wear = 4 }));
        CharacterRecord partner = On("tradefixoffb", s => s.Character);
        for (int round = 0; round < 2; round++)
        {
            On("tradefixoff", s =>
            {
                ClientSession with = Find("tradefixoffb")!;
                s.RequestTrade(with);
                with.RequestTrade(s);
                s.OfferTradeItem(ViewId.BagEquip, slot, 1);
                with.OfferTradeItem(ViewId.BagEquip, other, 1);
                s.SetTradeReady(true);
                with.SetTradeReady(true);
                s.ConfirmTrade();
                if (round == 0) with.CancelTrade();
                return 0;
            });
            if (round == 1)
            {
                b.Dispose();
                Assert.True(await a.PumpUntilAsync(() => Find("tradefixoffb") == null, Wait), "still in the world");
            }
            Assert.False(On("tradefixoff", s => s.Trading));
            Assert.Equal(2, On("tradefixoff", s => s.Bags[ViewId.BagEquip].Values.Single(i => i.Name == blade).Wear));
            Assert.Equal(4, partner.Bags![ViewId.BagEquip].Values.Single(i => i.Name == blade).Wear);
        }
    }

    /// <summary>The price box names the highest price a bot pays (Cod asked): that price, and not a coin more.</summary>
    [ClientInstallFact]
    public async Task The_booth_price_box_learns_what_people_in_town_pay()
    {
        using GameClient client = await JoinAsync("tradefixprice");
        string answer = "";
        client.ScriptReceived += message => { if (message.Text.StartsWith("BoothPrice")) answer = message.Text; };
        int slot = On("tradefixprice", s => Put(s, ViewId.BagEquip, new ItemStack { Name = Blade(), Amount = 1 }));
        var population = Context.Settings.Population;
        (bool enabled, double demand) = (population.Enabled, population.StallDemand);
        population.Enabled = true;
        population.StallDemand = 1;
        try
        {
            long most = On("tradefixprice", s => VoyageCentury.Core.Population.StallVisits.HighestPrice(Context, s.Bags[ViewId.BagEquip][slot]));
            double value = On("tradefixprice", _ => VoyageCentury.Core.Economy.MarketLedger.Of(Context).PriceOf(Blade()));
            Assert.InRange(most, 1, (long)Math.Ceiling(value * population.FairPriceFactor) + 1);
            client.Command($"BoothPrice {ViewId.BagEquip} {slot}");
            Assert.True(await client.PumpUntilAsync(() => answer.Length > 0, Wait), "no answer");
            Assert.Equal($"BoothPrice {ViewId.BagEquip} {slot} {most}", answer);
            population.Enabled = false; // nobody buys: nothing to promise
            Assert.Equal(0, On("tradefixprice", s => VoyageCentury.Core.Population.StallVisits.HighestPrice(Context, s.Bags[ViewId.BagEquip][slot])));
        }
        finally
        {
            (population.Enabled, population.StallDemand) = (enabled, demand);
        }
    }

    /// <summary>A plain whistle never joins the one a pet lives in, a pet's gear keeps its wear, and a shop asks before the pet
    /// goes with the whistle.</summary>
    [ClientInstallFact]
    public async Task What_a_copy_carries_stays_with_it()
    {
        using GameClient client = await JoinAsync("tradefixown");
        On("tradefixown", s =>
        {
            PetRecord pet = s.GivePet("IDName_Pet0030", 40)!;
            int slot = Whistle(s, pet.Id);
            string whistle = s.Items[slot].Name;
            Assert.True(s.WarehouseStore(s.Items[slot].Clone()));
            Assert.True(s.WarehouseStore(new ItemStack { Name = whistle, Amount = 2 }));
            Assert.Equal([1, 2], s.Character.Warehouse.Values.Where(i => i.Name == whistle).Select(i => i.Amount).Order());

            Assert.True(s.SummonPet(pet));
            string gear = ItemCatalog.Names.First(n => s.PetBook.Item(n) is { Kind: PetItemKind.Equipment, PetLevel: <= 40, Slot: >= 0 and <= 4 });
            int put = Enumerable.Range(1, 18).First(i => !s.Items.ContainsKey(i));
            s.Items[put] = new ItemStack { Name = gear, Amount = 1, Wear = 3 };
            Assert.True(s.EquipPet(put));
            Assert.True(s.UnequipPet(s.PetBook.Item(gear)!.Slot));
            Assert.Equal(3, s.Items.Values.Single(i => i.Name == gear).Wear);
            s.DismissPet("(test)");

            s.OpenShop(new Dictionary<int, List<string>> { [ViewId.ShopEquip] = [Blade()] });
            int money = s.Money;
            s.SellToShop(ViewId.ShopEquip, ViewId.BagItems, slot, 1);
            Assert.True(s.Answer(false), "no question");
            Assert.Equal((slot, money), (Whistle(s, pet.Id), s.Money));
            s.SellToShop(ViewId.ShopEquip, ViewId.BagItems, slot, 1);
            Assert.True(s.Answer(true), "no question");
            Assert.Equal(0, Whistle(s, pet.Id));
            return 0;
        });
    }

    /// <summary>A treasure map read for 200,000 silver was unread again, and showed another place, after a day in the warehouse.</summary>
    [ClientInstallFact]
    public async Task A_treasure_map_that_was_read_stays_read_in_storage_mail_and_auction()
    {
        using GameClient a = await JoinAsync("tradefixmap");
        using GameClient b = await JoinAsync("tradefixmapb");
        string map = On("tradefixmap", s => s.Treasures.Rules.MapItems[1]);
        int spot = On("tradefixmap", s =>
        {
            int view = s.Treasures.Present ? ViewId.BagItems : 0;
            s.Items[17] = new ItemStack { Name = map, Photo = s.Context.Data.PhotoOf(map), Amount = 2 };
            TreasureMapRecord read = s.TreasureMaps.Last(m => m.Level == 2);
            read.Authenticated = true;

            s.OpenWarehouse(0);
            s.OnWarehouseSelect(view, 0, 17);
            Assert.DoesNotContain(s.TreasureMaps, m => m.Level == 2);
            int box = s.Character.Warehouse.Single(p => p.Value.Name == map).Key;
            s.WarehouseTake(box, 1); // the unread one lies on top
            Assert.False(s.TreasureMaps.Single(m => m.Level == 2).Authenticated);
            s.WarehouseTake(box, 1);
            s.CloseWarehouse();
            Assert.Equal([false, true], s.TreasureMaps.Where(m => m.Level == 2).Select(m => m.Authenticated).Order());
            Assert.Equal(read.Spot, s.TreasureMaps.Single(m => m.Authenticated).Spot);

            int slot = s.Items.Single(p => p.Value.Name == map).Key;
            s.SendParcel(view, slot, 1, "tradefixmapb", "");
            Assert.True(s.TreasureMaps.Single(m => m.Level == 2).Authenticated);
            s.SendParcel(view, slot, 1, "tradefixmapb", "");
            Assert.DoesNotContain(s.TreasureMaps, m => m.Level == 2);
            return read.Spot;
        });
        On("tradefixmapb", s =>
        {
            s.TakeParcel(1, 1);
            s.TakeParcel(1, 1);
            Assert.Equal(spot, s.TreasureMaps.Single(m => m.Level == 2 && m.Authenticated).Spot);
            Assert.Equal(2, s.TreasureMaps.Count(m => m.Level == 2));
            ItemStack both = new() { Name = map, Amount = 2, Maps = [.. s.TreasureMaps.Where(m => m.Level == 2)] };
            AuctionLot lot = Systems070Directory.Of(Context).List("tradefixmapb", map, 0, 2, 10, copy: both);
            Systems070Directory.Of(Context).Sell(lot, 1);
            Assert.Single(lot.Copy(1).Maps!);
            Systems070Directory.Of(Context).Remove(lot);
            return 0;
        });
    }

    /// <summary>Of two whistles the auction takes the one in the hand, and never the other one that came to its bag slot.</summary>
    [ClientInstallFact]
    public async Task The_auction_offers_the_very_copy_that_was_put_up()
    {
        using GameClient client = await JoinAsync("tradefixlot");
        On("tradefixlot", s =>
        {
            PetRecord first = s.GivePet("IDName_Pet0030", 5)!, second = s.GivePet("IDName_Pet0030", 40)!;
            (int one, int two) = (Whistle(s, first.Id), Whistle(s, second.Id));
            s.AuctionCommand("AskPostSellOpen", []);
            s.SetHand(s.Items[two].Clone(), ViewId.BagItems, two);
            Assert.True(s.OnAuctionSelect(40, 0, 1));
            s.AuctionCommand("AskPostSellSell", ["1", "10", "24"]);
            Assert.Equal((one, 0), (Whistle(s, first.Id), Whistle(s, second.Id)));

            PetRecord third = s.GivePet("IDName_Pet0030", 41)!;
            int slot = Whistle(s, third.Id);
            s.AuctionCommand("AskPostSellPut", [ViewId.BagItems.ToString(), one.ToString()]);
            (s.Items[one], s.Items[slot]) = (s.Items[slot], s.Items[one]);
            s.AuctionCommand("AskPostSellSell", ["1", "10", "24"]);
            Assert.NotEqual(0, Whistle(s, first.Id));
            Assert.NotEqual(0, Whistle(s, third.Id));
            foreach (AuctionLot lot in Systems070Directory.Of(Context).Lots.Where(l => l.Seller == "tradefixlot").ToList()) Systems070Directory.Of(Context).Remove(lot);
            return 0;
        });
    }

    [ClientInstallFact]
    public async Task A_stall_repairs_for_its_fee_and_its_owner_gets_it()
    {
        using GameClient owner = await JoinAsync("tradefixfee");
        using GameClient guest = await JoinAsync("tradefixfeeb");
        string blade = Blade();
        int before = On("tradefixfee", s =>
        {
            s.StallSell(ViewId.BagEquip, Put(s, ViewId.BagEquip, new ItemStack { Name = blade, Amount = 1 }), 1, 1234);
            s.StartStall(150, "repairs");
            Assert.True(s.StallOpen);
            return s.Money;
        });
        int slot = On("tradefixfeeb", s =>
        {
            s.SetMoney(5000);
            s.OnPlayerClicked(Find("tradefixfee")!, 0);
            Assert.True(s.BrowsingStall);
            return Put(s, ViewId.BagEquip, new ItemStack { Name = blade, Amount = 1, Wear = 20 });
        });

        // a new fee between the question and the Yes: nothing is repaired or paid
        On("tradefixfeeb", s => { s.AskRepair(ViewId.BagEquip, slot); Find("tradefixfee")!.SetStallRepair(900); return s.Answer(true); });
        Assert.Equal((20, 5000), On("tradefixfeeb", s => (s.Bags[ViewId.BagEquip][slot].Wear, s.Money)));

        On("tradefixfee", s => { s.SetStallRepair(150); return 0; });
        On("tradefixfeeb", s => { s.AskRepair(ViewId.BagEquip, slot); return s.Answer(true); });
        Assert.Equal((0, 5000 - 150), On("tradefixfeeb", s => (s.Bags[ViewId.BagEquip][slot].Wear, s.Money)));
        Assert.Equal(before + 150, On("tradefixfee", s => s.Money));
        On("tradefixfee", s => { s.StopStall(); return 0; });
    }

    /// <summary>The auction list said "Dog whistle" for an empty one and for one with a level 40 fox in it.</summary>
    [ClientInstallFact]
    public async Task A_whistle_shows_the_pet_in_it()
    {
        using GameClient seller = await JoinAsync("tradefixsee");
        using GameClient buyer = await JoinAsync("tradefixseeb");
        (int kept, int sold) = On("tradefixsee", s =>
        {
            PetRecord stays = s.GivePet("IDName_Pet0030", 5)!, goes = s.GivePet("IDName_Pet0030", 40)!;
            s.RenamePet("Rusty", goes);
            s.RenamePet("Copper", stays);
            return (Whistle(s, stays.Id), Whistle(s, goes.Id));
        });
        Assert.True(await seller.PumpUntilAsync(() => Shown(seller, ViewId.BagItems, sold) == ("Rusty", 40) && Shown(seller, ViewId.BagItems, kept) == ("Copper", 5), Wait), "not in the bag");

        On("tradefixsee", s =>
        {
            s.AuctionCommand("AskPostSellOpen", []);
            s.AuctionCommand("AskPostSellPut", [ViewId.BagItems.ToString(), sold.ToString()]);
            s.AuctionCommand("AskPostSellSell", ["1", "10", "24"]);
            Assert.True(s.SummonPet(s.Items[kept].Pet!));
            s.PetGainExperience(100_000);
            return 0;
        });
        Assert.True(await seller.PumpUntilAsync(() => Shown(seller, ViewId.BagItems, kept).Level > 5, Wait), "the new level is not on the whistle");
        On("tradefixseeb", s =>
        {
            s.AuctionCommand("AskPostSellOpen", []);
            return s.AuctionCommand("AskPostSellPageSearch", []);
        });
        Assert.True(await buyer.PumpUntilAsync(() => buyer.World.View(39)?.Items.Keys.Any(i => Shown(buyer, 39, i) == ("Rusty", 40)) == true, Wait), "not in the auction list");
        On("tradefixsee", s =>
        {
            foreach (AuctionLot lot in Systems070Directory.Of(Context).Lots.Where(l => l.Seller == "tradefixsee").ToList()) Systems070Directory.Of(Context).Remove(lot);
            return 0;
        });
    }

    private static (string Pet, int Level) Shown(GameClient client, int view, int slot)
        => client.World.View(view)?.Items.GetValueOrDefault(slot) is { } item && item.TryGetValue("WhistlePet", out object? pet)
            ? (Convert.ToString(pet)!, Convert.ToInt32(item["WhistlePetLevel"])) : ("", 0);

    private static int Whistle(ClientSession s, string pet) => s.Items.FirstOrDefault(p => p.Value.Pet?.Id == pet).Key;
}
