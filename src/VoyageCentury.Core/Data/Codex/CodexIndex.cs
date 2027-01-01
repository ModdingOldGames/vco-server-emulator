using System.Globalization;
using System.Text.Json;
using VoyageCentury.Core.Logging;

namespace VoyageCentury.Core.Data.Codex;

public sealed partial class CodexBook
{
    private readonly QuestBook _quests;
    private readonly RecipeBook _recipes;
    private readonly GameplayData _gameplay;
    private readonly ShipCatalogData _ships;
    private readonly PetCatalog _pets;
    private readonly ClientText _clientText;
    private readonly IReadOnlyList<SeaBattlefield> _battlefields;
    private readonly InstanceData? _instances;

    private sealed record SceneInfo(int Id, string Name, string Kind, string Place, float SpawnX, float SpawnZ);
    private readonly Dictionary<int, SceneInfo> _scenes = [];

    private sealed record SkillInfo(string Key, string Name, string Category, string[] Lines);
    private readonly Dictionary<string, SkillInfo> _skills = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>Creature groups (one per name, level and model) by group id (the lowest spawn id), and every spawn's group.</summary>
    private readonly Dictionary<string, List<MonsterDefinition>> _monsterGroups = new(StringComparer.Ordinal);
    private readonly Dictionary<int, string> _monsterGroupOf = [];

    // reverse indexes for the item pages
    private readonly Dictionary<string, List<(int Npc, int Price)>> _soldBy = new(StringComparer.Ordinal);
    private readonly Dictionary<string, List<(string Group, int Chance, int Amount, int AmountMax)>> _droppedBy = new(StringComparer.Ordinal);
    /// <summary>Outfit piece -> the bosses that drop it, with its own share of their one roll for a finder of its sex.</summary>
    private readonly Dictionary<string, List<(string Group, double Chance)>> _outfitDrops = new(StringComparer.Ordinal);
    private readonly Dictionary<string, List<(string Group, int Chance)>> _drawingDrops = new(StringComparer.Ordinal);
    private readonly Dictionary<string, List<int>> _rewardOf = new(StringComparer.Ordinal);
    private readonly Dictionary<string, List<(int Quest, QuestDrop Drop)>> _questDrops = new(StringComparer.Ordinal);
    private readonly Dictionary<string, List<RecipeDefinition>> _madeBy = new(StringComparer.Ordinal);
    private readonly Dictionary<string, List<RecipeDefinition>> _usedIn = new(StringComparer.Ordinal);
    private readonly Dictionary<string, List<ResourceNode>> _gatheredAt = new(StringComparer.Ordinal);

    private static readonly Dictionary<string, (string Group, int Order)> ItemGroups = new()
    {
        ["Sword"] = ("Weapons: swords", 10), ["Falchion"] = ("Weapons: falchions", 11), ["Axe"] = ("Weapons: axes", 12), ["Gun"] = ("Weapons: guns", 13),
        ["Clothes"] = ("Clothes", 20), ["Hat"] = ("Hats", 21),
        ["Badge"] = ("Amulets", 30), ["Necklace"] = ("Necklaces", 31), ["Ring"] = ("Rings", 32), ["Telescope"] = ("Telescopes", 33),
        ["Tool"] = ("Tools", 40),
        ["Cannon"] = ("Ship: cannons", 50), ["Ammunition"] = ("Ship: ammunition", 51), ["Hook"] = ("Ship: grappling hooks", 52), ["Ram"] = ("Ship: rams", 53),
        ["Mine"] = ("Ship: mines", 54), ["Figurehead"] = ("Ship: figureheads", 55), ["Ship Armor"] = ("Ship: armour", 56), ["Ship Part"] = ("Ship: parts", 57),
        ["Medicine"] = ("Medicine", 60), ["Provision"] = ("Provisions", 61), ["Pet"] = ("Pet food and items", 62), ["Pet Equipment"] = ("Pet food and items", 62),
        ["Material"] = ("Materials", 70), ["Trade Goods"] = ("Trade goods", 80), ["Drawing"] = ("Recipes", 90), ["Chart"] = ("Sea charts", 91),
        ["Bag"] = ("Bags and ship chests", 63), ["Ship Chest"] = ("Bags and ship chests", 63),
        ["Task"] = ("Quest items", 95),
    };

