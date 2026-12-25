namespace OpenVCO.ContentGen;

/// <summary>
/// Potions and ship parts succeed at one flat rate, whatever the skill (owner's decision 2026-12-25). BBO live, checkpoint
/// 20261225T0655Z: Low-level Healing Potion 47 of 77 at Alchemy 1 to 14, Low-level Antidote 7 of 17, Fire Swordfish Figurehead 12 of
/// 20 at Ship-building 1 to 16, no rise with the skill (docs/research/bbo-deep/econ.md). Until then these recipes started at 60 %
/// (Secondary Healing Potion at 70 %, an old guess) and gained 10 % a level up to 95 %, a post-2010 player guide's rule that still holds
/// for Foundry and Sewing. The Reborn ship chests are no article of BBO and keep that rule too.
/// </summary>
public sealed partial class Generator
{
    private const int FlatSuccessPercent = 60;
    private static readonly string[] FlatSuccessSkills = ["SKILL_ALCHEMY", "SKILL_SHIPBUILDING"];

    private void ApplyFlatSuccess()
    {
        int count = 0;
        foreach (RecipeOut recipe in _recipes.Where(r => r.SuccessPercent > 0 && FlatSuccessSkills.Contains(r.Category) && !r.Source.StartsWith(SlotSource, StringComparison.Ordinal)))
        {
            recipe.SuccessPercent = FlatSuccessPercent;
            recipe.FlatSuccess = true;
            int at = recipe.Source.IndexOf("; success ", StringComparison.Ordinal);
            if (at >= 0) recipe.Source = recipe.Source[..at] + $"; success {FlatSuccessPercent}% at every skill level: BBO live, checkpoint 20261225T0655Z [bbo-live], owner's decision 2026-12-25";
            count++;
        }
        _notes.Add($"flat success: {count} potion and ship part recipe(s) at {FlatSuccessPercent}% whatever the skill");
    }
}
