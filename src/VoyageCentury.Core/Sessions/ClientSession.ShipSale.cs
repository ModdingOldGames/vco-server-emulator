using VoyageCentury.Core.Data;
using VoyageCentury.Core.Logging;
using VoyageCentury.Core.Persistence;
using VoyageCentury.Core.Protocol;
using VoyageCentury.Core.Protocol.Packets;

namespace VoyageCentury.Core.Sessions;

/// <summary>
/// The captain's fleet as one list, and the sale of a docked ship at the Shipyard Boss. Neither is in 0.70: ours (owner's
/// decision 2026-12-26). The crew and the hold with its cargo belong to the captain and sail with the flagship; a docked ship
/// keeps her cannons and the rest of her equipment (ClientSession.ShipGear), which go onto the flagship's Equip page or into the
/// warehouse before the yard takes her. The list goes out as the script
/// "scFleetList serial,mode,most,port \b row \b row ...", a row being
/// "index,model,photo,tier,active,here,hull,hull max,sail,sail max,load,load max,cannons,Maneuverability,Military Equipment,
/// Structure,sale price,refusal,port,type key,colour,sail cloth,name" (the name last: it may hold anything). The index is the ship's place in
/// <see cref="FleetOrder"/>, the one ChangeShip and SellShip take.
/// </summary>
public sealed partial class ClientSession
{
    /// <summary>The list's modes: only to look at, the dock (take a ship out), the yard (sell one).</summary>
    public const string FleetListOwn = "own", FleetListDock = "dock", FleetListSell = "sell";

    public const string FleetListCommand = "FleetList", SellShipCommand = "SellShip";

    private int _fleetSerial;
    private int _saleScene;
    private List<int> _saleRows = [];

    /// <summary>The fleet's places as the dock and the lists show them: the flagship first, then the others as they came.</summary>
    private List<int> FleetOrder()
        => Enumerable.Range(0, Character.Fleet!.Count).OrderBy(i => i == Character.ActiveShip ? 0 : 1).ThenBy(i => i).Take(DockSlots).ToList();

    /// <summary>The fleet for the captain's own ship window: to look at, anywhere.</summary>
    public void ShowOwnShips() => SendFleetList(FleetListOwn);

    private void SendFleetList(string mode)
    {
        EnsureFleet();
        EnsureShipState();
        List<int> order = FleetOrder();
        (_listRows, _listMode) = (order, mode);
        var parts = new List<string> { $"{++_fleetSerial},{mode},{Yard.Rules.FleetMax},{PortShown(HerePort)}" };
        List<string> fitted = [];
        List<int> companies = [];
        for (int i = 0; i < order.Count; i++)
        {
            OwnedShip owned = Character.Fleet![order[i]];
            ShipDefinition type = ShipTypeOf(owned);
            bool active = order[i] == Character.ActiveShip;
            FigureheadRow? figure = FigureheadOf(owned);
            int hullMax = type.Hull + Yard.Rules.WeaponHull * (owned.LevelFight - 1) + Yard.Rules.StructureHull * (owned.LevelLoad - 1) + (figure?.Hull ?? 0);
            int sailMax = ShipParts.SailMax(Yard.Rules, owned, type.Sail + Yard.Rules.ManeuverSail * (owned.LevelMove - 1) + Yard.Rules.WeaponSail * (owned.LevelFight - 1) + (figure?.Sail ?? 0));
            int loadMax = type.Load + Yard.Rules.StructureLoad * (owned.LevelLoad - 1) + (figure?.Load ?? 0);
            object[] cells =
            [
                i + 1, type.Model, type.Photo, type.Tier, active ? 1 : 0, active || DockedHere(owned) ? 1 : 0,
                active ? ShipHull : owned.Hull < 0 ? hullMax : Math.Min(owned.Hull, hullMax), hullMax,
                active ? ShipSail : owned.Sail < 0 ? sailMax : Math.Min(owned.Sail, sailMax), sailMax,
                active ? ShipLoad : 0, active ? ShipLoadMax : loadMax,
                active ? Character.CannonsLeft + Character.CannonsRight : owned.CannonsLeft + owned.CannonsRight,
                owned.LevelMove, owned.LevelFight, owned.LevelLoad,
                ShipSale.Price(Yard, owned, type.Tier), mode == FleetListSell ? SaleRefusal(order[i]).Code : "",
                PortShown(active ? HerePort : DockOf(owned)), type.Name, owned.Color, active ? Character.SailCloth : owned.SailCloth,
                (active ? ShipName : OwnedName(owned)).Replace('\b', ' '),
            ];
            parts.Add(string.Join(',', cells));
            fitted.Add(ShipPartsText(owned).Replace(',', ':'));
            companies.Add(CompanyShips.Look(owned));
        }
        // ship by ship at the end of the head line: the masts and helms, then whose ships they are (S/Company)
        parts[0] += $",{string.Join(';', fitted)},{string.Join(';', companies)}";
        if (mode == FleetListSell) _saleRows = order;
        SendFleetGear(order);
        Send(ChatPackets.Script(0, "scFleetList " + string.Join('\b', parts)), "(fleet list)");
    }

