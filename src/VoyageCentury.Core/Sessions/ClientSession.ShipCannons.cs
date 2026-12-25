using VoyageCentury.Core.Data;
using VoyageCentury.Core.Logging;
using VoyageCentury.Core.Persistence;
using VoyageCentury.Core.Protocol;
using VoyageCentury.Core.Protocol.Packets;

namespace VoyageCentury.Core.Sessions;

/// <summary>
/// Fitting and taking off cannons (player report "can't seem to take cannons off the ship": the Ship Property cannon cells
/// had no right-click and the server had no way back from a mounted gun). 0.70: the window has one cell a side, Suspend.ini
/// Other_000010514 / 10515 "Install Larboard Cannon Here" / "Install Starboard Cannon Here", and the ship object carries a
/// count and a model for each side (common_table.ini S/NumCannonL / S/NumCannonR, S/ModelCannonL / S/ModelCannonR) [client],
/// so each side holds one stack of one cannon type; the two sides may differ. Cannons are articles (itemprops.json: ItemType
/// 13, GoodsType Cannon, Weight 3).
/// <list type="bullet">
/// <item>A right-click (or a drop on the ship cells) on a stack of cannons in a bag or on the ship's pages, in port, fills the
/// larboard side up to its gun ports, then the starboard side; what does not fit stays where it was (100 cannons on a ship
/// with 75 ports a side: 75 larboard, 25 starboard). A side that holds another type is skipped: it has to be emptied first.
/// The shipyard's checks apply (Cannon Fight level = grade, ship level).</item>
/// <item>A right-click on a side's cell (or dragging it off), in port, takes that side's whole stack into the bag; when the
/// bag has no slot or the captain cannot carry the weight, into the ship's hold page; when neither can take it, nothing
/// moves.</item>
/// <item>At sea neither is possible ("Ship equipment can only be taken off in port.", as rams, hooks, nets and fittings) [server:
/// 0.70 has no message text for this in the client files].</item>
/// </list>
/// Nothing in 0.70 requires a minimum number of guns, so emptying both sides is allowed; the figurehead's extra gun ports are
/// guarded the other way round (FittingRefusal: cannons must come off before the figurehead does).
/// </summary>
public sealed partial class ClientSession
{
    private static string SideLabel(int side) => side == 0 ? "larboard" : "starboard";

    private static int CannonSlot(int side) => side == 0 ? SeaPackets.LeftCannonSlot : SeaPackets.RightCannonSlot;

    private int CannonCount(int side) => side == 0 ? Character.CannonsLeft : Character.CannonsRight;

    /// <summary>Sets the larboard and starboard gun types (a side without guns takes the other side's type).</summary>
    private void SetCannonTypes(string left, string right)
    {
        if (Character.CannonsLeft <= 0 && Character.CannonsRight > 0) left = right;
        if (Character.CannonsRight <= 0) right = left;
        Character.CannonName = left;
        Character.CannonNameRight = right == left ? "" : right;
    }

    /// <summary>Why <paramref name="amount"/> cannons taken off cannot go onto the ship's Equip page, or null when they can. Ship
    /// equipment taken off stays with the ship and never goes into the character's bag (Soldier96 2026-12-18 SHIP-09; Cod rc8
    /// "Unequipping guns gets them into character item tab not into the ship equipment tab"): when the page is full or the
    /// hold cannot carry them (the load stays within Loading Capacity, SHIP-10) they stay mounted.</summary>
    private string? CannonStowRefusal(string name, int amount)
    {
        int page = ShipPageFor(name);
        Dictionary<int, ItemStack> slots = OwnSlots(page)!;
        bool room = slots.Values.Any(stack => stack.Name == name && stack.Pet == null && !Economy.ItemQuality.Distinct(stack))
            || FreeSlot(slots, Capacity(page)) != 0;
        string label = Context.Data.NameOf(name);
        if (!room) return $"There is no room for {amount} x {label} on your ship's Equip page: make room there first.";
        return HoldRefusal(name, amount, always: true) is { } full ? $"{full} Unload some cargo first." : null;
    }

