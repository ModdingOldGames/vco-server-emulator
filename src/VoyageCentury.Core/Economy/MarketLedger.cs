using System.Globalization;
using System.Runtime.CompilerServices;
using System.Text;
using System.Text.Json;
using OpenVCO.Bots.Knowledge;
using OpenVCO.Formats.I18n;
using VoyageCentury.Core.Configuration;
using VoyageCentury.Core.Data;
using VoyageCentury.Core.Persistence;
using VoyageCentury.Core.Protocol.Packets;
using VoyageCentury.Core.Sessions;

namespace VoyageCentury.Core.Economy;

/// <summary>One completed trade between characters (players or bots): a stall sale, a buy-stall fill or an auction sale.</summary>
public sealed class MarketTrade
{
    /// <summary>Unix seconds (the ledger clock: the population's simulation clock when it runs).</summary>
    public long At { get; set; }
    public string Item { get; set; } = "";
    public int Amount { get; set; }
    /// <summary>Silver for one piece.</summary>
    public long Unit { get; set; }
    /// <summary>Scene of the stall (0 = the auction house, server-wide).</summary>
    public int Scene { get; set; }
    /// <summary><see cref="MarketLedger.Stall"/>, <see cref="MarketLedger.BuyStall"/> or <see cref="MarketLedger.Auction"/>.</summary>
    public string Kind { get; set; } = "";
    public string Seller { get; set; } = "";
    public string Buyer { get; set; } = "";
    public bool BotSeller { get; set; }
    public bool BotBuyer { get; set; }
    /// <summary>
    /// A copy with a crafted bonus or wear (ItemQuality): what one piece really sold for. &lt;see cref="Unit"/&gt; is then that price
    /// normalised to a plain new copy (divided by the copy's value factor), so the chart shows the article's base price; 0 for
    /// a plain copy (Unit is what it sold for).
    /// </summary>
    public long Paid { get; set; }
    /// <summary>The copy's quality in words ("Fine work, +2 attack", "worn 60 %"); "" for a plain copy.</summary>
    public string Quality { get; set; } = "";
}

/// <summary>Market state of one article: the smoothed market price, the last supply and demand and its price history.</summary>
public sealed class MarketItemState
{
    public double Price { get; set; }
    public long Updated { get; set; }
    /// <summary>The base price <see cref="Price"/> was built on (0 in an older file).</summary>
    public long Reference { get; set; }
    /// <summary>Trades up to this time were made at an older base price and no longer move the price.</summary>
    public long RebasedAt { get; set; }
    public double Supply { get; set; }
    public double Demand { get; set; }
    /// <summary>Average bid of the bots that want it at the last update (0 = none wants it).</summary>
    public double Bid { get; set; }
    /// <summary>
    /// Observed / estimated crafted-bonus premium (1 = trades pay what ItemQuality estimates): every sale of a bonus copy moves
    /// it a fifth of the way to that sale's ratio (bounded 0.25..2), and the bonus markup of this article is scaled by it.
    /// </summary>
    public double QualityRatio { get; set; } = 1;
    /// <summary>Sales of bonus copies that fed &lt;see cref="QualityRatio"/&gt;.</summary>
    public int QualitySamples { get; set; }
    /// <summary>
    /// History buckets, oldest first: [start, seconds, trades, amount, silver, low, high, askSum, askSamples, bidSum, bidSamples]
    /// (unit prices). Hourly for the last <see cref="MarketLedger.HourlyHours"/> hours, then merged into 6-hour buckets, kept
    /// <see cref="MarketLedger.HistoryDays"/> days.
    /// </summary>
    public List<long[]> Buckets { get; set; } = [];
}

public sealed class MarketStore
{
    public List<MarketTrade> Trades { get; set; } = [];
    public Dictionary<string, MarketItemState> Items { get; set; } = new(StringComparer.Ordinal);
    /// <summary>GM / simulation demand shock: extra units wanted per article (not decayed; remove to end it).</summary>
    public Dictionary<string, double> ExtraDemand { get; set; } = new(StringComparer.Ordinal);
}

/// <summary>An open offer: an article for sale (auction lot, stall) or wanted (buy stall).</summary>
public sealed record MarketOffer(bool Buying, string Item, long Unit, int Amount, string Who, int Scene, string Place, bool Bot, long Since, double Quality = 1);

/// <summary>What the market model needs to know of the characters (the bot population implements it).</summary>
public interface IMarketParticipants
{
    bool IsBot(string name);

    /// <summary>Units of the article the online bots want now, and the average of their bids (MarketPriceRules.Bid).</summary>
    (double Units, double AverageBid) Demand(string item, double marketPrice);

    /// <summary>The articles the bots want at all now (the market updates their prices even before anyone offers them).</summary>
    IEnumerable<string> Interests();

