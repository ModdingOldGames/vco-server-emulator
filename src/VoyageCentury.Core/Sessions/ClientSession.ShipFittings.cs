using VoyageCentury.Core.Data;
using VoyageCentury.Core.Logging;
using VoyageCentury.Core.Persistence;
using VoyageCentury.Core.Protocol;
using VoyageCentury.Core.Protocol.Packets;

namespace VoyageCentury.Core.Sessions;

/// <summary>
/// Figureheads and ship armour (docs/research/item-mechanics-gap.md). 0.70 Suspend.ini, the Ship Property cells:
/// Other_000010511 "Install Figurehead here. By installing Figurehead, you can improve the Ship Attributes"; Other_000010523
/// "Reconstruction and Figurehead will increase Ship Total Cannon Amount"; the window's cell 1 is S/ArmArmor (armour), cell 3
/// S/ArmStatuary (figurehead) [client]. Stats: Data/ShipFittingTables.cs. A figurehead adds hull and sail durability, load,
/// sailors and cannon ports (half on each side) and lowers burn damage, smoke and storm damage by its percentages; armour
/// takes its hull / sail / ramming reduction off every volley or ram the ship receives (the same rule as the NPC ships'
/// armour, CombatRules.Volley) and wears one point a ball that hits [estimate], doing nothing once worn out until the
/// shipyard repairs it with the hull. Both are fitted and taken off in port only, need a ship of their level
/// ("Equipment Requirements need ship Level N", BBO live tooltip) and go back to the bag with their wear.
/// Not modelled: figurehead experience and reconstruction at the shipyard (RebuildStatuary; 0.70 gives no costs).
/// </summary>
public sealed partial class ClientSession
{
    /// <summary>View-10 cells: 1 = ARMOR (S/ArmArmor), 3 = STATUARY (S/ArmStatuary) of the 0.70 dlgShipProperty.</summary>
    public const int ArmourSlot = 1;
    public const int FigureheadSlot = 3;
    public const string FigureheadGoodsType = "Figurehead";
    public const string ArmourGoodsType = "Ship Armor";

    public static bool IsShipFitting(string name) => ItemCatalog.Text(name, "GoodsType") is FigureheadGoodsType or ArmourGoodsType;

    public FigureheadRow? FittedFigurehead => Character.ShipFigurehead is { } f ? ShipFittingTables.Figurehead(f.Name) : null;

    public ShipArmourRow? FittedArmour => Character.ShipArmour is { } a ? ShipFittingTables.Armour(a.Name) : null;

    /// <summary>The armour still protects (not worn out).</summary>
    private ShipArmourRow? WorkingArmour => FittedArmour is { } row && Character.ShipArmour is { } stack && Durability(stack) > 0 ? row : null;

    public int ArmourHullReduction => WorkingArmour?.Hull ?? 0;
    public int ArmourSailReduction => WorkingArmour?.Sail ?? 0;
    public int ArmourRamReduction => WorkingArmour?.Ram ?? 0;

    /// <summary>Extra gun ports a side from the figurehead (its "Cannons +N" is the total, both sides).</summary>
    public int FigureheadCannonsPerSide => (FittedFigurehead?.Cannons ?? 0) / 2;

    /// <summary>Percent of storm damage the figurehead keeps off (Stormproof).</summary>
    public int StormResistPercent => Math.Clamp(FittedFigurehead?.StormResist ?? 0, 0, 100);
    public int BurnResistPercent => Math.Clamp(FittedFigurehead?.BurnResist ?? 0, 0, 100);
    public int SmokeResistPercent => Math.Clamp(FittedFigurehead?.SmokeResist ?? 0, 0, 100);

    /// <summary>Burning hull damage a second after the figurehead's "Withstand burn damages".</summary>
    public int BurnTaken(int perSecond) => perSecond <= 0 ? perSecond : Math.Max(1, perSecond * (100 - BurnResistPercent) / 100);

    /// <summary>Smoke stacks that take hold of the smoke a thrower lays (the figurehead's "Withstand smoke effects").</summary>
    public int SmokeStacksTaken(int stacks) => Math.Max(0, (int)Math.Round(stacks * (100 - SmokeResistPercent) / 100.0));

