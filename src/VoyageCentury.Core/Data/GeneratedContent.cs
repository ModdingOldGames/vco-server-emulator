using System.Text.Json;
using VoyageCentury.Core.Configuration;
using VoyageCentury.Core.Logging;

namespace VoyageCentury.Core.Data;

/// <summary>
/// Content extracted from the client install by tools/OpenVCO.ContentGen (data/game/generated/*.json). It is merged
/// under the hand-made data/game/*.json files: a hand-made entry always wins (same id, same scene link pair, an NPC
/// of the same name or spot in the same scene, a monster model already placed in that scene, an item key).
/// </summary>
public static class GeneratedContent
{
    private const float SameSpot = 6f;
    private const float SameLinkSpot = 4f;

    /// <summary>
    /// data/game/generated for the 0.70 client (primary), data/game/generated-121 for beta 1.21
    /// (<see cref="EmulatorSettings.EffectiveClientVersion"/>); falls back to generated when the 1.21 set is absent.
    /// </summary>
    public static string Folder(EmulatorSettings settings)
        // The data books ask for it on every look-up (the population simulation thousands of times a second): the client
        // version detection and the folder check hit the disk, so the answer is kept per root, version setting and client.
        => FolderCache.GetOrAdd((settings.Root, settings.ClientVersion, settings.ClientPath), _ =>
        {
            string name = OpenVCO.Formats.ClientVersion.GeneratedFolderName(settings.EffectiveClientVersion);
            string folder = settings.Resolve(Path.Combine("data", "game", name));
            return Directory.Exists(folder) ? folder : settings.Resolve(Path.Combine("data", "game", "generated"));
        });

    private static readonly System.Collections.Concurrent.ConcurrentDictionary<(string Root, string? Version, string? Client), string> FolderCache = new();

    /// <summary>
    /// The generated set is not in git (it is extracted from the user's own client install). Without it the world is
    /// almost empty, so the server stops with instructions. OPENVCO_ALLOW_MISSING_GENERATED=1 starts anyway (hand-made
    /// data only).
    /// </summary>
    public static void RequireGenerated(EmulatorSettings settings)
    {
        string folder = Folder(settings);
        if (File.Exists(Path.Combine(folder, "scenes.json"))) return;
        string message = $"Generated content is missing ({folder}). It is built from your own Voyage Century Online 0.70 install "
            + "and is not part of the repository. Run tools/build-content.ps1 -ClientPath \"<path to voyage>\" (Windows) or "
            + "tools/build-content.sh \"<path to voyage>\" first (see README, \"Building the game content\").";
        if (Environment.GetEnvironmentVariable("OPENVCO_ALLOW_MISSING_GENERATED") == "1")
        {
            Log.Warn("Content", message + " Starting anyway (OPENVCO_ALLOW_MISSING_GENERATED=1).");
            return;
        }
        throw new InvalidOperationException(message);
    }

    private sealed class NpcFile
    {
        public List<NpcDefinition> Npcs { get; set; } = [];
    }

    private sealed class MonsterFile
    {
        public List<MonsterDefinition> Spawns { get; set; } = [];
        public List<CreatureSize> Creatures { get; set; } = [];
    }

    /// <summary>A creature model's size as ContentGen read it from the model (monsters.json Creatures).</summary>
    public sealed class CreatureSize
    {
        public int Model { get; set; }
        public float Height { get; set; }
        public float Radius { get; set; }
    }

    /// <summary>Creature model heights (m) by model id from the generated monsters.json (empty when there is none).</summary>
    public static Dictionary<int, float> CreatureHeights(EmulatorSettings settings)
        => (Read<MonsterFile>(settings, "monsters.json")?.Creatures ?? []).GroupBy(c => c.Model).ToDictionary(g => g.Key, g => g.Max(c => c.Height));

    private sealed class ItemFile
    {
        public Dictionary<string, GoodsDefinition> Goods { get; set; } = [];
    }

