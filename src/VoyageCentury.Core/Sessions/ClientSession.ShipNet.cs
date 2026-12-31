using VoyageCentury.Core.Data;
using VoyageCentury.Core.Logging;
using VoyageCentury.Core.Persistence;
using VoyageCentury.Core.Protocol;
using VoyageCentury.Core.Protocol.Packets;

namespace VoyageCentury.Core.Sessions;

/// <summary>
/// The fishing net is ship equipment (Soldier96 rc8 SHIP-06: a right-click wore it in the character's weapon hand). 0.70
/// Suspend.ini, the Ship Property auxiliary cells (Other_000010516-18): "Ship auxiliaries, such as fishing net, torpedo,
/// grappling, etc. can be put here. Only one article of each type is acceptable." [client]; the 0.70 ship window draws the
/// net cell with the S/Fishnet picture (SHIP_ARMPOS_OTHER1, view 10 slot 8 in the OpenVCO client). A right-click on a net in
/// the bag (or a drop on the ship cells) fits it in port, like a ram or hook; a right-click on the fitted net takes it off.
/// The fitted copy keeps its own wear and is worn by each cast. A net only carried in the bag still lets the captain fish
/// (old saves, bots) [server].
/// </summary>
public sealed partial class ClientSession
{
    /// <summary>The net's first cell in view 10 (SHIP_ARMPOS_OTHER1); the captain may move it (ClientSession.AuxiliaryCells).</summary>
    public const int NetSlot = 8;

    /// <summary>ShipArmType sent for the fitted net [server: 0.70's value for nets is not in the client files].</summary>
    public const int NetArmType = 7;

    /// <summary>A fishing net or a ship arm: equipment for the ship's cells, never for the character's paperdoll.</summary>
    public static bool IsShipEquipment(string name)
        => FishingNet(name) || IsShipArm(name) || ItemCatalog.Number(name, "ItemType") == SeaPackets.ItemTypeShipEquipment;

    private bool FitShipNet(int view, int index, ItemStack item)
    {
        if (AtSea)
        {
            SystemMessage("Ship equipment can only be fitted in port.");
            return true;
        }
        if (Character.ShipNet != null && NoRoomForTaken(Character.ShipNet.Name, view, item)) return true;
        ItemStack fitted = item.Clone();
        fitted.Amount = 1;
        TakeFrom(view, index, 1, "(net fitted to the ship)");
        ItemStack? previous = Character.ShipNet;
        Character.ShipNet = fitted;
        if (previous != null) ReturnNetToBag(previous);
        ShowShipNet();
        RefreshLoad();
        SystemMessage($"The {Context.Data.NameOf(fitted.Name)} is fitted to your ship.");
        Save();
        Log.Info(Tag, $"{Name} fits {fitted.Name} to the ship");
        return true;
    }

    private bool UnfitShipNet()
    {
        if (Character.ShipNet is not { } net) return true;
        if (AtSea)
        {
            SystemMessage("Ship equipment can only be taken off in port.");
            return true;
        }
        if (FreeSlot(OwnSlots(ViewId.ShipEquip)!, ViewId.ShipEquipSlots) == 0 || HoldRefusal(net.Name, 1, always: true) != null)
        {
            SystemMessage(HoldRefusal(net.Name, 1, always: true) ?? "The ship's Equip page is full.", SystemMessageKind.Prompt);
            return true;
        }
        Character.ShipNet = null;
        Send(ViewPackets.RemoveItem(SeaPackets.ShipEquipmentView, CellOf(NetSlot)), "(net taken off)");
        ReturnNetToBag(net);
        RefreshLoad();
        SystemMessage($"The {Context.Data.NameOf(net.Name)} was taken off your ship and put on its Equip page.");
        Save();
        return true;
    }

    /// <summary>The net itself back into the bag (its wear kept: nets are unrepairable, so a copy never joins a stack).</summary>
    private void ReturnNetToBag(ItemStack net)
    {
        // onto the ship's Equip page (Soldier96 2026-12-18 SHIP-09), the bag only when that page is full
        if (PlaceStack(ViewId.ShipEquip, net, "(net onto the ship's Equip page)"))
        {
            RefreshDurability(ViewId.ShipEquip, ShipEquipSlotOf(net));
            return;
        }
        Dictionary<int, ItemStack> bag = Bags[ViewId.BagEquip];
        int view = ViewId.BagEquip;
        int slot = FreeSlot(bag, BagCapacity);
        if (slot == 0)
        {
            bag = Items;
            view = ViewId.BagItems;
            slot = FreeSlot(bag, BagCapacity);
        }
        if (slot == 0)
        {
            // never reached: the callers have asked for room
            Log.Error(Tag, $"{Name}: no room for {net.Name} taken off the ship, kept in the warehouse");
            WarehouseStore(net, anySlot: true);
            return;
        }
        bag[slot] = net;
        Send(ViewPackets.AddItem(view, slot, ItemProperties(net, slot)), "(net back in the bag)");
        RefreshDurability(view, slot);
    }

    private void ShowShipNet()
    {
        if (Character.ShipNet is not { } net) return;
        var item = new PropertyBag
        {
            ["Name"] = net.Name,
            ["Index"] = CellOf(NetSlot),
            ["FitCells"] = FitCells(net.Name),
            ["Amount"] = 1,
            ["Photo"] = net.Photo != 0 ? net.Photo : Context.Data.PhotoOf(net.Name),
            ["Kind"] = 0,
            ["ItemType"] = SeaPackets.ItemTypeShipEquipment,
            ["ShipArmType"] = NetArmType,
        };
        ItemCatalog.Extend(item, net.Name);
        int max = MaxDurability(net);
        if (max > 0)
        {
            int now = Durability(net);
            item["DFG"] = now;
            item["DFGMax"] = max;
            item["DFGAlert"] = 100 * now <= max * Yard.Rules.WearAlertPercent ? 1 : 0;
        }
        Send(ViewPackets.AddItem(SeaPackets.ShipEquipmentView, CellOf(NetSlot), SeaPackets.Known(item)), "(ship net)");
    }

    /// <summary>Wears the fitted net by a cast (Fishing Net Maintenance spares it as for a carried net).</summary>
    private void WearShipNet(ItemStack net, int points)
    {
        if (WearDown(CellOf(NetSlot), net, points, SeaPackets.ShipEquipmentView)) ShowShipNet();
    }

    /// <summary>
    /// Older saves wore a fishing net in the weapon hand (it had WearProp LeftHand). It moves onto the ship's net cell when
    /// that is empty, else into the bag; never left on the paperdoll.
    /// </summary>
    private void RehomeWornNets()
    {
        if (!Bags.TryGetValue(ViewId.Equipped, out Dictionary<int, ItemStack>? worn)) return;
        foreach ((int slot, ItemStack net) in worn.Where(pair => FishingNet(pair.Value.Name)).ToList())
        {
            if (Character.ShipNet == null)
            {
                worn.Remove(slot);
                Character.ShipNet = net;
                Log.Info(Tag, $"{Name}: {net.Name} moved from the weapon hand onto the ship");
                continue;
            }
            foreach ((int view, Dictionary<int, ItemStack> bag) in new[] { (ViewId.BagEquip, Bags[ViewId.BagEquip]), (ViewId.BagItems, Items) })
            {
                int free = FreeSlot(bag, BagCapacity);
                if (free == 0) continue;
                worn.Remove(slot);
                bag[free] = net;
                Log.Info(Tag, $"{Name}: {net.Name} moved from the weapon hand to the bag");
                break;
            }
        }
    }
}
