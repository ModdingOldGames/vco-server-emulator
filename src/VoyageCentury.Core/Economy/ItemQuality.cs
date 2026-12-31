using System.Globalization;
using VoyageCentury.Core.Data;
using VoyageCentury.Core.Persistence;
using VoyageCentury.Core.Population;
using VoyageCentury.Core.Sessions;

namespace VoyageCentury.Core.Economy;

/// <summary>
/// What makes one copy of an article worth more or less than a plain one (docs/market-prices.md "Item quality"): the crafted
/// bonus on its main stat (ItemStack.Bonus: "Fine work: attack +N", AddAT on weapons, AddDF on clothes and hats) and its wear
/// (ItemStack.Wear / MaxLoss against the catalogue DFGMax). 0.70 has no other per-copy quality: no workmanship grades or
/// prefixes on crafted copies (the crafting result only names the bonus), no gems or enchantments, and its refined /
/// "(Superior)" / "(Ordinary)" articles are separate catalogue articles with their own market price, not grades of one.
/// </summary>
public static class ItemQuality
{
    /// <summary>
    /// Value exponent of attack: 0.70 NPC shop prices of weapons (kinds 5-8, novice / officer / quest copies left out, 259
    /// articles) grow as AddAT ^ 1.61 inside each weapon kind (pooled log-log fit of items.json Price against itemprops AddAT,
    /// e.g. Cutlass 4 at 1,300 to High-level Cutlass 6 at 2,600). A copy with +p attack is valued as the article with that
    /// much more attack: base x ((AT + p) / AT) ^ 1.6. [derived from the 0.70 price list]
    /// </summary>
    public const double AttackExponent = 1.6;

    /// <summary>Value exponent of defence: the same fit over clothes and hats (kinds 3-4, 328 articles) gives AddDF ^ 1.82.
    /// [derived from the 0.70 price list]</summary>
    public const double DefenceExponent = 1.8;

    /// <summary>[estimate] The most a crafted bonus adds: +100 % of the plain copy's price (bots neither ask nor pay more for a
    /// bonus, however large; a +20 bonus on a 4-attack cutlass would otherwise be priced at 30 times the article).</summary>
    public const double MaxBonusMarkup = 1.0;

    /// <summary>[estimate] Value of a copy worn down to 0 durability, as a share of a new one (it can still be repaired; 0.70
    /// shops pay the same for a worn copy, so no source gives a number). Linear in between.</summary>
    public const double WornValue = 0.5;

    /// <summary>The main stat a crafted bonus goes on: AddAT for weapons, AddDF for clothes and hats; "" for anything else
    /// (craft and gathering tools have no bonus, ClientSession.CraftBonus).</summary>
    public static string BonusStat(string item) => RecordProgress.GearClass(item) switch
    {
        1 when !ClientSession.CraftTool(item) && !ClientSession.GatheringTool(item) => "AddAT",
        2 or 3 => "AddDF",
        _ => "",
    };

    /// <summary>
    /// A crafted copy's bonus (FineWorkRules, the players' and the bots' rule): at least one point, and by the crafter's lead over the
    /// recipe a chance of more; null when the product has no bonus stat.
    /// </summary>
    public static Dictionary<string, int>? RollCraftBonus(FineWorkRules rules, string product, int skillLevel, int recipeLevel, Random random)
    {
        string stat = BonusStat(product);
        if (stat.Length == 0) return null;
        int points = rules.Roll(ItemCatalog.Number(product, stat), skillLevel, recipeLevel, random);
        return points > 0 ? new Dictionary<string, int> { [stat] = points } : null;
    }

    /// <summary>The most a crafter of this skill can add to the product (0 = the product has no bonus stat).</summary>
    public static int MostCraftBonus(FineWorkRules rules, string product, int skillLevel, int recipeLevel)
        => BonusStat(product) is { Length: > 0 } stat ? rules.Most(ItemCatalog.Number(product, stat), skillLevel, recipeLevel) : 0;

    /// <summary>The copy differs from a plain new one (a crafted bonus or wear).</summary>
    public static bool Distinct(ItemStack? copy)
        => copy != null && (copy.Bonus is { Count: > 0 } && copy.Bonus.Values.Any(v => v != 0) || copy.Wear > 0 || copy.MaxLoss > 0 || copy.Pet != null);

    /// <summary>More pieces of an article go onto this stack: a plain one of the same article and origin. Found goods never mix with
    /// others (FoundGoods), so nobody's full-price pieces lose value and no found piece gains any.</summary>
    public static bool TakesMore(ItemStack held, string name, bool found) => held.Name == name && held.Found == found && held.SellsFor == 0 && !Distinct(held);