    /// <summary>A bot seller's pricing traits (null = not a bot the server prices for).</summary>
    (TraderKind Kind, double Roll, bool NeedsSilver)? Seller(string name);
}

/// <summary>A price chart: points of equal width, oldest first.</summary>
public sealed record MarketPoint(long Start, int Trades, long Amount, long Average, long Low, long High, long Ask, long Bid);

public sealed record MarketQuote(string Item, string Name, int Days, int PointSeconds, long Now, double Price, long BestAsk, long BestBid,
    long NpcSell, long NpcBuyBack, long Cap, double Supply, double Demand, bool Provision, int Trades24, IReadOnlyList<MarketPoint> Points,
    IReadOnlyList<MarketOffer> Offers, IReadOnlyList<MarketTrade> Recent, IReadOnlyList<QualityRow> Quality, double QualityRatio, int QualitySamples);

/// <summary>One row of the window's quality premium table: a typical copy, its markup over a plain one and its total.</summary>
public sealed record QualityRow(string Label, long Markup, long Total);

/// <summary>A copy's market value: the article's market price (Base), the copy's markup (negative when worn) and its words.</summary>
public sealed record CopyValue(long Base, long Markup, string Label, double Factor)
{
    public long Total => Base + Markup;
}

/// <summary>
/// The OpenVCO market (docs/market-prices.md): records every completed trade between characters, keeps a smoothed market price
/// per article driven by supply (units on offer) and demand (units bots want, buy stalls, recent sales), samples the open
/// asks and bids into a bounded hourly / 6-hourly history, re-prices the bots' own auction lots as they age, and answers the
/// Market Prices window (MarketCommands). Persisted to market.json beside systems070.json whenever the systems are saved.
/// </summary>
public sealed class MarketLedger
{
    public const string Stall = "Stall", BuyStall = "BuyStall", Auction = "Auction";
    /// <summary>Hours kept at hourly resolution; older buckets merge into 6 hours [server].</summary>
    public const int HourlyHours = 48;
    /// <summary>Days of history kept [server].</summary>
    public const int HistoryDays = 31;
    /// <summary>Most recent trades kept one by one [server].</summary>
    public const int TradeLimit = 3000;
    /// <summary>Seconds between market updates (prices, samples, bot re-pricing) [server].</summary>
    public const int UpdateSeconds = 600;
    /// <summary>[estimate] Smoothing time of the market price: it closes 1 - 1/e of the gap to the supply/demand target in 6 hours.</summary>
    public const double SmoothingSeconds = 6 * 3600;
    /// <summary>[estimate] Price elasticity: target = reference x ((demand + K) / (supply + K)) ^ Elasticity, K = Damping pieces (a
    /// few pieces on either side, or none on offer against a little steady demand, do not swing the price far).</summary>
    public const double Elasticity = 0.4, Damping = 20;
    /// <summary>[estimate] Bounds of the supply/demand target around the reference value (before the hard rules).</summary>
    public const double TargetLow = 0.35, TargetHigh = 3.0;

    private static readonly ConditionalWeakTable<ServerContext, MarketLedger> All = new();
    private readonly ServerContext _context;
    private readonly string _path;
    private readonly MarketStore _store = new();
    private readonly Persistence.AccountRepository.Companion _file;
    private bool _dirty;
    private long _lastSave;
    private long _lastTick;

    private MarketLedger(ServerContext context)
    {
        _context = context;
        string guilds = context.Settings.Resolve(context.Settings.GuildsFile);
        _path = Path.Combine(Path.GetDirectoryName(guilds) ?? ".", "market.json");
        _store = Persistence.SaveFiles.Load<MarketStore>(_path, EmulatorSettings.Json, "Market") ?? new MarketStore();
        // written with the characters: the text is made under the world lock, the disk outside it, never an older text over a newer
        _file = context.Accounts.Join(_path, () => JsonSerializer.Serialize(_store, EmulatorSettings.Json));
        if (!Equals(_store.Items.Comparer, StringComparer.Ordinal)) _store.Items = new(_store.Items, StringComparer.Ordinal);
        // trade goods have no player market (older ledgers recorded port trades of them)
        foreach (string goods in _store.Items.Keys.Where(TradeGood).ToList()) _store.Items.Remove(goods);
        _store.Trades.RemoveAll(trade => TradeGood(trade.Item));
        foreach ((string item, MarketItemState state) in _store.Items) Rebase(item, state);
        _store.ExtraDemand = _store.ExtraDemand.Where(pair => !TradeGood(pair.Key)).ToDictionary(pair => pair.Key, pair => pair.Value, StringComparer.Ordinal);
    }

