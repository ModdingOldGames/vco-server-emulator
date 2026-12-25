using System.Text;
using VoyageCentury.Core.Logging;
using VoyageCentury.Core.Persistence;
using VoyageCentury.Core.Protocol;
using VoyageCentury.Core.Protocol.Packets;

namespace VoyageCentury.Core.Sessions;

public sealed class StallEntry
{
    public bool Buying { get; init; }
    public int BagView { get; init; }
    public int BagSlot { get; set; }
    public string Name { get; init; } = "";
    public int Photo { get; init; }
    public int Amount { get; set; }
    public int Done { get; set; }
    public int Price { get; set; }

    /// <summary>The bag stack put on sale. Gear is sold copy by copy: another copy laid into its slot is not the one offered.</summary>
    public ItemStack? Stock { get; init; }

    public int Remaining => Amount - Done;
}

public sealed partial class ClientSession
{
    public const int StallView = 14;
    public const int StallSlots = 18;
    public const int StallState = 21;
    public const int StallBuyEntry = 255;
    public const int StallInfoLength = 64;

    private static readonly object ArticleNamesLock = new();
    private static Dictionary<string, List<string>>? _articleNames;

    private readonly Dictionary<int, StallEntry> _stall = [];
    private bool _stallViewOpen;
    private ClientSession? _browsing;

    public bool StallOpen { get; private set; }

    public bool BrowsingStall => _browsing != null;

    public void EnsureStallView()
    {
        if (_stallViewOpen) return;
        _stallViewOpen = true;
        Send(ViewPackets.Create(StallView, StallSlots), "(stall view)");
    }

    public void StallSell(int view, int index, int amount, int price)
    {
        EnsureStallView();
        if (StallRefused()) return;
        if (price < 0 || amount <= 0)
        {
            SystemMessage("Enter a selling price and a selling amount.", SystemMessageKind.Prompt);
            return;
        }

        if (view == StallView)
        {
            if (!_stall.TryGetValue(index, out StallEntry? listed) || listed.Buying) return;
            if (!OfferedStock(listed, out var stock))
            {
                RemoveStallEntry(index);
                return;
            }
            if (amount > stock.Amount)
            {
                SystemMessage("You do not have this much amount!", SystemMessageKind.Prompt);
                return;
            }
            listed.Amount = amount;
            listed.Done = 0;
            listed.Price = price;
            Send(ViewPackets.UpdateItem(StallView, index, StallProperties(listed, index)), "(stall item changed)");
            return;
        }

        if (!TryTradeStack(view, index, out var item))
        {
            SystemMessage("That cannot be sold in a booth.", SystemMessageKind.Prompt);
            return;
        }
        if (PetIsOut(item)) return;
        if (amount > item.Amount)
        {
            SystemMessage("You do not have this much amount!", SystemMessageKind.Prompt);
            return;
        }

        int slot = _stall.FirstOrDefault(pair => !pair.Value.Buying && pair.Value.BagView == view && pair.Value.BagSlot == index).Key;
        if (slot != 0)
        {
            StallEntry same = _stall[slot];
            same.Amount = amount;
            same.Done = 0;
            same.Price = price;
            Send(ViewPackets.UpdateItem(StallView, slot, StallProperties(same, slot)), "(stall item changed)");
            return;
        }
        if (_stall.Values.Count(entry => !entry.Buying) >= Properties.Int("StallSellMax", 4))
        {
            SystemMessage("Your stall cannot offer any more goods.", SystemMessageKind.Prompt);
            return;
        }
        slot = FreeStallSlot();
        if (slot == 0) return;
        var added = new StallEntry { BagView = view, BagSlot = index, Name = item.Name, Photo = item.Photo, Amount = amount, Price = price, Stock = item };
        _stall[slot] = added;
        Send(ViewPackets.AddItem(StallView, slot, StallProperties(added, slot, Economy.ItemQuality.Distinct(item) ? item : null)), "(stall item)");
    }

