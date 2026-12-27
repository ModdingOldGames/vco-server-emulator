using OpenVCO.Client;
using OpenVCO.Protocol;
using VoyageCentury.Core.Data;
using VoyageCentury.Core.Persistence;
using VoyageCentury.Core.Protocol.Packets;
using VoyageCentury.Core.Sessions;
using Xunit;
using Xunit.Abstractions;

namespace OpenVCO.Integration.Tests;

/// <summary>
/// Soldier96 2026-12-18, ships and items: shipyard goods go to the ship (SHIP-09), the hold never passes Loading Capacity
/// and goods / ammunition can be sold and thrown away (SHIP-10), rings wear in the ring cells (ITEM-02), mines load into the
/// mine cell (ART-03), and the gathering / combat refusals are said once (TOOL-01, MSG-01).
/// </summary>
[Collection("server")]
public sealed class Soldier96ShipsItemsTests
{
    private static readonly TimeSpan Wait = TimeSpan.FromSeconds(10);
    private const string IronRing = "EspRes001001";
    private const string AthensPort = "1024001";

    private readonly ServerFixture _fixture;
    private readonly ITestOutputHelper _output;
    private readonly Dictionary<GameClient, List<string>> _messages = new();
    private readonly Dictionary<GameClient, string> _names = new();

    public Soldier96ShipsItemsTests(ServerFixture fixture, ITestOutputHelper output)
    {
        _fixture = fixture;
        _output = output;
    }

    private async Task<GameClient> JoinAsync(string account)
    {
        var client = new GameClient(new GameClientOptions { Host = "127.0.0.1", ListPort = _fixture.Server!.ListPort, Account = account, Password = "secret" });
        var messages = new List<string>();
        client.SystemMessageReceived += message => { lock (messages) messages.Add(message.Text); };
        await client.JoinAsync(account[..1].ToUpperInvariant() + account[1..]);
        Assert.True(await client.PumpUntilAsync(() => client.World.Self.MoveCount > 0 && client.World.Views.Count > 0, Wait), "not in the world");
        _messages[client] = messages;
        _names[client] = account[..1].ToUpperInvariant() + account[1..];
        return client;
    }

    private int Count(GameClient client, string fragment)
    {
        List<string> list = _messages[client];
        lock (list) return list.Count(text => text.Contains(fragment, StringComparison.OrdinalIgnoreCase));
    }

    private static async Task Pump(GameClient client, int ms = 400) => await client.PumpUntilAsync(() => false, TimeSpan.FromMilliseconds(ms));

    private T OnServer<T>(Func<ServerContext, T> action)
    {
        ServerContext context = _fixture.Server!.Context;
        lock (context.World.Sync) return action(context);
    }

    private ClientSession Session(GameClient client) => OnServer(context => context.World.FindPlayer(_names[client])!);

    private async Task AtAthensYardAsync(GameClient client)
    {
        // the scene of the Athens Shipyard Boss (the shipyard stands in the dock scene of the port group)
        int dock = OnServer(context => context.Data.Npcs.Values.First(npc => npc.Name == "Shipyard Boss" && npc.Scene / 1000 == int.Parse(AthensPort) / 1000).Scene);
        client.Say("/go " + dock);
        Assert.True(await client.PumpUntilAsync(() => client.World.SceneId == dock && client.World.Self.MoveCount > 0, Wait), "not at the Athens shipyard");
        await Pump(client, 300);
        OnServer(context =>
        {
            ClientSession session = Session(client);
            session.TalkingTo = context.Data.Npcs.Values.First(npc => npc.Name == "Shipyard Boss" && npc.Scene == session.Scene).Id;
            session.SetMoney(5_000_000);
            session.OpenShipyard();
            return 0;
        });
        Assert.True(await client.PumpUntilAsync(() => client.World.View(SeaPackets.YardEquipmentView)?.Items.Count > 0, Wait), "no shipyard shelf");
        await Pump(client, 300);
    }

    private static int ShelfIndex(GameClient client, int view, Func<string, bool> match)
        => client.World.View(view)!.Items.First(pair => match(pair.Value["Name"].ToString()!)).Key;

    private static bool InCharacterBag(ClientSession session, string name)
        => session.Items.Values.Concat(session.Bags[ViewId.BagEquip].Values).Concat(session.Bags[ViewId.BagArticle].Values).Any(item => item.Name == name);

