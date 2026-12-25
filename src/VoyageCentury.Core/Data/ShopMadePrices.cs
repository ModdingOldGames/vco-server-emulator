using VoyageCentury.Core.Protocol.Packets;
using VoyageCentury.Core.Sessions;

namespace VoyageCentury.Core.Data;

/// <summary>
/// [OpenVCO] What a merchant pays at most for clothes and arms whose materials all stand on merchants' shelves: the materials and a
/// wage. The recipes and most list prices are 0.70's, but at half the list price a tailor of level 51 turned 7,240 silver of cloth
/// into 225,000 every five seconds, without ever leaving the shop. The wage of one try is what hunting pays in the time it takes
/// (EconomyRules.CraftSilverPerHour), at the best chance a crafter can reach; so no such recipe earns more than hunting at its
/// level, and one that already earned no more keeps its price. The list price stays: for the shops, the bots and trade between players.
/// </summary>
public static class ShopMadePrices
{
    /// <summary>Seconds between two tries besides the recipe's own time (the click, the answer) [estimate, on the fast side].</summary>
    public const double PauseSeconds = 1;

    /// <summary>Article -> the most a merchant pays for one; only the articles whose usual price is higher.</summary>
    public static Dictionary<string, int> Of(EconomyRules rules, RecipeBook book, ItemData items, IEnumerable<NpcDefinition> npcs)
    {
        var caps = new Dictionary<string, int>(StringComparer.Ordinal);
        if (rules.CraftSilverPerHour.Count == 0) return caps;
        var made = new List<RecipeDefinition>();
        var shelves = npcs.Where(npc => npc.Shop != null && npc.Event.Length == 0).SelectMany(npc => npc.Shop!.Values).SelectMany(page => page)
            .Where(item => ItemCatalog.Number(item, "ItemType") != SeaPackets.ItemTypeGoods).ToHashSet(StringComparer.Ordinal); // bought trade goods stay in the ship's cabin, out of a crafter's reach
        foreach (RecipeDefinition recipe in book.All)
        {
            if (!ClientSession.Unstackable(recipe.Name) || !items.Goods.ContainsKey(recipe.Name)) continue;
            if (recipe.Ingredients.Count == 0 || !recipe.Ingredients.All(i => shelves.Contains(i.Name) && items.Goods.ContainsKey(i.Name))) continue;
            made.Add(recipe);
        }
        book.MadeOfShopGoods = made.Select(recipe => recipe.Name).ToHashSet(StringComparer.Ordinal); // before the prices: they count what a failure spoils
        foreach (RecipeDefinition recipe in made)
        {
            GoodsDefinition product = items.Goods[recipe.Name];
            int most = Cap(rules, book, recipe, name => ShopPrice(items.Goods[name]));
            if (most < (long)product.Price * rules.SellBackPercent / 100) caps[recipe.Name] = most;
        }
        return caps;
    }

    private static int ShopPrice(GoodsDefinition goods) => goods.ShopPrice > 0 ? goods.ShopPrice : goods.Price;

    /// <summary>What one try uses up on average at a chance (1 = never fails); a failure spoils whole pieces only, rounded down
    /// for each material as ClientSession takes them.</summary>
    public static double Used(RecipeBook book, RecipeDefinition recipe, Func<string, int> price, double chance)
        => recipe.Ingredients.Sum(i => (double)price(i.Name) * (chance * i.Amount + (1 - chance) * (i.Amount * book.FailureLossPercent(recipe) / 100)));

    private static int Cap(EconomyRules rules, RecipeBook book, RecipeDefinition recipe, Func<string, int> price)
    {
        double chance = BestChance(book, recipe) / 100.0;
        return (int)Math.Clamp(Math.Floor((Used(book, recipe, price, chance) + Wage(rules, book, recipe)) / chance / Math.Max(1, recipe.Amount)), 1, int.MaxValue);
    }

    /// <summary>The best chance any crafter reaches: far above the recipe's level, its success stunt at 10 and the craft's knowledge.</summary>
    public static int BestChance(RecipeBook book, RecipeDefinition recipe)
        => Math.Min(100, book.Chance(recipe, 1000, book.Rules.SuccessStunts.ContainsKey(recipe.Category) ? 10 : 0)
            + (ClientSession.KnowledgeStunts.ContainsKey(recipe.Category) ? book.Rules.KnowledgeSuccessPercent : 0));

    /// <summary>Tries an hour, one straight after the other, by a worker far above the recipe's level.</summary>
    public static double TriesPerHour(RecipeBook book, RecipeDefinition recipe) => 3600 / (book.Rules.CraftMilliseconds(recipe, 1000) / 1000.0 + PauseSeconds);

    /// <summary>Silver one try earns.</summary>
    public static double Wage(EconomyRules rules, RecipeBook book, RecipeDefinition recipe) => HourlyAt(rules, recipe.SkillLevel) / TriesPerHour(book, recipe);

    /// <summary>EconomyRules.CraftSilverPerHour at a level, straight lines between its entries.</summary>
    public static double HourlyAt(EconomyRules rules, int level)
    {
        KeyValuePair<int, int> below = default, above = default;
        foreach (KeyValuePair<int, int> entry in rules.CraftSilverPerHour.OrderBy(e => e.Key))
        {
            if (entry.Key <= level) below = entry;
            else { above = entry; break; }
        }
        if (below.Key == 0) return above.Value;
        return above.Key == 0 ? below.Value : below.Value + (double)(above.Value - below.Value) * (level - below.Key) / (above.Key - below.Key);
    }
}