    public void CheckStallBuy(int index, string typed)
    {
        EnsureStallView();
        if (StallRefused()) return;
        if (index < 1 || index > StallSlots) return;
        string? name = ResolveArticle(typed);
        if (name == null)
        {
            SystemMessage($"There is no article called '{typed.Replace('\u0003', ' ')}'.");
            return;
        }
        if (_stall.TryGetValue(index, out StallEntry? old))
        {
            if (!old.Buying) return;
            RemoveStallEntry(index);
        }
        if (_stall.Values.Count(entry => entry.Buying) >= Properties.Int("StallBuyMax", 4))
        {
            SystemMessage("Your stall cannot ask for any more goods.");
            return;
        }
        var wanted = new StallEntry { Buying = true, Name = name, Photo = Context.Data.PhotoOf(name), Amount = 1, Price = Context.Data.PriceOf(name) };
        _stall[index] = wanted;
        Send(ViewPackets.AddItem(StallView, index, StallProperties(wanted, index)), "(stall wanted item)");
    }

    public void StallBuy(int index, int amount, int price)
    {
        EnsureStallView();
        if (StallRefused()) return;
        if (!_stall.TryGetValue(index, out StallEntry? wanted) || !wanted.Buying)
        {
            SystemMessage("Click Check first to verify the article you want to purchase.");
            return;
        }
        if (amount <= 0 || price <= 0)
        {
            SystemMessage("Enter the marked price and the amount of the purchased article.");
            return;
        }
        wanted.Amount = amount;
        wanted.Done = 0;
        wanted.Price = price;
        Send(ViewPackets.UpdateItem(StallView, index, StallProperties(wanted, index)), "(stall wanted item changed)");
    }

    public void CancelStallItem(int index)
    {
        if (StallRefused()) return;
        RemoveStallEntry(index);
    }

    public void StartStall(int repairPrice, string info)
    {
        EnsureStallView();
        if (StallOpen) return;
        if (AtSea)
        {
            SystemMessage("This function cannot be used at sea.", SystemMessageKind.Prompt);
            return;
        }
        if (Trading)
        {
            SystemMessage("You cannot open a stall while trading.", SystemMessageKind.Prompt);
            return;
        }
        foreach (int slot in _stall.Where(pair => !StillValid(pair.Value)).Select(pair => pair.Key).ToList())
            RemoveStallEntry(slot);
        if (_stall.Count == 0)
        {
            SystemMessage("Put at least one article on sale or on the purchase list first.", SystemMessageKind.Prompt);
            return;
        }

        CloseBooth();
        CloseShop();
        SetHand(null);
        _tradeRequested = null;
        if (Mover != null)
        {
            (float x, float z) = Mover.Now();
            MoveTo(x, z);
        }
        _linkSerial++;   // forget the door the owner was walking to (ClientSession.Travel WatchArrival)
        info = info.Replace('\u0003', ' ').Trim();
        if (info.Length > StallInfoLength) info = info[..StallInfoLength];
        if (info.Length == 0) info = $"{Name}'s stall";
        StopSmoking();
        StallOpen = true;
        SetProperty("StallInfo", info, visibleToOthers: true);
        SetProperty("SelectState", StallState, visibleToOthers: true);
        SetStallRepair(repairPrice);
        Log.Info(Tag, $"{Name} opens a stall: {info}");
    }

    public void StopStall()
    {
        if (!StallOpen) return;
        StallOpen = false;
        SetStallRepair(0);
        foreach (ClientSession visitor in StallVisitors()) visitor.CloseBooth();
        SetProperty("SelectState", 0, visibleToOthers: true);
        SetProperty("StallInfo", "", visibleToOthers: true);
        foreach ((int slot, StallEntry entry) in _stall.ToList())
        {
            if (entry.Remaining <= 0 || !StillValid(entry))
            {
                RemoveStallEntry(slot);
            }
            else if (entry.Done > 0)
            {
                entry.Amount = entry.Remaining;
                entry.Done = 0;
                Send(ViewPackets.UpdateItem(StallView, slot, StallProperties(entry, slot)), "(stall item)");
            }
        }
        Log.Info(Tag, $"{Name} closes the stall");
    }

    public bool OnPlayerClicked(ClientSession target, int modifier)
    {
        if (target == this || !target.StallOpen || !target.InWorld || target.Scene != Scene) return false;
        if (Trading || StallOpen) return true;
        OpenBooth(target);
        return true;
    }

    public bool OnStallSelect(int view, int how, int index)
    {
        if (view == StallView) return true;
        if (view != ViewId.Booth) return false;
        if (how == 0) BuyFromStall(index, 1);
        return true;
    }

