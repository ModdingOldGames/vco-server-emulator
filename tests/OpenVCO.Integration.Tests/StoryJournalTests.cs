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

    private static List<(int Story, List<int> Keys)> Table()
    {
        string path = Path.Combine(TestEnvironment.RepositoryRoot, "data", "game", "research-070", "story-journal-070.json");
        using JsonDocument doc = JsonDocument.Parse(File.ReadAllText(path));
        return doc.RootElement.EnumerateArray()
            .Select(t => (t.GetProperty("Story").GetInt32(), t.GetProperty("Steps").EnumerateArray().Select(s => s.GetProperty("Key").GetInt32()).ToList()))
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
        foreach ((int story, List<int> keys) in Table().Where(t => t.Keys.Count > 0))
        {
            List<QuestDefinition> chain = Chain(story);
            List<int> got = chain.Select(q => int.TryParse(q.JournalKey.Replace("task:", ""), out int k) ? k : 0).ToList();
            if (!got.SequenceEqual(keys)) problems.Add($"{story}: chain {string.Join(",", got)} vs journal {string.Join(",", keys)}");
            foreach (QuestDefinition q in chain.Where(q => q.Journal.Length == 0)) problems.Add($"{q.Id}: no journal text");
            if (chain.Count > 0 && chain[^1].EndingKey.Length == 0) problems.Add($"{story}: last step without the ending");
        }
        Assert.True(problems.Count == 0, string.Join("; ", problems));
    }

    [Client070InstallFact]
    public void Every_story_step_can_be_completed_in_this_world()
    {
        QuestCompletability check = QuestCompletability.Check(_fixture.Server!.Settings, Context.Data, Book);
        var story = check.Problems.Where(p => p.Category == "Story").Select(p => $"{p.Quest} {p.Name}: {p.Reason}").ToList();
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
            int money = s.Money;
            s.OnNpcTalked(q.ReturnTo);
            Assert.True(s.QuestCompleted(q.Id), $"{q.Id} {q.Name} ({q.Kind}) not completed at {q.ReturnTo}");
            Assert.Equal(money - q.Fee + q.Gold, s.Money);
        }
        Assert.StartsWith($"task:{story}9000", chain[^1].EndingKey);
    }
}
