namespace VoyageCentury.Core.Protocol.Packets;

public static class TablePackets
{
    public static byte[] Rows(TableDefinition table, IReadOnlyList<object[]> rows) => ServerPackets.TableRows(table, rows);

    public static byte[] UpdateCell(TableDefinition table, int row, int column, object value) => ServerPackets.TableUpdateCell(table, row, column, value);

    public static byte[] DeleteRow(TableDefinition table, int row) => ServerPackets.TableDeleteRow(table, row);

    public static byte[] Clear(TableDefinition table) => ServerPackets.TableClear(table);
}
