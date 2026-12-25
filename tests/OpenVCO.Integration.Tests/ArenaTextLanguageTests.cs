using System.Text.RegularExpressions;
using OpenVCO.Formats.I18n;
using VoyageCentury.Core.Localization;
using VoyageCentury.Core.Sessions;
using Xunit;

namespace OpenVCO.Integration.Tests;

/// <summary>
/// The arena's lines are put together from several facts (names, score, seconds). A piece of a sentence that no table knew
/// stayed English in the middle of the translation ("Arenakampf: Ann gegen Ben! 60 seconds to prepare, then 5 Minuten").
/// </summary>
public sealed class ArenaTextLanguageTests
{
    private static readonly Localizer Local = Localizer.ForRoot(TestEnvironment.RepositoryRoot, "", new Dictionary<string, string>());

    private static readonly Regex English = new(@"\b(seconds?|prepare|then|best of|rounds?|party|against|knock|closes|tie|broken|lower|runner|queue|goes|nobody|wins|standings|heroes|defeats|dealt|damage|opponent|waits?|entered|(?-i:land)|sea|now|opens|Friday|Saturday|Sunday|War God)\b", RegexOptions.IgnoreCase);

    public static TheoryData<string> Tongues => ["de", "fr", "es", "tr", "zh"];

    private static IEnumerable<string> Lines()
    {
        foreach (bool team in new[] { false, true })
            yield return ArenaDirectory.StartText(team ? "Ann's party (2) against Ben's party (2)" : "Ann against Ben", team);
        foreach (string how in new[] { "Ann defeats Ben", "Time is up, Ann dealt more damage" })
            yield return ArenaDirectory.RoundText(how, 2, "Ann", "1:0");
        yield return ArenaDirectory.RoundText("Time is up with even damage", 2, null, "0:0");
        yield return "Ann's party (2) waits for a rival party of the same size.";
        foreach (bool sea in new[] { false, true }) yield return ArenaDirectory.EnteredText("Ann", "Ann's party", sea);
        yield return ArenaDirectory.RomanCloseText("Ann", "European War God", 4, null);
        yield return ArenaDirectory.RomanCloseText("Ann", "European War God", 4, 25);
        string ten = string.Join(", ", Enumerable.Range(1, 10).Select(i => $"{i}. AndersVidal {12 - i}"));
        yield return $"Roman Arena standings: {ten}";
        yield return $"Heroes of the arena: {ten}";
        yield return "The Roman Arena opens Friday, Saturday, Sunday 20:00-22:00.";
        for (int type = 0; type < 4; type++)
        {
            yield return ArenaDirectory.CupWonText("Ann", ArenaDirectory.TypeName(type), "Ben");
            yield return ArenaDirectory.CupWonText("Ann's party", ArenaDirectory.TypeName(type), "");
        }
    }

    [Theory]
    [MemberData(nameof(Tongues))]
    public void No_piece_of_an_arena_line_stays_english(string language)
    {
        Translator text = Local.Of(language);
        int preparation = ArenaDirectory.PrepSeconds;
        var faults = new List<string>();
        try
        {
            foreach (int seconds in new[] { 60, 0 })
            {
                ArenaDirectory.PrepSeconds = seconds;
                foreach (string line in Lines())
                {
                    string told = text.Translate(line);
                    if (told == line || English.IsMatch(told)) faults.Add($"{line} -> {told}");
                }
            }
        }
        finally
        {
            ArenaDirectory.PrepSeconds = preparation;
        }
        Assert.True(faults.Count == 0, language + "\n" + string.Join("\n", faults));
    }
}
