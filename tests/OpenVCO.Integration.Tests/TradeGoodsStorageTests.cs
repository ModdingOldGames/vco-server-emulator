using OpenVCO.Client;
using OpenVCO.Protocol;
using VoyageCentury.Core.Data;
using VoyageCentury.Core.Hosting;
using VoyageCentury.Core.Persistence;
using VoyageCentury.Core.Sessions;
using Xunit;

namespace OpenVCO.Integration.Tests;

/// <summary>
/// Trade goods bought from a Trader travel in the ship's cabin and nowhere else: no way out of the cabin but a sale, so they
/// never reach the bag, and with it the warehouse, the account storage, the mail, a stall or an exchange, which all reach
/// other cities without the ship. What a player gathers, loots or is given for a quest lies in the bag and can be stored.
/// </summary>
[Collection("server")]
public sealed class TradeGoodsStorageTests
{
    private const string Beer = "IDName00003443";   // sold on port markets
    private const string Coffee = "IDName00000266"; // market good, crop, gathered and a crafting material
    private static readonly TimeSpan Wait = TimeSpan.FromSeconds(10);
    private readonly ServerFixture _fixture;

    public TradeGoodsStorageTests(ServerFixture fixture) => _fixture = fixture;

    private ServerContext Context => _fixture.Server!.Context;

    private T On<T>(string name, Func<ClientSession, T> action)
    {
        lock (Context.World.Sync) return action(Context.World.Sessions.First(s => s.Name == name));
    }

    private async Task<(GameClient Client, List<string> Notices)> JoinAsync(string account, bool openVco = true)
    {
        var client = new GameClient(new GameClientOptions { Host = "127.0.0.1", ListPort = _fixture.Server!.ListPort, Account = account, Password = "secret", DrawsItemModels = openVco });
        var notices = new List<string>();
        client.SystemMessageReceived += m => { lock (notices) notices.Add(m.Text); };
        await client.JoinAsync(account);
        Assert.True(await client.PumpUntilAsync(() => client.World.Self.MoveCount > 0 && client.World.View(ViewId.BagItems) != null, Wait), "not in the world");
        return (client, notices);
    }

    private static Task Pump(GameClient client, int ms) => client.PumpUntilAsync(() => false, TimeSpan.FromMilliseconds(ms));

    private static bool Heard(List<string> notices, string text)
    {
        lock (notices) return notices.Any(n => n.Contains(text, StringComparison.OrdinalIgnoreCase));
    }

    /// <summary>The bag, both boxes, own lots and parcels: everywhere a piece could be and still reach another city without the ship.</summary>
    private static int OutsideTheCabin(ClientSession s, string item)
        => s.Items.Values.Concat(s.Bags.Where(p => p.Key != ViewId.Cargo).SelectMany(p => p.Value.Values))
               .Concat(s.Character.Warehouse.Values).Concat(s.SharedStorage.Values).Concat(s.Character.Parcels.Select(p => p.Item))
               .Where(i => i.Name == item).Sum(i => i.Amount)
           + Systems070Directory.Of(s.Context).Lots.Where(l => l.Seller == s.Name && l.Item == item).Sum(l => l.Amount);

    private static void LoadCabin(ClientSession s)
    {
        s.Cargo[1] = new ItemStack { Name = Beer, Photo = s.Context.Data.PhotoOf(Beer), Amount = 5, Cost = 100 };
        GoToDocker(s);
    }

