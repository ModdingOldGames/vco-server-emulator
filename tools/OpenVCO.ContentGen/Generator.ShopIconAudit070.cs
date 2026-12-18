namespace OpenVCO.ContentGen;

/// <summary>
/// The icon of every article a BBO merchant was seen selling, from data/game/research-070/items/shop_icon_audit_070.csv
/// (made by tools/analysis/shop_icon_audit.py from the BBO-Wiki world survey's shop-slot pictures, each matched against the
/// 0.70 icon set; method in docs/research/item-model-audit.md, "Shop icons"). The worn-article audit before it covered only
/// weapons, tools, hats and clothes; this pass fixes the consumables, pet goods, letter paper, medicine cabinets, drawings,
/// moulds, metals, ammunition, cannons and telescopes whose icon an older pass had guessed by family. It runs last among the
/// item passes and sets the icon of generated articles; hand-made ones (items.json, itemprops.json, pets.json) are written by
/// the script's --apply-hand and checked by ShopIconAuditTests like these.
/// </summary>
public sealed partial class Generator
{
    private void ApplyShopIconAudit070()
    {
        string path = Path.Combine(_gameFolder, "research-070", "items", "shop_icon_audit_070.csv");
        if (!File.Exists(path))
        {
            _notes.Add("shop icon audit: " + path + " missing; icons stay as they are");
            return;
        }
        int photos = 0, props = 0, hand = 0;
        foreach (ItemCsv.Row row in ItemCsv.Read(path))
        {
            // "ok" too: a run of the script after the fix finds the shop's icon already served and says ok, with the same photo
            if (row["verdict"] is not ("wrong icon" or "ok") || row.Int("photo") is not int photo) continue;
            string key = row["item_key"];
            string line = $"photo {photo}: shop icon audit [{row["confidence"]}]: {row["evidence"]}";
            if (HandHasGoods(key) || HandHasProps(key)) { hand++; continue; }
            if (_goods.TryGetValue(key, out GoodsOut? goods) && goods.Photo != photo)
            {
                line = line.Replace($"photo {photo}:", $"photo {photo} (was {goods.Photo}):");
                goods.Photo = photo;
                _goodsSources[key] = _goodsSources.TryGetValue(key, out string? old) && old.Length > 0 ? old + " | " + line : line;
                photos++;
            }
            if (_itemProps.TryGetValue(key, out Dictionary<string, object>? p) && p.ContainsKey("Photo"))
            {
                p["Photo"] = photo;
                props++;
            }
        }
        _notes.Add($"shop icon audit: {photos} generated icons set, {props} item properties' Photo, {hand} hand-made icons checked in the hand-made files, from shop_icon_audit_070.csv");
    }
}
