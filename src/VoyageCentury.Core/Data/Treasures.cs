using System.Text.Json;
using VoyageCentury.Core.Configuration;
using VoyageCentury.Core.Logging;
using VoyageCentury.Core.Persistence;

namespace VoyageCentury.Core.Data;

/// <summary>Monsters with a chance of their own for treasure map pieces (TreasureRules.LandPieceKinds).</summary>
public sealed class TreasurePieceKinds
{
    public List<string> Names { get; set; } = [];
    public double Percent { get; set; }
}

/// <summary>
/// Treasure hunting (data/game/generated/treasures.json, tools/OpenVCO.ContentGen Generator.TreasureGuide2008 from the
/// player guide "TREASURES GUIDE", IGG English forum, EmptySun 2008-02-17 [medium]): the rules of the Barcelona Treasure
/// Hunter and the map authenticators, the treasures by level with the reputation and silver an identifier pays for them,
/// the dig spots with their dormant guardians and the flashing places at sea that give map pieces. docs/systems-070.md
/// "Treasure hunting".
/// </summary>
public sealed class TreasureRules
{
    public List<string> PieceItems { get; set; } = [];
    public List<string> MapItems { get; set; } = [];
    public List<int> MapMaterials { get; set; } = [];
    public int MinPieces { get; set; } = 6; // treasure guide 2008-02-17 lines 20-32 [medium] (docs/systems-070.md)
    public int MaxPieces { get; set; } = 60; // treasure guide 2008-02-17 lines 20-32 [medium] (docs/systems-070.md)
    public List<int> LevelThresholds { get; set; } = [6, 12, 24, 50];
    public int CostPerPieceSquared { get; set; } = 1500; // treasure guide 2008-02-17: 6 = 54k ... 60 = 5,400k [medium] (docs/systems-070.md)
    public int UpgradeChanceBase { get; set; } = 26; // [estimate] (docs/systems-070.md: the rest of the curve)
    public int UpgradeChancePerPiece { get; set; } = 23; // [estimate] (docs/systems-070.md: the rest of the curve)
    public int UpgradeChanceMax { get; set; } = 95; // 15 pieces ~95 %: RU forum 2007-04-04, FR wikibook 2009-02-11 (docs/systems-070.md)
    public int AuthenticateCost { get; set; } = 200_000; // treasure guide 2008-02-17 lines 41-44 [medium] (docs/systems-070.md)
    public int ExploreSp { get; set; } = 20; // treasure guide 2008-02-17 lines 47-54 [medium] (docs/systems-070.md)
    public float DigRadius { get; set; } = 3f; // [estimate] (docs/systems-070.md)
    public float HintRadius { get; set; } = 25f; // [estimate] (docs/systems-070.md)
    /// <summary>Chance of a treasure of the map's own level, one lower, two lower, three lower (clamped at level 1).</summary>
    public List<int> TreasureLevelPercents { get; set; } = [50, 30, 15, 5];
    /// <summary>[OpenVCO] Percent of the new maps that lead to a treasure an open task still asks for, when the map's level is that
    /// treasure's or higher (owner 2026-12-29). By chance the Tome of Hannibal took some fifty maps of 864,000 silver.</summary>
    public int WantedTreasurePercent { get; set; } = 100;
    public double LandPieceDropPercent { get; set; } = 1.0; // below LandPieceHighLevel; BBO 0.8 % of 2,795 parcels (docs/bbo-ingest-1229.md)
    /// <summary>From this monster level on a find comes at LandPieceHighPercent: BBO live, 17 of 385 parcels of monsters of level
    /// 60 and up held map pieces (4.4 %, 2.8-7.0), against 20 of 2,795 below [bbo-live, docs/bbo-ingest-1229.md].</summary>
    public int LandPieceHighLevel { get; set; } = 60;
    public double LandPieceHighPercent { get; set; } = 4.4;
    /// <summary>Pieces in one find, all of one kind: 4 in each of BBO's 37 finds [bbo-live, docs/bbo-ingest-1229.md].</summary>
    public int LandPieceAmount { get; set; } = 4;
    public double LandPiecePercent(int level) => level >= LandPieceHighLevel ? LandPieceHighPercent : LandPieceDropPercent;
    /// <summary>Kinds with a chance of their own, whatever their level (owner 2026-12-30): what BBO's captains found on the Pyramid's
    /// mummies, and the strong ones of the Cretan Labyrinth, which are of level 60 and up in BBO.</summary>
    public List<TreasurePieceKinds> LandPieceKinds { get; set; } = [];
    public double LandPiecePercent(MonsterDefinition monster)
        => LandPieceKinds.FirstOrDefault(k => k.Names.Contains(monster.Name))?.Percent ?? LandPiecePercent(monster.Level);
    /// <summary>Land monsters below this level drop no pieces (the sources name goats, wolves, reindeer, coyotes, boars, killer
    /// bees and tomb raiders, never the beach crabs of the first hours) [estimate].</summary>
    public int LandPieceMinLevel { get; set; } = 5;
    public double SeaPieceDropPercent { get; set; } = 3.0; // [estimate, low on purpose] (docs/systems-070.md)
    /// <summary>The floating wreckage at sea that gives pieces ("Drifters, especially Wreckage Drifters have TONS").</summary>
    public List<TreasureDrifter> Drifters { get; set; } = [];
    public int PieceSpotHours { get; set; } = 24;
    public int HunterOption { get; set; } = 660;
    public int AuthenticateOption { get; set; } = 661;

