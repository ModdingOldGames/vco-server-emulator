using System.Text.Json;
using OpenVCO.Bots.Knowledge;
using VoyageCentury.Core.Configuration;
using VoyageCentury.Core.Logging;

namespace VoyageCentury.Core.Data;

public sealed class LootDrop
{
    public string Item { get; set; } = "";
    public int Amount { get; set; } = 1;
    /// <summary>Upper end of the amount (17173 drop ranges); 0 = always Amount.</summary>
    public int AmountMax { get; set; }
    public int ChancePercent { get; set; } = 100;
}

/// <summary>The profession outfits a dungeon boss drops, and the off-hand blades of two pirates (data/game/outfit-drops.json): one
/// roll a kill, and then one of <see cref="Items"/> that fits the sex of the captain the kill belongs to.</summary>
public sealed class OutfitDrop
{
    public int Scene { get; set; }
    public string Monster { get; set; } = "";
    public int ChancePercent { get; set; }
    public List<string> Items { get; set; } = [];
    public string Source { get; set; } = "";

    /// <summary>The pieces a finder of this sex can get.</summary>
    public List<string> For(bool female) => Items.Where(item => ItemSex.Fits(ItemCatalog.NeedSex(item), female)).ToList();

    /// <summary>As above, for a bot: of its own profession only.</summary>
    public List<string> For(bool female, int route) => For(female).Where(item => ProfessionOutfits.Fits(item, route)).ToList();
}

public sealed class NodeYield
{
    public string Item { get; set; } = "";
    /// <summary>Material level: a yield of level L needs skill level 1 + (L - 1) * <see cref="GatheringRules.LevelsPerMaterialLevel"/>.</summary>
    public int Level { get; set; } = 1;
}

/// <summary>A gathering spot: a mining, timber-felling or agricultural district of a suburb, or a fishing ground at sea.</summary>
public sealed class ResourceNode
{
    public string Id { get; set; } = "";
    public int Scene { get; set; }
    public string Name { get; set; } = "";
    public string Skill { get; set; } = "";
    /// <summary>Any of these in the bag or worn (empty: no tool needed).</summary>
    public List<string> Tools { get; set; } = [];
    public float X { get; set; }
    public float Y { get; set; }
    public float Z { get; set; }
    public float Reach { get; set; } = 25f;
    public List<NodeYield> Yields { get; set; } = [];

    /// <summary>What a player really takes home here. The fields of a suburb carry the plants of the client's discovery list
    /// (finding_plant.ini) as Yields, but the server gives the seeds and crops of the wild plants that grow in the scene.</summary>
    [System.Text.Json.Serialization.JsonIgnore]
    public IEnumerable<NodeYield> Gives => Skill != OpenVCO.Bots.Knowledge.Crops070.Skill ? Yields
        : (Plants ?? OpenVCO.Bots.Knowledge.Crops070.WildIn(Scene)).SelectMany(kind => new[] { new NodeYield { Item = kind.Seed, Level = kind.Level }, new NodeYield { Item = kind.Crop, Level = kind.Level } });

    /// <summary>The plants that grow at this very place (<see cref="GameplayData.GatherPlaces"/>); null = those of the scene.</summary>
    [System.Text.Json.Serialization.JsonIgnore]
    public IReadOnlyList<OpenVCO.Bots.Knowledge.CropKind>? Plants { get; init; }
    public string Source { get; set; } = "";
}

/// <summary>
/// One wild plant spot seen on the live BBO server (resources.json WildPlants, Generator.BboSpawns070 from
/// research-070/bbo/bbo_atlas_plants_070.csv): the plant of a 0.70 crop key stands here. A scene with spots shows its wild plants
/// there instead of the ring round its agricultural district; a scene without a district gets them too (picking only, no
/// sowing: they are not in <see cref="GameplayData.Nodes"/>).
/// </summary>
public sealed class WildPlantSpot
{
    public int Scene { get; set; }
    /// <summary>The crop key (Crops070.ByCrop): its plant model and its seed.</summary>
    public string Crop { get; set; } = "";
    public float X { get; set; }
    public float Y { get; set; }
    public float Z { get; set; }
}

