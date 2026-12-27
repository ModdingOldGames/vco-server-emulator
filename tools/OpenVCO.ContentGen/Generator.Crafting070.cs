using System.Text.RegularExpressions;
using OpenVCO.Formats.Ini;

namespace OpenVCO.ContentGen;

/// <summary>
/// Crafting extras (docs/audit-crafting.md): materials the English makingitem.ini words differently from the namelist are
/// read from the Chinese window_template/makingitem.ini (same sections, the names match mapped.ini exactly); the material
/// families the Compose window's "replace with high level materials" box draws on; and the drawing each recipe needs.
/// </summary>
public sealed partial class Generator
{
    private readonly SortedDictionary<string, List<string>> _recipeFamilies = new(StringComparer.Ordinal);
    private readonly SortedDictionary<string, string> _drawingBases = new(StringComparer.Ordinal);
    private Dictionary<string, List<(string Name, int Amount)>>? _chineseRecipes;

    private static readonly Regex ChineseMaterial = new(@"材料消耗[:：]\s*(?<name>.+?)(?:或.*)?[×xX\*](?<n>\d+)\s*$");
    private static readonly Regex ChineseMaterialCountFirst = new(@"材料消耗[:：]\s*(?<n>\d+)\s*(?:个|份)?(?<name>.+?)\s*$");

    /// <summary>The materials of one makingitem.ini section from the Chinese template (window_template/makingitem.ini, GBK):
    /// "材料消耗：百里香或百里香等级以上的普通农作物×4". Null when the section or a name is unknown.</summary>
    private List<IngredientOut>? ChineseIngredients(string section)
    {
        if (_chineseRecipes == null)
        {
            _chineseRecipes = new Dictionary<string, List<(string, int)>>(StringComparer.OrdinalIgnoreCase);
            if (!_client.Exists("ini/window_template/makingitem.ini")) return null;
            System.Text.Encoding.RegisterProvider(System.Text.CodePagesEncodingProvider.Instance);
            string text = System.Text.Encoding.GetEncoding(936).GetString(File.ReadAllBytes(_client.Path("ini/window_template/makingitem.ini")));
            List<(string, int)>? current = null;
            foreach (string raw in text.Split('\n'))
            {
                string line = raw.TrimEnd('\r').Replace('\x03', ' ').Trim();
                if (line.StartsWith('[') && line.EndsWith(']')) { current = new(); _chineseRecipes[line[1..^1].Trim()] = current; continue; }
                if (current == null || !line.StartsWith("attribR", StringComparison.OrdinalIgnoreCase) || line.IndexOf('=') is not (> 0 and int eq)) continue;
                string value = line[(eq + 1)..].Trim();
                Match m = ChineseMaterial.Match(value);
                if (!m.Success) m = ChineseMaterialCountFirst.Match(value);
                if (m.Success) current.Add((m.Groups["name"].Value.Trim(), int.Parse(m.Groups["n"].Value)));
            }
        }
        if (!_chineseRecipes.TryGetValue(section, out var materials) || materials.Count == 0) return null;
        var list = new List<IngredientOut>();
        foreach ((string name, int amount) in materials)
        {
            if (KeyOfChinese(name) is not { } key || !KnownItem(key)) return null;
            IngredientOut? same = list.FirstOrDefault(i => i.Name == key);
            if (same != null) same.Amount += amount;
            else list.Add(new IngredientOut { Name = key, Amount = Math.Max(1, amount), Level = 1 });
        }
        return list;
    }

    /// <summary>
    /// Material ladders, lowest level first: metals and timbers (stuffmap.ini ConsResMetal / ConsResWood), cloth (Level N
    /// Cloth), ores, logs and crops (BuildMaterials). makingitem.ini words each material "X or other metals of higher level";
    /// the ingredient's Level is its place on its ladder.
    /// </summary>
    private void BuildRecipeFamilies()
    {
        IniFile? map = _client.Exists("ini/window/stuffmap.ini") ? _client.Ini("ini/window/stuffmap.ini") : null;
        List<string> Ladder(string section) => map?.Sections.FirstOrDefault(s => s.Name == section)?.Entries.Select(e => e.Value?.Trim() ?? "").Where(v => v.Length > 0).ToList() ?? new();
        _recipeFamilies["Metal"] = Ladder("ConsResMetal");
        _recipeFamilies["Timber"] = Ladder("ConsResWood");
        _recipeFamilies["Cloth"] = Enumerable.Range(1, 10).Select(i => KeyOf($"Level {i} Cloth")).OfType<string>().ToList();
        _recipeFamilies["Ore"] = _ores.OrderBy(o => o.Level).Select(o => o.Key).ToList();
        // The generic Ore still held from before 2026-12-25 keeps its place above Impure Mineral, so it still stands in for it.
        if (KeyOf(GenericOre) is { } generic && _recipeFamilies["Ore"].Count > 0) _recipeFamilies["Ore"].Insert(1, generic);
        _recipeFamilies["Log"] = _logs.OrderBy(o => o.Level).Select(o => o.Key).ToList();
        _recipeFamilies["Crop"] = _crops.Select((c, i) => (c, i)).OrderBy(p => p.c.Level).ThenBy(p => p.i).Select(p => p.c.Key).Distinct().ToList();
        foreach (string family in _recipeFamilies.Where(p => p.Value.Count == 0).Select(p => p.Key).ToList()) _recipeFamilies.Remove(family);
        var level = new Dictionary<string, int>();
        foreach (List<string> ladder in _recipeFamilies.Values)
            for (int i = 0; i < ladder.Count; i++) level.TryAdd(ladder[i], i + 1);
        foreach (IngredientOut ingredient in _recipes.SelectMany(r => r.Ingredients))
            ingredient.Level = level.GetValueOrDefault(ingredient.Name, 1);
    }

