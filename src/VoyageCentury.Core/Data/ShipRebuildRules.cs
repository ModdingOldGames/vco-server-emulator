using VoyageCentury.Core.Persistence;
using VoyageCentury.Core.Sessions;

namespace VoyageCentury.Core.Data;

/// <summary>
/// The flagship rebuild rules, shared by a player's session (ClientSession.Fleet: the rebuild window, RebuildShip) and the
/// population's abstract simulation (ActivitySimulator: bots rebuild under the same rules): which ships a yard offers for
/// the next level, what the captain must command them, the ship attribute of the target class, the materials and parts a
/// rebuild consumes, the ports that rebuild a level, and the ship attribute experience.
/// </summary>
public static class ShipRebuildRules
{
    /// <summary>Ship classes (ShipDefinition.Kind; the rebuild window's Battle / Merchant / Adventure radios).</summary>
    public const int Battle = 0, Merchant = 1, Adventure = 2, Kinds = 3;

    private static readonly object PartGate = new();
    private static readonly Dictionary<(GameData Data, string Part, int Tier), string?> PartKeys = [];

    /// <summary>
    /// The ship attribute a rebuild into a ship of <paramref name="kind"/> asks for: a battle ship the Military Equipment level,
    /// a merchant ship the Structure level, an adventure (raiding) ship the Maneuverability level (IGG ship rebuild pages
    /// aid=1073/1074, 2009 "Structure lvl N" / "Military lvl N"; 17173 / Tristan 2007 "Maneuv N" for adventure ships
    /// [medium-high]).
    /// </summary>
    public static (int Level, string Name) Attribute(OwnedShip owned, int kind) => kind switch
    {
        Merchant => (owned.LevelLoad, "Structure"),
        Adventure => (owned.LevelMove, "Maneuverability"),
        _ => (owned.LevelFight, "Military Equipment"),
    };

    /// <summary>The two attributes other than <see cref="Attribute"/> (their lowest level and names).</summary>
    public static (int Level, string Names) OtherAttributes(OwnedShip owned, int kind) => kind switch
    {
        Merchant => (Math.Min(owned.LevelMove, owned.LevelFight), "Maneuverability and Military Equipment"),
        Adventure => (Math.Min(owned.LevelLoad, owned.LevelFight), "Structure and Military Equipment"),
        _ => (Math.Min(owned.LevelMove, owned.LevelLoad), "Maneuverability and Structure"),
    };

    /// <summary>The other two attributes' level a rebuild step asks for: the step's own, else 61 for tier 12 (BBO live
    /// tooltip; data generated before the field existed) [bbo-live].</summary>
    public static int SecondaryLevel(RebuildStep step) => step.SecondaryAttributeLevel > 0 ? step.SecondaryAttributeLevel : step.Tier == 12 ? 61 : 0;

    /// <summary>Highest attribute level a ship of <paramref name="tier"/> reaches (AttributeLevelsPerTier a level, + 1).</summary>
    public static int AttributeCap(FleetRules rules, int tier) => rules.AttributeLevelsPerTier * Math.Max(1, tier) + 1;

    /// <summary>
    /// Adds ship attribute experience (the session's GainShipExperience without packets): Maneuverability from sailing,
    /// Military Equipment from a share of Sea Battle experience, Structure from a share of Eloquence experience. True when a level was
    /// gained.
    /// </summary>
    public static bool GainExperience(OwnedShip owned, ShipAttribute attribute, long amount, int cap, SkillRules skills)
        => GainExperience(owned, attribute, amount, cap, skills, out _);

    public static bool GainExperience(OwnedShip owned, ShipAttribute attribute, long amount, int cap, SkillRules skills, out long credited)
    {
        credited = 0;
        if (amount <= 0) return false;
        int level = attribute switch
        {
            ShipAttribute.Move => owned.LevelMove,
            ShipAttribute.Fight => owned.LevelFight,
            _ => owned.LevelLoad,
        };
        if (level >= cap) return false;
        long experience = amount + attribute switch
        {
            ShipAttribute.Move => owned.ExpMove,
            ShipAttribute.Fight => owned.ExpFight,
            _ => owned.ExpLoad,
        };
        bool raised = false;
        while (level < cap && experience >= skills.ExperienceToNext(level))
        {
            experience -= skills.ExperienceToNext(level);
            level++;
            raised = true;
        }
        credited = level >= cap ? amount - experience : amount;
        if (level >= cap) experience = 0;
        int kept = (int)Math.Min(int.MaxValue, experience);
        switch (attribute)
        {
            case ShipAttribute.Move:
                (owned.LevelMove, owned.ExpMove) = (level, kept);
                break;
            case ShipAttribute.Fight:
                (owned.LevelFight, owned.ExpFight) = (level, kept);
                break;
            default:
                (owned.LevelLoad, owned.ExpLoad) = (level, kept);
                break;
        }
        return raised;
    }