    /// <summary>SHOP-02 / SHIP-15: a higher-grade gun on the shelf carries its need (the client's red cell and tooltip), buying
    /// it without the ship level says so; a yard that cannot rebuild a level names the ports that can, nearest first.</summary>
    [ClientInstallFact]
    public async Task A_gun_the_captain_cannot_use_yet_shows_its_need_and_a_refused_rebuild_names_the_nearest_ports()
    {
        using GameClient captain = await JoinAsync("itgunneed");
        await AtAthensYardAsync(captain);
        IReadOnlyDictionary<string, object> Shelf(string name) => captain.World.View(SeaPackets.YardEquipmentView)!.Items.Values.First(item => Equals(item["Name"], name));
        Assert.Equal(1, Convert.ToInt32(Shelf("IDName00000579")["NeedShipLevel"])); // the grade-1 Cannon: any ship
        Assert.Equal(2, Convert.ToInt32(Shelf("IDName00000585")["NeedShipLevel"])); // Light Howitzer, grade 2
        int index = ShelfIndex(captain, SeaPackets.YardEquipmentView, name => name == "IDName00000585");
        OnServer(_ =>
        {
            ClientSession s = Session(captain);
            s.Character.UniqueSkills.RemoveAll(u => u.Key == "US_CANNON");
            s.ShipyardBuy(SeaPackets.YardEquipmentView, index, 1);
            return 0;
        });
        Assert.True(await captain.PumpUntilAsync(() => Count(captain, "needs Cannon Fight Level 2") > 0, Wait), "the grade-2 gun was not refused with its need");

        // the level-5 rebuild ports from Athens, nearest first
        (List<string> said, List<float> distances) = OnServer(context =>
        {
            ClientSession s = Session(captain);
            RebuildStep five = ShipCatalog.Load(context.Settings).FindRebuild(5)!;
            string text = (string)typeof(ClientSession).GetMethod("RebuildPortsText", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)!.Invoke(s, [five])!;
            GameplayData gameplay = GameplayData.For(context.Settings);
            MarketPort here = gameplay.PortOf(s.Scene)!;
            List<string> named = text.Split(" and ")[0].Replace(" (nearest first)", "").Split(", ").ToList();
            return (named, named.Select(city => gameplay.Ports.First(p => p.Place == city) is { } p && p.Map == here.Map
                ? MathF.Sqrt((p.X - here.X) * (p.X - here.X) + (p.Z - here.Z) * (p.Z - here.Z)) : float.MaxValue).ToList());
        });
        _output.WriteLine("level 5 from Athens: " + string.Join(", ", said));
        Assert.DoesNotContain("Athens", said);
        for (int i = 1; i < distances.Count; i++) Assert.True(distances[i - 1] <= distances[i], $"not nearest first: {string.Join(", ", said)}");
    }