    /// <summary>Ramming damage after the Ram Proof armour (DDBump).</summary>
    public int ArmourRamTaken(int hull) => hull <= 0 ? hull : Math.Max(1, hull - ArmourRamReduction);

    /// <summary>The armour takes the hits of a volley (one point a ball) [estimate].</summary>
    public void WearArmour(int hits)
    {
        if (hits <= 0 || Character.ShipArmour is not { } armour || Durability(armour) <= 0) return;
        int before = Durability(armour);
        armour.Wear = Math.Min(MaxDurability(armour), armour.Wear + hits);
        if (before > 0 && Durability(armour) <= 0)
            SystemMessage($"Your {Context.Data.NameOf(armour.Name)} is broken. Have it repaired at a shipyard.", SystemMessageKind.Prompt);
        ShowShipFitting(ArmourSlot);
    }

    private bool FitShipFitting(int view, int index, ItemStack item)
    {
        bool figurehead = ItemCatalog.Text(item.Name, "GoodsType") == FigureheadGoodsType;
        if (AtSea)
        {
            SystemMessage("Ship equipment can only be fitted in port.");
            return true;
        }
        int needed = ItemCatalog.Number(item.Name, "NeedShipLevel", ItemCatalog.Number(item.Name, "Level", 1));
        if (Math.Max(1, ShipTier) < needed)
        {
            SystemMessage($"The {Context.Data.NameOf(item.Name)} needs a ship of level {needed}.");
            return true;
        }
        ItemStack? previous = figurehead ? Character.ShipFigurehead : Character.ShipArmour;
        if (figurehead && previous != null && FittingRefusal(ShipFittingTables.Figurehead(item.Name)) is { } refusal)
        {
            SystemMessage(refusal);
            return true;
        }
        ItemStack fitted = item.Clone();
        fitted.Amount = 1;
        TakeFrom(view, index, 1, figurehead ? "(figurehead fitted)" : "(ship armour fitted)");
        if (figurehead) Character.ShipFigurehead = fitted;
        else Character.ShipArmour = fitted;
        if (previous != null) ReturnFittingToBag(previous, figurehead);
        ShowShipFitting(figurehead ? FigureheadSlot : ArmourSlot);
        ShipFittingChanged();
        SystemMessage($"The {Context.Data.NameOf(fitted.Name)} is fitted to your ship.");
        Save();
        Log.Info(Tag, $"{Name} fits {fitted.Name} to the ship");
        return true;
    }

    /// <summary>Why the figurehead cannot be swapped for <paramref name="next"/> (null: nothing) or taken off: the guns,
    /// sailors and cargo its ports, berths and hold carry must fit the ship without it.</summary>
    private string? FittingRefusal(FigureheadRow? next)
    {
        int ports = ActiveShipType.CannonsPerSide + (next?.Cannons ?? 0) / 2;
        if (Math.Max(Character.CannonsLeft, Character.CannonsRight) > ports)
            return $"Take some cannons off first: without the figurehead your ship has {ports} gun ports a side.";
        int berths = Math.Max(1, ActiveShipType.Sailors) + (next?.Sailors ?? 0);
        if (Character.Sailors + Character.SailorsWounded > berths)
            return $"Dismiss some sailors first: without the figurehead your ship has room for {berths}.";
        int hold = FleetLoadMax - (FittedFigurehead?.Load ?? 0) + (next?.Load ?? 0) + (ShipLoadMax - FleetLoadMax);
        if (ShipLoad > hold)
            return $"Unload some cargo first: without the figurehead your ship carries {hold}.";
        return null;
    }

    private bool UnfitShipFitting(int slot)
    {
        bool figurehead = slot == FigureheadSlot;
        ItemStack? fitted = figurehead ? Character.ShipFigurehead : Character.ShipArmour;
        if (fitted == null) return true;
        if (AtSea)
        {
            SystemMessage("Ship equipment can only be taken off in port.");
            return true;
        }
        if (figurehead && FittingRefusal(null) is { } refusal)
        {
            SystemMessage(refusal);
            return true;
        }
        // onto the ship's Equip page (SHIP-09); refused when that is full or the ship cannot carry it
        if (!StowOnShip(fitted, "(ship fitting taken off)")) return true;
        if (figurehead) Character.ShipFigurehead = null;
        else Character.ShipArmour = null;
        Send(ViewPackets.RemoveItem(SeaPackets.ShipEquipmentView, slot), "(ship fitting taken off)");
        RefreshDurability(ViewId.ShipEquip, ShipEquipSlotOf(fitted));
        ShipFittingChanged();
        SystemMessage($"The {Context.Data.NameOf(fitted.Name)} was taken off your ship and put on its Equip page.");
        Save();
        Log.Info(Tag, $"{Name} takes {fitted.Name} off the ship");
        return true;
    }

