using OpenVCO.Bots.Behaviours;
using OpenVCO.Bots.Knowledge;
using OpenVCO.Bots.Autopilot;
using OpenVCO.Client;
using OpenVCO.Protocol;
using VoyageCentury.Core.Data;
using VoyageCentury.Core.Protocol.Packets;
using VoyageCentury.Core.Persistence;
using VoyageCentury.Core.Sessions;
using Xunit;
using Xunit.Abstractions;

namespace OpenVCO.Integration.Tests;

/// <summary>
/// UnloadBehaviour (OpenVCO.Bots): a bot whose bag is past 75 % of its running load puts its valuables up at the auction
/// house, sells to a shop and stores reserved materials at the warehouse until it is light again.
/// </summary>
[Collection("server")]
public sealed class UnloadTests
{
    private static readonly TimeSpan Wait = TimeSpan.FromSeconds(10);
    private readonly ServerFixture _fixture;
    private readonly ITestOutputHelper _output;

    public UnloadTests(ServerFixture fixture, ITestOutputHelper output)
    {
        _fixture = fixture;
        _output = output;
    }

    private static readonly Lazy<WorldAtlas> LazyAtlas = new(() => WorldAtlas.Load(Path.Combine(TestEnvironment.RepositoryRoot, "data", "game"),
        OpenVCO.Formats.ClientVersion.GeneratedFolderName(OpenVCO.Formats.ClientVersion.Detect(TestEnvironment.ClientPath))));

    private World World => _fixture.Server!.Context.World;

    private void Say(string line)
    {
        try { _output.WriteLine($"{GameClock.Now:HH:mm:ss.f} {line}"); } catch (InvalidOperationException) { }
    }

    private T OnServer<T>(string name, Func<ClientSession, T> action)
    {
        lock (World.Sync) return action(World.Sessions.Single(s => s.Name == name));
    }

    [ClientInstallFact]
    public async Task Heavy_bag_goes_to_the_auction_house_the_shop_and_the_warehouse()
    {
        const string name = "Itunload";
        using var client = new GameClient(new GameClientOptions { Host = "127.0.0.1", ListPort = _fixture.Server!.ListPort, Account = "itunload", Password = "secret" });
        client.SystemMessageReceived += m => Say("[sys] " + m.Text);
        await client.JoinAsync(name);
        Assert.True(await client.PumpUntilAsync(() => client.World.Self.MoveCount > 0 && client.World.Views.Count > 0, Wait), "not in the world");
        client.Say("/go 1024001");
        Assert.True(await client.PumpUntilAsync(() => client.World.SceneId == 1024001 && client.World.Self.MoveCount > 0, Wait), "not in the city");

        var data = _fixture.Server.Context.Data;
        bool Article(string item) => ItemCatalog.Number(item, "ItemType") != SeaPackets.ItemTypeGoods && ItemCatalog.Number(item, "Weight") >= 1
            && data.Items.Goods.ContainsKey(item) && ItemCatalog.Number(item, "Level", 1) <= 1;
        var articles = ItemCatalog.Names.Where(Article).ToList();
        var heals = LazyAtlas.Value;
        string valuable = articles.Where(i => data.PriceOf(i) >= 1000 && !heals.Restores(i)).OrderBy(i => ItemCatalog.Number(i, "Weight")).First();
        string heavy = articles.Where(i => i != valuable && data.PriceOf(i) > 0 && data.PriceOf(i) < 500 && !heals.Restores(i)).OrderByDescending(i => ItemCatalog.Number(i, "Weight")).First();
        string material = articles.Where(i => i != valuable && i != heavy && data.PriceOf(i) < 500 && !heals.Restores(i)).OrderByDescending(i => ItemCatalog.Number(i, "Weight")).First();
        int w(string i) => ItemCatalog.Number(i, "Weight");
        Say($"valuable {valuable} (price {data.PriceOf(valuable)}, weight {w(valuable)}), heavy {heavy} (weight {w(heavy)}), material {material} (weight {w(material)})");
        float max = OnServer(name, s => { s.RefreshLoad(); return Convert.ToSingle(s.Properties.GetValueOrDefault("LoadMax", 100f)); });
        // the shop takes the heavy article, the reserved material (60 %) still leaves the bag heavy: the warehouse takes it
        int heavyCount = Math.Max(1, (int)(max * 0.3f / w(heavy)));
        int materialCount = Math.Max(1, (int)Math.Ceiling(max * 0.6f / w(material)));
        OnServer(name, s =>
        {
            s.GiveItem(valuable, 1);
            s.GiveItem(heavy, heavyCount);
            s.GiveItem(material, materialCount);
            s.RefreshLoad();
            return 0;
        });
        var again = client;
        Assert.True(await again.PumpUntilAsync(() => again.World.Self.Int("Load") >= max * 0.8f, Wait), "the load did not arrive: " + again.World.Self.Int("Load"));
        var pilot = new PlayerAutopilot(again, LazyAtlas.Value, TestEnvironment.ClientPath, Say, seed: 7);
        var c = pilot.Context;
        c.Memory[SellLootBehaviour.ReservedKey] = new HashSet<string> { material };
        var unload = new UnloadBehaviour();
        float before = UnloadBehaviour.Share(c);
        Say($"load {again.World.Self.Int("Load")} / {again.World.Self.Int("LoadMax")}");
        Assert.True(unload.Score(c) > 0, "not heavy");
        int money = again.World.Self.Int("Money");
        unload.Start(c);
        BehaviourResult result = BehaviourResult.Running;
        DateTime deadline = GameClock.UtcNow.AddSeconds(240);
        while (GameClock.UtcNow < deadline && result == BehaviourResult.Running)
        {
            again.Pump();
            pilot.Tick();
            result = unload.Tick(c);
            await Task.Delay(100);
        }
        Say("bag after: " + OnServer(name, s => string.Join(", ", s.Character.Items.Values.Select(i => $"{i.Name} x{i.Amount} w{ItemCatalog.Number(i.Name, "Weight")} t{ItemCatalog.Number(i.Name, "ItemType")}"))));
        Say("gear bag: " + OnServer(name, s => string.Join(", ", (s.Character.Bags.TryGetValue(ViewId.BagEquip, out var g) ? (IEnumerable<ItemStack>)g.Values : Enumerable.Empty<ItemStack>()).Select(i => $"{i.Name} x{i.Amount} w{ItemCatalog.Number(i.Name, "Weight")}"))));
        Say("warehouse: " + OnServer(name, s => string.Join(", ", s.Character.Warehouse.Values.Select(i => $"{i.Name} x{i.Amount}"))));
        Say($"result {result}; load {UnloadBehaviour.Share(c):P0} (from {before:P0})");
        Assert.Equal(BehaviourResult.Done, result);
        var lots = VoyageCentury.Core.Sessions.Systems070Directory.Of(_fixture.Server.Context).Lots.Where(l => l.Seller == name).ToList();
        Assert.Contains(lots, l => l.Item == valuable);
        Assert.DoesNotContain(lots, l => heals.Restores(l.Item));
        Assert.True(again.World.Self.Int("Money") > money, "nothing sold");
        Assert.True(OnServer(name, s => s.Character.Warehouse.Values.Any(i => i.Name == material)), "the material was not stored");
        Assert.True(UnloadBehaviour.Share(c) <= 0.5f, "still heavy");
    }

