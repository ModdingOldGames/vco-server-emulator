using VoyageCentury.Core.Data;
using VoyageCentury.Core.Logging;
using VoyageCentury.Core.Persistence;
using VoyageCentury.Core.Protocol;
using VoyageCentury.Core.Protocol.Packets;

namespace VoyageCentury.Core.Sessions;

public sealed partial class ClientSession
{
    private const int ShipEquipmentViewId = 10;

    /// <summary>
    /// Views whose articles keep and show durability and can be repaired: the equipment tab, the worn gear, and the item and
    /// article tabs, where loot, mail, trades and quest rewards put gear (0.70 shows DFG on any article that has it).
    /// </summary>
    private static readonly int[] DurabilityViews = [ViewId.BagEquip, ViewId.Equipped, ViewId.BagItems, ViewId.BagArticle];

    public int StallRepairPrice { get; private set; } = -1;

    public void SetStallRepair(int price) => StallRepairPrice = price > 0 ? price : -1;

    public int DurabilityMax(string itemName) => ItemCatalog.Number(itemName, "DFGMax");

    /// <summary>DFGMax of this copy: the catalogue's less what NPC repairs took off for good (at least 1).</summary>
    public static int MaxDurability(ItemStack item)
    {
        int max = ItemCatalog.Number(item.Name, "DFGMax");
        return max <= 0 ? 0 : Math.Clamp(max - item.MaxLoss, 1, max);
    }

    /// <summary>DFG of this copy: its DFGMax less the wear it took (0 for articles without durability).</summary>
    public static int Durability(ItemStack item)
    {
        int max = MaxDurability(item);
        return max <= 0 ? 0 : Math.Clamp(max - item.Wear, 0, max);
    }

    /// <summary>Articles whose durability never drops: charms and beliefs (Fandom Charm / Belief [medium]), figureheads, articles
    /// flagged NoWear (treasure jewellery: IGG forum Jewelry Guide, equipment_rules_part2.csv [low]), and guns unless
    /// FleetRules.GunsWear (0.70 is pre-Atlantis: guns did not wear) [medium].</summary>
    private bool NeverWears(string name)
    {
        string type = ItemCatalog.Text(name, "GoodsType");
        if (type is "Charm" or "Belief" or "Figurehead" || ItemCatalog.Number(name, "NoWear") != 0) return true;
        return !Yard.Rules.GunsWear && (ItemCatalog.Number(name, "Kind") == 8 || type == "Gun");
    }

    /// <summary>A gathering tool stops working at 1 DFG, not 0 (vc.woniu cjwt "at durability 1 the tool can no longer be used" [medium]).</summary>
    private static int WearFloor(string name) => GatheringTool(name) || CraftTool(name) ? 1 : 0;

    private Dictionary<int, ItemStack>? DurabilitySlots(int view)
        => view == ViewId.Equipped ? Bags.GetValueOrDefault(ViewId.Equipped) : DurabilityViews.Contains(view) ? OwnSlots(view) : null;

    /// <summary>Entering the world: the worn state (DFG and the 20 % alert) of every worn copy in the bag tabs and on the body.</summary>
    public void SendDurability()
    {
        foreach (int view in DurabilityViews)
        {
            if (DurabilitySlots(view) is not { } slots) continue;
            foreach ((int slot, ItemStack item) in slots.ToList())
            {
                if (item.Wear > 0 || item.MaxLoss > 0) RefreshDurability(view, slot);
            }
        }
    }

    public void RefreshDurability(int view, int slot)
    {
        if (DurabilitySlots(view) is not { } slots || !slots.TryGetValue(slot, out ItemStack? item)) return;
        int max = MaxDurability(item);
        if (max <= 0) return;
        int now = Durability(item);
        PropertyBag update = SeaPackets.Known(new PropertyBag
        {
            ["DFG"] = now,
            ["DFGMax"] = max,
            ["DFGAlert"] = 100 * now <= max * Yard.Rules.WearAlertPercent ? 1 : 0,
        });
        if (update.Count > 0) Send(ViewPackets.UpdateItem(view, slot, update), "(durability)");
    }

    /// <summary>
    /// A blow of ours landed: the weapon in hand (or the gathering tool held as one) may lose a point of DFG. Only the hand
    /// that strikes wears; clothes and hats wear when we are struck (<see cref="WearArmour"/>) [estimate: 0.70 wears the
    /// weapon by attacking and the armour by being hit; the chance per blow is FleetRules.WearChance].
    /// </summary>
    public void WearWeapon()
    {
        if (!WearRoll() || !Bags.TryGetValue(ViewId.Equipped, out Dictionary<int, ItemStack>? worn)) return;
        foreach ((int slot, ItemStack item) in worn.Where(pair => GearClass(pair.Value.Name) == 1).ToList())
            WearDown(slot, item, 1);
    }