    /// <summary>Puts cannons taken off onto the ship's Equip page; the place's name, or null when it has no room for them.</summary>
    private string? StowCannons(string name, int amount, string note)
    {
        if (CannonStowRefusal(name, amount) != null) return null;
        PlaceStack(ShipPageFor(name), new ItemStack { Name = name, Photo = Context.Data.PhotoOf(name), Amount = amount }, note);
        RefreshLoad();
        return "your ship's Equip page";
    }

    /// <summary>
    /// Guns over the gun ports come off into the ship's Equip page, or the warehouse when that has no room, with a message:
    /// a type with fewer ports than the saved guns (a figure changed, an old save), a rebuild into a smaller ship, a figurehead
    /// taken off, or a docked ship taken out. Before, they were clamped away. Called at login and wherever the ports change.
    /// </summary>
    private void StowCannonsOverPorts()
    {
        EnsureShipState();
        int ports = FleetCannonsPerSide;
        bool moved = false;
        for (int side = 0; side < 2; side++)
        {
            int extra = CannonCount(side) - ports;
            if (extra <= 0) continue;
            string name = SideCannon(side).Name;
            string place = StowCannons(name, extra, "(guns over the ports taken off)") ?? StoreCannonsInWarehouse(name, extra);
            if (side == 0) Character.CannonsLeft = ports;
            else Character.CannonsRight = ports;
            moved = true;
            SystemMessage($"{extra} x {Context.Data.NameOf(name)} taken off the {SideLabel(side)} side and put in {place}: she has only {ports} gun ports a side now.");
            Log.Info(Tag, $"{Name}: {extra} x {name} over the {ports} ports of the {SideLabel(side)} side taken off ({place})");
        }
        if (!moved) return;
        SetShipCannons(Character.CannonsLeft, Character.CannonsRight);
        RefreshLoad();
        Save();
    }

    private string StoreCannonsInWarehouse(string name, int amount)
    {
        WarehouseStore(new ItemStack { Name = name, Photo = Context.Data.PhotoOf(name), Amount = amount }, anySlot: true);
        return "your warehouse";
    }

    /// <summary>Re-sends a side's cell from scratch (its type changed).</summary>
    private void RecastCannonCell(int side)
    {
        int slot = CannonSlot(side);
        if (_cannonSlotsShown.Remove(slot)) Send(ViewPackets.RemoveItem(SeaPackets.ShipEquipmentView, slot), "(cannons re-cast)");
    }

    /// <summary>A stack of cannons from a bag or ship page onto the gun ports (larboard first). False when it is no cannon.</summary>
    private bool FitCannons(int view, int index, ItemStack item)
    {
        if (Sea.Data.FindCannon(item.Name) is not { } cannon) return false;
        if (AtSea)
        {
            SystemMessage("Cannons can only be fitted in port.");
            return true;
        }
        if (cannon.Grade > Math.Max(1, UniqueSkillLevel("US_CANNON")))
        {
            SystemMessage($"That cannon needs Cannon Fight Level {cannon.Grade}.");
            return true;
        }
        if (cannon.Grade > Math.Max(1, ShipTier))
        {
            SystemMessage($"That cannon can only be installed on a ship of level {cannon.Grade}.");
            return true;
        }
        EnsureShipState();
        int ports = FleetCannonsPerSide;
        int[] counts = [Character.CannonsLeft, Character.CannonsRight];
        string[] names = [SideCannon(0).Name, SideCannon(1).Name];
        bool[] retyped = [false, false];
        int left = item.Amount, other = -1;
        for (int side = 0; side < 2 && left > 0; side++)
        {
            if (counts[side] > 0 && names[side] != cannon.Name)
            {
                other = other < 0 ? side : other;
                continue;
            }
            int put = Math.Min(Math.Max(0, ports - counts[side]), left);
            if (put <= 0) continue;
            retyped[side] = names[side] != cannon.Name;
            counts[side] += put;
            names[side] = cannon.Name;
            left -= put;
        }
        int mounted = item.Amount - left;
        if (mounted <= 0)
        {
            SystemMessage(other >= 0
                ? $"Take the {Context.Data.NameOf(names[other])} off the {SideLabel(other)} side first: each side holds one type of cannon."
                : "Every gun port of your ship already holds a cannon.");
            return true;
        }
        TakeFrom(view, index, mounted, "(cannons fitted)");
        Character.CannonsLeft = counts[0];
        Character.CannonsRight = counts[1];
        SetCannonTypes(names[0], names[1]);
        for (int side = 0; side < 2; side++)
            if (retyped[side]) RecastCannonCell(side);
        SetShipCannons(counts[0], counts[1]);
        SendShipDetails();
        RefreshLoad();
        string label = Context.Data.NameOf(cannon.Name);
        SystemMessage($"{mounted} x {label} mounted: {Character.CannonsLeft} larboard, {Character.CannonsRight} starboard."
            + (left > 0 ? $" {left} did not fit and stay where they were." : ""));
        Save();
        Log.Info(Tag, $"{Name} fits {mounted} x {cannon.Name} ({Character.CannonsLeft}/{Character.CannonsRight})");
        return true;
    }

