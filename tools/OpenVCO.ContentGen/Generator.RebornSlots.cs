using System.Text.Json;

namespace OpenVCO.ContentGen;

/// <summary>
/// Bags and ship chests that add slots (data/game/research-070/reborn-slots.json; the rules are the server's BagSpace):
/// server-only articles (OVR3xx keys) and their recipes, known without a drawing. No shop, drop or quest gives them.
/// </summary>
public sealed partial class Generator
{
    private sealed class SlotTable
    {
        public List<SlotItem> Items { get; set; } = new();
        public List<SlotRecipe> Recipes { get; set; } = new();
    }

    private sealed class SlotItem
    {
        public string Key { get; set; } = "";
        public string Name { get; set; } = "";
        public string GoodsType { get; set; } = "";
        public int Photo { get; set; }
        public int Price { get; set; }
        public int Level { get; set; }
        public int Weight { get; set; }
    }

    private sealed class SlotRecipe
    {
        public string Product { get; set; } = "";
        public string Category { get; set; } = "";
        public int SkillLevel { get; set; }
        public int Seconds { get; set; }
        public List<IngredientOut> Ingredients { get; set; } = new();
    }

    private const string SlotSource = "OpenVCO content (bag space): reborn-slots.json [written]";

    private void ApplyRebornSlots()
    {
        string path = Path.Combine(_gameFolder, "research-070", "reborn-slots.json");
        if (!File.Exists(path)) return;
        var table = JsonSerializer.Deserialize<SlotTable>(File.ReadAllText(path), new JsonSerializerOptions { PropertyNameCaseInsensitive = true }) ?? new();
        foreach (SlotItem item in table.Items)
        {
            if (KnownItem(item.Key)) { _notes.Add($"reborn slots: article {item.Key} already exists, kept"); continue; }
            _extraStrings[item.Key] = item.Name;
            EnsureItem(item.Key, item.Photo, item.Price, item.GoodsType, 15, item.Level, $"{SlotSource}; icon {item.Photo} (0.70, no other article uses it)");
            _itemProps[item.Key]["Weight"] = item.Weight;
        }
        int percent = _recipes.Select(r => r.SuccessPercent).FirstOrDefault(p => p > 0);
        foreach (SlotRecipe r in table.Recipes)
        {
            if (!_goods.ContainsKey(r.Product)) { _notes.Add($"reborn slots: recipe for unknown article {r.Product}"); continue; }
            foreach (IngredientOut i in r.Ingredients.Where(i => !KnownItem(i.Name))) _notes.Add($"reborn slots: {r.Product} needs unknown {i.Name}");
            _recipes.Add(new RecipeOut
            {
                Name = r.Product, Category = r.Category, Photo = PhotoOfItem(r.Product), Amount = 1, Seconds = r.Seconds, SkillLevel = r.SkillLevel,
                Ingredients = r.Ingredients, SuccessPercent = percent, Source = $"{SlotSource}; amounts sized to the recipes of that level",
            });
        }
        _notes.Add($"reborn slots: {table.Items.Count} article(s), {table.Recipes.Count} recipe(s)");
    }
}
