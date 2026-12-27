using System.Globalization;
using System.Text.Json;
using OpenVCO.Formats.Ini;

namespace OpenVCO.ContentGen;

/// <summary>
/// The makingitem.ini recipes the first recipe pass left out (docs/audit-crafting.md section 6): tried again once every item
/// source has run, so articles the research passes created count, and with the curated product table
/// data/game/research-070/items/crafting_products_070.csv (docs/research/bbo-wiki-crossref-crafting.md):
/// - decision "enable": the product gets its item data (a base article's props copied, the row's values over them, each row
///   naming its source and confidence: client / period / bbo / estimate), materials the namelist words differently resolve
///   through the row's aliases; a section whose key is a mislabelled twin of a known article makes that article instead.
/// - any other decision keeps the recipe out, with the row's reason in the summary.
/// The second pass never invents a material: every material must already be a real article.
/// </summary>
public sealed partial class Generator
{
    private sealed record CraftProductRow(string Key, string Name, string Category, string Decision, string ProductKey, string BaseKey,
        List<(string Name, string Value)> Props, int? Price, int? Photo, string ValueSource, string Confidence,
        Dictionary<string, string> Aliases, string Reason);

    /// <summary>Recipes still out after the second pass: section key -> reason (summary.json notes and the crossref doc).</summary>
    private readonly SortedDictionary<string, string> _craftStillOut = new(StringComparer.Ordinal);

