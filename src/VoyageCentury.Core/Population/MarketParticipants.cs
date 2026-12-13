using OpenVCO.Bots.Knowledge;
using VoyageCentury.Core.Data;
using VoyageCentury.Core.Economy;
using VoyageCentury.Core.Persistence;
using VoyageCentury.Core.Sessions;

namespace VoyageCentury.Core.Population;

/// <summary>
/// The population's side of the market (docs/market-prices.md): which names are bots, how many pieces of an article the
/// online abstract bots want with their average bid (MarketPriceRules.Bid by each bot's TraderKind), and a bot seller's pricing
/// traits. Wants follow StallVisits.Wants without the gear rule (bots buy gear by their own errands): potions for anyone
/// who fights (5), provisions for traders and pirates (10), materials of the recipes their craft skills reach (10), port
/// trade goods for traders (20). Each market update asks a rotating sample of at most <see cref="Sample"/> online bots once
/// and scales their wants up to all online bots.
/// </summary>
public sealed class MarketParticipants : IMarketParticipants
{
    /// <summary>Most bots asked per market update [server].</summary>
    public const int Sample = 48;
    /// <summary>[estimate] Below this much silver a bot prices to sell (MarketPriceRules.Ask needsSilver).</summary>
    public const int ShortOfSilver = 2000;

    private readonly BotPopulation _population;
    private readonly ServerContext _context;
    private int _offset;
    private long _cachedAt = -1;
    private double _scale;
    private readonly List<(TraderKind Kind, Dictionary<string, int> Wants)> _sample = [];
    private HashSet<string>? _tradeGoods;

    public MarketParticipants(BotPopulation population, ServerContext context)
    {
        _population = population;
        _context = context;
    }

    public bool IsBot(string name) => _population.Bot(name) != null;

    private void Refresh()
    {
        long now = MarketLedger.Of(_context).Clock();
        if (now == _cachedAt) return;
        _cachedAt = now;
        _sample.Clear();
        var online = _population.Bots.Where(b => b.Tier == BotTier.Abstract && b.Online && b.Activity is not null and not { Kind: ActivitySimulator.Offline }).ToList();
        if (online.Count == 0) return;
        int take = Math.Min(Sample, online.Count);
        _offset = (_offset + take) % online.Count;
        _scale = online.Count / (double)take;
        for (int i = 0; i < take; i++)
        {
            PopulationBot bot = online[(_offset + i) % online.Count];
            if (_population.Record(bot) is { } record) _sample.Add((MarketPriceRules.KindOf(bot.Seed), WantsOf(bot, record)));
        }
    }

    private Dictionary<string, int> WantsOf(PopulationBot bot, CharacterRecord record)
    {
        var wants = new Dictionary<string, int>(StringComparer.Ordinal);
        PopulationWorld world = _population.World;
        RecordProgress progress = _population.Progress;
        foreach (RecipeDefinition recipe in world.Recipes)
            if (progress.SkillLevel(record, recipe.Category) is > 0 and var level && level >= recipe.SkillLevel)
                foreach (RecipeIngredient ingredient in recipe.Ingredients)
                    if (!world.ShopItems.Contains(ingredient.Name)) wants[ingredient.Name] = 10;
        if (bot.Persona is "trader" or "pirate") wants[ClientSession.ProvisionItem] = 10;
        if (bot.Persona == "trader")
        {
            _tradeGoods ??= world.Ports.SelectMany(p => p.Market.Produces.Keys).ToHashSet();
            foreach (string good in _tradeGoods) wants[good] = 20;
        }
        return wants;
    }

    public IEnumerable<string> Interests()
    {
        Refresh();
        return _sample.SelectMany(s => s.Wants.Keys).Distinct();
    }

    public (double Units, double AverageBid) Demand(string item, double marketPrice)
    {
        Refresh();
        if (_sample.Count == 0) return (0, 0);
        long npcSell = MarketPricing.Of(_context).NpcSell(item);
        bool potion = _context.Data.HealOf(item) > 0;
        double units = 0, bids = 0;
        int wanting = 0;
        foreach ((TraderKind kind, Dictionary<string, int> wants) in _sample)
        {
            int most = wants.GetValueOrDefault(item);
            if (most <= 0 && potion) most = 5;
            if (most <= 0) continue;
            units += most;
            bids += MarketPriceRules.Bid(marketPrice, kind, npcSell);
            wanting++;
        }
        return (units * _scale, wanting > 0 ? bids / wanting : 0);
    }

    public (TraderKind Kind, double Roll, bool NeedsSilver)? Seller(string name)
    {
        if (_population.Bot(name) is not { } bot) return null;
        CharacterRecord? record = _population.Record(bot);
        return (MarketPriceRules.KindOf(bot.Seed), Roll(bot), record != null && record.Money < ShortOfSilver);
    }

    /// <summary>A bot's own spread inside its personality's asking range (0..1, from its seed).</summary>
    public static double Roll(PopulationBot bot) => ((bot.Seed >> 11) & 1023) / 1023.0;
}
