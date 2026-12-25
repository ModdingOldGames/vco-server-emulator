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
/// Player report "can't seem to take cannons off the ship" (Sessions/ClientSession.ShipCannons.cs): each side of the Ship
/// Property window (view 10 cells 4 / 5, 0.70 "Install Larboard / Starboard Cannon Here") holds one stack of one cannon type;
/// a right-click takes the side's stack off into the bag (or the hold) in port, a stack from the bag fills larboard then
/// starboard up to the gun ports. Also the round trip of the other ship gear (ram, hook, net, armour, figurehead) and the
/// shipyard repair of worn armour.
/// </summary>
[Collection("server")]
public sealed class ShipUnfitTests
{
    private static readonly TimeSpan Wait = TimeSpan.FromSeconds(10);
    private const string Cannon = "IDName00000579";
    private const string Ram = "IDName00000922";
    private const string Hook = "IDName00003584";
    private const string Net = "IDName00003395";
    private const string ShipArmour = "IDName00004052";
    private const string FireSwordfish = "IDName00003992";

    private readonly ServerFixture _fixture;
    private readonly ITestOutputHelper _output;
    private readonly Dictionary<GameClient, List<string>> _messages = new();

    public ShipUnfitTests(ServerFixture fixture, ITestOutputHelper output)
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
        return client;
    }

    private bool Heard(GameClient client, string fragment)
    {
        List<string> list = _messages[client];
        lock (list) return list.Any(text => text.Contains(fragment, StringComparison.OrdinalIgnoreCase));
    }

    private async Task<bool> HearAsync(GameClient client, string fragment) => await client.PumpUntilAsync(() => Heard(client, fragment), Wait);

    private void Forget(GameClient client)
    {
        List<string> list = _messages[client];
        lock (list) list.Clear();
    }

    private static async Task Pump(GameClient client, int ms = 400) => await client.PumpUntilAsync(() => false, TimeSpan.FromMilliseconds(ms));

    private T OnServer<T>(Func<ServerContext, T> action)
    {
        ServerContext context = _fixture.Server!.Context;
        lock (context.World.Sync) return action(context);
    }

    private ClientSession Session(string name) => OnServer(context => context.World.FindPlayer(name)!);

    private static int Owned(ClientSession session, string item)
        => session.Items.Values.Concat(session.Bags.Values.SelectMany(bag => bag.Values)).Where(i => i.Name == item).Sum(i => i.Amount);

    private static int BagSlot(ClientSession session, string item)
        => session.Items.Concat(session.Bags[ViewId.BagEquip]).Where(pair => pair.Value.Name == item).Select(pair => pair.Key).FirstOrDefault();

    private static int BagView(ClientSession session, string item)
        => session.Items.Any(pair => pair.Value.Name == item) ? ViewId.BagItems : ViewId.BagEquip;

    private (int Left, int Right) Guns(ClientSession s) => OnServer(_ => (s.Character.CannonsLeft, s.Character.CannonsRight));

    /// <summary>The ship's guns set to <paramref name="left"/> / <paramref name="right"/> of the plain Cannon, the bag cleared of cannons.</summary>
    private void Arm(ClientSession s, int left, int right)
    {
        OnServer(_ =>
        {
            s.EnsureShipState();
            s.Character.CannonName = Cannon;
            s.Character.CannonNameRight = "";
            foreach (int slot in s.Items.Where(pair => pair.Value.Name.StartsWith("IDName_XZB") || pair.Value.Name == Cannon).Select(pair => pair.Key).ToList())
                s.Items.Remove(slot);
            s.SetShipCannons(left, right);
            return 0;
        });
    }

    private object? CannonCell(GameClient client, int slot, string property)
        => client.World.Views.TryGetValue(SeaPackets.ShipEquipmentView, out var view) && view.Items.TryGetValue(slot, out var item)
            && item.TryGetValue(property, out object? value) ? value : null;

    private static int ShipProperty(GameClient client, string property)
        => client.World.Views.TryGetValue(ViewId.Ship, out var view) && view.Items.TryGetValue(1, out var ship) && ship.TryGetValue(property, out object? value)
            ? Convert.ToInt32(value) : -1;

    [Client070InstallFact]
    public async Task A_right_click_takes_a_side_off_onto_the_ship_page_and_the_stack_goes_back_on_in_port()
    {
        using GameClient captain = await JoinAsync("itunfitcannon");
        ClientSession s = Session("Itunfitcannon");
        Arm(s, 2, 2);
        Assert.True(await captain.PumpUntilAsync(() => Convert.ToInt32(CannonCell(captain, SeaPackets.LeftCannonSlot, "Amount") ?? 0) == 2, Wait),
            "the larboard cell never showed 2 cannons");

        // the client's right-click on the larboard cell: Select 10 2 4
        captain.Command($"Select {SeaPackets.ShipEquipmentView} 2 {SeaPackets.LeftCannonSlot}");
        // ship equipment taken off stays with the ship: its Equip page (Soldier96 2026-12-18 SHIP-09)
        Assert.True(await HearAsync(captain, "taken off the larboard side and put in your ship's Equip page"), "the larboard cannons did not come off");
        Assert.Equal((0, 2), Guns(s));
        Assert.Equal(2, OnServer(_ => Owned(s, Cannon)));
        Assert.True(await captain.PumpUntilAsync(() => CannonCell(captain, SeaPackets.LeftCannonSlot, "Name") == null, Wait), "the larboard cell was not cleared");
        Assert.True(await captain.PumpUntilAsync(() => ShipProperty(captain, "S/NumCannonL") == 0, Wait), "Ship Property still counts larboard guns");
        Assert.Equal(2, Convert.ToInt32(CannonCell(captain, SeaPackets.RightCannonSlot, "Amount")));

        // the cannons on the Equip page: a right-click fits them again (larboard first)
        int index = OnServer(_ => s.Bags[ViewId.ShipEquip].First(pair => pair.Value.Name == Cannon).Key);
        int view = ViewId.ShipEquip;
        captain.Command($"Select {view} 2 {index}");
        Assert.True(await HearAsync(captain, "mounted: 2 larboard, 2 starboard"), "the cannons were not fitted again");
        Assert.Equal((2, 2), Guns(s));
        Assert.Equal(0, OnServer(_ => Owned(s, Cannon)));
        Assert.True(await captain.PumpUntilAsync(() => Convert.ToInt32(CannonCell(captain, SeaPackets.LeftCannonSlot, "Amount") ?? 0) == 2
            && ShipProperty(captain, "S/NumCannonL") == 2, Wait), "the larboard cell / ship count did not come back");

        // starboard the same way
        captain.Command($"Select {SeaPackets.ShipEquipmentView} 2 {SeaPackets.RightCannonSlot}");
        Assert.True(await HearAsync(captain, "taken off the starboard side"), "the starboard cannons did not come off");
        Assert.Equal((2, 0), Guns(s));
        Assert.Equal(2, OnServer(_ => Owned(s, Cannon)));
    }

    [Client070InstallFact]
    public async Task A_stack_fills_larboard_then_starboard_and_what_does_not_fit_stays_in_the_bag()
    {
        using GameClient captain = await JoinAsync("itcannonstack");
        ClientSession s = Session("Itcannonstack");
        Arm(s, 0, 0);
        int ports = OnServer(_ => s.FleetCannonsPerSide);
        Assert.True(ports >= 2, $"only {ports} gun ports a side");

        // more than the ship takes: both sides full, 3 left over in the bag
        Assert.True(OnServer(_ => s.GiveItem(Cannon, 2 * ports + 3)));
        Assert.True(OnServer(_ => s.FitShipArm(BagView(s, Cannon), BagSlot(s, Cannon))));
        Assert.Equal((ports, ports), Guns(s));
        Assert.Equal(3, OnServer(_ => Owned(s, Cannon)));
        Assert.True(await HearAsync(captain, "3 did not fit"), "no word about the cannons that did not fit");

        // a full ship takes nothing more
        Assert.True(OnServer(_ => s.FitShipArm(BagView(s, Cannon), BagSlot(s, Cannon))));
        Assert.True(await HearAsync(captain, "Every gun port of your ship already holds a cannon"));
        Assert.Equal(3, OnServer(_ => Owned(s, Cannon)));

        // one side and a bit: larboard full, the rest to starboard (100 on 75 a side = 75 + 25)
        Arm(s, 0, 0);
        Assert.True(OnServer(_ => s.GiveItem(Cannon, ports + 1)));
        Assert.True(OnServer(_ => s.FitShipArm(BagView(s, Cannon), BagSlot(s, Cannon))));
        Assert.Equal((ports, 1), Guns(s));
        Assert.Equal(0, OnServer(_ => Owned(s, Cannon)));

        // a partial stack tops up the side that has room
        Arm(s, ports, ports - 1);
        Assert.True(OnServer(_ => s.GiveItem(Cannon, 5)));
        Assert.True(OnServer(_ => s.FitShipArm(BagView(s, Cannon), BagSlot(s, Cannon))));
        Assert.Equal((ports, ports), Guns(s));
        Assert.Equal(4, OnServer(_ => Owned(s, Cannon)));

        // unfitting returns the side's whole stack, which joins the stack already carried
        Assert.True(OnServer(_ => s.UnfitShipArm(SeaPackets.RightCannonSlot)));
        Assert.Equal((ports, 0), Guns(s));
        Assert.Equal(4 + ports, OnServer(_ => Owned(s, Cannon)));
        Assert.Equal(1, OnServer(_ => s.Items.Values.Concat(s.Bags[ViewId.BagEquip].Values).Count(i => i.Name == Cannon)));
    }

    [Client070InstallFact]
    public async Task Each_side_holds_one_type_and_the_two_sides_may_differ()
    {
        using GameClient captain = await JoinAsync("itcannontypes");
        ClientSession s = Session("Itcannontypes");
        int ports = OnServer(_ => s.FleetCannonsPerSide);
        List<string> others = OnServer(context => SeaWorld.Of(context).Data.Cannons
            .Where(c => c.Grade <= 1 && c.Name != Cannon && context.Data.Items.Goods.ContainsKey(c.Name)).Select(c => c.Name).Distinct().Take(2).ToList());
        Assert.True(others.Count == 2, "need two more grade-1 cannon articles");
        (string second, string third) = (others[0], others[1]);
        Arm(s, ports, 0);

        Assert.True(OnServer(_ => s.GiveItem(second, 2)));
        Assert.True(OnServer(_ => s.FitShipArm(BagView(s, second), BagSlot(s, second))));
        Assert.Equal((ports, 2), Guns(s));
        Assert.Equal((Cannon, second), OnServer(_ => (s.SideCannon(0).Name, s.SideCannon(1).Name)));
        Assert.True(await captain.PumpUntilAsync(() => (CannonCell(captain, SeaPackets.RightCannonSlot, "Name") as string) == second, Wait),
            "the starboard cell does not show the second type");

        // a third type finds no side: each side holds one type
        Assert.True(OnServer(_ => s.GiveItem(third, 2)));
        Assert.True(OnServer(_ => s.FitShipArm(BagView(s, third), BagSlot(s, third))));
        Assert.True(await HearAsync(captain, "each side holds one type of cannon"));
        Assert.Equal((ports, 2), Guns(s));
        Assert.Equal(2, OnServer(_ => Owned(s, third)));

        // larboard off: starboard keeps its own type
        Assert.True(OnServer(_ => s.UnfitShipArm(SeaPackets.LeftCannonSlot)));
        Assert.Equal((0, 2), Guns(s));
        Assert.Equal(ports, OnServer(_ => Owned(s, Cannon)));
        Assert.Equal(second, OnServer(_ => s.SideCannon(1).Name));
        // the third type now goes on the empty larboard side
        Assert.True(OnServer(_ => s.FitShipArm(BagView(s, third), BagSlot(s, third))));
        Assert.Equal((2, 2), Guns(s));
        Assert.Equal((third, second), OnServer(_ => (s.SideCannon(0).Name, s.SideCannon(1).Name)));
    }

    [Client070InstallFact]
    public async Task Cannons_stay_on_at_sea_and_when_the_ship_page_is_full_never_going_to_the_bag()
    {
        using GameClient captain = await JoinAsync("itcannonfull");
        ClientSession s = Session("Itcannonfull");
        Arm(s, 2, 2);

        // the ship's Equip page full: the guns stay mounted, the bag (empty) gets nothing (Cod rc8: "Unequipping guns gets
        // them into character item tab not into the ship equipment tab")
        List<string> filler = OnServer(context => context.Data.Items.Goods.Keys
            .Where(k => k != Cannon && !ClientSession.Unstackable(k) && Sea(context).FindCannon(k) == null && ItemCatalog.Weight(k) <= 1f)
            .Take(ViewId.BagBaseSlots).ToList());
        OnServer(_ =>
        {
            for (int slot = 1; slot <= ViewId.ShipEquipSlots; slot++) s.Bags[ViewId.ShipEquip][slot] = new ItemStack { Name = filler[(slot - 1) % filler.Count], Amount = 1 };
            s.Items.Clear();
            return 0;
        });
        Assert.True(OnServer(_ => s.UnfitShipArm(SeaPackets.LeftCannonSlot)));
        Assert.True(await HearAsync(captain, "There is no room for 2 x"), "no refusal with the ship page full");
        Assert.Equal((2, 2), Guns(s));
        Assert.Equal(0, OnServer(_ => s.Items.Values.Concat(s.Bags[ViewId.BagEquip].Values).Where(i => i.Name == Cannon).Sum(i => i.Amount)));

        // a hold that cannot carry them: they stay mounted too
        OnServer(_ =>
        {
            s.Bags[ViewId.ShipEquip].Clear();
            s.RefreshLoad();
            return 0;
        });
        int room = OnServer(_ => s.ShipLoadMax - s.ShipLoad);
        string heavy = OnServer(context => context.Data.Items.Goods.Keys.First(k => s.TradeGoods(k) && ItemCatalog.Weight(k) >= 1f));
        OnServer(_ =>
        {
            // within 2 cannons of the limit (a load just past it is fine too: the guns only must not fit)
            s.Cargo[1] = new ItemStack { Name = heavy, Amount = (int)Math.Ceiling((room - 2 * ItemCatalog.Weight(Cannon) + 1) / ItemCatalog.Weight(heavy)) };
            s.RefreshLoad();
            return 0;
        });
        Assert.True(OnServer(_ => s.ShipLoad + 2 * ItemCatalog.Weight(Cannon) > s.ShipLoadMax), OnServer(_ => $"the hold still has room for the cannons: load {s.ShipLoad}/{s.ShipLoadMax}, cannon {ItemCatalog.Weight(Cannon)}, {heavy} {ItemCatalog.Weight(heavy)}, room {room}"));
        Forget(captain);
        Assert.True(OnServer(_ => s.UnfitShipArm(SeaPackets.RightCannonSlot)));
        Assert.True(await HearAsync(captain, "Unload some cargo first"), "no refusal with the hold full");
        Assert.Equal((2, 2), Guns(s));
        OnServer(_ =>
        {
            s.Items.Clear();
            s.Cargo.Clear();
            s.Bags[ViewId.ShipEquip].Clear();
            s.RefreshLoad();
            return 0;
        });

        // at sea neither way
        captain.Say("/ship 1024003");
        Assert.True(await captain.PumpUntilAsync(() => captain.World.SceneId == 1024003 && captain.World.Self.MoveCount > 0, Wait), "did not put to sea");
        await Pump(captain, 300);
        Forget(captain);
        captain.Command($"Select {SeaPackets.ShipEquipmentView} 2 {SeaPackets.RightCannonSlot}");
        Assert.True(await HearAsync(captain, "Ship equipment can only be taken off in port."), "no refusal at sea");
        Assert.Equal((2, 2), Guns(s));
        Assert.True(OnServer(_ => s.GiveItem(Cannon, 1)));
        Assert.True(OnServer(_ => s.FitShipArm(BagView(s, Cannon), BagSlot(s, Cannon))));
        Assert.True(await HearAsync(captain, "Cannons can only be fitted in port."));
        Assert.Equal(1, OnServer(_ => Owned(s, Cannon)));
    }

    private static SeaData Sea(ServerContext context) => SeaWorld.Of(context).Data;

    /// <summary>
    /// SHIP-14: a grappling hook (cell 6) and a thrower (cell 7) are fitted together and both show; fitting one no longer
    /// takes the other off, a second thrower takes the first one's place and says which; the thrower gets its own sea-bar
    /// action (Throw); a thrower an older save kept in the grappling cell moves to cell 7 with its wear.
    /// </summary>
    [Client070InstallFact]
    public async Task A_grappling_hook_and_a_thrower_are_fitted_together_and_the_thrower_gets_its_own_cell_and_action()
    {
        const string Fire = "IDName00003604"; // Greek Fire Thrower, level 1
        const string Smoke = "IDName00003614"; // Smoke Thrower
        using GameClient captain = await JoinAsync("itthrowercell");
        captain.Say("/exp SKILL_SEABATTLE 6000000");
        await Pump(captain, 600);
        ClientSession s = Session("Itthrowercell");
        OnServer(_ =>
        {
            s.Character.UniqueSkills.Add(new UniqueSkillEntry { Key = "US_HOOK", Level = 10 });
            foreach (string item in new[] { Hook, Fire, Smoke }) Assert.True(s.GiveItem(item, 1), $"could not give {item}");
            return 0;
        });
        Assert.True(OnServer(_ => s.FitShipArm(BagView(s, Hook), BagSlot(s, Hook))));
        Assert.True(OnServer(_ => s.FitShipArm(BagView(s, Fire), BagSlot(s, Fire))));
        Assert.Equal((Hook, Fire), OnServer(_ => (s.Character.ShipHook, s.Character.ShipThrower)));
        Assert.False(Heard(captain, "was taken off"), "fitting the thrower took the hook off");
        Assert.True(await captain.PumpUntilAsync(() => Equals(CannonCell(captain, ClientSession.HookSlot, "Name"), Hook)
            && Equals(CannonCell(captain, ClientSession.ThrowerSlot, "Name"), Fire), Wait), "the ship window does not show the hook in cell 6 and the thrower in cell 7");
        Assert.True(OnServer(_ => s.Character.SeaShortcuts?.Values.Any(entry => entry.Name == ClientSession.ThrowerFunction) == true), "Throw was not put on the sea bar");

        // a second thrower takes the first one's place, and the message says which one came off
        Forget(captain);
        Assert.True(OnServer(_ => s.FitShipArm(BagView(s, Smoke), BagSlot(s, Smoke))));
        Assert.True(await HearAsync(captain, "was taken off"), "no word of the thrower taken off");
        Assert.Equal((Hook, Smoke), OnServer(_ => (s.Character.ShipHook, s.Character.ShipThrower)));
        Assert.Equal(1, OnServer(_ => Owned(s, Fire)));

        // the thrower cell comes off on its own in port; the hook stays
        Assert.True(OnServer(_ => s.UnfitShipArm(ClientSession.ThrowerSlot)));
        Assert.Equal((Hook, ""), OnServer(_ => (s.Character.ShipHook, s.Character.ShipThrower)));
        Assert.Equal(1, OnServer(_ => Owned(s, Smoke)));

        // an older save: the thrower in the grappling cell moves to cell 7 with its wear
        var send = typeof(ClientSession).GetMethod("SendShipArms", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)!;
        OnServer(_ =>
        {
            s.Character.ShipHook = Fire;
            s.Character.ShipHookWear = 3;
            send.Invoke(s, null);
            return 0;
        });
        Assert.Equal(("", 0, Fire, 3), OnServer(_ => (s.Character.ShipHook, s.Character.ShipHookWear, s.Character.ShipThrower, s.Character.ShipThrowerWear)));
        Assert.Same(SeaWeapons.Thrower(Fire), OnServer(_ => s.FittedThrower));
    }

    [Client070InstallFact]
    public async Task Ram_hook_net_armour_and_figurehead_come_off_and_go_back_on_and_worn_armour_is_repaired()
    {
        using GameClient captain = await JoinAsync("itgearround");
        captain.Say("/exp SKILL_SEABATTLE 6000000");
        await Pump(captain, 600);
        ClientSession s = Session("Itgearround");
        Arm(s, 1, 1);
        string[] gear = [Ram, Hook, Net, ShipArmour, FireSwordfish];
        OnServer(_ =>
        {
            Stunt(s, "US_BUMP", 1);
            Stunt(s, "US_HOOK", 1);
            s.SetMoney(1_000_000);
            foreach (string item in gear) Assert.True(s.GiveItem(item, 1), $"could not give {item}");
            return 0;
        });
        foreach (string item in gear)
            Assert.True(OnServer(_ => s.FitShipArm(BagView(s, item), BagSlot(s, item))), $"{item} was not taken");
        Assert.Equal((Ram, Hook, Net, ShipArmour, FireSwordfish), OnServer(_ => (s.Character.ShipRam, s.Character.ShipHook, s.Character.ShipNet?.Name,
            s.Character.ShipArmour?.Name, s.Character.ShipFigurehead?.Name)));
        foreach (string item in gear) Assert.Equal(0, OnServer(_ => Owned(s, item)));

        // the figurehead's extra gun port is in use: it cannot come off before the cannon does
        int ports = OnServer(_ => s.FleetCannonsPerSide);
        OnServer(_ => { s.SetShipCannons(ports, 1); return 0; });
        Assert.True(OnServer(_ => s.UnfitShipArm(ClientSession.FigureheadSlot)));
        Assert.True(await HearAsync(captain, "Take some cannons off first"), "the figurehead came off with its gun port in use");
        Assert.Equal(FireSwordfish, OnServer(_ => s.Character.ShipFigurehead?.Name));

        // worn armour: the shipyard repairs it with the hull
        int max = OnServer(_ => ClientSession.MaxDurability(s.Character.ShipArmour!));
        OnServer(_ => { s.WearArmour(250); return 0; });
        Assert.Equal(max - 50, OnServer(_ => ClientSession.Durability(s.Character.ShipArmour!)));
        Assert.True(OnServer(_ => s.ShipArmWear) >= 50, "the armour wear is not on the repair bill");
        bool free = OnServer(_ => s.ShipServiceFree);
        if (!free) Assert.True(OnServer(_ => s.ShipRepairCost) > 0);
        OnServer(_ => { s.RepairShipHull(); return 0; });
        Assert.Equal(max, OnServer(_ => ClientSession.Durability(s.Character.ShipArmour!)));

        // everything comes off onto the ship's Equip page (cells 2 ram, 6 hook, 8 net, 1 armour, 3 figurehead), the cannons first
        // (Soldier96 2026-12-18 SHIP-09: never into the character's bag)
        Assert.True(OnServer(_ => s.UnfitShipArm(SeaPackets.LeftCannonSlot)));
        foreach (int slot in new[] { 2, ClientSession.HookSlot, ClientSession.NetSlot, ClientSession.ArmourSlot, ClientSession.FigureheadSlot })
            Assert.True(OnServer(_ => s.UnfitShipArm(slot)), $"cell {slot} was not handled");
        Assert.Equal(("", "", null, null, null), OnServer(_ => (s.Character.ShipRam, s.Character.ShipHook, s.Character.ShipNet?.Name,
            s.Character.ShipArmour?.Name, s.Character.ShipFigurehead?.Name)));
        foreach (string item in gear) Assert.Equal(1, OnServer(_ => Owned(s, item)));
        Assert.True(await captain.PumpUntilAsync(() => captain.World.Views.TryGetValue(SeaPackets.ShipEquipmentView, out var v)
            && !v.Items.ContainsKey(2) && !v.Items.ContainsKey(ClientSession.HookSlot) && !v.Items.ContainsKey(ClientSession.NetSlot)
            && !v.Items.ContainsKey(ClientSession.ArmourSlot) && !v.Items.ContainsKey(ClientSession.FigureheadSlot)
            && !v.Items.ContainsKey(SeaPackets.LeftCannonSlot), Wait), "ship cells were not cleared");

        foreach (string item in gear) Assert.Equal(0, OnServer(_ => s.Items.Values.Concat(s.Bags[ViewId.BagEquip].Values).Count(i => i.Name == item)));

        // ... and back on from the Equip page
        foreach (string item in gear)
            Assert.True(OnServer(_ => s.FitShipArm(ViewId.ShipEquip, s.Bags[ViewId.ShipEquip].First(p => p.Value.Name == item).Key)), $"{item} was not fitted again");
        Assert.Equal((Ram, Hook, Net, ShipArmour, FireSwordfish), OnServer(_ => (s.Character.ShipRam, s.Character.ShipHook, s.Character.ShipNet?.Name,
            s.Character.ShipArmour?.Name, s.Character.ShipFigurehead?.Name)));
    }

    private static void Stunt(ClientSession s, string key, int level)
    {
        s.Character.UniqueSkills.RemoveAll(entry => entry.Key == key);
        if (level > 0) s.Character.UniqueSkills.Add(new UniqueSkillEntry { Key = key, Level = level });
    }

    /// <summary>
    /// SHIP-13 (Cod 2026-12-24: the ram "equipped even though I didn't learn ramming"): a level-N ram needs the Ramming stunt
    /// at N, a level-N grappling hook or thrower the Grappling stunt at N, before it goes on the ship (52pk; BBO tooltips
    /// "Usage Requirements Ramming N"). Sea Battle alone is not enough; the item's NeedSkill names the stunt for the tooltip.
    /// </summary>
    [Client070InstallFact]
    public async Task A_ram_or_hook_needs_its_stunt_at_the_item_level_to_be_fitted()
    {
        const string IronRam = "IDName00000924";
        using GameClient captain = await JoinAsync("itarmstunt");
        captain.Say("/exp SKILL_SEABATTLE 6000000");
        await Pump(captain, 600);
        ClientSession s = Session("Itarmstunt");
        Assert.Equal(("US_BUMP", 1, "US_HOOK", 1), (ItemCatalog.Text(Ram, "NeedSkill"), ItemCatalog.Number(Ram, "NeedSkillLevel"),
            ItemCatalog.Text(Hook, "NeedSkill"), ItemCatalog.Number(Hook, "NeedSkillLevel")));
        Assert.Equal(3, ItemCatalog.Number(IronRam, "Level"));
        OnServer(_ => { Assert.True(s.GiveItem(Ram, 1)); Assert.True(s.GiveItem(Hook, 1)); Assert.True(s.GiveItem(IronRam, 1)); return 0; });

        // Sea Battle only: refused, the item stays in the bag
        OnServer(_ => s.FitShipArm(BagView(s, Ram), BagSlot(s, Ram)));
        Assert.True(await HearAsync(captain, "You need the Ramming stunt at level 1"), "a ram went on without the Ramming stunt");
        OnServer(_ => s.FitShipArm(BagView(s, Hook), BagSlot(s, Hook)));
        Assert.True(await HearAsync(captain, "You need the Grappling stunt at level 1"), "a hook went on without the Grappling stunt");
        Assert.Equal(("", ""), OnServer(_ => (s.Character.ShipRam, s.Character.ShipHook)));

        // Ramming 1: the level-1 ram fits, the level-3 Iron Ram not yet
        OnServer(_ => { Stunt(s, "US_BUMP", 1); Stunt(s, "US_HOOK", 1); return 0; });
        OnServer(_ => s.FitShipArm(BagView(s, Ram), BagSlot(s, Ram)));
        OnServer(_ => s.FitShipArm(BagView(s, Hook), BagSlot(s, Hook)));
        Assert.Equal((Ram, Hook), OnServer(_ => (s.Character.ShipRam, s.Character.ShipHook)));
        Forget(captain);
        OnServer(_ => s.FitShipArm(BagView(s, IronRam), BagSlot(s, IronRam)));
        Assert.True(await HearAsync(captain, "Ramming stunt at level 3"), "the level-3 ram went on with Ramming 1");
        Assert.Equal(Ram, OnServer(_ => s.Character.ShipRam));
        OnServer(_ => { Stunt(s, "US_BUMP", 3); return 0; });
        OnServer(_ => s.FitShipArm(BagView(s, IronRam), BagSlot(s, IronRam)));
        Assert.Equal(IronRam, OnServer(_ => s.Character.ShipRam));
    }

    /// <summary>
    /// SHIP-13 (Cod 2026-12-24: "the Ram icon shows as a cannon in the menu, and only looks correct once equipped"): the ram
    /// recipes carried the generic ship-arm picture 160101 (a cannon), so a crafted ram came into the bag with it. Every recipe
    /// now makes its product with the article's own picture (a ram already stored with 160101: drawing-pictures' OnceShared).
    /// </summary>
    [Fact]
    public void Crafted_articles_and_stored_rams_show_the_article_picture()
    {
        GameData data = _fixture.Server!.Context.Data;
        Assert.Equal(130201, data.PhotoOf(Ram));
        // figureheads take their picture from the server's own table at start (ShipFittingTables), after the generator: the
        // crafted copy gets that one (CraftProduct asks the catalogue first)
        var stale = RecipeBook.For(_fixture.Server!.Settings).All.Where(r => data.PhotoOf(r.Name) is not 0 and int p && r.Photo != p
                && ItemCatalog.Text(r.Name, "GoodsType") != "Figurehead")
            .Select(r => $"{r.Name} {r.Photo} vs {data.PhotoOf(r.Name)}").ToList();
        Assert.True(stale.Count == 0, "recipes with another picture than their product: " + string.Join(", ", stale.Take(10)));
    }
}
