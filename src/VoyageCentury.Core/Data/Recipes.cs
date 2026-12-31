using System.Text.Json;
using VoyageCentury.Core.Configuration;
using VoyageCentury.Core.Logging;

namespace VoyageCentury.Core.Data;

public sealed class RecipeIngredient
{
    public string Name { get; set; } = "";
    public int Amount { get; set; } = 1;
    public int Level { get; set; } = 1;
}

public sealed class RecipeDefinition
{
    public string Name { get; set; } = "";
    public string Category { get; set; } = "";
    public int Photo { get; set; }
    public int Amount { get; set; } = 1;
    public int Seconds { get; set; } = 3;
    public int SkillLevel { get; set; } = 1;
    public List<RecipeIngredient> Ingredients { get; set; } = [];
    /// <summary>The drawing (design drawing / recipe book item) a character must have learned before the recipe shows in its
    /// Compose window and can be made ("" = none: material processing, or no drawing of the product in the 0.70 namelist).
    /// vc.woniu.com cjwt (2008): "to compose an item you must first learn its drawing; plain drawings are sold by NPCs, high
    /// ones come from quests and pirates" [medium].</summary>
    public string Drawing { get; set; } = "";
    /// <summary>Further drawings that teach the same recipe (a Dragon weapon: its Order of the Dragon pattern is
    /// &lt;see cref="Drawing"/&gt;, and the 0.70 per-weapon drawing the sea bosses still drop teaches that one weapon too).</summary>
    public List<string> AlsoTaughtBy { get; set; } = [];
    /// <summary>The drawing teaches this recipe (its own or one of &lt;see cref="AlsoTaughtBy"/&gt;).</summary>
    public bool TaughtBy(string drawing) => drawing.Length > 0 && (Drawing == drawing || AlsoTaughtBy.Contains(drawing));
    /// <summary>A learned drawing teaches it (or it needs none).</summary>
    public bool KnownWith(ICollection<string> learned) => Drawing.Length == 0 || learned.Contains(Drawing) || AlsoTaughtBy.Any(learned.Contains);
    /// <summary>Base success chance at the required skill level (0: always succeeds). Each skill level above adds
    /// <see cref="RecipeRules.SuccessPerLevelPercent"/> up to <see cref="RecipeRules.MaxSuccessPercent"/>, unless <see cref="FlatSuccess"/>; a failed attempt uses half of each material.</summary>
    public int SuccessPercent { get; set; }
    /// <summary>The success stays at <see cref="SuccessPercent"/> at every skill level: potions and ship parts since 2026-12-25
    /// (generated, Generator.FlatSuccess070.cs: measured on BBO, owner's decision).</summary>
    public bool FlatSuccess { get; set; }
    public string Source { get; set; } = "";
}

/// <summary>A drawing drop of sea targets (generated recipes.json "DrawingDrops", Generator.DrawingSources070): one drawing of
/// the list at ChancePercent a sinking.</summary>
public sealed class DrawingDrop
{
    /// <summary>"rank:N": pirate ships of rank N of the pirate ladder (not traffic); "ship:&lt;name&gt;": a named boss or flagship.</summary>
    public string Target { get; set; } = "";
    public List<string> Drawings { get; set; } = [];
    public int ChancePercent { get; set; }
    public string Source { get; set; } = "";
}

/// <summary>The crafting success rule (generated recipes.json "Rules"; defaults: +5% a level, up to 100%).</summary>
public sealed class RecipeRules
{
    public int SuccessPerLevelPercent { get; set; } = 5;
    public int MaxSuccessPercent { get; set; } = 100;
    public string Source { get; set; } = "";

    /// <summary>SP one compose costs: smelting "costs 5 SP per smelt" (vc.woniu.com mining guide, igg 2008 Mining [high]); the
    /// other crafts only say "compose consumes SP" (17173 / woniu cjwt [medium]), so they take the same 5 [estimate].</summary>
    public int SpCost { get; set; } = 5;

    /// <summary>Share of each material a failed compose destroys, per craft skill; others use &lt;see cref="FailureLossPercent"/&gt;.
    /// Ship building: "failed ship-building compound: materials are lost" (vc.igg.com Production Skills 2009 [medium-high]).</summary>
    public Dictionary<string, int> FailureLossPercentBySkill { get; set; } = new() { ["SKILL_SHIPBUILDING"] = 100 };