public sealed class GatheringRules
{
    public int LevelsPerMaterialLevel { get; set; } = 10;
    public int BaseChancePercent { get; set; } = 60;
    public int ChancePerLevelPercent { get; set; } = 4;
    /// <summary>Best success: BBO live failed 2.3-3.7 % of the strokes of the best workers (Athens timber, skill 31-50, study 5,
    /// 3,266 strokes; docs/bbo-ingest-1229.md) [bbo-live].</summary>
    public int MaxChancePercent { get; set; } = 97;
    /// <summary>Fishing keeps the old limit: neither BBO character fished [estimate].</summary>
    public int FishingMaxChancePercent { get; set; } = 95;
    /// <summary>
    /// Lowest success of a felling or mining stroke on a grade the worker may collect. BBO live (checkpoint 20261221T1420Z,
    /// docs/research/bbo-deep/econ.md): 1,085 felling and mining strokes on collectable grades succeeded about 80% of the time
    /// at every skill level from 1 to 17 (84% of 76 at levels 1-7, 76% of 610 at 8-14, 82% of 399 at 15-17), with no climb
    /// with skill. Checkpoint 20261225T0655Z (about 11,000 strokes) does show a climb on grades 1-3 (75% at levels 1-7 to 95% at 33-36)
    /// and 69% on Seville's grade-4 timber: the floor stays, so that gathering is never slower. The old 60% start stays as the formula's base, so the chance never falls below what it was [bbo-live].
    /// </summary>
    public int MinChancePercent { get; set; } = 80;
    /// <summary>
    /// Lowest success per skill above <see cref="MinChancePercent"/>: BBO never failed a sowing (113 sowings, Planting 1-15)
    /// or a wild-plant pick (28 picks), so planting and picking always succeed [bbo-live]. The research character did not fish: fishing keeps the
    /// old formula (no floor) until there is evidence.
    /// </summary>
    public Dictionary<string, int> MinChancePercentBySkill { get; set; } = new() { ["SKILL_PLANTING"] = 100, ["SKILL_HALIEUTICS"] = 0 };
    /// <summary>
    /// Ore Study / Lumber Study alone open a grade: BBO gave the first Iron Ore at Mining 8 and the first Level 2 log at
    /// Timber-felling 9, right after Study 2, and Impure Copper Ore at 13 and Level 3 logs at 15 after Study 3 (the old rule
    /// waited for skill 11 and 21). A skill with no study (fishing, wild seeds) keeps the skill threshold [bbo-live].
    /// </summary>
    public bool StudyOpensGrade { get; set; } = true;
    /// <summary>Share of the work EXP a failed stroke gives, in percent: BBO awarded none for 232 failed felling and mining
    /// strokes (the counters only moved on a success) [bbo-live]; it was a quarter [estimate].</summary>
    public int FailureExperiencePercent { get; set; }
    public int CooldownMilliseconds { get; set; } = 12000;
    public int Interval(string skill) => skill == "SKILL_PLANTING" ? 2500 : CooldownMilliseconds;

    public int Chance(int skill, int grade) => Chance(skill, grade, "");

    /// <summary>Success in percent of one stroke on a grade of this gathering skill: the level formula, never below the floor.</summary>
    public int Chance(int skill, int grade, string gatherSkill)
    {
        int floor = MinChancePercentBySkill.TryGetValue(gatherSkill, out int bySkill) ? bySkill : MinChancePercent;
        int formula = BaseChancePercent + ChancePerLevelPercent * (skill - 1 - (grade - 1) * LevelsPerMaterialLevel);
        int best = gatherSkill == "SKILL_HALIEUTICS" ? Math.Min(FishingMaxChancePercent, MaxChancePercent) : MaxChancePercent;
        return Math.Clamp(Math.Max(formula, floor), 0, Math.Max(floor, best));
    }

    /// <summary>Work EXP of a failed stroke (<see cref="FailureExperiencePercent"/> of the success award).</summary>
    public int FailureExperience(int success) => success * FailureExperiencePercent / 100;

    public bool CanCollect(int grade, int skill, int study, int cap) =>
        grade <= study && grade <= cap
        && ((StudyOpensGrade && study != int.MaxValue) || skill >= 1 + (grade - 1) * LevelsPerMaterialLevel);

