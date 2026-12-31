using VoyageCentury.Core.Data;
using VoyageCentury.Core.Logging;
using VoyageCentury.Core.Persistence;
using VoyageCentury.Core.Protocol;
using VoyageCentury.Core.Protocol.Packets;

namespace VoyageCentury.Core.Sessions;

public sealed class TradeOffer
{
    public int BagView { get; init; }
    public int BagSlot { get; init; }
    public string Name { get; init; } = "";
    public int Photo { get; init; }
    public int Amount { get; set; }
    /// <summary>The offered bag copy as it was put in (its crafted bonus and wear travel with it).</summary>
    public ItemStack? Copy { get; set; }
}

public sealed partial class ClientSession
{
    public const int TradeSlots = 6;
    public const float TradeRange = 20f;

    private readonly Dictionary<int, TradeOffer> _tradeOffer = [];
    private ClientSession? _tradePartner;
    private ClientSession? _tradeRequested;
    private int _tradeMoney;
    private bool _tradeReady;
    private bool _tradeOk;

    public int ExchangeTargetId { get; set; }

    /// <summary>The player last clicked (selected), as acknowledged to the client with 3DCO.</summary>
    public int SelectedPlayerId { get; private set; }

    /// <summary>
    /// A click on another player selects it: 3DCO on the own player names the selected object, which the beta turns into its
    /// selection event (InterFace_Main 0x453); the Command window stores that object's id and sends it with the Interact-tab
    /// commands (Exchange, Make Team, Make Friends) at 0x16 of 0x10 [RE]. Without it the Exchange icon sends target 0.
    /// </summary>
    public void SelectPlayer(ClientSession player)
    {
        _failedPartySelection = false;
        SelectedPlayerId = player.ObjectId;
        SendSelection(player.ObjectId, SelectionFunctionsFor(player), $"(select {player.Name})");
    }

    public bool ExchangeEnabled { get; private set; } = true;

    public bool Trading => _tradePartner != null;

    public void SwitchExchange()
    {
        ExchangeEnabled = !ExchangeEnabled;
        SetProperty("EnableExchange", ExchangeEnabled ? 1 : 0);
        SystemMessage(ExchangeEnabled ? "You now accept trade requests." : "You now refuse trade requests.");
    }

    public void RequestTrade(ClientSession? target)
    {
        if (target == null || target == this || !target.InWorld || target.Scene != Scene)
        {
            SystemMessage("Select the player you want to trade with first.");
            return;
        }
        if (Trading)
        {
            SystemMessage("You are already trading.");
            return;
        }
        if (StallOpen || target.StallOpen)
        {
            SystemMessage("Trading is not possible while a stall is open.");
            return;
        }
        if (target.Trading)
        {
            SystemMessage($"{target.Name} is busy trading.");
            return;
        }
        if (!WithinTradeRange(target))
        {
            SystemMessage($"{target.Name} is too far away.");
            return;
        }
        if (target._tradeRequested == this)
        {
            OpenTrade(this, target);
            return;
        }
        if (!target.ExchangeEnabled)
        {
            SystemMessage($"{target.Name} refuses trade requests.");
            return;
        }
        _tradeRequested = target;
        SystemMessage($"You asked {target.Name} to trade. The trade starts when {target.Name} selects you and clicks Exchange.");
        target.SystemMessage($"{Name} wants to trade with you. Select {Name} and click Exchange to accept.");
    }

