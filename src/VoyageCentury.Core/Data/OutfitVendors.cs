using System.Text.Json;
using System.Text.Json.Serialization;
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

    private Dictionary<string, List<int>> _weapons = [];

    /// <summary>The smiths' additional weapons (WeaponVendors.cs), sold at a dear price like the outfits.</summary>
    public IReadOnlyCollection<string> Weapons => _weapons.Keys;

    /// <summary>An outfit or a weapon that only these shelves have.</summary>
    public bool Sells(string item) => _lineOf.ContainsKey(item) || _weapons.ContainsKey(item);

    /// <summary>The profession (CharacterRecord.WorkRoute 1-5) an outfit belongs to, 0 for any other article.</summary>
    public int RouteOf(string item) => _lineOf.TryGetValue(item, out OutfitLine? line) ? line.Route : 0;

    /// <summary>The merchants who sell an outfit piece or one of the weapons, by NPC id.</summary>
    public IReadOnlyList<int> MerchantsOf(string item)
        => _weapons.TryGetValue(item, out List<int>? smiths) ? smiths : !_lineOf.TryGetValue(item, out OutfitLine? line) ? []
            : line.Vendors.Where(v => OutfitVendorTable.LevelOf(item) is var level && level >= v.MinLevel && level <= v.MaxLevel).Select(v => v.Npc).ToList();

    /// <summary>Whose outfits a merchant sells, the widest choice first; empty for any other person.</summary>
    public IReadOnlyList<(OutfitLine Line, OutfitVendor Vendor)> At(int npc)
        => Table.Lines.SelectMany(line => line.Vendors.Where(v => v.Npc == npc).Select(v => (line, v))).OrderByDescending(x => x.v.MaxLevel).ToList();

    /// <summary>"Treasure Hunter (level 25-55), Caribbean Pirate (level 25-35)": whose outfits a merchant sells.</summary>
    public string ProfessionsAt(int npc) => string.Join(", ", At(npc).Select(x => $"{x.Line.Profession} (level {x.Vendor.MinLevel}-{x.Vendor.MaxLevel})"));

    /// <summary>"Tortue (Tailor, level 25-95), Madeira (Tailor, level 25-55)": who sells a profession's outfits, without one merchant.</summary>
    public string ShopsOf(int route, int except = 0, bool levels = true)
        => string.Join(", ", Table.Lines.Where(line => line.Route == route).SelectMany(line => line.Vendors).Where(v => v.Npc != except)
            .Select(v => $"{v.City} ({v.Shop}{(levels ? $", level {v.MinLevel}-{v.MaxLevel}" : "")})"));

    /// <summary>"Royal Military Officer: London (Items Store), Seville (Tailor); ...": all professions in one short list.</summary>
    public string AllShops() => string.Join("; ", Table.Lines.Select(line => $"{line.Profession}: {ShopsOf(line.Route, levels: false)}"));

    /// <summary>The merchant has every level of that profession's outfits, so no other shop has more.</summary>
    public bool HasAll(int npc, int route) => At(npc).Any(x => x.Line.Route == route && x.Vendor.MaxLevel >= x.Line.Vendors.Max(v => v.MaxLevel) && x.Vendor.MinLevel <= x.Line.Vendors.Min(v => v.MinLevel));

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
            // nobody is sent to a merchant this version does not have
            line.Vendors.RemoveAll(vendor => !npcs.TryGetValue(vendor.Npc, out NpcDefinition? there) || there.Shop == null);
            foreach (OutfitVendor vendor in line.Vendors)
            {
                NpcDefinition npc = npcs[vendor.Npc];
                vendor.Shop = npc.Name;
                vendor.City = vendor.Place.EndsWith(" " + npc.Name, StringComparison.Ordinal) ? vendor.Place[..^(npc.Name.Length + 1)] : vendor.Place;
                if (!npc.Shop!.TryGetValue(ViewId.ShopEquip, out List<string>? shelf)) npc.Shop[ViewId.ShopEquip] = shelf = [];
                shelf.AddRange(line.Items.Where(item => OutfitVendorTable.LevelOf(item) is var level && level >= vendor.MinLevel && level <= vendor.MaxLevel && !shelf.Contains(item)));
                vendors++;
            }
        }
        var shop = new OutfitVendors(table) { _weapons = WeaponVendorTable.Read(settings).Install(npcs, items) };
        Log.Info("Content", $"more outfits and weapons in shops: on, {shop.Items.Count} outfit articles at {vendors} merchants, {shop.Weapons.Count} weapons at {shop._weapons.Values.SelectMany(n => n).Distinct().Count()} smiths");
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
    /// <summary>City and shop, "Tortue Tailor"; the merchant himself is found by his id.</summary>
    public string Place { get; set; } = "";
    /// <summary>The two halves of Place, for what the merchants say.</summary>
    [JsonIgnore] public string City { get; set; } = "";
    [JsonIgnore] public string Shop { get; set; } = "";
    public int MinLevel { get; set; }
    public int MaxLevel { get; set; } = int.MaxValue;

    public bool HasLevelOf(string item) => OutfitVendorTable.LevelOf(item) is var level && level >= MinLevel && level <= MaxLevel;
}
