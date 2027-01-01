using System.Reflection;
using System.Text.Json;
using System.Text.RegularExpressions;
using OpenVCO.Client;
using VoyageCentury.Core.Data;
using VoyageCentury.Core.Persistence;
using VoyageCentury.Core.Sessions;
using Xunit;
using Xunit.Abstractions;

namespace OpenVCO.Integration.Tests;

/// <summary>
/// The 0.70 story chains 503-546 rebuilt from the quest journal (Generator.StoryJournal070.cs, table
/// data/game/research-070/story-journal-070.json, docs/research/quest-journal-audit.md): every journal step is a step, the
/// people stand in their real cities, the NPC lines are written per step, and 516 and 528 play to their ending.
/// </summary>
[Collection("server")]
public sealed class StoryJournalTests
{
    private readonly ServerFixture _fixture;
    private readonly ITestOutputHelper _output;

    public StoryJournalTests(ServerFixture fixture, ITestOutputHelper output)
    {
        _fixture = fixture;
        _output = output;
    }

    private ServerContext Context => _fixture.Server!.Context;

    private QuestBook Book => QuestBook.For(_fixture.Server!.Settings);

    private static readonly MethodInfo ReceiveIntoBag = typeof(ClientSession).GetMethod("ReceiveIntoBag", BindingFlags.Instance | BindingFlags.NonPublic)!;

    private static List<(int Story, List<int> Keys, bool Ending)> Table()
    {
        string path = Path.Combine(TestEnvironment.RepositoryRoot, "data", "game", "research-070", "story-journal-070.json");
        using JsonDocument doc = JsonDocument.Parse(File.ReadAllText(path));
        return doc.RootElement.EnumerateArray()
            .Select(t => (t.GetProperty("Story").GetInt32(), t.GetProperty("Steps").EnumerateArray().Select(s => s.GetProperty("Key").GetInt32()).ToList(),
                t.TryGetProperty("Ending", out JsonElement e) && e.ValueKind == JsonValueKind.Number))
            .ToList();
    }

    /// <summary>The steps of a story in chain order, from its first step (the story id, or its first journal key).</summary>
    private List<QuestDefinition> Chain(int story)
    {
        QuestDefinition? at = Book.Quests.FirstOrDefault(q => q.Category == "Story" && (q.Id == story || q.Id / 10000 == story) && !Book.Predecessors.Contains(q.Id));
        var chain = new List<QuestDefinition>();
        while (at != null && chain.All(q => q.Id != at.Id))
        {
            chain.Add(at);
            at = at.Next != 0 ? Book.Find(at.Next) : null;
        }
        return chain;
    }

    [Client070InstallFact]
    public void Every_journal_step_of_a_story_is_a_step_with_its_journal_line()
    {
        var problems = new List<string>();
        // a line of our own words has no key any more (quest-rewrites-reborn.json); its step carries the number of the line
        using JsonDocument rewrites = JsonDocument.Parse(File.ReadAllText(Path.Combine(TestEnvironment.RepositoryRoot, "data", "game", "research-070", "quest-rewrites-reborn.json")));
        HashSet<int> Own(string field) => rewrites.RootElement.GetProperty("Quests").EnumerateArray().Where(r => r.TryGetProperty(field, out _)).Select(r => r.GetProperty("Id").GetInt32()).ToHashSet();
        (HashSet<int> ownLine, HashSet<int> ownEnding) = (Own("Journal"), Own("Ending"));
        foreach ((int story, List<int> keys, bool ending) in Table().Where(t => t.Keys.Count > 0))
        {
            List<QuestDefinition> chain = Chain(story);
            // the porcelain test of 543 waits in a step of its own, which has no line in task.ini
            chain.RemoveAll(q => q.WaitDays > 0 && q.JournalKey.Length == 0);
            keys.Remove(5430350);
            List<int> got = chain.Select(q => int.TryParse(q.JournalKey.Replace("task:", ""), out int k) ? k : ownLine.Contains(q.Id) ? q.Id : 0).ToList();
            if (!got.SequenceEqual(keys)) problems.Add($"{story}: chain {string.Join(",", got)} vs journal {string.Join(",", keys)}");
            foreach (QuestDefinition q in chain.Where(q => q.Journal.Length == 0)) problems.Add($"{q.Id}: no journal text");
            // 401-415 have no <story>9000 line in task.ini
            if (ending && chain.Count > 0 && chain[^1].EndingKey.Length == 0 && !(ownEnding.Contains(chain[^1].Id) && chain[^1].Ending.Length > 0)) problems.Add($"{story}: last step without the ending");
        }
        Assert.True(problems.Count == 0, string.Join("; ", problems));
    }

    [Client070InstallFact]
    public void Every_story_step_can_be_completed_in_this_world()
    {
        QuestCompletability check = QuestCompletability.Check(_fixture.Server!.Settings, Context.Data, Book);
        var story = check.Problems.Where(p => p.Category == "Story" && Book.Find(p.Quest)!.WaitsFor.Length == 0).Select(p => $"{p.Quest} {p.Name}: {p.Reason}").ToList();
        Assert.True(story.Count == 0, string.Join("; ", story));
    }

