using VoyageCentury.Core.Data;
using VoyageCentury.Core.Logging;
using VoyageCentury.Core.Persistence;
using VoyageCentury.Core.Protocol;
using VoyageCentury.Core.Protocol.Packets;

namespace VoyageCentury.Core.Sessions;

/// <summary>
/// Moving articles within one page of the bag or of the ship (players' wish, rc12; [server]: the 0.70 client has no request
/// for it). The slot numbers are what a save has always held, so the order survives a logout as it is.
/// </summary>
public sealed partial class ClientSession
{
    private const string SlotOffered = "That article is offered in your trade, stall or auction: take it out there first.";

    /// <summary>
    /// MoveBagItem: the article in <paramref name="from"/> goes to the slot <paramref name="to"/> of the same page. Empty slot:
    /// it moves; same plain article: the two become one stack; any other article: the two change places. <paramref name="name"/>
    /// is the article the client saw there: a request that comes too late (sold, used, moved before) changes nothing.
    /// The stacks themselves change places, so wear, bonus and a whistle's pet stay with their article; shortcuts go by the
    /// article's name. True when something moved.
    /// </summary>
    public bool MoveBagItem(int view, int from, int to, string name)
    {
        if (!InWorld || from == to || !IsBagPage(view) && !IsShipPage(view)) return false;
        int capacity = Capacity(view);
        if (from < 1 || to < 1 || from > capacity || to > capacity) return false;
        Dictionary<int, ItemStack> slots = OwnSlots(view)!;
        if (!slots.TryGetValue(from, out ItemStack? moved) || moved.Name != name)
        {
            // the client shows another article there than the bag holds: show it the truth, or its picture stays stuck
            Send(ViewPackets.RemoveItem(view, from), "(slot shown again)");
            if (moved != null) ShowMoved(view, from, moved);
            return false;
        }
        // The "hand" of the 0.70 protocol: a click on a bag article outside every window mode fills it, and our client shows
        // nothing of it. It let the article rest in its slot for the whole session (UI-06, 2026-12-24): the move empties it.
        if (Hand != null && _handView == view && (_handSlot == from || _handSlot == to)) SetHand(null);
        if (SlotPromised(view, from) || SlotPromised(view, to))
        {
            SystemMessage(SlotOffered, SystemMessageKind.Prompt);
            return false;
        }

        const string note = "(moved in the bag)";
        bool piled = false;
        if (slots.TryGetValue(to, out ItemStack? other) && Piles(moved, other))
        {
            int put = Math.Min(moved.Amount, int.MaxValue - other.Amount);
            if (put <= 0) return false;
            other.Amount += put;
            Send(ViewPackets.UpdateItem(view, to, new PropertyBag { ["Amount"] = other.Amount }), note);
            TakeFrom(view, from, put, note);
            piled = true;
        }
        else
        {
            slots.Remove(from);
            slots[to] = moved;
            if (other != null) slots[from] = other;
            Send(ViewPackets.RemoveItem(view, from), note);
            if (other != null) Send(ViewPackets.RemoveItem(view, to), note);
            ShowMoved(view, to, moved);
            if (other != null) ShowMoved(view, from, other);
        }
        StallFollows(view, from, to, piled);
        Save();
        return true;
    }

    private void ShowMoved(int view, int slot, ItemStack item)
    {
        Send(ViewPackets.AddItem(view, slot, ItemProperties(item, slot)), "(moved in the bag)");
        RefreshDurability(view, slot);
        if (IsBagPage(view)) PriceOwnItem(view, slot);
    }

    /// <summary>Two stacks become one: the same plain article (no gear, no whistle with a pet, no wear or crafted bonus).</summary>
    private static bool Piles(ItemStack a, ItemStack b)
        => a.Name == b.Name && !Unstackable(a.Name) && a.Cost == b.Cost && a.Found == b.Found && a.SellsFor == b.SellsFor && !Economy.ItemQuality.Distinct(a) && !Economy.ItemQuality.Distinct(b);

    /// <summary>
    /// The list of a stall that is not open yet names bag slots: it goes with the article. The list outlives its window, so
    /// a stall that was set up and never opened held its articles in their slots until logout (UI-06, 2026-12-24).
    /// </summary>
    private void StallFollows(int view, int from, int to, bool piled)
    {
        if (StallOpen) return;
        List<KeyValuePair<int, StallEntry>> At(int slot)
            => _stall.Where(pair => !pair.Value.Buying && pair.Value.BagView == view && pair.Value.BagSlot == slot).ToList();
        List<KeyValuePair<int, StallEntry>> moved = At(from), other = At(to);
        if (piled)
        {
            if (OwnSlots(view)!.ContainsKey(from)) return;
            foreach ((int listed, StallEntry entry) in moved)
            {
                if (other.Count > 0) RemoveStallEntry(listed);
                else entry.BagSlot = to;
            }
            return;
        }
        foreach ((_, StallEntry entry) in moved) entry.BagSlot = to;
        foreach ((_, StallEntry entry) in other) entry.BagSlot = from;
    }

    /// <summary>
    /// A trade offer, an entry of the open stall or the auction's sale slot points at this bag slot: its article has to stay
    /// there. An entry left over from before (its article is gone, or the auction window is closed) is dropped instead.
    /// </summary>
    private bool SlotPromised(int view, int slot)
    {
        if (Trading && _tradeOffer.Values.Any(offer => offer.BagView == view && offer.BagSlot == slot)) return true;
        foreach ((int listed, StallEntry entry) in _stall.Where(pair => !pair.Value.Buying && pair.Value.BagView == view && pair.Value.BagSlot == slot).ToList())
        {
            if (StallOpen) return true;
            if (!StillValid(entry)) RemoveStallEntry(listed);
        }
        if (_consign is not { } sale || sale.View != view || sale.Slot != slot) return false;
        if (_auctionOpen) return true;
        ClearConsign();
        return false;
    }
}