    private Dictionary<string, CraftProductRow> ReadCraftProducts()
    {
        var rows = new Dictionary<string, CraftProductRow>(StringComparer.OrdinalIgnoreCase);
        string path = Path.Combine(_gameFolder, "research-070", "items", "crafting_products_070.csv");
        static string Cell(ItemCsv.Row row, string name) => row[name];
        int? Number(string text) => int.TryParse(text.Replace(",", ""), NumberStyles.Integer, CultureInfo.InvariantCulture, out int n) ? n : null;
        foreach (ItemCsv.Row row in ItemCsv.Read(path))
        {
            string key = Cell(row, "key");
            if (key.Length == 0) continue;
            var props = new List<(string, string)>();
            foreach (string pair in Cell(row, "props").Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
                if (pair.IndexOf('=') is > 0 and int eq) props.Add((pair[..eq].Trim(), pair[(eq + 1)..].Trim()));
            var aliases = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            foreach (string pair in Cell(row, "material_aliases").Split('|', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
                if (pair.IndexOf("=>", StringComparison.Ordinal) is > 0 and int arrow && pair[(arrow + 2)..].Trim() is { Length: > 0 } target)
                    aliases[pair[..arrow].Trim()] = target;
            rows[key] = new CraftProductRow(key, Cell(row, "name"), Cell(row, "category"), Cell(row, "decision").ToLowerInvariant(),
                Cell(row, "product_key"), Cell(row, "base_key"), props, Number(Cell(row, "price")), Number(Cell(row, "photo")),
                Cell(row, "value_source"), Cell(row, "confidence"), aliases, Cell(row, "reason"));
        }
        return rows;
    }

    /// <summary>The second recipe pass (see the class summary). Runs after the item research passes, before the material
    /// families and drawings, so new recipes get their drawing like the others.</summary>
    private void RetryCraftRecipes()
    {
        Dictionary<string, CraftProductRow> rows = ReadCraftProducts();
        var unknown = new SortedDictionary<string, int>(StringComparer.Ordinal);
        int recovered = 0, built = 0, created = 0, twins = 0;
        foreach (IniSection section in _recipesLeftOut)
        {
            string key = section.Name.Trim();
            rows.TryGetValue(key, out CraftProductRow? row);
            if (row != null && row.Decision != "enable")
            {
                _craftStillOut[key] = $"{row.Category}: {row.Decision}: {row.Reason}";
                continue;
            }
            string? product = null;
            if (row != null && row.ProductKey.Length > 0 && !row.ProductKey.Equals(key, StringComparison.OrdinalIgnoreCase))
            {
                if (!KnownItem(row.ProductKey)) { _craftStillOut[key] = $"{row.Category}: the article it makes ({row.ProductKey}) has no data"; continue; }
                if (_recipes.Any(r => r.Name == row.ProductKey)) { _craftStillOut[key] = $"{row.Category}: {row.ProductKey} already has a recipe"; continue; }
                product = row.ProductKey;
                twins++;
            }
            else if (row != null && !KnownItem(key))
            {
                if (!MakeCraftProduct(row)) { _craftStillOut[key] = $"{row.Category}: no item data (base '{row.BaseKey}' unknown, no values)"; continue; }
                created++;
            }
            if (_recipes.Any(r => r.Name == (product ?? key))) continue;
            RecipeBuild result = TryBuildRecipe(section, product, row?.Aliases ?? new Dictionary<string, string>(), unknown, ref recovered, out string why);
            if (result == RecipeBuild.Built) { built++; continue; }
            _craftStillOut[key] = row != null ? $"{row.Category}: {why}" : why;
        }
        // An article of the Labour quests was made before its own row came to be read: as a bare task article (the High-Level Female
        // Warrior Armor could not be worn) or as a copy of the plain piece (the High-Level Male Warrior Lord Armor was weaker than its twin).
        // The other copies of LabourProductBases still wait for a decision: their rows would change prices and values of nine articles.
        int labour = 0;
        foreach (CraftProductRow row in rows.Values.Where(r => r.Decision == "enable" && r.BaseKey.Length > 0 && (_labourGeneric.Contains(r.Key) || r.Key == "IDName00000741")))
            if (MakeCraftProduct(row)) labour++;
        if (labour > 0) _notes.Add($"labour articles: {labour} take their own row of crafting_products_070.csv");
        _notes.Add($"recipes, second pass: {built} more built ({created} product(s) from crafting_products_070.csv, {twins} made as their known twin), {_craftStillOut.Count} still out");
        foreach (var group in _craftStillOut.GroupBy(p => p.Value.Split(':')[0]).OrderByDescending(g => g.Count()))
            _notes.Add($"recipes still out ({group.Key}): {group.Count()} (e.g. {string.Join("; ", group.Take(3).Select(p => $"{p.Key} '{_client.Name(p.Key)}' {p.Value}"))})");
        foreach ((string phrase, int n) in unknown.OrderByDescending(p => p.Value).Take(15)) _notes.Add($"recipe material not resolved (second pass): '{phrase}' x{n}");
    }

    /// <summary>The product's item data from its row: the base article's goods and props copied, the row's values over them.</summary>
    private bool MakeCraftProduct(CraftProductRow row)
    {
        Dictionary<string, object>? props = null;
        if (row.BaseKey.Length > 0)
        {
            if (_handProps.TryGetProperty(row.BaseKey, out JsonElement hand))
                props = hand.EnumerateObject().ToDictionary(p => p.Name, p => (object)p.Value.Clone());
            else if (_itemProps.TryGetValue(row.BaseKey, out Dictionary<string, object>? made))
                props = new Dictionary<string, object>(made);
            else if (!KnownItem(row.BaseKey)) return false;
        }
        props ??= new Dictionary<string, object>();
        props.Remove("Unrepairable");   // the shop weapon's own mark, see DropShopWeaponMark
        foreach ((string name, string value) in row.Props)
            props[name] = long.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out long n) ? n : value;
        // no base article and no values: nothing to build an article from (the row expects data another source adds)
        if (props.Count == 0 || !props.ContainsKey("GoodsType") && row.BaseKey.Length == 0) return false;
        int photo = row.Photo ?? (row.BaseKey.Length > 0 ? PhotoOfItem(row.BaseKey) : 190101);
        int price = row.Price ?? (row.BaseKey.Length > 0 ? (int)Math.Min(int.MaxValue / 4, PriceOfItem(row.BaseKey)) : 100);
        string tag = row.Confidence.Length > 0 ? row.Confidence : "estimate";
        _goods[row.Key] = new GoodsOut { Photo = photo, Price = Math.Max(1, price) };
        _goodsSources[row.Key] = $"crafted product (makingitem.ini [{row.Key}], crafting_products_070.csv): {row.ValueSource} [{tag}]"
            + (row.BaseKey.Length > 0 ? $"; other props as {NameOf(row.BaseKey)} ({row.BaseKey})" : "");
        if (!HandHasProps(row.Key)) _itemProps[row.Key] = props;
        return true;
    }
}