    /// <summary>
    /// An article whose base price was changed keeps its place in the market, not its silver: the market price moves with the
    /// base price, and trades at the old one stop counting. Without this the bots would go on paying about 1,100 silver for a
    /// Worn Hide (27 since 2026-12-25). An older file names no base price: there only a price that supply and demand cannot
    /// reach (over <see cref="TargetHigh"/> times the base) is reset.
    /// </summary>
    private void Rebase(string item, MarketItemState state)
    {
        long reference = Pricing.Reference(item), was = state.Reference;
        state.Reference = reference;
        if (was == reference || state.Price <= 0 || (was == 0 && state.Price <= reference * TargetHigh * 1.01)) return;
        state.Price = Lawful(item, was > 0 ? state.Price * reference / was : reference);
        state.RebasedAt = Math.Max(state.Updated, _store.Trades.Where(t => t.Item == item).Select(t => t.At).DefaultIfEmpty(0).Max());
        state.Bid = 0;
        _dirty = true;
    }

    /// <summary>
    /// Trade goods (item type 14, SeaPackets.ItemTypeGoods: the cargo bought from port traders) cannot change hands between
    /// players, so the market leaves them out: no trades recorded, no offers, no search suggestions, no price line in tips.
    /// </summary>
    public static bool TradeGood(string item) => ItemCatalog.Number(item, "ItemType") == SeaPackets.ItemTypeGoods;

    public static MarketLedger Of(ServerContext context) => All.GetValue(context, key => new MarketLedger(key));

    /// <summary>Unix seconds now: real time, or the population's simulation clock (BotPopulation sets it).</summary>
    public Func<long> Clock { get; set; } = () => GameClock.UnixSeconds;

    public IMarketParticipants? Participants { get; set; }

    public IReadOnlyList<MarketTrade> Trades => _store.Trades;

    public IReadOnlyDictionary<string, MarketItemState> Items => _store.Items;

    public Dictionary<string, double> ExtraDemand => _store.ExtraDemand;

    private MarketPricing Pricing => MarketPricing.Of(_context);

    private GameData Data => _context.Data;

    private bool IsBot(string name) => name.Length > 0 && (Participants?.IsBot(name) ?? _context.World.FindPlayer(name)?.IsBot ?? false);

    // ---------------------------------------------------------------- recording

    /// <summary>
    /// Records a completed trade (amount pieces at unit silver each) and adds it to the article's history. A copy with a
    /// crafted bonus or wear (&lt;paramref name="copy"/&gt;) goes in against the plain article: its price divided by the copy's value
    /// factor, the price paid and the quality kept beside it, and a bonus sale teaches the article's QualityRatio.
    /// </summary>
    public MarketTrade? Record(string kind, string item, int amount, long unit, int scene, string seller, string buyer, long at = 0, ItemStack? copy = null)
    {
        if (amount <= 0 || unit <= 0 || item.Length == 0 || TradeGood(item)) return null;
        long now = at > 0 ? at : Clock();
        long paid = 0;
        string quality = "";
        if (ItemQuality.Distinct(copy))
        {
            CopyValue value = ValueOf(copy!);
            paid = unit;
            quality = value.Label;
            Learn(item, copy!, unit, now);
            unit = Math.Max(1, (long)Math.Round(unit / Math.Max(0.01, value.Factor)));
        }
        var trade = new MarketTrade
        {
            At = now, Item = item, Amount = amount, Unit = unit, Scene = scene, Kind = kind, Seller = seller, Buyer = buyer,
            BotSeller = IsBot(seller), BotBuyer = IsBot(buyer), Paid = paid, Quality = quality,
        };
        _store.Trades.Add(trade);
        if (_store.Trades.Count > TradeLimit) _store.Trades.RemoveRange(0, _store.Trades.Count - TradeLimit);
        long[] bucket = Bucket(State(item, now), now);
        bucket[2]++;
        bucket[3] += amount;
        bucket[4] += unit * amount;
        bucket[5] = bucket[5] == 0 ? unit : Math.Min(bucket[5], unit);
        bucket[6] = Math.Max(bucket[6], unit);
        _dirty = true;
        return trade;
    }

    /// <summary>
    /// A copy's market value: the article's market price, times the bonus factor (ItemQuality.BonusFactor - 1, scaled by the
    /// article's observed QualityRatio, at most ItemQuality.MaxBonusMarkup over), times its condition (ItemQuality.ConditionFactor).
    /// </summary>
    public CopyValue ValueOf(ItemStack copy)
    {
        double basePrice = PriceOf(copy.Name);
        double factor = QualityFactor(copy);
        long total = (long)Math.Round(basePrice * factor);
        long plain = (long)Math.Round(basePrice);
        return new CopyValue(plain, total - plain, ItemQuality.Label(copy), factor);
    }

