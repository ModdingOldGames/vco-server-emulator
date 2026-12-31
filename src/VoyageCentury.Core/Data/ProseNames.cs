using System.Text.RegularExpressions;

namespace VoyageCentury.Core.Data;

/// <summary>
/// Whether a word of a quest's prose means a person. The 0.70 world has people called Alexandria, King, White, Bear, Hand or Even, so a
/// bare search for names made links of towns, monsters and plain words: "Go to Alexandria" led to a woman in the Athens suburb.
/// </summary>
public static class ProseNames
{
    // names of towns as the 0.70 texts write them where the scene is called otherwise ("Alexander City")
    private static readonly HashSet<string> Towns = new(StringComparer.OrdinalIgnoreCase) { "Alexandria" };

    // people whose name is an ordinary word of the 0.70 quest texts; their own quests name them by Giver, ReturnTo or Target
    private static readonly HashSet<string> Words = new(StringComparer.OrdinalIgnoreCase)
        { "King", "White", "Imperial", "Hand", "Bear", "Wolf", "Saint", "Even", "Lisa", "Chun", "Meng", "Explorer", "The Merchant", "The Tiger", "Vane", "Bishop" };

    /// <summary>A person the prose may be searched for: not one of an expedition or a story's own copy, whom no road leads to.</summary>
    public static bool Searchable(NpcDefinition npc) => npc.Name.Length >= 4 && npc.Scene is < 1_900_000 or >= 1_990_000 and <= 1_990_999
        && !Towns.Contains(npc.Name) && !Words.Contains(npc.Name);

    /// <summary>The name stands in the text as a word of its own and is not the start of a longer name ("Linen Fabric", "Wolf Lord").
    /// A role goes before the name it belongs to: "Governor General Antonio", "Missionary Clark".</summary>
    public static bool Names(string text, NpcDefinition npc)
        => text.Contains(npc.Name, StringComparison.Ordinal)
            && Regex.IsMatch(text, @"(?<!\w)" + Regex.Escape(npc.Name) + @"(?!\w)" + (npc.PersonalName.Length > 0 ? "" : @"(?! \p{Lu})"));
}