    [Client070InstallFact]
    public void Story_offers_name_the_next_person_and_no_step_says_good_you_found_me()
    {
        var problems = new List<string>();
        var generic = new Regex(@"^Go to [A-Z][\w ]+ and find |^Good, you found me\.$|^So the story ends\.");
        foreach (QuestDefinition q in Book.Quests.Where(q => q.Category == "Story" && q.Source.Contains("story journal step", StringComparison.Ordinal)))
        {
            if (generic.IsMatch(q.Offer) || generic.IsMatch(q.Done)) problems.Add($"{q.Id}: generic text");
            if (!q.Source.Contains("dialogue [written: from journal]", StringComparison.Ordinal)) problems.Add($"{q.Id}: dialogue not marked as written");
            if (q.Kind is QuestKind.Talk or QuestKind.Deliver or QuestKind.Bring && q.Target != q.Giver
                && Context.Data.Npcs.TryGetValue(q.Target, out NpcDefinition? target))
            {
                string first = Regex.Match(target.Name, @"^[\p{L}']+").Value;
                if (first.Length > 0 && !q.Offer.Contains(first, StringComparison.OrdinalIgnoreCase)) problems.Add($"{q.Id}: offer does not name {target.Name}");
            }
        }
        // the old chains put Gonzalezi (Seville) in Athens and Venice, all of 504 in Genoa
        var gonzalezi = Context.Data.Npcs.Values.Where(n => n.Name == "Gonzalezi").ToList();
        Assert.All(gonzalezi, n => Assert.Equal(1012001, n.Scene));
        _output.WriteLine(string.Join("\n", problems));
        Assert.True(problems.Count == 0, $"{problems.Count}: " + string.Join("; ", problems.Take(40)));
    }

    /// <summary>
    /// The 27 Ares expeditions (data/game/research-070/ares-journal-070.json) take their objective from their own 0.70 journal step:
    /// no "Go to the Oslo Instance 0 and find out what is happening there", every step shows its journal line.
    /// </summary>
    [Client070InstallFact]
    public void Ares_expeditions_follow_their_journal_step()
    {
        Assert.DoesNotContain(Book.Quests, q => q.Offer.Contains("find out what is happening there", StringComparison.Ordinal));
        var steps = Book.Quests.Where(q => q.Category == "Ares" && q.Source.Contains("objective from the 0.70 journal", StringComparison.Ordinal)
                                               && q.Source.Contains("ares-journal-070.json", StringComparison.Ordinal)).ToList();
        Assert.True(steps.Count >= 31, $"only {steps.Count} expedition steps");
        Assert.All(steps, q =>
        {
            Assert.NotEqual(QuestKind.Visit, q.Kind);
            // a step without a line of its own shows its offer in the log
            Assert.False(string.IsNullOrEmpty(q.Journal) && !string.IsNullOrEmpty(q.JournalKey), $"{q.Id}: no journal line");
            Assert.False(string.IsNullOrEmpty(q.Journal) && string.IsNullOrWhiteSpace(q.Offer), $"{q.Id}: nothing for the log");
            Assert.Contains("dialogue [written: from journal]", q.Source);
        });
        // the split expeditions pay on their last step, and what waited for them waits for that step
        Assert.Equal(0, Book.Find(64502)!.Experience + Book.Find(64502)!.Reputation);
        Assert.True(Book.Find(6450203)!.Reputation > 0);
        Assert.Contains(6510103, Book.Find(65102)!.Prerequisites);
    }

    /// <summary>
    /// Turn-in lines (data/game/research-070/quest-lines-070.json): a quest with its own 0.70 story text no longer ends on
    /// "Well done, captain."; the generic lines left are repeatable kill/collect tasks, bare objectives and quests with no text.
    /// </summary>
    [Client070InstallFact]
    public void Quests_with_their_own_text_end_on_a_line_of_their_own()
    {
        string[] generic = ["Well done, captain.", "The Adventurer Alliance has verified your work.", "Good, honest work.", "Fine goods. The guild thanks you."];
        var left = Book.Quests.Where(q => generic.Contains(q.Done)).ToList();
        _output.WriteLine($"{left.Count} generic turn-in lines left");
        Assert.True(left.Count <= 370, $"{left.Count} generic turn-in lines");
        // the Reborn rewrites (quest-rewrites-reborn.json: the escort quests) write their own lines in place of the table's
        Assert.True(Book.Quests.Count(q => q.Source.Contains("dialogue [written: from journal/description]", StringComparison.Ordinal)
                                          || q.Source.Contains("dialogue [written: from journal]", StringComparison.Ordinal)
                                          || q.Source.Contains("quest-rewrites-reborn.json", StringComparison.Ordinal)) >= 850);
        // the quest board's template offer ('I am in need of 20 Pure Iron for "Ming task III: help ally"') is gone where a line was written
        Assert.DoesNotContain(Book.Quests, q => Regex.IsMatch(q.Offer, @"I am in need of .+ for "".+""") && q.Source.Contains("quest-lines-070", StringComparison.Ordinal));
    }