    [ClientInstallFact]
    public async Task Shipyard_fittings_and_equipment_taken_off_go_to_the_ship_never_the_bag()
    {
        using GameClient captain = await JoinAsync("itshipnine");
        await AtAthensYardAsync(captain);
        string armour = OnServer(_ => captain.World.View(SeaPackets.YardEquipmentView)!.Items.Values
            .Select(item => item["Name"].ToString()!).First(ClientSession.IsShipFitting));
        int index = ShelfIndex(captain, SeaPackets.YardEquipmentView, name => name == armour);

        // SHIP-09: bought armour is fitted at once, not put in the bag
        OnServer(_ => Session(captain).ShipyardBuy(SeaPackets.YardEquipmentView, index, 1));
        Assert.Equal(armour, OnServer(_ => Session(captain).Character.ShipArmour?.Name));
        Assert.False(OnServer(_ => InCharacterBag(Session(captain), armour)), "the bought armour went into the bag");

        // a second one replaces it: the first goes onto the ship's Equip page
        OnServer(_ => Session(captain).ShipyardBuy(SeaPackets.YardEquipmentView, index, 1));
        Assert.Equal(1, OnServer(_ => Session(captain).Bags[ViewId.ShipEquip].Values.Count(item => item.Name == armour)));
        Assert.False(OnServer(_ => InCharacterBag(Session(captain), armour)));

        // taken off by a right-click on the armour cell (view 10 cell 1): onto the Equip page as well
        captain.Command("Select 10 2 1");
        Assert.True(await captain.PumpUntilAsync(() => OnServer(_ => Session(captain).Character.ShipArmour) == null, Wait), "the armour did not come off");
        // (two unworn copies of one armour share a stack, as in the bag)
        Assert.Equal(2, OnServer(_ => Session(captain).Bags[ViewId.ShipEquip].Values.Where(item => item.Name == armour).Sum(item => item.Amount)));
        Assert.False(OnServer(_ => InCharacterBag(Session(captain), armour)), "the armour taken off went into the bag");

        // a right-click on it on the Equip page fits it again
        int page = OnServer(_ => Session(captain).Bags[ViewId.ShipEquip].First(pair => pair.Value.Name == armour).Key);
        captain.Command($"Select {ViewId.ShipEquip} 2 {page}");
        Assert.True(await captain.PumpUntilAsync(() => OnServer(_ => Session(captain).Character.ShipArmour?.Name) == armour, Wait), "the armour was not fitted from the Equip page");

        // ART-03: mines from the item tab load into the mine cell (view 10 cell 9), whose icon is then the mine's
        int mine = ShelfIndex(captain, ClientSession.YardPartsView, name => SeaWeapons.Mine(name) is { Level: 1 });
        OnServer(_ => Session(captain).ShipyardBuy(ClientSession.YardPartsView, mine, 3));
        Assert.Equal(3, OnServer(_ => Session(captain).Character.ShipMine?.Amount ?? 0));
        Assert.True(await captain.PumpUntilAsync(() => captain.World.View(SeaPackets.ShipEquipmentView)?.Items.ContainsKey(ClientSession.MineSlot) == true, Wait),
            "the mine cell shows nothing");

        // rc10: masts and helms are Ship Building products no rebuild consumes; the item tab no longer sells them
        Assert.DoesNotContain(captain.World.View(ClientSession.YardPartsView)!.Items.Values,
            item => ItemCatalog.Text(item["Name"].ToString()!, "GoodsType") == "Ship Part");
    }

    /// <summary>Mines are merchant-ship equipment (WikiHouse 2007 "Level N Merchant ship"): the yard sells none to a battle ship and
    /// fits none from its page, with the reason and at no cost; a merchant ship of the mine's level gets them.</summary>
    [ClientInstallFact]
    public async Task A_battle_ship_can_neither_buy_nor_fit_mines_a_merchant_ship_can()
    {
        using GameClient captain = await JoinAsync("itmineship");
        var said = new List<string>();
        captain.SystemMessageReceived += message => { lock (said) said.Add(message.Text); };
        int Refusals() { lock (said) return said.Count(text => text.StartsWith("Mines are merchant-ship equipment", StringComparison.Ordinal)); }
        await AtAthensYardAsync(captain);
        int shelf = ShelfIndex(captain, ClientSession.YardPartsView, name => SeaWeapons.Mine(name) is { Level: 1 });
        string mine = captain.World.View(ClientSession.YardPartsView)!.Items[shelf]["Name"].ToString()!;
        OnServer(_ =>
        {
            ClientSession s = Session(captain);
            s.ActiveShip.Model = 2011032; // a battle ship of level 1
            long money = s.Money;
            s.AskShipyard(ClientSession.YardPartsView, shelf); // no question how many
            s.ShipyardBuy(ClientSession.YardPartsView, shelf, 99);
            Assert.Equal(money, s.Money);
            Assert.Null(s.Character.ShipMine);
            // mines from the bag are not fitted either, and stay there
            Assert.True(s.GiveItem(mine, 3));
            int slot = s.Items.First(pair => pair.Value.Name == mine).Key;
            Assert.True(s.FitShipArm(ViewId.BagItems, slot));
            Assert.Null(s.Character.ShipMine);
            Assert.Equal(3, s.Items[slot].Amount);
            return 0;
        });
        Assert.True(await captain.PumpUntilAsync(() => Refusals() >= 3, Wait), "refused without the reason");
        OnServer(_ =>
        {
            ClientSession s = Session(captain);
            s.ActiveShip.Model = 2011017; // a merchant ship of level 1
            s.ShipyardBuy(ClientSession.YardPartsView, shelf, 2);
            Assert.Equal(2, s.Character.ShipMine?.Amount);
            Assert.True(s.FitShipArm(ViewId.BagItems, s.Items.First(pair => pair.Value.Name == mine).Key));
            Assert.Equal(5, s.Character.ShipMine?.Amount);
            return 0;
        });
    }

