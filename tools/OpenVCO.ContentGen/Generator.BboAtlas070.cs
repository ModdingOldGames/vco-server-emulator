using System.Globalization;

namespace OpenVCO.ContentGen;

/// <summary>
/// Gaps filled from the BBO Atlas item catalogue (a 2026-12 export of a later Bounty Bay Online client and server: item
/// records keyed like ours, 629 of them observed from the live BBO server with their properties). The derived table is
/// data/game/research-070/bbo/bbo_atlas_items_070.csv, made by tools/research/bbo_atlas_items.py; the rules, the conflicts
/// left alone and the categories not imported are in docs/research/bbo-atlas-items.md. 0.70 and sourced values win: only
/// rows whose decision is "apply" are used, and each only fills a value of ours that was an estimate or a placeholder:
/// <list type="bullet">
/// <item>Photo: the icon the BBO server sends replaces an estimated icon of a generated article (BBO and 0.70 share the icon
/// set; every taken icon is byte-identical in both installs). The row's "ours" must still be what the article wears, so a
/// later sourced icon is never overwritten. Hand-made icons are reported only.</item>
/// <item>Tool tiers (pickaxes, felling axes, hammers, vessels): level 1 / 4 / 7, the skill requirement 1 / 31 / 61 and
/// the weight, where ours was the hand-made default (the BBO ladder equals the 2007 Hoe tooltip on every value).</item>
/// <item>Telescopes: durability 30 where ours had none (our first telescope's value).</item>
/// </list>
/// Prices, stats and BBO zeros are never taken. Values go to items.json ItemPropsResearch with their provenance in Sources.
/// </summary>
public sealed partial class Generator
{
    private const string BboAtlasTag = "BBO Atlas item catalogue 2026-12 (BBO server observation)";

    private void ApplyBboAtlas070()
    {
        string path = Path.Combine(_gameFolder, "research-070", "bbo", "bbo_atlas_items_070.csv");
        if (!File.Exists(path))
        {
            _notes.Add("BBO Atlas items: " + path + " missing; nothing filled");
            return;
        }
        int photos = 0, props = 0, stale = 0;
        foreach (ItemCsv.Row row in ItemCsv.Read(path))
        {
            if (row["decision"] != "apply") continue;
            string key = row["key"], property = row["property"], value = row["bbo"];
            string tag = $"{BboAtlasTag} [{row["confidence"]}]: {row["reason"]} (was {(row["ours"].Length > 0 ? row["ours"] : "none")})";
            if (property == "Photo")
            {
                if (HandHasGoods(key) || !_goods.TryGetValue(key, out GoodsOut? goods) || row.Int("ours") is not int was || row.Int("bbo") is not int photo)
                { stale++; continue; }
                if (goods.Photo != was) { if (goods.Photo != photo) stale++; continue; }
                goods.Photo = photo;
                string line = $"photo {photo} (was {was}): {tag}";
                _goodsSources[key] = _goodsSources.TryGetValue(key, out string? old) && old.Length > 0 ? old + " | " + line : line;
                photos++;
                continue;
            }
            object parsed = property switch
            {
                "NeedSkill" => value,
                "Weight" => double.Parse(value, CultureInfo.InvariantCulture),
                _ => (object)int.Parse(value, CultureInfo.InvariantCulture),
            };
            Research(key, property, parsed, tag);
            if (property == "DFGMax") Research(key, "DFG", parsed, BboAtlasTag + ": DFG = DFGMax (a new copy is whole)");
            props++;
        }
        _notes.Add($"BBO Atlas items: {photos} estimated icons replaced, {props} tool / telescope properties filled, {stale} rows skipped (our value changed since the table was made) from bbo_atlas_items_070.csv");
    }
}
