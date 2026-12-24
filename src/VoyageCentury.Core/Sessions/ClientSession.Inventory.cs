using VoyageCentury.Core.Data;
using VoyageCentury.Core.Logging;
using VoyageCentury.Core.Persistence;
using VoyageCentury.Core.Protocol;
using VoyageCentury.Core.Protocol.Packets;

namespace VoyageCentury.Core.Sessions;

public sealed record ShopEntry(string Name, int Photo, int Cost);

public sealed partial class ClientSession
{
    private readonly Dictionary<int, Dictionary<int, ShopEntry>> _shop = [];
    private bool _inventorySent;
    private bool _handViewOpen;
    private int _handView = ViewId.BagItems;
    private int _handSlot;

    private const int MostAtOnce = 99;
    /// <summary>Provisions and rounds of ammunition in one purchase: a crew eats hundreds, 99 at a time was a chore.</summary>
    private const int SuppliesAtOnce = 10_000;
    private const int EquipmentType = 10;
    private const string CannotAfford = "Sorry, your load or amount of silver coins is not enough to purchase so much goods.";

    public ItemStack? Hand { get; private set; }

    public bool ShopOpen => _shop.Count > 0;

    public Dictionary<int, ItemStack> Items => Character.Items!;

    public Dictionary<int, Dictionary<int, ItemStack>> Bags => Character.Bags!;

    public Dictionary<int, ItemStack> Cargo => Bags[ViewId.Cargo];

    // 0.70 namelist: Stuffs = Article Column, Tools = Item Column. The emulator
    // also uses type 11 for ship parts, so use the catalogue class, not the number alone.
    // task.ini tells players to use seeds from Item, even though several are also crafting materials.
    private static bool IsMaterial(string name) => ItemCatalog.Text(name, "GoodsType") == "Material"
        && !OpenVCO.Bots.Knowledge.Crops070.IsSeed(name);
    private static int StackView(string name) => name == ProvisionItem ? ViewId.ShipArticle
        : IsMaterial(name) ? ViewId.BagArticle : ViewId.BagItems;

    public bool TryBagStack(int view, int slot, [System.Diagnostics.CodeAnalysis.NotNullWhen(true)] out ItemStack? item)
    {
        item = null;
        return view is ViewId.BagItems or ViewId.BagArticle && OwnSlots(view)!.TryGetValue(slot, out item)
            && (view == ViewId.BagItems || IsMaterial(item.Name));
    }

    private bool RoomForStacks(IEnumerable<string> names, int gear = 0)
    {
        List<string> distinct = names.Distinct().ToList();
        // gear takes one Equipment page slot per copy (GearRoom), never the Item page
        gear += distinct.Count(Unstackable);
        foreach (var group in distinct.Where(name => !Unstackable(name)).GroupBy(StackView))
        {
            var slots = OwnSlots(group.Key)!;
            int extra = group.Count(name => !slots.Values.Any(stack => stack.Name == name));
            if (extra > FreeSlotsIn(group.Key)) return false;
        }
        return gear <= GearRoom();
    }

    // Migrate old saves before the initial inventory packets. Preserve the whole
    // stack (including its properties), and leave overflow where it is until space opens.
    private void SortMaterials()
    {
        var articles = Bags[ViewId.BagArticle];
        foreach (var (slot, item) in Items.OrderBy(pair => pair.Key).ToList())
        {
            if (!IsMaterial(item.Name) || item.Pet != null || Unstackable(item.Name)) continue;
            var merge = Economy.ItemQuality.Distinct(item) ? null : articles.Values.FirstOrDefault(other =>
                other.Name == item.Name && other.Pet == null && !Economy.ItemQuality.Distinct(other)
                && other.Amount <= int.MaxValue - item.Amount);
            if (merge != null) merge.Amount += item.Amount;
            else
            {
                int free = FreeSlotIn(ViewId.BagArticle);
                if (free == 0) continue;
                articles[free] = item;
            }
            Items.Remove(slot);
        }
    }

    private Dictionary<int, ItemStack>? OwnSlots(int view) => view switch
    {
        ViewId.BagItems => Items,
        ViewId.BagEquip or ViewId.BagArticle or ViewId.ShipEquip or ViewId.ShipArticle or ViewId.Cargo => Bags[view],
        _ => null,
    };

    /// <summary>The picture a stack shows: its own number, or the catalogue's when it has none or was stored with the number
    /// its kind once shared (every buff article the red potion, every cannon and thrower the plain cannon). Only what is sent
    /// changes, never the stored stack.</summary>
    private static int PictureOf(ItemStack item)
    {
        int shared = ItemCatalog.Text(item.Name, "GoodsType") is "Cannon" or "Hook" ? SeaWeapons.ThrowerPhoto : GeneratedContent.BuffArticlePhoto;
        return item.Photo != 0 && item.Photo != shared ? item.Photo
            : ItemCatalog.PictureOf(item.Name) is not 0 and var picture ? picture : item.Photo;
    }

    /// <remarks>Every item view of every window goes through here (bags, warehouse, stall, auction, trade, parcels). A stack
    /// stored without its picture number takes it from the catalogue; the clients draw a plain disc for picture 0.</remarks>
    public static PropertyBag ItemProperties(ItemStack item, int slot, int? cost = null)
    {
        var bag = new PropertyBag
        {
            ["Name"] = item.Name,
            ["Index"] = slot,
            ["Amount"] = item.Amount,
            ["Photo"] = PictureOf(item),
            ["Kind"] = 1,
            ["ItemType"] = 1,
        };
        if (cost == null) ApplyLetterPaper(bag, item.Name);
        if (cost == null && item.Cost > 0) bag["Cost"] = item.Cost;
        if (cost != null)
        {
            bag["Cost"] = cost.Value;
            bag["ShowPrice"] = cost.Value;
        }
        ItemCatalog.Extend(bag, item.Name);
        // This copy's own DFG (the catalogue gives DFGMax as DFG, the state of a new one).
        // A crafted copy's bonus shows on top of the catalogue value (the tooltip reads the same property).
        if (item.Bonus != null)
            foreach ((string stat, int points) in item.Bonus)
                bag[stat] = ItemCatalog.Number(item.Name, stat) + points;
        if ((item.Wear > 0 || item.MaxLoss > 0) && ItemCatalog.Number(item.Name, "DFGMax") > 0)
        {
            bag["DFG"] = Durability(item);
            if (item.MaxLoss > 0) bag["DFGMax"] = MaxDurability(item);
        }
        return bag;
    }

    public void SetMoney(long amount)
    {
        Character.Money = (int)Math.Clamp(amount, 0, Rule.Economy.SilverCap);
        SetProperty("Money", Character.Money);
    }

