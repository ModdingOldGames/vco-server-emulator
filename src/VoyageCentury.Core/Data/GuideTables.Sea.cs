namespace VoyageCentury.Core.Data;

// Guide tables about ships, sailing and sea combat (docs/guides/sea-combat.md, ship-stats.md, sailing.md).
public static partial class GuideTables
{
    private static readonly string[] SeaKindNames = ["Battle", "Merchant", "Adventure"];

    private static string SeaKindName(int kind) => kind >= 0 && kind < SeaKindNames.Length ? SeaKindNames[kind] : kind.ToString();

    private static string SeaShipName(Context context, ShipDefinition ship)
        => context.Name(ship.Name) is { Length: > 0 } name ? name : ship.Label;

    /// <summary>Every ship type of the catalogue (args: "battle", "merchant" or "adventure" to keep one class; the starter
    /// is always listed), by level: guns, hull, sails, crew, load, drive, turning and what it takes to command her.</summary>
    [GuideTable("sea-ship-types")]
    private static string SeaShipTypes(Context context, string args)
    {
        int kind = Array.FindIndex(SeaKindNames, k => k.Equals(args.Trim(), StringComparison.OrdinalIgnoreCase));
        var ships = context.Ships.Ships
            .Where(s => kind < 0 || s.Tier == 0 || s.Kind == kind)
            .OrderBy(s => s.Rank).ThenBy(s => s.Kind).ThenBy(s => s.Profession);
        return Table(["Ship", "Class", "Level", "Cannons", "Hull", "Sails", "Sailors", "Load", "Drive", "Turning", "Voyage", "Second skill"],
            ships.Select(s => new object?[]
            {
                Link("ship", s.Name, SeaShipName(context, s)),
                s.Tier == 0 ? "Starter" : SeaKindName(s.Kind),
                s.Half ? (object)s.LevelText : s.Tier,
                s.Cannons,
                s.Hull,
                s.Sail,
                s.Sailors,
                s.Load,
                s.Triangular + s.Square + s.Oar,
                s.Turning,
                s.Voyage,
                s.SecondSkill > 0 ? $"{(s.Kind == ShipRebuildRules.Merchant ? "Eloquence" : "Sea Battle")} {s.SecondSkill}" : "-",
            }));
    }

    /// <summary>Rebuild steps: silver, timber and metal (and extra materials), the ship attribute level and the ports.</summary>
    [GuideTable("sea-rebuilds")]
    private static string SeaRebuilds(Context context, string args)
    {
        FleetRules rules = context.Ships.Rules;
        string Levels(List<int> levels) => levels.Count == 0 ? "" : levels.Min() == levels.Max() ? $"{levels.Min()}" : $"{levels.Min()}-{levels.Max()}";
        return Table(["To level", "Silver", "Timber and metal", "Other materials", "Main attribute", "Other attributes", "Where"],
            context.Ships.Rebuilds.OrderBy(step => step.Tier).ThenBy(step => step.Half).ThenBy(step => step.Kind).Select(step => new object?[]
            {
                step.Half ? $"{ShipCatalogData.LevelText(step.Tier, true)}: {HalfShip(context, step)}" : (object)step.Tier,
                step.Silver,
                $"{step.Count} of each: Timber level {Levels(step.Timber)}, metal level {Levels(step.Metal)}",
                step.Items.Count == 0 ? "-" : string.Join(", ", step.Items.Select(pair => $"{pair.Value} x {context.Name(pair.Key)}")),
                step.AttributeLevel,
                step.SecondaryAttributeLevel > 0 ? (object)step.SecondaryAttributeLevel : "-",
                !step.Half && rules.RebuildTiers.Contains(step.Tier) ? "Any shipyard" : string.Join(", ", step.Cities),
            }));
    }

    private static string HalfShip(Context context, RebuildStep step)
        => context.Ships.Ships.FirstOrDefault(s => s.Half && s.Tier == step.Tier && s.Kind == step.Kind) is { } ship ? SeaShipName(context, ship) : SeaKindName(step.Kind);

    /// <summary>Every mast and helm a shipwright fits (Data/ShipParts.cs), with what they are made of; both take the same.</summary>
    [GuideTable("sea-ship-parts")]
    private static string SeaShipParts(Context context, string args)
    {
        context.LoadItems();
        var recipes = RecipeBook.For(context.Settings).All;
        return Table(["Ship level", "Mast", "Helm", "Ship-building", "Materials for each"],
            Enumerable.Range(1, ShipParts.HighestLevel).Select(level =>
            {
                string mast = ShipParts.KeyFor(context.Data, ShipParts.Mast, level)!, helm = ShipParts.KeyFor(context.Data, ShipParts.Helm, level)!;
                RecipeDefinition recipe = recipes.First(r => r.Name == mast);
                return (IReadOnlyList<object?>)new object?[]
                {
                    level == ShipParts.HighestLevel ? $"{level}-{context.Ships.Rebuilds.Max(step => step.Tier)}" : level, EconItem(context, mast), EconItem(context, helm), recipe.SkillLevel,
                    string.Join(", ", recipe.Ingredients.Select(i => $"{i.Amount} {context.Name(i.Name)}")),
                };
            }));
    }

