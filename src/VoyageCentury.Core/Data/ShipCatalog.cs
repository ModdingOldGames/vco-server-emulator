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

    /// <summary>A hull only NPC ships sail (the Caraoelle Sailboat): no yard sells it or rebuilds to it; an owner keeps it.</summary>
    public bool NpcOnly { get; set; }

    /// <summary>One of the three ships between level 10 and 11 (17173 "10.5"): Tier says 10, and she keeps the values of her own entry.
    /// Only her own rebuild step leads to her (RebuildStep.Half); who asks for the level 10 ship of a class never gets her.</summary>
    public bool Half { get; set; }

    /// <summary>"10" or "10.5".</summary>
    public string LevelText => ShipCatalogData.LevelText(Tier, Half);

    /// <summary>Order of the levels, the half one between its neighbours.</summary>
    public int Rank => 2 * Tier + (Half ? 1 : 0);
    public int MastFront { get; set; } = 2211101;
    public int MastMiddle { get; set; } = 2211401;
    public int MastBack { get; set; } = 2211101;
    /// <summary>Sail cloth (S/SailTex) the ship comes with from the yard; 0 = the plain one (FleetRules.PlainSailCloth). The BBO
    /// server's offers give the Zheng He ships and the turtle ship 2920000 (generated shipyards.json).</summary>
    public int SailCloth { get; set; }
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
    /// <summary>The step from a level <see cref="Tier"/> ship to the half level above, for the ship of class <see cref="Kind"/>.</summary>
    public bool Half { get; set; }
    public int Kind { get; set; }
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
    /// <summary>One dye (older data); Materials, when set, replace it.</summary>
    public string Item { get; set; } = "";
    public int ItemCount { get; set; } = 1;
    /// <summary>Paint and dyes the pattern takes (GameFAQs VKen85 2007: hull 20 Paint + 20 of the main dye + 4 of each other;
    /// sails 4 to 24 dyes by pattern).</summary>
    public List<DyeMaterial> Materials { get; set; } = [];
    /// <summary>Cloth of the ship's level the sails take (VKen85: "4 Level 2 Canvas"; igg-site rules_found row 77: "canvas
    /// level by ship level"; 0.70 Level N Cloth, IDName00003835-3844, dropped by pirates).</summary>
    public int Cloth { get; set; }

    public string Key => Name.Length > 0 ? Name : Value.ToString();

    /// <summary>The dyes and paint, without the cloth.</summary>
    public IEnumerable<DyeMaterial> Dyes => Materials.Count > 0 ? Materials
        : Item.Length > 0 ? [new DyeMaterial { Item = Item, Count = ItemCount }] : [];
}

public sealed class DyeMaterial
{
    public string Item { get; set; } = "";
    public int Count { get; set; } = 1;
}

public sealed class SupplyDefinition
{
    public string Item { get; set; } = "";
    public string Label { get; set; } = "";
    public int Photo { get; set; }
    public int Price { get; set; } = 10;
    /// <summary>The shipyard's supplies menu sells it. Dyes and paint are listed for their pictures and names only: Alchemists
    /// and Item Sellers of some cities sell them (Almanac 1.09 dyes.csv; igg-site rules_found row 77; owner 2026-12-25).</summary>
    public bool Sold { get; set; } = true;
}

public sealed class FleetRules
{
    /// <summary>Ships a captain may own, the flagship included. Up to four in the era's guides; eight is ours (owner's decision
    /// 2026-12-26).</summary>
    public int FleetMax { get; set; } = 8;
    /// <summary>Ships a simulated captain of the population keeps: still the old four, so harbours and economy stay as they
    /// were.</summary>
    public int BotFleetMax { get; set; } = 4;
    /// <summary>A docked ship sells for this share (percent) of the silver her purchase and rebuild steps cost
    /// (<see cref="ShipSale"/>). 0.70 has no ship sale: ours (owner's decision 2026-12-26).</summary>
    public int ShipSalePercent { get; set; } = 20;
    /// <summary>Having a ship brought from another port costs this times her level times her level: BBO's Pierage at levels 1 to 4
    /// and 10, by the same rule for the others (ours; owner's decision 2026-12-28). A starter ship counts as level 1.</summary>
    public int BringShipFee { get; set; } = 10_000;
    public string Port { get; set; } = "Athens";
    public List<int> RebuildTiers { get; set; } = [1];
    public int AttributeLevelsPerTier { get; set; } = 10;
    public int ManeuverSail { get; set; } = 20;
    public int WeaponSail { get; set; } = 10;
    public int WeaponHull { get; set; } = 10;
    public int StructureHull { get; set; } = 40;
    public int StructureLoad { get; set; } = 5;
    public int PlainSailCloth { get; set; } = 2900000;