    public bool TradeGoods(string name) => ItemCatalog.Number(name, "ItemType") == SeaPackets.ItemTypeGoods;

    public bool EloquentFor(string name)
        => SkillLevel("SKILL_SPEECHCRAFT") >= 10 * Math.Max(1, ItemCatalog.Number(name, "Level", 1)) - 4;

    public int ShopPrice(string name)
    {
        int price = TradeGoods(name) ? MarketBuyPrice(name) : Context.Data.ShopPriceOf(name);
        int discount = DiscountPercent(name);
        if (discount > 0) price = Math.Max(1, price * (100 - discount) / 100);
        return price;
    }

    /// <summary>
    /// The trader's discount on a trade good, in percent (0 = none). The 0.70 client's dlgBourse.c (UILogic_Main.dll
    /// 0x1003ab60) grants it when 10 x the goods' Level &lt; Eloquence (SKILL_SPEECHCRAFT) + 5 and writes numtostring.ini
    /// [DlgBuyBale] 7 "10% Discount" in green on the goods cell, so 0.70 knows only 10 % (EconomyRules.TradeDiscountPercent).
    /// EconomyRules.TradeDiscountByGood may give single goods another size [OpenVCO; empty by default]. Sent per shelf slot
    /// in GoodsDiscount.
    /// </summary>
    public int DiscountPercent(string name)
    {
        if (!TradeGoods(name) || !EloquentFor(name)) return 0;
        EconomyRules rules = Rule.Economy;
        int percent = rules.TradeDiscountByGood.TryGetValue(name, out int own) ? own : rules.TradeDiscountPercent;
        return Math.Clamp(percent, 0, 90);
    }

    /// <summary>The trader's bonus on a trade good sold by an eloquent captain (same 0.70 test as the discount; the 0.70
    /// client marks such cabin cells with numtostring.ini [DlgBuyBale] 8 in green).</summary>
    public int SaleBonusPercent(string name) => TradeGoods(name) && EloquentFor(name) ? Rule.Economy.TradeBonusPercent : 0;

    public int SalePrice(string name)
    {
        EconomyRules rules = Rule.Economy;
        int basePrice = Context.Data.PriceOf(name);
        bool onShelf = _shop.Values.Any(shelf => shelf.Values.Any(entry => entry.Name == name));
        if (!TradeGoods(name) || (onShelf && CurrentMarket == null))
            return Math.Max(1, basePrice * rules.SellBackPercent / 100);
        // Port market: local sell-back where the good is produced, a distance premium elsewhere (ClientSession.Gameplay.cs).
        long price = CurrentMarket != null ? MarketSellPrice(name) : basePrice;
        price = price * (100 + SaleBonusPercent(name)) / 100;
        price = Math.Min(price, (long)basePrice * rules.TradePriceCapFactor);
        return (int)Math.Max(1, price * (100 - rules.TradeTaxPercent) / 100);
    }

    /// <summary>Puts a copy of an article on the cursor (null empties it). <paramref name="fromView"/> / <paramref name="fromSlot"/>
    /// name the bag slot it was picked from, so "HandTo a" wears that very article (WearHeld).</summary>
    public void SetHand(ItemStack? item, int fromView = ViewId.BagItems, int fromSlot = 0)
    {
        if (Hand != null) Send(ViewPackets.RemoveItem(ViewId.Hand, 1), "(hand empty)");
        Hand = item;
        _handView = fromView;
        _handSlot = item == null ? 0 : fromSlot;
        if (item == null) return;
        if (!_handViewOpen)
        {
            _handViewOpen = true;
            Send(ViewPackets.Create(ViewId.Hand, 1), "(hand view)");
        }
        PropertyBag inHand = ItemProperties(item, 1);
        inHand["ItemSrcVID"] = fromView;
        Send(ViewPackets.AddItem(ViewId.Hand, 1, inHand), "(item in hand)");
    }

    /// <summary>
    /// Provisions shelves (view 24) are served in the ordinary shop window: the beta opens "Sell/Buy" (DlgBuyGoods: equipment
    /// 15, material 23, items 17) for those views but binds no window to 24, so a provisions-only shelf opened nothing. The
    /// stock goes on the item tab and the other two tabs are sent empty so no stale shelf shows through.
    /// </summary>
    public static Dictionary<int, List<string>> ShopWindowStock(Dictionary<int, List<string>> stock)
    {
        if (!stock.TryGetValue(ViewId.Provision, out List<string>? provisions)) return stock;
        var shelves = stock.Where(pair => pair.Key != ViewId.Provision).ToDictionary(pair => pair.Key, pair => pair.Value.ToList());
        foreach (int view in new[] { ViewId.ShopEquip, ViewId.ShopMaterial, ViewId.ShopItem }) shelves.TryAdd(view, []);
        shelves[ViewId.ShopItem].AddRange(provisions.Where(name => !shelves[ViewId.ShopItem].Contains(name)));
        return shelves;
    }

    public void OpenShop(Dictionary<int, List<string>> stock)
    {
        stock = ShopWindowStock(stock);
        CloseShop();
        CloseWarehouse();
        SetHand(null);
        if (stock.ContainsKey(ViewId.TradeGoods) && !DrawsItemModels) StowTradeGoods();
        foreach ((int view, List<string> goods) in stock)
        {
            bool bourse = view == ViewId.TradeGoods;
            // a shelf of more than 18 articles (BBO live: the Beirut smith's 24 materials) gets a larger view; the client's
            // shop grid pages it with the template scrollbar (OpenVCO2007Client ShopPanel)
            int capacity = bourse ? ViewId.CargoSlots : Math.Max(ViewId.ShopSlots, goods.Count);
            var shelf = new Dictionary<int, ShopEntry>();
            _shop[view] = shelf;
            Send(ViewPackets.Create(view, capacity), "(shop shelf)");
            for (int i = 0; i < Math.Min(goods.Count, capacity); i++)
            {
                var entry = new ShopEntry(goods[i], Context.Data.PhotoOf(goods[i]), ShopPrice(goods[i]));
                shelf[i + 1] = entry;
                var item = new ItemStack { Name = entry.Name, Photo = entry.Photo, Amount = 1 };
                Send(ViewPackets.AddItem(view, i + 1, ItemProperties(item, i + 1, entry.Cost)), "(shop item)");
            }
            if (bourse) SendGoodsInfo(shelf);
        }
        PriceOwnItems();
    }

    public void CloseShop()
    {
        foreach (int view in _shop.Keys) Send(ViewPackets.Delete(view), "(close shop shelf)");
        _shop.Clear();
    }