    private static readonly Dictionary<string, string> SceneKindNames = new()
    {
        ["city"] = "City", ["dock"] = "Port", ["suburb"] = "Suburb", ["island"] = "Island", ["instance"] = "Instance",
        ["battlefield"] = "Sea battlefield", ["interior"] = "Interior", ["offshore"] = "Coastal waters", ["ocean"] = "Open sea",
    };

    private static readonly Dictionary<string, (string Label, int Order)> SceneKinds = new()
    {
        ["city"] = ("Cities", 0), ["dock"] = ("Ports", 1), ["suburb"] = ("Suburbs", 2), ["island"] = ("Islands", 3),
        ["instance"] = ("Dungeons and instances", 4), ["battlefield"] = ("Sea battlefields", 5), ["interior"] = ("Interiors", 6),
        ["offshore"] = ("Coastal waters", 7), ["ocean"] = ("Open sea", 8),
    };

    private const string Placeholder = "$" + "{";

    // ---- source files the runtime model does not keep ----------------------------------------------------------------

    private void ReadScenes()
    {
        string path = Path.Combine(GeneratedContent.Folder(_settings), "scenes.json");
        if (!File.Exists(path)) return;
        using JsonDocument doc = JsonDocument.Parse(File.ReadAllText(path));
        if (!doc.RootElement.TryGetProperty("Scenes", out JsonElement list)) return;
        foreach (JsonElement s in list.EnumerateArray())
        {
            int id = s.GetProperty("Id").GetInt32();
            string Str(string p) => s.TryGetProperty(p, out JsonElement v) && v.ValueKind == JsonValueKind.String ? v.GetString() ?? "" : "";
            float Num(string p) => s.TryGetProperty(p, out JsonElement v) && v.ValueKind == JsonValueKind.Number ? v.GetSingle() : 0f;
            string name = Str("Name");
            if (name.Length == 0) name = Name(_data.SceneNameKeyOf(id));
            _scenes[id] = new SceneInfo(id, name.Length > 0 ? name : "Scene " + id, Str("Kind"), Str("Place"), Num("SpawnX"), Num("SpawnZ"));
        }
    }

    public string SceneName(int id)
    {
        if (_scenes.TryGetValue(id, out SceneInfo? s)) return s.Name;
        string name = Name(_data.SceneNameKeyOf(id));
        return name.Length > 0 ? name : "Scene " + id;
    }

    private void ReadSkills()
    {
        string folder = GeneratedContent.Folder(_settings);
        string skills = Path.Combine(folder, "skills.json");
        if (File.Exists(skills))
        {
            using JsonDocument doc = JsonDocument.Parse(File.ReadAllText(skills));
            if (doc.RootElement.TryGetProperty("Skills", out JsonElement list))
                foreach (JsonElement s in list.EnumerateArray())
                {
                    string key = s.TryGetProperty("Key", out JsonElement k) ? k.GetString() ?? "" : "";
                    string name = s.TryGetProperty("Name", out JsonElement n) ? n.GetString() ?? "" : "";
                    string category = s.TryGetProperty("Category", out JsonElement c) ? c.GetString() ?? "" : "";
                    if (key.Length > 0 && name.Length > 0) _skills[key] = new SkillInfo(key, name, category, []);
                }
        }
        string tips = Path.Combine(folder, "catalog-tooltips.json");
        if (File.Exists(tips))
        {
            using JsonDocument doc = JsonDocument.Parse(File.ReadAllText(tips));
            if (doc.RootElement.TryGetProperty("Stunts", out JsonElement list))
                foreach (JsonElement s in list.EnumerateArray())
                {
                    string key = s.TryGetProperty("Key", out JsonElement k) ? k.GetString() ?? "" : "";
                    string title = s.TryGetProperty("Title", out JsonElement t) ? t.GetString() ?? "" : "";
                    if (key.Length == 0 || title.Length == 0 || _skills.ContainsKey(key)) continue;
                    string[] lines = s.TryGetProperty("Lines", out JsonElement l) && l.ValueKind == JsonValueKind.Array
                        ? l.EnumerateArray().Select(x => x.GetString() ?? "").Where(x => x.Length > 0 && !x.Contains(Placeholder, StringComparison.Ordinal)).ToArray()
                        : [];
                    _skills[key] = new SkillInfo(key, title, "special", lines);
                }
        }
    }

