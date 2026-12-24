using OpenVCO.Bots.Perception;
using OpenVCO.Client;
using OpenVCO.Protocol;
using VoyageCentury.Core.Data;
using VoyageCentury.Core.Persistence;
using VoyageCentury.Core.Sessions;
using Xunit;

namespace OpenVCO.Integration.Tests;

[Collection("server")]
public sealed class MaterialBagTests(ServerFixture fixture)
{
    private const string Shell = "IDName00004657", Pincers = "IDName00004658", Seed = "IDName00004413";
    private static readonly TimeSpan Wait = TimeSpan.FromSeconds(8);
    private World World => fixture.Server!.Context.World;

    private async Task<GameClient> Join(string account)
    {
        var client = new GameClient(new GameClientOptions { Host = "127.0.0.1", ListPort = fixture.Server!.ListPort, Account = account, Password = "secret" });
        await client.JoinAsync(account);
        Assert.True(await client.PumpUntilAsync(() => client.World.View(ViewId.BagItems) != null, Wait));
        return client;
    }

    private ClientSession Session(GameClient c) => World.Sessions.Single(s => s.Name.Equals(c.Options.Account, StringComparison.OrdinalIgnoreCase));
    private static int Amount(GameClient c, int view, string name) =>
        c.World.View(view)?.Items.Values.Where(i => Equals(i.GetValueOrDefault("Name"), name))
            .Sum(i => Convert.ToInt32(i["Amount"])) ?? 0;

    [Client070InstallFact]
    public async Task Discard_removes_only_the_confirmed_bag_slot_and_clears_its_hand_copy()
    {
        const string axe = "IDName00003400";
        using var c = await Join("itdiscard");
        int slot;
        lock (World.Sync)
        {
            var s = Session(c);
            Assert.True(s.GiveItem(axe, 1));
            var gear = s.Bags[ViewId.BagEquip];
            slot = gear.Single(p => p.Value.Name == axe).Key;
            s.SetHand(gear[slot], ViewId.BagEquip, slot);
            Assert.True(s.GiveItem(Shell, 3));
            Assert.True(s.GiveItem(Seed, 2));
            Assert.False(s.ThrowAway(slot, ViewId.Equipped));
            Assert.False(s.ThrowAway(slot, ViewId.Cargo));
        }
        Assert.True(await c.PumpUntilAsync(() => Amount(c, ViewId.BagItems, Seed) == 2, Wait));
        Assert.Equal(1, Amount(c, ViewId.BagEquip, axe));
        c.DiscardItem(ViewId.BagEquip, slot);
        Assert.True(await c.PumpUntilAsync(() => Amount(c, ViewId.BagEquip, axe) == 0, Wait));
        Assert.Equal(0, Amount(c, ViewId.Hand, axe));
        Assert.Equal(3, Amount(c, ViewId.BagArticle, Shell));
        Assert.Equal(2, Amount(c, ViewId.BagItems, Seed));
        foreach (var (view, name) in new[] { (ViewId.BagArticle, Shell), (ViewId.BagItems, Seed) })
        {
            int index = c.World.View(view)!.Items.Single(p => Equals(p.Value["Name"], name)).Key;
            c.DiscardItem(view, index);
            Assert.True(await c.PumpUntilAsync(() => Amount(c, view, name) == 0, Wait));
        }
        lock (World.Sync)
        {
            var s = Session(c);
            Assert.Null(s.Hand);
            Assert.False(s.Bags[ViewId.BagEquip].ContainsKey(slot));
        }
    }

    [Client070InstallFact]
    public async Task Shop_receipt_only_reports_silver_credited_for_a_successful_sale()
    {
        using var c = await Join("itsalecoins");
        var receipts = new List<string>();
        c.SystemMessageReceived += m => { if (m.Kind == SystemMessageKind.SaleGain) receipts.Add(m.Text); };
        lock (World.Sync)
        {
            var s = Session(c);
            Assert.True(s.GiveItem(Shell, 3));
            int slot = s.Bags[ViewId.BagArticle].First(x => x.Value.Name == Shell).Key;
            s.OpenShop(new() { [ViewId.ShopMaterial] = [Shell] });
            int cap = fixture.Server!.Context.Data.Rules.Economy.SilverCap;
            s.SetMoney(cap - 1);
            Assert.True(s.SellToShop(ViewId.ShopMaterial, ViewId.BagArticle, slot, 4));
            Assert.Equal(3, s.Owned(Shell));
            Assert.True(s.SellToShop(ViewId.ShopMaterial, ViewId.BagArticle, slot, 2));
            Assert.Equal(cap, s.Money);
            Assert.Equal(1, s.Owned(Shell));
        }
        Assert.True(await c.PumpUntilAsync(() => receipts.Count > 0, Wait));
        Assert.Equal("+1 silver coin.", Assert.Single(receipts));
    }

