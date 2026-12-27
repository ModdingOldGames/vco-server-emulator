using VoyageCentury.Core.Data;

namespace VoyageCentury.Core.Persistence;

/// <summary>
/// Fourteen drawings teach their recipes since 2026-12-26 (Generator.DrawingsByChineseName); until then these recipes were known
/// with the skill alone, and the level 51 Warrior Hat came with the level 11 hat's drawing. Whoever could make them keeps them for
/// free, bots too (the owner's decision): by the skill level, by a home-made piece he owns, or by the drawing that taught the
/// hat. Once, in the same step as DrawingRefund.
/// </summary>
public static class ConnectedDrawings
{
    private const string Hat51 = "IDName00003806", Hat11 = "IDName00003794";

    public static readonly IReadOnlyList<string> All =
    [
        "IDName00003765", "IDName00003766", "IDName00003769", "IDName00003770", "IDName00003782", "IDName00003783", // clothes
        "IDName00003801", "IDName00003803", Hat51, "IDName00003815", // hats
        "IDName00003779", "IDName00003812", "IDName00003816", // Temple Knight Armor and Helmet, Naval Captain Hat
        "IDName00003733", // Broadaxe
    ];

    /// <summary>Gives the drawings of what the character could make; how many.</summary>
    public static int Keep(CharacterRecord character, Func<CharacterRecord, string, int> skillLevel, RecipeBook book)
    {
        HashSet<string> homeMade = OwnedFullPrice.StacksOf(character).OfType<ItemStack>().Where(piece => !piece.FullPrice || piece.Bonus is { Count: > 0 }).Select(piece => piece.Name).ToHashSet();
        int kept = 0;
        foreach (string drawing in All)
        {
            List<RecipeDefinition> taught = book.TaughtBy(drawing).ToList();
            if (taught.Count == 0) continue;
            bool could = taught.Any(recipe => skillLevel(character, recipe.Category) >= recipe.SkillLevel || homeMade.Contains(recipe.Name)) || drawing == Hat51 && character.Drawings.Contains(Hat11);
            if (could && character.Drawings.Add(drawing)) kept++;
        }
        character.KeptDrawings += kept;
        return kept;
    }
}

public sealed partial class CharacterRecord
{
    /// <summary>Drawings ConnectedDrawings gave, until the player has read it.</summary>
    public int KeptDrawings { get; set; }
}
