using OpenVCO.Bots.Knowledge;
using VoyageCentury.Core.Configuration;
using VoyageCentury.Core.Sessions;

namespace VoyageCentury.Core.Data;

/// <summary>
/// Which articles do something on a right-click in the bag. The tip offered "Right-click: use" for every article of the common
/// type, also for those the server only answers with "This article cannot be used directly." (Turkey Pie, poisons, shot, the
/// upgrade stones: Soldier96 2026-12-26, ITEM-10). ItemProperties marks them NoUse and the client leaves the line out.
/// One line here for every branch of ClientSession.UseItem; ItemUseTests runs UseItem over all articles and compares.
/// </summary>
public static class ItemUse
{
    private static Func<string, bool>? _works;

    /// <summary>Does a right-click on it do anything? (True until the game data is loaded.)</summary>
    public static bool Works(string item) => _works?.Invoke(item) ?? true;

    internal static void Define(EmulatorSettings settings, GameData data)
    {
        PetCatalog pets = PetCatalog.For(settings);
        RecipeBook recipes = RecipeBook.For(settings);
        TreasureBook treasures = TreasureBook.For(settings);
        PackAnimalCatalog packs = PackAnimalCatalog.For(settings);
        HashSet<string> flags = SeaContent.Load(settings).ProtectingFlags.Where(flag => flag.Value > 0).Select(flag => flag.Key).ToHashSet();
        _works = item => data.HealOf(item) > 0 || data.SpOf(item) > 0
            || item == LetterPaper.Name || item == ClientSession.ProvisionItem
            || BagSpace.Find(item) != null
            || ClientSession.IsDiscoveryChart(item) || ClientSession.CrewKitCapacity(item) > 0
            || pets.ByWhistle.ContainsKey(item) || pets.Item(item) != null || item == ClientSession.MeatItem
            || flags.Contains(item) || SeaWeapons.Mine(item) != null
            || data.Buffs.ForItem(item) != null
            || Crops070.BySeed(item) != null
            || packs.Piece(item) != null // goes onto the pack animal
            || recipes.IsDrawing(item) || treasures.MapLevel(item) > 0
            || item is ClientSession.MagicalFlute or ClientSession.DevilsFlask
            || ClientSession.IsSeaMermaid(item) // up at the bow and down again
            || ClientSession.Antidotes.Contains(item);
    }
}