    /// <summary>Share of each material a failed compose destroys when the skill has no entry above (half [estimate]; the 2007
    /// sources only say an item "sometimes does not assemble").</summary>
    public int FailureLossPercent { get; set; } = 50;

    /// <summary>[OpenVCO] The same for clothes and arms made of shop goods alone. A merchant pays little more than their materials
    /// (ShopMadePrices), so with any loss a crafter at the recipe's own level would lose silver by his work.</summary>
    public int ShopMadeFailureLossPercent { get; set; } = 0;

    /// <summary>Passive stunts that raise a craft's success: Optimize refine (US_ALCHEMY2, "+1% alchemy success a level"
    /// [client text]) and Optimized Manufacture (US_SHIPBUILDING2, "increase the success of ship building" [client text, 1 %
    /// a level estimate]).</summary>
    public Dictionary<string, string> SuccessStunts { get; set; } = new() { ["SKILL_ALCHEMY"] = "US_ALCHEMY2", ["SKILL_SHIPBUILDING"] = "US_SHIPBUILDING2" };
    public int SuccessStuntPercentPerLevel { get; set; } = 1;

    /// <summary>Success a learned crafting knowledge stunt (WORK_MAKE_*, ClientSession.KnowledgeStunts) adds to its craft
    /// [server: the tooltip says only "Enables you to produce ..."].</summary>
    public int KnowledgeSuccessPercent { get; set; } = 5;

    /// <summary>Skill levels per product level: a recipe of skill level L makes a level (L - 1) / 10 + 1 article, which the
    /// tool tier must reach (Inferior 1-3, plain 4-7, High-level 8-10: vc.woniu.com tool series 2008 [medium]).</summary>
    public int LevelsPerProductLevel { get; set; } = 10;

    /// <summary>Learned drawings gate the recipes that have one (off: every recipe of a learned skill is known).</summary>
    public bool DrawingsRequired { get; set; } = true;

    /// <summary>DFG the worn craft tool loses per compose [estimate: tools carry durability (Inferior 250, Hammer 350,
    /// High-level 500: wikihouse shop lists [medium]) and wear with use like the gathering tools].</summary>
    public int ToolWearPerCompose { get; set; } = 1;

    /// <summary>Crafts that need their tool worn (an item whose CraftSkill names the skill): Foundry the hammer in the weapon
    /// hand (RU forum 2007-07: "hammer in hands, then press F" [medium]; BBO item records: ArmType 1), Sewing the sewing kit
    /// and Alchemy the vessel in the badge slot (seen live in BBO, reported by the owner 2026-12-24; BBO item records: vessels
    /// ArmType 6). Their earlier place in the weapon hand was our estimate. Ship building takes the same hammers (Almanac 1.09, 2008:
    /// "Foundry or Ship-building"; BBO: the worn hammer loses 1 DFG with a figurehead). Mining (smelting) and timber felling (processing) name no tool.</summary>
    public List<string> ToolSkills { get; set; } = ["SKILL_FOUNDRY", "SKILL_SHIPBUILDING", "SKILL_SEWING", "SKILL_ALCHEMY"];

    /// <summary>
    /// The Compose timer by the worker's level in the craft skill (index 0 = level 1; the last entry holds above): BBO
    /// (BBO live, checkpoint 20261221T1420Z, docs/research/bbo-deep/econ.md) sent MakingItemTimer 10000, 5000 and 3000 ms at
    /// Alchemy 1, 2 and 3, 2000 at 4-5 and 1000 from 6 (Low-level Healing Potion, 46 attempts); Pig Iron and Level 1 Timber
    /// took 2000 at Mining or Timber-felling 4-5 and 1000 from 7 (213 crafts), and the level-11 grade-2 metal and Level 2
    /// Timber 1000 at 11-17 (54 crafts) [bbo-live]. A craft never takes longer than its own recipe time: the early BBO timers are slower than
    /// ours, so only the faster later ones apply.
    /// </summary>
    public List<int> TimerMillisecondsByLevel { get; set; } = [10000, 5000, 3000, 2000, 2000, 1000];

    /// <summary>The crafts BBO showed that timer for; the others (foundry, sewing) keep their recipe time. Ship building since
    /// 2026-12-25: the same table at Ship-building 1 to 16 (20 Fire Swordfish Figureheads, checkpoint 20261225T0655Z) [bbo-live].</summary>
    public List<string> TimerSkills { get; set; } = ["SKILL_MINING", "SKILL_LUMBER", "SKILL_ALCHEMY", "SKILL_SHIPBUILDING"];

