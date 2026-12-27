namespace VoyageCentury.Core.Protocol.Packets;

public static class ViewPackets
{
    public static byte[] Create(int view, int capacity) => ServerPackets.ViewCreate(view, capacity);

    public static byte[] Delete(int view) => ServerPackets.ViewDelete(view);

    public static byte[] AddItem(int view, int index, IReadOnlyDictionary<string, object> values)
        => ServerPackets.ViewAddItem(PropertyTable.Schema, view, index, AsCarried(view, values));

    /// <summary>Trade goods in the bag, the storages, the spoils window, a booth and the auction house show what they weigh there and
    /// in the bag of whoever buys them, not a bale's weight.</summary>
    private static IReadOnlyDictionary<string, object> AsCarried(int view, IReadOnlyDictionary<string, object> values)
    {
        if (view is not (ViewId.BagEquip or ViewId.BagArticle or ViewId.BagItems or ViewId.Warehouse or Sessions.ClientSession.SpoilsView
                or Sessions.ClientSession.StallView or Sessions.ClientSession.FindBoothView or Sessions.ClientSession.AuctionResultsView
                or Sessions.ClientSession.AuctionConsignView or Sessions.ClientSession.AuctionOwnView)
            || !values.TryGetValue("Name", out object? name) || name is not string item || !values.ContainsKey("Weight")) return values;
        float carried = Data.ItemCatalog.CarriedWeight(item);
        return carried >= Data.ItemCatalog.Weight(item) ? values : new Dictionary<string, object>(values) { ["Weight"] = carried };
    }

    public static byte[] UpdateItem(int view, int index, IReadOnlyDictionary<string, object> values)
        => ServerPackets.ViewUpdateItem(PropertyTable.Schema, view, index, values);

    public static byte[] Properties(int view, IReadOnlyDictionary<string, object> values)
        => ServerPackets.ViewProperties(PropertyTable.Schema, view, values);

    public static byte[] RemoveItem(int view, int index) => ServerPackets.ViewRemoveItem(view, index);
}
