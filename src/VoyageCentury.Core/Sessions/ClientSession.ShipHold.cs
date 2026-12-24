using VoyageCentury.Core.Data;
using VoyageCentury.Core.Logging;
using VoyageCentury.Core.Persistence;
using VoyageCentury.Core.Protocol;
using VoyageCentury.Core.Protocol.Packets;

namespace VoyageCentury.Core.Sessions;

/// <summary>
/// The ship's own containers (Ship Property, 0.70 dlgShipGoods tabs Equip / Article / Goods / Ammunition / Ship): gear stowed
/// aboard lives on the Equip page (view 6), other articles and the provisions on the Article page (view 7), trade goods in the
/// cabin (view 8). Articles move between the bag and the ship aboard or beside the port's Docker (<see cref="NearOwnShip"/>),
/// whole stacks at a time, within the ship's load (S/LoadMax) one way and the character's load (LoadMax) the other.
/// [Soldier96 rc6 SHIP-02/03: the Equip tab showed the character's own bag; the 0.70 rules for moving are not known: server]
/// </summary>
public sealed partial class ClientSession
{
    /// <summary>The views whose weight is the ship's load, not the character's.</summary>
    public static bool IsShipHold(int view) => view is ViewId.ShipEquip or ViewId.ShipArticle or ViewId.Cargo;

    private static bool IsShipPage(int view) => view is ViewId.ShipEquip or ViewId.ShipArticle;

    private static bool IsBagPage(int view) => view is ViewId.BagEquip or ViewId.BagArticle or ViewId.BagItems;

    /// <summary>The ship page an article from the bag is stowed on: gear on Equip, everything else on Article.</summary>
    public static int ShipPageFor(string name)
        => Unstackable(name) || IsShipEquipment(name) || SeaWeapons.Mine(name) != null ? ViewId.ShipEquip : ViewId.ShipArticle;

    /// <summary>
    /// Ship equipment bought at the shipyard or taken off the ship goes onto the ship's own pages (gear, nets and mines on the
    /// Equip page), never into the character's bag (Soldier96 2026-12-18 SHIP-09: the Ship Armour went to the bag). False when
    /// the ship cannot carry it or the page is full (said).
    /// </summary>
    private bool _holdUncapped;

    /// <summary>
    /// A task article or reward the quest itself hands over: not refused for the hold's Loading Capacity (the capacity check
    /// is for what the player buys or picks up, SHIP-10), so no quest stalls on a small ship [server: keeps quests completable].
    /// </summary>
    private bool ReceiveUncapped(string name, int photo, int amount, string note)
    {
        _holdUncapped = true;
        try { return ReceiveIntoBag(name, photo, amount, note); }
        finally { _holdUncapped = false; }
    }

    private bool StowOnShip(ItemStack stack, string note)
    {
        if (HoldRefusal(stack.Name, stack.Amount, always: true) is { } full)
        {
            SystemMessage(full, SystemMessageKind.Prompt);
            return false;
        }
        int page = ShipPageFor(stack.Name);
        if (!PlaceStack(page, stack, note))
        {
            SystemMessage($"The ship's {(page == ViewId.ShipEquip ? "Equip" : "Article")} page is full.", SystemMessageKind.Prompt);
            return false;
        }
        RefreshLoad();
        return true;
    }

    /// <summary>
    /// Why <paramref name="amount"/> of the article cannot come aboard, or null: provisions and goods (and with
    /// <paramref name="always"/> anything stowed on the ship's pages) count toward the ship's load, which never goes past
    /// Loading Capacity (Soldier96 2026-12-18 SHIP-10: cargo stood at 357/300).
    /// </summary>
    public string? HoldRefusal(string name, int amount, bool always = false)
    {
        if (!always && (_holdUncapped || !InHold(new ItemStack { Name = name }))) return null;
        float weight = ItemCatalog.Weight(name) * Math.Max(0, amount);
        if (weight <= 0 || ShipLoad + weight <= ShipLoadMax) return null;
        string reason = TradeGoods(name)
            ? $"Your ship cannot carry {amount} x {ItemLabel(name)}: its load is {ShipLoad}/{ShipLoadMax}, {ShipLoad + weight - ShipLoadMax:0} too much. Trade goods count as ship's load, also those in your bag."
            : $"Your ship cannot carry {amount} x {ItemLabel(name)}: load {ShipLoad}/{ShipLoadMax}.";
        return PartTaskHolding() is { } task ? $"{reason} {PartHint(task)}" : reason;
    }

    private string PartHint(QuestDefinition task) => $"You can hand in what you carry for the task {QuestTitle(task)} to its quest giver, also in parts.";

