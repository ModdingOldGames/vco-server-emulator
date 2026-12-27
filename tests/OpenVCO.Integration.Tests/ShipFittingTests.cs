using OpenVCO.Client;
using OpenVCO.Protocol;
using VoyageCentury.Core.Data;
using VoyageCentury.Core.Persistence;
using VoyageCentury.Core.Protocol;
using VoyageCentury.Core.Protocol.Packets;
using VoyageCentury.Core.Sessions;
using Xunit;
using Xunit.Abstractions;

namespace OpenVCO.Integration.Tests;

/// <summary>
/// 0.70 figureheads and ship armour (Data/ShipFittingTables.cs, Sessions/ClientSession.ShipFittings.cs): fitted in port into
/// the Ship Property cells 3 / 1, they raise the ship's maxima and take damage off volleys, rams, burning, smoke and storms.
/// </summary>
[Collection("server")]
public sealed class ShipFittingTests
{
    private static readonly TimeSpan Wait = TimeSpan.FromSeconds(10);
    private const string FireSwordfish = "IDName00003992";
    private const string FireDolphin = "IDName00003994";
    private const string ShipArmour = "IDName00004052";
    private const string RamProof = "IDName00004192";

    private readonly ServerFixture _fixture;
    private readonly ITestOutputHelper _output;

    public ShipFittingTests(ServerFixture fixture, ITestOutputHelper output)
    {
        _fixture = fixture;
        _output = output;
    }

    private async Task<GameClient> JoinAsync(string account)
    {
        var client = new GameClient(new GameClientOptions { Host = "127.0.0.1", ListPort = _fixture.Server!.ListPort, Account = account, Password = "secret" });
        await client.JoinAsync(account[..1].ToUpperInvariant() + account[1..]);
        Assert.True(await client.PumpUntilAsync(() => client.World.Self.MoveCount > 0 && client.World.Views.Count > 0, Wait), "not in the world");
        return client;
    }

    private static async Task Pump(GameClient client, int ms = 400) => await client.PumpUntilAsync(() => false, TimeSpan.FromMilliseconds(ms));

    private T OnServer<T>(Func<ServerContext, T> action)
    {
        ServerContext context = _fixture.Server!.Context;
        lock (context.World.Sync) return action(context);
    }

    private ClientSession Session(string name) => OnServer(context => context.World.FindPlayer(name)!);

    private static int BagSlot(ClientSession session, string item)
        => session.Items.Where(pair => pair.Value.Name == item).Select(pair => pair.Key).FirstOrDefault();

    [ClientInstallFact]
    public void Every_figurehead_costs_what_its_table_says_and_its_drawing_at_most_half_as_much_again()
    {
        GameData data = _fixture.Server!.Context.Data;
        foreach (FigureheadRow row in ShipFittingTables.Figureheads)
        {
            string key = ShipFittingTables.FigureheadKey(row);
            Assert.Equal(row.Price, data.PriceOf(key));
            string drawing = "IDName" + (int.Parse(key["IDName".Length..]) - 1).ToString("D8");
            Assert.InRange(data.PriceOf(drawing), 1, row.Price * 3L / 2 + 1); // two water ones are a plain 1,000
        }
    }

    [Fact]
    public void Tables_carry_the_0_70_numbers_and_tooltip_properties()
    {
        Assert.Equal(30, ShipFittingTables.Figureheads.Length);
        Assert.Equal(40, ShipFittingTables.Armours.Length);
        FigureheadRow dolphin = ShipFittingTables.Figurehead(FireDolphin)!;
        // BBO live Fire Dolphin tooltip = 52pk: hull 80, sail 90, sailors 7, cannons 2, resists 8 / 12 / 10.
        Assert.Equal((80, 90, 7, 2, 8, 12, 10), (dolphin.Hull, dolphin.Sail, dolphin.Sailors, dolphin.Cannons, dolphin.BurnResist, dolphin.SmokeResist, dolphin.StormResist));
        ShipArmourRow golden = ShipFittingTables.Armours.Single(a => a.Family == 0 && a.Level == 10);
        Assert.Equal((193, 154, 30500), (golden.Hull, golden.Sail, golden.Durability));
        Assert.Equal("IDName00004070", ShipFittingTables.ArmourKey(golden));
        Dictionary<string, Dictionary<string, object>> props = ShipFittingTables.ItemProps();
        Assert.Equal(80L, props[FireDolphin]["AddShipMaxHP"]);
        Assert.Equal(10L, props[FireDolphin]["Stormproof"]);
        Assert.Equal(20L, props[RamProof]["DDBump"]);
        Assert.Equal(2L, props[FireDolphin]["NeedShipLevel"]);
        // The figurehead icons follow the animal (level), not the element.
        Assert.Equal(ShipFittingTables.FigureheadPhoto(dolphin), ShipFittingTables.FigureheadPhoto(ShipFittingTables.Figurehead("IDName00004014")!));
    }

