using System.Globalization;
using System.Text.Json;
using System.Text.RegularExpressions;
using OpenVCO.Formats.Ini;

namespace OpenVCO.ContentGen;

public sealed class IngredientOut
{
    public string Name { get; set; } = "";
    public int Amount { get; set; } = 1;
    public int Level { get; set; } = 1;
}

public sealed class RecipeOut
{
    public string Name { get; set; } = "";
    public string Category { get; set; } = "";
    public int Photo { get; set; }
    public int Amount { get; set; } = 1;
    public int Seconds { get; set; } = 3;
    public int SkillLevel { get; set; } = 1;
    public List<IngredientOut> Ingredients { get; set; } = new();
    public int SuccessPercent { get; set; }
    /// <summary>True: no rise with the skill (Generator.FlatSuccess070.cs); null = the usual rule.</summary>
    public bool? FlatSuccess { get; set; }
    public string Source { get; set; } = "";
    /// <summary>Drawing that must be learned first (Generator.Crafting070.cs); null = none.</summary>
    public string? Drawing { get; set; }
    /// <summary>Further drawings that teach it (a Reborn recipe keeps its 0.70 drawing here); null = none.</summary>
    public List<string>? AlsoTaughtBy { get; set; }
}

public sealed class LootOut
{
    public string Item { get; set; } = "";
    public int Amount { get; set; } = 1;
    /// <summary>Upper end of the amount (17173 drop ranges "5-15"); absent = always Amount.</summary>
    public int? AmountMax { get; set; }
    public int ChancePercent { get; set; } = 100;
}

public sealed class YieldOut
{
    public string Item { get; set; } = "";
    public int Level { get; set; } = 1;
}

public sealed class NodeOut
{
    public string Id { get; set; } = "";
    public int Scene { get; set; }
    public string Name { get; set; } = "";
    public string Skill { get; set; } = "";
    public List<string> Tools { get; set; } = new();
    public float X { get; set; }
    public float Y { get; set; }
    public float Z { get; set; }
    public float Reach { get; set; } = 25f;
    public List<YieldOut> Yields { get; set; } = new();
    public string Source { get; set; } = "";
}

/// <summary>
/// Gameplay content: materials, crafting recipes (makingitem.ini), monster loot, gathering nodes (map district marks),
/// the port market, shipyards, skills and quests. See docs/content-sources.md for sources and confidence.
/// </summary>
public sealed partial class Generator
{
    private readonly Dictionary<string, string> _nameToKey = new();
    private readonly Dictionary<string, int> _stuffPhotos = new(StringComparer.OrdinalIgnoreCase);
    private readonly List<RecipeOut> _recipes = new();
    private readonly SortedDictionary<string, List<LootOut>> _lootTables = new(StringComparer.Ordinal);
    private readonly SortedDictionary<int, string> _lootByModel = new();
    private readonly List<NodeOut> _nodes = new();
    private readonly Dictionary<string, string> _skillKeys = new(StringComparer.OrdinalIgnoreCase)
    {
        ["alchemy"] = "SKILL_ALCHEMY", ["forging"] = "SKILL_FOUNDRY", ["foundry"] = "SKILL_FOUNDRY", ["sewing"] = "SKILL_SEWING",
        ["mining"] = "SKILL_MINING", ["timber felling"] = "SKILL_LUMBER", ["ship building"] = "SKILL_SHIPBUILDING", ["shipbuilding"] = "SKILL_SHIPBUILDING",
    };

    private void BuildGameplay()
    {
        IndexItemNames();
        BuildMaterials();
        BuildShipFittingItems();
        BuildRecipes();
        BuildLoot();
        BuildNodes();
        BuildEconomy();
        BuildShipyards();
        BuildQuests();
        BuildStory();
        BuildDiscoveries();
        AddShipArmsToShipyards();
    }

    // ---------------------------------------------------------------- items

    private void IndexItemNames()
    {
        foreach ((string key, string name) in _client.Names.OrderBy(pair => pair.Key, StringComparer.Ordinal))
        {
            if (!key.StartsWith("IDName", StringComparison.OrdinalIgnoreCase) || name.Any(c => c > 0x7e)) continue;
            string n = ItemNorm(name);
            // Prefer a key the server already knows (several keys can share an English name).
            if (!_nameToKey.TryGetValue(n, out string? old) || (!KnownItem(old) && KnownItem(key))) _nameToKey[n] = key;
        }
        // "Cashmere" is the namelist's English for the seed slot of Fine Wool (see FineWool): whoever names it means Fine Wool
        if (_client.Names.ContainsKey(FineWool)) _nameToKey[ItemNorm("Cashmere")] = FineWool;
        if (_client.Exists("ini/window/stuff.ini"))
            foreach (IniEntry entry in _client.Ini("ini/window/stuff.ini").Sections.SelectMany(s => s.Entries))
            {
                Match photo = Regex.Match(entry.Value ?? "", @"(\d{6})\.tga", RegexOptions.IgnoreCase);
                if (photo.Success) _stuffPhotos[entry.Key.Trim()] = int.Parse(photo.Groups[1].Value);
            }
    }

    /// <summary>The herb sage: the namelist's English calls it "Affine Cudweed" and gives the word "Sage" to IDName00006670, a wise
    /// man. The Chinese recipe of IDName00003637 (window_template/makingitem.ini) names the herb [high].</summary>
    private const string SageHerb = "IDName00000255";

    /// <summary>Fine Wool, the level 6 textile. The Chinese namelist calls it 羊绒 and gives IDName00004417, "Cashmere" in English,
    /// the name 羊绒种子: the seed slot of the same textile, as IDName00004415 is Wool's; neither is an article. The Snail drop
    /// lists of Goat and Bellwether and the Level 6 Cloth of makingitem.ini say 羊绒 [high: 0.70 mapped.ini]; BBO live gave Fine Wool
    /// in 14 of 87 parcels of Bellwethers and "Cashmere" in none of 171 of Goats and Bellwethers (docs/bbo-ingest-1229.md).</summary>
    private const string FineWool = "IDName00000250";