    /// <summary>Milliseconds one compose of this recipe takes at this level of its craft skill (see <see cref="TimerMillisecondsByLevel"/>).</summary>
    public int CraftMilliseconds(RecipeDefinition recipe, int skillLevel)
    {
        int own = Math.Max(1, recipe.Seconds) * 1000;
        if (!TimerSkills.Contains(recipe.Category) || TimerMillisecondsByLevel.Count == 0) return own;
        int timer = TimerMillisecondsByLevel[Math.Clamp(skillLevel - 1, 0, TimerMillisecondsByLevel.Count - 1)];
        return Math.Max(1, Math.Min(own, timer));
    }
}

public sealed class RecipeBook
{
    private static readonly object Gate = new();
    private static RecipeBook? _current;

    private RecipeBook(List<RecipeDefinition> recipes, RecipeRules? rules = null)
    {
        Rules = rules ?? new RecipeRules();
        All = recipes;
        ByName = recipes.ToDictionary(recipe => recipe.Name);
    }

    public RecipeRules Rules { get; }

    /// <summary>Material families by level, lowest first (generated recipes.json "Families": metal, timber, cloth, ore, log,
    /// crop...). makingitem.ini names each material "or other X of higher level"; the Compose window's "replace with high level
    /// materials" box (UITEXT2081, cbxRecover: "MakingItem &lt;item&gt; 1" [RE]) lets those stand in.</summary>
    public IReadOnlyDictionary<string, List<string>> Families { get; private set; } = new Dictionary<string, List<string>>();

    private Dictionary<string, List<string>> _higher = new();

    /// <summary>The materials of the same family and a higher level than this one, nearest first.</summary>
    public IReadOnlyList<string> HigherMaterials(string name) => _higher.TryGetValue(name, out List<string>? list) ? list : [];

    /// <summary>The product level of a recipe (1-10) that the craft tool's tier must reach.</summary>
    public int ProductLevel(RecipeDefinition recipe) => Math.Clamp((Math.Max(1, recipe.SkillLevel) - 1) / Math.Max(1, Rules.LevelsPerProductLevel) + 1, 1, 10);

    private void SetFamilies(Dictionary<string, List<string>>? families)
    {
        Families = families ?? new Dictionary<string, List<string>>();
        _higher = new Dictionary<string, List<string>>();
        foreach (List<string> family in Families.Values)
            for (int i = 0; i < family.Count; i++)
                _higher.TryAdd(family[i], family.Skip(i + 1).ToList());
    }

    /// <summary>Success chance in percent at a skill level: 100 for SuccessPercent 0, else SuccessPercent at the required
    /// level plus Rules.SuccessPerLevelPercent a level above it, capped at Rules.MaxSuccessPercent; a FlatSuccess recipe stays at its SuccessPercent.</summary>
    public int Chance(RecipeDefinition recipe, int skillLevel)
    {
        if (recipe.SuccessPercent <= 0) return 100;
        if (recipe.FlatSuccess) return Math.Min(100, recipe.SuccessPercent);
        int above = Math.Max(0, skillLevel - recipe.SkillLevel);
        return Math.Clamp(recipe.SuccessPercent + Rules.SuccessPerLevelPercent * above, 0, Math.Max(recipe.SuccessPercent, Rules.MaxSuccessPercent));
    }

    public IReadOnlyList<RecipeDefinition> All { get; }

    /// <summary>Drawing -> the base article of its family (generated recipes.json "Drawings").</summary>
    public Dictionary<string, string> DrawingBases { get; private set; } = new();

    /// <summary>Drawing -> where it comes from besides the shops: "quest 63304", "sea rank:3", "sea ship:Barbarossa II"
    /// (generated recipes.json "DrawingSources", data/game/research-070/items/drawing_sources_070.csv).</summary>
    public Dictionary<string, List<string>> DrawingSources { get; private set; } = new();

    /// <summary>Sea drawing drops (generated recipes.json "DrawingDrops").</summary>
    public List<DrawingDrop> DrawingDrops { get; private set; } = [];

