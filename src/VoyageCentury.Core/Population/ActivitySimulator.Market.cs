using OpenVCO.Bots.Knowledge;
using VoyageCentury.Core.Data;
using VoyageCentury.Core.Economy;
using VoyageCentury.Core.Persistence;
using VoyageCentury.Core.Sessions;

namespace VoyageCentury.Core.Population;

/// <summary>
/// Market drive (docs/market-prices.md "Market drive"): market prices feed back into what a bot works at. A profit-driven bot
/// (MarketPriceRules.ProfitDrive by its TraderKind: Greedy most, Quick sellers and Balanced less, Cautious never) estimates the
/// silver per hour of gathering or crafting articles it can produce, at today's market price and at the article's reference
/// value. When the market pays clearly more than usual (<see cref="FocusGain"/>) it commits to that article for a few hours
/// (<see cref="FocusMinSeconds"/>..<see cref="FocusMaxSeconds"/>), which raises the weight of Gather / Craft in its choice and
/// points PlanGather / PlanCraft at it; it lists what it made first when it unloads or goes to the auction house. More
/// producers mean more lots, the supply side of the market model pulls the price back and the drive fades. Each bot looks
/// at a random handful of articles with its own noise, and expects the price to sag with every other bot already producing
/// it, so not every bot chases the same spike.
/// </summary>
public sealed partial class ActivitySimulator
{
    /// <summary>[estimate] Hours a bot stays committed to a market focus.</summary>
    public const long FocusMinSeconds = 2 * 3600, FocusMaxSeconds = 6 * 3600;
    /// <summary>[estimate] The market must pay this much over the usual (reference-price) profit to draw a bot.</summary>
    public const double FocusGain = 1.3;
    /// <summary>[estimate] A committed bot switches early only to an article paying this much more than its focus.</summary>
    public const double SwitchGain = 1.5;
    /// <summary>[estimate] Silver per hour below which no market chance is worth a change of work.</summary>
    public const double FocusFloor = 60;
    /// <summary>[estimate] Each other bot already producing an article makes a bot expect this much less of its price.</summary>
    public const double CrowdingPerProducer = 0.15;
    /// <summary>[estimate] Seconds before a bot with no market focus looks again.</summary>
    public const long FocusRecheckSeconds = 1800;
    /// <summary>Articles a bot weighs at one look (a random handful of what it can produce).</summary>
    public const int FocusCandidates = 8;

    private readonly Dictionary<string, (string Item, long Until)> _focus = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, double> _focusNormal = new(StringComparer.OrdinalIgnoreCase);

    private MarketLedger Ledger => MarketLedger.Of(_context);
    private MarketPricing Pricing => MarketPricing.Of(_context);

    /// <summary>Bots committed to producing an article now (the market drive's crowding and the reports).</summary>
    public int Producers(string item, long now) => _focus.Values.Count(f => f.Item == item && f.Until > now);

    /// <summary>A bot's asking price for a fresh lot (its personality around the market price, MarketPriceRules).</summary>
    private long BotAsk(PopulationBot bot, CharacterRecord record, string item, ItemStack? copy = null)
        => Ledger.BotAsk(item, MarketPriceRules.KindOf(bot.Seed), MarketParticipants.Roll(bot), record.Money < MarketParticipants.ShortOfSilver, copy: copy);

    /// <summary>The recipes the bot can make now from what it carries.</summary>
    private List<RecipeDefinition> CraftableRecipes(CharacterRecord record)
    {
        Func<string, int> spare = SpareArticles(record);
        return _world.Recipes.Where(r => _progress.SkillLevel(record, r.Category) >= r.SkillLevel && KnowsRecipe(record, r) && OwnedTool(record, r) != null && !SlotItemGlut(record, r.Name)
                                     && r.Ingredients.All(i => spare(i.Name) >= i.Amount)).ToList();
    }

    /// <summary>The recipe of the bot's market focus among <paramref name="recipes"/> (null: no craft focus or none makes it).</summary>
    private static RecipeDefinition? FocusRecipe(PopulationBot bot, IEnumerable<RecipeDefinition> recipes)
        => bot.MarketFocusKind == Craft && bot.MarketFocus.Length > 0 ? recipes.FirstOrDefault(r => r.Name == bot.MarketFocus) : null;

