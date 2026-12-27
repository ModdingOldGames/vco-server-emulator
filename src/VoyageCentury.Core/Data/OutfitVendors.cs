using System.Text.Json;
using VoyageCentury.Core.Configuration;
using VoyageCentury.Core.Logging;
using VoyageCentury.Core.Protocol;

namespace VoyageCentury.Core.Data;

/// <summary>
/// The optional shelves of profession outfits (WorldSettings.OutfitVendors, off by default; docs/outfit-vendors.md): tailors,
/// armourers and stores of a few cities sell the outfits of one profession each. Reborn's own choice (owner, 2026-12-26): in
/// 0.70 no shop had them. Only the merchants' price rises (GoodsDefinition.ShopPrice); the base price, on which selling back and
/// the market rest, stays, so a bought outfit never brings a profit. With the setting off nothing of this exists (null).
/// </summary>
public sealed class OutfitVendors
{
    public const string File = "outfit-vendors.json";

    private readonly Dictionary<string, OutfitLine> _lineOf = new(StringComparer.Ordinal);

    private OutfitVendors(OutfitVendorTable table)
    {
        Table = table;
        foreach (OutfitLine line in table.Lines)
            foreach (string item in line.Items) _lineOf[item] = line;
    }

    public OutfitVendorTable Table { get; }

    public IReadOnlyCollection<string> Items => _lineOf.Keys;

    public bool Sells(string item) => _lineOf.ContainsKey(item);

    /// <summary>The profession (CharacterRecord.WorkRoute 1-5) an outfit belongs to, 0 for any other article.</summary>
    public int RouteOf(string item) => _lineOf.TryGetValue(item, out OutfitLine? line) ? line.Route : 0;

    /// <summary>The merchants who sell an outfit piece, by NPC id.</summary>
    public IReadOnlyList<int> MerchantsOf(string item)
        => !_lineOf.TryGetValue(item, out OutfitLine? line) ? []
            : line.Vendors.Where(v => OutfitVendorTable.LevelOf(item) is var level && level >= v.MinLevel && level <= v.MaxLevel).Select(v => v.Npc).ToList();

    /// <summary>The shelves as they are written down, whether the setting is on or not.</summary>
    public static OutfitVendorTable Read(EmulatorSettings settings)
        => JsonSerializer.Deserialize<OutfitVendorTable>(System.IO.File.ReadAllText(Path.Combine(settings.Resolve("data\\game"), File)), EmulatorSettings.Json)
           ?? throw new InvalidDataException($"{File} is empty");

    /// <summary>Puts the outfits on the shelves; null, and nothing touched, when the setting is off.</summary>
    public static OutfitVendors? Install(EmulatorSettings settings, Dictionary<int, NpcDefinition> npcs, ItemData items)
    {
        if (!settings.World.OutfitVendors) return null;
        OutfitVendorTable table = Read(settings);
        int vendors = 0;
        foreach (OutfitLine line in table.Lines)
        {
            // an article this version of the game does not know stays off the shelves
            line.Items.RemoveAll(item => !items.Goods.ContainsKey(item) || ItemCatalog.Find(item) == null || table.PriceOf(item) <= 0);
            foreach (string item in line.Items) items.Goods[item].ShopPrice = table.PriceOf(item);
            foreach (OutfitVendor vendor in line.Vendors)
            {
                if (!npcs.TryGetValue(vendor.Npc, out NpcDefinition? npc) || npc.Shop == null) continue;
                if (!npc.Shop.TryGetValue(ViewId.ShopEquip, out List<string>? shelf)) npc.Shop[ViewId.ShopEquip] = shelf = [];
                shelf.AddRange(line.Items.Where(item => OutfitVendorTable.LevelOf(item) is var level && level >= vendor.MinLevel && level <= vendor.MaxLevel && !shelf.Contains(item)));
                vendors++;
            }
        }
        var shop = new OutfitVendors(table);
        Log.Info("Content", $"profession outfits in shops: on, {shop.Items.Count} articles at {vendors} merchants");
        return shop;
    }
}

public sealed class OutfitVendorTable
{
    /// <summary>What a merchant asks, by the skill level the piece needs.</summary>
    public Dictionary<int, int> ClothesPrices { get; set; } = [];
    public Dictionary<int, int> HatPrices { get; set; } = [];
    public List<OutfitLine> Lines { get; set; } = [];

    public static int LevelOf(string item) => ItemCatalog.Number(item, "NeedSkillLevel");

    public int PriceOf(string item) => (ItemCatalog.Number(item, "Kind") == 4 ? HatPrices : ClothesPrices).GetValueOrDefault(LevelOf(item));
}

/// <summary>The outfits of one profession, both cuts, and who sells them.</summary>
public sealed class OutfitLine
{
    public string Profession { get; set; } = "";
    /// <summary>CharacterRecord.WorkRoute, 1-5.</summary>
    public int Route { get; set; }
    public List<string> Items { get; set; } = [];
    public List<OutfitVendor> Vendors { get; set; } = [];
}

public sealed class OutfitVendor
{
    public int Npc { get; set; }
    /// <summary>For the reader and the guide; the merchant is found by its id.</summary>
    public string Place { get; set; } = "";
    public int MinLevel { get; set; }
    public int MaxLevel { get; set; }
}
