namespace VoyageCentury.Core.Data;

/// <summary>A 0.70 figurehead (Suspend.ini Other_000010511: "By installing Figurehead, you can improve the Ship Attributes").
/// Price: the 52pk "value" column / 10 (BBO live: Fire Dolphin sells for 3,784 where 52pk lists 37,836; the stats match)
/// [bbo-live for level 2; the other levels scaled alike, estimate].</summary>
public sealed record FigureheadRow(string Element, int Level, int Weight, int Cannons, int Load, int Hull, int Sail, int Sailors,
    int BurnResist, int SmokeResist, int StormResist, int UpgradeExp, int Price);

/// <summary>A 0.70 ship armour (Ship Property cell 1, S/ArmArmor). Family 0 Ship Armour, 1 Cannonproof, 2 Sail Shield, 3 Ram Proof.</summary>
public sealed record ShipArmourRow(int Family, int Level, int Hull, int Sail, int Ram, int Durability, int Price);

/// <summary>
/// Stat tables of the 0.70 figureheads and ship armour, shared by the server (Data/ShipFittings.cs) and ContentGen
/// (Generator.ShipFittings070.cs, linked source). Keys are the 0.70 namelist's (UI/lang/china/mapped/namelist.idres):
/// Fire / Wind / Water Swordfish .. Neptune Figurehead = IDName00003992 / 4012 / 4032 + 2 x (level - 1) (each preceded by its
/// "... Drawing"); Ship Armour / Cannonproof / Sail Shield / Ram Proof = IDName00004052 / 4072 / 4112 / 4192 + 2 x (level - 1).
/// Numbers: data/game/research-070/items/ship_equipment_tables.csv. Figureheads: 52pk international-version data pages
/// 111405 / 111410 [medium] (BBO live Fire Dolphin tooltip: identical, plus "Possible upgrade failure number 5"); 0.70 has no
/// Griffon / Pegasus / Flame / Highwind figureheads (not in its namelist). Armour: WikiHouse ShipItem/Armour (IGG English,
/// 2007-05-16) = hhsj.52pk 111414 [high]; BBO live Shipyard Boss tooltips of Ship Armour Lv 1/2/7/8 identical [BBO].
/// The namelist's Defense / Fireproof / Smokeproof / Light Reflective armour families have no stats in any source, no
/// icon (130301-130340 = 4 x 10) and no model (armor241-244 x 10): they are not built [0.70 client].
/// </summary>
public static class ShipFittingTables
{
    public const int FireFigureheadKey = 3992, WindFigureheadKey = 4012, WaterFigureheadKey = 4032;
    public static readonly int[] ArmourFamilyKey = [4052, 4072, 4112, 4192];
    public static readonly string[] ArmourFamilyName = ["Ship Armour", "Cannonproof", "Sail Shield", "Ram Proof"];

    /// <summary>Possible upgrade failures shown on a figurehead (BBO live tooltip: 5) [BBO].</summary>
    public const int FigureheadUpgradeFailures = 5;

