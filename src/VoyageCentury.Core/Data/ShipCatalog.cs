using System.Text.Json;
using VoyageCentury.Core.Configuration;

namespace VoyageCentury.Core.Data;

public sealed class ShipClass
{
    public int Kind { get; set; }
    public int Tier { get; set; }
    public int Cannons { get; set; } = 4;
    public int Hull { get; set; } = 400;
    public int Sail { get; set; } = 300;
    public int Sailors { get; set; } = 30;
    public int Load { get; set; } = 300;
    /// <summary>Square-sail drive (17173 横帆推进力, BBO "Sail Dynamic"; the client's S/SailDrive "SquareSailPropulsion"). The
    /// JSON name is historical: it holds the square-sail value, not the triangular (lateen) one.</summary>
    public int Triangular { get; set; } = 60;
    /// <summary>Fore-and-aft (lateen) sail drive (17173 纵帆推进力, BBO "Sail Lugsail"; the client's S/Sail1Drive
    /// "Fore-and-AftSailPropulsion").</summary>
    public int Square { get; set; }
    /// <summary>Oar drive (17173 浆推进力, BBO "Propeller Dynamic"; the client's S/OarDrive "OarPower"): the oar-sail ships.</summary>
    public int Oar { get; set; }
    public int Turning { get; set; } = 5;
    public int Voyage { get; set; }
    public int SecondSkill { get; set; }
}

public sealed class ShipDefinition
{
    public int Model { get; set; } = 2011001;
    public string Name { get; set; } = "IDName00004695";
    public string Label { get; set; } = "Ship";
    public int Photo { get; set; } = 200101;
    public int Kind { get; set; }
    public int Tier { get; set; }
    public int Price { get; set; }
    public bool Sold { get; set; }
    public int Cannons { get; set; } = 4;
    public int Hull { get; set; } = 400;
    public int Sail { get; set; } = 300;
    public int Sailors { get; set; } = 30;
    public int Load { get; set; } = 300;
    /// <summary>Square-sail drive (17173 横帆推进力, BBO "Sail Dynamic"; the client's S/SailDrive "SquareSailPropulsion"). The
    /// JSON name is historical: it holds the square-sail value, not the triangular (lateen) one.</summary>
    public int Triangular { get; set; } = 60;
    /// <summary>Fore-and-aft (lateen) sail drive (17173 纵帆推进力, BBO "Sail Lugsail"; the client's S/Sail1Drive
    /// "Fore-and-AftSailPropulsion").</summary>
    public int Square { get; set; }
    /// <summary>Oar drive (17173 浆推进力, BBO "Propeller Dynamic"; the client's S/OarDrive "OarPower"): the oar-sail ships.</summary>
    public int Oar { get; set; }
    public int Turning { get; set; } = 5;
    public int Voyage { get; set; }
    public int SecondSkill { get; set; }
    /// <summary>Profession (0.70 skill route 1-5) a profession flagship needs (tier 12, research secG); 0 = anybody.</summary>
    public int Profession { get; set; }
    public int MastFront { get; set; } = 2211101;
    public int MastMiddle { get; set; } = 2211401;
    public int MastBack { get; set; } = 2211101;
    public bool Dyeable { get; set; } = true;

    public int CannonsPerSide => Math.Max(0, Cannons / 2);

    public string SecondSkillKey => Kind == 1 ? "SKILL_SPEECHCRAFT" : "SKILL_SEABATTLE";

    public void Take(ShipClass stats)
    {
        Cannons = stats.Cannons;
        Hull = stats.Hull;
        Sail = stats.Sail;
        Sailors = stats.Sailors;
        Load = stats.Load;
        Triangular = stats.Triangular;
        Square = stats.Square;
        Oar = stats.Oar;
        Turning = stats.Turning;
        Voyage = stats.Voyage;
        SecondSkill = stats.SecondSkill;
    }
}

