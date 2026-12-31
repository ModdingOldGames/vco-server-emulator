using System.Text.Json;
using OpenVCO.Bots.Knowledge;
using VoyageCentury.Core.Configuration;
using VoyageCentury.Core.Protocol;

namespace VoyageCentury.Core.Data;

public static class ItemCatalog
{
    private static readonly object Gate = new();
    private static Dictionary<string, Dictionary<string, object>>? _items;
    private static IReadOnlyList<PropertyDefinition>? _typesFrom;
    private static Dictionary<string, PropertyType> _types = [];

    public static void Load(EmulatorSettings settings)
    {
        lock (Gate) _items = ReadAll(settings);
    }

    /// <summary>The picture number of an article (items.json Photo; set by the loaded game data), 0 for an unknown one.</summary>
    public static int PictureOf(string itemName) => Pictures?.Invoke(itemName) ?? 0;

    internal static Func<string, int>? Pictures { get; set; }

    private static HashSet<string> _decided = [];

    /// <summary>The picture was decided for this article (GeneratedContent.DecidedPictures): stored copies follow it.</summary>
    public static bool PictureDecided(string itemName) => _decided.Contains(itemName);

    /// <summary>Every item the catalogue knows (tests, benchmarks).</summary>
    public static IReadOnlyCollection<string> Names => Items().Keys;

    public static IReadOnlyDictionary<string, object>? Find(string itemName)
        => Items().TryGetValue(itemName, out Dictionary<string, object>? properties) ? properties : null;

    /// <summary>Weight of one unit: a float, as the original's tooltips show it ("Weight 0.10" on a seed, the video reference).</summary>
    public static float Weight(string itemName)
        => Find(itemName) is { } properties && properties.TryGetValue("Weight", out object? value) && value is not string ? Convert.ToSingle(value) : 0f;

    /// <summary>
    /// Weight of one trade good carried by hand, in the bag. The catalogue weight (Wool 30) is a bale in a ship's cabin; a piece
    /// found on land is a single article. BBO knows both forms of the same article: Wool from an animal lies in the bag and
    /// weighs 0.5, Wool from a trader lies in the cabin and weighs 30 (docs/values/code-constants.csv).
    /// </summary>
    public const float FoundGoodsWeight = 0.5f;

    /// <summary>Weight of one unit in a bag (a pet's too), a warehouse or the account storage: the catalogue's, for trade goods at most
    /// <see cref="FoundGoodsWeight"/>. Goods bought from a Trader reach none of them.</summary>
    public static float CarriedWeight(string itemName)
        => Number(itemName, "ItemType") == Protocol.Packets.SeaPackets.ItemTypeGoods ? Math.Min(FoundGoodsWeight, Weight(itemName)) : Weight(itemName);

    /// <summary>
    /// What quest articles, drawings, recipes and the parts of monsters weigh. In BBO they weigh nothing: 48 of the 50 quest articles
    /// and recipes seen (the others 1 and 30), all 37 drawings and all 32 monster parts (BBO-DeepResearch checkpoint
    /// 20261229T0550Z). 0.70's files give no weight for them; ours was a placeholder of 1, and a task that wants 2,000 pieces of
    /// evidence was more than anybody could carry.
    /// </summary>
    public const float QuestArticleWeight = 0f;

    /// <summary>The parts monsters drop (teeth, ears, hides, fragments) stand in one block of the namelist, all of GoodsType "Material".</summary>
    private static bool MonsterPart(string item)
        => item.Length == 14 && string.CompareOrdinal(item, "IDName00000965") >= 0 && string.CompareOrdinal(item, "IDName00001054") <= 0;

    /// <summary>What a piece of a treasure map weighs, of all kinds, those of the open sea too (cbtsp1-5). Owner's decision of
    /// 2026-12-29 after a player's report; 0.70's files give no weight and BBO shows 0 on the metal one, ours was 1.</summary>
    public const double MapPieceWeight = 0.1;

    /// <summary>The five kinds of treasure map pieces; whole maps are other articles.</summary>
    public static bool MapPiece(string item) => OpenVCO.Protocol.MapPieces.Any(item);

    private static void Lighten(Dictionary<string, Dictionary<string, object>> items)
    {
        foreach ((string key, Dictionary<string, object> properties) in items)
            if (properties.GetValueOrDefault("GoodsType") is "Task" or "Drawing" || MonsterPart(key) && properties.GetValueOrDefault("GoodsType") is "Material")
                properties["Weight"] = MapPiece(key) ? MapPieceWeight : QuestArticleWeight;
    }

    public static int Number(string itemName, string property, int fallback = 0)
        => Find(itemName) is { } properties && properties.TryGetValue(property, out object? value) && value is not string
            ? Convert.ToInt32(value)
            : fallback;