    private bool KnownItem(string key) => HandHasGoods(key) || HandHasProps(key) || _goods.ContainsKey(key);

    private string? KeyOf(string name)
    {
        string n = ItemNorm(name);
        if (_nameToKey.TryGetValue(n, out string? key)) return key;
        if (n.EndsWith("s") && _nameToKey.TryGetValue(n[..^1], out key)) return key;
        if (n.EndsWith("es") && _nameToKey.TryGetValue(n[..^2], out key)) return key;
        if (_nameToKey.TryGetValue(n + "s", out key)) return key;
        return null;
    }

    private int PhotoOfItem(string key)
    {
        if (_handGoods.TryGetProperty(key, out JsonElement goods) && goods.TryGetProperty("Photo", out JsonElement photo)) return photo.GetInt32();
        if (_goods.TryGetValue(key, out GoodsOut? made)) return made.Photo;
        return _stuffPhotos.GetValueOrDefault(key);
    }

    private int PriceOfItem(string key)
    {
        if (_handGoods.TryGetProperty(key, out JsonElement goods) && goods.TryGetProperty("Price", out JsonElement price)) return price.GetInt32();
        return _goods.TryGetValue(key, out GoodsOut? made) ? made.Price : 0;
    }

    private string NameOf(string key) => _client.Name(key) ?? key;

    /// <summary>Adds goods and item properties for an item the server does not know yet (hand-made data wins).</summary>
    private void EnsureItem(string key, int photo, int price, string goodsType, int itemType, int level, string source, int kind = 0)
    {
        if (!HandHasGoods(key) && !_goods.ContainsKey(key))
        {
            _goods[key] = new GoodsOut { Photo = photo, Price = Math.Max(1, price) };
            _goodsSources[key] = source;
        }
        if (!HandHasProps(key) && !_itemProps.ContainsKey(key))
            _itemProps[key] = new Dictionary<string, object> { ["Kind"] = kind, ["ItemType"] = itemType, ["GoodsType"] = goodsType, ["Weight"] = 1, ["Level"] = Math.Max(1, level) };
    }

    private static readonly string[] OreNames = { "Impure Mineral", "Iron Ore", "Impure Copper Ore", "Brass Ore", "Copper Ore", "Impure Silver Ore", "Silver Ore", "Gold Ore", "Violet Gold Ore", "Black Gold Ore" };
    private const string GenericOre = "Ore";
    private readonly List<(string Key, int Level)> _ores = new();
    private readonly List<(string Key, int Level)> _logs = new();
    private readonly List<(string Key, int Level)> _crops = new();
    private readonly List<(string Key, int Level)> _fish = new();
    private readonly List<string> _moulds = new();