    // ---- indexes -------------------------------------------------------------------------------------------------

    private bool Shown(string item) => !_data.CashShop.IsBlocked(item);

    private bool ItemShown(string key)
    {
        if (!Shown(key) || _data.OffTheShelves.Contains(key)) return false;
        string goods = ItemCatalog.Text(key, "GoodsType");
        if (goods == "Logbook") return false;
        string name = Name(key);
        return name.Length > 0 && name != key;
    }

    private void IndexItems()
    {
        foreach (string key in ItemCatalog.Names) IndexItem(key);
    }

    /// <summary>Articles the server hands out although the client's item table does not know them (the festivals' foods and
    /// clothes, the sea bosses' cannons): they have a name, so they get a page like any other.</summary>
    private void IndexUncataloguedItems()
    {
        foreach (string key in _soldBy.Keys.Concat(_droppedBy.Keys).Concat(_rewardOf.Keys).Concat(_shipLoot.Keys).Concat(_otherSources.Keys).Distinct().ToList())
            if (ItemCatalog.Find(key) == null) IndexItem(key);
    }

    private void IndexItem(string key)
    {
        if (!ItemShown(key)) return;
        string goods = GoodsTypeOf(key);
        (string group, int order) = ItemGroups.TryGetValue(goods, out var g) ? g : (goods.Length > 0 ? goods : "Other", 99);
        int level = LevelOf(key);
        string need = ItemCatalog.Text(key, "NeedSkill");
        string sub = group + (level > 0 ? " · Lv " + level : "") + (need.Length > 0 && _skills.TryGetValue(need, out var s) ? " · " + s.Name : "");
        Add("item", key, Name(key), sub, group, order * 1000 + level, Photo(key), goods);
    }

    /// <summary>An article's kind; the bosses' cannons, unknown to the client's item table, are cannons like the shipyards'.</summary>
    private string GoodsTypeOf(string item) => ItemCatalog.Text(item, "GoodsType") is { Length: > 0 } type ? type : BossCannon(item) != null ? "Cannon" : "";

    private int LevelOf(string item) => BossCannon(item)?.Grade ?? ItemCatalog.Number(item, "Level");

    private CannonDefinition? BossCannon(string item) => _sea.Cannons.FirstOrDefault(c => c.Name == item);

    private int Photo(string item)
    {
        int photo = _data.PhotoOf(item);
        return photo != 0 ? photo : ItemCatalog.Number(item, "Photo");
    }

    private static string LevelBand(int level) => level <= 0 ? "Level ?" : level <= 10 ? "Level 1-10" : level <= 20 ? "Level 11-20"
        : level <= 30 ? "Level 21-30" : level <= 40 ? "Level 31-40" : level <= 50 ? "Level 41-50" : level <= 70 ? "Level 51-70" : level <= 90 ? "Level 71-90" : level <= 110 ? "Level 91-110" : "Level 111+";

