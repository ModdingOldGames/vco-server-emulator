using System.Text.Json;
using VoyageCentury.Core.Configuration;
using VoyageCentury.Core.Protocol;

namespace VoyageCentury.Core.Data;

/// <summary>
/// The additional weapons of the smiths (data/game/weapon-vendors.json, docs/outfit-vendors.md), on the same switch as the profession
/// outfits (owner, 2026-12-27): the smiths and cities are BBO's, stats and prices our own. An article here is never better than the median
/// of our weapons of its kind and level. The articles exist whether the switch is on or not, so a bought one stays.
/// </summary>
public sealed class WeaponVendorTable
{
    public const string File = "weapon-vendors.json";

    /// <summary>What a smith asks, by the skill level the weapon needs; the base price (items.json) stays below it.</summary>
    public Dictionary<int, int> Prices { get; set; } = [];
    public List<WeaponLine> Lines { get; set; } = [];
    /// <summary>Articles other shops sell too, at their usual price, on more shelves.</summary>
    public List<WeaponLine> More { get; set; } = [];

    /// <summary>The table as it is written down, whether the setting is on or not.</summary>
    public static WeaponVendorTable Read(EmulatorSettings settings)
        => JsonSerializer.Deserialize<WeaponVendorTable>(System.IO.File.ReadAllText(Path.Combine(settings.Resolve("data\\game"), File)), EmulatorSettings.Json)
           ?? throw new InvalidDataException($"{File} is empty");

    public int PriceOf(string item) => Prices.GetValueOrDefault(OutfitVendorTable.LevelOf(item));

    /// <summary>Puts the weapons behind what the smiths have already and returns who sells which; the shelves of articles that are sold
    /// elsewhere too (More) are not in it.</summary>
    internal Dictionary<string, List<int>> Install(Dictionary<int, NpcDefinition> npcs, ItemData items)
    {
        var sellers = new Dictionary<string, List<int>>(StringComparer.Ordinal);
        foreach (WeaponLine line in Lines)
        {
            line.Items.RemoveAll(item => !items.Goods.ContainsKey(item) || ItemCatalog.Find(item) == null || PriceOf(item) <= 0);
            foreach (string item in line.Items)
            {
                items.Goods[item].ShopPrice = PriceOf(item);
                sellers[item] = [];
            }
            Stock(line, npcs, (item, npc) => sellers[item].Add(npc));
        }
        foreach (WeaponLine line in More)
        {
            line.Items.RemoveAll(item => !items.Goods.ContainsKey(item));
            Stock(line, npcs, (_, _) => { });
        }
        return sellers;
    }

    private static void Stock(WeaponLine line, Dictionary<int, NpcDefinition> npcs, Action<string, int> sold)
    {
        line.Vendors.RemoveAll(vendor => !npcs.TryGetValue(vendor.Npc, out NpcDefinition? there) || there.Shop == null);
        foreach (OutfitVendor vendor in line.Vendors)
        {
            Dictionary<int, List<string>> shop = npcs[vendor.Npc].Shop!;
            if (!shop.TryGetValue(ViewId.ShopEquip, out List<string>? shelf)) shop[ViewId.ShopEquip] = shelf = [];
            foreach (string item in line.Items.Where(vendor.HasLevelOf))
            {
                if (!shelf.Contains(item)) shelf.Add(item);
                sold(item, vendor.Npc);
            }
        }
    }
}

public sealed class WeaponLine
{
    public string Name { get; set; } = "";
    public List<string> Items { get; set; } = [];
    public List<OutfitVendor> Vendors { get; set; } = [];
}