    /// <summary>Soldier96 2026-12-26 SHOP-03: 99 mines went into the mine cell for nothing, but none came off (990 in a hold of
    /// 350) and a sale from the cell did nothing.</summary>
    [ClientInstallFact]
    public async Task Mounted_mines_can_always_be_sold_and_come_off_as_far_as_the_hold_carries_them()
    {
        using GameClient captain = await JoinAsync("itminesale");
        var said = new List<string>();
        captain.SystemMessageReceived += message => { lock (said) said.Add(message.Text); };
        bool Said(string part) { lock (said) return said.Any(text => text.Contains(part, StringComparison.Ordinal)); }
        await AtAthensYardAsync(captain);
        int shelf = ShelfIndex(captain, ClientSession.YardPartsView, name => SeaWeapons.Mine(name) is { Level: 1 });
        (int load, int fits, long paid, string mine) = OnServer(_ =>
        {
            ClientSession s = Session(captain);
            s.SetMoney(10_000_000);
            int before = s.ShipLoad;
            s.ShipyardBuy(ClientSession.YardPartsView, shelf, 99);
            Assert.Equal(99, s.Character.ShipMine!.Amount);
            Assert.Equal(before, s.ShipLoad); // mounted mines weigh nothing, like cannons
            string name = s.Character.ShipMine.Name;
            Assert.Equal(10, ItemCatalog.Weight(name));
            return (before, (int)((s.ShipLoadMax - before) / ItemCatalog.Weight(name)), 10_000_000 - s.Money, name);
        });
        Assert.InRange(fits, 1, 98);

        // off: as many as the hold carries, the others stay, and the player is told
        captain.Command($"Select {SeaPackets.ShipEquipmentView} 2 {ClientSession.MineSlot}");
        Assert.True(await captain.PumpUntilAsync(() => Said($"{99 - fits} stay in the mine cell"), Wait), "nothing said about the rest");
        Assert.Equal(99 - fits, OnServer(_ => Session(captain).Character.ShipMine!.Amount));
        Assert.Equal(fits, OnServer(_ => Session(captain).Bags[ViewId.ShipEquip].Values.Where(item => item.Name == mine).Sum(item => item.Amount)));
        Assert.True(OnServer(_ => Session(captain).ShipLoad <= Session(captain).ShipLoadMax), "past the Loading Capacity");

        // with a full hold none comes off, and nothing is lost
        captain.Command($"Select {SeaPackets.ShipEquipmentView} 2 {ClientSession.MineSlot}");
        Assert.True(await captain.PumpUntilAsync(() => Said("no room left for even one"), Wait), "the refusal was silent");
        Assert.Equal(99 - fits, OnServer(_ => Session(captain).Character.ShipMine!.Amount));

        // sold from the cell, for less than they cost
        (long earned, bool empty) = OnServer(_ =>
        {
            ClientSession s = Session(captain);
            long money = s.Money;
            Assert.True(s.SellToShop(ClientSession.YardPartsView, SeaPackets.ShipEquipmentView, ClientSession.MineSlot, 100)); // too many
            Assert.Equal(money, s.Money);
            Assert.True(s.SellToShop(ClientSession.YardPartsView, SeaPackets.ShipEquipmentView, ClientSession.MineSlot, 99 - fits));
            return (s.Money - money, s.Character.ShipMine == null);
        });
        Assert.True(empty, "mines left in the cell");
        Assert.InRange(earned, 1, paid * (99 - fits) / 99 - 1);
        Assert.True(await captain.PumpUntilAsync(() => captain.World.View(SeaPackets.ShipEquipmentView)?.Items.ContainsKey(ClientSession.MineSlot) != true, Wait), "the cell still shows mines");
        Assert.True(load >= 0);
    }

