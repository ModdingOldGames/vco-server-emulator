using VoyageCentury.Core.Data;
using VoyageCentury.Core.Persistence;
using VoyageCentury.Core.Sessions;

namespace VoyageCentury.Core.Population;

/// <summary>
/// Abstract bots shopping at real players' stalls. Every population tick, for each open stall of a player (not a bot): the
/// online abstract bots in that port (same scene group) form its passing trade; each article for sale gets a purchase roll
/// per minute of PopulationSettings.StallDemand x min(1, demand / 8) x (fair factor - price/value) / fair factor, where demand
/// counts the bots that want it (potions for fighters, materials of their crafts, a better weapon of their fighting skill,
/// provisions and trade goods for captains) plus a tenth of the rest (browsers) and value is the article's market value
/// (the market price, Economy.MarketLedger). Over FairPriceFactor x value nobody buys, nor over the NPC shop price + the
/// convenience premium for an article a shop sells (docs/market-prices.md). A sale runs through the
/// stall code (<see cref="ClientSession.SellFromStallTo"/>): the player gets the silver and the usual sale notice, the bot the
/// article in its saved bag. At most MaxStallPurchasesPerHour per stall.
/// </summary>
public sealed class StallVisits
{
    private readonly ServerContext _context;
    private readonly PopulationWorld _world;
    private readonly ActivitySimulator _simulator;
    private readonly RecordProgress _progress;
    private readonly PopulationSettings _settings;
    private readonly Dictionary<string, List<long>> _sales = new(StringComparer.OrdinalIgnoreCase);
    private HashSet<string>? _tradeGoods;

    public StallVisits(ServerContext context, PopulationWorld world, ActivitySimulator simulator, RecordProgress progress, PopulationSettings settings)
    {
        _context = context;
        _world = world;
        _simulator = simulator;
        _progress = progress;
        _settings = settings;
    }

    /// <summary>Purchases made at players' stalls since the start.</summary>
    public int Purchases { get; private set; }

    private GameData Data => _context.Data;

    /// <summary>Market value of an article: its market price (Economy.MarketLedger: supply and demand around the base price).</summary>
    public long Value(string item) => Math.Max(1, (long)Math.Round(Economy.MarketLedger.Of(_context).PriceOf(item)));

    /// <summary>Whether a bot wants an article (and how many at most).</summary>
    public int Wants(PopulationBot bot, CharacterRecord record, string item)
    {
        if (Data.HealOf(item) > 0) return bot.Persona == "trader" ? 0 : 5;
        if (item == ClientSession.ProvisionItem) return bot.Persona is "trader" or "pirate" ? 10 : 0;
        if (BagSpace.Find(item) is { } unlock) return BagSpace.Useful(record, unlock) ? 1 : 0;
        int kind = ItemCatalog.Number(item, "Kind");
        if (kind is >= 5 and <= 8)
        {
            string skill = _progress.FightSkill(record);
            return ItemCatalog.Text(item, "NeedSkill") == skill && ItemCatalog.Number(item, "NeedSkillLevel") <= _progress.SkillLevel(record, skill)
                   && ItemCatalog.Number(item, "AddAT") > _progress.WeaponAttack(record) ? 1 : 0;
        }
        if (_world.Recipes.Any(r => _progress.SkillLevel(record, r.Category) >= r.SkillLevel && r.Ingredients.Any(i => i.Name == item))) return 10;
        _tradeGoods ??= _world.Ports.SelectMany(p => p.Market.Produces.Keys).ToHashSet();
        return bot.Persona == "trader" && _tradeGoods.Contains(item) ? 20 : 0;
    }

    public void Visit(IReadOnlyList<PopulationBot> bots, Func<PopulationBot, CharacterRecord?> recordOf, long now, double seconds, Random random)
    {
        if (seconds <= 0 || _settings.StallDemand <= 0) return;
        foreach (ClientSession stall in _context.World.Sessions.Where(s => s.InWorld && s.StallOpen && !s.IsBot).ToList())
        {
            IReadOnlyList<(int Slot, string Item, int Price, int Remaining)> offers = stall.StallOffers;
            if (offers.Count == 0) continue;
            int port = stall.Scene / 1000;
            var buyers = new List<(PopulationBot Bot, CharacterRecord Record)>();
            foreach (PopulationBot bot in bots)
            {
                if (bot.Tier != BotTier.Abstract || !bot.Online || bot.Activity is null or { Kind: ActivitySimulator.Offline } || bot.Activity.AtSea) continue;
                if (bot.Activity.Scene / 1000 != port || recordOf(bot) is not { } record) continue;
                buyers.Add((bot, record));
            }
            if (buyers.Count == 0) continue;
            if (!_sales.TryGetValue(stall.Name, out List<long>? sales)) _sales[stall.Name] = sales = [];
            sales.RemoveAll(at => now - at >= 3600);
            foreach ((int slot, string item, int price, int remaining) in offers)
            {
                if (sales.Count >= _settings.MaxStallPurchasesPerHour) break;
                // a copy with a crafted bonus or wear is worth its value factor times the article (ItemQuality): bots pay the
                // bonus markup, and the premium cap binds the base part (the price over that factor)
                ItemStack? copy = stall.StallCopy(slot);
                double quality = copy != null ? Economy.MarketLedger.Of(_context).QualityFactor(copy) : 1;
                long value = Math.Max(1, (long)Math.Round(Value(item) * quality));
                if (value <= 0) continue;
                double ratio = price / (double)value;
                if (ratio > _settings.FairPriceFactor) continue;
                // the hard rule: no bot pays over the NPC shop price + the convenience premium for a shop article
                if (!Economy.MarketPricing.Of(_context).BotMayPay(item, (long)Math.Round(price / quality), Value(item))) continue;
                var wanting = buyers.Select(b => (b.Bot, b.Record, Most: Wants(b.Bot, b.Record, item))).Where(b => b.Most > 0).ToList();
                double demand = wanting.Count + 0.1 * (buyers.Count - wanting.Count);
                double perMinute = _settings.StallDemand * Math.Min(1, demand / 8) * (_settings.FairPriceFactor - ratio) / _settings.FairPriceFactor;
                double chance = 1 - Math.Exp(-perMinute * seconds / 60);
                if (random.NextDouble() >= chance) continue;
                var pool = wanting.Count > 0 ? wanting : buyers.Select(b => (b.Bot, b.Record, Most: 1)).ToList();
                var affordable = pool.Where(b => b.Record.Money >= price && _progress.FreeSlots(b.Record) > 0).ToList();
                if (affordable.Count == 0) continue;
                (PopulationBot buyer, CharacterRecord record, int most) = affordable[random.Next(affordable.Count)];
                int amount = Math.Max(1, Math.Min(Math.Min(remaining, most), (int)(record.Money / Math.Max(1, price))));
                int paid = stall.SellFromStallTo(record, slot, amount, (ItemStack bought) => _progress.AddCopy(record, bought));
                if (paid <= 0) continue;
                _progress.UseSlotItems(record);
                sales.Add(now);
                Purchases++;
                buyer.StallPurchases++;
                buyer.Note($"bought {amount} {Data.NameOf(item)} at {stall.Name}'s stall for {paid}", now);
            }
        }
    }
}