    private void IndexMonsters()
    {
        foreach (var group in _data.Monsters.Values.Where(m => m.Scene > 0 && Name(m.Name).Length > 0)
                     .GroupBy(m => (Name: Name(m.Name), m.Level, m.Model)))
        {
            List<MonsterDefinition> spawns = group.OrderBy(m => m.Id).ToList();
            string id = spawns[0].Id.ToString(CultureInfo.InvariantCulture);
            _monsterGroups[id] = spawns;
            foreach (MonsterDefinition m in spawns) _monsterGroupOf[m.Id] = id;
            MonsterDefinition first = spawns[0];
            var places = spawns.Select(m => m.Scene).Distinct().Select(SceneName).Distinct().ToList();
            string where = string.Join(", ", places.Take(2)) + (places.Count > 2 ? " ..." : "");
            string band = first.Guard ? "City guards" : first.Boss.Length > 0 && first.SummonedBy.Length == 0 ? "Bosses" : LevelBand(first.Level);
            int order = first.Guard ? 900 : band == "Bosses" ? 800 : first.Level;
            Add("monster", id, group.Key.Name, $"Lv {first.Level} · {where}", band, order, MonsterPortraits.Of(first.Model), string.Join(" ", places));
        }
    }

    /// <summary>An NPC the world shows: not hidden (npc-hidden.csv, NpcPresence).</summary>
    public bool NpcShown(NpcDefinition npc) => npc.Hidden.Length == 0 && Name(npc.Name).Length > 0;

    /// <summary>"Nico, Skill Tutor" (the personal name and title of docs/npc-names.md), else the 0.70 name.</summary>
    public string NpcLabel(NpcDefinition npc) => OpenVCO.Formats.Misc.NpcNameTable.Label(npc.PersonalName, npc.Title, Name(npc.Name));

    /// <summary>"Nico the Skill Tutor", for a sentence.</summary>
    public string NpcCalled(NpcDefinition npc) => OpenVCO.Formats.Misc.NpcNameTable.Called(npc.PersonalName, npc.Title, Name(npc.Name));

    private string PlaceOf(int scene)
    {
        if (_scenes.TryGetValue(scene, out SceneInfo? s) && s.Place.Length > 0) return s.Place;
        string city = Name(_data.CityKeyOf(scene));
        return city.Length > 0 ? city : SceneName(scene);
    }

    private void IndexNpcs()
    {
        foreach (NpcDefinition npc in _data.Npcs.Values)
        {
            if (!NpcShown(npc)) continue;
            string place = PlaceOf(npc.Scene);
            string sub = SceneName(npc.Scene) + (npc.Event.Length > 0 || npc.QuestWindows.Count > 0 ? " · event" : "");
            // listed as "Nico, Skill Tutor"; the 0.70 name stays searchable (docs/npc-names.md)
            Add("npc", npc.Id.ToString(CultureInfo.InvariantCulture), NpcLabel(npc), sub, place, npc.Scene,
                npc.Photo != 0 ? npc.Photo : npc.Model, string.Join(" ", Services(npc).Append(Name(npc.Name)).Append(npc.Title)));
        }
    }

    /// <summary>Maps of the files that neither a door nor the server leads to: two unused seas, the test copy of Algiers and the scenes
    /// of the prologue but for the open sea of the battles (1900001), the practice deck (1900002), the storm (1900003) and the story's
    /// 1900123. The boarding deck 1016014 is entered from a ship, but it is no place to look up: the files name it like a room of
    /// Barcelona ("Barcelona Instance 14").</summary>
    private static bool NoWayIn(int scene)
        => scene is 1000002 or 1000004 or 1016014 or 1999001 || scene is >= 1900000 and < 1999000 and not (1900001 or 1900002 or 1900003 or 1900123);