    public void BuyFromStall(int index, int amount)
    {
        ClientSession? owner = BoothOwner();
        if (owner == null) return;
        if (!owner._stall.TryGetValue(index, out StallEntry? entry)) return;
        if (entry.Buying)
        {
            SystemMessage("This article is being purchased by the stall. Choose Sell and click the article in your bag.");
            return;
        }
        if (entry.Remaining <= 0)
        {
            SystemMessage("Sold out.");
            return;
        }
        amount = Math.Clamp(amount, 1, entry.Remaining);
        if (!owner.OfferedStock(entry, out var stock) || stock.Amount < amount)
        {
            entry.Done = entry.Amount;
            owner.StallProgress(index, entry);
            SystemMessage("Sold out.");
            return;
        }
        long cost = (long)entry.Price * amount;
        if (cost > Money)
        {
            SystemMessage("Not enough money.");
            return;
        }
        if (owner.Money + cost > int.MaxValue)
        {
            SystemMessage($"{owner.Name} cannot carry more money.");
            return;
        }
        if (!HasRoomFor(entry.Name, amount, stock))
        {
            SystemMessage("Your bag is full.");
            return;
        }

        ItemStack sold = owner.WithReadings(Part(stock, amount));
        owner.TakeFrom(entry.BagView, entry.BagSlot, amount, "(stall item sold)");
        ReceiveIntoBag(entry.Name, entry.Photo, amount, "(bought from stall)", sold);
        SetMoney(Money - (int)cost);
        owner.CreditSale(cost, amount, Name);
        entry.Done += amount;
        owner.StallProgress(index, entry);
        Save();
        owner.Save();
        Economy.MarketLedger.Of(Context).Record(Economy.MarketLedger.Stall, entry.Name, amount, entry.Price, Scene, owner.Name, Name, copy: sold);
        PurchaseSound();
        Log.Info(Tag, $"{Name} buys {amount} x {entry.Name} for {cost} from the stall of {owner.Name}");
    }

    /// <summary>The open stall's sale entries (slot, article, price, still for sale); empty when no stall is open.</summary>
    public IReadOnlyList<(int Slot, string Item, int Price, int Remaining)> StallOffers
        => StallOpen ? _stall.Where(pair => !pair.Value.Buying && pair.Value.Remaining > 0)
            .Select(pair => (pair.Key, pair.Value.Name, pair.Value.Price, pair.Value.Remaining)).ToList() : [];

    /// <summary>The bag copy a sale entry of the open stall sells, when it has a crafted bonus or wear (null: a plain copy).</summary>
    public ItemStack? StallCopy(int slot)
        => _stall.TryGetValue(slot, out StallEntry? entry) && !entry.Buying && OfferedStock(entry, out var stock)
           && Economy.ItemQuality.Distinct(stock) ? stock : null;

    /// <summary>The open stall's purchase entries (article, price, still wanted); empty when no stall is open (market offers).</summary>
    public IReadOnlyList<(string Item, int Price, int Remaining)> StallWants
        => StallOpen ? _stall.Values.Where(entry => entry.Buying && entry.Remaining > 0 && entry.Price > 0)
            .Select(entry => (entry.Name, entry.Price, entry.Remaining)).ToList() : [];

    /// <summary>
    /// A buyer without a session (a population bot of the abstract tier, docs/bots.md) buys from this stall: the same checks,
    /// transfer and sale notice as <see cref="BuyFromStall"/>; the article goes into the buyer's saved bag by
    /// <paramref name="store"/> (false = no room). Returns the silver paid (0 = no sale).
    /// </summary>
    public int SellFromStallTo(Persistence.CharacterRecord buyer, int index, int amount, Func<string, int, int, bool> store)
        => SellFromStallTo(buyer, index, amount, copy => store(copy.Name, copy.Photo, copy.Amount));

