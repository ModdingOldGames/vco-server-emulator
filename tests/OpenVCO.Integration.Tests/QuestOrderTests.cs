using OpenVCO.Client;
using OpenVCO.Protocol;
using VoyageCentury.Core.Data;
using VoyageCentury.Core.Persistence;
using VoyageCentury.Core.Sessions;
using Xunit;

namespace OpenVCO.Integration.Tests;

/// <summary>The changed order of tasks (data/game/research-070/quest-order-reborn.json) and what a quest says about its demands.</summary>
[Collection("server")]
public sealed class QuestOrderTests(ServerFixture fixture)
{
    // each line in the order it had until 2026-12-29
    public static TheoryData<int[]> OldLines =>
    [
        [614, 615, 616, 617],
        [72401, 72402, 72403],
        [72601, 72602, 72603, 72605, 72606, 72607, 72608],
        [73201, 73202, 73203, 73205, 73206, 73207, 73208],
    ];

    /// <summary>A saved game stands anywhere in the old order: from there every task of the line can still be done.</summary>
    [Theory, MemberData(nameof(OldLines))]
    public void Nobody_is_stuck_in_the_new_order(int[] line)
    {
        QuestBook book = QuestBook.For(fixture.Server!.Settings);
        for (int had = 0; had <= line.Length; had++)
        {
            // what stands outside the line is done in time: Verne's 756, the free 72404
            var done = new HashSet<int>(line.Take(had)) { 756, 72404 };
            bool more = true;
            while (more)
            {
                more = false;
                foreach (int id in line.Where(id => !done.Contains(id) && !book.IsHidden(id)))
                    if (book.StepReached(book.Find(id)!, done.Contains)) more = done.Add(id);
            }
            Assert.True(line.All(id => done.Contains(id) || book.IsHidden(id)), $"with {had} of {string.Join(" ", line)} done, {string.Join(", ", line.Where(id => !done.Contains(id)))} never opens");
        }
    }

    [Fact]
    public void Verne_asks_for_seafood_once_and_for_the_eight_ships_after_the_voyages()
    {
        QuestBook book = QuestBook.For(fixture.Server!.Settings);
        Assert.True(book.IsHidden(616));
        Assert.False(book.IsHidden(750));
        Assert.Equal(0, book.Find(615)!.Next);
        Assert.False(book.StepReached(book.Find(617)!, id => id is 614 or 615 or 616));
        Assert.True(book.StepReached(book.Find(617)!, id => id is 615 or 756));
    }

    [Client070InstallFact]
    public async Task The_offer_and_the_log_say_what_a_quest_demands()
    {
        using var client = new GameClient(new GameClientOptions { Host = "127.0.0.1", ListPort = fixture.Server!.ListPort, Account = "questorder", Password = "secret", ClientVersion = ProtocolVersion.V070 });
        await client.JoinAsync("questorder");
        Assert.True(await client.PumpUntilAsync(() => client.World.Self.MoveCount > 0, TimeSpan.FromSeconds(10)), "not in the world");
        ServerContext context = fixture.Server!.Context;
        lock (context.World.Sync)
        {
            ClientSession s = context.World.FindPlayer("questorder")!;
            Assert.Equal(1, s.SkillLevel("SKILL_NAVIGATE")); // SKILL-12: the second level is the pay of the prologue's letter (24101)
            QuestBook book = QuestBook.For(context.Settings);
            // the knight of the maze: from level 48, when a captain alone can win; the Minotaur after him is said to be stronger
            Assert.Equal(48, book.Find(840)!.MinLevel);
            Assert.Matches("Minotaur (is level 53|\\(level 53\\)).*companions", s.AdviceText(book.Find(841)!));
            Assert.Contains("warship of level", s.AdviceText(book.Find(65302)!));
            Assert.Equal("", s.AdviceText(book.Find(750)!));
            // 50 sailors on a ship that holds 30: a full crew
            string prepare = s.QuestObjective(book.Find(751)!);
            Assert.Contains($"with {s.FleetSailorsMax} sailors aboard", prepare);
            Assert.True(s.FleetSailorsMax < 50);
            // an errand of the retired task is still taken from who has it open
            s.Character.Quests.Add(new QuestProgress { Id = 616 });
            Assert.True(s.QuestActive(616));
        }
    }
}