    /// <summary>Raw materials (ores, logs, crops, fish) and the refined ones of stuffmap.ini, with derived photos and prices.</summary>
    private void BuildMaterials()
    {
        IniFile? map = _client.Exists("ini/window/stuffmap.ini") ? _client.Ini("ini/window/stuffmap.ini") : null;
        List<string> metals = map?.Sections.FirstOrDefault(s => s.Name == "ConsResMetal")?.Entries.Select(e => e.Value?.Trim() ?? "").Where(v => v.Length > 0).ToList() ?? new List<string>();
        List<string> timbers = map?.Sections.FirstOrDefault(s => s.Name == "ConsResWood")?.Entries.Select(e => e.Value?.Trim() ?? "").Where(v => v.Length > 0).ToList() ?? new List<string>();
        for (int i = 0; i < metals.Count; i++)
            EnsureItem(metals[i], _stuffPhotos.GetValueOrDefault(metals[i]), 60 + 40 * i, "Material", 11, i + 1, $"stuffmap.ini ConsResMetal level {i + 1}; photo stuff.ini [high]; price 60+40*(L-1) [low]");
        for (int i = 0; i < timbers.Count; i++)
            EnsureItem(timbers[i], _stuffPhotos.GetValueOrDefault(timbers[i]), 50 + 35 * i, "Material", 11, i + 1, $"stuffmap.ini ConsResWood level {i + 1}; photo stuff.ini [high]; price 50+35*(L-1) [low]");
        for (int i = 1; i <= 10; i++)
            if (KeyOf($"Level {i} Cloth") is { } cloth)
                EnsureItem(cloth, _stuffPhotos.GetValueOrDefault(cloth, 190101), 40 + 30 * (i - 1), "Material", 11, i, $"cloth level {i}; price 40+30*(L-1) [low]");

        // Ores: the ten named kinds in client key order, one grade each. The 2008 ore list (Almanac 1.09, almanac-109/ores_timber.csv)
        // gives the same ten grades [medium] and BBO live the first four (docs/research/bbo-deep/econ.md, checkpoint 20261225) [bbo-live].
        // The generic "Ore" (IDName00004592) is no kind of ore, like the generic "Log": no district gives it since 2026-12-25 (it was
        // counted as grade 2, which put every later ore one grade too high). It stays an article for the bags that hold it.
        // Photo of the metal of the same level [low].
        for (int i = 0; i < OreNames.Length; i++)
        {
            if (KeyOf(OreNames[i]) is not { } ore) continue;
            string metal = i < metals.Count ? metals[i] : metals.LastOrDefault() ?? "";
            EnsureItem(ore, PhotoOfItem(metal), Math.Max(10, PriceOfItem(metal) / 3), "Material", 11, i + 1, $"ore level {i + 1} (Almanac 1.09 2008 ore list [medium], BBO live to level 4); photo of {NameOf(metal)} [low]; price 1/3 of the metal [low]");
            _ores.Add((ore, i + 1));
        }
        if (KeyOf(GenericOre) is { } generic && metals.Count > 1)
            EnsureItem(generic, PhotoOfItem(metals[1]), Math.Max(10, PriceOfItem(metals[1]) / 3), "Material", 11, 2, $"generic ore of the namelist, given by no district since 2026-12-25; photo of {NameOf(metals[1])} [low]; price 1/3 of the metal [low]");
        for (int level = 1; level <= 10; level++)
        {
            if (KeyOf($"Level {level} log") is not { } log) continue;
            string timber = level <= timbers.Count ? timbers[level - 1] : "";
            EnsureItem(log, PhotoOfItem(timber), Math.Max(10, PriceOfItem(timber) / 3), "Material", 11, level, $"log level {level}; photo of {NameOf(timber)} [low]; price 1/3 of the timber [low]");
            _logs.Add((log, level));
        }

        // Crops: Sage (the first alchemy crop; the herb, not the namelist's wise man) plus the plants of finding_plant.ini with their grade.
        int cropPhoto = PhotoOfItem("IDName00002706");
        _crops.Add((SageHerb, 1));
        if (_client.Exists("ini/window/finding_plant.ini"))
            foreach (IniSection plant in _client.Ini("ini/window/finding_plant.ini").Sections)
            {
                string? key = plant.Get("name")?.Trim();
                if (key == null || _client.Name(key) == null || _crops.Any(c => c.Key == key)) continue;
                int grade = Math.Clamp(plant.GetInt("grade", 1), 1, 10);
                _crops.Add((key, grade));
            }
        foreach ((string key, int level) in _crops)
            EnsureItem(key, PhotoOfItem(key) is > 0 and int p ? p : cropPhoto, 20 + 25 * level, "Material", 11, level, $"crop (finding_plant.ini grade {level}) [medium]; photo of Olive when unknown [low]; price 20+25*L [low]");
        // Special materials of the high recipes: cold iron (mining) and eaglewood (timber felling) in five grades, and moulds
        // (sold by tailors). Grades -> yield levels 3/5/7/9/10 [low].
        string[] gradeWords = { "Normal", "Secondary", "High-level", "Superior", "Rare" };
        int[] gradeLevels = { 3, 5, 7, 9, 10 };
        for (int g = 0; g < gradeWords.Length; g++)
        {
            if (KeyOf($"{gradeWords[g]} Cold Iron") is { } iron)
            {
                EnsureItem(iron, PhotoOfItem(metals.LastOrDefault() ?? ""), 400 + 300 * g, "Material", 11, gradeLevels[g], $"namelist '{gradeWords[g]} Cold Iron'; mining yield level {gradeLevels[g]} [low]; photo of the top metal [low]");
                _ores.Add((iron, gradeLevels[g]));
            }
            if (KeyOf($"{gradeWords[g]} Eaglewood") is { } wood)
            {
                EnsureItem(wood, PhotoOfItem(timbers.LastOrDefault() ?? ""), 400 + 300 * g, "Material", 11, gradeLevels[g], $"namelist '{gradeWords[g]} Eaglewood'; timber felling yield level {gradeLevels[g]} [low]; photo of the top timber [low]");
                _logs.Add((wood, gradeLevels[g]));
            }
        }
        for (int i = 1; i <= 10; i++)
            if (KeyOf($"Level {i} Mould") is { } mould)
            {
                EnsureItem(mould, 190101, 60 + 40 * i, "Material", 11, i, $"namelist 'Level {i} Mould' (makingitem.ini 'Cloth/Hat Model') [low]; sold by tailors [low]");
                _moulds.Add(mould);
            }
        if (KeyOf("Superfine Mould") is { } superfine)
        {
            EnsureItem(superfine, 190101, 2000, "Material", 11, 10, "namelist 'Superfine Mould' [low]; sold by tailors [low]");
            _moulds.Add(superfine);
        }

        string[] fishNames = { "Fish", "Sardine", "Tunny", "Ratfish", "Sea Snake", "Sea horse" };
        for (int i = 0; i < fishNames.Length; i++)
        {
            if (KeyOf(fishNames[i]) is not { } fish) continue;
            int level = Math.Max(1, i);
            EnsureItem(fish, PhotoOfItem(fish) is > 0 and int p ? p : PhotoOfItem("IDName00003422"), 20 + 20 * level, "Material", 11, level, $"fish (May 1st task lists) level {level} [low]; photo of Fish [low]");
            _fish.Add((fish, level));
        }
    }

    // ---------------------------------------------------------------- recipes

    private static readonly Dictionary<string, int> NumberWords = new(StringComparer.OrdinalIgnoreCase)
    {
        ["a"] = 1, ["one"] = 1, ["two"] = 2, ["three"] = 3, ["four"] = 4, ["five"] = 5, ["six"] = 6, ["seven"] = 7, ["eight"] = 8, ["nine"] = 9, ["ten"] = 10,
        ["eleven"] = 11, ["twelve"] = 12, ["thirteen"] = 13, ["fourteen"] = 14, ["fifteen"] = 15, ["sixteen"] = 16, ["seventeen"] = 17, ["eighteen"] = 18,
        ["nineteen"] = 19, ["twenty"] = 20, ["thirty"] = 30, ["forty"] = 40, ["fifty"] = 50,
        ["sixty"] = 60, ["seventy"] = 70, ["eighty"] = 80, ["ninety"] = 90, ["hundred"] = 100,
    };

    private static int? ParseCount(string word)
    {
        if (int.TryParse(word, out int n)) return n;
        int total = 0;
        foreach (string part in word.ToLowerInvariant().Split('-'))
        {
            if (!NumberWords.TryGetValue(part, out int value)) return null;
            total += value;
        }
        return total;
    }

    private static readonly Regex CountAndName = new(@"^(?<count>\d+|[A-Za-z]+(?:-[A-Za-z]+)?)\s+(?:(?:shares?|pieces?|bottles?|share)\s+)?(?:of\s*)?(?<name>.+)$", RegexOptions.IgnoreCase);