    // The district is sampled independently of the worker. The period logging guide estimates
    // a 60/30/10 split. Extend that to other three-grade tables, and use diminishing
    // weights for the irregular offshore catch lists. See docs/gathering-070.md.
    public static IEnumerable<(NodeYield Yield, double Probability)> Distribution(List<NodeYield> yields)
    {
        var grades = yields.GroupBy(y => y.Level).OrderBy(g => g.Key).ToList();
        for (int i = 0; i < grades.Count; i++)
        {
            double share = grades.Count == 3 ? i switch { 0 => 0.6, 1 => 0.3, _ => 0.1 }
                : Math.Pow(0.5, i + 1) / (1 - Math.Pow(0.5, grades.Count));
            foreach (var y in grades[i]) yield return (y, share / grades[i].Count());
        }
    }

    public static NodeYield Sample(List<NodeYield> yields, double draw)
    {
        foreach (var (yield, probability) in Distribution(yields))
            if ((draw -= probability) < 0) return yield;
        return yields[^1];
    }
    /// <summary>SP one felling, mining, fishing or picking stroke costs: 4 as on BBO live (1,200 strokes, debit 4, mean 3.9 with a
    /// regeneration tick in the same update; docs/research/bbo-deep/econ.md) [bbo-live, owner decision 2026-12-21]. Was 2. With
    /// regeneration at twice BBO's (CharacterRules: 1 SP every 2.5 s standing, 0.40 SP/s) a worker still never runs dry at one
    /// stroke per 12 s (0.33 SP/s), so strokes per hour stay where they were (BboEconomyRulesTests).</summary>
    public int SpCost { get; set; } = 4;
    /// <summary>DFG a worn gathering tool loses per attempt (0 = tools never wear); its DFGMax sets how many attempts it lasts
    /// (data/game/itemprops.json) [estimate].</summary>
    public int ToolWear { get; set; } = 1;
}

public sealed class MarketRules
{
    /// <summary>
    /// Selling a good where it is produced pays this share of the local price. BBO live (checkpoint 20261221T1420Z,
    /// docs/research/bbo-deep/econ.md) paid 32-71% at producers, 18 city-good pairs in two groups (about 35% and 66%) with no
    /// pattern by grade or city, mean 48%: 50 [bbo-live, owner decision 2026-12-21]. Was 80 [estimate].
    /// </summary>
    public int SellBackPercent { get; set; } = 50;
    /// <summary>
    /// Premium a port pays for a good it does not produce: base + per 1000 world-map units from the nearest producer, at most
    /// the max. BBO paid 0.8-4.3x a good's price away from its producers (21 city-good pairs at 45-234 map units, median
    /// 1.9x, max 4.27x Banana Athens to Tripoli); the least-squares line through 1x at the producer is +741% per 1000 units:
    /// 10 + 700 per 1000, at most +330% [bbo-live, owner decision 2026-12-21]. Was 10 + 30 (80 generated) per 1000, at most 120.
    /// </summary>
    public int PremiumBasePercent { get; set; } = 10;
    public int PremiumPer1000Percent { get; set; } = 700;
    public int PremiumMaxPercent { get; set; } = 330;

    /// <summary>The distance premium in percent for a good whose nearest producer is this far away (null: nobody produces it).</summary>
    public int PremiumPercent(float? distance) => distance == null ? PremiumBasePercent
        : Math.Min(PremiumMaxPercent, PremiumBasePercent + (int)(PremiumPer1000Percent * distance.Value / 1000f));
    /// <summary>Distance used between the western and the eastern world map (no common coordinates).</summary>
    public float CrossMapDistance { get; set; } = 1500f; // [estimate] as generated economy.json (Generator.Economy.cs); kept by docs/research/bbo-deep/econ.md
    /// <summary>Each unit sold (bought) moves that port's price of the good down (up) by this many permille.</summary>
    public int SaturationPermillePerUnit { get; set; } = 2;
    public int SaturationMaxPercent { get; set; } = 40;
    /// <summary>Market pressure decays by this many units per real minute.</summary>
    public int RecoveryUnitsPerMinute { get; set; } = 20;
    public int AmityPercentPer10 { get; set; } = 1;
    public int AmityMaxPercent { get; set; } = 10;
    /// <summary>Fashion trends (research sec4, Sina 223534 2005 [high]): a new fashionable good every 3 game days (72 real
    /// minutes), announced in red; it sells at a premium that ignores oversupply. The premium is not published: 50% [low].</summary>
    public int TrendMinutes { get; set; } = 72;
    public int TrendBonusPercent { get; set; } = 50;
}