public sealed class RebuildStep
{
    public int Tier { get; set; } = 1;
    public int Silver { get; set; }
    public int Count { get; set; }
    public List<int> Timber { get; set; } = [];
    public List<int> Metal { get; set; } = [];
    public int AttributeLevel { get; set; }
    /// <summary>Level the two other ship attributes need (BBO live tier-12 rebuild: main attribute 100, the other two 61) [bbo-live];
    /// 0 = none.</summary>
    public int SecondaryAttributeLevel { get; set; }
    public List<string> Cities { get; set; } = [];
    /// <summary>Further materials by item key and count (0.70 tiers 11-12: level 12 colony timber and ore).</summary>
    public Dictionary<string, int> Items { get; set; } = [];
    public string Source { get; set; } = "";
}

public sealed class DyeDefinition
{
    public string Name { get; set; } = "";
    public int Value { get; set; }
    public bool Sail { get; set; }
    public string Label { get; set; } = "";
    public int Price { get; set; }
    public string Item { get; set; } = "";
    public int ItemCount { get; set; } = 1;

    public string Key => Name.Length > 0 ? Name : Value.ToString();
}

public sealed class SupplyDefinition
{
    public string Item { get; set; } = "";
    public string Label { get; set; } = "";
    public int Photo { get; set; }
    public int Price { get; set; } = 10;
}

public sealed class FleetRules
{
    public int FleetMax { get; set; } = 4;
    public string Port { get; set; } = "Athens";
    public List<int> RebuildTiers { get; set; } = [1];
    public int AttributeLevelsPerTier { get; set; } = 10;
    public int ManeuverSail { get; set; } = 20;
    public int WeaponSail { get; set; } = 10;
    public int WeaponHull { get; set; } = 10;
    public int StructureHull { get; set; } = 40;
    public int StructureLoad { get; set; } = 5;
    public int PlainSailCloth { get; set; } = 2900000;
    public List<string> Timber { get; set; } = [];
    public List<string> Metal { get; set; } = [];
    public double WearChance { get; set; } = 0.25;
    public int WearAlertPercent { get; set; } = 20;
    public int RepairPricePerPoint { get; set; } = 2;
    /// <summary>Guns lose durability in use. 0.70 is pre-Atlantis: "originally guns did not lose durability; changed in the
    /// Atlantis version" (Fandom Weapon, equipment_rules.csv gun_durability_pre_atlantis [medium]).</summary>
    public bool GunsWear { get; set; }
    /// <summary>A repair at an NPC smith takes this share (percent, at least 1 point) of the points mended off the copy's
    /// DFGMax for good (Fandom Weapon/Hat/Clothes "repairing at the Blacksmith permanently decreases maximum durability"
    /// [medium]; the amount is not documented [estimate]). 0 = repairs are free of loss. Stall (player) repairs lose nothing.</summary>
    public int RepairMaxLossPercent { get; set; } = 5;
    /// <summary>
    /// Ship parts a rebuild consumes: rebuilding to level N takes this many "Level N Mast" and "Level N Helm" (generated
    /// GoodsType "Ship Part"). 0 = rebuilds take no parts, the default: every source on the 0.70 rebuild names silver, the
    /// ship attribute level, Voyage and timber and metal only (Almanac 1.09 ship_rebuild.csv, level 1: "2x Timber Level 1,
    /// 2x Pig Iron"; research sec4_ships_and_rebuilding.csv from 17173 / Tristan / VKen85; the BBO shipwright's "as long as
    /// you have enough materials"), never a mast or a helm. The earlier estimate of one of each (Soldier96 2026-12-18
    /// SHIP-11: "Level 1 Mast and Helm" blocked the first rebuild) is dropped; masts and helms stay Ship Building products
    /// (makingitem.ini), which no shop sells (rc10).
    /// </summary>
    public int RebuildShipParts { get; set; }
    /// <summary>
    /// Ship levels a shipyard sells as new hulls. 0.70 sells only the beginner ship: the client's purchase question is the
    /// fixed text UITEXT40 "Do you want to buy Light Double Mast Lateen Sail Ship? 1000 coins each." (ui.idres), the 2007 FAQ
    /// saw only the starter for sale and the IGG 2008 city pages list shipyards as selling equipment and rebuilding ships
    /// [high]. Every bigger ship is the flagship rebuilt level by level (materials, silver, attribute level). Empty = every
    /// ship with a price (the generated per-port catalogue: 2 x rebuild silver [server estimate]).
    /// </summary>
    public List<int> SoldTiers { get; set; } = [0];
}