    /// <summary>A blow landed on us (monster or player): the clothes and the hat worn may each lose a point of DFG [estimate].</summary>
    public void WearArmour()
    {
        if (!WearRoll() || !Bags.TryGetValue(ViewId.Equipped, out Dictionary<int, ItemStack>? worn)) return;
        foreach ((int slot, ItemStack item) in worn.Where(pair => GearClass(pair.Value.Name) is 2 or 3).ToList())
            WearDown(slot, item, 1);
    }

    private bool WearRoll()
    {
        double chance = Yard.Rules.WearChance;
        return chance > 0 && Random.Shared.NextDouble() < chance;
    }

    /// <summary>
    /// Takes <paramref name="points"/> of DFG from one worn copy (the sewing and foundry care stunts, US_SEWING2 / US_FOUNDRY2,
    /// spare clothes and weapons 5 % a level; Fishing Net Maintenance, US_HALIEUTICS3, spares a fishing net 5 % a level:
    /// Suspend.ini "The waste will decrease by 5% for each upgrade of the skill" [client text], IGG GM post 2007-12 "-5%
    /// durability loss per level" [high]), refreshes its DFG and warns at the alert line and at 0. False when it had none left.
    /// </summary>
    private bool WearDown(int slot, ItemStack item, int points, int view = ViewId.Equipped)
    {
        int max = MaxDurability(item);
        int before = Durability(item);
        int floor = Math.Min(WearFloor(item.Name), max);
        if (NeverWears(item.Name)) return true;
        if (max <= 0 || before <= floor || points <= 0) return false;
        int kind = ItemCatalog.Number(item.Name, "Kind");
        int care = kind == 3 ? UniqueSkillLevel("US_SEWING2") : kind is >= 5 and <= 8 ? UniqueSkillLevel("US_FOUNDRY2")
            : FishingNet(item.Name) ? UniqueSkillLevel("US_HALIEUTICS3") : 0;
        if (care > 0 && Random.Shared.Next(100) < 5 * care) return true;
        item.Wear = Math.Min(max - floor, item.Wear + points);
        int after = Durability(item);
        RefreshDurability(view, slot);
        int alert = max * Yard.Rules.WearAlertPercent / 100;
        bool tool = GatheringTool(item.Name) || CraftTool(item.Name);
        if (after <= floor)
            SystemMessage(tool ? $"Your {ItemLabel(item.Name)} is worn out. Tools cannot be repaired: buy a new one."
                : "A piece of your equipment is worn out. Have it repaired.", SystemMessageKind.Prompt);
        else if (before > alert && after <= alert)
            SystemMessage(tool ? $"Your {ItemLabel(item.Name)} is badly worn." : "A piece of your equipment is badly worn. Have it repaired soon.", SystemMessageKind.Prompt);
        return true;
    }

    /// <summary>
    /// Old saves kept wear per item name (every copy shared it, and the gathering tool use counter lived there too). Each
    /// copy that exists now takes that wear over, so nothing is mended by the move; then the per-name table is dropped.
    /// </summary>
    private void MigrateLegacyWear()
    {
        if (Character.Wear is not { Count: > 0 } legacy)
        {
            Character.Wear = null;
            return;
        }
        IEnumerable<ItemStack> stacks = DurabilityViews.Select(DurabilitySlots).Where(slots => slots != null).SelectMany(slots => slots!.Values)
            .Concat(Character.Warehouse.Values);
        foreach (ItemStack stack in stacks)
        {
            int max = DurabilityMax(stack.Name);
            if (max > 0 && stack.Wear == 0 && legacy.TryGetValue(stack.Name, out int lost)) stack.Wear = Math.Clamp(lost, 0, max);
        }
        Log.Info(Tag, $"{Name}: wear of {legacy.Count} article(s) moved onto the copies carried");
        // The fitted ram and hook are not bag copies: their wear moves onto the ship (ShipRamWear / ShipHookWear).
        if (!string.IsNullOrEmpty(Character.ShipRam) && legacy.TryGetValue(Character.ShipRam, out int ramLost) && Character.ShipRamWear == 0) Character.ShipRamWear = Math.Max(0, ramLost);
        if (!string.IsNullOrEmpty(Character.ShipHook) && legacy.TryGetValue(Character.ShipHook, out int hookLost) && Character.ShipHookWear == 0) Character.ShipHookWear = Math.Max(0, hookLost);
        Character.Wear = null;
    }