    /// <summary>Beside the Docker, the cabin within reach.</summary>
    private static void GoToDocker(ClientSession s)
    {
        NpcDefinition docker = s.Context.Data.Npcs.Values.First(n => n.Scene == s.Scene && n.Options.Any(o => o.Action == DialogueAction.Sail));
        s.TeleportTo(docker.X, docker.Z);
        Assert.True(s.NearOwnShip());
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Bought_goods_cannot_go_from_the_cabin_into_a_box(bool shared)
    {
        string name = shared ? "goodsbox2" : "goodsbox1";
        var (client, notices) = await JoinAsync(name);
        using var _c = client;
        On(name, s => { LoadCabin(s); return 0; });
        client.Command($"Select {ViewId.Cargo} 2 1");
        await Pump(client, 300);
        On(name, s => { s.OpenWarehouse(0, shared); return 0; });
        foreach (string command in new[]
        {
            $"Select {ViewId.Cargo} 0 1", $"Select {ViewId.Cargo} 2 1", $"Select {ViewId.Warehouse} 0 1",
            $"TakeUp {ViewId.Cargo} 1 2", $"Select {ViewId.Warehouse} 0 1",
            $"MoveShipItem {ViewId.Cargo} 1 0", $"MoveShipItem {ViewId.Cargo} 1 {ViewId.BagItems}",
        }) client.Command(command);
        await Pump(client, 600);
        Assert.Equal(0, On(name, s => OutsideTheCabin(s, Beer)));
        Assert.Equal(5, On(name, s => s.Cargo[1].Amount));
        Assert.True(Heard(notices, "Trade goods stay in the ship's cabin"), string.Join(" | ", notices));
        Assert.True(Heard(notices, "Trade goods can't be stored"), string.Join(" | ", notices));
    }

    [Fact]
    public async Task Bought_goods_cannot_leave_the_cabin_through_the_auction_house()
    {
        // put up in one city, taken back in another: the goods came back into the bag, and from there into the warehouse
        var (client, notices) = await JoinAsync("goodslot");
        using var _c = client;
        On("goodslot", s => { LoadCabin(s); return 0; });
        client.Command("AskPostSellOpen");
        client.Command($"AskPostSellPut {ViewId.Cargo} 1");
        client.Command("AskPostSellSell 3 500 24");
        client.Command("AskPostSellPageSell");
        client.Command("AskPostSellUnSell 1");
        await Pump(client, 800);
        Assert.Equal(0, On("goodslot", s => OutsideTheCabin(s, Beer)));
        Assert.Equal(5, On("goodslot", s => s.Cargo[1].Amount));
        Assert.True(Heard(notices, "Trade goods stay in the ship's cabin"), string.Join(" | ", notices));
    }

    [Fact]
    public async Task Gathered_goods_in_the_bag_can_be_stored()
    {
        var (client, _) = await JoinAsync("goodsgather");
        using var _c = client;
        int slot = On("goodsgather", s =>
        {
            int free = Enumerable.Range(1, s.BagCapacity).First(i => !s.Items.ContainsKey(i));
            s.Items[free] = new ItemStack { Name = Coffee, Photo = s.Context.Data.PhotoOf(Coffee), Amount = 4 };
            s.OpenWarehouse(0);
            return free;
        });
        client.Command($"Select {ViewId.BagItems} 0 {slot}");
        await Pump(client, 400);
        Assert.Equal(4, On("goodsgather", s => s.Character.Warehouse.Values.Where(i => i.Name == Coffee).Sum(i => i.Amount)));
    }

    private static void Give(ClientSession s, int amount)
    {
        s.Items[Enumerable.Range(1, s.BagCapacity).First(i => !s.Items.ContainsKey(i))] = new ItemStack { Name = Coffee, Photo = s.Context.Data.PhotoOf(Coffee), Amount = amount };
    }

    private static int InBag(ClientSession s, string item) => s.Items.Values.Where(i => i.Name == item).Sum(i => i.Amount);

    private static int InCabin(ClientSession s, string item) => s.Cargo.Values.Where(i => i.Name == item).Sum(i => i.Amount);

    private static void OpenTrader(ClientSession s)
    {
        NpcDefinition trader = s.Context.Data.Npcs.Values.First(n => n.Scene / 1000 == 1024 && n.Shop?.ContainsKey(ViewId.TradeGoods) == true);
        s.OpenShop(trader.Shop!);
    }

    [Fact]
    public async Task Gathered_goods_stay_in_the_bag_and_a_trader_buys_them_there_at_the_same_price()
    {
        var (client, _) = await JoinAsync("goodsell");
        On("goodsell", s => { Give(s, 4); s.Save(); return 0; });
        client.Dispose();
        await Task.Delay(500);
        (client, _) = await JoinAsync("goodsell");
        using var _c = client;
        Assert.Equal(4, On("goodsell", s => InBag(s, Coffee)));
        (int slot, int price, int cabinPrice, int money, long exp) = On("goodsell", s =>
        {
            OpenTrader(s);
            Assert.Equal(4, InBag(s, Coffee));
            Assert.Equal(0, InCabin(s, Coffee));
            s.Cargo[6] = new ItemStack { Name = Coffee, Amount = 1 };
            int cabin = s.SalePrice(Coffee);
            s.Cargo.Remove(6);
            return (s.Items.First(p => p.Value.Name == Coffee).Key, s.SalePrice(Coffee), cabin, s.Money, Eloquence(s));
        });
        Assert.Equal(cabinPrice, price);
        Assert.True(await client.PumpUntilAsync(() => client.World.View(ViewId.BagItems)?.Items.GetValueOrDefault(slot)?.GetValueOrDefault("ShowPrice") is { } shown && Convert.ToInt32(shown) == price, Wait), "no price on the goods in the bag");
        client.Command($"Sell {ViewId.TradeGoods} {ViewId.BagItems} {slot} 4");
        await Pump(client, 500);
        Assert.Equal(0, On("goodsell", s => InBag(s, Coffee)));
        Assert.Equal(money + 4 * price, On("goodsell", s => s.Money));
        Assert.Equal(exp, On("goodsell", Eloquence));
    }

    /// <summary>A save of rc12 with goods in the bag and an overfull cabin: nothing is lost, the bag no longer weighs on the ship,
    /// and the captain can sell from both.</summary>
    [Fact]
    public async Task Goods_of_an_older_save_stay_where_they_lay()
    {
        var (client, _) = await JoinAsync("goodsold");
        On("goodsold", s =>
        {
            Give(s, 500);
            s.Cargo[1] = new ItemStack { Name = Beer, Photo = s.Context.Data.PhotoOf(Beer), Amount = 200, Cost = 100 };
            s.Cargo[2] = new ItemStack { Name = Coffee, Photo = s.Context.Data.PhotoOf(Coffee), Amount = 7 };
            s.Save();
            return 0;
        });
        client.Dispose();
        await Task.Delay(500);
        (client, _) = await JoinAsync("goodsold");
        using var _c = client;
        On("goodsold", s =>
        {
            Assert.Equal((500, 7, 200), (InBag(s, Coffee), InCabin(s, Coffee), InCabin(s, Beer)));
            float aboard = s.Bags.Where(p => ClientSession.IsShipHold(p.Key)).SelectMany(p => p.Value.Values).Sum(i => ItemCatalog.Weight(i.Name) * i.Amount);
            Assert.Equal(aboard, s.ShipLoad, 0.51f);
            Assert.True(Convert.ToSingle(s.Properties["Load"]) > Convert.ToSingle(s.Properties["LoadMax"]), "not overloaded: the test proves nothing");
            OpenTrader(s);
            return 0;
        });
        int slot = On("goodsold", s => s.Items.First(p => p.Value.Name == Coffee).Key);
        client.Command($"Sell {ViewId.TradeGoods} {ViewId.BagItems} {slot} 500");
        client.Command($"Sell {ViewId.TradeGoods} {ViewId.Cargo} 1 200");
        Assert.True(await client.PumpUntilAsync(() => On("goodsold", s => InBag(s, Coffee) + InCabin(s, Beer)) == 0, Wait), "goods could not be sold");
    }

    /// <summary>A simulated bot's finds lie in its bag at the same light weight and leave its hold free; goods an older record has
    /// in the hold still count and can be handed in.</summary>
    [Fact]
    public void A_bots_finds_weigh_as_a_players()
    {
        var progress = new VoyageCentury.Core.Population.RecordProgress(Context.Data, v070: true);
        var record = new CharacterRecord { Name = "goodsbot" };
        progress.EnsureBags(record);
        float before = progress.Load(record);
        Assert.True(progress.AddItem(record, Coffee, 11));
        Assert.Equal(before + 11 * ItemCatalog.FoundGoodsWeight, progress.Load(record), 2);
        Assert.Equal(0, VoyageCentury.Core.Population.RecordProgress.HoldWeight(record));
        record.Bags![ViewId.Cargo][1] = new ItemStack { Name = Coffee, Amount = 5 };
        Assert.Equal(16, progress.Count(record, Coffee));
        Assert.Equal(14, progress.RemoveItem(record, Coffee, 14));
        Assert.Equal(2, progress.Count(record, Coffee));
    }

    private static long Eloquence(ClientSession s)
    {
        return s.SkillLevel("SKILL_SPEECHCRAFT") * 1000000L + s.Character.SkillExperience.GetValueOrDefault("SKILL_SPEECHCRAFT");
    }

    [Fact]
    public async Task The_original_client_finds_its_goods_in_the_cabin_as_many_as_the_ship_can_load()
    {
        var (client, _) = await JoinAsync("goods070", openVco: false);
        using var _c = client;
        int loaded = 0;
        int slot = On("goods070", s =>
        {
            int fits = (int)((s.ShipLoadMax - s.ShipLoad) / ItemCatalog.Weight(Coffee));
            Give(s, fits + 4);
            OpenTrader(s);
            Assert.Equal((4, fits), (InBag(s, Coffee), InCabin(s, Coffee)));
            loaded = fits;
            Assert.True(s.ShipLoad <= s.ShipLoadMax);
            s.CloseShop();
            GoToDocker(s);
            return s.Cargo.First(p => p.Value.Name == Coffee).Key;
        });
        client.Command($"Select {ViewId.Cargo} 2 {slot}");
        await Pump(client, 400);
        Assert.Equal((loaded + 4, 0), On("goods070", s => (InBag(s, Coffee), InCabin(s, Coffee))));
    }

    [Fact]
    public async Task Bought_goods_among_gathered_ones_stay_bought()
    {
        var (client, _) = await JoinAsync("goodsmix");
        using var _c = client;
        On("goodsmix", s =>
        {
            OpenTrader(s);
            (int view, int index, string good) = s.Context.Data.Npcs.Values.First(n => n.Scene / 1000 == 1024 && n.Shop?.ContainsKey(ViewId.TradeGoods) == true)
                .Shop![ViewId.TradeGoods].Select((name, i) => (ViewId.TradeGoods, i + 1, name)).First(g => ItemCatalog.Number(g.name, "Level", 1) <= 1);
            s.SetMoney(100000);
            // a free slot: the bought crates get their own stack, the salvaged ones may still leave
            s.Cargo.Clear();
            s.Cargo[1] = new ItemStack { Name = good, Amount = 2 };
            Assert.True(s.BuyFromShop(view, index, 1));
            Assert.Equal(2, s.Cargo.Count);
            Assert.False(s.Bought(s.Cargo[1]));
            Assert.True(s.Bought(s.Cargo[2]));
            // no free slot: one stack, and it counts as bought however little it cost on average
            s.Cargo.Clear();
            for (int i = 2; i <= ViewId.CargoSlots; i++) s.Cargo[i] = new ItemStack { Name = "DJ007069", Amount = 1 };
            s.Cargo[1] = new ItemStack { Name = good, Amount = 1000 };
            s.Character.Items!.Clear();
            typeof(ClientSession).GetMethod("AddBought", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)!
                .Invoke(s, [ViewId.Cargo, ViewId.CargoSlots, new ShopEntry(good, 0, 20), 1, 20]);
            Assert.Equal(1001, s.Cargo[1].Amount);
            Assert.True(s.Bought(s.Cargo[1]));
            return 0;
        });
    }

    private const int Home = 1024, Far = 1007001; // Athens, London City

    private async Task GoAsync(GameClient client, string name, int scene)
    {
        On(name, s => { s.Travel(scene); return 0; });
        Assert.True(await client.PumpUntilAsync(() => client.World.SceneId == scene && client.World.Self.MoveCount > 0, Wait), $"not in {scene}");
        await Pump(client, 300);
    }

    [Fact]
    public async Task Return_home_and_sense_are_refused_with_bought_goods_only()
    {
        var (client, notices) = await JoinAsync("goodshome");
        using var _c = client;
        var (friend, _) = await JoinAsync("goodsfriend");
        using var _f = friend;
        await GoAsync(client, "goodshome", Far);
        On("goodshome", s =>
        {
            Assert.True(s.HarbourWithinReach());
            s.Cargo[1] = new ItemStack { Name = Beer, Amount = 5, Cost = 100 };
            return 0;
        });
        client.Command("GoHome");
        await Pump(client, 500);
        Assert.Equal(Far, On("goodshome", s => s.Scene));
        Assert.True(Heard(notices, "You can't travel this way with trade goods aboard."), string.Join(" | ", notices));
        Assert.False(On("goodshome", s => Sense(s, "goodsfriend")));
        Assert.Equal(Far, On("goodshome", s => s.Scene));
        // salvaged or gathered goods hold nobody back
        On("goodshome", s => s.Cargo[1].Cost = 0);
        client.Command("GoHome");
        Assert.True(await client.PumpUntilAsync(() => client.World.SceneId / 1000 == Home, Wait), "still held back");
        await Pump(client, 300);
        await GoAsync(client, "goodshome", Far);
        Assert.True(On("goodshome", s => Sense(s, "goodsfriend")));
        Assert.True(await client.PumpUntilAsync(() => client.World.SceneId / 1000 == Home, Wait), "sense");
        await Pump(client, 300);
        // inside the home city nothing travels
        On("goodshome", s => s.Cargo[1].Cost = 100);
        await GoAsync(client, "goodshome", 1024001);
        int start = On("goodshome", s => s.Context.Settings.World.StartScene);
        client.Command("GoHome");
        Assert.True(await client.PumpUntilAsync(() => On("goodshome", s => s.Scene) == start, Wait), "refused inside the home city");
    }

    private static bool Sense(ClientSession s, string name)
        => (bool)typeof(ClientSession).GetMethod("PetSense", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)!.Invoke(s, [name])!;

    [Fact]
    public async Task A_captain_with_goods_leaves_an_instance_by_its_door_and_a_dead_end_for_home()
    {
        var (client, _) = await JoinAsync("goodsstuck");
        using var _c = client;
        InstanceDefinition hall = On("goodsstuck", s => InstanceDirectory.Of(s.Context).Data.Instances.First(i => i.Floors.Count > 0 && i.Entry / 1000 != Home
            && s.Context.Data.Scenes.Exists(i.Floors[0]) && s.Context.Data.Scenes.Exists(i.Entry)));
        On("goodsstuck", s =>
        {
            s.Cargo[1] = new ItemStack { Name = Beer, Amount = 5, Cost = 100 };
            InstanceDirectory directory = InstanceDirectory.Of(s.Context);
            directory.Send(s, directory.Open(hall, s.Name));
            s.Travel(hall.Floors[0]);
            return 0;
        });
        await Pump(client, 1500);
        Assert.NotEqual(0, On("goodsstuck", s => s.Copy));
        client.Command("GoHome");
        Assert.True(await client.PumpUntilAsync(() => On("goodsstuck", s => s.Scene == hall.Entry && s.Copy == 0), Wait), $"scene {On("goodsstuck", s => s.Scene)}");
        await Pump(client, 500);
        // walled in: no walkable ground near him, so no way to London's Docker
        await GoAsync(client, "goodsstuck", Far);
        On("goodsstuck", s => { s.TeleportTo(9000, 9000); return 0; });
        await Pump(client, 500);
        Assert.False(On("goodsstuck", s => s.HarbourWithinReach()));
        client.Command("GoHome");
        Assert.True(await client.PumpUntilAsync(() => On("goodsstuck", s => s.Scene / 1000 == Home), Wait), $"trapped in {On("goodsstuck", s => s.Scene)}");
        Assert.Equal(5, On("goodsstuck", s => s.Cargo[1].Amount));
    }

    /// <summary>Every place a captain can stand in has a way to a Docker or a berth, so a refused "Return home" is never a trap.</summary>
    [Fact]
    public async Task Every_place_on_land_has_a_way_to_a_harbour()
    {
        var (client, _) = await JoinAsync("goodsways");
        using var _c = client;
        List<string> without = On("goodsways", s =>
        {
            SceneLinkData links = SceneLinks.Load(s.Context.Settings);
            var good = s.Context.Data.Npcs.Values.Where(n => n.Options.Any(o => o.Action == DialogueAction.Sail)).Select(n => n.Scene)
                .Concat(links.Links.Where(l => l.TargetScene > 0 && (l.Sail || s.Context.Data.Scenes.IsSea(l.TargetScene))).Select(l => l.Scene)).ToHashSet();
            var instances = InstanceDirectory.Of(s.Context).Data.Instances.SelectMany(i => i.Floors)
                .Concat(OverlandBook.For(s.Context.Settings).Trips.SelectMany(t => t.Stops).Select(stop => stop.Map)).ToHashSet(); // one goes home from there: OverlandTests
            bool Reaches(int scene)
            {
                var seen = new HashSet<int> { scene };
                var next = new Queue<int>(seen);
                while (next.TryDequeue(out int at))
                {
                    if (good.Contains(at)) return true;
                    foreach (SceneLink link in links.InScene(at).Where(l => l.TargetScene > 0 && l.Instance.Length == 0 && l.Fee <= 0 && l.RequiredItem.Length == 0))
                        if (seen.Add(link.TargetScene)) next.Enqueue(link.TargetScene);
                }
                return false;
            }
            return links.Links.Select(l => l.Scene).Concat(s.Context.Data.Npcs.Values.Select(n => n.Scene)).Distinct()
                .Where(id => s.Context.Data.Scenes.Exists(id) && !s.Context.Data.Scenes.IsSea(id) && !instances.Contains(id) && !Reaches(id))
                .Order().Select(id => id.ToString()).ToList();
        });
        Assert.True(without.Count == 0, "no free way to a harbour from: " + string.Join(", ", without));
    }
}