    /// <summary>The sex an article is cut for (<see cref="ItemSex.Male"/> / <see cref="ItemSex.Female"/>), null for both.</summary>
    public static int? NeedSex(string itemName)
        => Find(itemName) is { } properties && properties.TryGetValue("NeedSex", out object? value) && value is not string ? Convert.ToInt32(value) : null;

    public static string Text(string itemName, string property)
        => Find(itemName) is { } properties && properties.TryGetValue(property, out object? value) && value is string text ? text : "";

    /// <summary>The skills an article asks for, every one of them: NeedSkill, and a NeedAnySkill that names one skill only, which is how
    /// a second required skill is written (the Attractive Finger Ring: Voyage 91 and Eloquence 91). A comma list, of which any
    /// will do, is not among them.</summary>
    public static List<(string Skill, int Level)> RequiredSkills(string itemName)
    {
        var skills = new List<(string, int)>();
        if (Text(itemName, "NeedSkill") is { Length: > 0 } one) skills.Add((one, Math.Max(1, Number(itemName, "NeedSkillLevel"))));
        if (Text(itemName, "NeedAnySkill") is { Length: > 0 } two && !two.Contains(',')) skills.Add((two, Math.Max(1, Number(itemName, "NeedAnySkillLevel"))));
        return skills;
    }

    public static PropertyBag Extend(PropertyBag bag, string itemName)
    {
        if (Find(itemName) is not { } properties) return bag;
        foreach ((string name, object value) in properties)
        {
            if (Fits(name, value)) bag[name] = value;
        }
        return bag;
    }

    private static bool Fits(string name, object value)
    {
        if (!PropertyTable.Has(name)) return false;
        Dictionary<string, PropertyType> types;
        lock (Gate)
        {
            if (!ReferenceEquals(_typesFrom, PropertyTable.Definitions))
            {
                _typesFrom = PropertyTable.Definitions;
                _types = [];
                foreach (PropertyDefinition definition in _typesFrom) _types[definition.Name] = definition.Type;
            }
            types = _types;
        }
        if (!types.TryGetValue(name, out PropertyType type)) return false;
        bool text = type is PropertyType.String or PropertyType.LongString;
        return text || value is not string;
    }

    private static Dictionary<string, Dictionary<string, object>> Items()
    {
        // read on every item look-up: no lock once loaded (the reference is replaced whole)
        if (Volatile.Read(ref _items) is { } loaded) return loaded;
        lock (Gate)
        {
            if (_items != null) return _items;
            try
            {
                _items = ReadAll(EmulatorSettings.Load());
            }
            catch (Exception exception) when (exception is IOException or JsonException or UnauthorizedAccessException)
            {
                _items = [];
            }
            return _items;
        }
    }

    /// <summary>Hand-made itemprops.json, plus generated item properties for keys it lacks; then the generated research
    /// properties (items.json ItemPropsResearch) replace single properties of any item.</summary>
    private static Dictionary<string, Dictionary<string, object>> ReadAll(EmulatorSettings settings)
    {
        var items = new Dictionary<string, Dictionary<string, object>>(StringComparer.Ordinal);
        string path = settings.Resolve("data\\game\\itemprops.json");
        if (File.Exists(path))
        {
            using JsonDocument document = JsonDocument.Parse(File.ReadAllText(path), new JsonDocumentOptions
            {
                CommentHandling = JsonCommentHandling.Skip,
                AllowTrailingCommas = true,
            });
            Read(document.RootElement, items);
        }
        if (GeneratedContent.ItemProps(settings) is { } generated)
        {
            var extra = new Dictionary<string, Dictionary<string, object>>(StringComparer.Ordinal);
            Read(generated, extra);
            foreach ((string key, Dictionary<string, object> properties) in extra) items.TryAdd(key, properties);
        }
        if (GeneratedContent.BuffItemProps(settings) is { } buffItems)
        {
            var extra = new Dictionary<string, Dictionary<string, object>>(StringComparer.Ordinal);
            Read(buffItems, extra);
            foreach ((string key, Dictionary<string, object> properties) in extra) items.TryAdd(key, properties);
        }
        if (GeneratedContent.ItemPropsResearch(settings) is { } research)
        {
            var extra = new Dictionary<string, Dictionary<string, object>>(StringComparer.Ordinal);
            Read(research, extra);
            foreach ((string key, Dictionary<string, object> properties) in extra)
            {
                if (!items.TryGetValue(key, out Dictionary<string, object>? target)) continue;
                foreach ((string name, object value) in properties) target[name] = value;
            }
        }
        // Sea mines and throwers: the namelist names them, no client table gives them a goods row (Data/SeaWeapons.cs).
        SeaWeapons.Build(settings);
        foreach ((string key, Dictionary<string, object> properties) in SeaWeapons.ItemProps()) items.TryAdd(key, properties);
        // Figureheads and ship armour: the 0.70 tooltip properties from Data/ShipFittingTables.cs win over older research rows.
        ShipFittings.Merge(items);
        // pet goods (data/game/pets.json): whistles, capture foods, kits, medicines, manuals, pet gear
        foreach ((string key, Dictionary<string, object> properties) in PetCatalog.For(settings).ItemProps()) items.TryAdd(key, properties);
        // articles without a source left that lie in the last chests of the roads (data/game/overland/gear.json): our values win over all others
        string roads = settings.Resolve("data\\game\\overland\\gear.json");
        if (File.Exists(roads))
        {
            using JsonDocument document = JsonDocument.Parse(File.ReadAllText(roads));
            if (document.RootElement.TryGetProperty("Values", out JsonElement values))
            {
                var ours = new Dictionary<string, Dictionary<string, object>>(StringComparer.Ordinal);
                Read(values, ours);
                foreach ((string key, Dictionary<string, object> properties) in ours)
                    if (items.TryGetValue(key, out Dictionary<string, object>? target)) foreach ((string name, object value) in properties) target[name] = value;
            }
        }
        AddNeedSex(items, GeneratedContent.Strings(settings));
        ItemLooks.Apply(settings, items);
        Dictionary<string, int> decided = GeneratedContent.DecidedPictures(settings);
        foreach ((string key, int photo) in decided)
            if (items.TryGetValue(key, out Dictionary<string, object>? properties) && properties.ContainsKey("Photo")) properties["Photo"] = (long)photo;
        _decided = [.. decided.Keys];
        Lighten(items);
        RuleDemands(items);
        return items;
    }