    private void SendGoodsInfo(Dictionary<int, ShopEntry> shelf)
    {
        // One price per goods slot. The beta shows 0 as an empty Buy Price/Price, so every slot gets its price; goods above
        // the trading skill are refused when bought ("Purchasing Skill Level insufficient ...", see MostBuyable).
        IEnumerable<string> marks = shelf.OrderBy(pair => pair.Key)
            .Select(pair => Math.Max(1, Context.Data.PriceOf(pair.Value.Name)).ToString());
        Send(UiPackets.Custom($"GoodsInfo {Rule.Economy.TradeTaxPercent} {string.Join(' ', marks)}"), "(goods info)");
        // [OpenVCO] the discount per goods slot and the sale bonus per cabin slot, for the green cell marks (the 0.70 client
        // works them out itself from Eloquence and the goods' Level; a separate command so GoodsInfo stays as it was)
        IEnumerable<string> discounts = shelf.OrderBy(pair => pair.Key).Select(pair => DiscountPercent(pair.Value.Name).ToString());
        IEnumerable<string> bonuses = Enumerable.Range(1, ViewId.CargoSlots)
            .Select(slot => (Cargo.TryGetValue(slot, out ItemStack? stack) ? SaleBonusPercent(stack.Name) : 0).ToString());
        Send(UiPackets.Custom($"GoodsDiscount {string.Join(' ', discounts)} / {string.Join(' ', bonuses)}"), "(goods discount)");
    }

    /// <summary>
    /// After a purchase or a sale at the port market: the trader's prices move with the market pressure (and a profitable
    /// sale may raise Eloquence past a discount level), so the shelf's prices, GoodsInfo / GoodsDiscount and the cabin's
    /// sale prices are sent again.
    /// </summary>
    private void RepriceMarket()
    {
        if (!_shop.TryGetValue(ViewId.TradeGoods, out Dictionary<int, ShopEntry>? shelf)) return;
        foreach ((int slot, ShopEntry entry) in shelf.OrderBy(pair => pair.Key).ToList())
        {
            int cost = ShopPrice(entry.Name);
            if (cost == entry.Cost) continue;
            shelf[slot] = entry with { Cost = cost };
            Send(ViewPackets.UpdateItem(ViewId.TradeGoods, slot, new PropertyBag { ["Cost"] = cost, ["ShowPrice"] = cost }), "(market price)");
        }
        foreach (int slot in Cargo.Keys.Order().ToList()) PriceOwnItem(ViewId.Cargo, slot);
        foreach (int slot in Items.Where(pair => TradeGoods(pair.Value.Name)).Select(pair => pair.Key).Order().ToList()) PriceOwnItem(ViewId.BagItems, slot);
        SendGoodsInfo(shelf);
    }

    private bool MayTrade(string name) => TradeRules.MayPurchase(name, UniqueSkillLevel("US_TRADE"));

    private bool Sellable(string name) => TradeGoods(name) == _shop.ContainsKey(ViewId.TradeGoods);

    private void PriceOwnItems()
    {
        foreach (int view in new[] { ViewId.BagEquip, ViewId.BagArticle, ViewId.BagItems, ViewId.Cargo })
        {
            foreach (int slot in OwnSlots(view)!.Keys.Order().ToList()) PriceOwnItem(view, slot);
        }
    }

    private void PriceOwnItem(int view, int slot)
    {
        if (!ShopOpen || OwnSlots(view) is not { } slots || !slots.TryGetValue(slot, out ItemStack? item)) return;
        var prices = new PropertyBag { ["ShowPrice"] = Sellable(item.Name) ? SalePrice(item.Name) : 0 };
        if (view == ViewId.Cargo) prices["Cost"] = item.Cost;
        Send(ViewPackets.UpdateItem(view, slot, prices), "(sale price)");
    }

    /// <summary>The 0.70 client sells to a Trader from the cabin cells of its window only, so its goods in the bag (gathered,
    /// looted, quest goods) go into the cabin when that window opens; without a cost they may come out again
    /// (TakeFromCabin). OpenVCO sells them from the bag.</summary>
    private void StowTradeGoods()
    {
        foreach ((int slot, ItemStack item) in Items.Where(pair => TradeGoods(pair.Value.Name)).OrderBy(pair => pair.Key).ToList())
        {
            int target = CabinSlotFor(item.Name, item.Cost > 0);
            if (target == 0) continue;
            Items.Remove(slot);
            if (Cargo.TryGetValue(target, out ItemStack? stack))
            {
                stack.Cost = MixedCost(stack.Cost, stack.Amount, item.Cost, item.Amount);
                stack.Amount += item.Amount;
            }
            else
            {
                Cargo[target] = item;
            }
            if (!_inventorySent) continue;
            Send(ViewPackets.RemoveItem(ViewId.BagItems, slot), "(goods to the cabin)");
            if (stack == null) Send(ViewPackets.AddItem(ViewId.Cargo, target, ItemProperties(item, target)), "(goods to the cabin)");
            else Send(ViewPackets.UpdateItem(ViewId.Cargo, target, new PropertyBag { ["Amount"] = stack.Amount, ["Cost"] = stack.Cost }), "(goods to the cabin)");
        }
    }

    /// <summary>Bag tabs whose articles count as carried (worn gear does not): the item tab, the equipment and article tabs
    /// (where gear from rewards, loot, mail and shops goes, see ReceiveGear) and the cabin.</summary>
    private static readonly int[] CarriedViews = [ViewId.BagItems, ViewId.BagEquip, ViewId.BagArticle, ViewId.ShipEquip, ViewId.ShipArticle, ViewId.Cargo];

    // Called before any inventory packets are sent. Old saves and the original starter
    // list put provisions beside potions. Move the actual stack, preserving its quantity.
    internal static void StowProvisions(CharacterRecord record)
    {
        var supply = record.Bags![ViewId.ShipArticle];
        foreach (var source in new[] { record.Items!, record.Bags[ViewId.BagArticle], record.Bags[ViewId.Cargo] })
        {
            foreach (var (slot, item) in source.Where(p => p.Value.Name == ProvisionItem).ToList())
            {
                var stack = supply.Values.FirstOrDefault(s => s.Name == ProvisionItem && s.Amount <= int.MaxValue - item.Amount);
                if (stack != null) stack.Amount += item.Amount;
                else
                {
                    int target = FreeSlot(supply, BagSpace.ShipCapacity(record));
                    if (target == 0) continue;
                    supply[target] = item;
                }
                source.Remove(slot);
            }
        }
    }

    private int ProvisionsAboard => Character.Bags?.GetValueOrDefault(ViewId.ShipArticle)?.Values
        .Where(s => s.Name == ProvisionItem).Sum(s => s.Amount) ?? 0;

    public int Owned(string name)
        => CarriedViews.SelectMany(view => OwnSlots(view)!.Values).Where(stack => stack.Name == name).Sum(stack => stack.Amount);