    private void IndexScenes()
    {
        SceneLinkData links = SceneLinks.Load(_settings);
        foreach (SceneInfo s in _scenes.Values)
        {
            if (!SceneKinds.TryGetValue(s.Kind, out var kind) || links.OutsideClosed(s.Id) != null || NoWayIn(s.Id) && links.Links.All(l => l.TargetScene != s.Id)) continue; // no page for a map nobody can enter
            string sub = SceneKindNames[s.Kind] + (s.Place.Length > 0 && s.Place != s.Name ? " · " + s.Place : "");
            if (s.Kind == "instance" && _instances?.Of(s.Id) is { } inst && Name(inst.Name) is { Length: > 0 } instName && instName != s.Name)
                sub = "Instance · " + instName;
            Add("scene", s.Id.ToString(CultureInfo.InvariantCulture), s.Name, sub, kind.Label, kind.Order * 10_000_000 + s.Id % 10_000_000, 0, s.Place);
        }
        foreach (SeaBattlefield field in _battlefields)
        {
            string name = field.NameKey.Length > 0 && Name(field.NameKey) is { Length: > 0 } n && n != field.NameKey ? n : field.MarkName;
            Add("scene", "bf-" + field.Key, name, "Sea battlefield" + (field.Pirates.Length > 0 ? " · " + field.Pirates : ""),
                SceneKinds["battlefield"].Label, SceneKinds["battlefield"].Order * 10_000_000 + field.MinSeaBattleLevel, 0, field.Pirates + " pirates");
        }
    }

    public string QuestTitle(QuestDefinition q)
    {
        if (q.Name.Length > 0) return Name(q.Name);
        string? title = _clientText.TaskTitle(q.Id);
        if (title == null) return "Task " + q.Id;
        int hash = title.IndexOf('#');
        return hash >= 0 ? title[(hash + 1)..] : title;
    }

    private bool QuestShown(QuestDefinition q) => !_quests.IsHidden(q.Id);

    /// <summary>The quest's group as the Voyage Log names it: the 0.70 quest guide's group (Profession Quest, Novice Task ...)
    /// for the tasks that guide knows, else the quest's category.</summary>
    private string QuestCategory(QuestDefinition q)
    {
        int group = _clientText.GuideGroup(q.Id);
        if (group > 0 && (q.Source.Contains("NewTask", StringComparison.Ordinal) || q.Source.Contains("Tasks.ini", StringComparison.Ordinal))
            && _clientText.GuideGroupName(group) is { Length: > 0 } name)
            return name;
        return q.Category.Length > 0 ? Name(q.Category) : "Other tasks";
    }

    private void IndexQuests()
    {
        foreach (QuestDefinition q in _quests.Quests)
        {
            if (!QuestShown(q)) continue;
            string giver = _data.Npcs.TryGetValue(q.Giver, out NpcDefinition? n) && NpcShown(n) ? NpcLabel(n) : "";
            string category = QuestCategory(q);
            string sub = (q.MinLevel > 0 ? "Lv " + q.MinLevel + " · " : "") + (giver.Length > 0 ? giver + " · " : "") + category;
            Add("quest", q.Id.ToString(CultureInfo.InvariantCulture), QuestTitle(q), sub, category, q.Id, 0, giver + " " + q.TargetName);
        }
    }

    private static string ShipClass(int kind) => kind switch { ShipRebuildRules.Adventure => "Adventure", ShipRebuildRules.Merchant => "Merchant", _ => "Battle" };

    private void IndexShips()
    {
        foreach (ShipDefinition ship in _ships.Ships)
        {
            string name = Name(ship.Name);
            if (name.Length == 0 || name == ship.Name) name = ship.Label;
            string cls = ShipClass(ship.Kind);
            Add("ship", ship.Model.ToString(CultureInfo.InvariantCulture), name,
                $"{cls} · tier {ship.LevelText} · hull {ship.Hull} · crew {ship.Sailors}", cls + " ships", ship.Kind * 100 + ship.Rank / 2.0, ship.Photo);
        }
    }

    private static string SkillGroup(string category) => category switch
    {
        "basic" => "Basic skills", "fighting" => "Fighting skills", "production" or "crafting" => "Crafting skills",
        "gathering" => "Gathering skills", "special" => "Special skills (stunts)", "" => "Other skills",
        _ => char.ToUpperInvariant(category[0]) + category[1..] + " skills",
    };

    private void IndexSkills()
    {
        foreach (SkillInfo s in _skills.Values)
        {
            string group = SkillGroup(s.Category);
            Add("skill", s.Key, s.Name, group.Replace(" skills", " skill").Replace(" (stunts)", ""), group,
                s.Category == "special" ? 1000 : s.Category == "basic" ? 0 : 100, 0, string.Join(" ", s.Lines));
        }
    }

