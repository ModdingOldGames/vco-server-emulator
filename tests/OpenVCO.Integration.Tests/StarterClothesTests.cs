using OpenVCO.Client;
using OpenVCO.Protocol;
using VoyageCentury.Core.Data;
using VoyageCentury.Core.Economy;
using VoyageCentury.Core.Hosting;
using VoyageCentury.Core.Persistence;
using VoyageCentury.Core.Protocol;
using VoyageCentury.Core.Protocol.Packets;
using VoyageCentury.Core.Sessions;
using Xunit;

namespace OpenVCO.Integration.Tests;

/// <summary>
/// The starter clothes as an article (Data.StarterClothes): every real player gets them once and never stands undressed
/// without having taken them off, both sexes and both body groups; no silver can be made with them.
/// </summary>
[Collection("server")]
public sealed class StarterClothesTests
{
    private const string Dress = "IDName00000643", WomansDress = "IDName00000644";
    private static readonly TimeSpan Wait = TimeSpan.FromSeconds(10);
    private readonly ServerFixture _fixture;

    public StarterClothesTests(ServerFixture fixture) => _fixture = fixture;

    private ServerContext Context => _fixture.Server!.Context;

    private T On<T>(string name, Func<ClientSession, T> action)
    {
        lock (Context.World.Sync) return action(Context.World.Sessions.First(s => s.Name == name));
    }

    private async Task<(GameClient Client, List<string> Notices)> JoinAsync(string account, int role = 0)
    {
        var client = new GameClient(new GameClientOptions { Host = "127.0.0.1", ListPort = _fixture.Server!.ListPort, Account = account, Password = "secret", DrawsItemModels = true });
        var notices = new List<string>();
        client.SystemMessageReceived += m => { lock (notices) notices.Add(m.Text); };
        await client.ConnectAsync();
        CharacterListMessage list = await client.LoginAsync();
        if (list.Count == 0)
        {
            await client.RequestCreateInfoAsync();
            list = await client.CreateCharacterAsync(new CharacterCreation { Name = account, RoleIndex = role });
        }
        await client.EnterWorldAsync(0);
        Assert.True(await client.PumpUntilAsync(() => client.World.Self.MoveCount > 0 && client.World.View(ViewId.BagItems) != null, Wait), "not in the world");
        return (client, notices);
    }

    private async Task LeftAsync(string account)
    {
        DateTime end = DateTime.UtcNow + Wait;
        while (DateTime.UtcNow < end)
        {
            lock (Context.World.Sync) if (Context.World.Sessions.All(s => s.Name != account)) return;
            await Task.Delay(50);
        }
        Assert.Fail("still online");
    }

    private static int Carried(CharacterRecord record)
        => record.Bags!.Values.SelectMany(bag => bag.Values).Concat(record.Items!.Values).Concat(record.Warehouse.Values).Count(item => StarterClothes.Is(item.Name));

    private static int SlotOf(ClientSession s, int view, string item) => s.Bags[view].First(p => p.Value.Name == item).Key;

    /// <summary>Makes the record one from before the feature (the save of an older version).</summary>
    private static void Older(CharacterRecord record)
    {
        foreach (int view in new[] { ViewId.Equipped, ViewId.BagEquip })
            foreach (int slot in record.Bags![view].Where(p => StarterClothes.Is(p.Value.Name)).Select(p => p.Key).ToList()) record.Bags[view].Remove(slot);
        record.HasStarterClothes = false;
    }

    [ClientInstallTheory]
    [InlineData(0, 3401001, 3401003, StarterClothes.European)]
    [InlineData(1, 3401002, 3401004, StarterClothes.European)]
    [InlineData(2, 3402001, 3402003, StarterClothes.Arabian)]
    [InlineData(3, 3402002, 3402004, StarterClothes.Arabian)]
    public async Task A_new_character_wears_them_and_can_take_them_off_and_on(int role, int dressed, int undressed, string article)
    {
        string account = "clothesnew" + role;
        var (client, notices) = await JoinAsync(account, role);
        using (client)
        {
            Assert.Equal(article, On(account, s => s.Bags[ViewId.Equipped][2].Name));
            Assert.Equal(dressed, client.World.Self.Int("BodyType"));
            lock (notices) Assert.DoesNotContain(notices, n => n.Contains("starter clothes", StringComparison.OrdinalIgnoreCase));
            On(account, s => s.MoveGear(ViewId.Equipped, 2));
            Assert.True(await client.PumpUntilAsync(() => client.World.Self.Int("BodyType") == undressed, Wait), $"shows {client.World.Self.Int("BodyType")}");
            // the base body stays: an older server draws him dressed, and the selection screen shows what he really wears
            On(account, s =>
            {
                Assert.Equal(dressed, s.Character.Body);
                Assert.Equal(undressed, LoginPackets.Slot(s.Character).Body);
                Assert.Equal(1, Carried(s.Character));
                Assert.True(s.MoveGear(ViewId.BagEquip, SlotOf(s, ViewId.BagEquip, article)));
                return 0;
            });
            Assert.True(await client.PumpUntilAsync(() => client.World.Self.Int("BodyType") == dressed, Wait));
            // a garment takes their place, and they lie in the bag
            string dress = role % 2 == 0 ? Dress : WomansDress;
            On(account, s => { Assert.True(s.GiveItem(dress, 1)); return s.MoveGear(ViewId.BagEquip, SlotOf(s, ViewId.BagEquip, dress)); });
            On(account, s => { Assert.Contains(s.Bags[ViewId.BagEquip].Values, i => i.Name == article); Assert.Equal(1, Carried(s.Character)); return 0; });
        }
    }

