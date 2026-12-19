namespace VoyageCentury.Core.Data.Codex;

/// <summary>
/// The guide each low-level quest points to (docs/codex.md "Quest links"): the newbie and profession chain 740-766, the
/// Newbie Guide quests 614-617, the Athens novice tasks and the prologue. The Voyage Log shows a "Codex: &lt;guide&gt;" line
/// under the quest text (the 0.70 text itself is not changed) and the quest page links the guide.
/// </summary>
public static class CodexQuestLinks
{
    private static readonly Dictionary<int, string> Guides = new()
    {
        // Prologue (the Mystic's captain) and the Athens novice tasks
        [24100] = "getting-started", [1101] = "sailing", [1104] = "sailing", [1105] = "sailing", [1107] = "sea-combat",
        [1108] = "sea-combat", [1109] = "sea-combat", [24101] = "getting-started",
        [1000] = "getting-started", [1001] = "ship-stats", [1002] = "getting-started", [1003] = "trading", [1004] = "sailing",
        [1005] = "sea-combat", [1006] = "reputation",
        [111] = "trading", [112] = "trading", [113] = "trading", [114] = "trading", [115] = "trading", [116] = "sailing", [117] = "sailing",
        // Newbie Guide
        [614] = "skills", [615] = "land-combat", [616] = "trading", [617] = "sea-combat",
        // Profession Mentor chain
        [740] = "professions", [741] = "skills", [742] = "land-combat", [743] = "getting-started", [744] = "land-combat",
        [745] = "land-combat", [746] = "gathering", [747] = "gathering", [748] = "skills", [749] = "land-combat",
        [750] = "trading", [751] = "sailing", [752] = "trading", [753] = "trading", [754] = "skills", [755] = "banking",
        [756] = "sea-combat", [757] = "sea-combat", [758] = "skills", [759] = "sea-combat", [760] = "sea-combat",
        [761] = "land-combat", [762] = "land-combat", [763] = "sea-combat", [764] = "exploration", [765] = "land-combat",
        [766] = "sea-combat",
    };

    public static string? GuideOf(int quest) => Guides.GetValueOrDefault(quest);

    public static IReadOnlyDictionary<int, string> All => Guides;
}