    /// <summary>As above; &lt;paramref name="store"/&gt; gets the pieces bought as one bag stack, the copy's crafted bonus and wear included.</summary>
    public int SellFromStallTo(Persistence.CharacterRecord buyer, int index, int amount, Func<ItemStack, bool> store)
    {
        if (!StallOpen || !_stall.TryGetValue(index, out StallEntry? entry) || entry.Buying || entry.Remaining <= 0) return 0;
        amount = Math.Clamp(amount, 1, entry.Remaining);
        if (!OfferedStock(entry, out var stock) || stock.Amount < amount) return 0;
        long cost = (long)entry.Price * amount;
        if (cost > buyer.Money || Money + cost > int.MaxValue) return 0;
        ItemStack sold = stock.Clone();
        sold.Amount = amount;
        if (!store(sold)) return 0;
        TakeFrom(entry.BagView, entry.BagSlot, amount, "(stall item sold)");
        buyer.Money -= (int)cost;
        CreditSale(cost, amount, buyer.Name);
        entry.Done += amount;
        StallProgress(index, entry);
        Save();
        Economy.MarketLedger.Of(Context).Record(Economy.MarketLedger.Stall, entry.Name, amount, entry.Price, Scene, Name, buyer.Name, copy: sold);
        Log.Info(Tag, $"{buyer.Name} (away) buys {amount} x {entry.Name} for {cost} from the stall of {Name}");
        return (int)cost;
    }

    public void SellToStall(int view, int index, int amount)
    {
        ClientSession? owner = BoothOwner();
        if (owner == null) return;
        if (!TryTradeStack(view, index, out var item)) return;
        (int slot, StallEntry? entry) = owner._stall.FirstOrDefault(pair => pair.Value.Buying && pair.Value.Name == item.Name && pair.Value.Remaining > 0);
        if (entry == null)
        {
            SystemMessage("This stall does not purchase that article.");
            return;
        }
        amount = Math.Clamp(amount, 1, Math.Min(entry.Remaining, item.Amount));
        long cost = (long)entry.Price * amount;
        if (cost > owner.Money)
        {
            SystemMessage($"{owner.Name} does not have enough money.");
            return;
        }
        if (Money + cost > int.MaxValue) return;
        if (!owner.HasRoomFor(item.Name, amount, item))
        {
            SystemMessage($"The bag of {owner.Name} is full.");
            return;
        }

        string name = item.Name;
        int photo = item.Photo;
        ItemStack sold = WithReadings(Part(item, amount));
        TakeFrom(view, index, amount, "(sold to stall)");
        owner.ReceiveIntoBag(name, photo, amount, "(stall purchase)", sold);
        owner.SetMoney(owner.Money - (int)cost);
        CreditSale(cost, amount, owner.Name);
        entry.Done += amount;
        owner.StallProgress(slot, entry);
        Save();
        owner.Save();
        owner.SystemMessage($"{Name} sold you {amount} articles for {cost} silver.");
        Economy.MarketLedger.Of(Context).Record(Economy.MarketLedger.BuyStall, name, amount, entry.Price, Scene, Name, owner.Name, copy: sold);
        Log.Info(Tag, $"{Name} sells {amount} x {name} for {cost} to the stall of {owner.Name}");
    }

    public void CloseBooth()
    {
        if (_browsing == null) return;
        _browsing = null;
        Send(ViewPackets.Delete(ViewId.Booth), "(close booth)");
    }

    private void OpenBooth(ClientSession owner)
    {
        CloseBooth();
        CloseShop();
        _browsing = owner;
        Send(ViewPackets.Create(ViewId.Booth, StallSlots), "(booth view)");
        // OwnerId: the stall owner's object id, so the window can close itself when the player walks away (UI-03)
        Send(ViewPackets.Properties(ViewId.Booth, new PropertyBag { ["RepairPrice"] = owner.StallRepairPrice, ["OwnerId"] = owner.ObjectId }), "(booth repair price)");
        foreach ((int slot, StallEntry entry) in owner._stall.OrderBy(pair => pair.Key))
            Send(ViewPackets.AddItem(ViewId.Booth, slot, StallProperties(entry, slot, owner.StallCopy(slot))), "(booth item)");
        Log.Debug(Tag, $"{Name} looks at the stall of {owner.Name}");
    }

    private ClientSession? BoothOwner()
    {
        ClientSession? owner = _browsing;
        if (owner == null) return null;
        if (owner.StallOpen && owner.InWorld && owner.Scene == Scene && InWorld) return owner;
        CloseBooth();
        SystemMessage("The stall is closed.");
        return null;
    }

    private List<ClientSession> StallVisitors()
        => Context.World.Sessions.Where(other => other._browsing == this).ToList();

    private void StallProgress(int slot, StallEntry entry)
    {
        var update = new PropertyBag { ["AmountStall"] = entry.Done };
        Send(ViewPackets.UpdateItem(StallView, slot, update), "(stall progress)");
        foreach (ClientSession visitor in StallVisitors())
            visitor.Send(ViewPackets.UpdateItem(ViewId.Booth, slot, update), "(booth progress)");
    }