    /// <summary>A market chance: produce Item by Kind, silver per hour at market prices and at reference prices.</summary>
    public sealed record MarketChance(string Kind, string Item, double Market, double Normal);

    /// <summary>
    /// Raises the weight of the work the bot's market focus needs (choosing or keeping a focus first). Hysteresis: a focus is
    /// kept until its time is up unless another article pays <see cref="SwitchGain"/> times more; without a focus the bot
    /// looks again every <see cref="FocusRecheckSeconds"/>.
    /// </summary>
    private void AddMarketDrive(List<(string Kind, double Weight)> options, PopulationBot bot, CharacterRecord record, long now, Random random)
    {
        if (!_settings.MarketDrive || !Market) return;
        double drive = MarketPriceRules.ProfitDrive(MarketPriceRules.KindOf(bot.Seed));
        if (drive <= 0) return;
        bool committed = bot.MarketFocus.Length > 0 && now < bot.MarketFocusUntil;
        if (!committed && now >= bot.MarketFocusUntil || committed && random.NextDouble() < 0.1)
        {
            MarketChance? best = BestMarketChance(bot, record, now, random);
            if (best != null && (!committed || best.Item == bot.MarketFocus || best.Market > bot.MarketFocusProfit * SwitchGain))
            {
                if (best.Item != bot.MarketFocus) bot.Note($"market: {Data.NameOf(best.Item)} pays {best.Market:F0}/h (usually {best.Normal:F0}/h), {best.Kind.ToLowerInvariant()}ing it", now);
                bot.MarketFocus = best.Item;
                bot.MarketFocusKind = best.Kind;
                bot.MarketFocusProfit = best.Market;
                bot.MarketFocusUntil = now + FocusMinSeconds + (long)(random.NextDouble() * (FocusMaxSeconds - FocusMinSeconds));
                _focus[bot.Name] = (best.Item, bot.MarketFocusUntil);
                _focusNormal[bot.Name] = best.Normal;
                bot.Count("market focus");
            }
            else if (!committed)
            {
                bot.MarketFocus = bot.MarketFocusKind = "";
                bot.MarketFocusProfit = 0;
                bot.MarketFocusUntil = now + FocusRecheckSeconds;
                _focus.Remove(bot.Name);
            }
            committed = bot.MarketFocus.Length > 0 && now < bot.MarketFocusUntil;
        }
        if (!committed) return;
        _focus[bot.Name] = (bot.MarketFocus, bot.MarketFocusUntil);
        double ratio = bot.MarketFocusProfit / Math.Max(1, _focusNormal.TryGetValue(bot.Name, out double normal) ? normal : bot.MarketFocusProfit / 2);
        double boost = drive * Math.Clamp((ratio - 1) * 2, 0.5, 3);
        int at = options.FindIndex(o => o.Kind == bot.MarketFocusKind);
        if (at >= 0) options[at] = (options[at].Kind, options[at].Weight + boost);
        else options.Add((bot.MarketFocusKind, boost));
        // a bag full of what it made goes to market
        if (_progress.Count(record, bot.MarketFocus) >= 10) options.Add((Auction, drive * 1.5));
    }

    /// <summary>The best market chance of a random handful the bot looks at (null: none pays enough over the usual).</summary>
    public MarketChance? BestMarketChance(PopulationBot bot, CharacterRecord record, long now, Random random)
    {
        MarketChance? best = null;
        foreach (MarketChance chance in Chances(bot, record, FocusCandidates, random))
        {
            double expected = chance.Market / (1 + CrowdingPerProducer * Producers(chance.Item, now)) * (0.8 + 0.4 * random.NextDouble());
            if (expected < FocusFloor || expected < chance.Normal * FocusGain) continue;
            if (best == null || expected > best.Market) best = chance with { Market = expected };
        }
        return best;
    }