    /// <summary>The ships a yard offers as the rebuild to <paramref name="tier"/>: every class's ship of that level, the
    /// profession flagships (tier 12) only to captains of that profession.</summary>
    public static IEnumerable<ShipDefinition> Offers(ShipCatalogData yard, int tier, int workRoute)
        => Enumerable.Range(0, Kinds).SelectMany(kind => yard.FindAll(kind, tier))
            .Where(ship => !ship.NpcOnly && (ship.Profession == 0 || ship.Profession == workRoute));

    /// <summary>The ships a yard offers for a step; a half level's step leads to one ship.</summary>
    public static IEnumerable<ShipDefinition> Offers(ShipCatalogData yard, RebuildStep step, int workRoute)
        => step.Half ? yard.Ships.Where(ship => ship.Half && ship.Tier == step.Tier && ship.Kind == step.Kind) : Offers(yard, step.Tier, workRoute);

    /// <summary>
    /// Why a captain may not command <paramref name="type"/> ("" = he may): a profession flagship of another profession,
    /// Voyage below the ship's, Eloquence (merchant) or Sea Battle (the others) below its second skill.
    /// </summary>
    public static string Refusal(ShipDefinition type, Func<string, int> skillLevel, int workRoute, GameData data)
    {
        if (type.Profession > 0 && type.Profession != workRoute)
            return $"The {type.Label} is the flagship of the {data.Research070.Profession(type.Profession)?.Name ?? "another"} profession.";
        if (skillLevel("SKILL_NAVIGATE") < type.Voyage)
            return $"You need Voyage Level {type.Voyage} to steer a {type.Label}.";
        if (skillLevel(type.SecondSkillKey) < type.SecondSkill)
            return $"You need {(type.Kind == Merchant ? "Eloquence" : "Sea Battle")} Level {type.SecondSkill} to command a {type.Label}.";
        return "";
    }

    /// <summary>A yard rebuilds to a step's tier when the rules allow that tier everywhere or the step names the yard's place
    /// (the rebuild ports of each level).</summary>
    public static bool YardRebuilds(FleetRules rules, RebuildStep step, string? place)
        => (!step.Half && rules.RebuildTiers.Contains(step.Tier))
           || (place is { Length: > 0 } && step.Cities.Any(city => city.Equals(place, StringComparison.OrdinalIgnoreCase)));

    public static string MaterialKey(List<string> keys, int level) => level >= 1 && level <= keys.Count ? keys[level - 1] : "";

    /// <summary>The timber and metal of a step (its Count of each level's article; levels without an article are skipped).</summary>
    public static IEnumerable<KeyValuePair<string, int>> TimberAndMetal(FleetRules rules, RebuildStep step)
        => step.Timber.Select(level => MaterialKey(rules.Timber, level))
            .Concat(step.Metal.Select(level => MaterialKey(rules.Metal, level)))
            .Where(key => key.Length > 0).Select(key => new KeyValuePair<string, int>(key, step.Count));

    /// <summary>
    /// The ship parts a rebuild to <paramref name="tier"/> consumes: FleetRules.RebuildShipParts of the "Level N Mast" and of
    /// the "Level N Helm" (N = the new level); none with the default 0 (FleetRules.RebuildShipParts: no 0.70 source asks for
    /// them). Levels without such parts (0.70 tiers 11-12) take none.
    /// </summary>
    public static IEnumerable<KeyValuePair<string, int>> Parts(FleetRules rules, GameData data, int tier)
    {
        int count = rules.RebuildShipParts;
        if (count <= 0) yield break;
        foreach (string part in new[] { "Mast", "Helm" })
            if (PartKey(data, part, tier) is { } key) yield return new KeyValuePair<string, int>(key, count);
    }

    /// <summary>The item key of the level-<paramref name="tier"/> mast or helm (GoodsType "Ship Part", namelist "Level N Mast").</summary>
    public static string? PartKey(GameData data, string part, int tier)
    {
        lock (PartGate)
        {
            if (PartKeys.TryGetValue((data, part, tier), out string? known)) return known;
            string? key = data.Items.Goods.Keys
                .Where(name => IsShipPart(name) && ItemCatalog.Number(name, "Level", 1) == tier
                    && data.NameOf(name).Trim().EndsWith(" " + part, StringComparison.OrdinalIgnoreCase))
                .OrderBy(name => name, StringComparer.Ordinal).FirstOrDefault();
            PartKeys[(data, part, tier)] = key;
            return key;
        }
    }

    public static bool IsShipPart(string item) => ItemCatalog.Text(item, "GoodsType") == "Ship Part";

    /// <summary>Everything a rebuild to <paramref name="tier"/> consumes: timber, metal, the step's further items, the parts.</summary>
    public static List<KeyValuePair<string, int>> Materials(FleetRules rules, GameData data, RebuildStep step, int tier)
        => TimberAndMetal(rules, step).Concat(step.Items).Concat(Parts(rules, data, tier)).ToList();
}