    /// <summary>The sail cloth a new or rebuilt ship of this type comes with.</summary>
    public int SailClothOf(ShipDefinition type) => type.SailCloth > 0 ? type.SailCloth : PlainSailCloth;
    public List<string> Timber { get; set; } = [];
    public List<string> Metal { get; set; } = [];
    public double WearChance { get; set; } = 0.25;
    public int WearAlertPercent { get; set; } = 20;
    public int RepairPricePerPoint { get; set; } = 2;
    /// <summary>The fitted ship armour loses this share (percent, at least 1 point a blow) of the hull damage that reaches the
    /// ship: broadsides, rams, mines, throwers and the fire they start (Fandom Ship Armor "durability decreases proportional to
    /// damage received", equipment_rules.csv [medium]; the share is an estimate).</summary>
    public int ArmourWearPercentOfHull { get; set; } = 20;
    /// <summary>Durability percentages at which the captain is warned that the armour will soon break apart.</summary>
    public List<int> ArmourWarnPercents { get; set; } = [25, 10];
    /// <summary>A full armour repair costs at most this percent of the armour's price (RepairPricePerPoint otherwise), so the
    /// cheap level-1 plates never cost more to mend than to buy [estimate].</summary>
    public int ArmourRepairPricePercent { get; set; } = 50;
    /// <summary>At 0 the armour breaks apart and leaves the ship for good (owner's decision 2026-12-25); false: it stays fitted
    /// and protects nothing until mended (the rule before).</summary>
    public bool ArmourBreaksAtZero { get; set; } = true;
    /// <summary>One fight wears at most this percent of the armour's maximum (0 = no limit), so no single fight, however long,
    /// destroys a whole set; a fight ends after ArmourBattleGapSeconds without a blow [estimate, coordinator 2026-12-25].</summary>
    public int ArmourBattleMaxPercent { get; set; } = 33;
    public int ArmourBattleGapSeconds { get; set; } = 120;
    /// <summary>Ram Proof armour (DDBump) takes its part off an NPC ship's ram as off a player's (before 2026-12-25 only the
    /// player rams met it).</summary>
    public bool RamProofAgainstNpcRams { get; set; } = true;
    /// <summary>Guns lose durability in use. 0.70 is pre-Atlantis: "originally guns did not lose durability; changed in the
    /// Atlantis version" (Fandom Weapon, equipment_rules.csv gun_durability_pre_atlantis [medium]).</summary>
    public bool GunsWear { get; set; }
    /// <summary>A repair at an NPC smith takes this share (percent, at least 1 point) of the points mended off the copy's
    /// DFGMax for good (Fandom Weapon/Hat/Clothes "repairing at the Blacksmith permanently decreases maximum durability"
    /// [medium]; the amount is not documented [estimate]). 0 = repairs are free of loss. Stall (player) repairs lose nothing.</summary>
    public int RepairMaxLossPercent { get; set; } = 5;
    /// <summary>Seconds between two repairs with the Repair function (docs/content-sources.md research v4: "durability equal to
    /// the craft skill level every 10 s" [medium]).</summary>
    public int SelfRepairSeconds { get; set; } = 10;
    /// <summary>Within this many metres of an NPC nobody repairs with the Repair function (IGG Repairing guide, tid 5869: "standing
    /// near an NPC" blocks it [medium]; the distance is not documented [estimate]: a step more than the 2.5 m one talks at).</summary>
    public int SelfRepairNpcDistance { get; set; } = 3;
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
    /// <summary>What a fitted mast adds to the ship's sail health and a fitted helm to her rate of turn, in percent
    /// (Data/ShipParts.cs) [ours, owner's decision 2026-12-26].</summary>
    public int MastSailPercent { get; set; } = 3;
    public int HelmTurnPercent { get; set; } = 3;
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

    public ShipDefinition? Find(int kind, int tier) => Ships.FirstOrDefault(ship => ship.Kind == kind && ship.Tier == tier && !ship.Half);

    public ShipClass? FindClass(int kind, int tier) => Classes.FirstOrDefault(entry => entry.Tier == tier && (tier == 0 || entry.Kind == kind));

    public RebuildStep? FindRebuild(int tier) => Rebuilds.FirstOrDefault(step => step.Tier == tier && !step.Half);

    /// <summary>The step that makes a ship into <paramref name="target"/>: her level's, or the one of her own for a half level.</summary>
    public RebuildStep? FindRebuild(ShipDefinition target)
        => target.Half ? Rebuilds.FirstOrDefault(step => step.Half && step.Tier == target.Tier && step.Kind == target.Kind) : FindRebuild(target.Tier);

    public static string LevelText(int tier, bool half) => half ? $"{tier}.5" : $"{tier}";

    /// <summary>Every ship of a class and tier (tier 12 has profession flagships beside the plain ones), without the half level above it.</summary>
    public IEnumerable<ShipDefinition> FindAll(int kind, int tier) => Ships.Where(ship => ship.Kind == kind && ship.Tier == tier && !ship.Half);

    public DyeDefinition? FindDye(bool sail, string key)
        => Dyes.FirstOrDefault(dye => dye.Sail == sail && (dye.Key == key || dye.Value.ToString() == key
            || (dye.Label.Length > 0 && dye.Label.Equals(key, StringComparison.OrdinalIgnoreCase))));

    public SupplyDefinition? FindSupply(string item) => Supplies.FirstOrDefault(supply => supply.Item == item);

    public void Resolve()
    {
        foreach (ShipDefinition ship in Ships)
        {
            if (!ship.Half && FindClass(ship.Kind, ship.Tier) is { } stats) ship.Take(stats);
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
            generated.Sold = generated.Price > 0 && !generated.NpcOnly;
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