    [Client070InstallFact]
    public async Task Figurehead_raises_the_ship_maxima_in_port_and_comes_off_onto_the_ship_page()
    {
        using GameClient captain = await JoinAsync("itfigurehead");
        captain.Say($"/give {FireSwordfish} 1");
        captain.Say($"/give {FireDolphin} 1");
        await Pump(captain, 800);
        ClientSession s = Session("Itfigurehead");
        (int hull, int sail, int load, int sailors, int ports) = OnServer(_ => (s.FleetHullMax, s.FleetSailMax, s.FleetLoadMax, s.FleetSailorsMax, s.FleetCannonsPerSide));
        Assert.Equal(1, OnServer(_ => Math.Max(1, s.ShipTier)));
        Assert.Equal(FireSwordfish, OnServer(context => context.Data.Items.Goods.ContainsKey(FireSwordfish) ? FireSwordfish : ""));

        // The level-2 Dolphin needs a level-2 ship.
        OnServer(_ => s.FitShipArm(ViewId.BagItems, BagSlot(s, FireDolphin)));
        Assert.Null(OnServer(_ => s.Character.ShipFigurehead));

        OnServer(_ => s.FitShipArm(ViewId.BagItems, BagSlot(s, FireSwordfish)));
        Assert.Equal(FireSwordfish, OnServer(_ => s.Character.ShipFigurehead?.Name));
        Assert.Equal(0, OnServer(_ => BagSlot(s, FireSwordfish)));
        // Fire Swordfish: hull +19, sail +44, sailors +2, cannons +2 (one a side), burn 7 / smoke 10 / storm 7 %.
        Assert.Equal((hull + 19, sail + 44, load, sailors + 2, ports + 1), OnServer(_ => (s.FleetHullMax, s.FleetSailMax, s.FleetLoadMax, s.FleetSailorsMax, s.FleetCannonsPerSide)));
        Assert.Equal((7, 10, 7), OnServer(_ => (s.BurnResistPercent, s.SmokeResistPercent, s.StormResistPercent)));
        Assert.Equal(93, OnServer(_ => s.BurnTaken(100)));
        Assert.Equal(3, OnServer(_ => s.SmokeStacksTaken(3)));
        Assert.Equal(9, OnServer(_ => s.SmokeStacksTaken(10)));

        // The Ship Property window shows it in the STATUARY cell with its 0.70 tooltip properties.
        Assert.True(await captain.PumpUntilAsync(() => captain.World.Views.TryGetValue(SeaPackets.ShipEquipmentView, out var v)
            && v.Items.TryGetValue(ClientSession.FigureheadSlot, out var item) && item.TryGetValue("AddShipMaxHP", out object? hp) && Convert.ToInt32(hp) == 19, Wait),
            "no figurehead in the ship equipment view");

        OnServer(_ => s.FitShipArm(SeaPackets.ShipEquipmentView, ClientSession.FigureheadSlot));
        Assert.Null(OnServer(_ => s.Character.ShipFigurehead));
        // taken off onto the ship's Equip page, never the bag (Soldier96 2026-12-18 SHIP-09)
        Assert.Contains(OnServer(_ => s.Bags[ViewId.ShipEquip].Values.Select(i => i.Name).ToList()), name => name == FireSwordfish);
        Assert.Equal((hull, sail, sailors, ports), OnServer(_ => (s.FleetHullMax, s.FleetSailMax, s.FleetSailorsMax, s.FleetCannonsPerSide)));
    }

