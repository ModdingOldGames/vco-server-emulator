using OpenVCO.Client;
using VoyageCentury.Core.Data;
using VoyageCentury.Core.Persistence;
using VoyageCentury.Core.Sessions;
using Xunit;
using Xunit.Abstractions;

namespace OpenVCO.Integration.Tests;

/// <summary>
/// The 25 errands of the Ares Warrior Alliance that went back to the 0.70 journal on 2026-12-25 (ares-journal-070.json, KeepId):
/// the last step keeps the task's id and pay, the steps before it are new ids, and a task taken before keeps its old demand.
/// </summary>
[Collection("server")]
public sealed class AresErrandTests(ServerFixture fixture, ITestOutputHelper output)
{
    private static readonly int[] Errands =
    [
        60102, 60301, 60302, 60403, 61001, 61002, 61202, 61203, 61602, 61603, 62402, 62403, 62407, 62602, 62606, 63001, 63002, 63006,
        63009, 63203, 63207, 64802, 65001, 65202, 65301,
    ];

    private QuestBook Book => QuestBook.For(fixture.Server!.Context.Settings);

    private async Task<GameClient> Join(string name)
    {
        var client = new GameClient(new GameClientOptions { Host = "127.0.0.1", ListPort = fixture.Server!.ListPort, Account = name.ToLowerInvariant(), Password = "secret" });
        await client.JoinAsync(name);
        Assert.True(await client.PumpUntilAsync(() => client.World.Self.MoveCount > 0, TimeSpan.FromSeconds(10)), "not in the world");
        return client;
    }

    private void On(string name, Action<ClientSession> act)
    {
        ServerContext context = fixture.Server!.Context;
        lock (context.World.Sync) act(context.World.FindPlayer(name)!);
    }

    /// <summary>The steps of an errand in order, the task itself last.</summary>
    private List<QuestDefinition> Steps(int id)
    {
        var steps = new List<QuestDefinition>();
        QuestDefinition? step = Book.Quests.SingleOrDefault(q => q.StepOf == id && !q.Prerequisites.Any(p => Book.Find(p)?.StepOf == id));
        for (; step != null && step.Id != id; step = Book.Find(step.Next)) steps.Add(step);
        steps.Add(Book.Find(id)!);
        return steps;
    }

    [Client070InstallFact]
    public void Every_errand_is_one_chain_that_pays_at_its_end_and_can_be_done()
    {
        foreach (int id in Errands)
        {
            List<QuestDefinition> steps = Steps(id);
            output.WriteLine($"{id} {steps[^1].Name}: " + string.Join(" -> ", steps.Select(s => $"{s.Id} {s.Kind} {s.Count}x{s.TargetName} {s.Giver}>{s.ReturnTo}")));
            Assert.Equal(Book.Quests.Count(q => q.StepOf == id) + 1, steps.Count);
            foreach (QuestDefinition step in steps) Assert.False(Book.IsHidden(step.Id), $"{step.Id} cannot be done");
            foreach (QuestDefinition step in steps.SkipLast(1))
                Assert.True(step.Gold == 0 && step.Experience == 0 && step.Reputation == 0 && step.RewardItems.Count == 0, $"{step.Id} pays before the end");
            for (int i = 1; i < steps.Count; i++)
            {
                Assert.Equal([steps[i - 1].Id], steps[i].Prerequisites);
                // the next step is offered by the one who took the last
                Assert.Equal(steps[i - 1].ReturnTo, steps[i].Giver);
            }
            Assert.DoesNotContain(Book.Quests, q => q.StepOf == 0 && q.Prerequisites.Any(p => Book.Find(p)?.StepOf == id && q.Id != id));
        }
    }

    [Client070InstallFact]
    public void The_pepper_for_Bordeaux_pays_its_own_reward()
    {
        QuestDefinition quest = Book.Find(61002)!;
        Assert.Equal((60_000, 250_000, "SKILL_SEABATTLE", 280, 6), (quest.Gold, quest.Experience, quest.Skill, quest.Reputation, quest.Amity));
    }

    [Client070InstallFact]
    public async Task An_errand_taken_before_the_change_is_finished_as_it_was_and_pays_todays_reward()
    {
        const string name = "Itareold";
        using GameClient client = await Join(name);
        On(name, s =>
        {
            foreach (int id in Errands)
            {
                QuestDefinition today = Book.Find(id)!;
                var progress = new QuestProgress { Id = id, Date = "2026-12-20", Terms = 1 };
                QuestDefinition old = Book.TaskOf(progress)!;
                Assert.NotSame(today, old);
                Assert.Equal((0, 0, today.Gold, today.Experience), (old.StepOf, old.ReturnNpc, old.Gold, old.Experience));
                s.Character.Quests.Add(progress);
                foreach (QuestDefinition step in Steps(id)) Assert.False(s.QuestAvailable(step), $"{step.Id} offered beside the old {id}");
                if (old.Kind == QuestKind.Kill)
                    progress.Count = old.Count;
                else if (old.Kind == QuestKind.Deliver)
                    foreach (QuestItem item in old.GiveItems) Assert.True(s.GiveItem(item.Name, item.Amount), $"{id}: no room for {item.Name}");
                else
                    Assert.True(s.GiveItem(old.Item, old.Count), $"{id}: no room for {old.Count} {old.Item}");
                s.OnNpcTalked(old.ReturnTo);
                Assert.True(s.QuestCompleted(id), $"{id}: the old demand was not taken");
                foreach (QuestDefinition step in Steps(id)) Assert.False(s.QuestAvailable(step), $"{step.Id} offered again after the old {id}");
                // and one taken today is today's
                Assert.Same(today, Book.TaskOf(new QuestProgress { Id = id, Terms = QuestProgress.CurrentTerms }));
            }
        });
    }

    [Client070InstallFact]
    public async Task Watches_from_Lisbon_go_step_by_step()
    {
        const string name = "Itarewatch";
        using GameClient client = await Join(name);
        On(name, s =>
        {
            List<QuestDefinition> steps = Steps(60403);
            Assert.Equal(2, steps.Count);
            long before = s.Money;
            s.StartQuest(steps[0]);
            Assert.Equal(1, s.Owned(steps[0].Item));
            Assert.False(s.QuestAvailable(steps[1]));
            s.OnNpcTalked(steps[0].ReturnTo);
            Assert.True(s.QuestCompleted(steps[0].Id));
            Assert.Equal(before, s.Money);
            if (!s.QuestActive(60403)) s.StartQuest(steps[1]);
            Assert.Equal(1, s.Owned(steps[1].Item));
            s.OnNpcTalked(steps[1].ReturnTo);
            Assert.True(s.QuestCompleted(60403));
            Assert.Equal(before + steps[1].Gold, s.Money);
        });
    }
}