    public void TakeOwned(string name, int count, string note)
    {
        foreach (int view in CarriedViews)
        {
            foreach (int slot in OwnSlots(view)!.Where(pair => pair.Value.Name == name).Select(pair => pair.Key).Order().ToList())
            {
                if (count <= 0) return;
                int taken = Math.Min(count, OwnSlots(view)![slot].Amount);
                TakeFrom(view, slot, taken, note);
                count -= taken;
            }
        }
    }

    /// <summary>True for articles that go into an equipment slot (weapons, tools, clothes, hats): the equipment item type,
    /// a gear kind or a WearProp.</summary>
    public static bool Wearable(string name)
        => ItemCatalog.Number(name, "ItemType") == EquipmentType || GearClass(name) != 0 || ItemCatalog.Text(name, "WearProp").Length > 0;

    /// <summary>
    /// 0.70 gear never stacks: each weapon, outfit, hat, tool or ring is its own article with its own durability, and new
    /// copies go to the equipment tab, as the shop always did for ItemType 10 (one per slot). Rewards, loot, mail and trades
    /// used to merge a second sword into "2 x" in the item tab, which then could not be worn ("Split the stack ..."), with no
    /// way to split it.
    /// </summary>
    public static bool Unstackable(string name) => Wearable(name);

    /// <summary>
    /// 0.70's words for a bag page without room (client string table OTHER 7, the auto-pickup notice "Your package doesn't
    /// have enough space. Pick the item up after clearing your package or changing auto pickup settings.", first sentence).
    /// </summary>
    public const string PackageFull = "Your package doesn't have enough space.";

    /// <summary>Single slots open for gear: the bag's Equipment page only. 0.70 keeps each article on its own page (its
    /// auto-pickup counts the free slots "in its bag tab", docs/autoplay-070.md); a full Equipment page refuses gear rather
    /// than spilling it onto the Item page (Supremus rc10: crafted clothes landed on the Item page).</summary>
    private int GearRoom() => FreeSlotsIn(ViewId.BagEquip);

    /// <summary>Puts <paramref name="amount"/> copies of a gear article on the Equipment page, one per slot. All or nothing:
    /// false (and nothing placed) when the copies do not all fit.</summary>
    private bool ReceiveGear(string name, int photo, int amount, string note, ItemStack? quality = null)
    {
        if (amount < 1 || GearRoom() < amount) return false;
        for (int i = 0; i < amount; i++)
        {
            const int view = ViewId.BagEquip;
            Dictionary<int, ItemStack> slots = Bags[view];
            int slot = FreeSlotIn(view);
            slots[slot] = WithQuality(new ItemStack { Name = name, Photo = photo, Amount = 1 }, quality);
            Send(ViewPackets.AddItem(view, slot, ItemProperties(slots[slot], slot)), note);
            PriceOwnItem(view, slot);
        }
        return true;
    }

    /// <summary>
    /// Saves from before gear stopped stacking can hold "2 x Pig Iron Cutlass" in one slot: on load every copy beyond the first
    /// moves to a free slot of the equipment tab, then the item tab, else to the warehouse (as CompactBags does with overflow).
    /// A stack on the doll keeps one worn copy.
    /// </summary>
    private void SplitGearStacks()
    {
        foreach (int view in new[] { ViewId.Equipped, ViewId.BagEquip, ViewId.BagArticle, ViewId.BagItems })
        {
            foreach (ItemStack stack in GearSlots(view).Values.Where(stack => stack.Amount > 1 && Unstackable(stack.Name)).ToList())
            {
                int extra = stack.Amount - 1;
                stack.Amount = 1;
                for (int i = 0; i < extra; i++)
                {
                    var copy = new ItemStack { Name = stack.Name, Photo = stack.Photo, Amount = 1, Cost = stack.Cost };
                    Dictionary<int, ItemStack> target = FreeSlotIn(ViewId.BagEquip) != 0 ? Bags[ViewId.BagEquip] : Items;
                    int free = FreeSlot(target, BagCapacity);
                    if (free != 0)
                    {
                        target[free] = copy;
                        continue;
                    }
                    WarehouseStore(copy, anySlot: true);
                    _overflowStored++;
                }
                Log.Info(Tag, $"{Name}: split a stack of {extra + 1} x {stack.Name} into single articles");
            }
        }
    }

    /// <summary>Right-click on gear: wears it (from the equipment tab, or from the article/item tabs where loot, mail, trades
    /// and quest rewards put it) or takes it off (from the equipped view back to the equipment tab).</summary>
    public bool MoveGear(int view, int index)
    {
        if (view is not (ViewId.BagEquip or ViewId.Equipped or ViewId.BagItems or ViewId.BagArticle)) return false;
        Dictionary<int, ItemStack> source = GearSlots(view);
        if (!source.TryGetValue(index, out ItemStack? item)) return false;
        if (view is ViewId.BagItems or ViewId.BagArticle && !Wearable(item.Name)) return false;
        int target = view == ViewId.Equipped ? ViewId.BagEquip : ViewId.Equipped;
        if (target == ViewId.Equipped && item.Amount > 1)
        {
            SystemMessage("Split the stack before wearing one.", SystemMessageKind.Prompt);
            return true;
        }
        int free;
        if (target == ViewId.Equipped)
        {
            if (!MayWear(item.Name)) return true;
            int gear = GearClass(item.Name);
            if (AccessorySlots(item.Name) is { } cells)
            {
                // a ring takes a free ring cell, else swaps with the first; a necklace its own cell
                free = cells.FirstOrDefault(cell => !Bags[target].ContainsKey(cell));
                if (free == 0) free = cells[0];
            }
            else
            {
                free = gear != 0 ? Bags[target].FirstOrDefault(pair => GearClass(pair.Value.Name) == gear).Key : 0;
                if (free == 0) free = gear != 0 && !Bags[target].ContainsKey(gear) ? gear : FreeGearSlot(Bags[target]);
            }
        }
        else
        {
            free = FreeSlotIn(target);
            if (free == 0 && FreeSlotIn(ViewId.BagItems) is int spare and > 0)
            {
                target = ViewId.BagItems;
                free = spare;
            }
        }
        if (free == 0)
        {
            // Every ring / tool cell taken, or nowhere to put the article taken off: say so instead of doing nothing [server text].
            SystemMessage(target == ViewId.Equipped ? "There is no free equipment slot for this article." : "Your bag is full.", SystemMessageKind.Prompt);
            return true;
        }
        source.Remove(index);
        Send(ViewPackets.RemoveItem(view, index), "(move gear)");
        if (GearSlots(target).Remove(free, out ItemStack? replaced))
        {
            Send(ViewPackets.RemoveItem(target, free), "(swap gear)");
            source[index] = replaced;
            Send(ViewPackets.AddItem(view, index, ItemProperties(replaced, index)), "(swap gear)");
            RefreshDurability(view, index);
        }
        GearSlots(target)[free] = item;
        Send(ViewPackets.AddItem(target, free, ItemProperties(item, free)), "(move gear)");
        RefreshDurability(target, free);
        RefreshAppearance();
        RefreshStats();
        RefreshActionSet();
        Save();
        Log.Info(Tag, $"{Name} {(target == ViewId.Equipped ? "wears" : "takes off")} {item.Name}");
        return true;
    }

