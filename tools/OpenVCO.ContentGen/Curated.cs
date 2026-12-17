namespace OpenVCO.ContentGen;

/// <summary>
/// Small hand-curated tables. Every entry is a fact read from the client (scene ids, mark texts, model ids) whose
/// meaning cannot be derived mechanically; each table says where its evidence comes from (see docs/content-sources.md).
/// </summary>
public static class Curated
{
    /// <summary>Scenes whose map file carries a wrong or missing name (map INI copy-paste or no map).</summary>
    public static readonly Dictionary<int, string> SceneNames = new()
    {
        [1000001] = "High Seas (West)",            // world map marks: Europe/Africa ports
        [1000002] = "Birthplace Sea",              // map mark "Birthplace"
        [1000003] = "High Seas (East)",            // world map marks: Indian Ocean/Asia ports; switchscene.ini picture launch.bmp
        [1000004] = "High Seas (practice)",
        // stand-in (SceneStandIns): Beirut's city map calls the building a mosque
        [1030006] = "Beirut Mosque",
        [1521001] = "Tortue City",                 // map name says "Athens City" (copy); marks are the pirate city's (FAQ "Tortue City")
        [1024005] = "Athens Prison",               // switchscene.ini [selectpic] coop.bmp, mark "Prison Iron Door"
        [1999001] = "Algiers City (test copy)",    // scene INI duplicates 1034001
        [1505006] = "Second Floor of Crete Maze",  // reached from the first floor's unnamed exit
        [1505007] = "Third Floor of Crete Maze",
    };

    /// <summary>Place (port/island) overrides for groups that hold two islands, and the pirate city.</summary>
    public static string? PlaceOverride(int scene)
    {
        int group = scene / 1000, suffix = scene % 1000;
        if (group == 1508 && suffix >= 10 && suffix < 20) return "Mallorca";
        if (group == 1508) return "Sicily";
        if (group == 1509 && suffix >= 10 && suffix < 20) return "Santa Maria";
        if (group == 1509) return "Faial";
        if (group == 1521) return "Tortue";
        return null;
    }

    /// <summary>Place name aliases (world-map spelling or fan spelling -> scene-name spelling).</summary>
    public static readonly Dictionary<string, string> PlaceAliases = new(StringComparer.OrdinalIgnoreCase)
    {
        ["alexandria"] = "alexander",
        ["limnos"] = "lemnos",
        ["melacca"] = "malacca",
        ["zhigu tianjin"] = "zhigu",
        ["tortue city"] = "tortue",
        ["tortue city pirate city"] = "tortue",
        ["crete pirate cove"] = "crete",
        ["cyprus island"] = "cyprus",
        ["mallorca island"] = "mallorca",
    };

    /// <summary>Wiki ship names (normalised) whose 1.21 namelist spelling differs.</summary>
    public static readonly Dictionary<string, string> ShipNameAliases = new(StringComparer.Ordinal)
    {
        ["zheng he official ship"] = "zheng he offical ship",
    };

    /// <summary>Scenes the server puts players into (no walk-in entrance is generated): 1024005 Athens Prison (the guards
    /// imprison murderers there, PvP rules; switchscene.ini coop.bmp).</summary>
    // 1000002 / 1000004 (WORLD-01): the newbie Birthplace Sea and the practice sea are entered by the tutorial, not from the
    // world map, so no invented entrance rings the West High Seas spawn.
    public static readonly HashSet<int> EnteredByServer = new() { 1024005, 1000002, 1000004 };

    /// <summary>Exits whose text names no scene (instances, caves, island inland paths). Key: (scene, normalized text).</summary>
    public static readonly Dictionary<(int Scene, string Text), int> ExitText = new()
    {
        [(1024005, "prison iron door")] = 1024001,
        [(1032021, "to pyramid top level")] = 1032022,
        [(1058020, "suburb")] = 1058999,
        [(1058020, "go to second floor of imperial mausoleum")] = 1058021,
        [(1058021, "go to first floor of imperial mausoleum")] = 1058020,
        [(1058999, "enter imperial mausoleum")] = 1058020,
        [(1058999, "enter zhigu")] = 1057002,
        [(1058001, "go out of the city")] = 1058999,
        [(1057002, "go out of the city")] = 1058999,
        [(1508001, "mountain cave")] = 1508008,
        [(1508008, "to island inland")] = 1508001,
        [(1508011, "cavern")] = 1508018,
        [(1504999, "hill stockaded village")] = 1504001,
        [(1505002, "hill stockaded village")] = 1505001,
        [(1505999, "double axed labyrinth entrance")] = 1505005,
        [(1505005, "exit")] = 1505999,
        [(1054004, "go to the yard of the tavern")] = 1054007,
        [(1054007, "go to tavern")] = 1054004,
    };

