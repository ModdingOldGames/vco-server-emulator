using VoyageCentury.Core.Data;
using VoyageCentury.Core.Persistence;
using VoyageCentury.Core.Protocol;

namespace VoyageCentury.Core.Population;

/// <summary>
/// Profession outfits from the merchants (WorldSettings.OutfitVendors, docs/outfit-vendors.md): a captain with a profession buys
/// its own outfit, a level at a time, once it may wear it and has a multiple of the price. Three in ten never do; the others
/// want between twice and five times the price in the purse, so some dress early and some late [our choice]. With the
/// setting off PopulationWorld.Outfits is empty and nothing here ever happens.
/// </summary>
public sealed partial class ActivitySimulator
{
    public const int NoOutfitPercent = 30;

    /// <summary>The share of its silver a bot spends on an outfit, fixed for life; 0 = it never buys one.</summary>
    public static double OutfitShare(PopulationBot bot)
    {
        var random = new Random(bot.Seed ^ 0x0F17);
        return random.Next(100) < NoOutfitPercent ? 0 : 0.2 + 0.3 * random.NextDouble();
    }

    /// <summary>The best outfit piece of the captain's profession that it may wear, that is of a higher level than what it wears, and
    /// that its share of the purse (without the silver set aside for the ship) pays.</summary>
    private GearOffer? NextOutfit(PopulationBot bot, CharacterRecord record, int gearClass)
    {
        if (_world.Outfits.Count == 0 || record.WorkRoute == 0 || OutfitShare(bot) is not (> 0 and var share)) return null;
        bool female = CharacterSex.IsFemale(record);
        string? worn = WornPiece(record, gearClass);
        int level = worn == null ? 0 : ItemCatalog.Number(worn, "Level");
        bool own = worn != null && Data.Outfits!.RouteOf(worn) == record.WorkRoute;
        long budget = (long)(Purse(bot, record) * share);
        Armour? best = _world.Outfits.Where(o => o.Route == record.WorkRoute && o.Piece.GearClass == gearClass).Select(o => o.Piece)
            .Where(p => p.Price <= budget && ForSex(p.Item, female) && MayWear(record, p.Item) && ItemCatalog.Number(p.Item, "Level") is var l && (own ? l > level : l >= level))
            .OrderByDescending(p => p.Level).FirstOrDefault();
        return best == null ? null : new GearOffer(best.Item, best.Price, best.Defence, null);
    }

    /// <summary>The smiths' additional weapons a captain would pay for: only the captains who pay for outfits too, with the same share of
    /// the purse, and only a weapon worth more than <paramref name="worth"/>, the best it has or can get from a shop.</summary>
    private IEnumerable<GearOffer> DearWeapons(PopulationBot bot, CharacterRecord record, string skill, double worth)
    {
        if (_world.DearWeapons.Count == 0 || OutfitShare(bot) is not (> 0 and var share)) return [];
        long budget = (long)(Purse(bot, record) * share);
        return _world.DearWeapons.Where(w => w.Skill == skill && w.Price <= budget && GearWorth(record, w.Item, null, 1) > worth && MayWear(record, w.Item) && HandsFit(bot, record, w.Item))
            .Select(w => new GearOffer(w.Item, w.Price, GearWorth(record, w.Item, null, 1), null));
    }

    /// <summary>What a playing bot would buy now, the most wanted first: clothes, a hat, a weapon.</summary>
    public IEnumerable<(string Item, int Price)> OutfitsWanted(PopulationBot bot, CharacterRecord record)
    {
        foreach (int gearClass in new[] { 2, 3 })
            if (NextOutfit(bot, record, gearClass) is { } piece) yield return (piece.Item, (int)piece.Price);
        if (_world.DearWeapons.Count == 0) yield break;
        string skill = HeldWeaponSkill(bot, record);
        int level = _progress.SkillLevel(record, skill);
        long budget = (long)(Purse(bot, record) * 0.4);
        double worth = _world.Weapons.Where(w => w.Skill == skill && w.Level <= level && w.Price <= budget && HandsFit(bot, record, w.Item))
            .Select(w => GearWorth(record, w.Item, null, 1)).Append(AttackToBeat(bot, record, skill)).Max();
        if (DearWeapons(bot, record, skill, worth).MaxBy(o => o.Stat) is { } weapon) yield return (weapon.Item, (int)weapon.Price);
    }

    /// <summary>A bot in the outfit of another profession changes: into its own profession's piece of that level, else into the best clothes or hat
    /// from the shops that it may wear. Costs nothing. True when it changed.</summary>
    public bool WearOwnProfession(CharacterRecord record)
    {
        bool changed = false, female = CharacterSex.IsFemale(record);
        foreach (int gearClass in new[] { 2, 3 })
        {
            if (WornPiece(record, gearClass) is not { } worn || ProfessionOutfits.Fits(worn, record.WorkRoute)) continue;
            string? other = ProfessionOutfits.Counterpart(worn, record.WorkRoute, female) is { } own && MayWear(record, own) ? own
                : _world.Armours.Where(a => a.GearClass == gearClass && ForSex(a.Item, female) && MayWear(record, a.Item)).OrderByDescending(a => a.Defence).ThenBy(a => a.Item, StringComparer.Ordinal).FirstOrDefault()?.Item;
            if (other == null) continue;
            _progress.Wear(record, other);
            changed = true;
        }
        return changed;
    }

    /// <summary>The captain wears an outfit of its profession and has not outgrown it: other clothes, though they may protect better, are not
    /// worth changing for unless they are of a higher level.</summary>
    private bool KeepsOutfit(CharacterRecord record, string other)
        => _world.Outfits.Count > 0 && record.WorkRoute != 0 && WornPiece(record, RecordProgress.GearClass(other)) is { } worn
           && Data.Outfits!.RouteOf(worn) == record.WorkRoute && ItemCatalog.Number(other, "Level") <= ItemCatalog.Number(worn, "Level");

    private static string? WornPiece(CharacterRecord record, int gearClass)
        => record.Bags != null && record.Bags.TryGetValue(ViewId.Equipped, out Dictionary<int, ItemStack>? worn)
            ? worn.Values.FirstOrDefault(item => RecordProgress.GearClass(item.Name) == gearClass)?.Name : null;
}
