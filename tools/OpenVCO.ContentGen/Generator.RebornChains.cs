using System.Text.Json;

namespace OpenVCO.ContentGen;

/// <summary>
/// Reborn quest chains and the gear they award (data/game/research-070/reborn-chains.json, docs/design/quest-gaps.md):
/// new server-only articles (OVR keys) whose props copy a 0.70 article of the same slot ("Like") and then take the table's
/// stats and fallback model, Foundry recipes taught by a quest-reward drawing, and the chains themselves. The sea-battle
/// chain before main quest 1051 leads into it (its last step's Next), so the Golden Eye comes after a ladder of named
/// steps instead of as the first sea fight. Runs after the quest rewrites; hand-made data still wins.
/// </summary>
public sealed partial class Generator
{
    private sealed class RebornTable
    {
        public List<RebornItem> Items { get; set; } = new();
        public List<RebornRecipe> Recipes { get; set; } = new();
        public List<QuestOut> Quests { get; set; } = new();
        public List<RebornDrop> LootDrops { get; set; } = new();
    }

    /// <summary>An article added to a generated loot table, so it drops always, not only during a quest (a material or a pattern
    /// from the ordinary monsters of an instance floor).</summary>
    private sealed class RebornDrop
    {
        public string Table { get; set; } = "";
        /// <summary>Instead of a table: the ordinary monsters of these scenes (boss tables untouched); their shared table is copied per
        /// scene ("&lt;table&gt;@&lt;scene&gt;") so the drop stays on the floor it belongs to.</summary>
        public List<int>? Scenes { get; set; }
        public string Item { get; set; } = "";
        public int Amount { get; set; } = 1;
        public int ChancePercent { get; set; }
    }

    private sealed class RebornItem
    {
        public string Key { get; set; } = "";
        public string Name { get; set; } = "";
        public string? Like { get; set; }
        public Dictionary<string, JsonElement>? Set { get; set; }
        public List<string>? Drop { get; set; }
        public int Price { get; set; }
        public bool Drawing { get; set; }
        public bool Task { get; set; }
        public string? Model { get; set; }
    }

    private sealed class RebornRecipe
    {
        public string Product { get; set; } = "";
        public string Drawing { get; set; } = "";
        public string Like { get; set; } = "";
        public int SkillLevel { get; set; } = 100;
        public string Category { get; set; } = "SKILL_FOUNDRY";
        /// <summary>The recipe's own materials (the Like recipe then only gives its time and success); null = the Like
        /// recipe's materials.</summary>
        public List<IngredientOut>? Ingredients { get; set; }
        /// <summary>Drop the 0.70 recipes of the same product first (the Dragon weapons' "Refined ..." inputs: refining does
        /// not exist, owner 2026-12-23).</summary>
        public bool Replace { get; set; }
    }

    private const string RebornSource = "Reborn content (owner task 2026-12-22): reborn-chains.json [written]";

