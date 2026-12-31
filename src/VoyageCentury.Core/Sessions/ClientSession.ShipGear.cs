using System.Globalization;
using System.Text.Json;
using VoyageCentury.Core.Data;
using VoyageCentury.Core.Logging;
using VoyageCentury.Core.Persistence;
using VoyageCentury.Core.Protocol;
using VoyageCentury.Core.Protocol.Packets;

namespace VoyageCentury.Core.Sessions;

/// <summary>
/// Every ship keeps her own equipment (owner's decision 2026-12-27; BBO does the same: "Fittings followed their own hulls",
/// field notes of 24 December 2026). Cannons, figurehead, armour, ram, grappling hook, thrower, net and mines stay on a ship that
/// is left in the dock and come back with her. The telescope, the crew, the magazine and the hold go with the captain.
/// The list of the fleet shows what each ship carries (script "ShipGear"), and a piece of a docked ship can be brought to the
/// ship in use in the same port (TakeShipGear).
/// </summary>
public sealed partial class ClientSession
{
    public const string TakeShipGearCommand = "TakeShipGear";

    private List<int> _listRows = [];
    private string _listMode = FleetListOwn;

    /// <summary>The figurehead of a ship of the fleet, docked or in use.</summary>
    private FigureheadRow? FigureheadOf(OwnedShip ship)
        => ReferenceEquals(ship, ActiveShip) ? FittedFigurehead : ship.Gear?.Figurehead is { } piece ? ShipFittingTables.Figurehead(piece.Name) : null;

    private ItemStack Piece(string name, int wear) => new() { Name = name, Photo = Context.Data.PhotoOf(name), Amount = 1, Wear = Math.Max(0, wear) };

    /// <summary>What lies in a ship's cells beside the cannons: the cell (a thrower, net or mines by their kind) and the piece. The
    /// arms are kept by name, so theirs is a new copy with the wear.</summary>
    private List<(int Cell, ItemStack Item)> GearAboard(OwnedShip ship)
    {
        ShipGear gear = ship.Gear ?? new ShipGear();
        if (ReferenceEquals(ship, ActiveShip))
            gear = new ShipGear
            {
                Figurehead = Character.ShipFigurehead, Armour = Character.ShipArmour, Net = Character.ShipNet, Mine = Character.ShipMine,
                Ram = Character.ShipRam, RamWear = Character.ShipRamWear, Hook = Character.ShipHook, HookWear = Character.ShipHookWear,
                Thrower = Character.ShipThrower, ThrowerWear = Character.ShipThrowerWear,
            };
        var pieces = new List<(int, ItemStack)>();
        if (gear.Armour != null) pieces.Add((ArmourSlot, gear.Armour));
        if (gear.Figurehead != null) pieces.Add((FigureheadSlot, gear.Figurehead));
        if (gear.Ram.Length > 0) pieces.Add((RamItemSlot, Piece(gear.Ram, gear.RamWear)));
        if (gear.Hook.Length > 0) pieces.Add((HookSlot, Piece(gear.Hook, gear.HookWear)));
        if (gear.Thrower.Length > 0) pieces.Add((ThrowerSlot, Piece(gear.Thrower, gear.ThrowerWear)));
        if (gear.Net != null) pieces.Add((NetSlot, gear.Net));
        if (gear.Mine != null) pieces.Add((MineSlot, gear.Mine));
        return pieces;
    }

    private static void EmptyCell(ShipGear gear, int cell)
    {
        switch (cell)
        {
            case ArmourSlot: gear.Armour = null; break;
            case FigureheadSlot: gear.Figurehead = null; break;
            case RamItemSlot: (gear.Ram, gear.RamWear) = ("", 0); break;
            case HookSlot: (gear.Hook, gear.HookWear) = ("", 0); break;
            case ThrowerSlot: (gear.Thrower, gear.ThrowerWear) = ("", 0); break;
            case NetSlot: gear.Net = null; break;
            case MineSlot: gear.Mine = null; break;
        }
    }

    /// <summary>Empties the cells of the Ship Property window before another ship's set is shown (the cannons have their own way).</summary>
    private void ClearShipCells()
    {
        foreach ((int cell, _) in GearAboard(ActiveShip))
            Send(ViewPackets.RemoveItem(SeaPackets.ShipEquipmentView, CellOf(cell)), "(stays on the docked ship)");
    }