    public static int MergeNpcs(EmulatorSettings settings, Dictionary<int, NpcDefinition> npcs)
    {
        List<NpcDefinition> hand = npcs.Values.ToList();
        int added = 0;
        foreach (NpcDefinition npc in Read<NpcFile>(settings, "npcs.json")?.Npcs ?? [])
        {
            if (npcs.ContainsKey(npc.Id)) continue;
            bool twin = hand.Any(h => h.Scene == npc.Scene && (h.Name.Equals(npc.Name, StringComparison.OrdinalIgnoreCase)
                || MathF.Sqrt((h.X - npc.X) * (h.X - npc.X) + (h.Z - npc.Z) * (h.Z - npc.Z)) <= SameSpot));
            if (twin) continue;
            npcs[npc.Id] = npc;
            added++;
        }
        return added;
    }

    public static int MergeMonsters(EmulatorSettings settings, Dictionary<int, MonsterDefinition> monsters)
    {
        var handModels = monsters.Values.Select(m => (m.Scene, m.Model)).ToHashSet();
        int added = 0;
        foreach (MonsterDefinition monster in Read<MonsterFile>(settings, "monsters.json")?.Spawns ?? [])
        {
            if (monsters.ContainsKey(monster.Id) || !monster.Further && handModels.Contains((monster.Scene, monster.Model))) continue;
            monsters[monster.Id] = monster;
            added++;
        }
        return added;
    }

    public static int MergeGoods(EmulatorSettings settings, Dictionary<string, GoodsDefinition> goods)
    {
        int added = 0;
        foreach ((string key, GoodsDefinition definition) in Read<ItemFile>(settings, "items.json")?.Goods ?? [])
            if (goods.TryAdd(key, definition)) added++;
            else if (definition.ShopPrice > 0 && goods[key].ShopPrice == 0) goods[key].ShopPrice = definition.ShopPrice; // NPC price of a hand-made article
        // Articles that exist for their buff (buffs.json ItemProps): a picture (item-pictures.json) and a price [server].
        if (BuffItemProps(settings) is { ValueKind: JsonValueKind.Object } buffItems)
        {
            Dictionary<string, int> pictures = ArticlePictures(settings);
            foreach (JsonProperty item in buffItems.EnumerateObject())
                if (goods.TryAdd(item.Name, new GoodsDefinition { Photo = pictures.GetValueOrDefault(item.Name, BuffArticlePhoto), Price = BuffArticlePrice })) added++;
        }
        return added;
    }

    /// <summary>The low-level healing potion's icon: what a buff article shows that item-pictures.json does not list [server].</summary>
    public const int BuffArticlePhoto = 140101;

    /// <summary>Picture number per buff article and thrower (hand-made data/game/item-pictures.json, with the source of each number).</summary>
    public static Dictionary<string, int> ArticlePictures(EmulatorSettings settings)
    {
        string path = settings.Resolve("data\\game\\item-pictures.json");
        var pictures = new Dictionary<string, int>(StringComparer.Ordinal);
        if (!File.Exists(path)) return pictures;
        try
        {
            using JsonDocument document = JsonDocument.Parse(File.ReadAllText(path));
            foreach (JsonElement row in document.RootElement.GetProperty("Pictures").EnumerateArray())
                if (row.GetProperty("Photo").GetInt32() is > 0 and var photo) pictures[row.GetProperty("Key").GetString()!] = photo;
        }
        catch (Exception exception) when (exception is IOException or JsonException or UnauthorizedAccessException or KeyNotFoundException or InvalidOperationException)
        {
            Log.Warn("Content", $"item-pictures.json not read: {exception.Message}");
        }
        return pictures;
    }