    private Dictionary<int, ItemStack> GearSlots(int view) => view == ViewId.Equipped ? Bags[ViewId.Equipped] : OwnSlots(view)!;

    /// <summary>"HandTo a": wear the article held on the cursor: the very copy picked up (its bag slot), so a worn spare is
    /// not equipped in its place; only when that slot no longer holds it, the first copy with the name.</summary>
    public bool WearHeld()
    {
        if (Hand == null) return false;
        string name = Hand.Name;
        (int fromView, int fromSlot) = (_handView, _handSlot);
        SetHand(null);
        if (fromSlot != 0 && OwnSlots(fromView) is { } picked && picked.TryGetValue(fromSlot, out ItemStack? held) && held.Name == name)
            return MoveGear(fromView, fromSlot);
        foreach (int view in new[] { ViewId.BagEquip, ViewId.BagArticle, ViewId.BagItems })
        {
            int slot = GearSlots(view).Where(pair => pair.Value.Name == name).Select(pair => pair.Key).DefaultIfEmpty(0).Min();
            if (slot != 0) return MoveGear(view, slot);
        }
        return false;
    }

    public bool MayWear(string name)
    {
        // SHIP-06: ship equipment (nets, rams, hooks) goes into the ship's cells, never onto the paperdoll
        if (IsShipEquipment(name))
        {
            SystemMessage("This is ship equipment: fit it to your ship in port (right-click it, or drop it on the Ship Property cells).", SystemMessageKind.Prompt);
            return false;
        }
        if (name == ExpeditionRules.Compass && ActiveShip.LevelMove < 91)
        {
            SystemMessage("Golden Compasses require ship Maneuverability 91.", SystemMessageKind.Prompt);
            return false;
        }
        // Male / female cuts (ItemSex: NeedSex from the English name) [server text; the 0.70 client has no such message].
        if (ItemCatalog.NeedSex(name) is int sex && !ItemSex.Fits(sex, IsFemale))
        {
            SystemMessage(sex == ItemSex.Female ? "This article is for female characters only." : "This article is for male characters only.", SystemMessageKind.Prompt);
            return false;
        }
        string skill = ItemCatalog.Find(name) is { } properties && properties.TryGetValue("NeedSkill", out object? needed) ? needed as string ?? "" : "";
        int level = ItemCatalog.Number(name, "NeedSkillLevel");
        if (skill.Length > 0 && SkillLevel(skill) < Math.Max(1, level))
        {
            // Name the skill: "the skill this article asks for" left QA guessing SKILL_GUN / SKILL_MUSKET for the guns (SKILL_SHOT).
            SystemMessage($"Skill requirement not met: you need {Context.Data.NameOf(skill)} Level {Math.Max(1, level)}.", SystemMessageKind.Prompt);
            return false;
        }
        string any = ItemCatalog.Find(name) is { } other && other.TryGetValue("NeedAnySkill", out object? list) ? list as string ?? "" : "";
        int anyLevel = ItemCatalog.Number(name, "NeedAnySkillLevel");
        if (any.Length > 0 && !any.Split(',').Any(key => SkillLevel(key) >= Math.Max(1, anyLevel)))
        {
            SystemMessage($"Skill requirement not met: one of the skills this article asks for must reach Level {anyLevel}.", SystemMessageKind.Prompt);
            return false;
        }
        int rank = ItemCatalog.Number(name, "NeedRank");
        if (rank > Character.Rank)
        {
            SystemMessage("Your noble title is not high enough to use this article.", SystemMessageKind.Prompt);
            return false;
        }
        return true;
    }

    /// <summary>Gear class, which picks the equipped slot: 1 the weapon hand (weapons, and gathering tools, which 0.70 holds
    /// there: "Weapons or Tools Equipped Here", tooltip Other_00000326 [RE]), 2 clothes, 3 hat, 0 anything else.</summary>
    private static int GearClass(string name) => ItemCatalog.Number(name, "Kind") switch
    {
        >= 5 and <= 8 => 1,
        _ when GatheringTool(name) || CraftTool(name) => 1,
        3 => 2,
        4 => 3,
        _ => 0,
    };

    private static int FreeGearSlot(Dictionary<int, ItemStack> worn)
    {
        for (int slot = 4; slot <= ViewId.EquippedSlots; slot++)
        {
            if (!worn.ContainsKey(slot) && !AccessoryCell(slot)) return slot;
        }
        return 0;
    }

    /// <summary>The two ring cells of the paperdoll (0.70 interface_main.ini [Role]: RoleEquip4 / RoleEquip5 "RING").</summary>
    public static readonly int[] RingSlots = [5, 6];

    /// <summary>The necklace cell (RoleEquip6 "NECKLACE").</summary>
    public static readonly int[] NecklaceSlots = [7];

    /// <summary>
    /// The paperdoll cells an accessory goes to by its WearProp, null for other articles. Soldier96 2026-12-18 ITEM-02: a ring
    /// took the first free cell from 4 (the right-hand middle one) and both ring cells stayed empty.
    /// </summary>
    public static int[]? AccessorySlots(string name) => ItemCatalog.Text(name, "WearProp") switch
    {
        "Ring" => RingSlots,
        "Necklace" => NecklaceSlots,
        _ => null,
    };

    private static bool AccessoryCell(int slot) => RingSlots.Contains(slot) || NecklaceSlots.Contains(slot);

    /// <summary>Rings and necklaces older saves wore in another cell move to their own cell, or into the bag when it is taken.</summary>
    private void RehomeWornAccessories()
    {
        if (!Bags.TryGetValue(ViewId.Equipped, out Dictionary<int, ItemStack>? worn)) return;
        foreach ((int slot, ItemStack item) in worn.ToList())
        {
            if (AccessorySlots(item.Name) is not { } cells || cells.Contains(slot)) continue;
            worn.Remove(slot);
            int cell = cells.FirstOrDefault(c => !worn.ContainsKey(c));
            if (cell != 0)
            {
                worn[cell] = item;
                continue;
            }
            Dictionary<int, ItemStack> bag = Bags[ViewId.BagEquip];
            int free = FreeSlot(bag, BagCapacity);
            if (free == 0) { bag = Items; free = FreeSlot(bag, BagCapacity); }
            if (free == 0) { worn[slot] = item; continue; }
            bag[free] = item;
        }
    }

