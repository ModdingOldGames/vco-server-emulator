namespace OpenVCO.ContentGen;

/// <summary>
/// The audited icon and 3D model of every worn article (weapons, tools, hats, clothes) from
/// data/game/research-070/items/item_model_audit_070.csv (made by tools/analysis/item_model_audit.py; method, counts and the
/// before/after pictures: docs/research/item-model-audit.md). It runs after the wearable-appearance pass and overrides it
/// where the audit found a rule: icon series that the original artists numbered in the same order as their models (quest
/// weapons, named weapons, hats in their three CapColors, gathering tools, quest outfits), the one-to-one pairing of 0.70's
/// shop weapon families with its weapon meshes, and the icon BBO itself shows for the article. Rows without a rule keep
/// what the earlier passes gave them. Models go to ItemPropsResearch; icons of generated articles are set here, those of
/// hand-made articles live in data/game/items.json (the script's --apply-hand writes them, ItemModelAuditTests checks both).
/// Every gun also gets LongGun (1 shouldered long gun, 0 pistol) from the gun_hold column: the stance of its family, which
/// the server reads instead of a list of models (ClientSession.WornLongGun).
/// </summary>
public sealed partial class Generator
{
    private void ApplyItemModelAudit070()
    {
        string path = Path.Combine(_gameFolder, "research-070", "items", "item_model_audit_070.csv");
        if (!File.Exists(path))
        {
            _notes.Add("item model audit: " + path + " missing; icons and models stay as they are");
            return;
        }
        int photos = 0, models = 0, handPhotos = 0, guns = 0;
        foreach (ItemCsv.Row row in ItemCsv.Read(path))
        {
            string key = row["item_key"];
            if (row["rule"] is not { Length: > 0 } rule) continue;
            string tag = $"item model audit {rule} [{row["confidence"]}]: {row["evidence"]}";
            if (row.Int("photo") is int photo)
            {
                // ItemProperties starts with the Photo on the saved stack. Extend it with the current
                // wearable icon too, so old saves and crafted copies agree with new shop purchases.
                if (row["wear_prop"] is "BodyType" or "Hat")
                    Research(key, "Photo", photo, $"item model audit {rule} (inventory)");
                if (HandHasGoods(key)) handPhotos++;
                else if (_goods.TryGetValue(key, out GoodsOut? goods) && goods.Photo != photo)
                {
                    string line = $"photo {photo} (was {goods.Photo}): {tag}";
                    goods.Photo = photo;
                    _goodsSources[key] = _goodsSources.TryGetValue(key, out string? old) && old.Length > 0 ? old + " | " + line : line;
                    photos++;
                }
            }
            if (row["gun_hold"] is { Length: > 0 } hold)
            {
                Research(key, "LongGun", hold == "long gun" ? 1 : 0, $"item model audit gun_hold {hold}");
                guns++;
            }
            if (row["model_note"].Length > 0) continue;   // icon from BBO, model not resolved: the model stays
            if (row.Int("model_m") is int male && row.Int("model_f") is int female
                && (male != row.Int("cur_model_m") || female != row.Int("cur_model_f") || row.Int("color") != row.Int("cur_color")))
            {
                Research(key, "WearModel", male, tag);
                Research(key, "WearModelF", female, tag);
                Research(key, "WearColor", row.Int("color") ?? 0, tag);
                models++;
            }
        }
        _notes.Add($"item model audit: {photos} generated icons set, {handPhotos} hand-made icons checked in items.json, {models} articles' models, {guns} guns' LongGun from item_model_audit_070.csv");
    }
}
