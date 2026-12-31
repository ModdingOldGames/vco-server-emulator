using System.Globalization;

namespace OpenVCO.ContentGen;

/// <summary>
/// Equipment durability, weight and the quest-gear stats checked against the BBO-Wiki research notebook and the 2009
/// Japanese wiki (data/game/research-070/items/gear_bbo_wiki_070.csv, made by tools/research/bbo_wiki_gear.py; the model and
/// every decision: docs/gear-progression.md, docs/research/bbo-wiki-crossref-items.md).
/// <list type="bullet">
/// <item>BBO kept the 0.70 shop gear unchanged: on every one of the 72 values the BBO live tooltips and the 2009 wiki share
/// (attack, level, durability, weight of shop weapons) they agree, and BBO shop attack/defence equal our 0.70 values. So
/// durability (DFG/DFGMax) and weight come from the 2009 wiki row, else the BBO tooltip of the article, else the class
/// model (weapon type x quality variant, outfit / hat / jewellery family) [estimate]; only where ours was the old
/// placeholder (DFGMax 100, weapon weight 3, clothes 2, hat 1).</item>
/// <item>Quest jewellery (EspRes001xxx): BBO stats and level, the only direct numbers there are [bbo, medium].</item>
/// <item>Quest weapons and outfits (ZZB): BBO raised early quest gear (a Lv 1 quest sword has attack 26 there, the 0.70 Lv 1
/// shop swords 4-8), so BBO is only an upper bound: a stat of ours above it comes down to it.</item>
/// </list>
/// The values go to items.json "ItemPropsResearch" (laid over hand-made and generated item properties by ItemCatalog) with
/// the provenance in "Sources".
/// </summary>
public sealed partial class Generator
{
    private void ApplyGearBboWiki070()
    {
        string path = Path.Combine(_gameFolder, "research-070", "items", "gear_bbo_wiki_070.csv");
        if (!File.Exists(path))
        {
            _notes.Add("gear BBO-Wiki: " + path + " missing; gear durability and weight keep their placeholders");
            return;
        }
        var counts = new SortedDictionary<string, int>(StringComparer.Ordinal);
        // The 76 better kinds of the plain weapons (Broad, Light, High-Level, Rapid-fire, Accurate), copies of the plain ones until
        // 2026-12-29: attack and needed skill, five of them BBO's, the others known only from a later version (low trust).
        string variants = Path.Combine(_gameFolder, "research-070", "items", "made_weapon_variants_070.csv");
        IEnumerable<ItemCsv.Row> rows = ItemCsv.Read(path);
        if (File.Exists(variants)) rows = rows.Concat(ItemCsv.Read(variants));
        foreach (ItemCsv.Row row in rows)
        {
            string key = row["key"], property = row["property"];
            string tag = $"{row["source"]} [{row["confidence"]}] ({row["decision"]}; was {(row["old"].Length > 0 ? row["old"] : "none")})";
            object value = property == "Weight"
                ? double.Parse(row["value"], CultureInfo.InvariantCulture)
                : (object)(int)Math.Round(double.Parse(row["value"], CultureInfo.InvariantCulture));
            Research(key, property, value, "gear BBO-Wiki: " + tag);
            if (property == "DFGMax") Research(key, "DFG", value, "gear BBO-Wiki: DFG = DFGMax (a new copy is whole)");
            string bucket = property + " " + row["decision"];
            counts[bucket] = counts.GetValueOrDefault(bucket) + 1;
        }
        _notes.Add("gear BBO-Wiki: " + string.Join(", ", counts.Select(p => $"{p.Value} {p.Key}")));
    }
}
