using VoyageCentury.Core.Data;

namespace VoyageCentury.Core.Sessions;

/// <summary>
/// The trade and trade-voyage rules a player meets, in one place so the session (ClientSession.Inventory, SeaWorld.Encounters)
/// and the population simulator (ActivitySimulator.PlanTrade, the voyage's end) read the same numbers: who may buy which goods
/// (Purchasing, US_TRADE, learned from Eloquence points), how much a hold takes by weight, and what pirates on the way demand.
/// </summary>
public static class TradeRules
{
    /// <summary>Goods of level L need Purchasing L (the 0.70 "Purchasing Skill Level insufficient" refusal); level-1 goods are free.</summary>
    public static bool MayPurchase(string goods, int purchasingLevel)
        => ItemCatalog.Number(goods, "Level", 1) <= Math.Max(1, purchasingLevel);

    /// <summary>How many units of the goods the free load takes (weightless goods: <paramref name="most"/>).</summary>
    public static int UnitsByWeight(string goods, double freeLoad, int most)
    {
        float weight = ItemCatalog.Weight(goods);
        return weight <= 0 ? most : (int)Math.Clamp(freeLoad / weight, 0, most);
    }

    /// <summary>The fleet's load (ClientSession.ShipLoadMax): the hull's, the load structure levels, the figurehead and Fishing
    /// Study's +20 a level.</summary>
    public static int HoldLoadMax(int typeLoad, int structureLoad, int levelLoad, int figureheadLoad, int halieutics2)
        => typeLoad + structureLoad * (Math.Max(1, levelLoad) - 1) + figureheadLoad + 20 * halieutics2;

    /// <summary>An encounter's pirate rank for a laden captain: the average level of his goods within the region's ranks.</summary>
    public static int LadenRank(double cargoLevel, int minRank, int maxRank)
        => Math.Clamp((int)Math.Round(cargoLevel), minRank, Math.Max(minRank, maxRank));

    /// <summary>The highest rank that attacks a captain with a ship of this level (EncounterRules.RankCappedByShip).</summary>
    public static int CapByShip(EncounterRules rules, int rank, int shipTier)
        => rules.RankCappedByShip ? Math.Min(rank, Math.Max(1, shipTier)) : rank;

    /// <summary>The rank a ship sighted for a task really has (EncounterRules.QuestShipRankCappedByShip); her name keeps the
    /// rank the task asks for.</summary>
    public static int QuestShipRank(EncounterRules rules, int rank, int shipTier)
        => rules.QuestShipRankCappedByShip ? Math.Min(rank, Math.Max(1, shipTier)) : rank;

    /// <summary>How many pirates attack together (EncounterRules.GroupsFromRank).</summary>
    public static int Attackers(EncounterRules rules, int rank, Random random)
        => rules.GroupsFromRank > 0 && rank >= rules.GroupsFromRank ? 1 + random.Next(0, 3) : 1;

    /// <summary>Pirates whose level is this far below the captain's Sea Battle turn away (SeaWorld.BeginEncounter).</summary>
    public static bool TurnsAway(EncounterRules rules, int seaBattle, int pirateLevel)
        => seaBattle >= pirateLevel + Math.Max(1, rules.ThreatenLevelMargin);

    /// <summary>The silver the pirates demand: per pirate level and ship, less Negotiation's share.</summary>
    public static int Bribe(EncounterRules rules, int pirateLevel, int ships, int negotiation)
        => Math.Max(10, rules.BribeSilverPerLevel * pirateLevel * ships
            * (100 - Math.Clamp(negotiation * rules.NegotiationPercentPerLevel, 0, rules.MaxNegotiationPercent)) / 100);

    /// <summary>Expected encounters on a passage of this many world units (EncounterRules.ChancePercentPer100Units).</summary>
    public static double ExpectedEncounters(EncounterRules rules, double distance)
        => rules.Enabled ? Math.Max(0, distance) / 100.0 * rules.ChancePercentPer100Units / 100.0 : 0;
}