    private static string MaterialPhrase(string text)
    {
        string t = text.Trim().TrimEnd('.', ',', ';').Trim();
        t = Regex.Replace(t, @"Piecesof", "pieces of", RegexOptions.IgnoreCase);
        t = Regex.Replace(t, @"^(?:level (\d+) )?pieces of (level \d+ )?cloth$", "level $1$2 cloth", RegexOptions.IgnoreCase).Replace("level  ", "level ");
        t = Regex.Replace(t, @"\s+or\s+(other|any|metal|above|higher).*$", "", RegexOptions.IgnoreCase);
        t = Regex.Replace(t, @"\s+or\s*$", "", RegexOptions.IgnoreCase);
        t = Regex.Replace(t, @"\s+or above$", "", RegexOptions.IgnoreCase);
        // typos of the English makingitem.ini: "Level 6 pieces of Cloth", "Brass of", "level 5 Timber of", "lelvel 4 Timeber"
        t = Regex.Replace(t, @"^level (\d+) pieces of cloth$", "level $1 cloth", RegexOptions.IgnoreCase);
        t = Regex.Replace(t, @"\s+of$", "", RegexOptions.IgnoreCase);
        t = Regex.Replace(t, @"\blelvel\b", "level", RegexOptions.IgnoreCase);
        t = Regex.Replace(t, @"\bTimeber\b", "Timber", RegexOptions.IgnoreCase);
        t = Regex.Replace(t, @"\bleve\b", "level", RegexOptions.IgnoreCase);
        t = Regex.Replace(t, @"\blevel(\d)", "level $1", RegexOptions.IgnoreCase);
        t = Regex.Replace(t, @"^(?:cloth\s+)?(level \d+ cloth)$", "$1", RegexOptions.IgnoreCase);
        Match of = Regex.Match(t, @"^(?<thing>[A-Za-z ]+?)\s+of\s+level\s*(?<level>\d+)$", RegexOptions.IgnoreCase);
        if (of.Success) t = $"Level {of.Groups["level"].Value} {of.Groups["thing"].Value}";
        t = Regex.Replace(t, @"timberss", "timber", RegexOptions.IgnoreCase);
        t = Regex.Replace(t, @"^Mysterious Fruit$", "Mystic Fruit", RegexOptions.IgnoreCase); // makingitem.ini wording of the namelist's Mystic Fruit
        t = Regex.Replace(t, @"^level (\d+) cloth of$", "level $1 cloth", RegexOptions.IgnoreCase);
        // makingitem.ini names special materials differently from the namelist (inferred [low]): "Middling/High Grade/Classy
        // Cold Iron|Eaglewood" = Secondary/High-level/Superior grades; "Level N/Superfine Cloth|Hat Model" = "Level N/Superfine Mould".
        t = Regex.Replace(t, @"^Middling (Cold Iron|Eaglewood)$", "Secondary $1", RegexOptions.IgnoreCase);
        t = Regex.Replace(t, @"^High Grade (Cold Iron|Eaglewood)$", "High-level $1", RegexOptions.IgnoreCase);
        t = Regex.Replace(t, @"^Classy (Cold Iron|Eaglewood)$", "Superior $1", RegexOptions.IgnoreCase);
        t = Regex.Replace(t, @"^(Level \d+|Superfine) (Cloth|Hat) Model$", "$1 Mould", RegexOptions.IgnoreCase);
        return t.Trim();
    }

    private static readonly Regex VariantPrefix = new(@"^(High-level|High-quality|Rapid-fire|Light|Broad|Refined|Fine|Accurate|Sturdy)\s+(.+)$", RegexOptions.IgnoreCase);

    /// <summary>Level 9 Mast and Helm: makingitem.ini says 11 in a row of 1, 11, 21 ... 71, 11, 91 for
    /// the levels 1 to 10. Taken as a typo for 81 [ours, 2026-12-26].</summary>
    private static readonly Dictionary<string, int> SkillLevelTypos = new(StringComparer.Ordinal) { ["IDName00003934"] = 81, ["IDName00003954"] = 81 };

    /// <summary>What the drawing of a mast or helm is priced by: the piece's price from before it had a use (150 to 1230), so the
    /// drawings (225 to 1845) did not become dearer with the pieces.</summary>
    private static int? ShipPartDrawingBase(string piece)
        => int.TryParse(piece.AsSpan(6), out int number) && number is >= 3918 and <= 3956 && number % 2 == 0 ? 150 + 120 * ((number - 3918) / 2 % 10) : null;

    /// <summary>Masts and helms of level 1-10: twice the list price of their timber and metal. At 60 % success a piece costs 1.67 times
    /// its materials, so a builder earns a little from a captain, and nothing from an NPC shop, which pays half [ours, 2026-12-26].</summary>
    private static readonly int[] ShipPartPrices = [300, 670, 1190, 1560, 2010, 2460, 2910, 3640, 4090, 4540];