    private static readonly Regex DrawingWords = new(@"\b(drawings?|recipe|recipes|handbook|prescription|design)\b", RegexOptions.IgnoreCase);
    private static readonly Regex DrawingVariantWords = new(@"\b(broad|light|high-level|high-quality|refined|accurate|rapid-fire|precise|sturdy|fine|male|female|men|women|man|woman|for|men's|women's)\b", RegexOptions.IgnoreCase);
    private static readonly HashSet<string> DrawingSkills = new(StringComparer.Ordinal) { "SKILL_FOUNDRY", "SKILL_SEWING", "SKILL_ALCHEMY", "SKILL_SHIPBUILDING" };

    private static string DrawingNorm(string name)
    {
        string n = name.ToLowerInvariant().Replace("armour", "armor").Replace("’", "'");
        n = DrawingWords.Replace(n, " ");
        n = DrawingVariantWords.Replace(n, " ");
        return Regex.Replace(n, @"[^a-z0-9]+", " ").Trim();
    }

    /// <summary>
    /// Drawings whose English name lacks the word "Drawing", so no name search finds them: the level 9 command sword and the level 1
    /// and 9 command falchions (weapon -> drawing). The Chinese mapped.ini names them (中将指挥剑设计图, 仕官指挥刀设计图,
    /// 中将指挥刀设计图), suspend_goods.ini has their "Right click to use", and the key order is that of the weapons [client].
    /// </summary>
    private static readonly Dictionary<string, string> NamelessDrawings = new(StringComparer.Ordinal)
    {
        ["IDName_XZB000009"] = "IDName_XDJ001017",
        ["IDName_XZB000016"] = "IDName_XDJ001019",
        ["IDName_XZB000024"] = "IDName_XDJ001027",
    };

    /// <summary>
    /// Articles whose drawing has another English word than they ("Cannoneer Hat Drawing", "Male Cannon Operator Hat"), so no name
    /// search finds it: product -> drawing, joined by the Chinese 0.70 names (商人装 商人男装, 舵手装 舵手男装, 火炮手装 火炮手男装,
    /// 庸兵皮甲, 王者战甲, 经贸家服 经贸家男装, 圣殿骑士甲, 火炮手帽, 庸兵帽, 勇者帽, 王者战盔, 圣殿骑士盔, 舰长帽, 大斧) [client];
    /// 17173 and IGG name the same drawings for these recipes (research-070 recipes_found.csv). A drawing of this list teaches only
    /// the articles listed: "Broad Axe Drawing" (大斧) is not that of the level 1 Broad Axe (板斧), and the level 51 "Warrior Hat"
    /// (勇者帽) not that of the level 11 one (战士帽).
    /// </summary>
    private static readonly Dictionary<string, string> DrawingsByChineseName = new(StringComparer.Ordinal)
    {
        ["IDName00000679"] = "IDName00003765", ["IDName00000680"] = "IDName00003765", // Merchant Suit
        ["IDName00000681"] = "IDName00003766", ["IDName00000682"] = "IDName00003766", // Helmsman Uniform
        ["IDName00000689"] = "IDName00003769", ["IDName00000690"] = "IDName00003769", // Cannon Operator Uniform
        ["IDName00000693"] = "IDName00003770", ["IDName00000694"] = "IDName00003770", // High-Level Private Armor
        ["IDName00000741"] = "IDName00003782", ["IDName00000742"] = "IDName00003782", // High-Level Warrior Lord Armor
        ["IDName00000745"] = "IDName00003783", ["IDName00000746"] = "IDName00003783", // Economist Dress
        ["IDName00000510"] = "IDName00003801", ["IDName00000540"] = "IDName00003801", // Cannon Operator Hat
        ["IDName00000512"] = "IDName00003803", ["IDName00000542"] = "IDName00003803", // Private Hat
        ["IDName00000515"] = "IDName00003806", ["IDName00000545"] = "IDName00003806", // Warrior Hat of level 51
        ["IDName00000524"] = "IDName00003815", ["IDName00000554"] = "IDName00003815", // Lord Helmet
        ["IDName00000729"] = "IDName00003779", ["IDName00000730"] = "IDName00003779", // High-Level Paladin Armor
        ["IDName00000521"] = "IDName00003812", ["IDName00000551"] = "IDName00003812", // Knight Templar Helmet
        ["IDName00000525"] = "IDName00003816", ["IDName00000555"] = "IDName00003816", // Admiral Hat
        ["IDName00000446"] = "IDName00003733", ["IDName00000447"] = "IDName00003733", ["IDName00000448"] = "IDName00003733", // Broadaxe
    };