    /// <summary>Odd finds, one a slot, fill a light bag: the bot parts with them, but not with the article its quest asks for.</summary>
    [ClientInstallFact]
    public async Task A_light_bag_without_a_free_slot_is_unloaded_too()
    {
        const string name = "Itcrowded";
        using var client = new GameClient(new GameClientOptions { Host = "127.0.0.1", ListPort = _fixture.Server!.ListPort, Account = "itcrowded", Password = "secret" });
        await client.JoinAsync(name);
        Assert.True(await client.PumpUntilAsync(() => client.World.Self.MoveCount > 0 && client.World.Views.Count > 0, Wait), "not in the world");
        client.Say("/go 1024001");
        Assert.True(await client.PumpUntilAsync(() => client.World.SceneId == 1024001 && client.World.Self.MoveCount > 0, Wait), "not in the city");
        var data = _fixture.Server.Context.Data;
        var pilot = new PlayerAutopilot(client, LazyAtlas.Value, TestEnvironment.ClientPath, Say, seed: 7);
        var c = pilot.Context;
        var unload = new UnloadBehaviour();
        pilot.Tick();
        Assert.Equal(0, unload.Score(c));
        string[] finds = ItemCatalog.Names.Where(i => i.StartsWith("IDName0", StringComparison.Ordinal) && ItemCatalog.Number(i, "Weight") <= 1 && data.PriceOf(i) is > 0 and < 1000
            && ItemCatalog.Number(i, "ItemType") != SeaPackets.ItemTypeGoods && ItemCatalog.Text(i, "GoodsType") is not ("Medicine" or "Provision" or "Material") && !LazyAtlas.Value.Restores(i)).ToArray();
        int given = 0;
        Say($"{finds.Length} kinds of finds");
        OnServer(name, s =>
        {
            foreach (string item in finds)
            {
                if (s.Character.Items.Count >= ViewId.BagBaseSlots) break;
                if (!s.Character.Items.Values.Any(i => i.Name == item) && s.GiveItem(item, 1)) given++;
            }
            s.RefreshLoad();
            return 0;
        });
        Assert.True(await client.PumpUntilAsync(() => c.See.BagFree <= 2, Wait), $"the bag did not fill ({given} given, {c.See.BagFree} free)");
        Assert.True(UnloadBehaviour.Share(c) < 0.75f, "heavy, not only full");
        string quest = c.See.Bag.Last().Name;
        c.Memory[SellLootBehaviour.ReservedKey] = new HashSet<string> { quest };
        Assert.True(unload.Score(c) > 0, "a full bag is left alone");
        unload.Start(c);
        BehaviourResult result = BehaviourResult.Running;
        DateTime deadline = GameClock.UtcNow.AddSeconds(240);
        while (GameClock.UtcNow < deadline && result == BehaviourResult.Running)
        {
            client.Pump();
            pilot.Tick();
            result = unload.Tick(c);
            await Task.Delay(100);
        }
        Say($"result {result}; {given} finds given, {c.See.BagFree} slots free");
        Assert.Equal(BehaviourResult.Done, result);
        Assert.True(c.See.BagFree >= unload.RoomySlots, $"only {c.See.BagFree} slots free");
        Assert.Contains(c.See.Bag, i => i.Name == quest);
        Assert.Equal(0, unload.Score(c));
    }
}