    /// <summary>Makes a crafted item known: hand-made data, else a quality variant of a known base item (same photo and props).</summary>
    private bool EnsureProduct(string key, string skill)
    {
        if (KnownItem(key)) return true;
        string? name = _client.Name(key);
        if (name == null) return false;
        Match variant = VariantPrefix.Match(name);
        if (!variant.Success || KeyOf(variant.Groups[2].Value) is not { } baseKey || !KnownItem(baseKey))
        {
            // Ship parts (masts, hulls, rudders...) are materials of the shipbuilding skill: generic item data.
            Match part = Regex.Match(name, @"^Level\s*(\d+)\s+", RegexOptions.IgnoreCase);
            if (skill != "SKILL_SHIPBUILDING" || !part.Success) return EnsureLabourProduct(key, name, skill);
            int level = int.Parse(part.Groups[1].Value);
            EnsureItem(key, 190101, ShipPartPrices[Math.Clamp(level, 1, ShipPartPrices.Length) - 1], "Ship Part", 11, level, $"shipbuilding product '{name}': generic photo [low], price 2 x its materials [ours]");
            return true;
        }
        double factor = variant.Groups[1].Value.ToLowerInvariant() switch { "light" => 1.3, "broad" => 1.6, "refined" => 3.0, "accurate" or "rapid-fire" => 1.8, _ => 2.0 };
        int price = (int)Math.Min(int.MaxValue / 4, PriceOfItem(baseKey) * factor);
        if (!HandHasGoods(key) && !_goods.ContainsKey(key))
        {
            _goods[key] = new GoodsOut { Photo = PhotoOfItem(baseKey), Price = Math.Max(1, price) };
            _goodsSources[key] = $"quality variant of {NameOf(baseKey)} ({baseKey}): same photo and props, price x{factor} [low]";
        }
        if (!HandHasProps(key) && !_itemProps.ContainsKey(key))
        {
            if (_handProps.TryGetProperty(baseKey, out JsonElement props))
                _itemProps[key] = props.EnumerateObject().ToDictionary(p => p.Name, p => (object)p.Value.Clone());
            else if (_itemProps.TryGetValue(baseKey, out Dictionary<string, object>? made))
                _itemProps[key] = new Dictionary<string, object>(made);
            DropShopWeaponMark(key);
        }
        return true;
    }

    /// <summary>"This article is unrepairable" stands in the client's data on the plain shop weapon, never on what a craftsman
    /// makes of it (suspend_goods.ini): props copied from that weapon must not carry the mark over.</summary>
    private void DropShopWeaponMark(string product)
    {
        if (_itemProps.TryGetValue(product, out Dictionary<string, object>? copied)) copied.Remove("Unrepairable");
    }

    /// <summary>makingitem.ini sections no recipe was built from in the first pass (product or a material unknown then): the
    /// crafting pass (Generator.CraftingProducts070.cs) tries them again once every item source has run.</summary>
    private readonly List<IniSection> _recipesLeftOut = new();

    private enum RecipeBuild { Built, NoSkill, UnknownProduct, Unresolved }

    private void BuildRecipes()
    {
        int skipped = 0, unresolved = 0, recovered = 0;
        var unknownMaterials = new SortedDictionary<string, int>();
        foreach (IniSection section in _client.Ini("ini/window/makingitem.ini").Sections)
        {
            if (!section.Name.StartsWith("IDName", StringComparison.OrdinalIgnoreCase)) continue;
            RecipeBuild built = TryBuildRecipe(section, null, null, unknownMaterials, ref recovered, out string why);
            if (built == RecipeBuild.Built) continue;
            _recipesLeftOut.Add(section);
            if (built == RecipeBuild.Unresolved) { unresolved++; continue; }
            skipped++;
            if (built == RecipeBuild.NoSkill ? skipped <= 6 : skipped <= 12) _notes.Add(why);
        }
        _notes.Add($"recipes: {_recipes.Count} built ({recovered} with materials read from the Chinese template), {skipped} without a known skill or product, {unresolved} with unresolved materials");
        foreach ((string phrase, int n) in unknownMaterials.OrderByDescending(p => p.Value).Take(15)) _notes.Add($"recipe material not resolved: '{phrase}' x{n}");
    }