public sealed class ShipCatalogData
{
    public FleetRules Rules { get; set; } = new();
    public List<ShipClass> Classes { get; set; } = [];
    public List<RebuildStep> Rebuilds { get; set; } = [];
    public List<ShipDefinition> Ships { get; set; } = [];
    public List<DyeDefinition> Dyes { get; set; } = [];
    public List<SupplyDefinition> Supplies { get; set; } = [];

    public ShipDefinition? Find(int model) => Ships.FirstOrDefault(ship => ship.Model == model);

    public ShipDefinition? Find(int kind, int tier) => Ships.FirstOrDefault(ship => ship.Kind == kind && ship.Tier == tier);

    public ShipClass? FindClass(int kind, int tier) => Classes.FirstOrDefault(entry => entry.Tier == tier && (tier == 0 || entry.Kind == kind));

    public RebuildStep? FindRebuild(int tier) => Rebuilds.FirstOrDefault(step => step.Tier == tier);

    /// <summary>Every ship of a class and tier (tier 12 has profession flagships beside the plain ones).</summary>
    public IEnumerable<ShipDefinition> FindAll(int kind, int tier) => Ships.Where(ship => ship.Kind == kind && ship.Tier == tier);

    public DyeDefinition? FindDye(bool sail, string key)
        => Dyes.FirstOrDefault(dye => dye.Sail == sail && (dye.Key == key || dye.Value.ToString() == key
            || (dye.Label.Length > 0 && dye.Label.Equals(key, StringComparison.OrdinalIgnoreCase))));

    public SupplyDefinition? FindSupply(string item) => Supplies.FirstOrDefault(supply => supply.Item == item);

    public void Resolve()
    {
        foreach (ShipDefinition ship in Ships)
        {
            if (FindClass(ship.Kind, ship.Tier) is { } stats) ship.Take(stats);
        }
    }
}

public static class ShipCatalog
{
    private static readonly object Gate = new();
    private static ShipCatalogData? _data;

    /// <summary>
    /// Adds the generated ship types (shipyards.json Ships: the three classes of levels 1-10) under the hand-made ships.json: a
    /// hand-made ship keeps its fields, but one without a price takes the generated price and is sold.
    /// </summary>
    private static void MergeGenerated(ShipCatalogData data, EmulatorSettings settings)
    {
        foreach (RebuildStep step in GameplayData.For(settings).Rebuilds)
            if (data.FindRebuild(step.Tier) == null) data.Rebuilds.Add(step);
        foreach (ShipDefinition generated in GameplayData.For(settings).ShipTypes)
        {
            if (generated.Model == 0) continue;
            if (data.Find(generated.Model) is { } hand)
            {
                if (hand.Price <= 0 && generated.Price > 0)
                {
                    hand.Price = generated.Price;
                    hand.Sold = true;
                }
                continue;
            }
            generated.Sold = generated.Price > 0;
            data.Ships.Add(generated);
        }
    }

    public static ShipCatalogData Load(EmulatorSettings settings)
    {
        lock (Gate)
        {
            if (_data != null) return _data;
            string path = settings.Resolve("data\\game\\ships.json");
            try
            {
                _data = File.Exists(path)
                    ? JsonSerializer.Deserialize<ShipCatalogData>(File.ReadAllText(path), EmulatorSettings.Json) ?? new ShipCatalogData()
                    : new ShipCatalogData();
            }
            catch (Exception exception) when (exception is IOException or JsonException or UnauthorizedAccessException)
            {
                _data = new ShipCatalogData();
            }
            MergeGenerated(_data, settings);
            _data.Resolve();
            return _data;
        }
    }
}
