using VoyageCentury.Core.Persistence;

namespace VoyageCentury.Core.Data;

/// <summary>
/// The slots of a character's warehouse (OpenVCO feature, docs/guides/banking.md "Warehouse"): the only place that knows them.
/// It starts at EconomyRules.WarehouseSlots; the captain adds rows for silver, each dearer than the one before, for good and in
/// every town. A row brings no load. The bought rows stand among CharacterRecord.SlotItemsUsed, where the bags and ship chests a
/// character has used stand too: a program from before this feature (0.2.0 on) knows that list, keeps names it does not know and
/// counts nothing for them, so a save that went through an older version still has its rows.
/// </summary>
public static class WarehouseSpace
{
    private const string RowKey = "WAREHOUSE-ROW-";

    /// <summary>A bot adds a row when it owns this many times its price, so it never spends what it needs for gear.</summary>
    public const int BotReserve = 10;

    public static int Rows(CharacterRecord record)
    {
        int rows = 0;
        while (record.SlotItemsUsed.Contains(RowKey + (rows + 1))) rows++;
        return rows;
    }

    public static int Slots(CharacterRecord record, EconomyRules rules) => rules.WarehouseSlots + Rows(record) * rules.WarehouseRowSlots;

    /// <summary>Slots with every row.</summary>
    public static int Most(EconomyRules rules) => rules.WarehouseSlots + rules.WarehouseRowPrices.Length * rules.WarehouseRowSlots;

    /// <summary>Silver for the next row; 0 when the warehouse has all of them.</summary>
    public static int NextPrice(CharacterRecord record, EconomyRules rules)
        => rules.WarehouseRowSlots > 0 ? Math.Max(0, rules.WarehouseRowPrices.ElementAtOrDefault(Rows(record))) : 0;

    /// <summary>Marks the next row as bought. The silver is the caller's business.</summary>
    public static void AddRow(CharacterRecord record) => record.SlotItemsUsed.Add(RowKey + (Rows(record) + 1));

    /// <summary>A bot whose warehouse has no free slot buys the next row, by the players' prices, once it can well afford it.</summary>
    public static bool BotBuys(CharacterRecord record, EconomyRules rules)
    {
        int price = NextPrice(record, rules);
        if (price <= 0 || record.Money < (long)price * BotReserve) return false;
        record.Money -= price;
        AddRow(record);
        return true;
    }
}