    /// <summary>A copy's value factor over a plain new one (see &lt;see cref="ValueOf"/&gt;); 1 for a plain copy.</summary>
    public double QualityFactor(ItemStack copy)
    {
        if (!ItemQuality.Distinct(copy)) return 1;
        double ratio = _store.Items.TryGetValue(copy.Name, out MarketItemState? state) ? state.QualityRatio : 1;
        double bonus = Math.Clamp((ItemQuality.BonusFactor(copy.Name, copy.Bonus) - 1) * ratio, -0.9, ItemQuality.MaxBonusMarkup);
        if (Pricing.ShopMade(copy.Name)) bonus = Math.Min(bonus, 0); // no way round what a merchant pays (MarketPricing.ShopMade)
        return (1 + bonus) * ItemQuality.ConditionFactor(copy);
    }

    /// <summary>A bonus copy sold for &lt;paramref name="unit"/&gt;: the premium the buyer paid over the plain (worn) copy, against
    /// the uncapped estimate, moves the article's QualityRatio a fifth of the way (bounded 0.25..2).</summary>
    private void Learn(string item, ItemStack copy, long unit, long now)
    {
        double estimate = ItemQuality.BonusFactor(item, copy.Bonus) - 1;
        if (estimate <= 0.001) return;
        double plain = PriceOf(item) * ItemQuality.ConditionFactor(copy);
        if (plain <= 0) return;
        double observed = unit / plain - 1;
        MarketItemState state = State(item, now);
        double sample = Math.Clamp(observed / estimate, 0.25, 2);
        state.QualityRatio = Math.Clamp(state.QualityRatio + 0.2 * (sample - state.QualityRatio), 0.25, 2);
        state.QualitySamples++;
    }

    /// <summary>
    /// The window's quality premium table for a gear article: copies with +1, +2, +3 and +5 on its bonus stat (as crafting
    /// gives them) and a copy worn to half its durability; empty for articles without either.
    /// </summary>
    public List<QualityRow> QualityRows(string item)
    {
        var rows = new List<QualityRow>();
        string stat = ItemQuality.BonusStat(item);
        if (stat.Length > 0 && ItemCatalog.Number(item, stat) > 0)
            foreach (int points in new[] { 1, 2, 3, 5 })
            {
                CopyValue v = ValueOf(new ItemStack { Name = item, Bonus = new Dictionary<string, int> { [stat] = points } });
                rows.Add(new QualityRow(v.Label, v.Markup, v.Total));
            }
        int max = ItemCatalog.Number(item, "DFGMax");
        if (max > 1)
        {
            CopyValue v = ValueOf(new ItemStack { Name = item, Wear = max / 2 });
            rows.Add(new QualityRow(v.Label, v.Markup, v.Total));
        }
        return rows;
    }

    /// <summary>The market price of an article now (its reference value until the market has seen it).</summary>
    public double PriceOf(string item) => _store.Items.TryGetValue(item, out MarketItemState? state) && state.Price > 0 ? state.Price : Pricing.Reference(item);

    private MarketItemState State(string item, long now)
    {
        if (_store.Items.TryGetValue(item, out MarketItemState? state)) return state;
        _store.Items[item] = state = new MarketItemState { Price = Pricing.Reference(item), Updated = now };
        return state;
    }

    private static long[] Bucket(MarketItemState state, long now)
    {
        long start = now - now % 3600;
        long[]? last = state.Buckets.Count > 0 ? state.Buckets[^1] : null;
        if (last != null && last[0] <= now && now < last[0] + last[1]) return last;
        var bucket = new long[11];
        bucket[0] = start;
        bucket[1] = 3600;
        // a trade dated in the simulated past goes in order
        int at = state.Buckets.FindLastIndex(b => b[0] <= start) + 1;
        if (at > 0 && state.Buckets[at - 1][0] <= now && now < state.Buckets[at - 1][0] + state.Buckets[at - 1][1]) return state.Buckets[at - 1];
        state.Buckets.Insert(at, bucket);
        return bucket;
    }

    // ---------------------------------------------------------------- offers

    /// <summary>Open offers: auction lots (no password) and the open stalls' sale and purchase entries; all or one article.</summary>
    public List<MarketOffer> Offers(string? item = null)
    {
        var offers = new List<MarketOffer>();
        foreach (AuctionLot lot in Systems070Directory.Of(_context).Lots)
            if (lot.Amount > 0 && lot.Password.Length == 0 && (item == null || lot.Item == item))
                offers.Add(new MarketOffer(false, lot.Item, lot.Price, lot.Amount, lot.Seller, 0, "Auction House", IsBot(lot.Seller), lot.ListedAt,
                    lot.HasQuality ? QualityFactor(lot.Copy(1)) : 1));
        foreach (ClientSession stall in _context.World.Sessions.Where(s => s.InWorld && s.StallOpen).ToList())
        {
            string place = PlaceName(stall.Scene);
            foreach ((int slot, string name, int price, int remaining) in stall.StallOffers)
                if (item == null || name == item)
                    offers.Add(new MarketOffer(false, name, price, remaining, stall.Name, stall.Scene, place, stall.IsBot, 0,
                        stall.StallCopy(slot) is { } copy ? QualityFactor(copy) : 1));
            foreach ((string name, int price, int remaining) in stall.StallWants)
                if (item == null || name == item) offers.Add(new MarketOffer(true, name, price, remaining, stall.Name, stall.Scene, place, stall.IsBot, 0));
        }
        return offers;
    }