    /// <summary>
    /// The drawing of each Foundry / Sewing / Alchemy / Shipbuilding recipe (vc.woniu.com cjwt: "learn the drawing before you
    /// compose" [medium]): the 0.70 namelist key just before the product when it is a drawing or recipe book (alchemy: recipe book
    /// N, potion N+1 [high, key order]), else the drawing whose name is the product's family name ("Cutlass Drawing" for Broad,
    /// Light and High-level Cutlass: one drawing teaches the family [medium]). Drawings become articles (paper icon 140802,
    /// price 1.5x the family's base article [estimate: wikihouse Battle Axe 127,000 / drawing 180,000, Breech-loading 245,000 /
    /// 400,000]); the server sells each where its base article is sold.
    /// </summary>
    private void BuildDrawings()
    {
        var byNorm = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach ((string key, string name) in _client.Names.OrderBy(p => p.Key, StringComparer.Ordinal))
        {
            if (!key.StartsWith("IDName", StringComparison.OrdinalIgnoreCase) || name.Any(c => c > 0x7e) || !DrawingWords.IsMatch(name)) continue;
            byNorm.TryAdd(DrawingNorm(name), key);
        }
        int matched = 0, open = 0;
        foreach (RecipeOut recipe in _recipes.Where(r => DrawingSkills.Contains(r.Category)))
        {
            // a Reborn recipe keeps the quest-reward drawing it was written with (reborn-chains.json); its 0.70 drawing (a sea
            // boss drop) still teaches it, as a second drawing
            bool reborn = recipe.Drawing?.StartsWith("OVR", StringComparison.Ordinal) == true;
            string product = NameOf(recipe.Name);
            string? drawing = null;
            if (Regex.Match(recipe.Name, @"^IDName(\d{8})$") is { Success: true } id)
            {
                string before = "IDName" + (int.Parse(id.Groups[1].Value) - 1).ToString("D8");
                if (_client.Name(before) is { } name && DrawingWords.IsMatch(name) && DrawingNorm(name) == DrawingNorm(product)) drawing = before;
            }
            drawing ??= NamelessDrawings.GetValueOrDefault(recipe.Name) ?? DrawingsByChineseName.GetValueOrDefault(recipe.Name);
            if (drawing == null && byNorm.GetValueOrDefault(DrawingNorm(product)) is { } alike && !DrawingsByChineseName.ContainsValue(alike)) drawing = alike;
            if (drawing == null) { if (!reborn) open++; continue; }
            if (reborn) (recipe.AlsoTaughtBy ??= new()).Add(drawing);
            else recipe.Drawing = drawing;
            matched++;
            string family = Regex.Replace(DrawingVariantWords.Replace(product, " "), @"\s+", " ").Trim();
            string baseKey = KeyOf(family) is { } b && KnownItem(b) ? b : recipe.Name;
            if (!_drawingBases.ContainsKey(drawing)) _drawingBases[drawing] = baseKey;
            else if (_drawingBases[drawing] != baseKey && PriceOfItem(baseKey) < PriceOfItem(_drawingBases[drawing])) _drawingBases[drawing] = baseKey;
        }
        foreach ((string drawing, string baseKey) in _drawingBases)
        {
            int price = (int)Math.Min(int.MaxValue / 4, Math.Max(100L, (ShipPartDrawingBase(baseKey) ?? PriceOfItem(baseKey)) * 3L / 2));
            EnsureItem(drawing, 140802, price, "Drawing", 15, 1, $"drawing of {NameOf(baseKey)} ({baseKey}): paper icon [estimate], price 1.5x the base article [estimate]");
        }
        _notes.Add($"drawings: {matched} recipe(s) need one of {_drawingBases.Count} drawing(s); {open} craft recipe(s) without a drawing in the namelist");
        if (Is070) ApplyDrawingSources070();
    }
}