    /// <summary>Exit marks whose name key has no English text (Crete maze levels). Key: (scene, mark index).</summary>
    public static readonly Dictionary<(int Scene, int Mark), int> ExitIndex = new()
    {
        [(1505005, 1)] = 1505006,
        [(1505006, 0)] = 1505007,
        [(1505006, 1)] = 1505005,
        [(1505007, 0)] = 1505006,
    };

    /// <summary>Entrances that have no mark at all; the source point is the source scene's walk-patch centre unless given.</summary>
    public static readonly (int From, int To, string Name)[] HiddenEntrances =
    {
        // The Pyramid: Alexander Suburb -> Pyramid Passage (1F) directly (research sec1_dungeons_and_instances); 1032020
        // ("Alexander Instance 20") has no walk patch, so it hangs off the passage (namelist 'Pyramid Chamber' [low]).
        (1032999, 1032021, "Enter Pyramid"),
        (1032021, 1032020, "Pyramid Chamber"),
        (1048999, 1048020, "Taj Mahal"),
        (1038002, 1038020, "Goree Island Dungeon"),
        (1503001, 1503018, "Madagascar Cave"),
        (1056002, 1056020, "Shogun's Residence"),
        (1040002, 1040999, "Congo Jungle"),
        (1030999, 1030009, "Beirut outskirts"),
        (1018999, 1018008, "Genoa sea cave"),
        (1030999, 1030008, "Beirut sea cave"),
    };

    /// <summary>Ports with a dock but no world-map mark: an ocean entrance is placed next to this mark of another port.</summary>
    public static readonly (string Place, int Ocean, string Near, float Dx, float Dz)[] OceanNeighbours =
    {
        ("Jejudo", 1000003, "Seoul", 40f, 60f),
        ("Ulleung", 1000003, "Seoul", 70f, -20f),
    };

    /// <summary>Ocean-to-ocean passages (no client evidence of the boundary; placed off the nearest ports).</summary>
    public static readonly (int From, string Near, float Dx, float Dz, int To, string ToNear, float Tdx, float Tdz, string Name)[] OceanPassages =
    {
        (1000001, "Cape Town", 0f, 120f, 1000003, "Mozambique", -60f, 80f, "Round the Cape of Good Hope"),
        // WORLD-01 (Soldier96 rc8): no "Birthplace sea" / "Practice waters" passages off Athens. 1000002 is the 0.70 newbie
        // tutorial's own high-seas scene (newplayertask.ini [11], map 1000002.ini mark IDName00006144 "Birthplace") and
        // 1000004 a practice map; no 0.70 file links either to the West High Seas, and the passages put the tutorial
        // harbour (a walled town) on the Athens-Mallorca route. Kept as scenes for a future prologue.
    };

    /// <summary>Role of an NPC map mark (normalized text) -> service definition.</summary>
    public static readonly Dictionary<string, string> RoleOfMark = new(StringComparer.OrdinalIgnoreCase)
    {
        ["bank clerk"] = "Bank Clerk",
        ["bank"] = "Bank Clerk",
        ["moneylender"] = "Bank Clerk",
        ["manage the cashbox"] = "Bank Clerk",
        ["warehouse manager"] = "Warehouse Manager",
        ["bank clerk warehouseman"] = "Bank Clerk & Warehouseman",
        ["skill tutor"] = "Skill Tutor",
        ["guild"] = "Guild Manager",
        ["blacksmith"] = "Blacksmith",
        ["weapon store"] = "Weapon Store",
        ["arm peddlery"] = "Weapon Store",
        ["alchemist"] = "Alchemist",
        ["items store"] = "Items Store",
        ["liquid medicine peddlery"] = "Items Store",
        ["prop merchant"] = "Items Store",
        ["tailor"] = "Tailor",
        ["loricae peddlery"] = "Tailor",
        ["trader"] = "Trader",
        ["blackmarket"] = "Black Market Merchant",
        ["blackmarket merchant"] = "Black Market Merchant",
        ["official"] = "Official",
        ["placeman"] = "Official",
        ["ares warrior alliance master"] = "Ares Warrior Alliance Master",
        ["adventurer alliance master"] = "Adventurer Alliance Master",
        ["master of alliance"] = "Master of Alliance",
        ["merchant guild master"] = "Merchant Guild Master",
        ["docker"] = "Docker",
        ["shipyard boss"] = "Shipyard Boss",
        ["priest"] = "Priest",
        ["missionary"] = "Missionary",
    };

