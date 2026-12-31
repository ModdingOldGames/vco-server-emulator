using System.Text.Json;
using System.Text.Json.Serialization;

namespace OpenVCO.ContentGen;

public sealed class PortOut
{
    public string Place { get; set; } = "";
    public List<int> Groups { get; set; } = new();
    /// <summary>Its own scenes, for a port whose scene group holds other ports too (New World).</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public List<int>? Scenes { get; set; }
    public int Map { get; set; }
    public float X { get; set; }
    public float Z { get; set; }
    public int Tier { get; set; }
    public SortedDictionary<string, int> Produces { get; set; } = new(StringComparer.Ordinal);
    public string Source { get; set; } = "";
}

public sealed class YardOut
{
    public string Place { get; set; } = "";
    public List<int> Groups { get; set; } = new();
    /// <summary>As PortOut.Scenes.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public List<int>? Scenes { get; set; }
    public int MaxTier { get; set; }
    /// <summary>Hull models this shipyard sells (Generator.Ships.cs).</summary>
    public List<int> Ships { get; set; } = new();
    public string Source { get; set; } = "";
}

public sealed partial class Generator
{
    private const int TradeGoodsView = 21;
    private readonly List<PortOut> _ports = new();
    private readonly List<YardOut> _yards = new();

    /// <summary>Every NPC the server will have (hand-made first): id, scene, name, position, trade goods.</summary>
    private List<(int Id, int Scene, string Name, float X, float Y, float Z, List<string>? Goods, int Model)> AllNpcs()
    {
        var list = new List<(int, int, string, float, float, float, List<string>?, int)>();
        foreach (JsonElement npc in _handNpcs.EnumerateArray())
        {
            List<string>? goods = null;
            if (npc.TryGetProperty("Shop", out JsonElement shop) && shop.ValueKind == JsonValueKind.Object && shop.TryGetProperty(TradeGoodsView.ToString(), out JsonElement stock))
                goods = stock.EnumerateArray().Select(e => e.GetString() ?? "").ToList();
            list.Add((npc.GetProperty("Id").GetInt32(), npc.GetProperty("Scene").GetInt32(), npc.GetProperty("Name").GetString() ?? "",
                npc.GetProperty("X").GetSingle(), npc.TryGetProperty("Y", out JsonElement y) ? y.GetSingle() : 0f, npc.GetProperty("Z").GetSingle(), goods,
                npc.TryGetProperty("Model", out JsonElement model) ? model.GetInt32() : 0));
        }
        foreach (NpcOut npc in _npcs)
            list.Add((npc.Id, npc.Scene, npc.Name, npc.X, npc.Y, npc.Z, npc.Shop != null && npc.Shop.TryGetValue(TradeGoodsView, out List<string>? g) ? g : null, npc.Model));
        return list;
    }

    private string PlaceOfScene(int scene) => _scenes.TryGetValue(scene, out SceneInfo? info) ? info.Place : "";

