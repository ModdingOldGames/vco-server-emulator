using System.Text.Json;

namespace OpenVCO.ContentGen;

/// <summary>
/// The starter clothes as articles (data/game/research-070/reborn-clothes.json; the rules are the server's StarterClothes):
/// server-only articles (OVR32x keys) without stats, weight or wear, on the clothes shelf of every tailor. Runs after every
/// shop pass, so no survey takes them off a shelf.
/// </summary>
public sealed partial class Generator
{
    private sealed class ClothesTable
    {
        public int ShopPrice { get; set; }
        public int Shelf { get; set; }
        public List<ClothesItem> Items { get; set; } = new();
    }

    private sealed class ClothesItem
    {
        public string Key { get; set; } = "";
        public string Name { get; set; } = "";
        public int Photo { get; set; }
        public int WearModel { get; set; }
        public int WearModelF { get; set; }
    }

    private void ApplyRebornClothes()
    {
        string path = Path.Combine(_gameFolder, "research-070", "reborn-clothes.json");
        if (!File.Exists(path)) return;
        var table = JsonSerializer.Deserialize<ClothesTable>(File.ReadAllText(path), new JsonSerializerOptions { PropertyNameCaseInsensitive = true }) ?? new();
        foreach (ClothesItem item in table.Items)
        {
            if (KnownItem(item.Key)) { _notes.Add($"reborn clothes: article {item.Key} already exists, kept"); continue; }
            _extraStrings[item.Key] = item.Name;
            _goods[item.Key] = new GoodsOut { Photo = item.Photo, Price = 0, ShopPrice = table.ShopPrice };
            _goodsSources[item.Key] = $"OpenVCO content (starter clothes): reborn-clothes.json [written]; look: 0.70 scenes/Login.ini BodyType {item.WearModel} / {item.WearModelF}";
            _itemProps[item.Key] = new Dictionary<string, object>
            {
                ["Kind"] = 3, ["ItemType"] = 10, ["GoodsType"] = "Clothes", ["Weight"] = 0, ["Level"] = 1, ["NoWear"] = 1,
                ["WearProp"] = "BodyType", ["WearModel"] = item.WearModel, ["WearModelF"] = item.WearModelF,
            };
        }
        var tailors = _npcs.Where(n => n.Role == "Tailor").ToList();
        foreach (NpcOut npc in tailors)
        {
            npc.Shop ??= new SortedDictionary<int, List<string>>();
            if (!npc.Shop.TryGetValue(table.Shelf, out List<string>? shelf)) npc.Shop[table.Shelf] = shelf = new List<string>();
            foreach (ClothesItem item in table.Items) if (!shelf.Contains(item.Key)) shelf.Add(item.Key);
            npc.ShopSources ??= new Dictionary<string, string>();
            npc.ShopSources["StarterClothes"] = "starter clothes at every tailor (owner 2026-12-24) [written]";
        }
        _notes.Add($"reborn clothes: {table.Items.Count} article(s) at {tailors.Count} tailor(s)");
    }
}
