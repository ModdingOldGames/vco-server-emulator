namespace OpenVCO.ContentGen;

/// <summary>
/// Pictures of generated articles that shared another article's, from data/game/research-070/items/picture_fixes_070.csv: logs,
/// meat and fine wool (player report 2026-12-24), drawings by the kind of what they teach, and the wild plants a player can get.
/// Runs after the icon audits. A row whose article shows neither the old number nor the new one is left alone and noted, so
/// that a later audit with better evidence wins.
/// </summary>
public sealed partial class Generator
{
    private void ApplyPictureFixes070()
    {
        string path = Path.Combine(_gameFolder, "research-070", "items", "picture_fixes_070.csv");
        if (!File.Exists(path)) { _notes.Add("picture fixes: " + path + " missing; pictures stay as they are"); return; }
        int set = 0;
        var kept = new List<string>();
        foreach (ItemCsv.Row row in ItemCsv.Read(path))
        {
            string key = row["item_key"];
            if (row.Int("photo") is not int photo || !_goods.TryGetValue(key, out GoodsOut? goods)) continue;
            if (goods.Photo != photo && goods.Photo != row.Int("was")) { kept.Add($"{key} {goods.Photo}"); continue; }
            if (goods.Photo != photo)
            {
                string line = $"photo {photo} (was {goods.Photo}): picture fixes [{row["class"]}]: {row["source"]}";
                goods.Photo = photo;
                _goodsSources[key] = _goodsSources.TryGetValue(key, out string? old) && old.Length > 0 ? old + " | " + line : line;
            }
            set++;
        }
        _notes.Add($"picture fixes: {set} articles, from picture_fixes_070.csv" + (kept.Count > 0 ? "; left alone: " + string.Join(", ", kept) : ""));
    }
}
