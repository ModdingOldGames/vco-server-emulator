namespace VoyageCentury.Core.Data;

/// <summary>Registers the 0.70 figureheads and ship armour (Data/ShipFittingTables.cs) in the item catalogue and the goods
/// list, so they work before ContentGen is run again (Generator.ShipFittings070.cs writes the same rows plus their
/// makingitem.ini recipes and drawings).</summary>
public static class ShipFittings
{
    /// <summary>Research-era property names an older generated row may still carry for these articles.</summary>
    private static readonly string[] Stale =
        ["AddCannons", "AddHull", "AddSail", "AddSailors", "ResistBurn", "ResistSmoke", "ResistStorm", "UpgradeExp", "ArmourHull", "ArmourSail"];

    public static void Merge(Dictionary<string, Dictionary<string, object>> items)
    {
        foreach ((string key, Dictionary<string, object> properties) in ShipFittingTables.ItemProps())
        {
            if (!items.TryGetValue(key, out Dictionary<string, object>? target))
            {
                items[key] = properties;
                continue;
            }
            foreach (string stale in Stale) target.Remove(stale);
            foreach ((string name, object value) in properties) target[name] = value;
        }
    }

    public static void Register(Dictionary<string, GoodsDefinition> goods)
    {
        foreach (FigureheadRow row in ShipFittingTables.Figureheads)
            Put(goods, ShipFittingTables.FigureheadKey(row), ShipFittingTables.FigureheadPhoto(row), row.Price);
        foreach (ShipArmourRow row in ShipFittingTables.Armours)
            Put(goods, ShipFittingTables.ArmourKey(row), ShipFittingTables.ArmourPhoto(row), row.Price);
    }

    /// <summary>The table's icon and price win over an older research row (which gave every figurehead the swordfish).</summary>
    private static void Put(Dictionary<string, GoodsDefinition> goods, string key, int photo, int price)
    {
        if (!goods.TryGetValue(key, out GoodsDefinition? row)) goods[key] = row = new GoodsDefinition();
        row.Photo = photo;
        row.Price = price;
    }
}