    /// <summary>Soldier96 2026-12-26: the own ship at anchor in port, built from the fleet view, lacked the figurehead and
    /// the armour the same ship showed at sea. Whatever makes up a ship's look must be the same in both.</summary>
    [Client070InstallFact]
    public async Task The_fleet_view_shows_the_ship_as_she_looks_at_sea()
    {
        using GameClient captain = await JoinAsync("itdocklook");
        captain.Say($"/give {FireSwordfish} 1");
        captain.Say($"/give {ShipArmour} 1");
        await Pump(captain, 800);
        ClientSession s = Session("Itdocklook");
        int Shown(string name) => captain.World.Views.TryGetValue(ViewId.Ship, out var v) && v.Items.TryGetValue(1, out var ship)
            && ship.TryGetValue(name, out object? value) ? Convert.ToInt32(value) : -1;
        int figurehead = ShipFittingTables.FigureheadModel(ShipFittingTables.Figurehead(FireSwordfish)!);
        int armour = ShipFittingTables.ArmourModel(ShipFittingTables.Armour(ShipArmour)!);
        Assert.True(figurehead > 0 && armour > 0);

        OnServer(_ => s.FitShipArm(ViewId.BagItems, BagSlot(s, FireSwordfish)));
        OnServer(_ => s.FitShipArm(ViewId.BagItems, BagSlot(s, ShipArmour)));
        Assert.True(await captain.PumpUntilAsync(() => Shown("S/ArmStatuary") == figurehead && Shown("S/ArmArmor") == armour, Wait),
            $"fleet view: figurehead {Shown("S/ArmStatuary")}, armour {Shown("S/ArmArmor")}");

        string[] look = ["ShipModel", "S/Level", "S/Color", "S/MastFront", "S/MastMiddle", "S/MastBack", "S/SailTex", "RatioSailHP", "S/ArmStatuary", "S/ArmArmor"];
        (PropertyBag port, PropertyBag sea) = OnServer(_ =>
        {
            var ship = new PropertyBag();
            s.ApplyFleetShip(ship);
            s.ApplySeaShip(ship);
            return (s.FleetShipDetails(), ship);
        });
        foreach (string name in look)
            Assert.True(port.ContainsKey(name) && sea.ContainsKey(name) && Convert.ToInt32(port[name]) == Convert.ToInt32(sea[name]), $"{name} differs between port and sea");

        // taken off again: the view must say so, a missing value would leave the old one standing
        OnServer(_ => s.FitShipArm(SeaPackets.ShipEquipmentView, ClientSession.FigureheadSlot));
        OnServer(_ => s.FitShipArm(SeaPackets.ShipEquipmentView, ClientSession.ArmourSlot));
        Assert.True(await captain.PumpUntilAsync(() => Shown("S/ArmStatuary") == 0 && Shown("S/ArmArmor") == 0, Wait), "the old fittings stay on the ship in port");
    }

    [Client070InstallFact]
    public async Task Armour_takes_its_reduction_off_volleys_and_rams_wears_and_is_repaired_with_the_hull()
    {
        using GameClient captain = await JoinAsync("itshiparmour");
        captain.Say($"/give {ShipArmour} 1");
        await Pump(captain, 800);
        ClientSession s = Session("Itshiparmour");
        OnServer(_ => s.FitShipArm(ViewId.BagItems, BagSlot(s, ShipArmour)));
        Assert.Equal(ShipArmour, OnServer(_ => s.Character.ShipArmour?.Name));
        Assert.Equal((6, 5, 0), OnServer(_ => (s.ArmourHullReduction, s.ArmourSailReduction, s.ArmourRamReduction)));

        AmmunitionDefinition ball = OnServer(context => SeaWorld.Of(context).Data.Ammunition.First(a => a.Hull > 0));
        VolleyDamage bare = CombatRules.Volley(4, 60, ball, 0, 0);
        VolleyDamage armoured = CombatRules.Volley(4, 60, ball, 6, 5);
        Assert.True(armoured.Hull < bare.Hull, $"armour took nothing off: {armoured.Hull} vs {bare.Hull}");

        // A fifth of the hull damage received (ShipArmourWearTests); at 0 the armour breaks apart and is lost (owner 2026-12-25).
        int max = OnServer(_ => ClientSession.MaxDurability(s.Character.ShipArmour!));
        Assert.Equal(1385, max);
        OnServer(_ => { s.WearArmour(25); return 0; });
        Assert.Equal(max - 5, OnServer(_ => ClientSession.Durability(s.Character.ShipArmour!)));
        Assert.True(OnServer(_ => s.ShipArmWear) >= 5, "the shipyard repair bill does not count the armour");
        OnServer(_ => { s.Character.ShipArmour!.Wear = max - 1; s.WearArmour(25); return 0; });
        Assert.Null(OnServer(_ => s.Character.ShipArmour));
        Assert.Equal((0, 0), OnServer(_ => (s.ArmourHullReduction, s.ArmourSailReduction)));

        // Ram Proof: DDBump comes off every ram.
        OnServer(_ => { s.Character.ShipArmour = new ItemStack { Name = RamProof, Amount = 1 }; return 0; });
        Assert.Equal(80, OnServer(_ => s.ArmourRamTaken(100)));
        Assert.Equal(1, OnServer(_ => s.ArmourRamTaken(10)));
    }