    /// <summary>
    /// Silver per (simulated) hour of producing each article the bot can: gathering at the nodes its skills and tools work
    /// (attempts per hour x success chance x the price of the best yields; a node outside its home port loses a fifth to the
    /// walk) and crafting the recipes it can make or buy materials for (successes per hour x product price, less materials:
    /// shop articles at the shop price, the rest at the market price; failures lose their share). Market = today's market
    /// prices less the auction house's cut; Normal = reference prices.
    /// </summary>
    private IEnumerable<MarketChance> Chances(PopulationBot bot, CharacterRecord record, int most, Random? random)
    {
        var found = new List<MarketChance>();
        int home = Location(bot, record, Ledger.Clock()).Scene / 1000;
        double cut = 1 - Systems070Directory.AuctionCutPercent / 100.0;
        GatheringRules rules = _world.Gameplay.Gathering;
        CharacterRules body = Data.Rules.Character;
        double spPerSecond = 100.0 * body.SpRegenerationPermille / 1000.0 / Math.Max(1, body.RegenerationSeconds);
        foreach (ResourceNode node in _world.Nodes)
        {
            int level = _progress.SkillLevel(record, node.Skill);
            if (level <= 0 || node.Tools.Count > 0 && !node.Tools.Any(tool => Owned(record, tool))) continue;
            int cap = ToolCap(record, node);
            int study = ClientSession.StudyStunt(node.Skill) is { } key ? Math.Max(1, record.UniqueSkills.FirstOrDefault(e => e.Key == key)?.Level ?? 0) : int.MaxValue;
            double seconds = Math.Max(rules.Interval(node.Skill) / 1000.0, rules.SpCost / Math.Max(0.01, spPerSecond)) + (node.Skill == "SKILL_PLANTING" ? 4 : 0);
            double attempts = 3600 * _settings.Pacing / seconds * (node.Scene / 1000 == home ? 1 : 0.8);
            foreach (var (y, probability) in GatheringRules.Distribution(node.Yields))
            {
                if (!rules.CanCollect(y.Level, level, study, cap) || Pricing.IsProvision(y.Item) || MarketLedger.TradeGood(y.Item)) continue;
                double share = attempts * probability * rules.Chance(level, y.Level, node.Skill) / 100.0;
                found.Add(new MarketChance(Gather, y.Item, share * Ledger.PriceOf(y.Item) * cut, share * Pricing.Reference(y.Item)));
            }
        }
        RecipeBook book = Book;
        foreach (RecipeDefinition recipe in _world.Recipes)
        {
            int level = _progress.SkillLevel(record, recipe.Category);
            if (level <= 0 || level < recipe.SkillLevel || Pricing.IsProvision(recipe.Name) || MarketLedger.TradeGood(recipe.Name) || SlotItemGlut(record, recipe.Name)) continue;
            if (!KnowsRecipe(record, recipe) && !_world.ShopItems.Contains(recipe.Drawing)) continue;
            if (OwnedTool(record, recipe) == null && ShopTool(record, recipe) == null) continue;
            double success = book.Chance(recipe, level, CraftStuntLevel(record, recipe)) / 100.0;
            double loss = success + (1 - success) * book.FailureLossPercent(recipe) / 100.0;
            double perHour = 3600.0 * _settings.Pacing / (recipe.Seconds + 6);
            double Cost(bool market) => recipe.Ingredients.Sum(i => i.Amount * (_world.ShopItems.Contains(i.Name) ? Data.PriceOf(i.Name)
                : market ? Ledger.PriceOf(i.Name) : Pricing.Reference(i.Name)));
            int amount = Math.Max(1, recipe.Amount);
            double marketProfit = perHour * (success * amount * Ledger.PriceOf(recipe.Name) * cut - loss * Cost(true));
            double normalProfit = perHour * (success * amount * Pricing.Reference(recipe.Name) - loss * Cost(false));
            found.Add(new MarketChance(Craft, recipe.Name, marketProfit, Math.Max(1, normalProfit)));
        }
        // the same article from several nodes or recipes: the best way to make it
        var each = found.GroupBy(c => (c.Kind, c.Item)).Select(g => g.MaxBy(c => c.Market)!).ToList();
        if (random == null || each.Count <= most) return each;
        return each.OrderBy(_ => random.Next()).Take(most).ToList();
    }
}