    /// <summary>Value factor of the bonus alone (1 = none): the product of ((stat + bonus) / stat) ^ exponent, uncapped.</summary>
    public static double BonusFactor(string item, IReadOnlyDictionary<string, int>? bonus)
    {
        if (bonus == null) return 1;
        double factor = 1;
        foreach ((string stat, int points) in bonus)
        {
            if (points == 0) continue;
            double exponent = stat == "AddAT" ? AttackExponent : stat == "AddDF" ? DefenceExponent : 0;
            if (exponent <= 0) continue;
            double basis = Math.Max(1, ItemCatalog.Number(item, stat));
            factor *= Math.Pow(Math.Max(0.1, (basis + points) / basis), exponent);
        }
        return factor;
    }

    /// <summary>Value factor of the copy's condition (1 = new): WornValue at 0 durability, linear up to the catalogue DFGMax
    /// (durability lost for good to repairs counts as wear).</summary>
    public static double ConditionFactor(string item, int wear, int maxLoss)
    {
        int max = ItemCatalog.Number(item, "DFGMax");
        if (max <= 0 || wear <= 0 && maxLoss <= 0) return 1;
        double left = Math.Clamp(max - maxLoss - wear, 0, max) / (double)max;
        return WornValue + (1 - WornValue) * left;
    }

    public static double ConditionFactor(ItemStack copy) => ConditionFactor(copy.Name, copy.Wear, copy.MaxLoss);

    /// <summary>Share of durability left, 0..100 (100 for articles without durability).</summary>
    public static int ConditionPercent(string item, int wear, int maxLoss)
    {
        int max = ItemCatalog.Number(item, "DFGMax");
        return max <= 0 ? 100 : (int)Math.Round(100.0 * Math.Clamp(max - maxLoss - wear, 0, max) / max);
    }

    /// <summary>
    /// The words a tooltip and the market window use: "Fine work, +2 attack", "worn 60 %", both joined by ", "; "" for a plain
    /// new copy. "Fine work" is the crafting result's own wording (ClientSession.MakeItem).
    /// </summary>
    public static string Label(string item, IReadOnlyDictionary<string, int>? bonus, int wear, int maxLoss)
    {
        var parts = new List<string>();
        if (bonus != null && bonus.Any(b => b.Value != 0))
            parts.Add("Fine work, " + string.Join(", ", bonus.Where(b => b.Value != 0)
                .Select(b => b.Key is "AddAT" or "AddDF" ? $"{(b.Value > 0 ? "+" : "")}{b.Value.ToString(CultureInfo.InvariantCulture)} {(b.Key == "AddAT" ? "attack" : "defence")}"
                    : OpenVCO.Formats.I18n.GearPoints.Say(b.Key, b.Value, text => text)).Where(words => words.Length > 0)));
        if ((wear > 0 || maxLoss > 0) && ItemCatalog.Number(item, "DFGMax") > 0)
            parts.Add($"worn {ConditionPercent(item, wear, maxLoss).ToString(CultureInfo.InvariantCulture)} %");
        return string.Join(", ", parts);
    }

    public static string Label(ItemStack copy) => Label(copy.Name, copy.Bonus, copy.Wear, copy.MaxLoss);

    /// <summary>
    /// The copy a client's tooltip key describes: "&lt;item&gt;~&lt;AddAT&gt;.&lt;AddDF&gt;.&lt;DFG&gt;.&lt;DFGMax&gt;" are the values the item tip
    /// shows (ClientSession.ItemProperties adds the bonus to the catalogue stat and sends the copy's own DFG / DFGMax), so the
    /// bonus is the difference to the catalogue and the wear what DFG lacks. Null when the key names no article.
    /// </summary>
    public static ItemStack? FromShown(string key)
    {
        int tilde = key.IndexOf('~');
        if (tilde < 0) return new ItemStack { Name = key };
        string item = key[..tilde];
        string[] parts = key[(tilde + 1)..].Split('.');
        int Part(int i) => i < parts.Length && int.TryParse(parts[i], NumberStyles.Integer, CultureInfo.InvariantCulture, out int v) ? v : -1;
        var copy = new ItemStack { Name = item };
        var bonus = new Dictionary<string, int>();
        foreach ((string stat, int at) in new[] { ("AddAT", 0), ("AddDF", 1) })
        {
            int shown = Part(at), plain = ItemCatalog.Number(item, stat);
            if (shown > plain && plain > 0 && BonusStat(item) == stat) bonus[stat] = shown - plain;
        }
        if (bonus.Count > 0) copy.Bonus = bonus;
        int max = ItemCatalog.Number(item, "DFGMax"), dfg = Part(2), dfgMax = Part(3);
        if (max > 0)
        {
            if (dfgMax > 0 && dfgMax < max) copy.MaxLoss = max - dfgMax;
            if (dfg >= 0) copy.Wear = Math.Max(0, max - copy.MaxLoss - dfg);
        }
        return copy;
    }
}