    /// <summary>Low-level, Secondary and High-Level Antidote: cure the poison debuffs (ZhongDu, blood poisoning).</summary>
    private static readonly HashSet<string> Antidotes = ["IDName00003655", "IDName00004325", "IDName00003659"];

    public bool UseItem(int index)
    {
        if (!Items.TryGetValue(index, out ItemStack? item)) return false;
        if (item.Name == ProvisionItem) return true;
        if (TryUseSlotUnlock(ViewId.BagItems, index)) return true;
        // whistles, capture food, kits, pet medicine, pet skill books, pet bags and gear (ClientSession.PetTaming.cs)
        if (ReadDiscoveryChart(item.Name)) return true;
        if (UseCrewKit(index, item.Name)) return true;
        if (TryUsePetItem(index, item)) return true;
        if (TryUseProtectingFlag(index, item)) return true;
        if (TryLayMine(index, item)) return true;
        if (TryUseBuffItem(index, item)) return true;
        if (TryPlantSeed(index, item)) return true;
        if (TryLearnDrawing(index, item)) return true;
        if (TryViewTreasureMap(item)) return true;
        if (TryUseTreasureItem(item)) return true;
        if (Antidotes.Contains(item.Name) && !ItemCooling(item.Name))
        {
            int cured = Context.Data.Buffs.ByKey.Values.Where(b => b.Has("Poison")).Count(b => RemoveBuff(b.Key));
            SystemMessage(cured > 0 ? "The antidote cures the poison." : "You are not poisoned.");
            if (cured == 0) return true;
            StartItemCooling(item.Name);
            TakeFromBag(index, 1, "(antidote used)");
            // Poisoning (US_TOXIC): the antidote goes on working a while (ClientSession.ProfessionStunts).
            StartAntidoteWard();
            Save();
            return true;
        }
        int heal = Context.Data.HealOf(item.Name);
        int refresh = Context.Data.SpOf(item.Name);
        if (heal > 0 && Hp >= MaxHp && (refresh <= 0 || Sp >= MaxSp))
        {
            SystemMessage("You are already at full health.");
            return true;
        }
        if (heal <= 0 && refresh > 0 && Sp >= MaxSp)
        {
            SystemMessage("Your SP is already full.");
            return true;
        }
        // Nothing to drink or eat: a right-click on a material, a quest article or a part keeps it (the 0.70 client says so
        // and does nothing; the article used to be taken from the bag as if used up).
        if (heal <= 0 && refresh <= 0)
        {
            SystemMessage("This article cannot be used directly.");
            return true;
        }
        if (ItemCooling(item.Name)) return true;
        if (Context.Data.InstantOf(item.Name))
        {
            int before = Hp, spBefore = Sp;
            if (heal > 0) SetHp(Hp + heal);
            if (refresh > 0) SetSp(Sp + refresh);
            if (Hp > before) ShowHeal(Hp - before);
            if (Sp > spBefore) ShowHeal(Sp - spBefore, sp: true);
        }
        else
        {
            if (heal > 0)
            {
                _healPool += LastingPotion(heal);
                SetKnownProperty("HealCondition", 1);
            }
            if (refresh > 0)
            {
                _spPool += LastingPotion(refresh);
                SetKnownProperty("FreshCondition", 1);
            }
        }
        StartItemCooling(item.Name);
        TakeFromBag(index, 1, "(item used)");
        Save();
        Log.Info(Tag, $"{Name} uses {item.Name} (slot {index})");
        return true;
    }

    public bool AskToBuy(int view, int index)
    {
        if (!_shop.TryGetValue(view, out Dictionary<int, ShopEntry>? shelf) || !shelf.TryGetValue(index, out ShopEntry? entry))
            return false;
        SetHand(null);
        int most = MostBuyable(entry);
        if (most > 0) Send(UiPackets.Custom($"BuyInfo {view} {index} {entry.Cost} {most}"), "(buy offer)");
        return true;
    }

    private int MostBuyable(ShopEntry entry)
    {
        if (TradeGoods(entry.Name) && !MayTrade(entry.Name))
        {
            SystemMessage("Purchasing Skill Level insufficient, cannot Purchase the Goods!", SystemMessageKind.Prompt);
            return 0;
        }
        int room = RoomFor(entry.Name);
        long most = Math.Min(room, entry.Cost > 0 ? Money / entry.Cost : room);
        if (most <= 0) SystemMessage(entry.Name != ProvisionItem ? PurchaseRefusal(entry, 1)
            : room <= 0 ? $"Your ship's hold is full: load {ShipLoad}/{ShipLoadMax}." : "You do not have enough silver.", SystemMessageKind.Prompt);
        return (int)Math.Max(0, most);
    }

    /// <summary>Why so many cannot be bought: the ship's load with its numbers when the silver is there, else the client's own words.</summary>
    private string PurchaseRefusal(ShopEntry entry, int count)
        => Money >= (long)entry.Cost * count && HoldRefusal(entry.Name, count) is { } full ? full : CannotAfford;

    /// <summary>What a trader's buy offer for these goods would allow, without the refusal messages (0: refused, as
    /// MostBuyable; ignores the purse).</summary>
    public int TradeGoodsOffer(string goods) => TradeGoods(goods) && !MayTrade(goods) ? 0 : RoomFor(goods);

    private int RoomFor(string name)
    {
        // provisions are loaded aboard: they count toward the ship's load like the cargo (Soldier96 rc6 SHIP-04)
        if (name == ProvisionItem)
        {
            if (!HasRoomFor(name)) return 0;
            float each = ItemCatalog.Weight(name);
            return each <= 0 ? SuppliesAtOnce : (int)Math.Clamp((ShipLoadMax - ShipLoad) / each, 0, SuppliesAtOnce);
        }
        if (TradeGoods(name))
        {
            if (!Cargo.Values.Any(stack => stack.Name == name) && FreeSlot(Cargo, ViewId.CargoSlots) == 0) return 0;
            return TradeRules.UnitsByWeight(name, ShipLoadMax - ShipLoad, MostAtOnce);
        }
        if (Unstackable(name)) return GearRoom();
        return HasRoomFor(name) ? MostAtOnce : 0;
    }