    /// <summary>An open task that takes its goods in parts and still lacks some that lie aboard: handing them in frees the hold.</summary>
    private QuestDefinition? PartTaskHolding()
    {
        foreach (QuestProgress progress in Character.Quests)
        {
            if (QuestBook.Find(progress.Id) is not { } quest) continue;
            if (CarryingQuest(quest) && progress.Delivered < quest.Count && Owned(quest.Item) > 0) return quest;
            if (OversizeQuest(quest) && quest.Requires.Any(item => InHold(new ItemStack { Name = item.Name })
                    && Handed(progress, item.Name) < Math.Max(1, item.Amount) && Owned(item.Name) > 0)) return quest;
        }
        return null;
    }

    /// <summary>
    /// How far past Loading Capacity task goods the player finds may take the ship: one starter hold, enough for all ten Wool of
    /// 745 on a full ship. Larger tasks go in parts, so an accepted and dropped task never gives a free hold of cargo [server].
    /// </summary>
    public const int TaskGoodsOverload = 300;

    /// <summary>
    /// How many pieces of these trade goods the open tasks still lack (carried and handed in ones count). Merchant orders are
    /// cargo by design (up to 500 pieces of weight 50) and keep the hold's limit.
    /// </summary>
    public int TaskGoodsMissing(string goods)
    {
        if (!TradeGoods(goods)) return 0;
        int wanted = 0;
        foreach (QuestProgress progress in Character.Quests)
        {
            if (QuestBook.Find(progress.Id) is not { } quest || quest.Category == "Merchant") continue;
            foreach (QuestItem item in quest.Requires)
                if (item.Name == goods) wanted += Math.Max(1, item.Amount) - Handed(progress, goods);
            if (quest.Requires.Count == 0 && quest.Kind == QuestKind.Bring && quest.Item == goods) wanted += quest.Count - progress.Delivered;
        }
        return wanted <= 0 ? 0 : Math.Max(0, wanted - Owned(goods));
    }

    /// <summary>
    /// Takes in what the player finds himself (spoils, a harvest, a gathered piece). Trade goods an open task still lacks are not
    /// refused for the hold's Loading Capacity: some articles are both a bale of cargo and a single find, and 745 "Warm Cloth"
    /// asks for 10 Wool of weight 30 where a starter ship (300) with its provisions has room for 9 [server: keeps the tasks
    /// completable; the weight in trade stays]. Bought, traded and mailed goods keep the limit.
    /// </summary>
    private bool ReceiveFound(string name, int amount, string note)
        => TaskFind(name, amount) ? ReceiveUncapped(name, Context.Data.PhotoOf(name), amount, note)
            : ReceiveIntoBag(name, Context.Data.PhotoOf(name), amount, note);

    private bool TaskFind(string name, int amount)
        => amount <= TaskGoodsMissing(name) && ShipLoad + ItemCatalog.Weight(name) * amount <= ShipLoadMax + TaskGoodsOverload;

    /// <summary>Whether one piece found now would be taken in (<see cref="ReceiveFound"/>).</summary>
    private bool HasRoomForFind(string name)
    {
        bool before = _holdUncapped;
        _holdUncapped |= TaskFind(name, 1);
        try { return HasRoomFor(name); }
        finally { _holdUncapped = before; }
    }

    /// <summary>MoveShipItem: a stack from the bag onto the ship (toView 6 or 7) or from the ship into the bag (toView 0..3).
    /// Always handled (refusals are said); false only for views that are neither.</summary>
    public bool MoveShipItem(int fromView, int index, int toView)
    {
        bool stow = IsBagPage(fromView) && IsShipPage(toView);
        bool unload = IsShipPage(fromView) && (toView == 0 || IsBagPage(toView));
        if (!stow && !unload) return false;
        if (OwnSlots(fromView) is not { } source || !source.TryGetValue(index, out ItemStack? stack)) return true;
        string label = ItemLabel(stack.Name);
        if (!NearOwnShip())
        {
            SystemMessage("Your ship is out of reach: go to the Docker of the port.", SystemMessageKind.Prompt);
            return true;
        }
        float weight = ItemCatalog.Weight(stack.Name) * stack.Amount;
        if (stow)
        {
            if (stack.Pet != null)
            {
                SystemMessage("A pet whistle stays with you.", SystemMessageKind.Prompt);
                return true;
            }
            if (TradeGoods(stack.Name))
            {
                SystemMessage("Trade goods are loaded into the ship's cabin when you buy them.", SystemMessageKind.Prompt);
                return true;
            }
            // provisions carried in the bag (old saves) are ship's load already (InHold)
            if (stack.Name != ProvisionItem && ShipLoad + weight > ShipLoadMax)
            {
                SystemMessage($"Your ship cannot carry {stack.Amount} x {label}: load {ShipLoad}/{ShipLoadMax}.", SystemMessageKind.Prompt);
                return true;
            }
            int page = stack.Name == ProvisionItem ? ViewId.ShipArticle : ShipPageFor(stack.Name);
            if (!PlaceStack(page, stack, "(stowed aboard)"))
            {
                SystemMessage($"The ship's {(page == ViewId.ShipEquip ? "Equip" : "Article")} page is full.", SystemMessageKind.Prompt);
                return true;
            }
            source.Remove(index);
            Send(ViewPackets.RemoveItem(fromView, index), "(out of the bag)");
            SystemMessage($"You stow {stack.Amount} x {label} aboard.");
        }
        else
        {
            if (stack.Name == ProvisionItem)
            {
                SystemMessage("Provisions stay aboard: they feed your crew at sea.", SystemMessageKind.Prompt);
                return true;
            }
            float carried = Convert.ToSingle(Properties.GetValueOrDefault("Load", 0f));
            float most = Convert.ToSingle(Properties.GetValueOrDefault("LoadMax", 0f));
            if (most > 0 && carried + weight > most)
            {
                SystemMessage($"You cannot carry {stack.Amount} x {label}: your load would be {carried + weight:0}/{most:0}.", SystemMessageKind.Prompt);
                return true;
            }
            int page = Unstackable(stack.Name) ? (FreeSlotIn(ViewId.BagEquip) != 0 ? ViewId.BagEquip : ViewId.BagItems) : StackView(stack.Name);
            if (!PlaceStack(page, stack, "(taken from the ship)"))
            {
                SystemMessage("Your bag is full.", SystemMessageKind.Prompt);
                return true;
            }
            source.Remove(index);
            Send(ViewPackets.RemoveItem(fromView, index), "(off the ship)");
            SystemMessage($"You take {stack.Amount} x {label} from the ship.");
        }
        RefreshLoad();
        if (stack.Name == ProvisionItem) RefreshSupplies();
        Save();
        return true;
    }

