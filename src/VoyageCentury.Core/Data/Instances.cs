using System.Text.Json;
using VoyageCentury.Core.Configuration;
using VoyageCentury.Core.Logging;

namespace VoyageCentury.Core.Data;

/// <summary>
/// A land instance (0.70): a chain of floor scenes of which every team gets its own copy (fandom "Instance": "generates a
/// new copy of the location for each team of players that enters the area"). data/game/instances.json; scenes the client
/// install lacks are ignored, so the file serves both clients. See docs/instances-colonies-arenas.md.
/// </summary>
public sealed class InstanceDefinition
{
    public string Key { get; set; } = "";
    public string Name { get; set; } = "";
    /// <summary>Where the instance is entered from and where its players are put when the copy closes.</summary>
    public int Entry { get; set; }
    /// <summary>The floors in order (1F first). The links between them are the client's scene links.</summary>
    public List<int> Floors { get; set; } = [];
    /// <summary>Skill whose level gates entry (Hurricane Island: Bare-hand Fighting 91); empty = the profession level
    /// (the highest skill level, the server's reading of the 0.70 "profession level").</summary>
    public string Skill { get; set; } = "";
    public int MinLevel { get; set; }
    public int MaxLevel { get; set; }
    /// <summary>Item carried to enter from outside (the Swamp map); consumed when &lt;see cref="ConsumeEntryItem"/&gt;.</summary>
    public string EntryItem { get; set; } = "";
    public bool ConsumeEntryItem { get; set; }
    /// <summary>Quests that lead to the first floor: while one is open, its captain gets in there without the level or the item, alone with the quest's monsters
    /// (<see cref="Sessions.InstanceCopy.Visit"/>). The deeper floors keep every rule.</summary>
    public List<int> FreeFor { get; set; } = [];
    /// <summary>Largest team allowed in (0 = any).</summary>
    public int TeamMax { get; set; }
    /// <summary>Only a team (two or more, playerbots count) may enter from outside: the 0.70 Ebook's "Entry requirements: ...,
    /// team state" (ebooktask.ini EB040701-EB040706).</summary>
    public bool TeamRequired { get; set; }
    /// <summary>A copy closes this many minutes after it was opened (everyone inside is put out at &lt;see cref="Entry"/&gt;).</summary>
    public int LifetimeMinutes { get; set; } = 120;
    /// <summary>A copy nobody is in closes (resets) after this many minutes.</summary>
    public int EmptyMinutes { get; set; } = 10;
    /// <summary>Entries from outside per player and day (0 = unlimited).</summary>
    public int DailyEntries { get; set; }
    /// <summary>Floors that need a (kept) key item: scene id -&gt; item key (Hurricane 4F: Key to grave).</summary>
    public Dictionary<int, string> FloorKeys { get; set; } = [];
    /// <summary>The floors are also shared open-world scenes (the 2007 dungeons the 0.70 client copies as "old copy"
    /// instances: namelist oldcopy0001-0013): only a portal link naming this instance (<see cref="SceneLink.Instance"/>)
    /// opens a team copy with the entry rules; every other way in leads into the shared scene (Soldier96 rc8 INST-01).</summary>
    public bool SharedFloors { get; set; }
    /// <summary>The instance's own loot (the 0.70 e-book's "Loot:" line, ebooktask.ini EB040701-EB040705): rolled on top of
    /// the monster's table when a floor's boss (&lt;see cref="Sessions.InstanceDirectory.BossOf"/&gt;) dies in a copy (alone: once in a copy's lifetime), never
    /// on the shared open-world floor. The instances have no end chest: their loot comes from the monsters and the bosses
    /// (docs/research/instances-bbo-screens.md).</summary>
    public List<LootDrop> FloorBossLoot { get; set; } = [];
    /// <summary>
    /// HP of every monster on the floors, percent of its documented value (GameData.Load applies it; monsters.json and the
    /// generated spawns keep the 0.70 numbers). Hurricane Island and the Mayan Ruins: 50, since the BBO live swing intervals
    /// (gun 2.06 s, sword / falchion 1.38 s, axe 1.72 s; was 1.5 / 0.7 / 0.7 / 1.0 s) cut the level-120 party's damage a second
    /// to about 0.56 of the old and the slower recovery (2 x BBO) lengthens the rests: 55 % still overran both copy lifetimes
    /// (182 / 124 min), 50 % clears them in 171 of 180 and 117 of 120 min (docs/research/bbo-deep/land.md, InstanceBalanceTests).
    /// </summary>
    public int MonsterHpPercent { get; set; } = 100;
    /// <summary>Floor bosses whose hit points this remake sets outright (monster name -> HP, instead of MonsterHpPercent of the
    /// documented value); GameData.Load applies it.</summary>
    public Dictionary<string, int> BossHp { get; set; } = [];
    /// <summary>Boss rules (research070 BossRule.Key) whose summoned helpers this remake sets outright (key -> how many a wave).</summary>
    public Dictionary<string, int> BossSummonCount { get; set; } = [];
    public string Source { get; set; } = "";

    public bool Has(int scene) => Floors.Contains(scene);
}

public sealed class InstanceData
{
    private static readonly object Gate = new();
    // one list for each set of rooms, as SceneLinks: the dungeons of a second server in the process stay out of the first one's
    private static readonly Dictionary<(string, RoomCatalog), InstanceData> Loaded = [];

    public List<InstanceDefinition> Instances { get; set; } = [];

    public InstanceDefinition? Of(int scene) => Instances.FirstOrDefault(instance => instance.Has(scene));

    public InstanceDefinition? Find(string key) => Instances.FirstOrDefault(instance => instance.Key.Equals(key, StringComparison.OrdinalIgnoreCase));

    /// <summary>data/game/instances.json, keeping only instances whose entry and floors exist in the client install.</summary>
    public static InstanceData Load(EmulatorSettings settings, SceneFiles scenes)
    {
        string path = settings.Resolve("data\\game\\instances.json");
        lock (Gate)
        {
            RoomCatalog rooms = RoomCatalog.Load(settings);
            if (Loaded.TryGetValue((path + "|" + settings.ResourcePath, rooms), out InstanceData? data)) return data;
            data = new InstanceData();
            try
            {
                if (File.Exists(path)) data = JsonSerializer.Deserialize<InstanceData>(File.ReadAllText(path), EmulatorSettings.Json) ?? new InstanceData();
            }
            catch (Exception exception) when (exception is IOException or JsonException)
            {
                Log.Warn("Instances", $"Could not read {path}: {exception.Message}");
            }
            data.Instances = data.Instances.Where(instance => instance.Floors.Count > 0 && scenes.Exists(instance.Entry)
                && instance.Floors.All(scenes.Exists)).ToList();
            rooms.AddInstances(data);
            Log.Info("Instances", $"{data.Instances.Count} land instance(s)");
            return Loaded[(path + "|" + settings.ResourcePath, rooms)] = data;
        }
    }
}
