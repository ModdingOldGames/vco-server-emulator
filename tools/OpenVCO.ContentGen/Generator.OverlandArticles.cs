using System.Text.Json;

namespace OpenVCO.ContentGen;

/// <summary>
/// What the overland expeditions give and nobody else has (data/game/overland-articles.json for Athens, data/game/overland/articles/<city>.json for each other city, docs/design/expeditions.md 6): named pieces
/// with the values of the 0.70 shop article of their level, and goods of the country. Server-only articles (OVR1xxx). No shop sells
/// them; a named piece is bound to its captain ("Binding"), goods and recipes are not.
/// </summary>
public sealed partial class Generator
{
    private sealed class OverlandArticleTable
    {
        public Dictionary<string, OverlandArticle> Articles { get; set; } = new();
    }

    private sealed class OverlandArticle
    {
        public string Name { get; set; } = "";
        /// <summary>The article whose values it takes; "" = only those of Set.</summary>
        public string Like { get; set; } = "";
        /// <summary>0 = the picture of Like.</summary>
        public int Photo { get; set; }
        /// <summary>Hit points and stamina it gives when it is used (food and washing things from recipes).</summary>
        public int Heal { get; set; }
        public int? Sp { get; set; }
        /// <summary>null = the price of Like.</summary>
        public int? Price { get; set; }
        /// <summary>Values of its own over those of Like; null takes one away.</summary>
        public Dictionary<string, JsonElement> Set { get; set; } = new();
    }

    private void ApplyOverlandArticles()
    {
        string folder = Path.Combine(_gameFolder, "overland", "articles");
        List<string> files = [Path.Combine(_gameFolder, "overland-articles.json"), .. (Directory.Exists(folder) ? Directory.GetFiles(folder, "*.json") : []).Order(StringComparer.Ordinal)];
        int made = 0;
        foreach ((string file, string key, OverlandArticle article) in files.Where(File.Exists).SelectMany(path =>
            (JsonSerializer.Deserialize<OverlandArticleTable>(File.ReadAllText(path), new JsonSerializerOptions { PropertyNameCaseInsensitive = true }) ?? new()).Articles.Select(a => (Path.GetFileName(path), a.Key, a.Value))))
        {
            if (KnownItem(key)) { _notes.Add($"overland: article {key} already exists, kept"); continue; }
            var props = new Dictionary<string, object>(StringComparer.Ordinal);
            if (article.Like.Length > 0)
            {
                if (!KnownItem(article.Like)) { _notes.Add($"overland: {key} has no known Like article {article.Like}"); continue; }
                // laid over each other as the server does it (ItemCatalog)
                if (_itemProps.TryGetValue(article.Like, out Dictionary<string, object>? like)) foreach (var p in like) props[p.Key] = p.Value;
                if (_handProps.TryGetProperty(article.Like, out JsonElement hand)) foreach (JsonProperty p in hand.EnumerateObject()) props[p.Name] = p.Value.Clone();
                if (_researchProps.TryGetValue(article.Like, out SortedDictionary<string, object>? research)) foreach (var p in research) props[p.Key] = p.Value;
            }
            foreach ((string name, JsonElement value) in article.Set)
                if (value.ValueKind == JsonValueKind.Null) props.Remove(name);
                else props[name] = value.Clone();
            // the roads' own clothes and hats: whoever could walk the road with one fighting skill can wear them (the coordinator, 2026-12-28).
            // NeedSkillLevel stays as the article's level.
            if (props.TryGetValue("WearProp", out object? place) && place.ToString() is "BodyType" or "Hat"
                && props.TryGetValue("NeedSkill", out object? asks) && props.TryGetValue("NeedSkillLevel", out object? least))
            {
                props["NeedAnySkill"] = string.Join(',', OpenVCO.Formats.Misc.FightingSkills.All.Append(asks.ToString()!).Distinct());
                props["NeedAnySkillLevel"] = least;
                props.Remove("NeedSkill");
            }
            _extraStrings[key] = article.Name;
            _itemProps[key] = props;
            _goods[key] = new GoodsOut { Photo = article.Photo > 0 ? article.Photo : PhotoOfItem(article.Like), Price = article.Price ?? PriceOfItem(article.Like), Heal = article.Heal, Sp = article.Sp };
            _goodsSources[key] = $"OpenVCO content (overland expeditions): {file} [written]" + (article.Like.Length > 0 ? $"; values of {NameOf(article.Like)} ({article.Like}), what differs is ours" : "; values ours");
            made++;
        }
        _notes.Add($"overland: {made} article(s)");
    }
}
