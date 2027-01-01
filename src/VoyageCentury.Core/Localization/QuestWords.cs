using System.Text.RegularExpressions;

namespace VoyageCentury.Core.Localization;

/// <summary>
/// Misspelled words of the 0.70 quest texts, put right in what an English player reads. The texts themselves are read as they stand:
/// look-up, translation tables and the client's own keys go by the original line, so this runs last, on the line that is shown.
/// Single lowercase words only: no name, number, code or key may change, and no sentence of the game stands here (QuestWordsTests).
/// </summary>
public static class QuestWords
{
    public static readonly IReadOnlyDictionary<string, string> Words = new Dictionary<string, string>(StringComparer.Ordinal)
    {
        ["enogh"] = "enough",
        ["dicision"] = "decision",
        ["purifed"] = "purified",
        ["belive"] = "believe",
        ["custome"] = "custom",
        ["expeiment"] = "experiment",
        ["disboarded"] = "disembarked",
        ["sumit"] = "submit",
        ["accepte"] = "accept",
        ["disburden"] = "unload",
        ["derate"] = "lower",
        ["repairation"] = "repairs",
        ["descendent"] = "descendant",
        ["thay"] = "they",
        ["grouched"] = "grumbled",
        ["knowledgable"] = "knowledgeable",
        ["finnaly"] = "finally",
        ["rashed"] = "rash",
        ["groupe"] = "group",
        ["perfowmance"] = "performance",
        ["hided"] = "hide",
        ["harleying"] = "harrying",
        ["properites"] = "properties",
        ["i"] = "I",
    };

    private static readonly Regex Word = new(@"(?<![\w'])[A-Za-z]+(?![\w'])", RegexOptions.CultureInvariant | RegexOptions.Compiled);

    /// <summary>A blank that is missing after a comma or at the end of a sentence ("quicker.And most"). A full stop counts only after a
    /// lowercase word and before a whole word, so that an address, an abbreviated author ("Sieb.et Zucc") or "var.X" stays.</summary>
    private static readonly Regex Tight = new(@"(?<=[a-z]{2}(?<!\b[Vv]ar)[,!?])(?=[A-Za-z])(?!et\b)|(?<=(?<![\w.])(?!var\b)[a-z]{2,}\.)(?=[A-Za-z]+(?:[\s,;'’]|$))",
        RegexOptions.CultureInvariant | RegexOptions.Compiled);

    /// <summary>The line as it is shown; name: the player's own, which stays however he spells it.</summary>
    public static string Correct(string line, string name = "")
    {
        if (line.Length == 0) return line;
        line = Word.Replace(line, found => found.Value != name && Words.TryGetValue(found.Value.ToLowerInvariant(), out string? right) ? Cased(found.Value, right) : found.Value);
        return Tight.Replace(line, " ");
    }

    private static string Cased(string was, string right) => char.IsUpper(was[0]) ? char.ToUpperInvariant(right[0]) + right[1..] : right;
}