    public void RepairItem(int toolView, int view, int index)
    {
        if (view is ViewId.Ship or ShipEquipmentViewId)
        {
            AskShipRepair();
            return;
        }
        if (toolView == ViewId.Booth || BrowsingStall)
        {
            RepairAtStall(view, index);
            return;
        }
        RepairAtNpc(view, index);
    }

    public void RepairAtNpc(int view, int index)
    {
        if (!ShopOpen && !ShipyardOpen)
        {
            SystemMessage("Find a merchant or a stall that repairs equipment.");
            return;
        }
        if (WornItem(view, index) is not { } item) return;
        int lost = MaxDurability(item) - Durability(item);
        int cost = Math.Max(1, lost * Yard.Rules.RepairPricePerPoint);
        if (Money < cost)
        {
            SystemMessage($"Not enough money: the repair costs {cost} gold.");
            return;
        }
        SetMoney(Money - cost);
        item.Wear = 0;
        int loss = Yard.Rules.RepairMaxLossPercent > 0 ? Math.Max(1, lost * Yard.Rules.RepairMaxLossPercent / 100) : 0;
        int catalogueMax = DurabilityMax(item.Name);
        if (loss > 0) item.MaxLoss = Math.Min(Math.Max(0, catalogueMax - 1), item.MaxLoss + loss);
        RefreshDurability(view, index);
        SystemMessage(loss > 0 ? $"Your equipment was repaired for {cost} gold. Its maximum durability is now {MaxDurability(item)}." : $"Your equipment was repaired for {cost} gold.");
        Save();
        Log.Info(Tag, $"{Name} has {item.Name} repaired for {cost}");
    }

    public void RepairAtStall(int view, int index)
    {
        ClientSession? owner = BoothOwner();
        if (owner == null) return;
        int price = owner.StallRepairPrice;
        if (price < 0)
        {
            SystemMessage("This stall does not offer repairs.");
            return;
        }
        if (WornItem(view, index) is not { } item) return;
        if (Money < price)
        {
            SystemMessage($"Not enough money: the repair costs {price} gold.");
            return;
        }
        if ((long)owner.Money + price > int.MaxValue)
        {
            SystemMessage($"{owner.Name} cannot carry more money.");
            return;
        }
        SetMoney(Money - price);
        owner.SetMoney(owner.Money + price);
        // IGG rule (research v4 rules #25, IGG forum Repairing guide tid 5869 [medium]): a craftsman who can make the article repairs it fully, the lost
        // maximum too; one who cannot (no recipe, or the skill below the recipe's level) repairs it as an NPC does, at the
        // cost of maximum durability (FleetRules.RepairMaxLossPercent).
        int lost = MaxDurability(item) - Durability(item);
        bool canMake = Recipes.ByName.TryGetValue(item.Name, out RecipeDefinition? recipe)
            && (recipe.Category.Length == 0 || owner.SkillLevel(recipe.Category) >= recipe.SkillLevel);
        int loss = !canMake && Yard.Rules.RepairMaxLossPercent > 0 ? Math.Max(1, lost * Yard.Rules.RepairMaxLossPercent / 100) : 0;
        item.Wear = 0;
        if (canMake) item.MaxLoss = 0;
        else if (loss > 0) item.MaxLoss = Math.Min(Math.Max(0, DurabilityMax(item.Name) - 1), item.MaxLoss + loss);
        RefreshDurability(view, index);
        SystemMessage(loss > 0 ? $"{owner.Name} repaired your equipment for {price} gold. Not being able to make it, they lowered its maximum durability to {MaxDurability(item)}."
            : $"{owner.Name} repaired your equipment for {price} gold.");
        owner.SystemMessage($"You repaired equipment for {Name} and earned {price} gold.");
        Save();
        owner.Save();
        Log.Info(Tag, $"{Name} has {item.Name} repaired at the stall of {owner.Name} for {price}");
    }

    private ItemStack? WornItem(int view, int index)
    {
        if (DurabilitySlots(view) is not { } slots || !slots.TryGetValue(index, out ItemStack? item) || DurabilityMax(item.Name) <= 0)
        {
            SystemMessage("That item cannot be repaired.");
            return null;
        }
        if (ItemCatalog.Number(item.Name, "Unrepairable") != 0)
        {
            SystemMessage("This article is unrepairable.");
            return null;
        }
        if (item.Wear <= 0 || Durability(item) >= MaxDurability(item))
        {
            SystemMessage("That item does not need repairing.");
            return null;
        }
        return item;
    }
}