    public bool BuyFromShop(int view, int index, int count)
    {
        if (!_shop.TryGetValue(view, out Dictionary<int, ShopEntry>? shelf) || !shelf.TryGetValue(index, out ShopEntry? entry))
            return false;
        if (count < 1)
        {
            SystemMessage("At least choose one to purchase.", SystemMessageKind.Prompt);
            return true;
        }
        // ship articles on an NPC's own shelf (the Athens Shipyard Boss's "Trade" shop, view 18) are bought as at the
        // shipyard: cannons mounted, ammunition into the magazine, arms and fittings onto the ship, never into the bag
        if (YardViewFor(entry.Name) is int yardView) return BuyAsAtShipyard(yardView, entry.Name, count);
        int most = MostBuyable(entry);
        if (most <= 0) return true;
        if (count > most)
        {
            SystemMessage(PurchaseRefusal(entry, count), SystemMessageKind.Prompt);
            return true;
        }
        if (TradeGoods(entry.Name))
        {
            AddBought(ViewId.Cargo, ViewId.CargoSlots, entry, count, entry.Cost);
        }
        else if (Unstackable(entry.Name))
        {
            ReceiveGear(entry.Name, entry.Photo, count, "(bought gear)");
        }
        else
        {
            AddBought(StackView(entry.Name), Capacity(StackView(entry.Name)), entry, count, 0);
            if (entry.Name == ProvisionItem) RefreshSupplies();
        }
        long price = (long)entry.Cost * count;
        SetMoney(Money - price);
        SiegeDirectory.Of(Context).CollectTax(this, price);
        ColonyDirectory.Of(Context).CollectTax(this, price);
        MarketTraded(entry.Name, count, sold: false);
        if (TradeGoods(entry.Name)) RepriceMarket();
        RefreshLoad();
        Save();
        Log.Info(Tag, $"{Name} buys {count} x {entry.Name} for {price}");
        return true;
    }

    private void AddBought(int view, int capacity, ShopEntry entry, int count, int cost)
    {
        Dictionary<int, ItemStack> slots = OwnSlots(view)!;
        int slot = view == ViewId.Cargo ? CabinSlotFor(entry.Name, bought: cost > 0)
            : slots.FirstOrDefault(pair => pair.Value.Name == entry.Name && pair.Value.Pet == null).Key;
        if (slot == 0 || !slots.ContainsKey(slot))
        {
            if (slot == 0) slot = FreeSlot(slots, capacity);
            slots[slot] = new ItemStack { Name = entry.Name, Photo = entry.Photo, Amount = count, Cost = cost };
            Send(ViewPackets.AddItem(view, slot, ItemProperties(slots[slot], slot)), "(bought item)");
        }
        else
        {
            ItemStack stack = slots[slot];
            if (cost > 0) stack.Cost = MixedCost(stack.Cost, stack.Amount, cost, count);
            stack.Amount += count;
            Send(ViewPackets.UpdateItem(view, slot, new PropertyBag { ["Amount"] = stack.Amount }), "(bought item)");
        }
        PriceOwnItem(view, slot);
    }

    // Only a completed sale earns a receipt. Report the actual wallet change after
    // the silver cap, not the asking price, profit or a client-side estimate.
    private void CreditSale(long proceeds, int quantity, string? buyer = null)
    {
        int before = Money;
        SetMoney(before + proceeds);
        int received = Money - before;
        if (received <= 0) return;
        string amount = received.ToString("N0", System.Globalization.CultureInfo.InvariantCulture);
        string coins = received == 1 ? "silver coin" : "silver coins";
        string sale = string.IsNullOrEmpty(buyer) ? "" : $" Sold {quantity} to {buyer}.";
        SystemMessage($"+{amount} {coins}.{sale}", SystemMessageKind.SaleGain);
    }

    public bool SellToShop(int shopView, int view, int index, int quantity)
    {
        bool yard = _yard.ContainsKey(shopView);
        if (!_shop.ContainsKey(shopView) && !yard) return false;
        // the magazine (Ship Property's Ammunition page) sells back at a shipyard (SHIP-10)
        if (view == SeaPackets.AmmunitionView) return SellAmmunition(index, quantity, yard);
        if (view == ViewId.Equipped)
        {
            SystemMessage("Take the article off before you sell it.", SystemMessageKind.Prompt);
            return true;
        }
        if (OwnSlots(view) is not { } slots || !slots.TryGetValue(index, out ItemStack? item)) return true;
        if (PetProtected(item)) return true;
        if (!Sellable(item.Name))
        {
            SystemMessage(TradeGoods(item.Name) ? "Trade goods are sold to a Trader." : "The Trader only deals in trade goods.", SystemMessageKind.Prompt);
            return true;
        }
        if (quantity < 1)
        {
            SystemMessage("You must have at least 1 item to sell.", SystemMessageKind.Prompt);
            return true;
        }
        if (quantity > item.Amount)
        {
            SystemMessage("Sorry, you haven't much goods to sell.", SystemMessageKind.Prompt);
            return true;
        }
        int unit = SalePrice(item.Name);
        long price = (long)unit * quantity;
        long profit = item.Cost > 0 && TradeGoods(item.Name) ? (long)(unit - item.Cost) * quantity : 0;
        if (Hand != null && Hand.Name == item.Name) SetHand(null);
        TakeFrom(view, index, quantity, "(sold item)");
        CreditSale(price, quantity);
        MarketTraded(item.Name, quantity, sold: true);
        if (profit > 0) GainSkillExperience("SKILL_SPEECHCRAFT", profit * Rule.Skills.EloquenceExperiencePerProfit);
        if (TradeGoods(item.Name)) RepriceMarket();
        RefreshLoad();
        Save();
        Log.Info(Tag, $"{Name} sells {quantity} x {item.Name} for {price}");
        return true;
    }

    private bool PetProtected(ItemStack? item)
    {
        if (item?.Pet is not { } pet || (pet.Bag.Count == 0 && pet != ActivePet)) return false;
        SystemMessage("Empty the pet's bag and recall it before selling or discarding its whistle.");
        return true;
    }

    public bool ThrowAway(int index, int view = ViewId.BagItems)
    {
        // The three character bag tabs and the ship's Equip / Article / Goods pages and magazine can discard a whole slot
        // (Soldier96 2026-12-18 SHIP-10: goods and ammunition could not be thrown away); worn gear cannot.
        if (view == SeaPackets.AmmunitionView) return ThrowAwayAmmunition(index);
        if (view is not (ViewId.BagEquip or ViewId.BagArticle or ViewId.BagItems or ViewId.ShipEquip or ViewId.ShipArticle or ViewId.Cargo)
            || !OwnSlots(view)!.TryGetValue(index, out var item) || PetProtected(item)) return false;
        if (_handView == view && _handSlot == index) SetHand(null);
        TakeFrom(view, index, item.Amount, "(item thrown away)");
        RefreshLoad();
        if (item.Name == ProvisionItem) RefreshSupplies();
        Save();
        Log.Info(Tag, $"{Name} throws away {item.Name}");
        return true;
    }