    /// <summary>Takes one side's whole stack of cannons off into the bag (or the hold), in port.</summary>
    private bool UnfitCannons(int slot)
    {
        EnsureShipState();
        int side = slot == SeaPackets.LeftCannonSlot ? 0 : 1;
        int count = CannonCount(side);
        if (count <= 0) return true;
        if (AtSea)
        {
            SystemMessage("Ship equipment can only be taken off in port.");
            return true;
        }
        CannonDefinition cannon = SideCannon(side);
        string other = SideCannon(1 - side).Name;
        string label = Context.Data.NameOf(cannon.Name);
        if (CannonStowRefusal(cannon.Name, count) is { } refusal)
        {
            SystemMessage(refusal, SystemMessageKind.Prompt);
            return true;
        }
        string place = StowCannons(cannon.Name, count, "(cannons taken off)")!;
        if (side == 0) Character.CannonsLeft = 0;
        else Character.CannonsRight = 0;
        SetCannonTypes(side == 0 ? cannon.Name : other, side == 0 ? other : cannon.Name);
        SetShipCannons(Character.CannonsLeft, Character.CannonsRight);
        SendShipDetails();
        RefreshLoad();
        SystemMessage($"{count} x {label} taken off the {SideLabel(side)} side and put in {place}.");
        Save();
        Log.Info(Tag, $"{Name} takes {count} x {cannon.Name} off the {SideLabel(side)} side ({place})");
        return true;
    }

    /// <summary>The shipyard mounts <paramref name="cannon"/> on both sides: guns of another type come off first, into the
    /// bag or the hold (they used to vanish). False (said) when there is no room for them.</summary>
    private bool ClearOtherCannonTypes(CannonDefinition cannon)
    {
        var off = new List<(int Side, string Name, int Count)>();
        for (int side = 0; side < 2; side++)
            if (CannonCount(side) > 0 && SideCannon(side).Name != cannon.Name) off.Add((side, SideCannon(side).Name, CannonCount(side)));
        if (off.Count == 0) return true;
        foreach (IGrouping<string, (int Side, string Name, int Count)> type in off.GroupBy(entry => entry.Name))
        {
            if (CannonStowRefusal(type.Key, type.Sum(entry => entry.Count)) is not { } refusal) continue;
            SystemMessage($"Your {Context.Data.NameOf(type.Key)} have to come off first. {refusal}", SystemMessageKind.Prompt);
            return false;
        }
        foreach ((int side, string name, int count) in off)
        {
            string place = StowCannons(name, count, "(old cannons taken off)") ?? "your ship's Equip page";
            if (side == 0) Character.CannonsLeft = 0;
            else Character.CannonsRight = 0;
            RecastCannonCell(side);
            SystemMessage($"{count} x {Context.Data.NameOf(name)} taken off the {SideLabel(side)} side and put in {place} to make room for the new type.");
        }
        return true;
    }

    /// <summary>How many of <paramref name="cannon"/> the gun ports still take (sides of another type count as free: the
    /// shipyard takes those guns off first).</summary>
    private int CannonRoomFor(CannonDefinition cannon)
    {
        int ports = FleetCannonsPerSide, room = 0;
        for (int side = 0; side < 2; side++)
            room += ports - (SideCannon(side).Name == cannon.Name ? Math.Min(ports, CannonCount(side)) : 0);
        return Math.Max(0, room);
    }
}