    /// <summary>Demands that the rules make and no table names, so that the article's window says them. A cannon of grade N asks for a ship of
    /// level N and the Cannon Fight stunt at level N (ClientSession.FitCannons; a grade-1 gun for neither): its window named the ship only, thirty
    /// cannons neither. A seed of level N asks for Botany Study N (ClientSession.Farming), as in the video reference: "Special Skill
    /// requirement: Botany Study 5" for the Sisal Seed.</summary>
    private static void RuleDemands(Dictionary<string, Dictionary<string, object>> items)
    {
        foreach (Dictionary<string, object> properties in items.Values)
        {
            if (properties.GetValueOrDefault("GoodsType") is not "Cannon" || !properties.TryGetValue("Level", out object? level) || level is string) continue;
            long grade = Convert.ToInt64(level);
            if (grade <= 0) continue;
            properties["NeedShipLevel"] = grade;
            if (grade <= 1) continue;
            properties["NeedSkill"] = "US_CANNON";
            properties["NeedSkillLevel"] = grade;
        }
        foreach (CropKind kind in Crops070.All)
        {
            if (!items.TryGetValue(kind.Seed, out Dictionary<string, object>? seed)) continue;
            seed["NeedSkill"] = Crops070.BotanyStudy;
            seed["NeedSkillLevel"] = (long)Crops070.StuntFor(kind.Level);
        }
    }

    /// <summary>NeedSex from the English name ("Male ...", "High-Level Female ...", see <see cref="ItemSex"/>), computed at load
    /// so the generated item files stay as ContentGen writes them; a NeedSex in the data wins.</summary>
    private static void AddNeedSex(Dictionary<string, Dictionary<string, object>> items, IReadOnlyDictionary<string, string> names)
    {
        foreach ((string key, Dictionary<string, object> properties) in items)
        {
            if (properties.ContainsKey("NeedSex") || !names.TryGetValue(key, out string? name)) continue;
            if (ItemSex.Of(name) is int sex) properties["NeedSex"] = (long)sex;
        }
    }

    private static void Read(JsonElement root, Dictionary<string, Dictionary<string, object>> items)
    {
        if (root.ValueKind != JsonValueKind.Object) return;
        foreach (JsonProperty item in root.EnumerateObject())
        {
            if (item.Value.ValueKind != JsonValueKind.Object) continue;
            var properties = new Dictionary<string, object>(StringComparer.Ordinal);
            foreach (JsonProperty property in item.Value.EnumerateObject())
            {
                switch (property.Value.ValueKind)
                {
                    case JsonValueKind.Number:
                        properties[property.Name] = property.Value.TryGetInt64(out long integer) ? integer : property.Value.GetDouble();
                        break;
                    case JsonValueKind.String:
                        properties[property.Name] = property.Value.GetString() ?? "";
                        break;
                    case JsonValueKind.True or JsonValueKind.False:
                        properties[property.Name] = property.Value.GetBoolean() ? 1L : 0L;
                        break;
                }
            }
            items[item.Name] = properties;
        }
    }
}