public sealed class MarketPort
{
    public string Place { get; set; } = "";
    public List<int> Groups { get; set; } = [];
    /// <summary>The port's own scenes where its scene group holds other ports too (the six New World ports share 1603); else empty.</summary>
    public List<int> Scenes { get; set; } = [];
    /// <summary>World map scene (1000001 west, 1000003 east) and the port's position on it.</summary>
    public int Map { get; set; }
    public float X { get; set; }
    public float Z { get; set; }
    public int Tier { get; set; }
    /// <summary>Goods this port's trader sells, with the local price (FAQ observation or the good's base price).</summary>
    public Dictionary<string, int> Produces { get; set; } = [];
    public string Source { get; set; } = "";
}

public sealed class ShipyardPort
{
    public string Place { get; set; } = "";
    public List<int> Groups { get; set; } = [];
    /// <summary>The port's own scenes where its scene group holds other ports too (the six New World ports share 1603); else empty.</summary>
    public List<int> Scenes { get; set; } = [];
    /// <summary>Highest ship tier this port's shipyard sells and rebuilds.</summary>
    public int MaxTier { get; set; } = 1;
    /// <summary>Hull models this shipyard sells (generated per-port catalogue; empty = every sold ship up to MaxTier).</summary>
    public List<int> Ships { get; set; } = [];
    public string Source { get; set; } = "";
}

/// <summary>
/// Gameplay tables generated by tools/OpenVCO.ContentGen (data/game/generated/resources.json, economy.json,
/// shipyards.json): monster loot, gathering nodes, the port market model and shipyard levels. Every table is optional.
/// </summary>
public sealed class GameplayData
{
    private static readonly object Gate = new();
    private static readonly Dictionary<string, GameplayData> Loaded = [];

    private Dictionary<int, MarketPort> _portByGroup = [];
    private Dictionary<int, ShipyardPort> _yardByGroup = [];
    private Dictionary<int, MarketPort> _portByScene = [];
    private Dictionary<int, ShipyardPort> _yardByScene = [];
    private Dictionary<string, List<MarketPort>> _producers = [];

    public Dictionary<string, List<LootDrop>> LootTables { get; set; } = [];
    public Dictionary<int, string> LootByModel { get; set; } = [];
    public List<ResourceNode> Nodes { get; set; } = [];
    /// <summary>Wild plant spots by the BBO observation (resources.json WildPlants).</summary>
    public List<WildPlantSpot> WildPlants { get; set; } = [];

    /// <summary>Every place where something is gathered, for the Codex: the districts, and each wild plant where it stands. A
    /// district keeps only the plants of its scene that have no spots of their own.</summary>
    public IEnumerable<ResourceNode> GatherPlaces()
    {
        const string planting = OpenVCO.Bots.Knowledge.Crops070.Skill;
        var seen = WildPlants.Select(w => (w.Scene, w.Crop)).ToHashSet();
        foreach (ResourceNode node in Nodes)
        {
            if (node.Skill != planting) { yield return node; continue; }
            var rest = OpenVCO.Bots.Knowledge.Crops070.WildIn(node.Scene).Where(kind => !seen.Contains((node.Scene, kind.Crop))).ToList();
            if (rest.Count > 0) yield return new ResourceNode { Id = node.Id, Scene = node.Scene, Name = node.Name, Skill = planting, X = node.X, Y = node.Y, Z = node.Z, Plants = rest };
        }
        foreach (WildPlantSpot w in WildPlants)
            if (OpenVCO.Bots.Knowledge.Crops070.ByCrop(w.Crop) is { } kind)
                yield return new ResourceNode { Scene = w.Scene, Skill = planting, X = w.X, Y = w.Y, Z = w.Z, Plants = [kind] };
    }
    /// <summary>The bosses that drop profession outfits (outfit-drops.json, hand-made).</summary>
    public List<OutfitDrop> Outfits { get; set; } = [];
    public GatheringRules Gathering { get; set; } = new();
    public MarketRules Market { get; set; } = new();
    public List<MarketPort> Ports { get; set; } = [];
    public List<ShipyardPort> Shipyards { get; set; } = [];
    /// <summary>Ship types of the generated catalogue (shipyards.json Ships): merged into ShipCatalog under the hand-made ships.json.</summary>
    public List<ShipDefinition> ShipTypes { get; set; } = [];
    /// <summary>Rebuild steps the generator adds (0.70 tiers 11-12) under the hand-made ships.json ones.</summary>
    public List<RebuildStep> Rebuilds { get; set; } = [];