    public static readonly FigureheadRow[] Figureheads =
    [
        new("Fire", 1, 20, 2, 0, 19, 44, 2, 7, 10, 7, 75537, 404),  // Swordfish
        new("Fire", 2, 40, 2, 0, 80, 90, 7, 8, 12, 10, 147212, 3784),  // Dolphin
        new("Fire", 3, 60, 4, 0, 155, 147, 12, 10, 14, 14, 220511, 15261),  // Sea Horse
        new("Fire", 4, 80, 6, 18, 276, 237, 19, 11, 16, 18, 293872, 38192),  // Lion
        new("Fire", 5, 100, 6, 34, 388, 321, 24, 13, 18, 21, 367257, 73806),  // Beluga
        new("Fire", 6, 120, 8, 63, 594, 476, 34, 14, 20, 23, 437271, 120643),  // Falcon
        new("Fire", 7, 140, 10, 112, 963, 752, 50, 17, 24, 27, 500916, 175898),  // Mermaid
        new("Fire", 8, 155, 14, 166, 1446, 1115, 68, 20, 28, 30, 561720, 237635),  // Angel
        new("Fire", 9, 175, 18, 231, 2115, 1616, 88, 22, 32, 35, 620238, 299775),  // Titan
        new("Fire", 10, 195, 22, 270, 3005, 2284, 93, 25, 36, 38, 676596, 361023),  // Neptune
        new("Wind", 1, 20, 0, 0, 2, 52, 5, 10, 7, 10, 75537, 404),  // Swordfish
        new("Wind", 2, 40, 0, 0, 53, 103, 11, 12, 8, 15, 147212, 3784),  // Dolphin
        new("Wind", 3, 60, 2, 0, 116, 166, 18, 14, 10, 20, 220511, 15261),  // Sea Horse
        new("Wind", 4, 80, 2, 14, 217, 267, 27, 16, 11, 25, 293872, 38192),  // Lion
        new("Wind", 5, 100, 4, 30, 310, 360, 34, 18, 13, 30, 367257, 73806),  // Beluga
        new("Wind", 6, 120, 4, 60, 482, 532, 47, 20, 14, 33, 437271, 120643),  // Falcon
        new("Wind", 7, 140, 8, 108, 789, 839, 68, 24, 17, 38, 500916, 175898),  // Mermaid
        new("Wind", 8, 155, 8, 162, 1192, 1242, 92, 28, 20, 43, 561720, 237635),  // Angel
        new("Wind", 9, 175, 12, 225, 1749, 1799, 119, 32, 22, 50, 620238, 299775),  // Titan
        new("Wind", 10, 195, 16, 250, 2491, 2541, 126, 36, 25, 55, 676596, 361023),  // Neptune
        new("Water", 1, 20, 0, 51, 68, 19, 0, 5, 5, 5, 75537, 404),  // Swordfish
        new("Water", 2, 40, 0, 123, 160, 50, 2, 6, 6, 8, 147212, 3784),  // Dolphin
        new("Water", 3, 60, 0, 188, 273, 88, 5, 7, 7, 10, 220511, 15261),  // Sea Horse
        new("Water", 4, 80, 2, 247, 454, 148, 9, 8, 8, 13, 293872, 38192),  // Lion
        new("Water", 5, 100, 2, 296, 622, 204, 12, 9, 9, 15, 367257, 73806),  // Beluga
        new("Water", 6, 120, 2, 340, 931, 307, 18, 10, 10, 17, 437271, 120643),  // Falcon
        new("Water", 7, 140, 2, 378, 1484, 491, 28, 12, 12, 19, 500916, 175898),  // Mermaid
        new("Water", 8, 155, 4, 409, 2209, 733, 38, 14, 14, 22, 561720, 237635),  // Angel
        new("Water", 9, 175, 6, 432, 3212, 1067, 50, 16, 16, 25, 620238, 299775),  // Titan
        new("Water", 10, 195, 8, 463, 4548, 1513, 54, 18, 18, 28, 676596, 361023),  // Neptune
    ];

