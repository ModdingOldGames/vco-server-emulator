using VoyageCentury.Core.Data;
using VoyageCentury.Core.Sessions;
using Xunit;
using Xunit.Abstractions;

namespace OpenVCO.Integration.Tests;

/// <summary>
/// Every quest can be completed in the loaded world, or is hidden from offering (QuestCompletability, docs/research/
/// bbo-wiki-crossref-quests.md section 8); the hidden ones are frozen in data/game/quest-hidden.csv so a new failure breaks the build.
/// </summary>
[Collection("server")]
public sealed class QuestCompletabilityTests
{
    private readonly ServerFixture _fixture;
    private readonly ITestOutputHelper _output;

    public QuestCompletabilityTests(ServerFixture fixture, ITestOutputHelper output)
    {
        _fixture = fixture;
        _output = output;
    }

    private void Say(string line)
    {
        try { _output.WriteLine(line); } catch (InvalidOperationException) { }
    }

    [ClientInstallFact]
    public void Every_quest_is_completable_or_listed_as_hidden()
    {
        ServerContext context = _fixture.Server!.Context;
        QuestBook book = QuestBook.For(context.Settings);
        QuestCompletability check = QuestCompletability.Check(context.Settings, context.Data, book);
        var failing = check.Problems.GroupBy(p => p.Quest).ToDictionary(g => g.Key, g => g.ToList());
        foreach (var category in book.Quests.GroupBy(q => q.Category).OrderBy(g => g.Key))
            Say($"{category.Key}: {category.Count()} quests, {category.Count(q => failing.ContainsKey(q.Id))} not completable");
        foreach (QuestProblem p in check.Problems.OrderBy(p => p.Category).ThenBy(p => p.Quest))
            Say($"  {p.Quest} [{p.Category}] {p.Name}: {p.Reason}");
        string path = Path.Combine(TestEnvironment.RepositoryRoot, "data", "game", "quest-hidden.csv");
        var listed = File.Exists(path)
            ? File.ReadLines(path).Skip(1).Select(l => l.Split(',')[0]).Where(s => int.TryParse(s, out _)).Select(int.Parse).ToHashSet()
            : [];
        var unlisted = failing.Keys.Where(id => !listed.Contains(id)).OrderBy(id => id).ToList();
        Say($"{book.Quests.Count} quests, {book.Quests.Count - failing.Count} completable, {failing.Count} hidden ({listed.Count} listed)");
        Assert.True(unlisted.Count == 0, $"{unlisted.Count} quest(s) cannot be completed and are not listed in quest-hidden.csv: "
            + string.Join("; ", unlisted.Take(30).Select(id => $"{id} {failing[id][0].Reason}")));
        // the hidden ones are not offered
        Assert.All(failing.Keys, id => Assert.True(book.IsHidden(id), $"quest {id} fails the check but is offered"));
        var stale = listed.Where(id => !failing.ContainsKey(id) && book.Find(id) != null).ToList();
        Assert.True(stale.Count == 0, "quest-hidden.csv lists quests that are completable now: " + string.Join(", ", stale));
    }

    /// <summary>
    /// The Labourers' Guild tasks (research-070/labour_quests_070.csv, docs/research/bbo-wiki-crossref-quests.md "Labour"): each
    /// pays the EXP of the skill that produces what it asks for, gates on that skill, and pays within its gate band.
    /// </summary>
    [ClientInstallFact]
    public void Labour_quests_pay_the_producing_skill_within_their_band()
    {
        ServerContext context = _fixture.Server!.Context;
        QuestBook book = QuestBook.For(context.Settings);
        RecipeBook recipes = RecipeBook.For(context.Settings);
        GameplayData gameplay = GameplayData.For(context.Settings);
        var labour = book.Quests.Where(q => q.Category == "Labour" && q.Id >= 80000).ToList();   // the guild's 8xxyy tasks, not the hand-made tutorials
        Assert.True(labour.Count >= 170, $"only {labour.Count} Labour quests");
        Assert.DoesNotContain(labour, q => q.Offer.Contains("The workshops need", StringComparison.Ordinal));
        HashSet<string> Producers(string item)
        {
            var skills = recipes.All.Where(r => r.Name == item).Select(r => r.Category).ToHashSet();
            skills.UnionWith(gameplay.Nodes.Where(n => n.Yields.Any(y => y.Item == item)).Select(n => n.Skill));
            if (OpenVCO.Bots.Knowledge.Crops070.IsCrop(item) || OpenVCO.Bots.Knowledge.Crops070.IsSeed(item)) skills.Add("SKILL_PLANTING");
            return skills;
        }
        // trade tasks whose sourced EXP is not a production skill: Las Palmas salt and sugar (IGG: Sewing EXP), Aden rice, Quanzhou tea
        int[] trade = [83702, 84401, 85301];
        var wrong = new List<string>();
        foreach (QuestDefinition q in labour.Where(q => q.Kind == QuestKind.Bring && !trade.Contains(q.Id)))
        {
            var items = q.Requires.Count > 0 ? q.Requires.Select(i => i.Name).ToList() : [q.Item];
            var producers = items.SelectMany(Producers).ToHashSet();
            if (producers.Count == 0 && q.Experience == 0) continue; // drawings asked for (Beijing): nothing made, no EXP paid
            if (!producers.Contains(q.Skill)) wrong.Add($"{q.Id} {q.Name}: pays {q.Skill}, made by {string.Join("/", producers)}");
            if (q.Skill.Length > 0 && !q.MinSkills.ContainsKey(q.Skill)) wrong.Add($"{q.Id} {q.Name}: no {q.Skill} gate");
        }
        Assert.True(wrong.Count == 0, "Labour quests paying the wrong skill: " + string.Join("; ", wrong));
        // every task pays something; silver within 1/20 .. 12x the median of its gate band (1-20, 21-40, 41-60, 61-80, 81+)
        int Gate(QuestDefinition q) => Math.Max(q.MinLevel, q.MinSkills.Count > 0 ? q.MinSkills.Values.Max() : 0);
        int Band(QuestDefinition q) => Math.Clamp((Math.Max(1, Gate(q)) - 1) / 20, 0, 4);
        Assert.DoesNotContain(labour, q => q.Gold <= 0 && q.Experience <= 0 && q.Reputation <= 0 && q.RewardItems.Count == 0 && q.RewardTitle.Length == 0);
        var median = labour.Where(q => q.Gold > 0).GroupBy(Band).ToDictionary(g => g.Key, g => g.Select(q => q.Gold).OrderBy(x => x).ElementAt(g.Count() / 2));
        foreach (var band in median.OrderBy(m => m.Key)) Say($"Labour gate band {band.Key * 20 + 1}+: median {band.Value:N0} silver");
        var off = labour.Where(q => q.Gold > 0 && (q.Gold > 12L * median[Band(q)] || q.Gold * 20L < median[Band(q)]))
            .Select(q => $"{q.Id} {q.Name} {q.Gold:N0} (band median {median[Band(q)]:N0})").ToList();
        Assert.True(off.Count == 0, "Labour rewards out of band: " + string.Join("; ", off));
        Assert.All(labour, q => Assert.True(q.Gold <= 25_000_000, $"{q.Id} pays {q.Gold:N0}, over the largest sourced Labour reward"));
    }
}