    [Client070InstallFact]
    public async Task Route_stunt_arc_bonus_is_sent_for_the_sea_arcs_and_the_cannon_tooltip()
    {
        using GameClient captain = await JoinAsync("itarcbonus");
        await Pump(captain, 400);
        ClientSession s = Session("Itarcbonus");
        OnServer(_ =>
        {
            s.Character.UniqueSkills.Add(new UniqueSkillEntry { Key = "WORK_USKILL_PJGL", Level = 2 });
            s.Character.CannonsLeft = Math.Max(1, s.Character.CannonsLeft);
            s.RefreshCannonArcs();
            return 0;
        });
        Assert.True(await captain.PumpUntilAsync(() => captain.World.Self.Properties.TryGetValue("AddFireAngle", out object? angle) && Convert.ToSingle(angle) == 6f, Wait),
            "AddFireAngle never reached the client");
        Assert.True(captain.World.Views.TryGetValue(SeaPackets.ShipEquipmentView, out var view)
            && view.Items.Values.Any(item => item.TryGetValue("FireAngle_f", out object? plus) && Convert.ToSingle(plus) == 6f), "no Plus Firing Angle on the cannon");
    }
    [Fact]
    public void Figurehead_price_is_the_52pk_value_over_ten()
    {
        // BBO live: Fire Dolphin Figurehead "Unit Price 3,784"; 52pk value column 37,836 (stats identical).
        Assert.Equal(3784, ShipFittingTables.Figurehead(FireDolphin)!.Price);
        Assert.Equal(404, ShipFittingTables.Figurehead(FireSwordfish)!.Price);
    }

    [Fact]
    public void Mechanical_hooks_and_tracer_throwers_are_grappling_slot_throwers()
    {
        ThrowerDefinition hook = SeaWeapons.Thrower("IDName00003594")!;
        Assert.Equal(("Slow", 1, 10f, SeaWeapons.MechanicalSlowPercent, 4), (hook.Kind, hook.Level, hook.Range, hook.Amount, hook.Seconds));
        Assert.Equal(37f, SeaWeapons.Thrower("IDName00003603")!.Range);
        ThrowerDefinition tracer = SeaWeapons.Thrower("IDName00003624")!;
        Assert.Equal(("Tracer", 10, 20), (tracer.Kind, tracer.Amount, tracer.Seconds));
        ThrowerDefinition falcon = SeaWeapons.Thrower("IDName00003633")!;
        Assert.Equal((20, 40, 45000), (falcon.Amount, falcon.Seconds, falcon.Price));
        Assert.Equal("Hook", ItemCatalog.Text("IDName00003594", "GoodsType"));
        Assert.Equal("Tracer", ItemCatalog.Text("IDName00003624", "Thrower"));
    }

    [Fact]
    public void Tier_twelve_rebuild_needs_the_other_two_attributes_at_61()
    {
        var step = new RebuildStep { Tier = 12, AttributeLevel = 100 };
        Assert.Equal(61, ShipRebuildRules.SecondaryLevel(step));
        Assert.Equal(0, ShipRebuildRules.SecondaryLevel(new RebuildStep { Tier = 10 }));
        var owned = new OwnedShip { LevelLoad = 100, LevelMove = 61, LevelFight = 40 };
        Assert.Equal(40, ShipRebuildRules.OtherAttributes(owned, ShipRebuildRules.Merchant).Level);
    }

    [Client070InstallFact]
    public async Task Hook_tracer_mine_and_telescope_requirements_work_on_a_player_ship()
    {
        using GameClient captain = await JoinAsync("itthrowers");
        await Pump(captain, 400);
        ClientSession s = Session("Itthrowers");
        OnServer(_ =>
        {
            // the novice boat lays level-1 mines only; mines above need a merchant ship of their level
            Assert.Null(s.MineRefusal(SeaWeapons.Mine("IDName00004807")!));
            Assert.Contains("merchant ship", s.MineRefusal(SeaWeapons.Mine("IDName00004808")!));
            // the plain Telescope: ship level 2 and Maneuverability 11
            Assert.NotNull(s.TelescopeRefusal(ClientSession.PlainTelescope));
            // tracer and hook effects
            Assert.Equal(0, s.TracerHitBonus);
            Assert.Equal(1f, s.HookedSpeedFactor);
            s.TakeHook(s, 50, 5);
            Assert.Equal(0.5f, s.HookedSpeedFactor);
            return 0;
        });
    }
}