    public void OfferTradeItem(int view, int index, int amount)
    {
        ClientSession? partner = _tradePartner;
        if (partner == null) return;
        if (_tradeReady)
        {
            SystemMessage("Untick Confirm before changing your offer.");
            return;
        }
        if (!TryTradeStack(view, index, out var item))
        {
            SystemMessage("That cannot be traded.", SystemMessageKind.Prompt);
            return;
        }
        if (PetIsOut(item)) return;

        int slot = _tradeOffer.FirstOrDefault(pair => pair.Value.BagView == view && pair.Value.BagSlot == index).Key;
        int offered = slot == 0 ? 0 : _tradeOffer[slot].Amount;
        int available = item.Amount - offered;
        if (amount <= 0) amount = available;
        if (available <= 0 || amount > available)
        {
            SystemMessage("You do not have that many.");
            return;
        }

        if (slot != 0)
        {
            TradeOffer offer = _tradeOffer[slot];
            offer.Amount += amount;
            var update = new PropertyBag { ["Amount"] = offer.Amount };
            Send(ViewPackets.UpdateItem(ViewId.TradeMine, slot, update), "(trade offer)");
            partner.Send(ViewPackets.UpdateItem(ViewId.TradeTheirs, slot, update), "(trade offer)");
        }
        else
        {
            slot = FreeTradeSlot();
            if (slot == 0)
            {
                SystemMessage("The trade window is full.");
                return;
            }
            var offer = new TradeOffer { BagView = view, BagSlot = index, Name = item.Name, Photo = item.Photo, Amount = amount, Copy = item.Clone() };
            _tradeOffer[slot] = offer;
            PropertyBag shown = ItemProperties(WithQuality(new ItemStack { Name = offer.Name, Photo = offer.Photo, Amount = offer.Amount }, offer.Copy), slot);
            Send(ViewPackets.AddItem(ViewId.TradeMine, slot, shown), "(trade offer)");
            partner.Send(ViewPackets.AddItem(ViewId.TradeTheirs, slot, shown), "(trade offer)");
        }
        ResetTradeConfirmation();
    }

    public void TakeBackTradeItem(int slot)
    {
        ClientSession? partner = _tradePartner;
        if (partner == null || !_tradeOffer.ContainsKey(slot)) return;
        if (_tradeReady)
        {
            SystemMessage("Untick Confirm before changing your offer.");
            return;
        }
        _tradeOffer.Remove(slot);
        Send(ViewPackets.RemoveItem(ViewId.TradeMine, slot), "(trade offer removed)");
        partner.Send(ViewPackets.RemoveItem(ViewId.TradeTheirs, slot), "(trade offer removed)");
        ResetTradeConfirmation();
    }

    public void OfferTradeMoney(int amount)
    {
        ClientSession? partner = _tradePartner;
        if (partner == null)
        {
            SystemMessage("You are not trading.");
            return;
        }
        if (_tradeReady)
        {
            SystemMessage("Untick Confirm before changing your offer.");
            return;
        }
        if (amount < 0 || amount > Money)
        {
            SystemMessage("Not enough money.");
            return;
        }
        _tradeMoney = amount;
        SystemMessage($"You offer {amount} gold.");
        partner.SystemMessage($"{Name} offers {amount} gold.");
        ResetTradeConfirmation();
    }

    public void SetTradeReady(bool ready)
    {
        ClientSession? partner = _tradePartner;
        if (partner == null) return;
        _tradeReady = ready;
        if (!ready)
        {
            _tradeOk = false;
            partner._tradeOk = false;
        }
        SendTradeState();
        partner.SendTradeState();
    }

    public void ConfirmTrade()
    {
        ClientSession? partner = _tradePartner;
        if (partner == null) return;
        if (!_tradeReady || !partner._tradeReady)
        {
            SystemMessage("Both sides have to tick Confirm before the trade can be completed.");
            SendTradeState();
            return;
        }
        _tradeOk = true;
        SendTradeState();
        if (partner._tradeOk) CompleteTrade(partner);
        else partner.SystemMessage($"{Name} is ready to complete the trade. Click OK to finish.");
    }

    public void CancelTrade(string? reason = null)
    {
        ClientSession? partner = _tradePartner;
        if (partner == null) return;
        EndTrade();
        partner.EndTrade();
        SystemMessage(reason ?? "The trade was cancelled.");
        partner.SystemMessage(reason ?? $"{Name} cancelled the trade.");
        Log.Info(Tag, $"{Name} and {partner.Name} cancel their trade");
    }

    public bool OnTradeSelect(int view, int how, int index)
    {
        if (view is not (ViewId.TradeMine or ViewId.TradeTheirs)) return false;
        if (view == ViewId.TradeMine && Trading) TakeBackTradeItem(index);
        return true;
    }

    public void CancelTradeAndStall()
    {
        CancelTrade();
        _tradeRequested = null;
        foreach (ClientSession other in Context.World.Sessions)
        {
            if (other._tradeRequested == this) other._tradeRequested = null;
        }
        StopStall();
        CloseBooth();
    }

    private static void OpenTrade(ClientSession first, ClientSession second)
    {
        first.BeginTrade(second);
        second.BeginTrade(first);
        Log.Info(first.Tag, $"{first.Name} and {second.Name} start trading");
    }