    /// <summary>The cell of the ship's Equip page holding this very copy (0 when none).</summary>
    private int ShipEquipSlotOf(ItemStack stack) => OwnSlots(ViewId.ShipEquip)!.FirstOrDefault(pair => ReferenceEquals(pair.Value, stack)).Key;

    /// <summary>The fitting swapped out goes onto the ship's Equip page with its wear (SHIP-09), else into the bag
    /// (unrepairable copies never join a stack).</summary>
    private void ReturnFittingToBag(ItemStack stack, bool figurehead)
    {
        if (PlaceStack(ViewId.ShipEquip, stack, "(ship fitting onto the Equip page)"))
        {
            RefreshDurability(ViewId.ShipEquip, ShipEquipSlotOf(stack));
            RefreshLoad();
            return;
        }
        foreach ((int view, Dictionary<int, ItemStack> bag) in new[] { (ViewId.BagItems, Items), (ViewId.BagEquip, Bags[ViewId.BagEquip]) })
        {
            int slot = FreeSlot(bag, ViewId.BagSlots);
            if (slot == 0) continue;
            bag[slot] = stack;
            Send(ViewPackets.AddItem(view, slot, ItemProperties(stack, slot)), "(ship fitting back in the bag)");
            RefreshDurability(view, slot);
            return;
        }
        // nowhere to put it: it stays on the ship rather than vanish
        if (figurehead) Character.ShipFigurehead ??= stack;
        else Character.ShipArmour ??= stack;
        ShowShipFitting(figurehead ? FigureheadSlot : ArmourSlot);
    }

    /// <summary>Ship maxima changed: hull, sail, crew and ports are clamped, the Ship Property window and the ship's
    /// figurehead / armour models are refreshed.</summary>
    private void ShipFittingChanged()
    {
        EnsureShipState();
        Character.CannonsLeft = Math.Min(Character.CannonsLeft, FleetCannonsPerSide);
        Character.CannonsRight = Math.Min(Character.CannonsRight, FleetCannonsPerSide);
        if (Character.ShipHull > ShipHullMax) Character.ShipHull = ShipHullMax;
        if (Character.ShipSail > FleetSailMax) Character.ShipSail = FleetSailMax;
        SendFleetShip();
        RefreshLoad();
        var looks = SeaPackets.Known(new PropertyBag
        {
            ["S/ArmStatuary"] = FittedFigurehead is { } f ? ShipFittingTables.FigureheadModel(f) : 0,
            ["S/ArmArmor"] = FittedArmour is { } a ? ShipFittingTables.ArmourModel(a) : 0,
        });
        if (looks.Count == 0) return;
        Send(ScenePackets.ObjectProperties(ProtocolConstants.SelfObjectId, looks), "(ship fittings look)");
        ToOthers(ScenePackets.ObjectProperties(ObjectId, looks), $"({Name} ship fittings look)");
    }

    /// <summary>The figurehead and armour models on the ship object (ShipFactory: S/ArmStatuary, S/ArmArmor).</summary>
    private void ApplyShipFittingLooks(PropertyBag ship)
    {
        if (FittedFigurehead is { } f && PropertyTable.Has("S/ArmStatuary")) ship["S/ArmStatuary"] = ShipFittingTables.FigureheadModel(f);
        if (FittedArmour is { } a && PropertyTable.Has("S/ArmArmor")) ship["S/ArmArmor"] = ShipFittingTables.ArmourModel(a);
    }

