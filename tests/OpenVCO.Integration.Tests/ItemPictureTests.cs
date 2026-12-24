using OpenVCO.Client;
using OpenVCO.Protocol;
using VoyageCentury.Core.Data;
using VoyageCentury.Core.Persistence;
using VoyageCentury.Core.Protocol.Packets;
using VoyageCentury.Core.Protocol;
using VoyageCentury.Core.Sessions;
using Xunit;

namespace OpenVCO.Integration.Tests;

/// <summary>
/// The pictures of the articles that exist only for their buff (data/game/item-pictures.json): the Athens Apothecary showed
/// one red healing potion for everything he sells (player report by ghost35).
/// </summary>
[Collection("server")]
public sealed class ItemPictureTests
{
    private static readonly TimeSpan Wait = TimeSpan.FromSeconds(10);
    private readonly ServerFixture _fixture;

    public ItemPictureTests(ServerFixture fixture) => _fixture = fixture;

    private GameData Data => _fixture.Server!.Context.Data;

    [ClientInstallFact]
    public void Every_article_the_Apothecary_sells_has_its_own_picture()
    {
        List<string> shelf = Data.Npcs[GameData.ApothecaryId].Shop.SelectMany(tab => tab.Value).ToList();
        Assert.NotEmpty(shelf);
        List<string> plain = shelf.Where(item => Data.PhotoOf(item) is 0 or GeneratedContent.BuffArticlePhoto).ToList();
        Assert.True(plain.Count == 0, "no picture in item-pictures.json: " + string.Join(", ", plain));
        List<string> twice = shelf.GroupBy(Data.PhotoOf).Where(g => g.Count() > 1).Select(g => $"{g.Key}: {string.Join(", ", g)}").ToList();
        Assert.True(twice.Count == 0, "one picture for several articles: " + string.Join("; ", twice));
    }

    [ClientInstallFact]
    public void The_table_covers_every_buff_article_and_thrower_with_a_picture_the_client_has()
    {
        Dictionary<string, int> pictures = GeneratedContent.ArticlePictures(_fixture.Server!.Settings);
        List<string> articles = [.. GeneratedContent.BuffItemProps(_fixture.Server.Settings)!.Value.EnumerateObject().Select(p => p.Name), .. SeaWeapons.Throwers.Keys];
        Assert.Empty(articles.Except(pictures.Keys));
        Assert.Empty(pictures.Keys.Except(articles));
        string folder = Path.Combine(_fixture.Server.Settings.ClientPath, "resource", "TEXTURES", "prop");
        Assert.All(pictures, p => Assert.True(File.Exists(Path.Combine(folder, p.Value + ".tga.tx")), $"{p.Key}: no picture {p.Value}"));
    }

    [ClientInstallFact]
    public void Every_thrower_has_its_own_picture_and_none_shows_a_cannon()
    {
        List<int> throwers = SeaWeapons.Throwers.Keys.Select(Data.PhotoOf).ToList();
        Assert.Equal(40, throwers.Count);
        Assert.Equal(throwers.Count, throwers.Distinct().Count());
        Assert.Empty(throwers.Intersect(SeaNpcs.Load(_fixture.Server!.Settings).Cannons.Select(c => c.Photo)));
    }

    [ClientInstallFact]
    public void A_cannon_shows_the_picture_of_its_family_in_the_yard_the_ship_window_and_the_bag()
    {
        foreach (CannonDefinition cannon in SeaNpcs.Load(_fixture.Server!.Settings).Cannons.Where(c => Data.Items.Goods.ContainsKey(c.Name))) // boss guns are no articles
        {
            string name = Data.NameOf(cannon.Name);
            Assert.True(cannon.Photo == Data.PhotoOf(cannon.Name), $"{name}: seanpcs.json {cannon.Photo}, items.json {Data.PhotoOf(cannon.Name)}");
            Assert.True(ItemCatalog.Number(cannon.Name, "Photo", cannon.Photo) == cannon.Photo, $"{name}: itemprops.json has another picture");
            int[] family = name.Contains("Buckshot") ? [160103] : name.Contains("Dartling") || name.Contains("Quick Firer") ? [160102]
                : name.Contains("Howitzer") ? [160105] : [160101, 160105];
            Assert.True(family.Contains(cannon.Photo), $"{name} shows {cannon.Photo}");
        }
    }