    /// <summary>Whether the Shortcut table the client holds is the sea bar (set when it is sent).</summary>
    private bool _seaShortcutsShown;

    /// <summary>
    /// The shortcut bar the client shows, which AddShortcut / RemoveShortcut (row numbers of the client's table) act on:
    /// the land bar, or the sea bar (CharacterRecord.SeaShortcuts) once the table was sent at sea (ClientSession.Hotbar).
    /// </summary>
    public Dictionary<int, ShortcutEntry> ShownShortcuts => _seaShortcutsShown ? SeaShortcuts() : Character.Shortcuts;

    /// <summary>The sea bar; a save without one (EnsureHotbars not run, or reset by a test) gets it split off the land bar.</summary>
    private Dictionary<int, ShortcutEntry> SeaShortcuts()
    {
        if (Character.SeaShortcuts == null) SplitSeaBar();
        return Character.SeaShortcuts!;
    }

    /// <summary>A special skill that works without being used (no command grid: UniqueSkillCatalog / WorkStuntCatalog
    /// passives): the Command window hides it and the shortcut bar refuses it.</summary>
    public static bool IsPassiveStunt(string key)
        => (UniqueSkillCatalog.Any(definition => definition.Key == key) || WorkStuntCatalog.Find(key) != null) && CommandGrid(key) == GridHidden;

    /// <summary>Drops passive special skills put on either bar before the bar refused them.</summary>
    private void DropPassiveShortcuts()
    {
        foreach (Dictionary<int, ShortcutEntry>? bar in new[] { Character.Shortcuts, Character.SeaShortcuts })
        {
            if (bar == null) continue;
            foreach (int slot in bar.Where(pair => IsPassiveStunt(pair.Value.Name)).Select(pair => pair.Key).ToList()) bar.Remove(slot);
        }
    }

    public void SendShortcuts(bool clear = true)
    {
        if (clear) Send(TablePackets.Clear(GameTables.Shortcut), "(clear shortcuts)");
        _seaShortcutsShown = AtSea;
        List<object[]> rows = ShownShortcuts
            .OrderBy(pair => pair.Key)
            .Select(pair => new object[] { pair.Key, pair.Value.Kind, pair.Value.Name })
            .ToList();
        if (rows.Count > 0) Send(TablePackets.Rows(GameTables.Shortcut, rows), "(shortcuts)");
        // each bar keeps its own page: the land page ashore, the sea page at sea
        int page = ShownShortcutPage;
        if (!Properties.TryGetValue("ShortcutPage", out object? shown) || Convert.ToInt32(shown) != page) SetProperty("ShortcutPage", page);
        if (clear) Save();
    }

    public void SendSocialTables(bool clear = true)
    {
        foreach ((TableDefinition table, IEnumerable<object[]> rows) in new (TableDefinition, IEnumerable<object[]>)[]
        {
            (GameTables.Friends, FriendRows()),
            (GameTables.Blacklist, Character.Blacklist.Select(name => new object[] { name })),
            (GameTables.TitleList, Character.Titles.Select(title => new object[] { title })),
            (GameTables.CountryAmity, CountryAmityRows()),
        })
        {
            if (clear) Send(TablePackets.Clear(table), $"(clear {table.Name})");
            List<object[]> list = rows.ToList();
            if (list.Count > 0) Send(TablePackets.Rows(table, list), $"({table.Name})");
        }
    }

    private void EnsureInventory()
    {
        if (Character.Items == null)
        {
            Character.Items = [];
            foreach (ItemStack item in Context.Data.Items.StarterItems)
                Character.Items[Character.Items.Count + 1] = item.Clone();
        }
        if (Character.Bags == null)
        {
            Character.Bags = new Dictionary<int, Dictionary<int, ItemStack>> { [ViewId.BagEquip] = [] };
            foreach (ItemStack item in Context.Data.Items.StarterEquipment)
                Character.Bags[ViewId.BagEquip][Character.Bags[ViewId.BagEquip].Count + 1] = item.Clone();
        }
        foreach (int view in new[] { ViewId.BagEquip, ViewId.BagArticle, ViewId.Equipped, ViewId.ShipEquip, ViewId.ShipArticle, ViewId.Cargo })
            Character.Bags.TryAdd(view, []);
        StowProvisions(Character);
        DropUnknownArticles();
        CompactBags();
        MoveSeaLogbooksToShip();
        SortMaterials();
        MigrateLegacyWear();
        RehomeWornNets();
        RehomeWornTools();
        RehomeWornAccessories();
    }

    private void SendInventory()
    {
        foreach ((int view, Dictionary<int, ItemStack> slots) in Bags.OrderBy(pair => pair.Key))
        {
            Send(ViewPackets.Create(view, Capacity(view)), $"(view {view})");
            foreach ((int slot, ItemStack item) in slots.OrderBy(pair => pair.Key))
                Send(ViewPackets.AddItem(view, slot, ItemProperties(item, slot)), $"(view {view} item {item.Name})");
        }
        Send(ViewPackets.Create(ViewId.Ship, 1), "(ship view)");
        Send(ViewPackets.AddItem(ViewId.Ship, 1, ShipDetails()), "(ship details)");
        Send(ViewPackets.Create(ViewId.BagItems, BagCapacity), "(bag view)");
        foreach ((int slot, ItemStack item) in Items.OrderBy(pair => pair.Key))
            Send(ViewPackets.AddItem(ViewId.BagItems, slot, ItemProperties(item, slot)), $"(bag item {item.Name})");
    }

    public void HireSailors(int count) => HireShipSailors(count);

    public void FireSailors(int count) => DismissShipSailors(count);

    public void RepairShip() => RepairShipHull();

    private PropertyBag ShipDetails() => FleetShipDetails();

    private void TakeFromBag(int index, int quantity, string note) => TakeFrom(ViewId.BagItems, index, quantity, note);

    private void TakeFrom(int view, int index, int quantity, string note)
    {
        Dictionary<int, ItemStack> slots = OwnSlots(view)!;
        ItemStack item = slots[index];
        item.Amount -= quantity;
        if (item.Amount > 0)
        {
            Send(ViewPackets.UpdateItem(view, index, new PropertyBag { ["Amount"] = item.Amount }), note);
        }
        else
        {
            slots.Remove(index);
            Send(ViewPackets.RemoveItem(view, index), note);
        }
    }

    private static int FreeSlot(Dictionary<int, ItemStack> slots, int capacity)
    {
        for (int slot = 1; slot <= capacity; slot++)
        {
            if (!slots.ContainsKey(slot)) return slot;
        }
        return 0;
    }
}