    /// <summary>
    /// The drawing a sunk ship yields, if any: each drop of its name ("ship:") or, for a pirate of the ladder that is no traffic,
    /// of its rank ("rank:") rolls its chance once and gives one drawing of its list (a drawing still gating recipes). Woniu
    /// captain pages (c)2008 and the 52pk 2007 boss table name the drawings; the rates are estimates on the slow side.
    /// A drawing of a named ship's list that an open task still asks for comes at <paramref name="wantedPercent"/> instead of its
    /// share of the list (owner 2026-12-29).
    /// </summary>
    public string? RollSeaDrawing(string shipName, int rank, bool traffic, Random random, Func<string, bool>? wanted = null, int wantedPercent = 0)
    {
        string? asked = wanted == null || wantedPercent <= 0 ? null : DrawingDrops.Where(d => d.Target == "ship:" + shipName).SelectMany(d => d.Drawings).FirstOrDefault(d => IsDrawing(d) && wanted(d));
        if (asked != null && random.Next(100) < wantedPercent) return asked;
        foreach (DrawingDrop drop in DrawingDrops)
        {
            bool mine = drop.Target == "ship:" + shipName || !traffic && rank > 0 && drop.Target == "rank:" + rank;
            if (!mine || random.Next(100) >= Math.Clamp(drop.ChancePercent, 0, 100)) continue;
            List<string> live = drop.Drawings.Where(d => d != asked && IsDrawing(d)).ToList();
            if (live.Count > 0) return live[random.Next(live.Count)];
        }
        return null;
    }

    /// <summary>Recipe success with the craft's success stunt (RecipeRules.SuccessStunts) at &lt;paramref name="stuntLevel"/&gt;.</summary>
    public int Chance(RecipeDefinition recipe, int skillLevel, int stuntLevel)
    {
        int chance = Chance(recipe, skillLevel);
        return chance >= 100 ? chance : Math.Clamp(chance + Rules.SuccessStuntPercentPerLevel * Math.Max(0, stuntLevel), 0, 100);
    }

    /// <summary>Share of each material a failed compose of this recipe destroys.</summary>
    public int FailureLossPercent(RecipeDefinition recipe) => MadeOfShopGoods.Contains(recipe.Name) ? Rules.ShopMadeFailureLossPercent : Rules.FailureLossPercentBySkill.GetValueOrDefault(recipe.Category, Rules.FailureLossPercent);

    /// <summary>[OpenVCO] Clothes and arms whose materials all stand on merchants' shelves (ShopMadePrices.Of fills it at the load).</summary>
    public IReadOnlySet<string> MadeOfShopGoods { get; internal set; } = new HashSet<string>();

    /// <summary>True when the recipe's craft needs its tool worn (RecipeRules.ToolSkills).</summary>
    /// Processing materials (cloth from fibre, metal from metal) needs none [estimate: the tool texts say "for composition / for
    /// sewing", and the 2007 guides hold the hammer to make weapons].
    public bool NeedsTool(RecipeDefinition recipe) => Rules.ToolSkills.Contains(recipe.Category) && ItemCatalog.Text(recipe.Name, "GoodsType") != "Material";

    /// <summary>True when this article is a tool of the craft: CraftSkill names one or more skills, comma-separated (hammers serve two).</summary>
    public static bool Serves(string tool, string skill) => ItemCatalog.Text(tool, "CraftSkill").Split(',').Contains(skill) && skill.Length > 0;

    /// <summary>Skill level a tool asks for, of its one skill or of any of its skills (0: none).</summary>
    public static int ToolSkillLevel(string tool) => Math.Max(ItemCatalog.Number(tool, "NeedSkillLevel"), ItemCatalog.Number(tool, "NeedAnySkillLevel"));

    /// <summary>True when this craft tool serves the recipe: its CraftSkill is the recipe's and its tier reaches the product.</summary>
    public bool ToolFits(string tool, RecipeDefinition recipe)
        => Serves(tool, recipe.Category) && ItemCatalog.Number(tool, "CraftLevelMax") is var cap && (cap == 0 || cap >= ProductLevel(recipe));

    /// <summary>The craft tools of a skill (item properties CraftSkill), cheapest tier first.</summary>
    public static IEnumerable<string> ToolsOf(string skill)
        => ItemCatalog.Names.Where(name => Serves(name, skill)).OrderBy(name => ItemCatalog.Number(name, "CraftLevelMax") is 0 ? int.MaxValue : ItemCatalog.Number(name, "CraftLevelMax"));

    /// <summary>True for a drawing (or recipe book) some recipe needs.</summary>
    public bool IsDrawing(string item) => item.Length > 0 && DrawingBases.ContainsKey(item);

    /// <summary>The recipes a drawing teaches.</summary>
    public IEnumerable<RecipeDefinition> TaughtBy(string drawing) => All.Where(recipe => recipe.TaughtBy(drawing));