    public static GameplayData For(EmulatorSettings settings)
    {
        string folder = GeneratedContent.Folder(settings);
        lock (Gate)
        {
            if (Loaded.TryGetValue(folder, out GameplayData? data)) return data;
            data = new GameplayData();
            if (Read<ResourceFile>(folder, "resources.json") is { } resources)
            {
                data.LootTables = resources.LootTables;
                data.LootByModel = resources.LootByModel;
                data.Nodes = resources.Nodes;
                data.Nodes.RemoveAll(n => AtlasNode.IsObsoleteTimber(n.Scene, n.Id, n.Skill));
                data.WildPlants = resources.WildPlants ?? [];
                data.Gathering = resources.Rules ?? new GatheringRules();
            }
            data.Outfits = Read<OutfitFile>(Path.Combine(folder, ".."), "outfit-drops.json")?.Drops ?? [];
            if (Read<EconomyFile>(folder, "economy.json") is { } economy)
            {
                data.Ports = economy.Ports;
                data.Market = economy.Rules ?? new MarketRules();
            }
            if (Read<ShipyardFile>(folder, "shipyards.json") is { } yards)
            {
                data.Shipyards = yards.Ports;
                data.ShipTypes = yards.Ships;
                data.Rebuilds = yards.Rebuilds ?? [];
            }
            data.Index();
            Log.Info("Content", $"gameplay: {data.LootTables.Count} loot tables, {data.Nodes.Count} gathering nodes, {data.Ports.Count} market ports, {data.Shipyards.Count} shipyards");
            return Loaded[folder] = data;
        }
    }

    /// <summary>The fashionable trade good of the trend window containing <paramref name="utc"/> (null: no market data):
    /// a stable pick among all produced goods, so every player and server sees the same trend.</summary>
    public string? TrendingGood(DateTime utc)
    {
        if (Market.TrendMinutes <= 0 || _producers.Count == 0) return null;
        long window = (long)(utc - DateTime.UnixEpoch).TotalMinutes / Market.TrendMinutes;
        List<string> goods = _producers.Keys.OrderBy(key => key, StringComparer.Ordinal).ToList();
        ulong hash = 1469598103934665603UL;
        foreach (byte b in BitConverter.GetBytes(window)) hash = (hash ^ b) * 1099511628211UL;
        return goods[(int)(hash % (ulong)goods.Count)];
    }

    /// <summary>Index of the current trend window (changes every TrendMinutes).</summary>
    public long TrendWindow(DateTime utc) => Market.TrendMinutes <= 0 ? 0 : (long)(utc - DateTime.UnixEpoch).TotalMinutes / Market.TrendMinutes;

    private void Index()
    {
        _portByGroup = [];
        foreach (MarketPort port in Ports)
            foreach (int group in port.Groups)
                _portByGroup.TryAdd(group, port);
        _yardByGroup = [];
        foreach (ShipyardPort yard in Shipyards)
            foreach (int group in yard.Groups)
                _yardByGroup.TryAdd(group, yard);
        _portByScene = Ports.SelectMany(port => port.Scenes.Select(scene => (scene, port))).ToDictionary(pair => pair.scene, pair => pair.port);
        _yardByScene = Shipyards.SelectMany(yard => yard.Scenes.Select(scene => (scene, yard))).ToDictionary(pair => pair.scene, pair => pair.yard);
        _producers = Ports.SelectMany(port => port.Produces.Keys.Select(item => (item, port)))
            .GroupBy(pair => pair.item).ToDictionary(group => group.Key, group => group.Select(pair => pair.port).ToList());
    }

