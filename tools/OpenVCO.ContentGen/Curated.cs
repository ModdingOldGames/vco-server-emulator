using System.Numerics;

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

    /// <summary>Trade goods the 2007 FAQ (gamefaqs-vken85) spells unlike the client: Beirut Tomatoes and Jewellery, Genoa Jewellery,
    /// Malacca Mariuana, Seoul Kimichi, Edo and Nagasaki Kimino. Until 2026-12-25 the four traders lacked them for that reason alone; BBO sells them there too.</summary>
    public static readonly Dictionary<string, string> GoodsAliases = new(StringComparer.OrdinalIgnoreCase)
    {
        ["Tomatoes"] = "Tomato",
        ["Jewellery"] = "Jewelry",
        ["Mariuana"] = "Marijuana",
        ["Kimichi"] = "Kimchi",
        ["Kimino"] = "Kimono", // Edo and Nagasaki, 256; ours was 194, a guess (owner's decision 2026-12-25)
    };

    /// <summary>
    /// Trade goods no 2007 list prices: until 2026-12-25 we guessed them from their level (194 to 390). They cost what BBO's traders ask
    /// (checkpoint 20261225T0655Z, shelf price; owner's decision 2026-12-25). The goods with a 2007 price keep it.
    /// </summary>
    public static readonly Dictionary<string, int> BboGoodsPrices = new(StringComparer.Ordinal)
    {
        ["IDName00003503"] = 416, // Pendant Lamp, was 194
        ["IDName00003449"] = 246, // Western Medical Liquor, was 198
        ["IDName00003451"] = 248, // Marijuana, was 198
        ["IDName00003467"] = 211, // Velvet, was 198
        ["IDName00003468"] = 247, // Hide, was 198
        ["IDName00003474"] = 141, // Tobacco, was 198
        ["IDName00003484"] = 248, // Snake Gall, was 198
        ["IDName00000271"] = 226, // Ginseng, was 300
        ["IDName00002789"] = 340, // Tulip, was 300
        ["IDName00003466"] = 377, // Bronzeware, was 300
        ["IDName00003480"] = 377, // Pilose Antler, was 300
        ["IDName00003481"] = 302, // Bear's Gallbladder, was 300
        ["IDName00003495"] = 491, // Ivory Carving, was 300
        ["IDName00003497"] = 490, // Antler Decoration, was 300
        ["IDName00003498"] = 566, // Sculpture, was 300
        ["IDName00000274"] = 277, // Pure White Lotus, was 345
        ["IDName00003499"] = 514, // Sword Ornaments, was 345
        ["IDName00003509"] = 791, // Amber, was 345
        ["IDName00003470"] = 610, // Goldware, was 390
    };

    /// <summary>
    /// Prices of the 2007 FAQ read as a slip: its Aden row gives Coffee 421, the price it gives for Cabinet in Mogadishu, Muscat and
    /// Stockholm, while Coffee is 128 in its two other ports with a price (Cape Town, Luanda) and 128 on the BBO live shelf in Aden.
    /// </summary>
    public static readonly Dictionary<(string Port, string Good), int> FaqPriceSlips = new()
    {
        [("Aden", "Coffee")] = 128,
    };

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

    /// <summary>
    /// Hull of each player ship type (namelist key -> 0.70 hull), for the types data/game/ships.json does not set; ships.json
    /// wins. No 0.70 file pairs a ship type with a hull. The BBO server does: its rebuild offers (view 28) and fleet list (view
    /// 11) carry each ship's ShipType key with its Model, read from the research capture (BBO-DeepResearch research.sqlite,
    /// item_observations, 2026-12-20); BBO's hull meshes, shipinfo.ini sections and pictures for 2011001-2011045 are the same
    /// files as 0.70's (SHIP-12, 2026-12-25; owner: "if bbo says its correct its correct"). The nine level 7-9 types BBO did not
    /// show there were recorded later from its shipyard offers (page 28, sessions 812-819, BBO-DeepResearch
    /// export/shipyard-models). Existing ships follow through ShipHullMigration (server).
    /// </summary>
    public static readonly Dictionary<string, (int Model, string Source)> ShipHulls = new(StringComparer.Ordinal)
    {
        ["IDName00004726"] = (2011006, "BBO server, rebuild offers (view 28): ShipType IDName00004726 on Model 2011006 (research.sqlite item_observations) [high]"),
        ["IDName00004738"] = (2011002, "BBO server, rebuild offers (view 28): ShipType IDName00004738 on Model 2011002 (research.sqlite item_observations) [high]"),
        ["IDName00004727"] = (2011019, "BBO server, rebuild offers (view 28): ShipType IDName00004727 on Model 2011019 (research.sqlite item_observations) [high]"),
        ["IDName00004718"] = (2011029, "BBO server, rebuild offers (view 28): ShipType IDName00004718 on Model 2011029 (research.sqlite item_observations) [high]"),
        ["IDName00004739"] = (2011026, "BBO server, rebuild offers (view 28): ShipType IDName00004739 on Model 2011026 (research.sqlite item_observations) [high]"),
        ["IDName00004728"] = (2011020, "BBO server, rebuild offers (view 28): ShipType IDName00004728 on Model 2011020 (research.sqlite item_observations) [high]"),
        ["IDName00004740"] = (2011008, "BBO server, rebuild offers (view 28): ShipType IDName00004740 on Model 2011008 (research.sqlite item_observations) [high]"),
        ["IDName00004729"] = (2011035, "BBO server, rebuild offers (view 28): ShipType IDName00004729 on Model 2011035 (research.sqlite item_observations) [high]"),
        ["IDName00004720"] = (2011005, "BBO server, rebuild offers (view 28): ShipType IDName00004720 on Model 2011005 (research.sqlite item_observations) [high]"),
        ["IDName00004741"] = (2011014, "BBO server, rebuild offers (view 28): ShipType IDName00004741 on Model 2011014 (research.sqlite item_observations) [high]"),
        ["IDName00004730"] = (2011015, "BBO server, rebuild offers (view 28): ShipType IDName00004730 on Model 2011015 (research.sqlite item_observations) [high]"),
        ["IDName00004721"] = (2011036, "BBO server, shipyard page 28 offers, sessions 812-819 (BBO-DeepResearch export/shipyard-models models.csv): IDName00004721 on Model 2011036 [high]"),
        ["IDName00004742"] = (2011021, "BBO server, shipyard page 28 offers, sessions 812-819 (BBO-DeepResearch export/shipyard-models models.csv): IDName00004742 on Model 2011021 [high]"),
        ["IDName00004731"] = (2011007, "BBO server, shipyard page 28 offers, sessions 812-819 (BBO-DeepResearch export/shipyard-models models.csv): IDName00004731 on Model 2011007 [high]"),
        ["IDName00004722"] = (2011010, "BBO server, shipyard page 28 offers, sessions 812-819 (BBO-DeepResearch export/shipyard-models models.csv): IDName00004722 on Model 2011010 [high]"),
        ["IDName00004743"] = (2011030, "BBO server, shipyard page 28 offers, sessions 812-819 (BBO-DeepResearch export/shipyard-models models.csv): IDName00004743 on Model 2011030 [high]"),
        ["IDName00004732"] = (2011003, "BBO server, shipyard page 28 offers, sessions 812-819 (BBO-DeepResearch export/shipyard-models models.csv): IDName00004732 on Model 2011003 [high]"),
        ["IDName00004723"] = (2011009, "BBO server, shipyard page 28 offers, sessions 812-819 (BBO-DeepResearch export/shipyard-models models.csv): IDName00004723 on Model 2011009 [high]"),
        ["IDName00004744"] = (2011027, "BBO server, shipyard page 28 offers, sessions 812-819 (BBO-DeepResearch export/shipyard-models models.csv): IDName00004744 on Model 2011027 [high]"),
        ["IDName00004734"] = (2011023, "BBO server, shipyard page 28 offers, sessions 812-819 (BBO-DeepResearch export/shipyard-models models.csv): IDName00004734 on Model 2011023 [high]"),
        ["IDName00004724"] = (2011016, "BBO server, own fleet (view 11): ShipType IDName00004724 on Model 2011016 (research.sqlite item_observations) [high]"),
        ["IDName00004745"] = (2011031, "BBO server, own fleet (view 11): ShipType IDName00004745 on Model 2011031 (research.sqlite item_observations) [high]"),
        ["IDName00004735"] = (2011024, "BBO server, own fleet (view 11): ShipType IDName00004735 on Model 2011024 (research.sqlite item_observations) [high]"),
    };

    /// <summary>Sail cloth a ship type comes with from the yard (S/SailTex; 0.70 TEXTURES/object/sails), when not the plain
    /// 2900000: the BBO server's shipyard offers give the two Zheng He ships and the turtle ship 2920000 (export/shipyard-models
    /// models.csv sail_texture, sessions 812-819) [high].</summary>
    public static readonly Dictionary<string, int> ShipSailCloths = new(StringComparer.Ordinal)
    {
        ["IDName00004723"] = 2920000,
        ["IDName00004745"] = 2920000,
        ["IDName00004735"] = 2920000,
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
        // The marks name the floor one comes from: the second-floor mark (114, 146) is the stair back to the first floor, the
        // third-floor mark (-201, -227) the stair up. BBO's stairs are on the same two spots (docs/research/bbo-deep/quests.md);
        // until 2026-12-25 the two were swapped.
        [(1505006, 0)] = 1505005,
        [(1505006, 1)] = 1505007,
        [(1505007, 0)] = 1505006,
    };

    /// <summary>Entrances that have no mark at all; the source point is the source scene's walk-patch centre unless given.</summary>
    public static readonly (int From, int To, string Name)[] HiddenEntrances =
    {
        // The Pyramid: Alexander Suburb -> Pyramid Passage (1F) directly (research sec1_dungeons_and_instances); 1032020
        // ("Alexander Instance 20") has no walk patch, so it hangs off the passage (namelist 'Pyramid Chamber' [low]).
        // No client ever had a model for it: its doors are made for the sake of the numbers and go again (DropInventedDoors).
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

    /// <summary>Articles data/game/items.json names only for their shop price: sapphire, olivine and obsidian, sold by the Jeweler of
    /// Tortue. They stay articles of this generator. Taken for hand-made ones they lost their kind and their drops, and the tasks
    /// 78, 121, 130 and 132 their giver.</summary>
    public static readonly HashSet<string> PricedByHandOnly = ["IDName_CJ002053", "IDName_CJ002054", "IDName_CJ002055"];

    /// <summary>The only maps that get a door of our making where the client marks none (Generator.Links.cs): the Tripoli cave of the
    /// companies' stories and the six parts of Hurricane Island. Any other map without an entrance is only reported
    /// [coordinator 2027-01-01].</summary>
    public static readonly HashSet<int> OurEntrances = [1033008, 1601020, 1601021, 1601022, 1601023, 1601024, 1601025];

    /// <summary>Gates that belong together where two scenes are joined by several and the 0.70 files give them no names. Algiers: the
    /// BBO server sent people from the city's west gate to the port's west gate and from the east gate to the east gate, both ways
    /// (13 walks, positions 0 s after the change, docs/research/bbo-exits.csv). Istanbul: city and port are drawn in one frame,
    /// the gates have the same coordinates on both sides; two BBO walks agree.</summary>
    public static readonly (int A, Vector2 AtA, int B, Vector2 AtB)[] GatePairs =
    {
        (1034001, new(109, 20), 1034002, new(-34, -62)),
        (1034001, new(35, 35), 1034002, new(-116, -19)),
        (1026001, new(-32, 68), 1026002, new(-33, 69)),
        (1026001, new(-59, 101), 1026002, new(-59, 78)),
        (1026001, new(-3.7f, 20.2f), 1026002, new(-4, 25)),
    };

    /// <summary>A wide border with several 0.70 pins in a row: the one the BBO server's own exit stands on (docs/research/bbo-exits.csv).</summary>
    public static readonly Dictionary<(int From, int To), Vector2> WideGates = new() { [(1051999, 1051002)] = new(-51.76f, -430.01f) };

    /// <summary>Where a traveller stands who would otherwise arrive in a bush, a stall, a wall or a door, or with one between him and the gate
    /// he came out of: open ground close by, from the visible geometry (ArrivalViewTests with OPENVCO_ARRIVALS=1). [estimated;
    /// Semarang Suburb as near as 12 m allow to where the BBO server set people down, (-27.4, -432.8), docs/research/bbo-exits.csv]</summary>
    public static readonly Dictionary<(int From, int To), Vector2> ArrivalSpots = new()
    {
        [(1001002, 1001001)] = new(-20.4f, -10.1f),
        [(1001001, 1001002)] = new(-6.5f, -184f),
        [(1011999, 1011001)] = new(-22.9f, 26.6f),
        [(1016006, 1016001)] = new(139.5f, 24f),
        [(1032999, 1032021)] = new(-60.7f, -89.1f),
        [(1034003, 1034002)] = new(-55.6f, -187.8f),
        [(1037004, 1037001)] = new(-5.8f, 6.6f),
        [(1039004, 1039002)] = new(17.8f, -11.5f),
        [(1050004, 1050002)] = new(-4.2f, -11.1f),
        [(1051002, 1051999)] = new(-37.5f, -434.1f),
        [(1054007, 1054001)] = new(198f, -348.8f),
        [(1054001, 1054004)] = new(55.6f, -30.7f),
        [(1505006, 1505007)] = new(-123f, 167.5f),
        [(1508008, 1508001)] = new(-477.4f, 747f),
        [(1508011, 1508018)] = new(-178.1f, 67.6f),
        [(1000001, 1601002)] = new(11f, -152.2f),
        [(1601021, 1601002)] = new(3.1f, -140.9f),
        [(1601002, 1601022)] = new(73.2f, -54.4f),
        [(1601002, 1601023)] = new(-12.8f, 68f),
        [(1601002, 1601025)] = new(25.8f, -18.4f),
        [(1602103, 1602104)] = new(8.7f, -13.9f),
        // in the light of a door that opens on a click, or face to face with the Warehouse Manager (Nagasaki)
        [(1033008, 1033999)] = new(-191.4f, -62.6f),
        [(1055004, 1055002)] = new(-5.5f, -15f),
        [(1000001, 1521001)] = new(-188.5f, 23.9f),
        [(1601020, 1601002)] = new(9f, -144.8f),
        [(1601022, 1601002)] = new(-2.4f, -142.3f),
        [(1601023, 1601002)] = new(-6.1f, -145.8f),
        [(1601024, 1601002)] = new(-8.5f, -151.4f),
        [(1601025, 1601002)] = new(-0.4f, -157f),
        [(1000003, 1603004)] = new(-130.9f, 58.7f),
        [(1000003, 1603012)] = new(-66.6f, -22.4f),
    };

    /// <summary>Gates the 0.70 world chart pins, the town map leaves out and the other side leads to: Istanbul City's southern gate
    /// to the port (the port marks its own end, the city's did not lead back).</summary>
    public static readonly (int From, int To)[] PinnedGates = { (1026001, 1026002) };

    /// <summary>Exits the 0.70 files place nowhere (no town-map mark, no world pin): their spots are our estimates. The generator
    /// stops at one that is not named here (Generator.ExitPins070.cs), so none falls back to the middle of a map unseen.</summary>
    public static readonly HashSet<(int From, int To)> ExitsWithoutPlace = new()
    {
        (1603002, 1000003), // Set sail
        (1601002, 1000001), // Set sail
        (1603004, 1000003), // Set sail
        (1603003, 1000003), // Set sail
        (1603012, 1000003), // Set sail
        (1603011, 1000003), // Set sail
        (1603001, 1000003), // Set sail
        (1521001, 1000001), // Set sail
        (1059001, 1000003), // Set sail
        (1060001, 1000003), // Set sail
        (1038002, 1038020), // Goree Island Dungeon
        (1040002, 1040999), // Congo Jungle
        (1030999, 1030009), // Beirut outskirts
        (1018999, 1018008), // Genoa sea cave
        (1030999, 1030008), // Beirut sea cave
        (1054004, 1054001), // To Seoul Port
        (1054001, 1054007), // To Seoul Tavern Yard
        (1508018, 1508011), // To Mallorca Inland
        (1602104, 1602103), // To Lost World
        (1602102, 1602104), // To Grave City
        (1603002, 1602104), // To Grave City
        (1040999, 1040002), // To Luanda Port
        (1030009, 1030999), // To Beirut Suburb
        (1018008, 1018999), // To Genoa Suburb
        (1030008, 1030999), // To Beirut Suburb
        (1033999, 1033008), // To Tripoli Cave
        (1601002, 1601020), // To Hurricane Island Beach
        (1601002, 1601021), // To Hurricane island lizard cave
        (1601002, 1601022), // To Cliff valley
        (1601002, 1601023), // To Ancient grave
        (1601002, 1601024), // To Giant Ship of Hurricane Island
        (1601002, 1601025), // To Secret Cave of Hurricane Island
        (1033008, 1033999), // To Tripoli Suburb
        (1601020, 1601002), // To Hurricane Island Beach
        (1601021, 1601002), // To Hurricane Island Beach
        (1601022, 1601002), // To Hurricane Island Beach
        (1601023, 1601002), // To Hurricane Island Beach
        (1601024, 1601002), // To Hurricane Island Beach
        (1601025, 1601002), // To Hurricane Island Beach
        (1000001, 1601002), // To Hurricane
        (1701003, 1024002), // To Athens Port
        (1702003, 1024002), // To Athens Port
        (1703003, 1024002), // To Athens Port
        (1704003, 1024002), // To Athens Port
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