    /// <summary>The guide's cost of putting n pieces together: 6 = 54k, 12 = 216k, 24 = 864k, 50 = 3,750k, 60 = 5,400k.</summary>
    public long Cost(int pieces) => (long)CostPerPieceSquared * pieces * pieces;

    /// <summary>The chance (percent) that n pieces make a map of the level whose threshold is given: UpgradeChanceBase at the
    /// threshold, then UpgradeChancePerPiece for each piece over it, scaled to the level 2 threshold (12 / threshold), at most
    /// UpgradeChanceMax. With 26 + 23 a piece: 12 pieces 26 %, 15 pieces 95 % for level 2 (2007 RU and 2009 FR guides: "15
    /// pieces about 95 %"); level 3 needs 30, level 4 cannot reach 95 % within 60 pieces ("higher levels succeed less").</summary>
    public int UpgradeChance(int pieces, int threshold)
    {
        if (pieces < threshold) return 0;
        int reference = LevelThresholds.Count > 1 ? LevelThresholds[1] : threshold;
        double perPiece = UpgradeChancePerPiece * (double)reference / Math.Max(1, threshold);
        return (int)Math.Min(UpgradeChanceMax, UpgradeChanceBase + Math.Floor(perPiece * (pieces - threshold) + 1e-9));
    }

    /// <summary>The fewest pieces that make a map of this level as surely as pieces can.</summary>
    public int PiecesFor(int level)
    {
        if (level <= 1 || level > LevelThresholds.Count) return MinPieces;
        int threshold = LevelThresholds[level - 1], pieces = threshold;
        while (pieces < MaxPieces && UpgradeChance(pieces, threshold) < UpgradeChanceMax) pieces++;
        return pieces;
    }

    /// <summary>The level of the map n pieces make: from the highest threshold down, each passed by its UpgradeChance roll,
    /// else level 1 (the Treasure Hunter's rule, shared by ClientSession.CombineTreasurePieces and the population).</summary>
    public int RollMapLevel(int pieces, Random random)
    {
        for (int top = LevelThresholds.Count; top >= 2; top--)
        {
            int threshold = LevelThresholds[top - 1];
            if (pieces < threshold) continue;
            if (random.Next(100) < UpgradeChance(pieces, threshold)) return top;
        }
        return 1;
    }
}

public sealed class TreasureDefinition
{
    public string Key { get; set; } = "";
    public string Name { get; set; } = "";
    public string GuideName { get; set; } = "";
    public int Level { get; set; }
    /// <summary>"art" (a finding_conch treasure, authenticated at an identifier) or "equipment".</summary>
    public string Kind { get; set; } = "art";
    public int Reputation { get; set; }
    public int Silver { get; set; }
    /// <summary>The discoveries.json id of an art treasure (finding_conch), 0 for equipment.</summary>
    public int Discovery { get; set; }
    public List<int> Spots { get; set; } = [];
    public string Source { get; set; } = "";
}