    public string PlaceName(int scene)
    {
        if (scene == 0) return "Auction House";
        string key = Data.SceneNameKeyOf(scene);
        return key.Length > 0 ? Data.NameOf(key) : scene.ToString(CultureInfo.InvariantCulture);
    }

    // ---------------------------------------------------------------- supply and demand

    /// <summary>Runs <see cref="Tick"/> when an update is due (lazily on queries, every population tick).</summary>
    public void TickIfDue()
    {
        long now = Clock();
        if (now - _lastTick >= UpdateSeconds) Tick(now);
    }

    /// <summary>
    /// One market update: every article on offer, traded in the last day, wanted by a buy stall or a demand shock, or already
    /// tracked with a price off its reference, moves its market price toward the supply/demand target; the asks and bids are
    /// sampled into the history; the bots' auction lots are re-priced (undercut as they age, never under the NPC floor);
    /// history is compacted and the ledger saved when due.
    /// </summary>
    public void Tick(long now)
    {
        _lastTick = now;
        List<MarketOffer> offers = Offers();
        var byItem = offers.GroupBy(o => o.Item).ToDictionary(g => g.Key, g => g.ToList(), StringComparer.Ordinal);
        var recent = _store.Trades.Where(t => now - t.At < 86400 && t.At <= now).GroupBy(t => t.Item).ToDictionary(g => g.Key, g => g.ToList(), StringComparer.Ordinal);
        var items = new HashSet<string>(byItem.Keys, StringComparer.Ordinal);
        items.UnionWith(recent.Keys);
        items.UnionWith(_store.ExtraDemand.Keys);
        if (Participants != null) items.UnionWith(Participants.Interests());
        items.RemoveWhere(TradeGood);
        items.UnionWith(_store.Items.Where(p => Math.Abs(p.Value.Price - Pricing.Reference(p.Key)) > 0.5 || p.Value.Demand > 0).Select(p => p.Key));
        foreach (string item in items)
            Update(item, now, byItem.GetValueOrDefault(item) ?? [], recent.GetValueOrDefault(item) ?? []);
        RepriceBotLots(now);
        Compact(now);
        _dirty = true;
        if (now - _lastSave > 300) Save();
    }

    /// <summary>Moves one article's market price toward its supply/demand target and samples its asks and bids.</summary>
    public void Update(string item, long now, IReadOnlyList<MarketOffer> offers, IReadOnlyList<MarketTrade> recent)
    {
        MarketItemState state = State(item, now);
        double reference = Pricing.Reference(item);
        double supply = offers.Where(o => !o.Buying).Sum(o => (double)o.Amount);
        double wanted = offers.Where(o => o.Buying).Sum(o => (double)o.Amount);
        (double units, double bid) = Participants?.Demand(item, state.Price) ?? (0, 0);
        double sold = recent.Sum(t => (double)t.Amount);
        double demand = units + wanted + 0.5 * sold + _store.ExtraDemand.GetValueOrDefault(item);
        state.Reference = Pricing.Reference(item);
        double target = reference * Math.Pow((demand + Damping) / (supply + Damping), Elasticity);
        target = Math.Clamp(target, reference * TargetLow, reference * TargetHigh);
        List<MarketTrade> priced = recent.Where(t => t.At > state.RebasedAt).ToList();
        if (priced.Count >= 3)
        {
            double average = priced.Sum(t => (double)t.Unit * t.Amount) / Math.Max(1, priced.Sum(t => (double)t.Amount));
            target = 0.75 * target + 0.25 * average;
        }
        target = Lawful(item, target);
        double dt = Math.Max(0, now - state.Updated);
        double alpha = 1 - Math.Exp(-dt / SmoothingSeconds);
        state.Price = Lawful(item, state.Price + alpha * (target - state.Price));
        state.Updated = now;
        state.Supply = supply;
        state.Demand = demand;
        state.Bid = bid;
        // samples: the mean of the three cheapest asks; the best buy-stall price, else the bots' average bid
        long[] bucket = Bucket(state, now);
        // a bonus or worn copy's ask counts as its plain-copy equivalent (ask / its value factor)
        var asks = offers.Where(o => !o.Buying).Select(o => (long)Math.Round(o.Unit / Math.Max(0.01, o.Quality))).OrderBy(u => u).Take(3).ToList();
        if (asks.Count > 0)
        {
            bucket[7] += (long)Math.Round(asks.Average());
            bucket[8]++;
        }
        long bestBuy = offers.Where(o => o.Buying).Select(o => o.Unit).DefaultIfEmpty(0).Max();
        long sampleBid = bestBuy > 0 ? bestBuy : (long)Math.Round(bid);
        if (sampleBid > 0)
        {
            bucket[9] += sampleBid;
            bucket[10]++;
        }
    }