    private bool _drawingsPlaced;

    /// <summary>
    /// Drawings go on sale beside their family: every shop that sells the base article (or one of the products) gets the
    /// drawing too, on that page unless the shop's own list already has it on another one (wikihouse: the Athens Blacksmith
    /// sells "Cutlass / Infantry Falchion / Sax / Short Gun Drawing" beside those weapons [medium]). A drawing no shop carries keeps gating its recipes when it can be had elsewhere (<paramref
    /// name="elsewhere"/>: a quest reward, a monster or sea loot table, a pirate drop: "high drawings come from quests and
    /// pirates", vc.woniu.com cjwt [medium]); one that can be had nowhere gates nothing: its recipes are known with the skill
    /// [server], so nothing becomes uncraftable. Returns (drawings on sale, drawings dropped).
    /// </summary>
    public (int Sold, int Dropped) PlaceDrawings(IEnumerable<NpcDefinition> npcs, ISet<string>? elsewhere = null)
    {
        lock (Gate)
        {
            // Every load fills its own shop lists (a test host loads the data more than once); the drop decision is taken once.
            bool first = !_drawingsPlaced;
            _drawingsPlaced = true;
            if (DrawingBases.Count == 0) return (0, 0);
            var shops = npcs.Where(npc => npc.Shop != null).Select(npc => npc.Shop!.OrderBy(page => page.Key).Select(page => page.Value).ToList()).ToList();
            int sold = 0, dropped = 0;
            foreach ((string drawing, string baseItem) in DrawingBases.ToList())
            {
                var family = TaughtBy(drawing).Select(recipe => recipe.Name).Append(baseItem).ToHashSet();
                bool any = false;
                foreach (List<List<string>> shop in shops)
                {
                    // a drawing on a shelf of its own can be had, whether or not a shop sells what it teaches
                    any |= shop.Any(page => page.Contains(drawing));
                    if (shop.FirstOrDefault(page => page.Any(family.Contains)) is not { } beside) continue;
                    if (!shop.Any(page => page.Contains(drawing))) beside.Add(drawing);
                    any = true;
                }
                if (any) { sold++; continue; }
                if (!first || elsewhere?.Contains(drawing) == true || _fromTheRoad.Contains(drawing) || DrawingSources.ContainsKey(drawing)) continue;
                dropped++;
                DrawingBases.Remove(drawing);
                foreach (RecipeDefinition recipe in TaughtBy(drawing).ToList())
                    if (recipe.Drawing == drawing) recipe.Drawing = "";
                    else recipe.AlsoTaughtBy.Remove(drawing);
            }
            return (sold, dropped);
        }
    }

    /// <summary>Articles a player can get without a shop: quest rewards, monster loot tables, the sea's named loot tables, the finds of
    /// the open overland expeditions and the trade captains' command-weapon drawings (SeaWorld.CaptainDrawing: IDName_XDJ001009-1048).</summary>
    public static HashSet<string> ObtainableElsewhere(EmulatorSettings settings)
    {
        var set = new HashSet<string>(StringComparer.Ordinal);
        foreach (QuestDefinition quest in QuestBook.For(settings).Quests)
            foreach (QuestItem item in quest.RewardItems) set.Add(item.Name);
        foreach (List<LootDrop> table in GameplayData.For(settings).LootTables.Values)
            foreach (LootDrop drop in table) set.Add(drop.Item);
        foreach (List<SeaLootDrop> table in SeaContent.Load(settings).Loot.Values)
            foreach (SeaLootDrop drop in table) set.Add(drop.Item);
        foreach (OverlandTrip trip in OverlandBook.For(settings).Trips.Where(t => t.Open)) set.UnionWith(trip.Finds());
        for (int n = 1009; n <= 1048; n++) set.Add($"IDName_XDJ00{n}");
        return set;
    }

    public IReadOnlyDictionary<string, RecipeDefinition> ByName { get; }

    public static RecipeBook For(EmulatorSettings settings)
    {
        lock (Gate)
        {
            if (_current != null) return _current;
            _current = Read(settings.Resolve("data\\game\\recipes.json"), Path.Combine(GeneratedContent.Folder(settings), "recipes.json"));
            _current = _current.With(ReadHand(settings.Resolve("data\\game\\overland-recipes.json")).All);
            // each city of the expeditions brings its own file
            string cities = settings.Resolve(Path.Combine("data", "game", "overland", "recipes"));
            if (Directory.Exists(cities))
                foreach (string file in Directory.GetFiles(cities, "*.json").Order(StringComparer.Ordinal)) _current = _current.With(ReadHand(file).All);
            Dictionary<string, int> decided = GeneratedContent.DecidedPictures(settings);
            foreach (var recipe in _current.All)
                if (decided.TryGetValue(recipe.Name, out int photo)) recipe.Photo = photo;
            return _current;
        }
    }

