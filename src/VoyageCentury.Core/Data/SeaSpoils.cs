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
}