    /// <summary>
    /// One makingitem.ini section into a recipe. <paramref name="product"/> replaces the section key as the article made (a
    /// section whose namelist key is a mislabelled twin of a known article: Generator.CraftingProducts070.cs); <paramref
    /// name="aliases"/> resolves material phrases the namelist words differently.
    /// </summary>
    private RecipeBuild TryBuildRecipe(IniSection section, string? product, IReadOnlyDictionary<string, string>? aliases,
        SortedDictionary<string, int> unknownMaterials, ref int recovered, out string why)
    {
        why = "";
        int count = section.GetInt("attribR_count", 0);
        List<string> lines = Enumerable.Range(1, count).Select(i => Clean(section.Get("attribR" + i))).Where(s => s.Length > 0).ToList();
        string? skillLine = lines.FirstOrDefault(l => Regex.IsMatch(l, @"skill", RegexOptions.IgnoreCase));
        if (skillLine == null) { why = $"recipe skipped (no skill line): {section.Name}"; return RecipeBuild.NoSkill; }
        string? skill = _skillKeys.Where(pair => Regex.IsMatch(skillLine, Regex.Escape(pair.Key).Replace("\\ ", "\\s*"), RegexOptions.IgnoreCase)).Select(pair => pair.Value).FirstOrDefault();
        Match level = Regex.Match(skillLine, @"(\d+)");
        if (skill == null || !level.Success) { why = $"recipe skipped (skill line): {section.Name} '{skillLine}'"; return RecipeBuild.NoSkill; }
        product ??= section.Name.Trim();
        if (!EnsureProduct(product, skill)) { why = $"recipe skipped (unknown product): {section.Name} '{_client.Name(section.Name)}'"; return RecipeBuild.UnknownProduct; }

        var ingredients = new List<IngredientOut>();
        bool ok = true;
        foreach (string line in lines.Where(l => l != skillLine))
        {
            string body = Regex.Replace(line, @"^.*?consumption\s*:\s*", "", RegexOptions.IgnoreCase);
            // "One hundred and thirty shares of ..." is one count, not two materials split at "and"
            body = Regex.Replace(body, @"\b(?<h>one|two|three|four|five)\s+hundred(?:\s+and\s+(?<t>[a-z]+(?:-[a-z]+)?))?", m =>
                (100 * ParseCount(m.Groups["h"].Value)!.Value + (m.Groups["t"].Success ? ParseCount(m.Groups["t"].Value) ?? 0 : 0)).ToString(), RegexOptions.IgnoreCase);
            foreach (string segment in Regex.Split(body, @",|;|\band\b"))
            {
                string s = segment.Trim();
                if (s.Length == 0) continue;
                Match m = CountAndName.Match(s);
                int amount = 1;
                string phrase = s;
                if (m.Success && ParseCount(m.Groups["count"].Value) is int n)
                {
                    amount = n;
                    phrase = m.Groups["name"].Value;
                }
                string raw = phrase.Trim().TrimEnd('.', ',', ';').Trim();
                phrase = MaterialPhrase(phrase);
                string? key = aliases != null && (aliases.TryGetValue(raw, out string? a) || aliases.TryGetValue(phrase, out a)) ? a : phrase.Equals("Sage", StringComparison.OrdinalIgnoreCase) ? SageHerb : KeyOf(phrase);
                if (key == null)
                {
                    unknownMaterials[phrase] = unknownMaterials.GetValueOrDefault(phrase) + 1;
                    ok = false;
                    continue;
                }
                if (!KnownItem(key))
                {
                    // the second pass takes only materials that are real articles by then (no generic stand-in for a quest weapon)
                    if (aliases != null) { unknownMaterials[phrase] = unknownMaterials.GetValueOrDefault(phrase) + 1; ok = false; continue; }
                    // Fine Wool is a monster's drop first (BuildResearchLoot): its picture and price come from there
                    if (key == FineWool) EnsureItem(key, 170318, 27, "Material", 11, 1, $"{MonsterDropSource}; photo of Hide [low]; price 15+12*L [low]");
                    else EnsureItem(key, 190101, 50, "Material", 11, 1, "recipe material without other data: generic photo and price [low]");
                }
                IngredientOut? same = ingredients.FirstOrDefault(i => i.Name == key);
                if (same != null) same.Amount += amount;
                else ingredients.Add(new IngredientOut { Name = key, Amount = Math.Max(1, amount), Level = 1 });
            }
        }
        // The English text words some materials unlike the namelist ("Iron Ore level 1", "Red Copper Ore", "Thyme"): the
        // Chinese template of the same section names them exactly (mapped.ini) [high].
        if ((!ok || ingredients.Count == 0) && ChineseIngredients(section.Name) is { Count: > 0 } chinese) { ingredients = chinese; ok = true; recovered++; }
        if (!ok || ingredients.Count == 0) { why = $"recipe materials not resolved: {section.Name} '{_client.Name(section.Name)}'"; return RecipeBuild.Unresolved; }
        int required = Math.Max(1, int.Parse(level.Groups[1].Value));
        bool typo = SkillLevelTypos.TryGetValue(product, out int meant);
        if (typo) required = meant;
        _recipes.Add(new RecipeOut
        {
            Name = product,
            Category = skill,
            SkillLevel = required,
            Photo = PhotoOfItem(product),
            Amount = 1,
            Seconds = 3 + required / 20,
            Ingredients = ingredients,
            SuccessPercent = 70,
            Source = product == section.Name.Trim()
                ? $"makingitem.ini (skill, level, materials) [high]{(typo ? $", skill level {level.Groups[1].Value} there taken as a typo for {meant} [ours]" : "")}; success 70% +5%/level [low]"
                : $"makingitem.ini [{section.Name}] (skill, level, materials) [high], makes {product} (Generator.CraftingProducts070); success 70% +5%/level [low]",
        });
        return RecipeBuild.Built;
    }

    // ---------------------------------------------------------------- loot

    /// <summary>Creature name keyword -> drop item names (client namelist), first is the signature drop. Curated [low].</summary>
    private static readonly (string Keyword, string[] Drops)[] LootByKeyword =
    {
        ("crab", new[] { "Crab Pincers", "Crab Shell" }),
        ("reindeer", new[] { "Pilose Antler", "Deerskin" }),
        ("deer", new[] { "Deerskin", "Pilose Antler" }),
        ("fox", new[] { "Worn Hide", "Small Hide" }),
        ("wolf", new[] { "Wolf Skin", "Wolf Fang", "Wolf Hair" }),
        ("jackal", new[] { "Jackal Fang", "Small Hide" }),
        ("coyote", new[] { "Coyote Fang", "Small Hide" }),
        ("hyena", new[] { "Wolf Fang", "Small Hide" }),
        ("bear", new[] { "Bearskin", "Bear's Paw", "Bear's Gallbladder" }),
        ("boar", new[] { "Boar Blood", "Tusk", "Meat" }),
        ("pig", new[] { "Meat", "Boar Blood" }),
        ("bat", new[] { "Bat Tooth", "Bat Wing" }),
        ("bee", new[] { "Bee Sting" }),
        ("scorpion", new[] { "Scorpion Tail", "Scorpion Venom" }),
        ("snake", new[] { "Snake Venom", "Snake Gall" }),
        ("viper", new[] { "Viper", "Snake Venom" }),
        ("turtle", new[] { "Turtle Shell" }),
        ("tortoise", new[] { "Turtle Shell" }),
        ("shark", new[] { "Shark Tooth" }),
        ("seal", new[] { "Sealskin" }),
        ("cow", new[] { "Cowhide", "Meat" }),
        ("bull", new[] { "Cowhide", "Meat" }),
        ("buffalo", new[] { "Cowhide", "Meat" }),
        ("sheep", new[] { "Meat", "Wool" }),
        ("goat", new[] { "Meat", "Wool" }),
        ("bellwether", new[] { "Meat", "Wool" }),
        ("frog", new[] { "Frog Leg" }),
        ("lizard", new[] { "Lizard Tongue", "Lizard Tail" }),
        ("spider", new[] { "Cobweb" }),
        ("tarantula", new[] { "Cobweb" }),
        ("tiger", new[] { "Striped Tiger Hide", "Sharp Claw" }),
        ("zebra", new[] { "Zebra Hide" }),
        ("rhino", new[] { "Tusk", "Advanced Hide" }),
        ("mummy", new[] { "Dry Mummy Bandage" }),
        ("snail", new[] { "Red Snail" }),
        ("monkey", new[] { "Small Hide" }),
        ("elephant", new[] { "Tusk", "Advanced Hide" }),
        ("crocodile", new[] { "Advanced Hide", "Sharp Claw" }),
        ("lion", new[] { "Advanced Hide", "Sharp Claw" }),
    };