    [ClientInstallFact]
    public async Task An_old_character_without_a_garment_wears_them_once_and_never_gets_a_second_set()
    {
        const string account = "clothesold";
        var (client, _) = await JoinAsync(account);
        client.Dispose();
        await LeftAsync(account);
        lock (Context.World.Sync)
        {
            CharacterRecord record = Context.Accounts.FindCharacter(account)!;
            Older(record);
            Assert.Equal(3401001, WornLook.Of(record).Body);
            Context.Accounts.Save();
        }
        var (again, said) = await JoinAsync(account);
        using (again)
        {
            Assert.Equal(StarterClothes.European, On(account, s => s.Bags[ViewId.Equipped][2].Name));
            Assert.Equal(3401001, again.World.Self.Int("BodyType"));
            Assert.True(await again.PumpUntilAsync(() => { lock (said) return said.Any(n => n.StartsWith("Your starter clothes are an article", StringComparison.Ordinal)); }, Wait));
            // thrown away: the next login brings no new ones, and he stays as he left
            On(account, s => { s.MoveGear(ViewId.Equipped, 2); Assert.True(s.ThrowAway(SlotOf(s, ViewId.BagEquip, StarterClothes.European), ViewId.BagEquip)); return 0; });
        }
        await LeftAsync(account);
        var (third, _) = await JoinAsync(account);
        using (third)
        {
            Assert.Equal(0, On(account, s => Carried(s.Character)));
            Assert.Equal(3401003, third.World.Self.Int("BodyType"));
        }
    }

    [ClientInstallFact]
    public async Task With_a_full_bag_they_wait_until_a_cell_is_free()
    {
        const string account = "clothesfull";
        var (client, _) = await JoinAsync(account);
        int look;
        using (client)
        {
            look = On(account, s =>
            {
                Older(s.Character);
                s.Character.HasStarterClothes = true; // no gift while the test arranges the bag
                Assert.True(s.MoveGear(ViewId.BagEquip, SlotOf(s, ViewId.BagEquip, Dress)));
                for (int slot = 1; slot <= s.BagCapacity; slot++) s.Bags[ViewId.BagEquip].TryAdd(slot, new ItemStack { Name = "IDName00000342", Amount = 1 });
                s.Character.HasStarterClothes = false;
                Context.Accounts.Save();
                return WornLook.Of(s.Character).Body;
            });
        }
        await LeftAsync(account);
        var (again, said) = await JoinAsync(account);
        using (again)
        {
            Assert.Equal(look, again.World.Self.Int("BodyType"));
            On(account, s => { Assert.False(s.Character.HasStarterClothes); Assert.Equal(0, Carried(s.Character)); return 0; });
            On(account, s => { Assert.True(s.ThrowAway(3, ViewId.BagEquip)); return 0; });
            Assert.True(await again.PumpUntilAsync(() => again.World.View(ViewId.BagEquip)!.Items.TryGetValue(3, out var item) && (item["Name"] as string) == StarterClothes.European, Wait), "not in the freed cell");
            Assert.True(await again.PumpUntilAsync(() => { lock (said) return said.Any(n => n.StartsWith("Your starter clothes are an article", StringComparison.Ordinal)); }, Wait));
            Assert.Equal(1, On(account, s => { s.Save(); return Carried(s.Character); }));
            Assert.Equal(look, again.World.Self.Int("BodyType"));
        }
    }

    [ClientInstallFact]
    public async Task No_silver_can_be_made_with_them()
    {
        const string account = "clothessell";
        MarketPricing pricing = MarketPricing.Of(Context);
        foreach (string article in new[] { StarterClothes.European, StarterClothes.Arabian })
        {
            Assert.Equal(100, pricing.NpcSell(article));
            Assert.Equal(0, pricing.NpcBuyBack(article));
            Assert.False(pricing.BotMayPay(article, 1, 1000));
            Assert.DoesNotContain(RecipeBook.For(Context.Settings).All, r => r.Name == article || r.Ingredients.Any(i => i.Name == article));
            Assert.Equal(0, ItemCatalog.Weight(article));
        }
        // every tailor who sells anything sells both
        foreach (NpcDefinition tailor in Context.Data.Npcs.Values.Where(n => n.Name == "Tailor" && n.Shop is { Count: > 0 }))
            Assert.True(tailor.Shop![ViewId.ShopEquip].Contains(StarterClothes.European) && tailor.Shop[ViewId.ShopEquip].Contains(StarterClothes.Arabian), $"tailor {tailor.Id}");
        var (client, notices) = await JoinAsync(account);
        using (client)
        {
            On(account, s =>
            {
                s.SetMoney(1000);
                s.OpenShop(Context.Data.Npcs[106].Shop!);
                Assert.Equal(0, s.SalePrice(StarterClothes.European));
                int shelf = Context.Data.Npcs[106].Shop![ViewId.ShopEquip].IndexOf(StarterClothes.European) + 1;
                Assert.True(s.BuyFromShop(ViewId.ShopEquip, shelf, 1));
                Assert.Equal(900, s.Money);
                int slot = SlotOf(s, ViewId.BagEquip, StarterClothes.European);
                Assert.True(s.SellToShop(ViewId.ShopEquip, ViewId.BagEquip, slot, 1));
                Assert.Equal(900, s.Money);
                Assert.True(s.Bags[ViewId.BagEquip].ContainsKey(slot));
                s.CloseShop();
                s.Consign(ViewId.BagEquip, slot);
                return 0;
            });
            Assert.True(await client.PumpUntilAsync(() => { lock (notices) return notices.Any(n => n.Contains("cannot go up for auction")) && notices.Any(n => n.StartsWith("No shop pays", StringComparison.Ordinal)); }, Wait),
                string.Join(" | ", notices));
        }
    }
}