    private void BeginTrade(ClientSession partner)
    {
        CloseBooth();
        BreakOffCraft();
        _tradePartner = partner;
        _tradeRequested = null;
        _tradeOffer.Clear();
        _tradeMoney = 0;
        _tradeReady = false;
        _tradeOk = false;
        Send(ViewPackets.Create(ViewId.TradeTheirs, TradeSlots), "(trade view theirs)");
        Send(ViewPackets.Create(ViewId.TradeMine, TradeSlots), "(trade view mine)");
        SendTradeState();
        SystemMessage($"You are trading with {partner.Name}.");
    }

    private void EndTrade()
    {
        if (_tradePartner == null) return;
        _tradePartner = null;
        _tradeOffer.Clear();
        _tradeMoney = 0;
        _tradeReady = false;
        _tradeOk = false;
        Send(ViewPackets.Delete(ViewId.TradeMine), "(close trade)");
        Send(ViewPackets.Delete(ViewId.TradeTheirs), "(close trade)");
    }

    private void SendTradeState()
    {
        ClientSession? partner = _tradePartner;
        if (partner == null) return;
        Send(ViewPackets.Properties(ViewId.TradeMine, new PropertyBag
        {
            ["IsReady"] = _tradeReady ? 1 : 0,
            ["IsOk"] = _tradeOk ? 1 : 0,
            ["Money"] = _tradeMoney,
        }), "(trade state mine)");
        Send(ViewPackets.Properties(ViewId.TradeTheirs, new PropertyBag
        {
            ["IsReady"] = partner._tradeReady ? 1 : 0,
            ["Money"] = partner._tradeMoney,
            // the partner's object id: the trade window closes itself when the two walk apart (UI-03)
            ["PartnerId"] = partner.ObjectId,
        }), "(trade state theirs)");
    }

    private void ResetTradeConfirmation()
    {
        ClientSession? partner = _tradePartner;
        if (partner == null) return;
        bool changed = _tradeReady || _tradeOk || partner._tradeReady || partner._tradeOk;
        _tradeReady = false;
        _tradeOk = false;
        partner._tradeReady = false;
        partner._tradeOk = false;
        if (!changed) return;
        SendTradeState();
        partner.SendTradeState();
    }

    private void CompleteTrade(ClientSession partner)
    {
        string? problem = TradeProblem(partner) ?? partner.TradeProblem(this);
        if (problem != null)
        {
            ResetTradeConfirmation();
            SystemMessage(problem, SystemMessageKind.Prompt);
            partner.SystemMessage(problem, SystemMessageKind.Prompt);
            return;
        }

        List<TradeOffer> mine = _tradeOffer.Values.ToList();
        List<TradeOffer> theirs = partner._tradeOffer.Values.ToList();
        int myMoney = _tradeMoney;
        int theirMoney = partner._tradeMoney;

        EndTrade();
        partner.EndTrade();

        foreach (TradeOffer offer in mine) if (offer.Copy != null) offer.Copy = WithReadings(Part(offer.Copy, offer.Amount));
        foreach (TradeOffer offer in theirs) if (offer.Copy != null) offer.Copy = partner.WithReadings(Part(offer.Copy, offer.Amount));
        foreach (TradeOffer offer in mine) TakeFrom(offer.BagView, offer.BagSlot, offer.Amount, "(traded away)");
        foreach (TradeOffer offer in theirs) partner.TakeFrom(offer.BagView, offer.BagSlot, offer.Amount, "(traded away)");
        foreach (TradeOffer offer in mine) partner.ReceiveIntoBag(offer.Name, offer.Photo, offer.Amount, "(traded item)", offer.Copy);
        foreach (TradeOffer offer in theirs) ReceiveIntoBag(offer.Name, offer.Photo, offer.Amount, "(traded item)", offer.Copy);
        if (myMoney != theirMoney)
        {
            SetMoney(Money - myMoney + theirMoney);
            partner.SetMoney(partner.Money - theirMoney + myMoney);
        }

        Save();
        partner.Save();
        SystemMessage($"The trade with {partner.Name} is complete.");
        partner.SystemMessage($"The trade with {Name} is complete.");
        Log.Info(Tag, $"{Name} trades {Describe(mine, myMoney)} for {Describe(theirs, theirMoney)} with {partner.Name}");
    }