    private void BuildEconomy()
    {
        var npcs = AllNpcs();
        // FAQ observed buy prices per (place, good).
        var observed = new Dictionary<(string, string), int>();
        foreach (FanPort port in _faq?.Ports ?? new List<FanPort>())
        {
            string? place = FindPlace(port.Name) ?? FindPlace(Curated.PlaceAliases.GetValueOrDefault(Norm(port.Name), port.Name));
            if (place == null) continue;
            foreach (FanEntry good in port.Goods)
                if (good.Price is int price && FindBale(good.Name) is { } bale) observed.TryAdd((place, bale.Key), price);
        }
        var positions = new Dictionary<string, (int Map, float X, float Z)>();
        foreach (int map in new[] { 1000001, 1000003 })
            if (_scenes.TryGetValue(map, out SceneInfo? ocean))
                foreach (Mark mark in ocean.Marks.Where(m => m.Target is int))
                {
                    string place = PlaceOfScene(mark.Target!.Value);
                    if (place.Length > 0) positions.TryAdd(place, (map, mark.X, mark.Z));
                }

        foreach (var traders in npcs.Where(n => n.Goods is { Count: > 0 }).GroupBy(n => PlaceOfScene(n.Scene)))
        {
            string place = traders.Key;
            if (place.Length == 0 || _ports.Any(p => p.Place == place)) continue;
            var port = new PortOut
            {
                Place = place,
                Groups = _scenes.Values.Where(s => s.Place == place && s.Group != 1000).Select(s => s.Group).Distinct().OrderBy(g => g).ToList(),
                Scenes = OwnScenes(place),
                Tier = Curated.Tier(place),
            };
            if (positions.TryGetValue(place, out var at)) (port.Map, port.X, port.Z) = at;
            int seen = 0;
            foreach (string good in traders.First().Goods!)
            {
                int price = observed.TryGetValue((place, good), out int p) ? p : PriceOfItem(good);
                if (observed.ContainsKey((place, good))) seen++;
                if (price > 0) port.Produces[good] = price;
            }
            port.Source = $"trader stock of NPC {traders.First().Id} [as npcs]; local prices: {seen} FAQ observation(s) [gamefaqs-vken85, medium], others the good's base price; "
                + (positions.ContainsKey(place) ? $"world map {port.Map} mark [high]" : "no world map mark: distance premium uses the base premium only");
            _ports.Add(port);
        }
        _ports.Sort((a, b) => string.CompareOrdinal(a.Place, b.Place));
    }

    /// <summary>The six New World ports are scenes of one group (1603), so their group does not tell them apart: without this the
    /// server took all of them for Cruz, with its prices, its dock and its shipyard, and no port rebuilt to level 11 or 12.</summary>
    private List<int>? OwnScenes(string place)
        => NewWorldPlaces.Contains(place) ? _scenes.Values.Where(s => s.Place == place && s.Group == 1603).Select(s => s.Id).OrderBy(id => id).ToList() : null;

    private void BuildShipyards()
    {
        BuildShipCatalogue();
        if (Is070) ApplyWorld070Ships();
        foreach (var yard in AllNpcs().Where(n => n.Name == "Shipyard Boss").GroupBy(n => PlaceOfScene(n.Scene)))
        {
            string place = yard.Key;
            if (place.Length == 0 || place == "Prologue") continue;
            int tier = Curated.Tier(place);
            _yards.Add(new YardOut
            {
                Place = place,
                Groups = _scenes.Values.Where(s => s.Place == place && s.Group != 1000).Select(s => s.Group).Distinct().OrderBy(g => g).ToList(),
                Scenes = OwnScenes(place),
                MaxTier = Math.Clamp(2 + tier, 2, 8),
                Ships = ShipsSoldAt(place),
                Source = $"shipyard boss NPC {yard.First().Id}; max ship tier 2 + region band {tier} [low: no 2007 source lists ships per port]; "
                    + "ships: starter + fandom rebuild ports (see Ships[].Source) [low-medium, server choice: the 2007 FAQ saw only the starter for sale]",
            });
        }
        _yards.Sort((a, b) => string.CompareOrdinal(a.Place, b.Place));
    }

    private static readonly (string Key, string Category)[] SkillCategories =
    {
        ("SKILL_NAVIGATE", "basic"), ("SKILL_SEABATTLE", "basic"), ("SKILL_SPEECHCRAFT", "basic"), ("SKILL_HAND", "basic"),
        ("SKILL_SWORD", "fighting"), ("SKILL_FALCHION", "fighting"), ("SKILL_AXE", "fighting"), ("SKILL_SHOT", "fighting"),
        ("SKILL_LUMBER", "collection"), ("SKILL_MINING", "collection"), ("SKILL_PLANTING", "collection"), ("SKILL_HALIEUTICS", "collection"),
        ("SKILL_SHIPBUILDING", "production"), ("SKILL_FOUNDRY", "production"), ("SKILL_SEWING", "production"), ("SKILL_ALCHEMY", "production"),
        ("SKILL_LEECHCRAFT", "healing"),
    };