    public static readonly ShipArmourRow[] Armours =
    [
        new(0, 1, 6, 5, 0, 1385, 1300),  // Ship Armour
        new(0, 2, 10, 8, 0, 1980, 12500),  // Light Ship Armor
        new(0, 3, 15, 12, 0, 2715, 51000),  // Enhanced Ship Armor
        new(0, 4, 22, 18, 0, 3900, 127000),  // Thickened Ship Armor
        new(0, 5, 29, 23, 0, 4985, 245000),  // Reinforced Ship Armor
        new(0, 6, 42, 34, 0, 6700, 400000),  // Iron Ship Armor
        new(0, 7, 65, 52, 0, 10600, 585000),  // Alloy Ship Armor
        new(0, 8, 95, 76, 0, 15300, 800000),  // Heavy Ship Armor
        new(0, 9, 137, 110, 0, 21800, 1000000),  // Steel Ship Armor
        new(0, 10, 193, 154, 0, 30500, 1200000),  // Golden Ship Armor
        new(1, 1, 9, 2, 0, 1385, 1300),  // Cannonproof Armor
        new(1, 2, 15, 4, 0, 1980, 12500),  // Light Cannonproof Shield
        new(1, 3, 22, 6, 0, 2715, 51000),  // Enhanced Cannonproof Shield
        new(1, 4, 33, 9, 0, 3900, 127000),  // Thickened Cannonproof Shield
        new(1, 5, 44, 12, 0, 4985, 245000),  // Reinforced Cannonproof Shield
        new(1, 6, 63, 17, 0, 6700, 400000),  // Iron Cannonproof Shield
        new(1, 7, 98, 26, 0, 10600, 585000),  // Alloy Cannonproof Shield
        new(1, 8, 143, 38, 0, 15300, 800000),  // Heavy Cannonproof Shield
        new(1, 9, 206, 55, 0, 21800, 1000000),  // Steel Cannonproof Shield
        new(1, 10, 289, 77, 0, 30500, 1200000),  // Golden Cannonproof Shield
        new(2, 1, 3, 7, 0, 1385, 1300),  // Sail Shield
        new(2, 2, 5, 12, 0, 1980, 12500),  // Light Sail Shield
        new(2, 3, 7, 18, 0, 2715, 51000),  // Enhanced Sail Shield
        new(2, 4, 11, 27, 0, 3900, 127000),  // Thickened Sail Shield
        new(2, 5, 15, 35, 0, 4985, 245000),  // Reinforced Sail Shield
        new(2, 6, 21, 51, 0, 6700, 400000),  // Iron Sail Shield
        new(2, 7, 33, 78, 0, 10600, 585000),  // Alloy Sail Shield
        new(2, 8, 48, 114, 0, 15300, 800000),  // Heavy Sail Shield
        new(2, 9, 69, 165, 0, 21800, 1000000),  // Steel Sail Shield
        new(2, 10, 96, 231, 0, 30500, 1200000),  // Golden Sail Shield
        new(3, 1, 3, 0, 20, 555, 1300),  // Ram Proof Shield
        new(3, 2, 5, 0, 24, 870, 12500),  // Light Ram Proof Shield
        new(3, 3, 7, 0, 28, 1300, 51000),  // Enhanced Ram Proof Shield
        new(3, 4, 11, 0, 32, 2025, 127000),  // Thickened Ram Proof Shield
        new(3, 5, 15, 0, 36, 2790, 245000),  // Reinforced Ram Proof Shield
        new(3, 6, 21, 0, 40, 4200, 400000),  // Iron Ram Proof Shield
        new(3, 7, 33, 0, 44, 6800, 585000),  // Alloy Ram Proof Shield
        new(3, 8, 48, 0, 48, 10400, 800000),  // Heavy Ram Proof Shield
        new(3, 9, 69, 0, 52, 16150, 1000000),  // Steel Ram Proof Shield
        new(3, 10, 96, 0, 56, 24400, 1200000),  // Golden Ram Proof Shield
    ];

    /// <summary>Figurehead icons 190621-190632 show swordfish, dolphin, sea horse, lion, beluga, falcon, griffon, mermaid,
    /// pegasus, angel, titan, Neptune (the 52pk order of all twelve animals); the three elements share them [estimate].</summary>
    private static readonly int[] FigureheadIcon = [190621, 190622, 190623, 190624, 190625, 190626, 190628, 190630, 190631, 190632];

    public static string FigureheadKey(FigureheadRow row)
        => "IDName0000" + ((row.Element switch { "Fire" => FireFigureheadKey, "Wind" => WindFigureheadKey, _ => WaterFigureheadKey }) + 2 * (row.Level - 1));

    public static string ArmourKey(ShipArmourRow row) => "IDName0000" + (ArmourFamilyKey[row.Family] + 2 * (row.Level - 1));

