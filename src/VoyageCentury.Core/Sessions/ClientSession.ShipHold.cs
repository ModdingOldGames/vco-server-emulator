using VoyageCentury.Core.Data;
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
    public static int ShipPageFor(string name) => Unstackable(name) ? ViewId.ShipEquip : ViewId.ShipArticle;

    private static int Capacity(int view) => view == ViewId.ShipEquip ? ViewId.ShipEquipSlots : ViewId.BagSlots;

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
            int page = Unstackable(stack.Name) ? (FreeSlot(Bags[ViewId.BagEquip], ViewId.BagSlots) != 0 ? ViewId.BagEquip : ViewId.BagItems) : StackView(stack.Name);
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
}