    /// <summary>Puts the stack itself (its quality, wear and pet kept) on a page: onto a plain stack of the same article when it
    /// stacks, else into the first free slot. False when the page has no room.</summary>
    private bool PlaceStack(int view, ItemStack stack, string note)
    {
        Dictionary<int, ItemStack> slots = OwnSlots(view)!;
        if (!Unstackable(stack.Name) && stack.Pet == null && !Economy.ItemQuality.Distinct(stack))
        {
            foreach ((int used, ItemStack other) in slots)
            {
                if (other.Name != stack.Name || other.Pet != null || Economy.ItemQuality.Distinct(other) || other.Amount > int.MaxValue - stack.Amount) continue;
                other.Amount += stack.Amount;
                Send(ViewPackets.UpdateItem(view, used, new PropertyBag { ["Amount"] = other.Amount }), note);
                return true;
            }
        }
        int slot = FreeSlot(slots, Capacity(view));
        if (slot == 0) return false;
        slots[slot] = stack;
        Send(ViewPackets.AddItem(view, slot, ItemProperties(stack, slot)), note);
        return true;
    }

    /// <summary>The magazine's rounds of the ammunition in cell <paramref name="index"/> (the cell is the kind's place in the sea data).</summary>
    private AmmunitionDefinition? MagazineKind(int index)
    {
        EnsureShipState();
        List<AmmunitionDefinition> kinds = Sea.Data.Ammunition;
        if (index < 1 || index > kinds.Count) return null;
        AmmunitionDefinition kind = kinds[index - 1];
        return Character.Ammunition!.GetValueOrDefault(kind.Name) > 0 ? kind : null;
    }

    /// <summary>
    /// Sells rounds from the magazine back to a shipyard at the sell-back share of their price (Soldier96 2026-12-18 SHIP-10:
    /// "u cant sell ammo"). The 0.70 sell-back rule for ammunition is not known: the shops' own share is used [server].
    /// </summary>
    private bool SellAmmunition(int index, int quantity, bool yard)
    {
        if (MagazineKind(index) is not { } kind) return true;
        if (!yard)
        {
            SystemMessage("Ammunition is sold back at a shipyard.", SystemMessageKind.Prompt);
            return true;
        }
        if (quantity < 1)
        {
            SystemMessage("You must have at least 1 item to sell.", SystemMessageKind.Prompt);
            return true;
        }
        quantity = Math.Min(quantity, Character.Ammunition!.GetValueOrDefault(kind.Name));
        int unit = Math.Max(1, kind.Price * Rule.Economy.SellBackPercent / 100);
        long price = (long)unit * quantity;
        AddAmmunition(kind.Name, -quantity);
        CreditSale(price, quantity);
        Save();
        Log.Info(Tag, $"{Name} sells {quantity} x {kind.Name} for {price}");
        return true;
    }

    /// <summary>Throws the rounds of one magazine cell overboard (dragged out of the Ammunition page, confirmed by the client).</summary>
    private bool ThrowAwayAmmunition(int index)
    {
        if (MagazineKind(index) is not { } kind) return false;
        int rounds = Character.Ammunition!.GetValueOrDefault(kind.Name);
        AddAmmunition(kind.Name, -rounds);
        Save();
        Log.Info(Tag, $"{Name} throws away {rounds} x {kind.Name}");
        return true;
    }
}