    private sealed record ShownPiece(int Cell, string Name, TalkProperty[] Props);
    private sealed record ShownGear(int Index, int Figurehead, int Armour, List<ShownPiece> Pieces, int Fee, int Trip, int Left, string Colony);

    /// <summary>What each ship of the list carries (and the fee and seconds to have her brought here, or how long she is still under way), for the icons and the picture of the ship: before the list itself, with its serial.</summary>
    private void SendFleetGear(List<int> order)
    {
        var ships = new List<ShownGear>();
        for (int i = 0; i < order.Count; i++)
        {
            OwnedShip owned = Character.Fleet![order[i]];
            bool active = order[i] == Character.ActiveShip, away = _listMode == FleetListDock && !active && !LiesHere(owned);
            List<(int Cell, ItemStack Item)> pieces = GearAboard(owned);
            string left = active ? SideCannon(0).Name : Sea.Data.FindCannon(owned.CannonName)?.Name ?? Sea.Data.Cannons[0].Name;
            string right = active ? SideCannon(1).Name : Sea.Data.FindCannon(owned.CannonNameRight)?.Name ?? left;
            int onLeft = active ? Character.CannonsLeft : owned.CannonsLeft, onRight = active ? Character.CannonsRight : owned.CannonsRight;
            if (onLeft > 0) pieces.Add((SeaPackets.LeftCannonSlot, new ItemStack { Name = left, Photo = Context.Data.PhotoOf(left), Amount = onLeft }));
            if (onRight > 0) pieces.Add((SeaPackets.RightCannonSlot, new ItemStack { Name = right, Photo = Context.Data.PhotoOf(right), Amount = onRight }));
            ShipArmourRow? armour = pieces.Find(piece => piece.Cell == ArmourSlot).Item is { } plates ? ShipFittingTables.Armour(plates.Name) : null;
            ships.Add(new(i + 1, FigureheadOf(owned) is { } figure ? ShipFittingTables.FigureheadModel(figure) : 0, armour != null ? ShipFittingTables.ArmourModel(armour) : 0,
                pieces.Select(piece => new ShownPiece(piece.Cell, piece.Item.Name, ShownProperties(piece.Item))).ToList(),
                away ? BringFee(owned) : 0, away ? BringSeconds(owned) ?? 0 : 0, active ? 0 : VoyageSeconds(owned, GameClock.UnixSeconds), away ? ColonyInTheWay(owned) : ""));
        }
        SendJson("ShipGear", "Ships", JsonSerializer.Serialize(new { Serial = _fleetSerial, Ships = ships }));
    }

    private TalkProperty[] ShownProperties(ItemStack item)
    {
        PropertyBag bag = ItemProperties(item, 0);
        int max = MaxDurability(item);
        if (max > 0) (bag["DFG"], bag["DFGMax"]) = (Durability(item), max);
        return bag.Where(pair => pair.Value is not string { Length: 0 }).Select(pair => pair.Value is string text
            ? new TalkProperty(pair.Key, text, 0)
            : new TalkProperty(pair.Key, null, Convert.ToDouble(pair.Value, CultureInfo.InvariantCulture))).Where(property => property.S != null || property.N != 0).ToArray();
    }

    /// <summary>
    /// A piece of a ship docked in this port onto the ship in use: onto her Equip page, and from there into the cell when that is
    /// empty and she may carry it (the usual rules say why not). <paramref name="serial"/> and <paramref name="name"/> guard against
    /// a second click and a list from before a change.
    /// </summary>
    public void TakeShipGear(int serial, int index, int cell, string name)
    {
        EnsureFleet();
        EnsureShipState();
        if (serial != _fleetSerial || index < 1 || index > _listRows.Count || _listRows[index - 1] >= Character.Fleet!.Count)
        {
            SendFleetList(_listMode);
            return;
        }
        OwnedShip owned = Character.Fleet![_listRows[index - 1]];
        if (ReferenceEquals(owned, ActiveShip) || owned.Gear == null || GearAboard(owned).Find(piece => piece.Cell == cell).Item is not { } item || item.Name != name)
        {
            SendFleetList(_listMode);
            return;
        }
        if (AtSea)
        {
            SystemMessage("Ship equipment can only be taken off in port.");
            return;
        }
        if (UnderWay(owned))
        {
            SystemMessage(UnderWayWords(owned), SystemMessageKind.Prompt);
            return;
        }
        if (!DockedHere(owned))
        {
            SystemMessage($"{OwnedName(owned)} is located at {PortShown(DockOf(owned))}. Her equipment can only be fetched there.", SystemMessageKind.Prompt);
            return;
        }
        int ports = ShipTypeOf(owned).CannonsPerSide;
        if (cell == FigureheadSlot && Math.Max(owned.CannonsLeft, owned.CannonsRight) > ports)
        {
            SystemMessage($"Take some cannons off {OwnedName(owned)} first: without the figurehead she has {ports} gun ports a side.", SystemMessageKind.Prompt);
            return;
        }
        if (!StowOnShip(item, "(from a docked ship)")) return;
        EmptyCell(owned.Gear, cell);
        if (owned.Gear.Bare) owned.Gear = null;
        int slot = ShipEquipSlotOf(item);
        if (slot != 0) RefreshDurability(ViewId.ShipEquip, slot);
        SystemMessage($"The {Context.Data.NameOf(name)} was brought from the {OwnedName(owned)} to your ship's Equip page.");
        Log.Info(Tag, $"{Name} takes {name} from the docked {OwnedName(owned)}");
        if (slot != 0 && GearAboard(ActiveShip).All(piece => piece.Cell != cell)) FitShipArm(ViewId.ShipEquip, slot);
        Save();
        SendFleetList(_listMode);
    }