    [ClientInstallFact]
    public async Task The_Shipyard_Boss_trade_shelf_sends_cannons_and_shot_to_the_ship()
    {
        // Soldier96 2026-12-18: the Athens Shipyard Boss's plain "Trade" shelf (view 18) put the cannon and shot in the bag
        using GameClient captain = await JoinAsync("itbossshop");
        await AtAthensYardAsync(captain);
        const string cannon = "IDName00000579", shot = "IDName00000333";
        OnServer(context =>
        {
            ClientSession session = Session(captain);
            session.OpenShop(context.Data.Npcs.Values.First(npc => npc.Id == 121).Shop!);
            return 0;
        });
        // the shelf arrives article by article: wait for these two, not for any two
        Assert.True(await captain.PumpUntilAsync(() => new[] { cannon, shot }.All(article => captain.World.View(18)?.Items.Values.Any(item => item["Name"].ToString() == article) == true), Wait),
            "the Shipyard Boss shelf lacks the cannon or the shot");
        long before = OnServer(_ => Session(captain).Money);
        foreach (string article in new[] { cannon, shot })
        {
            int index = ShelfIndex(captain, 18, name => name == article);
            Assert.True(OnServer(_ => Session(captain).BuyFromShop(18, index, 1)));
            Assert.False(OnServer(_ => InCharacterBag(Session(captain), article)), article + " went into the bag");
        }
        Assert.True(OnServer(_ => Session(captain).Money) < before, "nothing was paid");
    }

    [ClientInstallFact]
    public async Task Quests_asking_for_more_goods_than_the_hold_carries_are_handed_in_trip_by_trip()
    {
        using GameClient captain = await JoinAsync("itshiptrips");
        // 751 "Prepare for Sailing": 1,000 Provisions; 74203: 200 each of three goods of weight 40..100 (QuestPlaythroughTests
        // plays them all through on the starter hold)
        Assert.True(OnServer(context => Session(captain).CarryingQuest(QuestBook.For(context.Settings).Find(751)!)), "751 cannot be handed in over trips");
        Assert.True(OnServer(context => Session(captain).OversizeQuest(QuestBook.For(context.Settings).Find(74203)!)), "74203 cannot be handed in over trips");
        // the purchase check stays: the hold refuses goods past Loading Capacity
        string goods = OnServer(context => context.Data.Items.Goods.Keys
            .Where(name => ItemCatalog.Number(name, "ItemType") == SeaPackets.ItemTypeGoods && ItemCatalog.Weight(name) >= 10).OrderBy(name => name, StringComparer.Ordinal).First());
        Assert.NotNull(OnServer(_ => Session(captain).HoldRefusal(goods, 10_000, always: true)));
    }

    [ClientInstallFact]
    public async Task The_hold_never_passes_capacity_and_goods_and_ammunition_can_be_thrown_away_or_sold()
    {
        using GameClient captain = await JoinAsync("itshipten");
        string goods = OnServer(context => context.Data.Items.Goods.Keys
            .Where(name => ItemCatalog.Number(name, "ItemType") == SeaPackets.ItemTypeGoods && ItemCatalog.Weight(name) >= 10).OrderBy(name => name, StringComparer.Ordinal).First());
        (int load, int most) = OnServer(_ => (Session(captain).ShipLoad, Session(captain).ShipLoadMax));
        _output.WriteLine($"hold {load}/{most}, goods {goods} weight {ItemCatalog.Weight(goods)}");

        // provisions up to just under the capacity, then goods that would pass it are refused
        // a provision weighs 0.1 since f6bbc8d (BBO BaseWeight): fill the room by weight, not by count
        // (GiveItem hands out at most 999 at a time)
        int room = (int)((most - load - 1) / ItemCatalog.Weight(ClientSession.ProvisionItem));
        for (int given = 0; given < room; given += 999)
            Assert.True(OnServer(_ => Session(captain).GiveItem(ClientSession.ProvisionItem, Math.Min(999, room - given))));
        Assert.True(OnServer(_ => Session(captain).ShipLoad <= Session(captain).ShipLoadMax));
        Assert.NotNull(OnServer(_ => Session(captain).HoldRefusal(goods, 1, always: true)));

        // goods in the cabin and provisions on the Article page can be thrown away (the client asks first)
        OnServer(_ =>
        {
            ClientSession session = Session(captain);
            int article = session.Bags[ViewId.ShipArticle].First(pair => pair.Value.Name == ClientSession.ProvisionItem).Key;
            Assert.True(session.ThrowAway(article, ViewId.ShipArticle));
            session.Bags[ViewId.Cargo][1] = new ItemStack { Name = goods, Photo = context(session).Data.PhotoOf(goods), Amount = 2 };
            Assert.True(session.ThrowAway(1, ViewId.Cargo));
            Assert.False(session.Bags[ViewId.Cargo].ContainsKey(1));
            return 0;
        });

        // the magazine: rounds sell back at a shipyard and can be thrown away
        await AtAthensYardAsync(captain);
        (string round, int index, int before) = OnServer(_ =>
        {
            ClientSession session = Session(captain);
            string name = session.Character.Ammunition!.First(pair => pair.Value > 0).Key;
            int cell = SeaWorld.Of(_fixture.Server!.Context).Data.Ammunition.FindIndex(kind => kind.Name == name) + 1;
            return (name, cell, session.Character.Ammunition[name]);
        });
        long money = OnServer(_ => Session(captain).Money);
        OnServer(_ => Session(captain).SellToShop(SeaPackets.YardEquipmentView, SeaPackets.AmmunitionView, index, 10));
        Assert.Equal(before - 10, OnServer(_ => Session(captain).Character.Ammunition![round]));
        Assert.True(OnServer(_ => Session(captain).Money) > money, "selling rounds paid nothing");
        Assert.True(OnServer(_ => Session(captain).ThrowAway(index, SeaPackets.AmmunitionView)));
        Assert.Equal(0, OnServer(_ => Session(captain).Character.Ammunition!.GetValueOrDefault(round)));
    }