    /// <summary>The market price kept between the NPC buy-back floor and, for shop articles and gatherables, the cap.</summary>
    private double Lawful(string item, double price)
    {
        long cap = Pricing.Cap(item);
        if (cap != long.MaxValue) price = Math.Min(price, cap);
        return Math.Max(price, Pricing.NpcBuyBack(item));
    }

    /// <summary>
    /// A bot seller's asking price for an article now (MarketPriceRules.Ask around the market price). For a bonus or worn copy
    /// the lawful ask of the plain article (premium cap on the base part) times the copy's value factor, never under the NPC
    /// buy-back price (MarketPriceRules.WithQuality).
    /// </summary>
    public long BotAsk(string item, TraderKind kind, double roll, bool needsSilver, long ageSeconds = 0, ItemStack? copy = null)
    {
        long ask = Pricing.ClampAsk(item, MarketPriceRules.Ask(PriceOf(item), kind, roll, needsSilver, ageSeconds, Pricing.NpcBuyBack(item), Pricing.NpcSell(item)));
        return ItemQuality.Distinct(copy) ? MarketPriceRules.WithQuality(ask, QualityFactor(copy!), Pricing.NpcBuyBack(item)) : ask;
    }

    /// <summary>The most a bot pays for one piece of a copy: its bid for the plain article (within the premium cap) times the
    /// copy's value factor.</summary>
    public long BotBid(string item, TraderKind kind, ItemStack? copy = null)
    {
        long bid = Math.Min(MarketPriceRules.Bid(PriceOf(item), kind, Pricing.NpcSell(item)), Pricing.Cap(item));
        return ItemQuality.Distinct(copy) ? MarketPriceRules.WithQuality(bid, QualityFactor(copy!), 1) : bid;
    }

    /// <summary>Bots' lots come down as they age (each by its own personality), never below the NPC buy-back floor.</summary>
    private void RepriceBotLots(long now)
    {
        if (Participants == null) return;
        Systems070Directory house = Systems070Directory.Of(_context);
        bool changed = false;
        foreach (AuctionLot lot in house.Lots)
        {
            if (Participants.Seller(lot.Seller) is not { } seller) continue;
            long ask = BotAsk(lot.Item, seller.Kind, seller.Roll, seller.NeedsSilver, now - lot.ListedAt, lot.HasQuality ? lot.Copy(1) : null);
            if (ask >= lot.Price) continue;
            lot.Price = ask;
            changed = true;
        }
        if (changed) house.Touch();
    }

    private static void Compact(MarketItemState state, long now)
    {
        long hourlyFrom = now - HourlyHours * 3600L, keepFrom = now - HistoryDays * 86400L;
        state.Buckets.RemoveAll(b => b[0] + b[1] <= keepFrom);
        var merged = new List<long[]>();
        foreach (long[] b in state.Buckets)
        {
            if (b[1] != 3600 || b[0] >= hourlyFrom) { merged.Add(b); continue; }
            long start = b[0] - b[0] % 21600;
            long[]? last = merged.Count > 0 ? merged[^1] : null;
            if (last == null || last[0] != start || last[1] != 21600)
            {
                last = new long[11];
                last[0] = start;
                last[1] = 21600;
                merged.Add(last);
            }
            last[2] += b[2];
            last[3] += b[3];
            last[4] += b[4];
            if (b[5] > 0) last[5] = last[5] == 0 ? b[5] : Math.Min(last[5], b[5]);
            last[6] = Math.Max(last[6], b[6]);
            for (int i = 7; i < 11; i++) last[i] += b[i];
        }
        state.Buckets = merged;
    }

    private void Compact(long now)
    {
        foreach (MarketItemState state in _store.Items.Values) Compact(state, now);
    }

    // ---------------------------------------------------------------- queries

    /// <summary>Chart widths: 24 hourly points, 28 points of 6 hours (7 days), 30 daily points.</summary>
    public static (int Points, int Seconds) Range(int days) => days >= 30 ? (30, 86400) : days >= 7 ? (28, 21600) : (24, 3600);