    /// <summary>Voyage and Maneuverability EXP per sailing tick on the high seas, by ship level and class.</summary>
    [GuideTable("sea-voyage-exp")]
    private static string SeaVoyageExp(Context context, string args)
    {
        var skills = context.Rules.Skills;
        int seconds = Math.Max(1, skills.VoyageExperienceSeconds);
        int maxTier = Math.Max(1, context.Ships.Ships.Count == 0 ? 10 : context.Ships.Ships.Max(s => s.Tier));
        return Table(["Ship level", "Voyage EXP (battle / merchant)", "Voyage EXP (adventure)", "Maneuverability EXP (battle / merchant)", "Maneuverability EXP (adventure)", "Voyage EXP per hour (battle / merchant)"],
            Enumerable.Range(0, maxTier + 1).Select(tier =>
            {
                var plain = skills.SailingTick(new ShipDefinition { Tier = tier, Kind = ShipRebuildRules.Battle });
                var adventure = skills.SailingTick(new ShipDefinition { Tier = tier, Kind = ShipRebuildRules.Adventure });
                return (IReadOnlyList<object?>)new object?[] { tier == 0 ? "0 (starter)" : tier, plain.Voyage, adventure.Voyage, plain.Maneuver, adventure.Maneuver, (long)plain.Voyage * 3600 / seconds };
            }));
    }

    /// <summary>Ship cannons (args: "shop" = sold at shipyards, "forged" = Foundry cannons, "boss" = pirate boss guns).</summary>
    [GuideTable("sea-cannons")]
    private static string SeaCannons(Context context, string args)
    {
        string which = args.Trim().ToLowerInvariant();
        IEnumerable<CannonDefinition> cannons = which == "boss"
            ? SeaContent.Load(context.Settings).Cannons
            : SeaNpcs.Load(context.Settings).Cannons.Where(c => which switch
            {
                "shop" => c.Sold,
                "forged" => c.Name.StartsWith("IDName_XZB", StringComparison.Ordinal),
                _ => c.Sold || c.Name.StartsWith("IDName_XZB", StringComparison.Ordinal),
            });
        bool shop = which == "shop";
        string[] header = shop
            ? ["Cannon", "Grade", "Attack", "Range", "Arc", "Reload (s)", "Price", "Shipyards"]
            : ["Cannon", "Grade", "Attack", "Range", "Arc", "Reload (s)", "Price"];
        return Table(header,
            cannons.OrderBy(c => c.Name.StartsWith("IDName_XZB", StringComparison.Ordinal) ? c.Name : "").ThenBy(c => c.Grade).Select(object?[] (c) =>
            [
                which == "boss" ? context.Name(c.Name) : Link("item", c.Name, context.Name(c.Name)),
                c.Grade,
                c.Attack,
                c.Range,
                c.FireAngle,
                c.ReloadSeconds,
                c.Price,
                .. (shop ? [c.Ports.Count == 0 ? "every shipyard" : string.Join(", ", c.Ports)] : Array.Empty<object?>()),
            ]));
    }

    private static string SeaAccidentName(string buff) => buff switch
    {
        "BF2051" => "Chaos",
        "BF2052" => "Ignite",
        "BF2053" => "Leak",
        "BF2054" => "Damage Square Sail",
        "BF2055" => "Damage Rudder",
        "BF2056" => "Smoke",
        _ => buff,
    };

    /// <summary>The cannon balls sold at the shipyards: damage factors, accidents and price.</summary>
    [GuideTable("sea-ammunition")]
    private static string SeaAmmunition(Context context, string args)
        => Table(["Ammunition", "Hull x", "Sails x", "Crew x", "Accidents", "Price per ball", "Sold in lots of"],
            SeaNpcs.Load(context.Settings).Ammunition.Where(a => a.Sold).Select(a => new object?[]
            {
                Link("item", a.Name, context.Name(a.Name)),
                a.Hull,
                a.Sail,
                a.Sailor,
                a.Accidents.Count == 0 ? "-" : string.Join(", ", a.Accidents.Select(SeaAccidentName)),
                a.Price,
                a.Lot,
            }));