    /// <summary>The outfits this monster drops (null for nearly all).</summary>
    public OutfitDrop? OutfitsOf(MonsterDefinition monster)
        => Outfits.Find(o => o.Scene == monster.Scene && o.Monster.Equals(monster.Name, StringComparison.OrdinalIgnoreCase));

    public MarketPort? PortOf(int scene) => _portByScene.GetValueOrDefault(scene) ?? _portByGroup.GetValueOrDefault(scene / 1000);

    /// <summary>Two scenes of one port: the same scene group and, among the six New World ports of one group, the same port.</summary>
    public bool SamePort(int a, int b) => PlaceKey(a) == PlaceKey(b);

    /// <summary>What tells ports apart: the scene group, for a port that shares its group the scene itself.</summary>
    public int PlaceKey(int scene) => _portByScene.ContainsKey(scene) || _yardByScene.ContainsKey(scene) ? scene : scene / 1000;

    /// <summary>Whether this scene is a port that shares its scene group with others (the New World).</summary>
    public bool SharesGroup(int scene) => _yardByScene.ContainsKey(scene) || _portByScene.ContainsKey(scene);

    public ShipyardPort? ShipyardOf(int scene) => _yardByScene.GetValueOrDefault(scene) ?? _yardByGroup.GetValueOrDefault(scene / 1000);

    public IReadOnlyList<MarketPort> ProducersOf(string item) => _producers.TryGetValue(item, out List<MarketPort>? list) ? list : [];

    /// <summary>Loot of a monster: its own table, else its model's, else the table of its level tier ("tier0".."tierN").</summary>
    public List<LootDrop> LootFor(MonsterDefinition monster)
    {
        if (monster.Loot.Length > 0 && LootTables.TryGetValue(monster.Loot, out List<LootDrop>? own)) return own;
        if (LootByModel.TryGetValue(monster.Model, out string? byModel) && LootTables.TryGetValue(byModel, out List<LootDrop>? model)) return model;
        for (int tier = Math.Max(0, monster.Level); tier >= 0; tier--)
            if (LootTables.TryGetValue("tier" + tier, out List<LootDrop>? table)) return table;
        return [];
    }

    /// <summary>Distance on the world map from the nearest port producing the item (null: nobody produces it).</summary>
    public float? DistanceFromProducer(string item, MarketPort here)
    {
        float? best = null;
        foreach (MarketPort producer in ProducersOf(item))
        {
            float distance = producer.Map == here.Map
                ? MathF.Sqrt((producer.X - here.X) * (producer.X - here.X) + (producer.Z - here.Z) * (producer.Z - here.Z))
                : Market.CrossMapDistance;
            if (best == null || distance < best) best = distance;
        }
        return best;
    }

    private static T? Read<T>(string folder, string file) where T : class
    {
        string path = Path.Combine(folder, file);
        if (!File.Exists(path)) return null;
        try
        {
            return JsonSerializer.Deserialize<T>(File.ReadAllText(path), EmulatorSettings.Json);
        }
        catch (Exception exception) when (exception is IOException or JsonException or NotSupportedException)
        {
            Log.Warn("Content", $"Could not read {path}: {exception.Message}");
            return null;
        }
    }

    private sealed class OutfitFile
    {
        public List<OutfitDrop> Drops { get; set; } = [];
    }

    private sealed class ResourceFile
    {
        public Dictionary<string, List<LootDrop>> LootTables { get; set; } = [];
        public Dictionary<int, string> LootByModel { get; set; } = [];
        public List<ResourceNode> Nodes { get; set; } = [];
        public List<WildPlantSpot>? WildPlants { get; set; }
        public GatheringRules? Rules { get; set; }
    }

    private sealed class EconomyFile
    {
        public List<MarketPort> Ports { get; set; } = [];
        public MarketRules? Rules { get; set; }
    }

    private sealed class ShipyardFile
    {
        public List<ShipyardPort> Ports { get; set; } = [];
        public List<ShipDefinition> Ships { get; set; } = [];
        public List<RebuildStep>? Rebuilds { get; set; }
    }
}