    /// <summary>The Market Prices window's answer for an article over 1, 7 or 30 days.</summary>
    public MarketQuote Query(string item, int days)
    {
        TickIfDue();
        long now = Clock();
        (int count, int width) = Range(days);
        long end = now - now % width + width, start = end - (long)count * width;
        var sums = new long[count, 9];
        if (_store.Items.TryGetValue(item, out MarketItemState? state))
            foreach (long[] b in state.Buckets)
            {
                if (b[0] < start || b[0] >= end) continue;
                int i = (int)((b[0] - start) / width);
                sums[i, 0] += b[2];
                sums[i, 1] += b[3];
                sums[i, 2] += b[4];
                if (b[5] > 0) sums[i, 3] = sums[i, 3] == 0 ? b[5] : Math.Min(sums[i, 3], b[5]);
                sums[i, 4] = Math.Max(sums[i, 4], b[6]);
                for (int k = 0; k < 4; k++) sums[i, 5 + k] += b[7 + k];
            }
        var points = new List<MarketPoint>(count);
        for (int i = 0; i < count; i++)
            points.Add(new MarketPoint(start + (long)i * width, (int)sums[i, 0], sums[i, 1], sums[i, 1] > 0 ? (long)Math.Round(sums[i, 2] / (double)sums[i, 1]) : 0,
                sums[i, 3], sums[i, 4], sums[i, 6] > 0 ? sums[i, 5] / sums[i, 6] : 0, sums[i, 8] > 0 ? sums[i, 7] / sums[i, 8] : 0));
        List<MarketOffer> offers = Offers(item);
        var shown = offers.Where(o => !o.Buying).OrderBy(o => o.Unit).Take(8).Concat(offers.Where(o => o.Buying).OrderByDescending(o => o.Unit).Take(4)).ToList();
        var recent = _store.Trades.Where(t => t.Item == item && t.At <= now).OrderBy(t => t.At).TakeLast(8).ToList();
        double price = PriceOf(item);
        long bestAsk = offers.Where(o => !o.Buying).Select(o => o.Unit).DefaultIfEmpty(0).Min();
        long bestBid = offers.Where(o => o.Buying).Select(o => o.Unit).DefaultIfEmpty(0).Max();
        if (bestBid == 0 && state is { Bid: > 0 }) bestBid = (long)Math.Round(state.Bid);
        long cap = Pricing.Cap(item);
        return new MarketQuote(item, Data.NameOf(item), days, width, now, price, bestAsk, bestBid, Pricing.NpcSell(item), Pricing.NpcBuyBack(item),
            cap == long.MaxValue ? 0 : cap, state?.Supply ?? offers.Where(o => !o.Buying).Sum(o => o.Amount), state?.Demand ?? 0, Pricing.IsProvision(item),
            _store.Trades.Count(t => t.Item == item && now - t.At < 86400 && t.At <= now), points, shown, recent, QualityRows(item),
            state?.QualityRatio ?? 1, state?.QualitySamples ?? 0);
    }

    /// <summary>
    /// The market price line of an item tooltip: (the article's market price, trades in the last 24 hours, has the market seen
    /// it, the copy's markup and its words). &lt;paramref name="key"/&gt; is an article key, or a tooltip's copy key
    /// "&lt;item&gt;~&lt;AddAT&gt;.&lt;AddDF&gt;.&lt;DFG&gt;.&lt;DFGMax&gt;" (ItemQuality.FromShown): a plain copy has markup 0 and no words.
    /// </summary>
    public (long Price, int Trades24, bool Seen, long Markup, string Label) Quote(string key)
    {
        TickIfDue();
        long now = Clock();
        ItemStack copy = ItemQuality.FromShown(key) ?? new ItemStack { Name = key };
        string item = copy.Name;
        bool seen = _store.Items.TryGetValue(item, out MarketItemState? state) && (state.Buckets.Count > 0 || state.Supply > 0);
        int trades = _store.Trades.Count(t => t.Item == item && now - t.At < 86400 && t.At <= now);
        if (!ItemQuality.Distinct(copy)) return ((long)Math.Round(PriceOf(item)), trades, seen, 0, "");
        CopyValue value = ValueOf(copy);
        return (value.Base, trades, seen, value.Markup, value.Label);
    }

