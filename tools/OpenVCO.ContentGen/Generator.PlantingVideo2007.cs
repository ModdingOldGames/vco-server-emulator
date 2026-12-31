using System.Text.Json;
using System.Globalization;

namespace OpenVCO.ContentGen;

/// <summary>
/// Item data from the planting video (YouTube "Voyage Century Plant guide HD 2007", channel AndromedaDiablo, IGG English
/// client; docs/systems-070.md Planting, "Video reference"). The tooltips it shows are 2007-era item data, [medium]:
/// <list type="bullet">
/// <item>0:35 "Hoe / Weight 5.00 / Level 4 / Durability 3411 / 5000 / Attack 1 / Skill requirement: Planting Level 31 /
/// Necessity for planting, unrepairable." (IDName00003404);</item>
/// <item>1:34 "Sisal Seed / Weight 0.10 / Single Unit Weight 0.10 / Level 5 / Special Skill requirement: Botany Study 5";</item>
/// <item>10:06 "Sisal Hemp / Weight 1.00 (2) / Single Unit Weight 0.50 / Level 5 / Textiles".</item>
/// </list>
/// The other hoe tiers follow the Hoe [estimate]: a tier's level is the first seed level it adds (Inferior Hoe 1, Hoe 4 as
/// shown, High-level Hoe 8, after the caps 3 / 7 of itemprops GatherLevelMax), its Planting requirement 1 + (level - 1) x 10
/// (the Hoe's 31 at level 4 fits that rule), weight 5 like the Hoe, durability scaled from the Hoe's 5000 by the old tier
/// ratio 2 : 5 : 10. The other seeds and crops take the Sisal weights [estimate]; Sisal Hemp also its level 5. Crops that are
/// trade goods (Isatis Root, Coffee, Ginseng, Reishi, Pure White Lotus: GoodsType "Trade Goods", bale weights 20-35 from
/// Sina 2005 / the fandom list, see ResearchWeight) keep their sourced hold weight: a 0.50 estimate there let a ship carry
/// 40-70 times as much, and read as an integer it is 0.
/// The values go to items.json "ItemPropsResearch", which the server lays over the hand-made itemprops.json property by
/// property (ItemCatalog), with the provenance in "Sources".
/// </summary>
public sealed partial class Generator
{
    private const string PlantingVideoTag = "planting video 2007 [medium]";

    /// <summary>Research values that override hand-made item properties: item key -> property -> value.</summary>
    private readonly SortedDictionary<string, SortedDictionary<string, object>> _researchProps = new(StringComparer.Ordinal);

    private void Research(string key, string property, object value, string source)
    {
        if (!_researchProps.TryGetValue(key, out SortedDictionary<string, object>? props)) _researchProps[key] = props = new(StringComparer.Ordinal);
        if (property == "Weight" && Convert.ToDouble(value, CultureInfo.InvariantCulture) <= 0)
            throw new InvalidOperationException($"research weight {value} for {key}: an article weighs more than 0 ({source})");
        props[property] = value;
        string line = $"{property} {Convert.ToString(value, CultureInfo.InvariantCulture)}: {source}";
        _goodsSources[key] = _goodsSources.TryGetValue(key, out string? old) && old.Length > 0 ? old + " | " + line : line;
    }

    /// <summary>The Level a seed or crop has so far, hand-made articles first (0: none).</summary>
    private int SeedLevel(string key)
    {
        if (_handProps.TryGetProperty(key, out JsonElement hand) && hand.TryGetProperty("Level", out JsonElement own)) return own.GetInt32();
        return _itemProps.TryGetValue(key, out Dictionary<string, object>? props) && props.TryGetValue("Level", out object? level)
            ? Convert.ToInt32(level is JsonElement e ? e.GetInt32() : level, CultureInfo.InvariantCulture) : 0;
    }

    private void ApplyPlantingVideo2007()
    {
        // the hoes: Inferior Hoe, Hoe (shown), High-level Hoe
        (string Key, int Level, int Durability, bool Shown)[] hoes =
        {
            ("IDName00003403", 1, 2000, false),
            ("IDName00003404", 4, 5000, true),
            ("IDName00003405", 8, 10000, false),
        };
        foreach ((string key, int level, int durability, bool shown) in hoes)
        {
            string tag = shown ? PlantingVideoTag + " (0:35 Hoe tooltip)" : $"{PlantingVideoTag} Hoe, this tier [estimate: tier level = first seed level it adds, Planting 1 + (L - 1) x 10, durability by the tier ratio 2 : 5 : 10]";
            Research(key, "Weight", 5.0, shown ? tag : $"{PlantingVideoTag} Hoe 5.00 [estimate: same for every tier]");
            Research(key, "Level", level, tag);
            Research(key, "DFG", durability, tag);
            Research(key, "DFGMax", durability, tag);
            Research(key, "NeedSkill", "SKILL_PLANTING", tag);
            Research(key, "NeedSkillLevel", 1 + (level - 1) * 10, tag);
        }
        // seeds IDName00004413-4445 (no 4415 Wool, 4417 Cashmere) and their crops (seed - 4167; Linen 4413 -> 245, as 246 is
        // Rabbit hair; OpenVCO.Bots Crops070)
        for (int seed = 4413; seed <= 4445; seed++)
        {
            if (seed is 4415 or 4417) continue;
            string seedKey = "IDName" + seed.ToString("D8", CultureInfo.InvariantCulture);
            string cropKey = "IDName" + (seed == 4413 ? 245 : seed - 4167).ToString("D8", CultureInfo.InvariantCulture);
            bool sisal = seed == 4416;
            bool tradeGood = _itemProps.TryGetValue(cropKey, out Dictionary<string, object>? cropProps)
                && cropProps.TryGetValue("GoodsType", out object? goodsType) && goodsType as string == "Trade Goods";
            Research(seedKey, "Weight", 0.1, sisal ? PlantingVideoTag + " (1:34 Sisal Seed tooltip)" : PlantingVideoTag + " Sisal Seed 0.10 [estimate: same for every seed]");
            if (!tradeGood) Research(cropKey, "Weight", 0.5, sisal ? PlantingVideoTag + " (10:06 Sisal Hemp tooltip, single unit weight)" : PlantingVideoTag + " Sisal Hemp 0.50 [estimate: same for every crop]");
            if (sisal) Research(cropKey, "Level", 5, PlantingVideoTag + " (10:06 Sisal Hemp tooltip)");
            // The video's Sisal seed and crop show one level, and so do the crops BBO live showed (Rosemary and Catnip 2, Thymus and Jute 3,
            // Recovery Leaf and Graceful Jessamine 4, Spun Gold 8): a crop shows its seed's level. Trade goods keep their trade grade,
            // which the trader's access rule reads.
            else if (!tradeGood && SeedLevel(seedKey) is > 0 and int level && level != SeedLevel(cropKey))
                Research(cropKey, "Level", level, "the level of its seed; BBO live shows the same for seven crops (docs/research/bbo-deep/econ.md) [medium]");
        }
        // Fine Wool has no seed: its place in the textile series (245 Linen 1 ... 254 level 10), as BBO live shows it
        Research(FineWool, "Level", 6, "BBO live article data: material level 6 (docs/bbo-ingest-1229.md) [bbo-live]");
        _notes.Add($"planting video 2007: research item properties for {_researchProps.Count} articles (hoes, seeds, crops) in items.json ItemPropsResearch");
    }
}
