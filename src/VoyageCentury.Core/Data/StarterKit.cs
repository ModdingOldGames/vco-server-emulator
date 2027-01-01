using OpenVCO.Protocol;
using VoyageCentury.Core.Persistence;

namespace VoyageCentury.Core.Data;

/// <summary>
/// The gear a new character finds in the bag (items.json StarterEquipment), for players and bots alike. The list names both
/// cuts of a garment, and each character gets the one of its sex: until 0.4.1 the list held the men's dress alone, and women
/// got that. Arabian characters get the European dress too: of the Arabian Casual Dress (IDName00000645 to 648) 0.70 has the
/// names only, no picture, no model and no values.
/// </summary>
public static class StarterKit
{
    /// <summary>The sex an article of the kit is for, null for everyone.</summary>
    public static int? SexOf(GameData data, string article) => ItemCatalog.NeedSex(article) ?? ItemSex.Of(data.NameOf(article));

    /// <summary>Fresh copies of the gear a new character of this sex gets, in the order of the list.</summary>
    public static IEnumerable<ItemStack> Equipment(GameData data, bool female)
        => data.Items.StarterEquipment.Where(item => ItemSex.Fits(SexOf(data, item.Name), female)).Select(item => item.Clone());

    /// <summary>
    /// A woman from before 0.4.1 gets the women's cut for the men's dress she was handed: one piece, the worn one first, else
    /// the first in the bag. Cell, wear and improvement stay. Looked for once per character; one she no longer carries is
    /// not replaced. The cell, or view 0 when nothing changed.
    /// </summary>
    public static (int View, int Slot) CutForWoman(GameData data, CharacterRecord record)
    {
        if (record.StarterCutSettled || !CharacterSex.IsFemale(record)) return default;
        record.StarterCutSettled = true;
        foreach (ItemStack handed in data.Items.StarterEquipment.Where(item => SexOf(data, item.Name) == ItemSex.Male))
        {
            if (ItemSex.OtherCut(handed.Name, true, data.NameOf) is not { } cut) continue;
            foreach (int view in new[] { ViewId.Equipped, ViewId.BagEquip })
                foreach ((int slot, ItemStack item) in (record.Bags?.GetValueOrDefault(view) ?? []).OrderBy(pair => pair.Key))
                    if (item.Name == handed.Name)
                    {
                        (item.Name, item.Photo) = (cut, data.PhotoOf(cut));
                        return (view, slot);
                    }
        }
        return default;
    }
}