    private string? TradeProblem(ClientSession receiver)
    {
        if (!InWorld || !receiver.InWorld || Scene != receiver.Scene) return "The trade failed: the other player is gone.";
        if (_tradeMoney < 0 || _tradeMoney > Money) return $"The trade failed: {Name} does not have enough money.";
        if ((long)receiver.Money - receiver._tradeMoney + _tradeMoney > int.MaxValue) return $"The trade failed: {receiver.Name} cannot carry that much money.";
        foreach (TradeOffer offer in _tradeOffer.Values)
        {
            if (offer.Amount <= 0 || !TryTradeStack(offer.BagView, offer.BagSlot, out var item) || item.Name != offer.Name || item.Amount < offer.Amount
                || item.Found != (offer.Copy?.Found == true)
                || ((Unstackable(offer.Name) || offer.Copy?.Pet != null) && !SameCopy(item, offer.Copy))
                || (item.Pet != null && item.Pet == ActivePet))
                return $"The trade failed: {Name} no longer has the offered articles.";
        }

        var tabs = new[] { ViewId.BagEquip, ViewId.BagItems, ViewId.BagArticle, ViewId.ShipArticle }.ToDictionary(view => view,
            view => receiver.OwnSlots(view)!.ToDictionary(pair => pair.Key, pair => (pair.Value.Name, pair.Value.Amount, pair.Value.Found)));
        foreach (TradeOffer offer in receiver._tradeOffer.Values)
        {
            var bag = tabs[offer.BagView];
            if (!bag.TryGetValue(offer.BagSlot, out (string Name, int Amount, bool Found) held)) continue;
            if (held.Amount <= offer.Amount) bag.Remove(offer.BagSlot);
            else bag[offer.BagSlot] = (held.Name, held.Amount - offer.Amount, held.Found);
        }
        // gear only goes onto the Equipment page (ReceiveGear), and what the receiver gives from it makes room there
        int gearRoom = receiver.Capacity(ViewId.BagEquip) - tabs[ViewId.BagEquip].Count;
        foreach (TradeOffer offer in _tradeOffer.Values)
        {
            var bag = tabs[StackView(offer.Name)];
            if (Unstackable(offer.Name))
            {
                gearRoom -= offer.Amount;
                if (gearRoom < 0) return $"The trade failed: the bag of {receiver.Name} is full.";
                continue;
            }
            if (!Economy.ItemQuality.Distinct(offer.Copy) && bag.Values.Any(held => held.Name == offer.Name && held.Found == (offer.Copy?.Found == true))) continue;
            int free = Enumerable.Range(1, receiver.Capacity(StackView(offer.Name))).FirstOrDefault(slot => !bag.ContainsKey(slot));
            if (free == 0) return $"The trade failed: the bag of {receiver.Name} is full.";
            bag[free] = (offer.Name, offer.Amount, offer.Copy?.Found == true);
        }
        return null;
    }

    /// <summary>Puts articles from another character into the bag. &lt;paramref name="quality"/&gt;: the copy they came from, whose
    /// crafted bonus and wear go with them (stalls, auction, trade: a crafted copy keeps its "Fine work" bonus); such a copy
    /// never merges into a plain stack.</summary>
    private bool ReceiveIntoBag(string name, int photo, int amount, string note, ItemStack? quality = null)
    {
        if (quality?.Maps is { } maps)
        {
            if (!ReceiveIntoBag(name, photo, amount, note)) return false;
            Character.TreasureMaps.AddRange(maps.Take(amount));
            return true;
        }
        // a whistle with its pet (docs/pets.md) takes its own slot and keeps the pet
        if (quality?.Pet != null) return ReceiveWhistle(quality.Pet.Clone(), note);
        // provisions and goods are ship's load: never past Loading Capacity (SHIP-10)
        if (HoldRefusal(name, amount) is { } full)
        {
            SystemMessage(full, SystemMessageKind.Prompt);
            return false;
        }
        // what comes from nobody's hands (spoils, rewards) was not made by a crafter: shops pay the usual share for it
        bool fullPrice = quality == null || quality.FullPrice;
        bool found = quality?.Found ?? FoundGoods.Is(name);
        if (!Economy.ItemQuality.Distinct(quality)) quality = null;
        if (Unstackable(name)) return ReceiveGear(name, photo, amount, note, quality, fullPrice, found);
        int view = StackView(name);
        var slots = OwnSlots(view)!;
        int slot = quality != null ? 0 : slots.FirstOrDefault(pair => Economy.ItemQuality.TakesMore(pair.Value, name, found)).Key;
        if (slot != 0)
        {
            slots[slot].Amount += amount;
            Send(ViewPackets.UpdateItem(view, slot, new PropertyBag { ["Amount"] = slots[slot].Amount }), note);
            if (name == ProvisionItem) RefreshSupplies();
            return true;
        }
        slot = FreeSlotIn(view);
        if (slot == 0) return false;
        slots[slot] = WithQuality(new ItemStack { Name = name, Photo = photo, Amount = amount, Found = found }, quality);
        Send(ViewPackets.AddItem(view, slot, ItemProperties(slots[slot], slot)), note);
        if (name == ProvisionItem) RefreshSupplies();
        return true;
    }