    public static readonly HashSet<string> Buildings = new(StringComparer.OrdinalIgnoreCase) { "tavern", "church", "mosque" };

    public static readonly HashSet<string> Areas = new(StringComparer.OrdinalIgnoreCase)
        { "agricultural district", "mining district", "timber felling district" };

    /// <summary>Ports the 2007 FAQ calls newbie cities (sub-skill tutors stop at level 3).</summary>
    public static readonly HashSet<string> NewbiePlaces = new(StringComparer.OrdinalIgnoreCase)
        { "Athens", "Alexander", "Beirut", "Istanbul", "Tripoli" };

    /// <summary>Highest stunt level a city's skill tutor teaches (research sec3_skills: VKen85 Feb 2007 + Tristan cities-info
    /// [high]); ports the research does not list keep 10 [low].</summary>
    public static int TutorStuntCap(string place) => place switch
    {
        "Athens" or "Alexander" or "Beirut" or "Istanbul" => 3,
        "Tripoli" or "Venice" or "Genoa" or "Barcelona" or "Algiers" => 5,
        "Seville" or "London" or "Hamburg" or "Oslo" or "Stockholm" or "Reykjavik" or "Madeira" or "Las Palmas" => 7,
        "Aden" or "Quanzhou" => 8,
        "Nagasaki" or "Edo" => 9,
        _ => 10,
    };

    /// <summary>Monster level band per place (server-only; derived from the FAQ's ascending-strength lists and region).</summary>
    public static int Tier(string place) => place switch
    {
        "Athens" or "Alexander" or "Beirut" or "Istanbul" or "Tripoli" => 0,
        "Genoa" or "Venice" or "Barcelona" or "Algiers" or "Seville" or "Lisbon" or "Las Palmas" or "Madeira" or "Cape Town" or "Bombay" => 2,
        "Hamburg" or "London" or "Oslo" or "Stockholm" or "Reykjavik" or "Crete" or "Corsica" or "Semarang" or "Basra" or "Mogadishu" => 4,
        "Edo" or "Zhigu" or "Beijing" or "Tortue" or "Luanda" => 6,
        // 0.70 New World: supply stations and cities trading level 2-12 goods (fandom trade goods: Picea 11, Emerald 12) [server band].
        "Seward" or "Cruz" or "Salinas" or "Magellan Supply Station" or "San Francisco" or "San Diego" => 6,
        _ => 5,
    };

    /// <summary>Creature names the client string table lacks (its MODELNAME key is an "Other_" key with only a GBK comment).
    /// Source: hand-made data/game/monsters.json where it names the model, else a translation of the GBK comment.</summary>
    public static readonly Dictionary<int, string> CreatureNames = new()
    {
        [3300023] = "Carriage", [3300025] = "Snake Charmer's Snake", [3300026] = "Reindeer", [3300028] = "Wild Wolf",
        [3300030] = "Goat", [3300034] = "Jackal", [3300035] = "Ghost Tiger", [3300041] = "Magic Lamp Giant",
        [3300042] = "Goblin Spearman", [3300043] = "Mad Blacksmith", [33000431] = "Mad Blacksmith", [3300044] = "Depressed Poet",
        [3300045] = "Greedy Merchant", [3300047] = "Tomb Raider", [3300048] = "Evil Alchemist", [3300049] = "Scarecrow",
        [3300058] = "Coyote", [3320205] = "Red Fox", [3320706] = "Calf", [3320801] = "Bellwether", [3321201] = "Hare",
        [3321301] = "Grizzly Bear", [3321501] = "Elephant", [3322001] = "Black Widow", [3322004] = "Black Spider",
        [3322005] = "Black Spider", [3322802] = "Crab", [3323001] = "Turtle", [3323501] = "Killer Bee", [3323601] = "Bat",
        [3323701] = "Toad", [3323702] = "Poison Toad", [3323703] = "Poison Frog", [3323704] = "Small Toad",
        [3323705] = "Yellow Toad", [3323706] = "Green Frog", [3324001] = "Hedgehog", [3324010] = "Tomb Guardian",
        [3324011] = "Tomb General", [3322401] = "Dragon Lizard", [3324007] = "Ghost of a Believer",
        // Humanoid enemy models without a client name; chosen for fan-listed enemies (low confidence).
        [3324012] = "Viking", [3324015] = "Viking Lord", [3324016] = "Pirate", [3324018] = "Pirate Swordsman",
        [3324019] = "Pirate Saberer", [3324020] = "Pirate King", [3324022] = "Goblin Dart Thrower",
        [3324025] = "Goblin Poison Dart Thrower", [3324028] = "Wind Samurai", [3324031] = "Mountain Samurai",
        [3324032] = "Demon Samurai", [3324013] = "Fox Spirit", [3324014] = "Black Fox Spirit", [3324017] = "Fox Devil",
        [3324024] = "Original Fox Spirit",
    };