    private static ServerContext context(ClientSession session) => session.Context;

    [ClientInstallFact]
    public async Task Rings_wear_in_the_two_ring_cells()
    {
        using GameClient player = await JoinAsync("itringcells");
        // the Iron Ring asks for Close Combat 11
        player.Say("/exp SKILL_HAND 6000000");
        await Pump(player, 600);
        List<int> cells = OnServer(_ =>
        {
            ClientSession session = Session(player);
            var worn = new List<int>();
            for (int i = 0; i < 3; i++)
            {
                Assert.True(session.GiveItem(IronRing, 1));
                (int view, int slot) = session.Bags[ViewId.BagEquip].Where(pair => pair.Value.Name == IronRing).Select(pair => (ViewId.BagEquip, pair.Key))
                    .Concat(session.Items.Where(pair => pair.Value.Name == IronRing).Select(pair => (ViewId.BagItems, pair.Key))).First();
                Assert.True(session.MoveGear(view, slot));
                worn = session.Bags[ViewId.Equipped].Where(pair => pair.Value.Name == IronRing).Select(pair => pair.Key).Order().ToList();
            }
            return worn;
        });
        // two rings in cells 5 and 6 (0.70 RoleEquip4 / RoleEquip5 "RING"); the third swapped with the first
        Assert.Equal([5, 6], cells);
        Assert.Equal(ClientSession.RingSlots, ClientSession.AccessorySlots(IronRing));
        await Pump(player, 200);
    }

    [ClientInstallFact]
    public async Task A_missing_tool_and_a_far_target_are_said_once_not_at_every_click()
    {
        using GameClient player = await JoinAsync("itsayonce");
        player.Say("/skill SKILL_MINING 5");
        await Pump(player, 500);
        ResourceNode node = GameplayData.For(_fixture.Server!.Settings).Nodes.First(n => n.Skill == "SKILL_MINING");
        OnServer(_ =>
        {
            ClientSession session = Session(player);
            Assert.True(session.GiveItem(node.Tools[0], 1));
            for (int i = 0; i < 4; i++) session.TryGatherAt(node);
            return 0;
        });
        await Pump(player, 600);
        Assert.Equal(1, Count(player, "Equip your"));
    }

    [ClientInstallFact]
    public async Task No_healthy_sailors_is_said_once_until_the_crew_is_fit_again()
    {
        // rc10 screenshot: "[System] You have no healthy sailors to man the guns." five times in a row (one per auto-fire try)
        using GameClient captain = await JoinAsync("gunsunmanned");
        var gunsManned = typeof(ClientSession).GetMethod("GunsManned", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!;
        bool Try(ClientSession session) => (bool)gunsManned.Invoke(session, null)!;
        OnServer(_ =>
        {
            ClientSession session = Session(captain);
            session.SetSailors(0, 20);
            for (int i = 0; i < 5; i++) Assert.False(Try(session));
            return 0;
        });
        await Pump(captain, 500);
        Assert.Equal(1, Count(captain, "no healthy sailors"));
        OnServer(_ =>
        {
            ClientSession session = Session(captain);
            session.SetSailors(5, 15);
            Assert.True(Try(session));
            session.SetSailors(0, 20);
            Assert.False(Try(session));
            Assert.False(Try(session));
            return 0;
        });
        await Pump(captain, 500);
        Assert.Equal(2, Count(captain, "no healthy sailors"));
    }
}