    /// <summary>The articles whose picture was decided after everything else (item-pictures.json "Articles"): the number the BBO server
    /// sends for the article where it was seen, else the row it belongs to or our choice; Class and Source say which. It wins over
    /// items.json, itemprops.json and seanpcs.json, and over the number a stored stack carries.</summary>
    public static Dictionary<string, int> DecidedPictures(EmulatorSettings settings)
    {
        string path = settings.Resolve("data\\game\\item-pictures.json");
        var pictures = new Dictionary<string, int>(StringComparer.Ordinal);
        if (!File.Exists(path)) return pictures;
        try
        {
            using JsonDocument document = JsonDocument.Parse(File.ReadAllText(path));
            if (document.RootElement.TryGetProperty("Articles", out JsonElement rows))
                foreach (JsonElement row in rows.EnumerateArray())
                    if (row.GetProperty("Photo").GetInt32() is > 0 and var photo) pictures[row.GetProperty("Key").GetString()!] = photo;
        }
        catch (Exception exception) when (exception is IOException or JsonException or UnauthorizedAccessException or KeyNotFoundException or InvalidOperationException)
        {
            Log.Warn("Content", $"item-pictures.json not read: {exception.Message}");
        }
        return pictures;
    }

    /// <summary>Shop price of a buff article (the item mall's points have no silver price) [server].</summary>
    public const int BuffArticlePrice = 20000;