public sealed class TreasureSpot
{
    public int Id { get; set; }
    public string Treasure { get; set; } = "";
    public int Scene { get; set; }
    public float X { get; set; }
    public float Z { get; set; }
    public bool Guarded { get; set; }
    /// <summary>Dormant monsters (SummonedBy "treasure:&lt;id&gt;") woken by the first dig of a map.</summary>
    public List<int> Guardians { get; set; } = [];
    public string Source { get; set; } = "";

    public string GuardianKey => "treasure:" + Id;
}

public sealed class TreasurePieceSpot
{
    public int Id { get; set; }
    public int Scene { get; set; }
    public float X { get; set; }
    public float Z { get; set; }
}

/// <summary>A kind of drifter at sea (0.70 namelist IDName00000324 "Drifters", IDName00000325 "Wreckage Drifters"): floating
/// wreckage that holds its spot, never fights back and breaks up under fire, a boarding party or (on the world map) a crew sent
/// alongside, giving treasure map pieces. The places, numbers, hull and yields are [estimate]: no source gives them.</summary>
public sealed class TreasureDrifter
{
    public string Name { get; set; } = "";
    public int Model { get; set; } = 2011001;
    public int Hull { get; set; } = 150;
    /// <summary>How many float in each offshore scene.</summary>
    public int PerScene { get; set; } = 1;
    /// <summary>Model on the world maps (their 1/22-scale twin of Model); 0 = Model.</summary>
    public int OceanModel { get; set; }
    /// <summary>How many float on each world map, along its sea lanes (SeaWorld.Drifters).</summary>
    public int PerMap { get; set; }
    public int PieceChancePercent { get; set; } = 100;
    public int TelescopeChancePercent { get; set; }
    public int TelescopeMaxLevel { get; set; }
    public int PiecesMin { get; set; } = 1;
    public int PiecesMax { get; set; } = 1;
    public int RespawnSeconds { get; set; } = 1800;
    public int RespawnMaxSeconds { get; set; } = 3600;
    public string Source { get; set; } = "";
}

public sealed class TreasureNpcs
{
    public int Hunter { get; set; }
    public List<int> Authenticators { get; set; } = [];
}

public sealed class TreasureBook
{
    private static readonly object Gate = new();
    private static readonly Dictionary<string, TreasureBook> Loaded = [];

    private sealed class GeneratedFile
    {
        public TreasureRules Rules { get; set; } = new();
        public TreasureNpcs Npcs { get; set; } = new();
        public List<TreasureDefinition> Treasures { get; set; } = [];
        public List<TreasureSpot> Spots { get; set; } = [];
        public List<TreasurePieceSpot> PieceSpots { get; set; } = [];
    }

    private TreasureBook(GeneratedFile file)
    {
        Rules = file.Rules;
        Npcs = file.Npcs;
        Treasures = file.Treasures.Where(t => t.Spots.Count > 0).ToList();
        ByKey = file.Treasures.GroupBy(t => t.Key).ToDictionary(g => g.Key, g => g.First());
        Spots = file.Spots.GroupBy(s => s.Id).ToDictionary(g => g.Key, g => g.First());
        PieceSpots = file.PieceSpots;
    }

    public TreasureRules Rules { get; }
    public TreasureNpcs Npcs { get; }
    /// <summary>Treasures that can be dug up (at least one spot).</summary>
    public IReadOnlyList<TreasureDefinition> Treasures { get; }
    public IReadOnlyDictionary<string, TreasureDefinition> ByKey { get; }
    public IReadOnlyDictionary<int, TreasureSpot> Spots { get; }
    public IReadOnlyList<TreasurePieceSpot> PieceSpots { get; }

    public bool Present => Treasures.Count > 0 && Rules.PieceItems.Count > 0 && Rules.MapItems.Count > 0;

    /// <summary>
    /// The record of a new map of this level: its treasure's level is the map's own or lower (TreasureLevelPercents; guide:
    /// "Level of map does not equate level of treasure"), a random treasure of that level and one of its spots. Level 1 maps
    /// show their place; higher ones need an authenticator. Null without treasure data.
    /// </summary>
    public TreasureMapRecord? NewMap(int level, int material, Random random)
    {
        if (!Present) return null;
        int roll = random.Next(100), treasureLevel = level;
        for (int step = 0; step < Rules.TreasureLevelPercents.Count; step++)
        {
            roll -= Rules.TreasureLevelPercents[step];
            if (roll < 0) { treasureLevel = Math.Max(1, level - step); break; }
        }
        List<TreasureDefinition> pool = Treasures.Where(t => t.Level == treasureLevel).ToList();
        for (int down = treasureLevel - 1; pool.Count == 0 && down >= 1; down--) pool = Treasures.Where(t => t.Level == down).ToList();
        if (pool.Count == 0) pool = Treasures.ToList();
        return MapTo(pool[random.Next(pool.Count)], level, material, random);
    }

