using VoyageCentury.Core.Persistence;
using VoyageCentury.Core.Sessions;

namespace VoyageCentury.Core.Data;

/// <summary>
/// What the finished masts and helms of Ship-building are for [ours, owner's decision 2026-12-26: no 0.70 source says it; there a
/// rebuild asks for silver, timber and metal alone]. A shipwright fits a Level N Mast (more sail health) and a Level N Helm (a
/// faster turn) onto a ship of level N, free of charge and in port only; they are used up, belong to that ship and are gone at
/// her next rebuild. Always optional: FleetRules.RebuildShipParts stays 0. Shared by ClientSession.ShipParts.cs and the
/// population's ActivitySimulator; other captains' ships of the world (NPC, company) have none.
/// </summary>
public static class ShipParts
{
    public const string Mast = "Mast", Helm = "Helm";

    /// <summary>The biggest masts and helms there are; ships of level 11 and 12 take these.</summary>
    public const int HighestLevel = 10;

    /// <summary>The level of the parts a ship of <paramref name="tier"/> takes; 0 for the beginner ship, which takes none.</summary>
    public static int LevelFor(int tier) => Math.Clamp(tier, 0, HighestLevel);

    /// <summary>The article a ship of <paramref name="tier"/> takes as her mast or helm; null when there is none.</summary>
    public static string? KeyFor(GameData data, string part, int tier) => LevelFor(tier) is > 0 and var level ? ShipRebuildRules.PartKey(data, part, level) : null;

    public static int Fitted(OwnedShip ship, string part) => part == Mast ? ship.Mast : ship.Helm;

    public static int Percent(FleetRules rules, string part) => part == Mast ? rules.MastSailPercent : rules.HelmTurnPercent;

    /// <summary>Marks the part as fitted.</summary>
    public static void Fit(OwnedShip ship, string part, int level)
    {
        if (part == Mast) ship.Mast = level;
        else ship.Helm = level;
    }

    /// <summary>A rebuild takes both off: the new ship needs new ones.</summary>
    public static void Clear(OwnedShip ship) => (ship.Mast, ship.Helm) = (0, 0);

    /// <summary>The ship's whole sail health (type, attribute levels, figurehead) with what a fitted mast adds.</summary>
    public static int SailMax(FleetRules rules, OwnedShip ship, int sail) => ship.Mast > 0 ? sail + sail * rules.MastSailPercent / 100 : sail;

    /// <summary>What a fitted helm adds to the rate of turn, in percent.</summary>
    public static int TurnPercent(FleetRules rules, OwnedShip ship) => ship.Helm > 0 ? rules.HelmTurnPercent : 0;

    /// <summary>The sails after the maximum changed: the same share as before, full stays full, torn stays torn.</summary>
    public static int SameShare(int sail, int oldMax, int newMax)
        => sail < 0 ? sail : sail >= oldMax || oldMax <= 0 ? newMax : (int)((long)sail * newMax / oldMax);
}
