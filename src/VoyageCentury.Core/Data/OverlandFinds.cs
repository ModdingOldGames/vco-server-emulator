using VoyageCentury.Core.Persistence;

namespace VoyageCentury.Core.Data;

/// <summary>An article that has no other source and lies in the last chest of a city (data/game/overland/gear.json; the owner, 2026-12-28).</summary>
public sealed class OverlandGear
{
    public string Item { get; set; } = "";
    /// <summary>How often it comes up beside the others of its city.</summary>
    public int Weight { get; set; } = 1;
    public string Why { get; set; } = "";
}

/// <summary>data/game/overland/gear.json: which finds lie in whose last chest, and how much better a copy from a longer road is.</summary>
public sealed class OverlandGearFile
{
    /// <summary>The chance of one such article in the last chest, by the length of the road.</summary>
    public Dictionary<int, int> ChestPercent { get; set; } = [];
    /// <summary>The same after the harder last fight, for the lengths that offer one.</summary>
    public Dictionary<int, int> HardChestPercent { get; set; } = [];
    public Dictionary<string, List<OverlandGear>> Found { get; set; } = [];
    /// <summary>What a shop pays for one of them, in percent of its price: like every found piece (FoundGoods) far below the usual half.</summary>
    public int SalePercent { get; set; } = 5;
    /// <summary>Our values of articles that had no source left, over those of the catalogue (ItemCatalog): article, property, value.</summary>
    public Dictionary<string, Dictionary<string, int>> Values { get; set; } = [];
    /// <summary>Points of its own that a copy brings from a road of so many stops, over the article's values: article, stops, value (AddAT, AddDF, AddHitRatio ...).</summary>
    public Dictionary<string, Dictionary<int, Dictionary<string, int>>> Points { get; set; } = [];
}

/// <summary>What a stop leaves in the bag. The same rules for players and for the bots of the simulated world.</summary>
public static class OverlandFinds
{
    /// <summary>A piece not owned yet comes up this many times as often as a better copy of an owned one [ours].</summary>
    public const int MissingWeight = 3;

    private static OverlandGearFile _file = new();
    private static HashSet<string> _given = [];
    internal static void Use(OverlandGearFile file)
    {
        _file = file;
        _given = [.. file.Values.Keys, .. file.Points.Keys, .. file.Found.Values.SelectMany(g => g).Select(g => g.Item)];
    }

    /// <summary>A reward of the roads: nobody has it who has not been on one, so it is no ordinary gear of its level.</summary>
    public static bool Given(string item) => _given.Contains(item);

    public static T? Weighted<T>(IReadOnlyCollection<T> of, Func<T, int> weight, Random dice) where T : class
    {
        int all = of.Sum(o => Math.Max(0, weight(o)));
        if (all <= 0) return null;
        int at = dice.Next(all);
        foreach (T one in of)
            if ((at -= Math.Max(0, weight(one))) < 0) return one;
        return null;
    }

    public static int Amount(LootDrop drop, Random dice)
        => drop.AmountMax > drop.Amount ? dice.Next(Math.Max(1, drop.Amount), drop.AmountMax + 1) : Math.Max(1, drop.Amount);

    /// <summary>Two different goods of the country, each as likely as its ChancePercent says beside the others'.</summary>
    public static List<(string Item, int Amount)> Chest(OverlandTrip trip, Random dice)
    {
        var left = trip.Goods.ToList();
        var found = new List<(string, int)>();
        while (found.Count < 2 && Weighted(left, g => g.ChancePercent, dice) is { } goods)
        {
            left.Remove(goods);
            found.Add((goods.Item, Amount(goods, dice)));
        }
        return found;
    }

    /// <summary>One of the country's own pieces: what is missing first of all; now and then a better copy of what came from a shorter road.
    /// With everything found a drawing, which can be sold.</summary>
    public static OverlandPiece? Piece(OverlandTrip trip, OverlandStop stop, OverlandPast past, int stops, Random dice)
    {
        int Weight(OverlandPiece piece)
            => !past.Pieces.Contains(piece.Item) ? MissingWeight : PointsOf(piece.Item, stops) != null && past.Longest.GetValueOrDefault(piece.Item, 5) < stops ? 1 : 0;
        return trip.Pieces.Find(p => p.Item == stop.Piece && Weight(p) == MissingWeight) ?? Weighted(trip.Pieces, Weight, dice)
            ?? Weighted(trip.Pieces, p => p.Kind == "recipe" ? 1 : 0, dice); // the drawings alone can be sold
    }

    public static void Remember(OverlandPast past, string piece, int stops)
    {
        if (!past.Pieces.Contains(piece)) past.Pieces.Add(piece);
        past.Longest[piece] = Math.Max(stops, past.Longest.GetValueOrDefault(piece));
    }

    /// <summary>The article without another source that lies in this last chest, or null.</summary>
    public static string? Gear(OverlandTrip trip, int stops, Random dice, bool hard = false)
        => dice.Next(100) < GearChance(trip, stops, hard) ? Weighted(trip.Gear, g => g.Weight, dice)?.Item : null;

    public static int GearChance(OverlandTrip trip, int stops, bool hard)
        => trip.Gear.Count == 0 ? 0 : hard && _file.HardChestPercent.TryGetValue(stops, out int more) ? more : _file.ChestPercent.GetValueOrDefault(stops);

    public static IReadOnlyDictionary<string, int>? PointsOf(string item, int stops)
        => _file.Points.GetValueOrDefault(item)?.GetValueOrDefault(stops) is { Count: > 0 } points ? points : null;

    /// <summary>The copy a road of so many stops gives.</summary>
    public static ItemStack Copy(string item, int amount, int stops)
        => new() { Name = item, Amount = amount, Bonus = PointsOf(item, stops) is { } points ? new Dictionary<string, int>(points) : null };

    /// <summary>One article without another source as the last chest gives it: a shop pays little for it.</summary>
    public static ItemStack GearCopy(string item, int stops, int price)
    {
        ItemStack copy = Copy(item, 1, stops);
        copy.SellsFor = (int)Math.Max(1, (long)price * _file.SalePercent / 100);
        return copy;
    }

    /// <summary>The road a copy with points of its own comes from, for its tooltip; 0 when it is none of ours.</summary>
    public static int RoadOf(ItemStack copy)
        => copy.Bonus is { Count: > 0 } bonus && _file.Points.GetValueOrDefault(copy.Name) is { } roads
            ? roads.FirstOrDefault(r => r.Value.Count == bonus.Count && r.Value.All(p => bonus.GetValueOrDefault(p.Key) == p.Value)).Key : 0;
}
