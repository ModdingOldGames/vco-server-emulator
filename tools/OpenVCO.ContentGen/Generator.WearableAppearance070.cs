namespace OpenVCO.ContentGen;

/// <summary>
/// The icon and the 3D model of every wearable article from the evidence table
/// data/game/research-070/items/wearable_appearance_070.csv (made by tools/analysis/wearable_appearance.py; method and the
/// decisions: docs/research/bbo-wiki-crossref-appearance.md). Testers saw wrong weapon models and recycled icons: the
/// hand-made data gave whole weapon and uniform families one icon each, and the client has no item-to-icon or item-to-model
/// table, so the evidence is pictures:
/// <list type="bullet">
/// <item>icon: the IGG-era Voyage Century wiki's picture of the article, or BBO's live shop slot, matched pixel for pixel to
/// the 0.70 icon set (every matched id exists, identical, in the 0.70 install); quality variants wear their base's icon;</item>
/// <item>model: the Chinese label a 0.70 weapon ini carries (;[短剑]), or for clothes our render of each 0.70 body model and
/// colour against the article's icon, accepted only when the male and the female article land on a sibling pair.</item>
/// </list>
/// Rows whose source is "current" keep our value. Models (WearModel, WearModelF, WearColor) go to ItemPropsResearch, which the
/// server lays over hand-made and generated properties; icons of generated articles are set here, those of hand-made articles
/// live in data/game/items.json (the script's --apply-hand writes them, WearableAppearanceTests checks both).
/// </summary>
public sealed partial class Generator
{
    private void ApplyWearableAppearance070()
    {
        string path = Path.Combine(_gameFolder, "research-070", "items", "wearable_appearance_070.csv");
        if (!File.Exists(path))
        {
            _notes.Add("wearable appearance: " + path + " missing; icons and models stay as they are");
            return;
        }
        int photos = 0, models = 0, handPhotos = 0;
        foreach (ItemCsv.Row row in ItemCsv.Read(path))
        {
            string key = row["item_key"];
            if (row["photo_source"] is { Length: > 0 } photoSource && photoSource != "current" && row.Int("photo") is int photo)
            {
                if (HandHasGoods(key)) handPhotos++;
                else if (_goods.TryGetValue(key, out GoodsOut? goods) && goods.Photo != photo)
                {
                    string line = $"photo {photo} (was {goods.Photo}): wearable appearance {photoSource} [{row["photo_confidence"]}]: {row["photo_evidence"]}";
                    goods.Photo = photo;
                    _goodsSources[key] = _goodsSources.TryGetValue(key, out string? old) && old.Length > 0 ? old + " | " + line : line;
                    photos++;
                }
            }
            if (row["model_source"] is { Length: > 0 } modelSource && modelSource != "current"
                && row.Int("model_m") is int male && row.Int("model_f") is int female)
            {
                string tag = $"wearable appearance {modelSource} [{row["model_confidence"]}]: {row["model_evidence"]}";
                Research(key, "WearModel", male, tag);
                Research(key, "WearModelF", female, tag);
                if (row.Int("color") is int color && (color != 0 || row.Int("cur_color") is > 0)) Research(key, "WearColor", color, tag);
                models++;
            }
        }
        _notes.Add($"wearable appearance: {photos} generated icons set, {handPhotos} hand-made icons checked in items.json, {models} articles' models from wearable_appearance_070.csv");
    }
}
