using VoyageCentury.Core.Persistence;

namespace VoyageCentury.Core.Data;

/// <summary>
/// What a shipyard pays for a used ship. 0.70 has no ship sale: ours (owner's decision 2026-12-26). The price is a share of the
/// silver that went into her, the starter ship's price and the fee of every rebuild step up to her level; timber, metal and
/// other materials count nothing. What she was given with (the first ship of a captain, a gift) was never paid for and counts
/// nothing either, so a sale always returns less silver than was spent.
/// </summary>
public static class ShipSale
{
    /// <summary>
    /// The silver really paid for a ship that is now of <paramref name="tier"/>: the one place that knows it, for whoever sells
    /// one. Ships of saves from before 2026-12-26 do not say that they were free, so a captain's old first ship counts as bought
    /// (up to 200 silver more at a sale; accepted 2026-12-26).
    /// </summary>
    public static long SilverPaid(ShipCatalogData yard, OwnedShip owned, int tier)
    {
        // a company ship says it herself: her price is not the yard's, and it may change after she was bought
        if (owned.Company.Length > 0) return owned.SilverPaid;
        long spent = owned.GiftTier < 0 ? yard.Ships.Where(ship => ship.Tier == 0 && ship.Sold).Select(ship => ship.Price).DefaultIfEmpty(0).Min() : 0;
        for (int step = Math.Max(0, owned.GiftTier) + 1; step <= tier; step++) spent += yard.FindRebuild(step)?.Silver ?? 0;
        if (yard.Find(owned.Model) is { Half: true } half && owned.GiftTier < half.Tier) spent += yard.FindRebuild(half)?.Silver ?? 0;
        return spent;
    }

    public static int Price(ShipCatalogData yard, OwnedShip owned, int tier)
        => (int)Math.Min(int.MaxValue, SilverPaid(yard, owned, tier) * Math.Clamp(yard.Rules.ShipSalePercent, 0, 100) / 100);
}
