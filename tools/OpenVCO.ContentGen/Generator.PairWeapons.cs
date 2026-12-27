using System.Text.Json;

namespace OpenVCO.ContentGen;

/// <summary>
/// Reborn's weapons for two hands (data/game/research-070/pair-weapons.json): three pistols and two rapiers with the values
/// and price of the 0.70 shop weapon of the same level and the recipe of the crafted one; the two cheaper pistols are also sold. Runs after every shop and
/// recipe pass, so no survey takes them off a shelf.
/// </summary>
public sealed partial class Generator
{
    private sealed class PairWeapon
    {
        public string Key { get; set; } = "";
        public string Name { get; set; } = "";
        public string Like { get; set; } = "";
        public string Recipe { get; set; } = "";
        public int Model { get; set; }
        /// <summary>Sold wherever Like is; the others are only made.</summary>
        public bool Shop { get; set; }
    }

    private void ApplyPairWeapons()
    {
        string path = Path.Combine(_gameFolder, "research-070", "pair-weapons.json");
        if (!File.Exists(path)) return;
        using JsonDocument file = JsonDocument.Parse(File.ReadAllText(path));
        var items = file.RootElement.GetProperty("Items").Deserialize<List<PairWeapon>>()!;
        foreach (PairWeapon item in items)
        {
            if (KnownItem(item.Key)) { _notes.Add($"pair weapons: article {item.Key} already exists, kept"); continue; }
            if (!KnownItem(item.Like)) { _notes.Add($"pair weapons: {item.Key} has no known Like article"); continue; }
            _extraStrings[item.Key] = item.Name;
            var props = new Dictionary<string, object>(StringComparer.Ordinal);
            if (_itemProps.TryGetValue(item.Like, out Dictionary<string, object>? made)) foreach (var p in made) props[p.Key] = p.Value;
            if (_handProps.TryGetProperty(item.Like, out JsonElement hand)) foreach (JsonProperty p in hand.EnumerateObject()) props[p.Name] = p.Value.Clone();
            // last, as the server lays them over each other (ItemCatalog)
            if (_researchProps.TryGetValue(item.Like, out SortedDictionary<string, object>? research)) foreach (var p in research) props[p.Key] = p.Value;
            foreach (string gone in new[] { "LongGun", "TwoHanded", "WearColor", "Unrepairable" }) props.Remove(gone); // a craftsman makes all five, so he can mend them
            if (props.TryGetValue("Kind", out object? kind) && kind.ToString() == "8") props["LongGun"] = 0; // a pistol, held in one hand
            props["WearModel"] = props["WearModelF"] = item.Model;
            _itemProps[item.Key] = props;
            _goods[item.Key] = new GoodsOut { Photo = PhotoOfItem(item.Like), Price = PriceOfItem(item.Like) };
            _goodsSources[item.Key] = $"Reborn content (two weapons, owner 2026-12-26): pair-weapons.json; values and price of {NameOf(item.Like)} ({item.Like}), look ours";
            int shelves = 0;
            foreach (NpcOut npc in _npcs.Where(n => item.Shop && n.Shop != null))
                foreach (List<string> shelf in npc.Shop!.Values)
                    if (shelf.IndexOf(item.Like) is >= 0 and var at) { shelf.Insert(at + 1, item.Key); shelves++; }
            if (item.Shop && shelves == 0) _notes.Add($"pair weapons: no generated shop sells {item.Like}, {item.Key} is only made");
            if (_recipes.FirstOrDefault(r => r.Name == item.Recipe) is not { } like) { _notes.Add($"pair weapons: no recipe {item.Recipe} for {item.Key}"); continue; }
            _recipes.Add(new RecipeOut
            {
                Name = item.Key, Category = like.Category, Photo = PhotoOfItem(item.Key), Amount = 1, Seconds = like.Seconds, SkillLevel = like.SkillLevel,
                Ingredients = like.Ingredients.Select(i => new IngredientOut { Name = i.Name, Amount = i.Amount, Level = i.Level }).ToList(),
                SuccessPercent = like.SuccessPercent, Drawing = like.Drawing,
                Source = $"Reborn content (two weapons): materials, time, level and drawing of {NameOf(item.Recipe)} ({item.Recipe})",
            });
        }
        _notes.Add($"pair weapons: {items.Count} article(s)");
    }
}
