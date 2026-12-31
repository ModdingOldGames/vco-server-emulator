using System.Text;
using OpenVCO.Formats.I18n;
using VoyageCentury.Core.Data;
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
    public const int StallMostWanted = 9999;
    private static readonly string StallFull = $"The booth has {StallSlots} places in all, for selling and buying together, and every one is taken.";

    private static readonly object ArticleNamesLock = new();
    private static Dictionary<string, List<string>>? _articleNames;
    private static readonly Dictionary<string, Dictionary<string, string>> ShownNames = [];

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
        if (_stall.Values.Count(entry => !entry.Buying) >= StallSellLimit)
        {
            SystemMessage("Your stall cannot offer any more goods.", SystemMessageKind.Prompt);
            return;
        }
        slot = FreeStallSlot();
        if (slot == 0)
        {
            SystemMessage(StallFull, SystemMessageKind.Prompt);
            return;
        }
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
        if (!BoothArticle(Context, name))
        {
            SystemMessage("That cannot be sold in a booth.", SystemMessageKind.Prompt);
            return;
        }
        if (_stall.TryGetValue(index, out StallEntry? old))
        {
            if (!old.Buying) return;
            RemoveStallEntry(index);
        }
        if (_stall.Values.Count(entry => entry.Buying) >= StallBuyLimit)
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
        if (amount > StallMostWanted || (long)amount * price > int.MaxValue)
        {
            SystemMessage($"A booth buys at most {StallMostWanted} of an article, for at most {int.MaxValue.ToString("N0", System.Globalization.CultureInfo.InvariantCulture)} silver in all.", SystemMessageKind.Prompt);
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

        // without the outfit that made the room (or Vendition unlearned) a list stays as it is, but no new booth opens with it
        if (_stall.Values.Count(entry => !entry.Buying) > StallSellLimit || _stall.Values.Count(entry => entry.Buying) > StallBuyLimit)
        {
            SystemMessage($"Your booth now takes {StallSellLimit} articles to sell and {StallBuyLimit} to buy. Right-click the ones too many to take them out.", SystemMessageKind.Prompt);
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
        info = Commands.TypedText.Cut(info, StallInfoLength);
        if (info.Length == 0) info = $"{Name}'s stall";
        StopSmoking();
        BreakOffCraft();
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
        TellStallTakings();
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
        owner.Deed("lot");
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

    /// <summary>The bag copy a sale entry of the open stall sells, when it has a crafted bonus or wear or is found goods (null: a plain copy).</summary>
    public ItemStack? StallCopy(int slot)
        => _stall.TryGetValue(slot, out StallEntry? entry) && !entry.Buying && OfferedStock(entry, out var stock)
           && (Economy.ItemQuality.Distinct(stock) || stock.Found) ? stock : null;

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
        Deed("lot");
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
            owner.TellStallMissed(Name, slot, $"{Name} wanted to sell you {amount} x {Context.Data.NameOf(item.Name)}, but you do not have the {cost:N0} silver.");
            return;
        }
        if (Money + cost > int.MaxValue) return;
        if (!owner.HasRoomFor(item.Name, amount, item))
        {
            SystemMessage($"The bag of {owner.Name} is full.");
            owner.TellStallMissed(Name, slot, $"{Name} wanted to sell you {amount} x {Context.Data.NameOf(item.Name)}, but your bag is full.");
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
        owner.SystemMessage($"{Name} sold you {amount} x {Context.Data.NameOf(name)} for {cost:N0} silver.");
        Economy.MarketLedger.Of(Context).Record(Economy.MarketLedger.BuyStall, name, amount, entry.Price, Scene, Name, owner.Name, copy: sold);
        Log.Info(Tag, $"{Name} sells {amount} x {name} for {cost} to the stall of {owner.Name}");
    }

    private readonly Dictionary<(string, int, string), long> _stallMissed = [];

    /// <summary>A sale to this booth that failed on the owner's side, told to him once a minute for each seller, article and reason.</summary>
    private void TellStallMissed(string seller, int slot, string text)
    {
        long now = Environment.TickCount64;
        var key = (seller, slot, text[text.LastIndexOf(',')..]);
        if (_stallMissed.TryGetValue(key, out long told) && now - told < 60_000) return;
        _stallMissed[key] = now;
        SystemMessage(text);
    }

    /// <summary>What the booth sold and bought and for how much, told when it closes.</summary>
    private void TellStallTakings()
    {
        _stallMissed.Clear();
        long earned = 0, spent = 0;
        foreach (StallEntry entry in _stall.OrderBy(pair => pair.Key).Select(pair => pair.Value).Where(entry => entry.Done > 0))
        {
            long silver = (long)entry.Done * entry.Price;
            string article = Context.Data.NameOf(entry.Name);
            SystemMessage(entry.Buying ? $"Your booth bought {entry.Done} x {article} for {silver:N0} silver." : $"Your booth sold {entry.Done} x {article} for {silver:N0} silver.");
            if (entry.Buying) spent += silver;
            else earned += silver;
        }
        if (earned > 0 || spent > 0) SystemMessage($"Your booth is closed: {earned:N0} silver earned, {spent:N0} silver spent.");
    }

    /// <summary>What a purchase list may ask for: an article of the bag that a player can hold and hand over.</summary>
    public static bool BoothArticle(ServerContext context, string name)
        => context.Data.Items.Goods.ContainsKey(name)
           && (name == FoundGoods.Wool || ItemCatalog.Text(name, "GoodsType") is not ("Logbook" or "Task" or "Trade Goods"))
           && ItemCatalog.Number(name, "Binding") != 1
           && !context.Data.CashShop.IsBlocked(name);

    /// <summary>"BoothFind &lt;text&gt;": the articles of that name in the player's language, for the purchase list
    /// ("BoothArticles &lt;count&gt; (&lt;key&gt; &lt;tok name&gt; &lt;photo&gt;)..."; count -1: the names are still being made, ask again).</summary>
    public void FindBoothArticles(string text)
    {
        var book = Data.Codex.CodexBook.Of(Context);
        if (book == null || !book.ReadyFor(Text))
        {
            Send(ChatPackets.Script(0, "BoothArticles -1"), "(booth articles: not ready)");
            return;
        }
        if (text.Length > 60) text = text[..60];
        var found = book.Search(text, 60, Text).Groups.Where(group => group.Kind == "item").SelectMany(group => group.Hits)
            .Where(hit => BoothArticle(Context, hit.Id)).Take(12).ToList();
        // articles that share a name (25 names do) tell themselves apart by their kind and level
        string Shown(Data.Codex.CodexHit hit) => hit.Sub.Length > 0 && found.Count(other => other.Name == hit.Name) > 1 ? $"{hit.Name} ({hit.Sub})" : hit.Name;
        // what a Trader pays for a found piece, for the price box: "TraderPays <key> <silver>", ahead of the list; "gear" at the end: any shop pays it
        foreach (var hit in found.Where(article => FoundGoods.Is(article.Id)))
            Send(ChatPackets.Script(0, $"TraderPays {hit.Id} {FoundGoods.PriceOf(hit.Id)}{(FoundGoods.IsGear(hit.Id) ? " gear" : "")}"), "(what a Trader pays)");
        var reply = new System.Text.StringBuilder("BoothArticles ").Append(found.Count);
        foreach (var hit in found) reply.Append(' ').Append(UiPackets.Token(hit.Id)).Append(' ').Append(UiPackets.Token(Shown(hit))).Append(' ').Append(Context.Data.PhotoOf(hit.Id));
        Send(ChatPackets.Script(0, reply.ToString()), "(booth articles)");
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
        => TryTradeStack(entry.BagView, entry.BagSlot, out stock) && stock.Name == entry.Name && stock.Found == (entry.Stock?.Found == true)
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

    /// <summary>What a Trader pays for the pieces of a booth entry (FoundGoods), for buyer and seller to see before the deal. What
    /// a purchase list brings in is found goods: those from a Trader never leave the cabin.</summary>
    private static void ShowTraderPrice(PropertyBag bag, StallEntry entry)
        => FoundGoods.Show(bag, new ItemStack { Name = entry.Name, Found = entry.Buying || entry.Stock?.Found == true });

    private static PropertyBag StallProperties(StallEntry entry, int slot, ItemStack? copy = null)
    {
        PropertyBag bag = ItemProperties(WithQuality(new ItemStack { Name = entry.Name, Photo = entry.Photo, Amount = entry.Amount }, copy), slot, entry.Price);
        ShowTraderPrice(bag, entry);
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
        if (ArticleNames().TryGetValue(wanted, out List<string>? names)) return names.FirstOrDefault(Context.Data.Items.Goods.ContainsKey);
        // the name in the player's language stands for the English one, so both lead to the same article
        return !English && ShownArticles().TryGetValue(SearchText.Plain(wanted), out string? english) && ArticleNames().TryGetValue(english, out names)
            ? names.FirstOrDefault(Context.Data.Items.Goods.ContainsKey) : null;
    }

    /// <summary>The articles' names in the player's language (without spaces, capitals and marks) and their English names.</summary>
    private Dictionary<string, string> ShownArticles()
    {
        lock (ArticleNamesLock)
        {
            if (ShownNames.TryGetValue(Language, out Dictionary<string, string>? known)) return known;
            var shown = new Dictionary<string, string>();
            foreach (string key in Context.Data.Items.Goods.Keys)
                shown.TryAdd(SearchText.Plain(ArticleKey(ArticleShown(key))), ArticleKey(Context.Data.NameOf(key)));
            return ShownNames[Language] = shown;
        }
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