    private void ShowShipFitting(int slot)
    {
        ItemStack? stack = slot == FigureheadSlot ? Character.ShipFigurehead : Character.ShipArmour;
        if (stack is null) return;
        var item = new PropertyBag
        {
            ["Name"] = stack.Name,
            ["Index"] = slot,
            ["Amount"] = 1,
            ["Photo"] = stack.Photo != 0 ? stack.Photo : Context.Data.PhotoOf(stack.Name),
            ["Kind"] = 0,
            ["ItemType"] = SeaPackets.ItemTypeShipEquipment,
        };
        ItemCatalog.Extend(item, stack.Name);
        int max = MaxDurability(stack);
        if (max > 0)
        {
            int now = Durability(stack);
            item["DFG"] = now;
            item["DFGMax"] = max;
            item["DFGAlert"] = 100 * now <= max * Yard.Rules.WearAlertPercent ? 1 : 0;
        }
        Send(ViewPackets.AddItem(SeaPackets.ShipEquipmentView, slot, SeaPackets.Known(item)), "(ship fitting)");
    }

    private void SendShipFittings()
    {
        ShowShipFitting(ArmourSlot);
        ShowShipFitting(FigureheadSlot);
        ShowShipMine();
    }

    /// <summary>Durability points the fitted armour has lost (repaired with the hull at the shipyard).</summary>
    private int ShipArmourWear => Character.ShipArmour is { } armour ? Math.Max(0, MaxDurability(armour) - Durability(armour)) : 0;

    private void RepairShipArmour()
    {
        if (Character.ShipArmour is not { } armour) return;
        armour.Wear = 0;
        ShowShipFitting(ArmourSlot);
    }

    /// <summary>Ship Armour (the plain family) the shipyard sells: level 1 everywhere and the yard's two top levels (BBO live:
    /// Athens Shipyard Boss Lv 1-2, Hamburg Lv 7-8; WikiHouse 2007: Lv 3-4 at Algiers) [BBO pattern; server]. The other
    /// armour families and all figureheads are made with Ship Building from their drawings (0.70 makingitem.ini, task.ini
    /// 8240401: "Have you got the Fire Swordfish Figurehead drawing from the Skill Tutor?").</summary>
    private IEnumerable<string> ShipArmourSoldHere()
    {
        int maxTier = Math.Max(1, Gameplay.ShipyardOf(Scene)?.MaxTier ?? 10);
        return ShipFittingTables.Armours.Where(a => a.Family == 0 && (a.Level == 1 || (a.Level <= maxTier && a.Level >= maxTier - 1)))
            .Select(ShipFittingTables.ArmourKey).Where(key => Context.Data.Items.Goods.ContainsKey(key)).Distinct();
    }

    /// <summary>
    /// The shipyard sells a figurehead or armour and fits it at once, as it does rams and hooks; the one it replaces goes onto
    /// the ship's Equip page. When it cannot be fitted (the ship's level is too low, or the figurehead's ports, berths and
    /// hold are in use) it waits on the Equip page. Never the character's bag (Soldier96 2026-12-18 SHIP-09: "The Ship
    /// Armour is in your bag").
    /// </summary>
    private void BuyShipFitting(string name)
    {
        var stack = new ItemStack { Name = name, Photo = Context.Data.PhotoOf(name), Amount = 1 };
        int page = ShipPageFor(name);
        if (FreeSlot(OwnSlots(page)!, Capacity(page)) == 0)
        {
            SystemMessage("The ship's Equip page is full.", SystemMessageKind.Prompt);
            return;
        }
        if (HoldRefusal(name, 1, always: true) is { } full)
        {
            SystemMessage(full, SystemMessageKind.Prompt);
            return;
        }
        if (!PayShipyard(Context.Data.PriceOf(name))) return;
        if (!StowOnShip(stack, "(ship fitting bought)")) return;
        Log.Info(Tag, $"{Name} buys {name}");
        int slot = ShipEquipSlotOf(stack);
        if (slot != 0) FitShipFitting(page, slot, stack);
        // fitted: the copy left the page (the one it replaced may have taken its cell)
        bool fitted = !(OwnSlots(page)!.TryGetValue(slot, out ItemStack? still) && ReferenceEquals(still, stack));
        if (!fitted) SystemMessage($"The {Context.Data.NameOf(name)} is on your ship's Equip page: right-click it there to fit it.");
        RefreshLoad();
        Save();
    }
}