    [Client070InstallFact]
    public async Task Jarolim_and_the_pyramid_play_to_their_ending()
    {
        var server = _fixture.Server!;
        var client = new GameClient(new GameClientOptions { ListPort = server.ListPort, Account = "storyjournal", Password = "pw" });
        await client.JoinAsync("Storyjournal");
        Assert.True(await client.PumpUntilAsync(() => client.World.Self.MoveCount > 0, TimeSpan.FromSeconds(10)), "not in the world");
        try
        {
            lock (Context.World.Sync)
            {
                ClientSession s = Context.World.FindPlayer("Storyjournal")!;
                Play(s, 516, 7);
                Play(s, 528, 8);
                // the talisman Gonzalezi sold for 10,000 silver is the player's
                Assert.True(s.Owned("IDName00004581") >= 1);
                // the Voyage Log's "Finished stories" page lists 528 (Play cleared 516) with every journal line and the ending
                object[] finished = s.FinishedStories();
                // and every other story once its last step is done, also one whose last line is in our own words
                List<QuestDefinition> lasts = Book.Quests.Where(q => q.Category == "Story" && q.Next == 0 && q.Journal.Length > 0).ToList();
                List<QuestProgress> before = s.Character.CompletedQuests.ToList();
                foreach (QuestDefinition q in lasts) if (before.All(p => p.Id != q.Id)) s.Character.CompletedQuests.Add(new QuestProgress { Id = q.Id });
                Assert.Equal(lasts.Count, s.FinishedStories().Length);
                s.Character.CompletedQuests.Clear();
                s.Character.CompletedQuests.AddRange(before);
                Assert.Single(finished);
                string page = JsonSerializer.Serialize(finished[0]);
                foreach (QuestDefinition q in Chain(528)) Assert.Contains(JsonSerializer.Serialize(s.QuestJournal(q)).Trim('"'), page);
                Assert.Contains(JsonSerializer.Serialize(JournalMarkup.Plain(NpcNames.Personalize(s.QuestText(Chain(528)[^1].EndingKey, Chain(528)[^1].Ending), s.QuestNpcs(Chain(528)[^1])))).Trim('"'), page);
            }
        }
        finally { client.Dispose(); }
    }

    private void Play(ClientSession s, int story, int steps)
    {
        List<QuestDefinition> chain = Chain(story);
        Assert.Equal(steps, chain.Count);
        CharacterRecord c = s.Character;
        c.Quests.Clear();
        c.CompletedQuests.Clear();
        Research070Helpers.SetVocation(Context, s, Math.Max(1, chain.Max(q => q.MinLevel)));
        long fees = chain.Sum(q => (long)q.Fee);
        s.SetMoney((int)fees + 1_000);
        var rewarded = new HashSet<string>(chain.SelectMany(q => q.RewardItems.Select(i => i.Name)));
        QuestDefinition first = chain[0];
        Assert.True(s.QuestAvailable(first), $"{first.Id} not offered");
        s.AcceptQuest(first.Giver, first);
        foreach (QuestDefinition q in chain)
        {
            Assert.True(s.QuestActive(q.Id), $"{q.Id} {q.Name} not started");
            // the Voyage Log shows the 0.70 journal line
            Assert.Equal(q.Journal, s.QuestJournal(q));
            switch (q.Kind)
            {
                case QuestKind.Bring:
                    // an article an earlier step handed over (528: Gonzalezi's Nameless Book) is already in the bag
                    if (rewarded.Contains(q.Item)) Assert.True(s.Owned(q.Item) >= q.Count, $"{q.Id}: {q.Item} not handed over earlier");
                    else ReceiveIntoBag.Invoke(s, [q.Item, Context.Data.PhotoOf(q.Item), q.Count, "(test)", null]);
                    break;
                case QuestKind.Deliver:
                    Assert.True(q.GiveItems.All(i => s.Owned(i.Name) >= Math.Max(1, i.Amount)), $"{q.Id}: the article to deliver was not handed over");
                    break;
                case QuestKind.Kill:
                    for (int i = 0; i < q.Count; i++)
                        if (Context.Data.Monsters.Values.FirstOrDefault(m => QuestNames.Matches(q.TargetName, m.Name)) is { } m) s.OnMonsterKilled(m.Id);
                        else s.OnSeaNpcSunk(q.TargetName);
                    break;
                case QuestKind.Visit:
                    s.OnSceneVisited(q.Scene);
                    break;
            }
            if (q.WaitDays > 0) s.Character.Quests.First(p => p.Id == q.Id).ReadyAt = 0; // its time is over (AresGateAndWaitTests)
            int money = s.Money;
            s.OnNpcTalked(q.ReturnTo);
            Assert.True(s.QuestCompleted(q.Id), $"{q.Id} {q.Name} ({q.Kind}) not completed at {q.ReturnTo}");
            Assert.Equal(money - q.Fee + q.Gold, s.Money);
        }
        Assert.StartsWith($"task:{story}9000", chain[^1].EndingKey);
    }
}