    private void RemoveStallEntry(int slot)
    {
        if (!_stall.Remove(slot)) return;
        Send(ViewPackets.RemoveItem(StallView, slot), "(stall item removed)");
        foreach (ClientSession visitor in StallVisitors())
            visitor.Send(ViewPackets.RemoveItem(ViewId.Booth, slot), "(booth item removed)");
    }

    private bool StallRefused()
    {
        if (!StallOpen) return false;
        SystemMessage("Vending, unable to operate.", SystemMessageKind.Prompt);
        return true;
    }

    private bool StillValid(StallEntry entry)
        => entry.Buying
            ? entry.Price > 0 && entry.Amount > 0
            : OfferedStock(entry, out var item) && item.Amount >= entry.Remaining && entry.Remaining > 0;

    /// <summary>"BoothPrice &lt;view&gt; &lt;index&gt;": the highest price a bot pays for this article at a booth, for the price box
    /// ("BoothPrice &lt;view&gt; &lt;index&gt; &lt;price&gt;"; 0 = nothing to say).</summary>
    public void TellBoothPrice(int view, int index)
    {
        long most = TryTradeStack(view, index, out ItemStack? item) ? Population.StallVisits.HighestPrice(Context, item) : 0;
        Send(ChatPackets.Script(0, $"BoothPrice {view} {index} {most}"), "(what a booth price may be)");
    }

    /// <summary>The bag stack an entry sells, when it is still the one offered.</summary>
    private bool OfferedStock(StallEntry entry, [System.Diagnostics.CodeAnalysis.NotNullWhen(true)] out ItemStack? stock)
        => TryTradeStack(entry.BagView, entry.BagSlot, out stock) && stock.Name == entry.Name
            && (!(Unstackable(entry.Name) || Economy.ItemQuality.Distinct(entry.Stock)) || ReferenceEquals(stock, entry.Stock))
            && (stock.Pet == null || stock.Pet != ActivePet);

    private int FreeStallSlot()
    {
        for (int slot = 1; slot <= StallSlots; slot++)
        {
            if (!_stall.ContainsKey(slot)) return slot;
        }
        return 0;
    }

    private static PropertyBag StallProperties(StallEntry entry, int slot, ItemStack? copy = null)
    {
        PropertyBag bag = ItemProperties(WithQuality(new ItemStack { Name = entry.Name, Photo = entry.Photo, Amount = entry.Amount }, copy), slot, entry.Price);
        bag["AmountStall"] = entry.Done;
        bag["SelectState"] = entry.Buying ? StallBuyEntry : 0;
        return bag;
    }

    private string? ResolveArticle(string typed)
    {
        string wanted = ArticleKey(typed);
        if (wanted.Length == 0) return null;
        string? direct = Context.Data.Items.Goods.Keys.FirstOrDefault(key => ArticleKey(key) == wanted);
        if (direct != null) return direct;
        // Several keys share a display name (namelist.idres has two "Linen", for instance); take the first one that is an article.
        return ArticleNames().TryGetValue(wanted, out List<string>? names) ? names.FirstOrDefault(Context.Data.Items.Goods.ContainsKey) : null;
    }

    private Dictionary<string, List<string>> ArticleNames()
    {
        lock (ArticleNamesLock)
        {
            if (_articleNames != null) return _articleNames;
            var names = new Dictionary<string, List<string>>();
            string path = Path.Combine(Context.Settings.ResourcePath, "ui", "lang", "china", "mapped", "namelist.idres");
            if (File.Exists(path))
            {
                string section = "";
                foreach (string raw in File.ReadLines(path, Encoding.Latin1))
                {
                    string line = raw.Trim();
                    if (line.StartsWith('[') && line.EndsWith(']')) section = line[1..^1];
                    else if (line.StartsWith("name=", StringComparison.OrdinalIgnoreCase) && section.Length > 0)
                    {
                        string key = ArticleKey(line[5..]);
                        if (!names.TryGetValue(key, out List<string>? sections)) names[key] = sections = [];
                        sections.Add(section);
                    }
                }
            }
            return _articleNames = names;
        }
    }

    private static string ArticleKey(string text)
        => new(text.Where(letter => letter != '\u0003' && !char.IsWhiteSpace(letter)).Select(char.ToLowerInvariant).ToArray());
}