    /// <summary>The record of a map of this level to this treasure.</summary>
    public static TreasureMapRecord MapTo(TreasureDefinition treasure, int level, int material, Random random)
    {
        int spot = treasure.Spots[random.Next(treasure.Spots.Count)];
        return new TreasureMapRecord { Level = level, Material = Math.Clamp(material, 0, 3), Treasure = treasure.Key, Spot = spot, Authenticated = level <= 1 };
    }

    /// <summary>The map level of a TreasureMap article (1-based), 0 for other articles.</summary>
    public int MapLevel(string item) => Rules.MapItems.IndexOf(item) + 1;

    /// <summary>The art treasure's guide value at an identifier, null for other articles.</summary>
    public TreasureDefinition? Art(string item) => ByKey.TryGetValue(item, out TreasureDefinition? t) && t.Kind == "art" && t.Reputation > 0 ? t : null;

    /// <summary>Flashing places are at sea: a generated position on land, in a lagoon cut off from the sea or past the scene's
    /// water (42 of 87 in the 0.70 set, [low] positions; some over 200 m inland, out of every ship's reach now that ships keep
    /// to the water) is moved to the nearest main water of the scene's sea mask.</summary>
    private static void FloatPieceSpots(EmulatorSettings settings, List<TreasurePieceSpot> spots)
    {
        int moved = 0;
        foreach (TreasurePieceSpot spot in spots)
        {
            if (OpenVCO.Formats.Navigation.SceneNavigation.ForMovement(settings.ResourcePath, spot.Scene, atSea: true) is not { IsWaterLevel: true } grid) continue;
            if (Sessions.ClientSession.InMainWater(grid, spot.X, spot.Z) || Sessions.ClientSession.Afloat(grid, spot.X, spot.Z) is not { } water) continue;
            (spot.X, spot.Z) = water;
            moved++;
        }
        if (moved > 0) Log.Debug("Treasures", $"{moved} flashing place(s) on land moved to the nearest water");
    }

    /// <summary>Dig spots of our own stories (data/game/story-spots.json); no treasure map leads to them.</summary>
    private static List<TreasureSpot> StorySpots(EmulatorSettings settings)
    {
        string path = Path.Combine(settings.Resolve(Path.Combine("data", "game")), "story-spots.json");
        try
        {
            return File.Exists(path) ? JsonSerializer.Deserialize<List<TreasureSpot>>(File.ReadAllText(path), EmulatorSettings.Json) ?? [] : [];
        }
        catch (Exception exception) when (exception is JsonException or IOException)
        {
            Log.Warn("Treasures", $"Could not read {path}: {exception.Message}");
            return [];
        }
    }

    public static TreasureBook For(EmulatorSettings settings)
    {
        string path = Path.Combine(GeneratedContent.Folder(settings), "treasures.json");
        lock (Gate)
        {
            if (Loaded.TryGetValue(path, out TreasureBook? book)) return book;
            GeneratedFile file = new();
            if (File.Exists(path))
            {
                try
                {
                    file = JsonSerializer.Deserialize<GeneratedFile>(File.ReadAllText(path), EmulatorSettings.Json) ?? new();
                }
                catch (Exception exception) when (exception is JsonException or IOException)
                {
                    Log.Warn("Treasures", $"Could not read {path}: {exception.Message}");
                }
            }
            file.Spots.AddRange(StorySpots(settings));
            book = new TreasureBook(file);
            if (settings.World.Collision) FloatPieceSpots(settings, file.PieceSpots);
            Log.Info("Treasures", $"{book.Treasures.Count} treasure(s), {book.Spots.Count} dig spot(s), {book.PieceSpots.Count} piece place(s) at sea");
            return Loaded[path] = book;
        }
    }
}