    private void BuildLoot()
    {
        int generic = PhotoOfItem("IDName00003468");
        var tierDrops = new HashSet<string>(StringComparer.Ordinal);
        // tier: the monster's level / 10. The creature tables passed the level itself and took the first creature of a keyword,
        // so the Red Fox's Worn Hide got the numbers of the Fox Spirit (92): level 47, 1,119 silver. Grade and price now come
        // from the lowest monster at the end (GradeMonsterDrops; owner 2026-12-25).
        string? Drop(string name, int tier, bool byCreature = false)
        {
            string? key = KeyOf(name);
            if (key == null) return null;
            if (!KnownItem(key)) EnsureItem(key, generic > 0 ? generic : 190101, 15 + 12 * tier, "Material", 11, DropGrade(tier * 10), $"{MonsterDropSource}; photo of Hide [low]; price 15+12*L [low]");
            if (byCreature && _goodsSources.GetValueOrDefault(key)?.StartsWith(MonsterDropSource + "; photo", StringComparison.Ordinal) == true && !tierDrops.Contains(key)) _creatureDrops.Add(key);
            return key;
        }

        // Tier tables: generic animal parts and a healing potion, by monster level.
        string? meat = Drop("Meat", 0), small = Drop("Small Hide", 0), hide = Drop("Advanced Hide", 4);
        tierDrops.UnionWith(new[] { meat, small, hide }.OfType<string>()); // priced by their own tier above
        string potion = "IDName00003637";
        for (int tier = 0; tier <= 10; tier++)
        {
            var table = new List<LootOut>();
            if (meat != null && tier <= 4) table.Add(new LootOut { Item = meat, ChancePercent = 30 });
            if (small != null && tier <= 5) table.Add(new LootOut { Item = small, ChancePercent = 25 });
            if (hide != null && tier >= 3) table.Add(new LootOut { Item = hide, ChancePercent = 20 });
            if (KnownItem(potion)) table.Add(new LootOut { Item = potion, ChancePercent = 5 + tier });
            _lootTables["tier" + tier] = table;
        }

        // Per creature model: signature drops from the creature's name.
        foreach (CreatureOut creature in _creatures.Values)
        {
            string name = creature.Name.ToLowerInvariant();
            (string Keyword, string[] Drops) match = LootByKeyword.FirstOrDefault(k => Regex.IsMatch(name, $@"\b{Regex.Escape(k.Keyword)}"));
            if (match.Drops == null) continue;
            int level = _monsters.Where(m => m.Model == creature.Model).Select(m => m.Level).DefaultIfEmpty(0).Min();
            var table = new List<LootOut>();
            // A drop named after the creature itself ("Wild Wolf Fang", "Killer Bee Sting") comes first.
            string? own = _client.Names.Where(p => p.Key.StartsWith("IDName") && p.Value.StartsWith(creature.Name + " ", StringComparison.OrdinalIgnoreCase)
                    && Regex.IsMatch(p.Value, @"(Fang|Sting|teeth|Tooth|leg|Bandage|tongue|cobweb|Hide|Shell)$", RegexOptions.IgnoreCase))
                .Select(p => p.Key).OrderBy(k => k, StringComparer.Ordinal).FirstOrDefault();
            for (int i = 0; i < match.Drops.Length; i++)
                if (Drop(match.Drops[i], level / 10, byCreature: true) is { } key && table.All(t => t.Item != key))
                    table.Add(new LootOut { Item = key, ChancePercent = table.Count == 0 ? 60 : 30 });
            if (own != null && Drop(NameOf(own), level / 10, byCreature: true) is { } ownKey && table.All(t => t.Item != ownKey)) table.Add(new LootOut { Item = ownKey, ChancePercent = 30 });
            if (table.Count == 0) continue;
            string tableName = "model" + creature.Model;
            _lootTables[tableName] = table;
            _lootByModel[creature.Model] = tableName;
        }
        BuildResearchLoot((name, tier) => Drop(name, tier));
    }

    private const string MonsterDropSource = "monster drop";

    /// <summary>The body parts BuildLoot's creature tables brought in: priced by the lowest monster that drops them.</summary>
    private readonly HashSet<string> _creatureDrops = new(StringComparer.Ordinal);

    /// <summary>Silver of a body part [server]: 15 + 12 for every ten levels of its lowest monster, at least one step (27).</summary>
    private static int DropPrice(int monsterLevel) => 15 + 12 * Math.Max(1, monsterLevel / 10);

    /// <summary>Material grade of a body part by its monster's level [low]: 1 below level 20, 6 at 100, inside the 1-11 of the
    /// Almanac's hunting list.</summary>
    private static int DropGrade(int monsterLevel) => Math.Max(1, monsterLevel / 10 / 2 + 1);