    /// <summary>&lt;paramref name="stack"/&gt; with the bonus and wear of &lt;paramref name="quality"/&gt; (null: unchanged).</summary>
    private static ItemStack WithQuality(ItemStack stack, ItemStack? quality)
    {
        if (quality == null) return stack;
        stack.Bonus = quality.Bonus == null ? null : new(quality.Bonus);
        stack.Wear = quality.Wear;
        stack.MaxLoss = quality.MaxLoss;
        stack.Pet = quality.Pet?.Clone();
        stack.Found = quality.Found;
        return stack;
    }

    /// <summary>The same pet, crafted bonus and wear: the copy the partner saw in the trade window.</summary>
    private static bool SameCopy(ItemStack item, ItemStack? shown)
        => shown != null && item.Pet?.Id == shown.Pet?.Id && item.Wear == shown.Wear && item.MaxLoss == shown.MaxLoss
            && (item.Bonus ?? []).OrderBy(pair => pair.Key).SequenceEqual((shown.Bonus ?? []).OrderBy(pair => pair.Key));

    /// <summary>True when <paramref name="amount"/> of the article fit the bag: a stack or a free item slot, for gear (which
    /// never stacks) that many single slots.</summary>
    /// <param name="copy">The copy that comes, when it may carry something of its own (a pet, a bonus): it needs a slot to itself.</param>
    private bool HasRoomFor(string name, int amount = 1, ItemStack? copy = null)
    {
        if (Unstackable(name)) return GearRoom() >= Math.Max(1, amount);
        if (HoldRefusal(name, amount) != null) return false;
        if (Economy.ItemQuality.Distinct(copy)) return FreeSlotIn(copy!.Pet != null ? ViewId.BagItems : StackView(name)) != 0;
        var slots = OwnSlots(StackView(name))!;
        bool found = copy?.Found ?? FoundGoods.Is(name);
        return slots.Values.Any(item => Economy.ItemQuality.TakesMore(item, name, found)) || FreeSlotIn(StackView(name)) != 0;
    }

    private bool WithinTradeRange(ClientSession other) => Within(other, TradeRange);

    private bool Within(ClientSession other, float range)
    {
        if (Mover == null || other.Mover == null) return false;
        (float x, float z) = Mover.Now();
        (float otherX, float otherZ) = other.Mover.Now();
        float dx = x - otherX;
        float dz = z - otherZ;
        return dx * dx + dz * dz <= range * range;
    }

    /// <summary>
    /// How far a player may walk from another player's stall they browse, or from their trade partner, before the window
    /// closes: 30 units, the reach at which the client closes an NPC's windows (NpcDialogPanel.InRange) [estimate: the 0.70
    /// server's range is not known; Soldier96 rc6 UI-03: the stall window stayed open across the city].
    /// </summary>
    public const float WalkAwayRange = 30f;

    /// <summary>Once a second: a browsed stall closes and a trade is cancelled when the two players are apart.</summary>
    private void TickWalkAway()
    {
        if (_browsing is { } owner && (!owner.InWorld || owner.Scene != Scene || owner.Copy != Copy || !Within(owner, WalkAwayRange)))
            CloseBooth();
        if (_tradePartner is { } partner && (!partner.InWorld || partner.Scene != Scene || partner.Copy != Copy || !Within(partner, WalkAwayRange)))
            CancelTrade("The trade was cancelled: you are too far apart.");
    }

    private int FreeTradeSlot()
    {
        for (int slot = 1; slot <= TradeSlots; slot++)
        {
            if (!_tradeOffer.ContainsKey(slot)) return slot;
        }
        return 0;
    }

    private static string Describe(List<TradeOffer> offers, int money)
    {
        List<string> parts = offers.Select(offer => $"{offer.Amount} x {offer.Name}").ToList();
        if (money > 0) parts.Add($"{money} gold");
        return parts.Count == 0 ? "nothing" : string.Join(", ", parts);
    }
}
