using OpenVCO.Client;
using OpenVCO.Protocol;
using VoyageCentury.Core.Data;
using VoyageCentury.Core.Persistence;
using VoyageCentury.Core.Sessions;
using Xunit;

namespace OpenVCO.Integration.Tests;

/// <summary>
/// Owner's decision 2026-12-25: the Ares tasks ask for the skills of the 17173 table (ares-gates-17173.csv), said in words where
/// the task is listed, and the storyline steps whose 0.70 line names a wait really wait (24 real minutes a game day). A task
/// that is already open can always be finished.
/// </summary>
[Collection("server")]
public sealed class AresGateAndWaitTests(ServerFixture fixture)
{
    private QuestBook Book => QuestBook.For(fixture.Server!.Context.Settings);

    private async Task<GameClient> Join(string name)
    {
        var client = new GameClient(new GameClientOptions { Host = "127.0.0.1", ListPort = fixture.Server!.ListPort, Account = name.ToLowerInvariant(), Password = "secret" });
        await client.JoinAsync(name);
        Assert.True(await client.PumpUntilAsync(() => client.World.Self.MoveCount > 0, TimeSpan.FromSeconds(10)), "not in the world");
        return client;
    }

    private void On(string name, Action<ServerContext, ClientSession> act)
    {
        ServerContext context = fixture.Server!.Context;
        lock (context.World.Sync) act(context, context.World.FindPlayer(name)!);
    }

    [Client070InstallFact]
    public void Every_Ares_task_of_the_table_asks_for_its_skills_at_its_first_step()
    {
        string path = Path.Combine(fixture.Server!.Context.Settings.Root, "data", "game", "research-070", "ares-gates-17173.csv");
        var rows = File.ReadLines(path).Skip(1).Where(l => l.Length > 0).Select(l => l.Split(',').Select(int.Parse).ToArray()).ToList();
        Assert.Equal(124, rows.Count);
        var gated = new HashSet<int>();
        foreach (int[] row in rows)
        {
            var parts = Book.Quests.Where(q => q.Id == row[0] || q.StepOf == row[0]).ToList();
            QuestDefinition first = parts.Single(q => !q.Prerequisites.Any(p => parts.Any(o => o.Id == p)));
            Assert.Equal((row[0], row[1], row[2]), (row[0], first.MinSkills.GetValueOrDefault("SKILL_SEABATTLE"), first.MinWeapon));
            gated.Add(first.Id);
        }
        // (the companies' tasks of ours ask for a weapon skill by a table of their own)
        Assert.DoesNotContain(Book.Quests, q => q.MinWeapon > 0 && q.Company.Length == 0 && !gated.Contains(q.Id));
    }

    [Client070InstallFact]
    public async Task A_task_beyond_the_captain_is_named_with_what_is_missing_and_an_open_one_goes_on()
    {
        const string name = "Itgate";
        using GameClient client = await Join(name);
        On(name, (context, s) =>
        {
            QuestDefinition quest = Book.Quests.Where(q => q.Id == 61001 || q.StepOf == 61001).Single(q => q.MinWeapon == 31);
            Assert.False(s.QuestAvailable(quest));
            Assert.Contains(quest, s.LockedAt(quest.Giver));
            Assert.Equal("needs Sea Battle 31 and a weapon skill of 31", s.MissingWords(quest));
            Research070Helpers.SetSkill(context, s, "SKILL_SEABATTLE", 31);
            Assert.Equal("needs a weapon skill of 31", s.MissingWords(quest));
            Research070Helpers.SetSkill(context, s, "SKILL_AXE", 31);
            Assert.True(s.QuestAvailable(quest));
            Assert.DoesNotContain(quest, s.LockedAt(quest.Giver));

            // taken before there were gates: handed in without the skills
            Research070Helpers.SetSkill(context, s, "SKILL_AXE", 1);
            QuestDefinition talk = Book.Quests.First(q => q.Category == "Ares" && q.MinWeapon >= 15 && q.Kind == QuestKind.Deliver && q.GiveItems.Count > 0 && q.StepOf == 0);
            s.Character.Quests.Add(new QuestProgress { Id = talk.Id, Date = "2026-12-20", Terms = QuestProgress.CurrentTerms });
            foreach (QuestItem item in talk.GiveItems) Assert.True(s.GiveItem(item.Name, Math.Max(1, item.Amount)));
            s.OnNpcTalked(talk.ReturnTo);
            Assert.True(s.QuestCompleted(talk.Id));
        });
    }

    [Client070InstallFact]
    public void The_steps_that_wait_are_those_of_the_journal()
        => Assert.Equal("5050200:2 5100600:2 5130500:1 5150600:2 5200300:12 5430350:1 5440500:3",
            string.Join(' ', Book.Quests.Where(q => q.WaitDays > 0).OrderBy(q => q.Id).Select(q => $"{q.Id}:{q.WaitDays}")));

    [Client070InstallFact]
    public async Task A_step_that_waits_is_handed_in_when_its_time_is_over()
    {
        const string name = "Itwait";
        using GameClient client = await Join(name);
        On(name, (context, s) =>
        {
            QuestDefinition step = Book.Find(5050200)!;
            s.StartQuest(step);
            QuestProgress progress = s.Character.Quests.Single(q => q.Id == step.Id);
            Assert.InRange(ClientSession.QuestWaitLeft(progress), 2 * 24 * 60 - 5, 2 * 24 * 60);
            s.OnNpcTalked(step.ReturnTo);
            Assert.False(s.QuestCompleted(step.Id));

            // the moment is saved, not a count: it survives a save and a restart of the server
            string saved = System.Text.Json.JsonSerializer.Serialize(progress);
            Assert.Equal(progress.ReadyAt, System.Text.Json.JsonSerializer.Deserialize<QuestProgress>(saved)!.ReadyAt);

            progress.ReadyAt = GameClock.UnixSeconds;
            s.OnNpcTalked(step.ReturnTo);
            Assert.True(s.QuestCompleted(step.Id));

            // a save from before there were waits holds no moment: not made to wait again
            s.Character.CompletedQuests.RemoveAll(q => q.Id == step.Id);
            s.Character.Quests.Clear();
            s.Character.Quests.Add(new QuestProgress { Id = step.Id, Date = "2026-12-20" });
            s.OnNpcTalked(step.ReturnTo);
            Assert.True(s.QuestCompleted(step.Id));
        });
    }

    [Theory]
    [InlineData(30, "Come back in less than a minute.")]
    [InlineData(60, "Come back in 1 minute.")]
    [InlineData(61, "Come back in 2 minutes.")]
    [InlineData(2040, "Come back in 34 minutes.")]
    [InlineData(3600, "Come back in 1 h.")]
    [InlineData(17280, "Come back in 4 h 48 min.")]
    public void The_time_left_is_said_in_plain_words(long seconds, string words) => Assert.Equal(words, ClientSession.WaitWords(seconds));

    [Client070InstallFact]
    public void Stories_with_an_amity_of_their_own_credit_it_at_their_last_step()
    {
        foreach (int id in new[] { 5060400, 5110650, 5120450, 5260250, 5370600, 5430700, 5440900 })
            Assert.Equal((id, 0), (id, Book.Find(id)!.Next));
    }
}