    /// <summary>
    /// Articles whose name contains <paramref name="text"/> (the English one, or the one <paramref name="shown"/> gives for a
    /// player who reads another language), best first: names that start with it, then traded or
    /// offered articles, then shorter names; logbook pages and quest articles left out.
    /// </summary>
    public List<(string Item, string Name)> Search(string text, int most = 12, Func<string, string>? shown = null)
    {
        text = text.Trim();
        if (text.Length == 0) return [];
        var offered = new HashSet<string>(Offers().Select(o => o.Item), StringComparer.Ordinal);
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var found = new List<(string Item, string Name, int Rank)>();
        foreach (string key in Data.Items.Goods.Keys.Concat(ItemCatalog.Names))
        {
            string name = Data.NameOf(key);
            if (name == key || name.Length == 0) continue;
            string read = shown?.Invoke(key) ?? name;
            if (!SearchText.Contains(name, read, text)) continue;
            string type = ItemCatalog.Text(key, "GoodsType");
            if (type is "Logbook" or "Task" || TradeGood(key) || Data.OffTheShelves.Contains(key) && !offered.Contains(key)) continue;
            if (!seen.Add(name)) continue;
            int rank = (name.StartsWith(text, StringComparison.OrdinalIgnoreCase) || read.StartsWith(text, StringComparison.OrdinalIgnoreCase) ? 0 : 4) + (offered.Contains(key) || _store.Items.ContainsKey(key) ? 0 : 2);
            found.Add((key, name, rank));
        }
        return found.OrderBy(f => f.Rank).ThenBy(f => f.Name.Length).ThenBy(f => f.Name, StringComparer.OrdinalIgnoreCase).Take(most).Select(f => (f.Item, f.Name)).ToList();
    }

    // ---------------------------------------------------------------- persistence

    /// <summary>market.json goes with the next write of the characters (Systems070Directory.Save / Flush call it: "with the
    /// systems save"); the account store tries a failed write again by itself.</summary>
    public void Save(bool force = true)
    {
        if (!_dirty && !force) return;
        _dirty = false;
        _lastSave = Clock();
        _file.Save();
    }

    /// <summary>The server stops: market.json goes with the last write of the characters when something changed since its
    /// last save. An unchanged ledger leaves the file as it was, as before the disk went outside the lock.</summary>
    public void TouchIfDirty()
    {
        if (!_dirty) return;
        _dirty = false;
        _file.Touch();
    }

    /// <summary>Saves when something changed (systems saves call this; cheap when nothing did).</summary>
    public void SaveIfDirty() => Save(force: false);

    /// <summary>SaveIfDirty for callers that come many times a second: at most every ten seconds.</summary>
    public void SaveIfDue()
    {
        if (Math.Abs(Clock() - _lastSave) >= 10) SaveIfDirty();
    }

    /// <summary>The protocol text of a quote (docs/protocol.md "Market prices").</summary>
    public string Script(MarketQuote q)
    {
        static string N(double v) => Math.Round(v).ToString("0", CultureInfo.InvariantCulture);
        string T(string s) => UiPackets.Token(s);
        var text = new StringBuilder("MarketPrices ").Append(T(q.Item)).Append(' ').Append(T(q.Name)).Append(' ').Append(q.Days).Append(' ')
            .Append(q.PointSeconds).Append(' ').Append(q.Now);
        text.Append("\nm ").Append(N(q.Price)).Append(' ').Append(q.BestAsk).Append(' ').Append(q.BestBid).Append(' ').Append(q.NpcSell).Append(' ')
            .Append(q.NpcBuyBack).Append(' ').Append(q.Cap).Append(' ').Append(N(q.Supply)).Append(' ').Append(N(q.Demand)).Append(' ')
            .Append(q.Provision ? 1 : 0).Append(' ').Append(q.Trades24);
        foreach (MarketPoint p in q.Points)
            text.Append("\np ").Append(p.Start).Append(' ').Append(p.Trades).Append(' ').Append(p.Amount).Append(' ').Append(p.Average).Append(' ')
                .Append(p.Low).Append(' ').Append(p.High).Append(' ').Append(p.Ask).Append(' ').Append(p.Bid);
        foreach (MarketOffer o in q.Offers)
            text.Append("\no ").Append(o.Buying ? 'B' : 'S').Append(' ').Append(o.Unit).Append(' ').Append(o.Amount).Append(' ').Append(T(o.Who))
                .Append(' ').Append(T(o.Place)).Append(' ').Append(o.Bot ? 1 : 0);
        foreach (MarketTrade t in q.Recent)
            text.Append("\nt ").Append(t.At).Append(' ').Append(t.Unit).Append(' ').Append(t.Amount).Append(' ').Append(T(t.Kind)).Append(' ')
                .Append(T(PlaceName(t.Scene))).Append(' ').Append(t.BotSeller ? 1 : 0).Append(' ').Append(t.BotBuyer ? 1 : 0)
                .Append(' ').Append(t.Paid).Append(' ').Append(T(t.Quality.Length > 0 ? t.Quality : "-"));
        text.Append("\nQ ").Append(q.QualityRatio.ToString("0.00", CultureInfo.InvariantCulture)).Append(' ').Append(q.QualitySamples);
        foreach (QualityRow row in q.Quality)
            text.Append("\nq ").Append(T(row.Label)).Append(' ').Append(row.Markup).Append(' ').Append(row.Total);
        return text.ToString();
    }
}
