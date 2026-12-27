using VoyageCentury.Core.Persistence;

namespace VoyageCentury.Core.Data;

/// <summary>
/// Profession outfits and hats ask for their profession (item property NeedWork, data/game/outfit-professions.csv; 0.70's tooltip line
/// "Profession Requirement"). What a captain wears stays on until he takes it off; only putting it on asks (ClientSession.MayWear).
/// docs/outfit-professions.md.
/// </summary>
public static class ProfessionOutfits
{
    /// <summary>The five professions by number (CharacterRecord.WorkRoute), as the texts name them; "" for none.</summary>
    private static readonly string[] Names = ["", "Royal Military Officer", "Imperial Guardian", "Caribbean Pirate", "Treasure Hunter", "Armed Businessman"];

    public static string NameOf(int route) => route is >= 1 and <= 5 ? Names[route] : "";

    /// <summary>The profession of a full name such as "Empery Guardian / Imperial Guardian"; 0 for none.</summary>
    public static int RouteNamed(string profession) => Math.Max(0, Array.FindIndex(Names, 1, name => profession.Contains(name, StringComparison.OrdinalIgnoreCase)));

    /// <summary>The profession a garment or hat belongs to, 0 for clothes anybody may wear and for any other article.</summary>
    public static int RouteOf(string item) => ItemCatalog.Number(item, "Kind") is 3 or 4 ? ItemCatalog.Number(item, "NeedWork") : 0;

    public static bool Fits(string item, int route) => RouteOf(item) is var asks && (asks == 0 || asks == route);

    /// <summary>The same thing for another profession: garment for garment, hat for hat, of the same level, cut for this sex; null when that
    /// profession has none.</summary>
    public static string? Counterpart(string item, int route, bool female)
        => RouteOf(item) == 0 || route == 0 ? null
            : ItemCatalog.Names.Where(other => RouteOf(other) == route && ItemCatalog.Number(other, "Kind") == ItemCatalog.Number(item, "Kind")
                    && ItemCatalog.Number(other, "NeedSkillLevel") == ItemCatalog.Number(item, "NeedSkillLevel") && ItemSex.Fits(ItemCatalog.NeedSex(other), female))
                .Order(StringComparer.Ordinal).FirstOrDefault();

    /// <summary>Turns a piece into its counterpart. It is as worn as before and never brings more silver than the piece given for it.</summary>
    public static void Exchange(ItemStack piece, string counterpart, int photo, int sellsFor)
    {
        int most = ItemCatalog.Number(piece.Name, "DFGMax"), now = ItemCatalog.Number(counterpart, "DFGMax");
        piece.Name = counterpart;
        piece.Photo = photo;
        piece.Wear = most > 0 ? Math.Min(now, piece.Wear * now / most) : 0;
        piece.MaxLoss = most > 0 ? Math.Min(now, piece.MaxLoss * now / most) : 0;
        piece.SellsFor = sellsFor;
    }
}
