namespace VoyageCentury.Core.Protocol.Packets;

public static class ViewPackets
{
    public static byte[] Create(int view, int capacity) => ServerPackets.ViewCreate(view, capacity);

    public static byte[] Delete(int view) => ServerPackets.ViewDelete(view);

    public static byte[] AddItem(int view, int index, IReadOnlyDictionary<string, object> values)
        => ServerPackets.ViewAddItem(PropertyTable.Schema, view, index, values);

    public static byte[] UpdateItem(int view, int index, IReadOnlyDictionary<string, object> values)
        => ServerPackets.ViewUpdateItem(PropertyTable.Schema, view, index, values);

    public static byte[] Properties(int view, IReadOnlyDictionary<string, object> values)
        => ServerPackets.ViewProperties(PropertyTable.Schema, view, values);

    public static byte[] RemoveItem(int view, int index) => ServerPackets.ViewRemoveItem(view, index);
}