    public static int FigureheadPhoto(FigureheadRow row) => FigureheadIcon[Math.Clamp(row.Level - 1, 0, 9)];

    /// <summary>Armour icons 130301-130340: ten per family in the namelist's family order [estimate].</summary>
    public static int ArmourPhoto(ShipArmourRow row) => 130301 + 10 * row.Family + Math.Clamp(row.Level - 1, 0, 9);

    /// <summary>The figurehead model (ini/objects/statuary/2330001-2330016.ini): level L shows 2330000 + L [estimate].</summary>
    public static int FigureheadModel(FigureheadRow row) => 2330000 + Math.Clamp(row.Level, 1, 16);

    /// <summary>The armour plates (MODELS/object/armor/armor2410001-2440010.gm, four families x ten) [estimate: family order].</summary>
    public static int ArmourModel(ShipArmourRow row) => 2410000 + 10000 * row.Family + Math.Clamp(row.Level, 1, 10);

    /// <summary>Item properties in the 0.70 tooltip names (suspend_goods.ini [common]: AddShipMaxHP, AddSailHP, AddShipLoad,
    /// AddMaxSailor, AddMaxCannon, BurntResist, FogEffectResist, Stormproof, NeedShipLevel, CanRebuild, ShipExpMax; armour
    /// DDShip, DDSail, DDBump, DFG / DFGMax).</summary>
    public static Dictionary<string, Dictionary<string, object>> ItemProps()
    {
        var props = new Dictionary<string, Dictionary<string, object>>(StringComparer.Ordinal);
        foreach (FigureheadRow f in Figureheads)
        {
            var p = new Dictionary<string, object>(StringComparer.Ordinal)
            {
                ["Photo"] = (long)FigureheadPhoto(f), ["Kind"] = 0L, ["ItemType"] = 13L, ["GoodsType"] = "Figurehead",
                ["Weight"] = (long)f.Weight, ["Level"] = (long)f.Level, ["NeedShipLevel"] = (long)f.Level,
                ["CanRebuild"] = (long)FigureheadUpgradeFailures, ["ShipExpMax"] = (long)f.UpgradeExp,
            };
            void Put(string name, int value) { if (value != 0) p[name] = (long)value; }
            Put("AddShipMaxHP", f.Hull);
            Put("AddSailHP", f.Sail);
            Put("AddShipLoad", f.Load);
            Put("AddMaxSailor", f.Sailors);
            Put("AddMaxCannon", f.Cannons);
            Put("BurntResist", f.BurnResist);
            Put("FogEffectResist", f.SmokeResist);
            Put("Stormproof", f.StormResist);
            props[FigureheadKey(f)] = p;
        }
        foreach (ShipArmourRow a in Armours)
        {
            var p = new Dictionary<string, object>(StringComparer.Ordinal)
            {
                ["Photo"] = (long)ArmourPhoto(a), ["Kind"] = 0L, ["ItemType"] = 13L, ["GoodsType"] = "Ship Armor",
                ["Weight"] = 50L, ["Level"] = (long)a.Level, ["NeedShipLevel"] = (long)a.Level,
                ["DFG"] = (long)a.Durability, ["DFGMax"] = (long)a.Durability,
            };
            if (a.Hull != 0) p["DDShip"] = (long)a.Hull;
            if (a.Sail != 0) p["DDSail"] = (long)a.Sail;
            if (a.Ram != 0) p["DDBump"] = (long)a.Ram;
            props[ArmourKey(a)] = p;
        }
        return props;
    }

    public static FigureheadRow? Figurehead(string key)
    {
        foreach (FigureheadRow f in Figureheads) if (FigureheadKey(f) == key) return f;
        return null;
    }

    public static ShipArmourRow? Armour(string key)
    {
        foreach (ShipArmourRow a in Armours) if (ArmourKey(a) == key) return a;
        return null;
    }
}