    [Client070InstallFact]
    public async Task Spoils_stack_in_Article_even_with_Item_full_and_keep_the_same_numbered_Item_slot()
    {
        using var c = await Join("itbagloot");
        lock (World.Sync)
        {
            var s = Session(c);
            var turtle = new MonsterDefinition { Model = 3300006, Name = "Turtle" };
            Assert.Contains(GameplayData.For(fixture.Server!.Settings).LootFor(turtle), drop => drop.Item == Shell);
            Assert.Equal("Material", ItemCatalog.Text(Shell, "GoodsType"));
            Assert.True(s.GiveItem(Seed, 1));
            Assert.True(s.GiveItem(Shell, 1));
            for (int i = 1; i <= ViewId.BagBaseSlots; i++) s.Items.TryAdd(i, new ItemStack { Name = Seed, Amount = 1 });
            s.OfferSpoils([(Shell, 2), (Pincers, 1)], "(material test)");
        }
        Assert.True(await c.PumpUntilAsync(() => c.World.View(ClientSession.SpoilsView)?.Items.Count == 2, Wait));
        foreach (var (slot, props) in c.World.View(ClientSession.SpoilsView)!.Items.ToArray())
        {
            Assert.True(new ItemSlot(ClientSession.SpoilsView, slot, props).ArticleMaterial);
            c.ClickItem(ClientSession.SpoilsView, slot);
        }
        Assert.True(await c.PumpUntilAsync(() => Amount(c, ViewId.BagArticle, Shell) == 3 && Amount(c, ViewId.BagArticle, Pincers) == 1, Wait));
        Assert.Equal(0, Amount(c, ViewId.BagItems, Shell));
        Assert.Equal(1, Amount(c, ViewId.BagItems, Seed));
        lock (World.Sync)
        {
            var s = Session(c);
            int slot = s.Bags[ViewId.BagArticle].Single(x => x.Value.Name == Shell).Key;
            var other = s.Items[slot];
            s.OpenShop(new() { [ViewId.ShopMaterial] = [Shell] });
            Assert.True(s.SellToShop(ViewId.ShopMaterial, ViewId.BagArticle, slot, 1));
            Assert.Equal(2, s.Owned(Shell));
            Assert.Same(other, s.Items[slot]);
            Assert.True(s.BuyFromShop(ViewId.ShopMaterial, 1, 1));
            Assert.Equal(3, s.Bags[ViewId.BagArticle][slot].Amount);
            s.TakeOwned(Shell, 3, "(quest hand-in)");
            Assert.Equal(0, s.Owned(Shell));
        }
    }

    [Client070InstallFact]
    public async Task Trade_keeps_Article_and_Item_with_the_same_slot_number_separate()
    {
        using var a = await Join("itbagsender");
        using var b = await Join("itbagbuyer");
        lock (World.Sync)
        {
            var seller = Session(a);
            var buyer = Session(b);
            seller.Items[15] = new ItemStack { Name = Seed, Amount = 2 };
            seller.Bags[ViewId.BagArticle][15] = new ItemStack { Name = Shell, Amount = 3 };
            seller.RequestTrade(buyer);
            buyer.RequestTrade(seller);
            Assert.True(seller.Trading);
            seller.OfferTradeItem(ViewId.BagArticle, 15, 2);
            seller.OfferTradeItem(ViewId.BagItems, 15, 1);
            seller.SetTradeReady(true);
            buyer.SetTradeReady(true);
            seller.ConfirmTrade();
            buyer.ConfirmTrade();
            Assert.Equal(1, seller.Items[15].Amount);
            Assert.Equal(1, seller.Bags[ViewId.BagArticle][15].Amount);
        }
        Assert.True(await b.PumpUntilAsync(() => Amount(b, ViewId.BagArticle, Shell) == 2 && Amount(b, ViewId.BagItems, Seed) == 1, Wait));
        Assert.Equal(0, Amount(b, ViewId.BagItems, Shell));
        Assert.Equal(0, Amount(b, ViewId.BagArticle, Seed));
    }

    [Client070InstallFact]
    public async Task Full_Article_keeps_spoils_available_and_legacy_stacks_migrate_without_loss()
    {
        const string user = "itbagold";
        using (var c = await Join(user))
        {
            lock (World.Sync)
            {
                var s = Session(c);
                for (int i = 1; i <= ViewId.BagBaseSlots; i++)
                    s.Bags[ViewId.BagArticle][i] = new ItemStack { Name = Pincers, Amount = 1 };
                s.Items[15] = new ItemStack { Name = Shell, Amount = 4 };
                s.OfferSpoils([(Shell, 2)], "(material test)");
                Assert.True(s.OnSpoilsSelect(ClientSession.SpoilsView, 0, 1));
                Assert.Equal(4, s.Owned(Shell));
                Assert.Single(s.Spoils);
                s.Bags[ViewId.BagArticle].Remove(1);
                Assert.True(s.OnSpoilsSelect(ClientSession.SpoilsView, 0, 1));
                Assert.Empty(s.Spoils);
                Assert.Equal(6, s.Owned(Shell));
                // No free cell for another material when this save is loaded.
                s.Items[16] = new ItemStack { Name = "IDName00003527", Amount = 2 };
                s.Save();
            }
        }
        for (int i = 0; i < 80; i++)
        {
            lock (World.Sync) if (World.Sessions.All(s => !s.Name.Equals(user, StringComparison.OrdinalIgnoreCase))) break;
            await Task.Delay(50);
        }
        using var next = await Join(user);
        Assert.True(await next.PumpUntilAsync(() => Amount(next, ViewId.BagArticle, Shell) == 6, Wait));
        Assert.Equal(0, Amount(next, ViewId.BagItems, Shell));
        Assert.True(await next.PumpUntilAsync(() => Amount(next, ViewId.BagItems, "IDName00003527") == 2, Wait));
        lock (World.Sync) Assert.Equal(6, Session(next).Owned(Shell));
    }
}