    [ClientInstallFact]
    public Task A_buff_article_stored_with_the_old_red_potion_shows_its_new_picture_in_every_window()
        => ShowsInEveryWindow("oldpictures",
        [
            ("DJ003168", GeneratedContent.BuffArticlePhoto, 191239), // sailor flag
            ("IDName00003637", GeneratedContent.BuffArticlePhoto, GeneratedContent.BuffArticlePhoto), // the real healing potion
            ("DJ003160", 191215, 191215), // a copy with a picture of its own
        ]);

    [ClientInstallFact]
    public Task A_thrower_or_cannon_stored_with_the_shared_cannon_shows_its_new_picture_in_every_window()
        => ShowsInEveryWindow("oldcannons",
        [
            ("IDName00003604", SeaWeapons.ThrowerPhoto, 190591), // Greek Fire Thrower
            ("IDName_XZB003030", SeaWeapons.ThrowerPhoto, 160102), // Dictator Dartling Cannon
            ("IDName00000588", SeaWeapons.ThrowerPhoto, SeaWeapons.ThrowerPhoto), // the Light Cannon, whose picture it is
        ]);

    [ClientInstallFact]
    public async Task Fitted_cannons_and_throwers_show_their_picture_in_the_ship_window()
    {
        using GameClient client = await JoinAsync("fittedguns");
        var recast = typeof(ClientSession).GetMethod("RecastCannonCell", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!;
        On("fittedguns", s =>
        {
            s.EnsureShipState();
            s.Character.CannonName = "IDName_XZB003030";
            s.Character.CannonNameRight = "IDName_XZB003016";
            foreach (int side in new[] { 0, 1 }) recast.Invoke(s, [side]);
            s.SetShipCannons(1, 1);
            s.GmFitShipArm("IDName00003614"); // Smoke Thrower
            return 0;
        });
        object? Photo(string item) => client.World.View(SeaPackets.ShipEquipmentView)?.Items.Values.FirstOrDefault(i => Equals(i.GetValueOrDefault("Name"), item))?.GetValueOrDefault("Photo");
        Assert.True(await client.PumpUntilAsync(() => Photo("IDName_XZB003030") != null && Photo("IDName_XZB003016") != null && Photo("IDName00003614") != null, Wait), "the ship window lacks a gun or the thrower: " + string.Join(", ", client.World.View(SeaPackets.ShipEquipmentView)?.Items.Values.Select(i => $"{i.GetValueOrDefault("Name")}={i.GetValueOrDefault("Photo")}") ?? []));
        Assert.Equal((160102, 160103, 190601), (Convert.ToInt32(Photo("IDName_XZB003030")), Convert.ToInt32(Photo("IDName_XZB003016")), Convert.ToInt32(Photo("IDName00003614"))));
    }

    [ClientInstallFact]
    public async Task A_thrower_fitted_before_the_pictures_shows_its_own_in_the_ship_window()
    {
        using GameClient client = await JoinAsync("fittedarms");
        On("fittedarms", s => { s.GmFitShipArm("IDName00003604"); return 0; }); // the ship keeps only the article's name
        object? Photo() => client.World.View(SeaPackets.ShipEquipmentView)?.Items.Values.FirstOrDefault(i => Equals(i.GetValueOrDefault("Name"), "IDName00003604"))?.GetValueOrDefault("Photo");
        Assert.True(await client.PumpUntilAsync(() => Photo() != null, Wait), "no Greek Fire Thrower in the hook cell");
        Assert.Equal(190591, Convert.ToInt32(Photo()));
    }

    private T On<T>(string name, Func<ClientSession, T> action)
    {
        var world = _fixture.Server!.Context.World;
        lock (world.Sync) return action(world.Sessions.First(s => s.Name == name));
    }

    private async Task<GameClient> JoinAsync(string name)
    {
        var client = new GameClient(new GameClientOptions
        {
            Host = "127.0.0.1", ListPort = _fixture.Server!.ListPort, Account = name, Password = "secret", ClientVersion = ProtocolVersion.V070,
        });
        await client.JoinAsync(name);
        Assert.True(await client.PumpUntilAsync(() => client.World.Self.MoveCount > 0 && client.World.View(ViewId.BagItems) != null, Wait), "not in the world");
        return client;
    }

    private async Task ShowsInEveryWindow(string player, (string Item, int Saved, int Shown)[] articles)
    {
        using GameClient client = await JoinAsync(player);
        var resend = typeof(ClientSession).GetMethod("SendInventory", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!;
        T On<T>(Func<ClientSession, T> action) => this.On(player, action);
        ItemStack[] Copies() => [.. articles.Select(a => new ItemStack { Name = a.Item, Photo = a.Saved, Amount = 1 })];
        async Task Shows(int view, string window)
        {
            int? Photo(string item) => client.World.View(view)?.Items.Values.Where(i => Equals(i.GetValueOrDefault("Name"), item)).Select(i => (int?)Convert.ToInt32(i["Photo"])).FirstOrDefault();
            Assert.True(await client.PumpUntilAsync(() => articles.All(a => Photo(a.Item) != null), Wait), window + ": articles missing");
            Assert.All(articles, a => Assert.True(Photo(a.Item) == a.Shown, $"{window}: {Data.NameOf(a.Item)} shows {Photo(a.Item)}"));
        }

        Systems070Directory house = Systems070Directory.Of(_fixture.Server.Context);
        try
        {
            On(s =>
            {
                s.Items.Clear();
                int slot = 0;
                foreach (ItemStack copy in Copies()) s.Items[++slot] = copy;
                resend.Invoke(s, null);
                return 0;
            });
            await Shows(ViewId.BagItems, "bag");

            On(s => { foreach (ItemStack copy in Copies()) Assert.True(s.WarehouseStore(copy)); s.OpenWarehouse(0); return 0; });
            await Shows(ViewId.Warehouse, "warehouse");

            On(s =>
            {
                foreach (ItemStack copy in Copies()) s.Character.Parcels.Add(new ParcelEntry { Sender = "Tester", Date = "2026-12-24", Message = "", Item = copy });
                s.SendParcels();
                return 0;
            });
            await Shows(ClientSession.ParcelView, "letter");

            On(s =>
            {
                foreach (int slot in s.Items.Keys.Order().ToList()) s.StallSell(ViewId.BagItems, slot, 1, 50);
                return 0;
            });
            await Shows(ClientSession.StallView, "stall");

            On(s => { foreach (ItemStack copy in Copies()) house.List(s.Name, copy.Name, copy.Photo, copy.Amount, 500, 24, copy: copy, save: false); return 0; });
            client.Command("AskPostSellOpen");
            client.Command("AskPostSellPageSell");
            await Shows(ClientSession.AuctionOwnView, "auction, own lots");
            client.Command("AskPostSellPageSearch");
            client.Command("AskPostSellSearch 0 ");
            await Shows(ClientSession.AuctionResultsView, "auction, search");

            // only what is sent changes: every stored copy keeps its number
            foreach ((string item, int saved, _) in articles)
                On(s =>
                {
                    Assert.Equal(saved, s.Items.Values.First(i => i.Name == item).Photo);
                    Assert.Equal(saved, s.Character.Warehouse.Values.First(i => i.Name == item).Photo);
                    Assert.Equal(saved, s.Character.Parcels.First(p => p.Item.Name == item).Item.Photo);
                    Assert.Equal(saved, house.Lots.First(l => l.Seller == s.Name && l.Item == item).Photo);
                    return 0;
                });
        }
        finally
        {
            On(s => { foreach (AuctionLot lot in house.Lots.Where(l => l.Seller == s.Name).ToList()) house.Remove(lot); return 0; });
        }
    }
}