    private void IndexPets()
    {
        foreach (PetSpecies p in _pets.Species)
        {
            string name = Name(p.Name);
            Add("pet", p.Key, name.Length > 0 ? name : p.Key, $"{(p.Sea ? "Sea" : "Land")} pet · tier {p.Tier} · {SceneName(p.Scene)}",
                p.Sea ? "Sea pets" : "Land pets", (p.Sea ? 1000 : 0) + p.Tier * 10 + p.WildLevel / 10.0, p.Photo, p.Family + " " + SceneName(p.Scene));
        }
    }

    private void IndexGuides()
    {
        foreach (Guide g in Guides.Guides)
            Add("guide", g.Id, g.Title, g.Category + (g.Summary.Length > 0 ? " · " + g.Summary : ""), g.Category,
                GuideBook.CategoryIndex(g.Category) * 10_000 + g.Order, 0, CodexMarkdown.PlainText(g.Body));
    }

    private static void Push<TKey, TValue>(Dictionary<TKey, List<TValue>> map, TKey key, TValue value) where TKey : notnull
    {
        if (!map.TryGetValue(key, out List<TValue>? list)) map[key] = list = [];
        list.Add(value);
    }

    private void IndexSources()
    {
        foreach (NpcDefinition npc in _data.Npcs.Values)
        {
            if (!NpcShown(npc) || npc.Shop == null) continue;
            foreach (string item in npc.Shop.Values.SelectMany(shelf => shelf).Distinct())
                if (Shown(item)) Push(_soldBy, item, (npc.Id, _data.ShopPriceOf(item)));
        }
        foreach ((string id, List<MonsterDefinition> spawns) in _monsterGroups)
        {
            MonsterDefinition m = spawns[0];
            if (m.Guard) continue;
            foreach (var drop in LootTablesOf(spawns).SelectMany(t => t.Table).Select(d => (d.Item, d.ChancePercent, d.Amount, d.AmountMax)).Distinct())
                if (drop.Item.Length > 0 && Shown(drop.Item)) Push(_droppedBy, drop.Item, (id, drop.ChancePercent, drop.Amount, drop.AmountMax));
            if (_gameplay.OutfitsOf(m) is { } outfits)
                foreach (string piece in outfits.Items.Where(Shown))
                    Push(_outfitDrops, piece, (id, outfits.ChancePercent / (double)Math.Max(1, outfits.For(ItemCatalog.NeedSex(piece) == ItemSex.Female).Count)));
            if (PackAnimalCatalog.For(_settings).DropOf(m) is { } packs)
                foreach (string piece in packs.Items.Where(Shown)) Push(_outfitDrops, piece, (id, packs.ChancePercent / (double)packs.Items.Count));
            string name = Name(m.Name);
            foreach (DrawingDrop d in _recipes.DrawingDrops)
                if (d.Target.Equals(name, StringComparison.OrdinalIgnoreCase) || d.Target.Equals(m.Name, StringComparison.OrdinalIgnoreCase))
                    foreach (string drawing in d.Drawings)
                        if (Shown(drawing)) Push(_drawingDrops, drawing, (id, d.ChancePercent));
        }
        foreach (QuestDefinition q in _quests.Quests)
        {
            if (!QuestShown(q)) continue;
            foreach (QuestItem item in q.RewardItems) if (Shown(item.Name)) Push(_rewardOf, item.Name, q.Id);
            foreach (QuestDrop drop in q.Drops) Push(_questDrops, drop.Item, (q.Id, drop));
        }
        foreach (RecipeDefinition r in _recipes.All)
        {
            Push(_madeBy, r.Name, r);
            foreach (RecipeIngredient i in r.Ingredients) Push(_usedIn, i.Name, r);
        }
        foreach (ResourceNode node in _gameplay.GatherPlaces())
            foreach (NodeYield y in node.Gives)
                Push(_gatheredAt, y.Item, node);
    }
}