    private void WriteGameplay(Func<string, string> Out)
    {
        // A recipe shows and makes its product with the product's final picture. The recipe was built before the item research
        // gave rams their 1302xx icons and cloth its own pictures, so 75 recipes kept a stale one (SHIP-13, Cod 2026-12-24: a
        // crafted ram showed the cannon picture 160101 in the bag until it was fitted).
        foreach (RecipeOut recipe in _recipes)
            if (PhotoOfItem(recipe.Name) is > 0 and int photo) recipe.Photo = photo;
        ApplyFlatSuccess();
        Json.Write(Out("recipes.json"), new
        {
            Header = Header("resource/ini/window/makingitem.ini (skill, level, materials)", "resource/ini/window/stuff.ini, stuffmap.ini (materials, photos)", "Generator.Gameplay.cs (success rule)"),
            Rules = _recipeRules,
            Families = _recipeFamilies,
            Drawings = _drawingBases,
            DrawingSources = _drawingSources,
            DrawingDrops = _drawingDrops,
            Recipes = _recipes.OrderBy(r => r.Category, StringComparer.Ordinal).ThenBy(r => r.SkillLevel).ThenBy(r => r.Name, StringComparer.Ordinal),
        });
        Json.Write(Out("resources.json"), new
        {
            Header = Header("map marks (mining / timber felling / agricultural districts)", "offshore scenes (fishing grounds)", "namelist.idres (materials, drops)",
                "finding_plant.ini (crop grades)", "Generator.Gameplay.cs LootByKeyword (curated drops)"),
            Rules = new { LevelsPerMaterialLevel = 10, BaseChancePercent = 60, ChancePerLevelPercent = 4, MaxChancePercent = 97, CooldownMilliseconds = 12000, SpCost = 4 },
            LootTables = _lootTables,
            LootByModel = _lootByModel,
            Nodes = _nodes,
            WildPlants = _bboWildPlants,
        });
        Json.Write(Out("economy.json"), new
        {
            Header = Header("trader stock (npcs.json)", "data/game/fan/gamefaqs-vken85.json (observed buy prices)", "world map marks of 1000001/1000003 (port positions)"),
            Rules = new
            {
                SellBackPercent = 50, PremiumBasePercent = 10, PremiumPer1000Percent = 700, PremiumMaxPercent = 330, CrossMapDistance = 1500f,
                SaturationPermillePerUnit = 2, SaturationMaxPercent = 40, RecoveryUnitsPerMinute = 20, AmityPercentPer10 = 1, AmityMaxPercent = 10,
            },
            Ports = _ports,
        });
        Json.Write(Out("shipyards.json"), new
        {
            Header = Header("shipyard boss NPCs", "region bands (Curated.Tier)", "resource/ini/shipinfo.ini (hull models)", "namelist.idres (ship names)",
                "data/game/fan/fandom-ships.json (class, level, rebuild ports)"),
            Ports = _yards,
            Ships = _shipTypes,
            Rebuilds = _rebuilds.Count > 0 ? _rebuilds : null,
        });
        var npcs = AllNpcs();
        Json.Write(Out("skills.json"), new
        {
            Header = Header("resource/ini/window/skill.ini, skill_info.ini (keys, names)", "fandom Character skill (categories)", "GameFAQs VKen85 (caps, newbie tutors)"),
            Skills = SkillCategories.Select(s => new
            {
                s.Key,
                Name = _client.Name(s.Key) ?? s.Key,
                s.Category,
                Recipes = _recipes.Count(r => r.Category == s.Key),
                GatheringNodes = _nodes.Count(n => n.Skill == s.Key),
            }),
            Caps = new { PhaseOne = 31, PhaseTwo = 100, PromotedSkills = 7, Source = "GameFAQs VKen85: 'All skills are capped at level 31 unless you upgrade it ... Only 7 skills can be upgraded above level 31' [medium]" },
            Tutors = npcs.Where(n => n.Name == "Skill Tutor").Select(n => new
            {
                Npc = n.Id,
                n.Scene,
                Place = PlaceOfScene(n.Scene),
                StuntCap = _npcs.FirstOrDefault(g => g.Id == n.Id)?.StuntCap ?? (n.Scene / 1000 == 1024 ? 3 : 10),
            }),
        });
        WriteQuests(Out);
    }
}