    /// <summary>itemprops entries of buffs.json ("ItemProps": articles that only exist for their buff).</summary>
    public static JsonElement? BuffItemProps(EmulatorSettings settings)
    {
        string path = Path.Combine(Folder(settings), "buffs.json");
        if (!File.Exists(path)) return null;
        try
        {
            using JsonDocument document = JsonDocument.Parse(File.ReadAllText(path));
            return document.RootElement.TryGetProperty("ItemProps", out JsonElement props) ? props.Clone() : null;
        }
        catch (Exception exception) when (exception is IOException or JsonException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    public static int MergeLinks(EmulatorSettings settings, SceneLinkData links)
    {
        var pairs = links.Links.Select(l => (l.Scene, l.TargetScene)).ToHashSet();
        var ids = links.Links.Select(l => l.Id).ToHashSet();
        List<SceneLink> hand = links.Links.ToList();
        int added = 0;
        foreach (SceneLink link in Read<SceneLinkData>(settings, "scenelinks.json")?.Links ?? [])
        {
            if (link.Id <= 0 || link.Scene <= 0 || ids.Contains(link.Id) || pairs.Contains((link.Scene, link.TargetScene))) continue;
            if (hand.Any(h => h.Scene == link.Scene && h.DistanceTo(link.X, link.Z) <= SameLinkSpot)) continue;
            links.Links.Add(link);
            ids.Add(link.Id);
            added++;
        }
        return added;
    }

    private sealed class StringFile
    {
        public Dictionary<string, string> Strings { get; set; } = [];
    }

    public static IReadOnlyDictionary<string, string> Strings(EmulatorSettings settings)
        => Read<StringFile>(settings, "strings.json")?.Strings ?? new Dictionary<string, string>();

    /// <summary>itemprops entries of the generated items file ("ItemProps" object), as raw JSON.</summary>
    public static JsonElement? ItemProps(EmulatorSettings settings) => ItemsFileObject(settings, "ItemProps");

    /// <summary>Research item properties of the generated items file ("ItemPropsResearch": key -&gt; property -&gt; value, with
    /// the provenance in "Sources"): sourced values that replace those properties of the hand-made itemprops.json.</summary>
    public static JsonElement? ItemPropsResearch(EmulatorSettings settings) => ItemsFileObject(settings, "ItemPropsResearch");

    private static JsonElement? ItemsFileObject(EmulatorSettings settings, string name)
    {
        string path = Path.Combine(Folder(settings), "items.json");
        if (!File.Exists(path)) return null;
        try
        {
            using JsonDocument document = JsonDocument.Parse(File.ReadAllText(path), new JsonDocumentOptions { CommentHandling = JsonCommentHandling.Skip, AllowTrailingCommas = true });
            return document.RootElement.TryGetProperty(name, out JsonElement props) ? props.Clone() : null;
        }
        catch (Exception exception) when (exception is IOException or JsonException or UnauthorizedAccessException)
        {
            Log.Warn("Content", $"Could not read {path}: {exception.Message}");
            return null;
        }
    }

    private sealed class SceneFile
    {
        public List<GeneratedScene> Scenes { get; set; } = [];
    }

    private sealed class GeneratedScene
    {
        public int Id { get; set; }
        public string NameKey { get; set; } = "";
        public string Name { get; set; } = "";
        public string Kind { get; set; } = "";
        public string Place { get; set; } = "";
        public List<GeneratedMark> Marks { get; set; } = [];
    }

    private sealed class GeneratedMark
    {
        public string Key { get; set; } = "";
        public string Kind { get; set; } = "";
        public string Text { get; set; } = "";
        public int Target { get; set; }
        public float X { get; set; }
        public float Z { get; set; }
    }

    /// <summary>A scene as ContentGen classified it: kind (city, dock, suburb, island, instance, interior, offshore, ocean),
    /// place, name and its map marks (npc / person / building / exit / area / port with position).</summary>
    public sealed record SceneSummary(int Id, string Name, string Kind, string Place, IReadOnlyList<SceneMark> Marks);

    public sealed record SceneMark(string Kind, string Text, float X, float Z);

    /// <summary>Generated scenes.json by scene id (empty when there is none).</summary>
    public static Dictionary<int, SceneSummary> SceneSummaries(EmulatorSettings settings)
        => (Read<SceneFile>(settings, "scenes.json")?.Scenes ?? []).GroupBy(scene => scene.Id).Select(group => group.First())
            .ToDictionary(scene => scene.Id, scene => new SceneSummary(scene.Id, scene.Name, scene.Kind, scene.Place,
                scene.Marks.Select(mark => new SceneMark(mark.Kind, mark.Text, mark.X, mark.Z)).ToList()));

    /// <summary>City name key per port (scene group = scene id / 1000), from the ocean map's port marks (generated scenes.json:
    /// a "port" mark names the city and targets the port's offshore scene).</summary>
    public static Dictionary<int, string> PortCityKeys(EmulatorSettings settings)
    {
        var keys = new Dictionary<int, string>();
        foreach (GeneratedScene scene in Read<SceneFile>(settings, "scenes.json")?.Scenes ?? [])
        {
            foreach (GeneratedMark mark in scene.Marks)
            {
                if (mark.Kind != "port" || mark.Target <= 0 || mark.Key.Length == 0) continue;
                keys.TryAdd(mark.Target / 1000, mark.Key);
                keys.TryAdd(mark.Target, mark.Key); // the ports of one group (New World) by their own scene
            }
        }
        return keys;
    }

    /// <summary>Scene name key per scene (generated scenes.json NameKey = resource/ini/window/map/&lt;scene&gt;.ini "name").</summary>
    public static Dictionary<int, string> SceneNameKeys(EmulatorSettings settings)
        => (Read<SceneFile>(settings, "scenes.json")?.Scenes ?? []).Where(scene => scene.NameKey.Length > 0)
            // 0.70's map file of Tortue City names Athens City (IDName00003353); trd001 is Tortue's own name
            .GroupBy(scene => scene.Id).ToDictionary(group => group.Key, group => group.Key == 1521001 ? "trd001" : group.First().NameKey);

    private static T? Read<T>(EmulatorSettings settings, string file) where T : class
    {
        string path = Path.Combine(Folder(settings), file);
        if (!File.Exists(path)) return null;
        try
        {
            return JsonSerializer.Deserialize<T>(File.ReadAllText(path), EmulatorSettings.Json);
        }
        catch (Exception exception) when (exception is IOException or JsonException or UnauthorizedAccessException or NotSupportedException)
        {
            Log.Warn("Content", $"Could not read generated content {path}: {exception.Message}");
            return null;
        }
    }
}