    /// <summary>Whether everything a docked ship carries finds a place when she is sold, as StowGear will put it: the Equip page as long
    /// as it has slots and the hold can carry it, else the warehouse. Her cannons go first and are counted.</summary>
    private bool GearFits(OwnedShip owned)
    {
        List<ItemStack> all = GunsAboard(owned).Select(gun => new ItemStack { Name = gun.Name, Amount = gun.Count }).Concat(GearAboard(owned).Select(piece => piece.Item)).ToList();
        Dictionary<int, ItemStack> page = OwnSlots(ViewId.ShipEquip)!;
        int slots = ViewId.ShipEquipSlots - page.Count, stored = WarehouseSlots - Character.Warehouse.Count;
        float load = ShipLoad, kept = Character.Warehouse.Values.Sum(CarriedWeight);
        foreach (ItemStack item in all)
        {
            float weight = ItemCatalog.Weight(item.Name) * item.Amount;
            bool joins = !Unstackable(item.Name) && !Economy.ItemQuality.Distinct(item);
            bool carried = weight <= 0 || load + weight <= ShipLoadMax;
            if (carried && (slots > 0 || joins && page.Values.Any(other => Economy.ItemQuality.TakesMore(other, item.Name, item.Found))))
            {
                if (!(joins && page.Values.Any(other => Economy.ItemQuality.TakesMore(other, item.Name, item.Found)))) slots--;
                load += weight;
            }
            else if (stored > 0 && kept + CarriedWeight(item) <= WarehouseLoadMax)
            {
                stored--;
                kept += CarriedWeight(item);
            }
            else return false;
        }
        return true;
    }

    /// <summary>Takes a sold ship's set off her: onto the Equip page of the ship in use, else into the warehouse.</summary>
    private void StowGear(OwnedShip owned, string shipName)
    {
        List<(int Cell, ItemStack Item)> pieces = GearAboard(owned);
        owned.Gear = null;
        foreach ((_, ItemStack item) in pieces)
        {
            int amount = item.Amount;
            string where = "your ship's Equip page";
            if (HoldRefusal(item.Name, amount, always: true) == null && PlaceStack(ViewId.ShipEquip, item, "(from a sold ship)"))
            {
                if (ShipEquipSlotOf(item) is var slot and not 0) RefreshDurability(ViewId.ShipEquip, slot);
                RefreshLoad();
            }
            else
            {
                WarehouseStore(item, anySlot: true);
                where = "your warehouse";
            }
            SystemMessage(amount == 1 ? $"The {Context.Data.NameOf(item.Name)} from the {shipName} is now in {where}." : $"{amount} x {Context.Data.NameOf(item.Name)} from the {shipName} are now in {where}.");
        }
    }

    /// <summary>Told once to captains of a save from before: since then every ship keeps her own set.</summary>
    private void AnnounceShipGear()
    {
        if (Character.ShipsKeepGearTold || IsBot) return;
        Character.ShipsKeepGearTold = true;
        if (Character.Fleet is { Count: > 1 })
            SystemMessage($"From now on each of your ships keeps her own figurehead, armour, ram and the rest, as she keeps her cannons. Everything you had fitted is on the {ShipName}.", SystemMessageKind.Upgrade);
        Save();
    }
}