    /// <summary>The Shipyard Boss's "Sell a ship": the list with what the yard pays, or why she cannot be sold.</summary>
    public void OpenShipSale(int npcId)
    {
        TalkingTo = npcId;
        _saleScene = Scene;
        SendFleetList(FleetListSell);
    }

    private void CloseShipSale()
    {
        _saleScene = 0;
        _saleRows = [];
    }

    /// <summary>Why the ship at <paramref name="place"/> of the fleet cannot be sold here and now: a code for the window and the
    /// words for the captain; both empty when she can.</summary>
    private (string Code, string Words) SaleRefusal(int place)
    {
        OwnedShip owned = Character.Fleet![place];
        if (AtSea || Gameplay.ShipyardOf(Scene) == null) return ("yard", "Ships are sold at a shipyard, in port.");
        if (Character.Fleet.Count <= 1) return ("last", "You can't sell your last ship.");
        if (place == Character.ActiveShip) return ("active", "You can't sell your flagship. Take another ship out of the dock first.");
        if (UnderWay(owned)) return ("way", UnderWayWords(owned));
        if (!DockedHere(owned)) return ("port", $"{OwnedName(owned)} is located at {PortShown(DockOf(owned))}. She can only be sold there.");
        foreach ((string gun, int count) in GunsAboard(owned))
            if (CannonStowRefusal(gun, count) is { } full) return ("guns", $"Her cannons have to come off first. {full}");
        if (owned.Gear != null && !GearFits(owned))
            return ("gear", $"There is no room for the equipment of the {OwnedName(owned)}: make room on your ship's Equip page or in your warehouse first.");
        if ((long)Money + ShipSale.Price(Yard, owned, ShipTypeOf(owned).Tier) > Rule.Economy.SilverCap)
            return ("purse", $"You can hold at most {Rule.Economy.SilverCap:N0} silver coins.");
        return ("", "");
    }

    /// <summary>The cannons a docked ship keeps, by type.</summary>
    private List<(string Name, int Count)> GunsAboard(OwnedShip owned)
    {
        string left = Sea.Data.FindCannon(owned.CannonName)?.Name ?? Sea.Data.Cannons[0].Name;
        string right = Sea.Data.FindCannon(owned.CannonNameRight)?.Name ?? left;
        return new[] { (Name: left, Count: owned.CannonsLeft), (Name: right, Count: owned.CannonsRight) }
            .Where(side => side.Count > 0).GroupBy(side => side.Name).Select(type => (type.Key, type.Sum(side => side.Count))).ToList();
    }

    /// <summary>
    /// Sells a docked ship for good. <paramref name="serial"/> is that of the list the captain chose from: a second click, or a
    /// list from before the fleet changed, sells nothing.
    /// </summary>
    public void SellShip(int serial, int index)
    {
        EnsureFleet();
        if (_saleScene != Scene)
        {
            SystemMessage("Ask a Shipyard Boss to sell a ship.");
            return;
        }
        if (serial != _fleetSerial || index < 1 || index > _saleRows.Count)
        {
            SendFleetList(FleetListSell);
            return;
        }
        int place = _saleRows[index - 1];
        if (SaleRefusal(place) is { Code.Length: > 0 } refusal)
        {
            SystemMessage(refusal.Words, SystemMessageKind.Prompt);
            SendFleetList(FleetListSell);
            return;
        }
        OwnedShip owned = Character.Fleet![place];
        ShipDefinition type = ShipTypeOf(owned);
        string name = OwnedName(owned);
        int price = ShipSale.Price(Yard, owned, type.Tier);
        foreach ((string gun, int count) in GunsAboard(owned))
        {
            // two types together can be too much for the hold when each alone is not: the warehouse takes the rest
            string where = StowCannons(gun, count, "(cannons of a sold ship)") ?? StoreCannonsInWarehouse(gun, count);
            SystemMessage($"{count} x {Context.Data.NameOf(gun)} from the {name} are now in {where}.");
        }
        StowGear(owned, name);
        Character.Fleet.RemoveAt(place);
        if (Character.ActiveShip > place) Character.ActiveShip--;
        SetMoney((long)Money + price);
        SystemMessage(price > 0 ? $"The {name} was sold for {price:N0} silver coins." : $"The yard took the {name}. She had no value.");
        Save();
        Log.Info(Tag, $"{Name} sells the {type.Label} {name} ({type.Model}, level {type.Tier}, attributes {owned.LevelMove}/{owned.LevelFight}/{owned.LevelLoad}) for {price}");
        if (_dockOpen) OpenDock();
        SendFleetList(FleetListSell);
    }
}
