using VoyageCentury.Core.Data;

namespace OpenVCO.ContentGen;

/// <summary>
/// The 0.70 figureheads and ship armour (Data/ShipFittingTables.cs, linked): goods and item properties, so that their
/// makingitem.ini Ship Building recipes (and the drawings they need) are generated instead of skipped as unknown products.
/// </summary>
public sealed partial class Generator
{
    private void BuildShipFittingItems()
    {
        Dictionary<string, Dictionary<string, object>> props = ShipFittingTables.ItemProps();
        foreach (FigureheadRow row in ShipFittingTables.Figureheads)
        {
            string key = ShipFittingTables.FigureheadKey(row);
            if (_client.Name(key) == null) continue;
            EnsureItem(key, ShipFittingTables.FigureheadPhoto(row), row.Price, "Figurehead", 13, row.Level,
                "figurehead: 52pk international data 111405/111410 [medium]; icon by animal [estimate]");
            foreach ((string name, object value) in props[key]) _itemProps[key][name] = value;
            if (_goods.TryGetValue(key, out GoodsOut? goods)) { goods.Photo = ShipFittingTables.FigureheadPhoto(row); goods.Price = row.Price; }
        }
        foreach (ShipArmourRow row in ShipFittingTables.Armours)
        {
            string key = ShipFittingTables.ArmourKey(row);
            if (_client.Name(key) == null) continue;
            EnsureItem(key, ShipFittingTables.ArmourPhoto(row), row.Price, "Ship Armor", 13, row.Level,
                "ship armour: WikiHouse ShipItem/Armour 2007 [high]; icon 130301 + 10 x family [estimate]");
            foreach ((string name, object value) in props[key]) _itemProps[key][name] = value;
            if (_goods.TryGetValue(key, out GoodsOut? goods)) { goods.Photo = ShipFittingTables.ArmourPhoto(row); goods.Price = row.Price; }
        }
    }
}
