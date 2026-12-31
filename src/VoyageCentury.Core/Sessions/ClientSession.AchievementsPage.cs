using System.Text.Json;
using VoyageCentury.Core.Data;
using VoyageCentury.Core.Persistence;

namespace VoyageCentury.Core.Sessions;

/// <summary>The Voyage Log's Achievements page (docs/protocol.md, docs/design/achievements.md sections 7 and 10).</summary>
public sealed partial class ClientSession
{
    /// <summary>Open steps on the page's first list, "Close to done" [ours].</summary>
    private const int CloseToDone = 5;

    /// <summary>"VoyageLog achievements": the totals, the categories and the steps closest to done.</summary>
    private object AchievementsPage()
    {
        AchievementBook book = AchievementList;
        CheckAchievements();
        var captains = Captains();
        var close = book.Achievements.Where(line => book.CategoryOf(line) is { Hidden: false })
            .Select(line => (Line: line, Step: NextStep(line))).Where(row => row.Step >= 0)
            .Select(row => (row.Line, row.Step, Have: Context.Achievements.Of(Character, row.Line.Measure)))
            .Where(row => row.Have > 0).OrderByDescending(row => (double)row.Have / row.Line.Steps[row.Step].Goal).Take(CloseToDone).ToList();
        return new
        {
            Done = book.Achievements.Sum(DoneSteps), Total = book.StepCount,
            Exp = Character.Achieved.Values.Sum(done => done.Exp) + Character.OldDeedsExp, Silver = Character.Achieved.Values.Sum(done => done.Silver) + Character.OldDeedsSilver,
            Categories = book.Categories.Select(category => (Category: category, Lines: LinesOf(category.Key))).Where(row => row.Lines.Count > 0)
                .Select(row => new { row.Category.Key, Title = row.Category.Name, row.Category.Photo, Done = row.Lines.Sum(DoneSteps), Total = row.Lines.Sum(line => line.Steps.Count) }).ToArray(),
            Rows = close.Select(row => AchievementRow(row.Line, row.Step, captains)).ToArray(),
        };
    }

    /// <summary>"VoyageLog deeds &lt;category&gt;": of each line the steps done and the next one. Null for an unknown category.</summary>
    private object? DeedsPage(string key)
    {
        if (AchievementList.Categories.FirstOrDefault(category => category.Key == key) is not { } category) return null;
        var captains = Captains();
        var rows = new List<object>();
        foreach (AchievementDefinition line in LinesOf(key))
            for (int step = 0; step < line.Steps.Count; step++)
                if (Character.Achieved.ContainsKey(line.StepId(step)) || step == NextStep(line)) rows.Add(AchievementRow(line, step, captains));
        return new { category.Key, Title = category.Name, Done = LinesOf(key).Sum(DoneSteps), Total = LinesOf(key).Sum(line => line.Steps.Count), Rows = rows };
    }

    private object AchievementRow(AchievementDefinition line, int step, List<CharacterRecord> captains)
    {
        AchievementStep goal = line.Steps[step];
        AchievementCategory? category = AchievementList.CategoryOf(line);
        AchievedStep? done = Character.Achieved.GetValueOrDefault(line.StepId(step));
        bool secret = done == null && category is { Hidden: true };
        return new
        {
            line.Id, line.Name, Step = line.Steps.Count > 1 ? step + 1 : 0, Photo = category?.Photo ?? 0,
            Text = secret ? "?" : line.TextOf(goal),
            Have = secret ? 0 : Math.Min(goal.Goal, Context.Achievements.Of(Character, line.Measure)), Goal = secret ? 0 : goal.Goal,
            Best = secret ? "" : line.Best,
            Exp = done?.Exp ?? Rule.Achievements.Braked(VocationRule, Rule.Achievements.Experience(VocationRule, goal.Level, goal.Big), VocationLevel),
            Silver = done?.Silver ?? Rule.Achievements.SilverOf(goal.Level, goal.Big),
            Done = done != null, Old = done?.Old ?? false, Day = done?.Day ?? "", goal.Big,
            Holders = captains.Count(captain => captain.Achieved.ContainsKey(line.StepId(step))), Captains = captains.Count,
        };
    }

    private List<AchievementDefinition> LinesOf(string category) => AchievementList.Achievements.Where(line => line.Category == category).ToList();

    private int DoneSteps(AchievementDefinition line) => Enumerable.Range(0, line.Steps.Count).Count(step => Character.Achieved.ContainsKey(line.StepId(step)));

    /// <summary>The first step not done; -1 when all are.</summary>
    private int NextStep(AchievementDefinition line)
        => Enumerable.Range(0, line.Steps.Count).FirstOrDefault(step => !Character.Achieved.ContainsKey(line.StepId(step)), -1);

    /// <summary>Every captain of the world, the player's own and the bots.</summary>
    private List<CharacterRecord> Captains() => Context.Accounts.AllCharacters().ToList();

    /// <summary>Answers the page's two requests; false when the words are not the page's.</summary>
    private bool AchievementsWords(string[] words)
    {
        if (words[1] == "achievements") SendJournal("Achievements", JsonSerializer.Serialize(AchievementsPage()));
        else if (words[1] == "deeds" && words.Length > 2 && DeedsPage(words[2]) is { } page) SendJournal("Deeds", JsonSerializer.Serialize(page));
        else return words[1] == "deeds";
        return true;
    }
}