    /// <summary>Pirate ranks (before the Smuggling / Raiding / Armed and elite / boss modifiers).</summary>
    [GuideTable("sea-pirate-ranks")]
    private static string SeaPirateRanks(Context context, string args)
        => Table(["Rank", "Pirate", "Level", "Hull", "Sails", "Sailors", "Cannons", "Hit %", "Armour", "Speed", "Silver", "Reputation", "EXP %"],
            SeaContent.Load(context.Settings).Ranks.OrderBy(r => r.Rank).Select(r => new object?[]
            {
                r.Rank,
                r.NameKey.Length > 0 && context.Name(r.NameKey) is { Length: > 0 } name ? name : r.Name,
                r.Level,
                r.Hull,
                r.Sail,
                r.Sailors,
                r.Cannons,
                r.HitPercent,
                r.ArmourHull,
                r.Speed,
                r.Gold,
                r.Reputation,
                r.ExperiencePercent,
            }));

    /// <summary>The sea battlefields: name, pirates, the pirate ranks of their entrances and the flagship.</summary>
    [GuideTable("sea-battlefields")]
    private static string SeaBattlefields(Context context, string args)
        => Table(["Battlefield", "Pirates", "Entrance ranks", "Flagship"],
            SeaContent.Load(context.Settings).Battlefields.Select(b => new object?[]
            {
                b.NameKey.Length > 0 && context.Name(b.NameKey) is { Length: > 0 } name ? name : b.MarkName,
                b.Pirates,
                b.Entrances.Count == 0 ? "-" : string.Join(", ", b.Entrances.Select(e => e.Rank).Distinct().OrderBy(r => r)),
                b.Flagship is { } flagship ? $"{flagship.Name} (rank {flagship.Rank})" : "-",
            }));

    /// <summary>Figureheads (args: "Fire", "Wind" or "Water" to keep one element): what each adds and resists.</summary>
    [GuideTable("sea-figureheads")]
    private static string SeaFigureheads(Context context, string args)
    {
        string element = args.Trim();
        return Table(["Figurehead", "Element", "Level", "Cannons", "Hull", "Sails", "Sailors", "Load", "Burn res.", "Smoke res.", "Storm res.", "Price"],
            ShipFittingTables.Figureheads.Where(f => element.Length == 0 || f.Element.Equals(element, StringComparison.OrdinalIgnoreCase))
                .OrderBy(f => f.Element).ThenBy(f => f.Level).Select(f => new object?[]
                {
                    Link("item", ShipFittingTables.FigureheadKey(f), context.Name(ShipFittingTables.FigureheadKey(f))),
                    f.Element,
                    f.Level,
                    f.Cannons,
                    f.Hull,
                    f.Sail,
                    f.Sailors,
                    f.Load,
                    f.BurnResist,
                    f.SmokeResist,
                    f.StormResist,
                    context.Data.PriceOf(ShipFittingTables.FigureheadKey(f)),
                }));
    }

    /// <summary>Ship armour of the four families: the flat damage it takes off each hit, durability and price.</summary>
    [GuideTable("sea-armour")]
    private static string SeaArmour(Context context, string args)
        => Table(["Armour", "Type", "Level", "Hull", "Sails", "Ram", "Durability", "Price"],
            ShipFittingTables.Armours.OrderBy(a => a.Family).ThenBy(a => a.Level).Select(a => new object?[]
            {
                Link("item", ShipFittingTables.ArmourKey(a), context.Name(ShipFittingTables.ArmourKey(a))),
                ShipFittingTables.ArmourFamilyName[a.Family],
                a.Level,
                a.Hull,
                a.Sail,
                a.Ram,
                a.Durability,
                context.Data.PriceOf(ShipFittingTables.ArmourKey(a)),
            }));

    /// <summary>Hull colours and sail cloths of the shipyard's dye window: silver, paint and dyes, and the cloth sails take.</summary>
    [GuideTable("sea-dyes")]
    private static string SeaDyes(Context context, string args)
        => Table(["Colour", "Part", "Silver", "Paint and dyes", "Cloth"],
            context.Ships.Dyes.Select(d => new object?[]
            {
                d.Label,
                d.Sail ? "Sails" : "Hull",
                d.Price,
                string.Join(", ", d.Dyes.Select(m => $"{m.Count} x {context.Name(m.Item)}")) is { Length: > 0 } list ? list : "-",
                d.Cloth > 0 ? $"{d.Cloth} x cloth of the ship's level" : "-",
            }));

    /// <summary>The shipyard's supplies (paint, dyes, rebuild timber and metal) and their prices.</summary>
    [GuideTable("sea-supplies")]
    private static string SeaSupplies(Context context, string args)
        => Table(["Article", "Price"],
            context.Ships.Supplies.Where(s => s.Sold).Select(s => new object?[] { context.Name(s.Item) is { Length: > 0 } name ? name : s.Label, s.Price }));
}