    /// <summary>Fan enemy name (normalized) -> creature model.</summary>
    public static readonly Dictionary<string, int> EnemyModels = new(StringComparer.OrdinalIgnoreCase)
    {
        ["crab"] = 3322802, ["crabs"] = 3322802, ["turtle"] = 3323001, ["hedgehog"] = 3324001, ["pheasant"] = 3323901,
        ["red fox"] = 3320205, ["goat"] = 3300030, ["ballwether"] = 3320801, ["bellwether"] = 3320801, ["reindeer"] = 3300026,
        ["hare"] = 3321201, ["wild wolf"] = 3300028, ["jackal"] = 3300034, ["coyote"] = 3300058, ["wolf lord"] = 3300033,
        ["wild boar"] = 3300027, ["grizzly bear"] = 3321301, ["toad"] = 3323701, ["killer bee"] = 3323501,
        ["dragon lizard"] = 3322401, ["depressed poet"] = 3300044, ["mad blacksmith"] = 3300043, ["greedy merchant"] = 3300045,
        ["evil alchemist"] = 3300048, ["tomb raider"] = 3300047, ["tomb raiders"] = 3300047, ["viking"] = 3324012,
        ["viking lord"] = 3324015, ["pirate"] = 3324016, ["pirate swordsman"] = 3324018, ["pirate saberer"] = 3324019,
        ["pirate king"] = 3324020, ["goblin spearman"] = 3300042, ["goblin dart thrower"] = 3324022,
        ["goblin poison dart thrower"] = 3324025, ["wind samurai"] = 3324028, ["mountain samurai"] = 3324031,
        ["demon samurai"] = 3324032, ["fox spirit"] = 3324013, ["black fox spirit"] = 3324014, ["fox devil"] = 3324017,
        ["original fox spirit"] = 3324024,
    };

    /// <summary>Creatures that never attack first (small animals; hand-made Athens monsters are all passive).</summary>
    public static readonly HashSet<int> Passive = new()
        { 3322802, 3323001, 3324001, 3323901, 3320205, 3300030, 3320801, 3300026, 3321201, 3300049, 3320706, 3323704, 3323705, 3323706 };

    /// <summary>Where a fan port's land enemies live when the port has no suburb.</summary>
    public static readonly Dictionary<string, int> EnemyScene = new(StringComparer.OrdinalIgnoreCase)
    {
        ["Edo"] = 1056020, ["Zhigu"] = 1058999, ["Beijing"] = 1058999, ["Crete"] = 1505999,
    };

    /// <summary>Instance/cave populations (models seen in the client's 33240xx/332xxxx creature families; low confidence).</summary>
    public static readonly (int Scene, int Model, int Count, bool Boss)[] InstanceSpawns =
    {
        (1032020, 3324004, 4, false), (1032021, 3324007, 5, false), (1032021, 3324004, 3, false), (1032022, 3324003, 1, true), (1032022, 3324008, 2, false),
        (1048020, 3324009, 4, false), (1048020, 3324002, 1, true),
        (1038020, 3323601, 4, false), (1038020, 3324010, 3, false),
        (1503018, 3322001, 4, false), (1503018, 3323601, 4, false),
        (1508008, 3323601, 4, false), (1508008, 3322004, 4, false),
        (1508018, 3323601, 4, false), (1508018, 3322005, 4, false),
        (1505005, 3324005, 5, false), (1505006, 3324005, 4, false), (1505006, 3324006, 3, false), (1505007, 3324006, 1, true),
        (1058020, 3324010, 5, false), (1058021, 3324010, 3, false), (1058021, 3324011, 1, true),
        (1040999, 3321501, 3, false), (1040999, 3323801, 4, false), (1040999, 3300035, 2, false), (1040999, 3322401, 3, false),
    };
}
