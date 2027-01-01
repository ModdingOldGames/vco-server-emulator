using VoyageCentury.Core.Sessions;

namespace VoyageCentury.Core.Data;

/// <summary>What a sunk NPC ship can give besides its named loot table: one place for the sinking itself
/// (ClientSession.ReceiveSeaSpoils) and for the Codex, so that the book cannot say something else than the sea does.</summary>
public static class SeaSpoils
{
    /// <summary>Goods and cloth know ten levels; the ranks above Hades (11-13) carry those of level 10.</summary>
    public static int LevelOf(int rank) => Math.Clamp(rank, 1, 10);

    /// <summary>The cloth of raiders and armed ships of a rank.</summary>
    public static string ClothOf(int rank) => "IDName" + (3834 + LevelOf(rank)).ToString("00000000");
    public const int ClothMax = 2;

    /// <summary>The trade goods of which a pirate smuggler of a rank carries one kind.</summary>
    public static List<string> GoodsOf(GameData data, int rank)
        => data.Items.Goods.Keys
            .Where(name => ItemCatalog.Number(name, "ItemType") == Protocol.Packets.SeaPackets.ItemTypeGoods && ItemCatalog.Number(name, "Level", 1) == LevelOf(rank))
            .OrderBy(name => name, StringComparer.Ordinal).ToList();
    public const int GoodsMax = 3;

    private static string Key(int number) => "IDName" + number.ToString("00000000");

    /// <summary>The provisions of a raider of a rank, for half her crew; null when they are switched off.</summary>
    public static SeaSpoil? ProvisionsOf(SeaCombatData combat, int rank)
    {
        int amount = rank <= 0 ? 0 : combat.RankOf(rank).Sailors * combat.ProvisionCrewPercent / 100;
        return amount > 0 && combat.ProvisionPercent > 0 ? new SeaSpoil([ClientSession.ProvisionItem], amount, amount, combat.ProvisionPercent, "provisions") : null;
    }

    /// <summary>The finds of an ordinary pirate of a rank and kind ("Raiding", "Armed"): each row one roll that gives one of its
    /// articles.</summary>
    public static IEnumerable<SeaSpoil> FindsOf(SeaCombatData combat, int rank, string kind)
    {
        if (rank <= 0 || combat.Finds.Count == 0) yield break;
        SeaFinds finds = combat.Finds.FirstOrDefault(f => f.Rank == rank) ?? combat.Finds.MaxBy(f => f.Rank)!;
        // the article's grade: ten of each family, two numbers apart (the drawing of the next stands between)
        int grade = LevelOf(rank) - 1;
        // the dear pieces first: a bag with one free place takes the gun, not the shot
        if (finds.Guns.Count > 0 && finds.GunPercent > 0) yield return new SeaSpoil(finds.Guns, 1, 1, finds.GunPercent, "gun");
        if (finds.FigureheadPercent > 0) yield return new SeaSpoil([Key(3992 + 2 * grade), Key(4012 + 2 * grade), Key(4032 + 2 * grade)], 1, 1, finds.FigureheadPercent, "figurehead");
        if (finds.ArmourPercent > 0) yield return new SeaSpoil([Key(4052 + 2 * grade), Key(4072 + 2 * grade), Key(4112 + 2 * grade)], 1, 1, finds.ArmourPercent, "ship armour");
        if (finds.FittingPercent > 0) yield return new SeaSpoil([Key(3594 + grade), Key(3604 + grade), Key(3614 + grade), Key(3624 + grade)], 1, 1, finds.FittingPercent, "hook or thrower");
        if (finds.KitPercent > 0) yield return new SeaSpoil(["IDName00004697"], 1, 2, finds.KitPercent, "kit");
        if (finds.ShotMax > 0)
        {
            yield return new SeaSpoil(["IDName00000333"], finds.ShotMin, finds.ShotMax, 100, "shot");
            yield return new SeaSpoil(["IDName00000334"], finds.ShotMin, finds.ShotMax, combat.PiercingPercent, "shot");
            yield return new SeaSpoil(["IDName00000335", "IDName00000336"], finds.ShotMin, finds.ShotMax, combat.CanisterPercent, "shot");
            yield return new SeaSpoil(["IDName00000337", "IDName00000338", "IDName00000339"], finds.ShotMin, finds.ShotMax, combat.QualityShotPercent, "shot");
        }
        // last of all: a ship nearly full or with one free place takes the gear and the shot before the provisions
        if (kind == "Raiding" && ProvisionsOf(combat, rank) is { } provisions) yield return provisions;
    }
}
