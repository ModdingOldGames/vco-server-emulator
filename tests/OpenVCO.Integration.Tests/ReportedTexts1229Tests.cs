using System.Text.RegularExpressions;
using OpenVCO.Formats.I18n;
using VoyageCentury.Core.Data;
using VoyageCentury.Core.Localization;
using VoyageCentury.Core.Sessions;
using Xunit;
using Xunit.Abstractions;

namespace OpenVCO.Integration.Tests;

/// <summary>The texts players reported as English or half English in a Turkish game (bug pack 10: UI-16, TEXT-05), in every language, as the
/// server or the client shows them.</summary>
[Collection("server")]
public sealed class ReportedTexts1229Tests(ServerFixture fixture, ITestOutputHelper output)
{
    public static TheoryData<string> Others => new() { "de", "fr", "es", "tr", "zh" };

    [ClientInstallTheory]
    [MemberData(nameof(Others))]
    public void The_rulers_terms_for_a_title_are_whole_sentences(string language)
    {
        ServerContext context = fixture.Server!.Context;
        Translator t = Localizer.ForRoot(TestEnvironment.RepositoryRoot, context.Settings.ResourcePath, context.Data.Strings).Of(language);
        NobilityRules rules = context.Data.Rules.Nobility;
        var bad = new List<string>();
        foreach (string nation in rules.Courts.Select(c => c.Nation).Distinct())
            for (int rank = 1; rank <= rules.MaxRank; rank++)
            {
                string title = rules.Title(rank, rules.Ladder(nation));
                foreach (string english in new[]
                {
                    $"The title of {title} asks for {rules.Reputation(rank)} reputation, {rules.Amity(rank)} amity with {nation} and a fee of {rules.Fee(rank):N0} silver coins.",
                    $"The title of {title} asks for {rules.Reputation(rank)} reputation and a fee of {rules.Fee(rank):N0} silver coins.",
                    $"You are a {title} with 1200 reputation and 52 amity with {nation}.",
                    $"Apply for the title of {title}",
                })
                {
                    string got = t.Translate(english);
                    if (got == english || Regex.IsMatch(got, @"\b(the|title of|asks|fee|silver|coins|and a|with|amity|reputation|Apply)\b", RegexOptions.IgnoreCase)) bad.Add(english + " -> " + got);
                }
            }
        foreach (string line in bad.Take(20)) output.WriteLine(line);
        output.WriteLine(t.Translate($"The title of Baron asks for 64800 reputation, 52 amity with Greece and a fee of 259,200 silver coins."));
        Assert.Empty(bad);
    }

    /// <summary>What heads the tasks in the Voyage Log, and the place of a dig task (its link in the log and the tracker, the auto-path's lines).</summary>
    [ClientInstallTheory]
    [MemberData(nameof(Others))]
    public void The_groups_of_the_voyage_log_and_a_dig_tasks_place_are_translated(string language)
    {
        ServerContext context = fixture.Server!.Context;
        Translator t = Localizer.ForRoot(TestEnvironment.RepositoryRoot, context.Settings.ResourcePath, context.Data.Strings).Of(language);
        ClientText guide = ClientText.For(context.Settings.ResourcePath);
        QuestBook book = QuestBook.For(context.Settings);
        // as ClientSession.GuideGroupOf: the guide's group for a task of the guide, else the book's own category
        var names = book.Quests.Select(q => (q.Source.Contains("NewTask") || q.Source.Contains("Tasks.ini")) && guide.GuideGroup(q.Id) is > 0 and var group ? guide.GuideGroupName(group) : q.Category).Where(c => !string.IsNullOrWhiteSpace(c)).Distinct().ToList();
        Assert.Contains("Black Pennant Company", names);
        names.AddRange(["Other tasks", "marked spot", "marked spot in Genoa"]);
        // a name of persons only ("Ares") may be the same in every language
        var english = names.Where(name => t.Exact(name) is null && !name.StartsWith("marked spot in", StringComparison.Ordinal) || Regex.IsMatch(t.Translate(name), @"\b(Hunter's|Company|Society|marked|spot|Experience|tasks|Daily|of|the)\b", RegexOptions.IgnoreCase)).ToList();
        foreach (string name in names) output.WriteLine(name + " -> " + t.Translate(name));
        Assert.Empty(english);
    }

    [Theory]
    [MemberData(nameof(Others))]
    public void The_reported_lines_of_the_client_are_in_the_players_language(string language)
    {
        Translator client = SeaScriptTextTests.Client(language);
        var bad = new List<string>();
        foreach (string english in new[]
        {
            "Find NPC", "Travelling to {0} in {1}.", "Reached this place: {0}.", "Reached {0}. Use Exploration to send sailors ashore.",
            "No accessible spawn for {0} from here.", "Already authenticated", "Needs {0} {1}",
            "Something is strange in the east.", "Something is strange in the north.", "Something is strange in the south.", "Something is strange in the west.",
        })
        {
            string got = client.Translate(english);
            output.WriteLine(english + " -> " + got);
            if (got == english || Regex.Matches(english, @"\{\d\}").Any(hole => !got.Contains(hole.Value)) || Regex.IsMatch(got, @"\b(marked|spot|Travelling|Reached|area|Find|strange|Society|Company|Hunter|Experience|Warriors)\b")) bad.Add(english + " -> " + got);
        }
        Assert.Empty(bad);
    }
}