    /// <summary>
    /// The grade (Level) of the materials monsters drop, once every loot table is final: the VCO Almanac 1.09 hunting list
    /// names twelve of them (Worn Hide 1, Pilose Antler 2 ... Perfect Hide 11) [medium]; any other body part takes the grade
    /// of the lowest monster that drops it [low], whatever creature the keyword tables met first.
    /// </summary>
    private void GradeMonsterDrops()
    {
        var lowest = new Dictionary<string, (int Level, string Name)>(StringComparer.Ordinal);
        void Meet(string? loot, int model, int level, string name)
        {
            string table = !string.IsNullOrEmpty(loot) ? loot : _lootByModel.GetValueOrDefault(model) ?? "tier" + Math.Clamp(level / 10, 0, 10);
            foreach (LootOut drop in _lootTables.GetValueOrDefault(table) ?? new List<LootOut>())
                if (!lowest.TryGetValue(drop.Item, out var had) || level < had.Level) lowest[drop.Item] = (level, name);
        }
        foreach (MonsterOut m in _monsters) Meet(m.Loot, m.Model, m.Level, m.Name);
        foreach (JsonElement m in _handMonsters.EnumerateArray())
            Meet(m.TryGetProperty("Loot", out JsonElement loot) ? loot.GetString() : null, m.GetProperty("Model").GetInt32(), m.GetProperty("Level").GetInt32(), m.GetProperty("Name").GetString() ?? "");

        var almanac = new Dictionary<string, int>(StringComparer.Ordinal);
        string path = Path.Combine(_gameFolder, "research-070", "almanac-109", "hunting_items.csv");
        if (File.Exists(path))
            foreach (ItemCsv.Row row in ItemCsv.Read(path))
                foreach (string name in row["name"].Split('+', StringSplitOptions.RemoveEmptyEntries))
                    if (KeyOf(name == "Fur" ? "Fur of Palladium" : name) is { } key && row.Int("level_n") is int grade) almanac[key] = grade;

        int changed = 0;
        foreach (string key in lowest.Keys.Concat(almanac.Keys).Distinct().OrderBy(k => k, StringComparer.Ordinal))
        {
            // trade goods of the same name (Pilose Antler) keep their trade level
            if (HandHasProps(key) || !_itemProps.TryGetValue(key, out Dictionary<string, object>? props) || props.GetValueOrDefault("GoodsType")?.ToString() != "Material") continue;
            string source = _goodsSources.GetValueOrDefault(key) ?? "";
            bool listed = almanac.TryGetValue(key, out int grade);
            if (!listed)
            {
                if (!source.StartsWith(MonsterDropSource, StringComparison.Ordinal)) continue;
                grade = DropGrade(lowest[key].Level);
            }
            int was = Convert.ToInt32(props.GetValueOrDefault("Level") is JsonElement e ? e.GetInt32() : props.GetValueOrDefault("Level", 1), CultureInfo.InvariantCulture);
            if (was == grade) continue;
            _itemProps[key] = props = new Dictionary<string, object>(props) { ["Level"] = grade };
            if (_goodsSources.ContainsKey(key))
                _goodsSources[key] = source + (listed ? $" | level {grade} (was {was}): {AlmanacCite} hunting items [medium]" : $" | level {grade} (was {was}): lowest monster {lowest[key].Name}, level {lowest[key].Level} [low]");
            changed++;
        }
        if (KeyOf("Money") is { } money) _creatureDrops.Add(money); // 75 from the monster's level 50, but level 10 monsters drop it
        foreach (string key in _creatureDrops.Where(lowest.ContainsKey))
            if (_goods.TryGetValue(key, out GoodsOut? goods)) goods.Price = Math.Min(goods.Price, DropPrice(lowest[key].Level)); // only the faulty ones, none gets dearer
        _notes.Add($"monster drops: {changed} material grade(s) set by the Almanac's hunting list or the lowest monster");
    }

    // ---------------------------------------------------------------- gathering nodes

    private List<string> ToolsFor(string pattern)
        => Enumerable.Range(3397, 9).Select(i => $"IDName0000{i}").Where(k => Regex.IsMatch(NameOf(k), pattern, RegexOptions.IgnoreCase)).ToList();

    private void BuildNodes()
    {
        List<string> picks = ToolsFor("pickaxe"), axes = ToolsFor("timber"), hoes = ToolsFor("hoe");
        foreach (string tool in picks.Concat(axes).Concat(hoes))
            EnsureItem(tool, PhotoOfItem(picks.Concat(axes).Concat(hoes).First(t => KnownItem(t) && NameOf(t).Split(' ').Last() == NameOf(tool).Split(' ').Last())), 400, "Tool", 10, 1, "gathering tool (namelist name); photo of the inferior tool [low]; price [low]", 2);
        foreach (SceneInfo scene in _scenes.Values.OrderBy(s => s.Id))
        {
            int n = 0;
            foreach (Mark mark in scene.Marks.Where(m => m.Kind == "area"))
            {
                (string skill, List<string> tools, List<(string Key, int Level)> yields) = mark.Role switch
                {
                    "mining district" => ("SKILL_MINING", picks, _ores),
                    "timber felling district" => ("SKILL_LUMBER", axes, _logs),
                    "agricultural district" => ("SKILL_PLANTING", hoes, _crops),
                    _ => ("", new List<string>(), new List<(string, int)>()),
                };
                if (skill.Length == 0 || yields.Count == 0) continue;
                var ground = scene.Ground(mark.X, mark.Z, mark.Y);
                _nodes.Add(new NodeOut
                {
                    Id = $"{scene.Id}-{++n}",
                    Scene = scene.Id,
                    Name = mark.Text,
                    Skill = skill,
                    Tools = tools,
                    X = mark.X,
                    Y = ground.Y,
                    Z = mark.Z,
                    Reach = 25f,
                    Yields = yields.Select(y => new YieldOut { Item = y.Key, Level = y.Level }).ToList(),
                    Source = $"map mark '{mark.Text}' of {scene.Id} [high: place]; yields by level [low]; reach 25 [low]",
                });
            }
            if (scene.Kind == "offshore" && _fish.Count > 0)
                _nodes.Add(new NodeOut
                {
                    Id = $"{scene.Id}-fishing",
                    Scene = scene.Id,
                    Name = "fishing ground",
                    Skill = "SKILL_HALIEUTICS",
                    // the three 0.70 fishing nets (suspend_goods.ini "Necessity for fishing, unrepairable." [client];
                    // tiers 1-3 / 4-7 / 8-10: vc.woniu.com 2008 [medium]); itemprops.json holds their props
                    Tools = ["IDName00003395", "S/Fishnet", "IDName00003396"],
                    X = scene.MapCenter.X,
                    Z = scene.MapCenter.Y,
                    Reach = 100000f,
                    Yields = _fish.Select(y => new YieldOut { Item = y.Key, Level = y.Level }).ToList(),
                    Source = $"offshore scene {scene.Id}: the whole scene is a fishing ground [low]",
                });
        }
    }
}