    private void ApplyRebornChains()
    {
        string path = Path.Combine(_gameFolder, "research-070", "reborn-chains.json");
        if (!File.Exists(path)) return;
        var table = JsonSerializer.Deserialize<RebornTable>(File.ReadAllText(path), new JsonSerializerOptions { PropertyNameCaseInsensitive = true }) ?? new();
        foreach (RebornItem item in table.Items)
        {
            if (item.Key.Length == 0 || KnownItem(item.Key)) { _notes.Add($"reborn chains: article {item.Key} already exists, kept"); continue; }
            _extraStrings[item.Key] = item.Name;
            if (item.Drawing) { EnsureItem(item.Key, 140802, item.Price, "Drawing", 15, 1, $"{RebornSource}; drawing, paper icon"); continue; }
            if (item.Task) { EnsureItem(item.Key, 190101, item.Price, "Task", 13, 1, $"{RebornSource}; quest article"); continue; }
            if (item.Like is not { } like || !KnownItem(like)) { _notes.Add($"reborn chains: {item.Key} has no known Like article"); continue; }
            var props = new Dictionary<string, object>(StringComparer.Ordinal);
            if (_itemProps.TryGetValue(like, out Dictionary<string, object>? made)) foreach (var p in made) props[p.Key] = p.Value;
            if (_researchProps.TryGetValue(like, out SortedDictionary<string, object>? research)) foreach (var p in research) props[p.Key] = p.Value;
            if (_handProps.TryGetProperty(like, out JsonElement hand)) foreach (JsonProperty p in hand.EnumerateObject()) props[p.Name] = p.Value.Clone();
            foreach (string drop in item.Drop ?? new()) props.Remove(drop);
            foreach (var p in item.Set ?? new()) props[p.Key] = p.Value.Clone();
            _itemProps[item.Key] = props;
            _goods[item.Key] = new GoodsOut { Photo = PhotoOfItem(like), Price = Math.Max(1, item.Price) };
            _goodsSources[item.Key] = $"{RebornSource}; props and icon of {NameOf(like)} ({like}), stats sized to docs/gear-progression.md; fallback model {item.Model} (0.70)";
        }
        foreach (RebornRecipe r in table.Recipes)
        {
            RecipeOut? like = _recipes.FirstOrDefault(x => x.Name == r.Like);
            if (like == null || !(_goods.ContainsKey(r.Product) || KnownItem(r.Product))) { _notes.Add($"reborn chains: recipe {r.Product} has no model recipe {r.Like}"); continue; }
            if (r.Replace) _recipes.RemoveAll(x => x.Name == r.Product);
            _recipes.Add(new RecipeOut
            {
                Name = r.Product, Category = r.Category, Photo = PhotoOfItem(r.Product), Amount = 1, Seconds = like.Seconds, SkillLevel = r.SkillLevel,
                Ingredients = (r.Ingredients ?? like.Ingredients).Select(i => new IngredientOut { Name = i.Name, Amount = i.Amount, Level = i.Level }).ToList(),
                SuccessPercent = like.SuccessPercent, Drawing = r.Drawing,
                Source = r.Ingredients != null
                    ? $"{RebornSource}; own materials (no refined inputs), time and success of {NameOf(r.Like)} ({r.Like}); drawing {r.Drawing} from a quest reward"
                    : $"{RebornSource}; materials of {NameOf(r.Like)} ({r.Like}); drawing {r.Drawing} from a quest reward",
            });
            _drawingBases.TryAdd(r.Drawing, r.Product);   // one Order pattern teaches a colour's whole set
        }
        foreach (RebornDrop d in table.LootDrops)
        {
            if (!(_goods.ContainsKey(d.Item) || KnownItem(d.Item))) { _notes.Add($"reborn chains: drop {d.Item} is no article"); continue; }
            var drop = new LootOut { Item = d.Item, Amount = d.Amount, ChancePercent = d.ChancePercent };
            if (d.Scenes is { Count: > 0 } scenes)
            {
                foreach (MonsterOut m in _monsters.Where(m => scenes.Contains(m.Scene) && m.Loot is { } t && (t.StartsWith("bbo:", StringComparison.Ordinal) || t.StartsWith("research:", StringComparison.Ordinal))))
                {
                    string own = m.Loot!.Contains('@') ? m.Loot : $"{m.Loot}@{m.Scene}";
                    if (!_lootTables.ContainsKey(own)) _lootTables[own] = _lootTables.TryGetValue(m.Loot, out List<LootOut>? shared) ? shared.ToList() : new();
                    m.Loot = own;
                }
                foreach (int scene in scenes)
                    foreach (string own in _monsters.Where(m => m.Scene == scene && m.Loot is { } t && t.EndsWith("@" + scene, StringComparison.Ordinal)).Select(m => m.Loot!).Distinct())
                        _lootTables[own].Add(drop);
                continue;
            }
            if (!_lootTables.TryGetValue(d.Table, out List<LootOut>? loot)) { _notes.Add($"reborn chains: drop {d.Item} has no table {d.Table}"); continue; }
            loot.Add(drop);
        }
        int added = 0;
        foreach (QuestOut q in table.Quests)
        {
            if (_quests.Any(x => x.Id == q.Id)) { _notes.Add($"reborn chains: quest {q.Id} already exists, skipped"); continue; }
            if (q.Kind == "Kill")
                foreach (string name in (q.Targets?.Select(t => t.Name) ?? new[] { q.TargetName ?? "" }).Where(n => !KnownKillTarget(n)))
                    _notes.Add($"reborn chains: {q.Id} kill target '{name}' not in the generator's lists (checked by QuestCompletability)");
            q.Source = q.Source.Length > 0 ? q.Source : $"{RebornSource}; dialogue [written]";
            _quests.Add(q);
            added++;
        }
        _notes.Add($"reborn chains: {table.Items.Count} article(s), {table.Recipes.Count} recipe(s), {added} quest(s)");
    }
}