    private sealed class GeneratedFile
    {
        public RecipeRules? Rules { get; set; }
        public List<RecipeDefinition> Recipes { get; set; } = [];
        public Dictionary<string, List<string>>? Families { get; set; }
        public Dictionary<string, string>? Drawings { get; set; }
        public Dictionary<string, List<string>>? DrawingSources { get; set; }
        public List<DrawingDrop>? DrawingDrops { get; set; }
    }

    private static RecipeBook Read(string path, string generated)
    {
        RecipeBook hand = ReadHand(path);
        if (!File.Exists(generated)) return hand;
        try
        {
            var recipes = hand.All.ToList();
            var names = recipes.Select(recipe => recipe.Name).ToHashSet();
            int before = recipes.Count;
            GeneratedFile? file = JsonSerializer.Deserialize<GeneratedFile>(File.ReadAllText(generated), EmulatorSettings.Json);
            foreach (RecipeDefinition recipe in file?.Recipes ?? [])
            {
                if (recipe.Name.Length == 0) continue;
                if (names.Add(recipe.Name)) { recipes.Add(recipe); continue; }
                // The hand-made list predates the generator: its few placeholders (beta potions as materials, the sewing kit as
                // a sail's material) give way to the client's own makingitem.ini recipe of the same article.
                if (recipe.Source.StartsWith("makingitem.ini", StringComparison.Ordinal))
                    recipes[recipes.FindIndex(r => r.Name == recipe.Name)] = recipe;
            }
            Log.Info("Recipes", $"{recipes.Count - before} generated recipe(s) merged");
            var book = new RecipeBook(recipes, file?.Rules);
            book.SetFamilies(file?.Families);
            book.DrawingBases = file?.Drawings ?? new Dictionary<string, string>();
            book.DrawingSources = file?.DrawingSources ?? new Dictionary<string, List<string>>();
            book.DrawingDrops = file?.DrawingDrops ?? [];
            return book;
        }
        catch (Exception exception) when (exception is JsonException or IOException or NotSupportedException)
        {
            Log.Error("Recipes", $"Could not read {generated}: {exception.Message}");
            return hand;
        }
    }

    /// <summary>The recipes the overland expeditions bring home (data/game/overland-recipes.json), laid over the others. Their
    /// drawings are found on the road only: no shop, no quest and no chance find of the population has them.</summary>
    private RecipeBook With(IReadOnlyList<RecipeDefinition> road)
    {
        var added = road.Where(recipe => !ByName.ContainsKey(recipe.Name)).ToList();
        if (added.Count == 0) return this;
        var book = new RecipeBook([.. All, .. added], Rules) { DrawingBases = DrawingBases, DrawingSources = DrawingSources, DrawingDrops = DrawingDrops };
        book.SetFamilies(Families.ToDictionary(family => family.Key, family => family.Value));
        foreach (RecipeDefinition recipe in added.Where(recipe => recipe.Drawing.Length > 0))
        {
            book.DrawingBases[recipe.Drawing] = recipe.Name;
            book._fromTheRoad.Add(recipe.Drawing);
        }
        return book;
    }

    private readonly HashSet<string> _fromTheRoad = new(StringComparer.Ordinal);

    private static RecipeBook ReadHand(string path)
    {
        if (!File.Exists(path))
        {
            Log.Warn("Recipes", $"game data file is missing: {path}");
            return new RecipeBook([]);
        }
        try
        {
            List<RecipeDefinition> recipes = JsonSerializer.Deserialize<List<RecipeDefinition>>(File.ReadAllText(path), EmulatorSettings.Json) ?? [];
            recipes = recipes.Where(recipe => recipe.Name.Length > 0).DistinctBy(recipe => recipe.Name).ToList();
            Log.Info("Recipes", $"{recipes.Count} recipe(s) loaded");
            return new RecipeBook(recipes);
        }
        catch (Exception exception) when (exception is JsonException or IOException)
        {
            Log.Error("Recipes", $"Could not read {path}: {exception.Message}");
            return new RecipeBook([]);
        }
    }
}
