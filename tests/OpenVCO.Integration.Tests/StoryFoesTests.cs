using System.Reflection;
using OpenVCO.Client;
using OpenVCO.Protocol;
using VoyageCentury.Core.Data;
using VoyageCentury.Core.Persistence;
using VoyageCentury.Core.Sessions;
using Xunit;
using Xunit.Abstractions;

namespace OpenVCO.Integration.Tests;

/// <summary>The owner's decisions of 2026-12-29 on quests a lone captain could not do: foes he can beat, numbers close to BBO's, later
/// offers that leave open tasks and chains whole.</summary>
[Collection("server")]
public sealed class StoryFoesTests(ServerFixture fixture, ITestOutputHelper output)
{
    private ServerContext Context => fixture.Server!.Context;

    private async Task<(GameClient Client, ClientSession Session)> JoinAsync(string name)
    {
        var client = new GameClient(new GameClientOptions { Host = "127.0.0.1", ListPort = fixture.Server!.ListPort, Account = name, Password = "secret", ClientVersion = ProtocolVersion.V070 });
        await client.JoinAsync(name);
        Assert.True(await client.PumpUntilAsync(() => client.World.Self.MoveCount > 0, TimeSpan.FromSeconds(10)), "not in the world");
        lock (Context.World.Sync) return (client, Context.World.FindPlayer(name)!);
    }

    private MonsterDefinition[] In(int scene, string name) => Context.Data.Monsters.InScene(scene).Where(m => m.Name == name && m.SummonedBy.Length == 0).ToArray();

    [Client070InstallFact]
    public async Task The_story_pirates_are_beaten_alone_in_four_of_five_fights()
    {
        (GameClient client, ClientSession session) = await JoinAsync("storyfoes");
        using GameClient _ = client;
        lock (Context.World.Sync)
        {
            var audit = new QuestAudit(Context, session);
            foreach ((int id, MonsterDefinition[] stand) in new[] { (1057, In(1035999, "Pirate")), (1060, In(1035999, "Viking").Where(m => m.OnlyFor.Contains(1060)).ToArray()) })
            {
                Assert.Equal(id == 1057 ? 5 : 1, stand.Length);
                int level = audit.LevelOf(audit.Book.Find(id)!);
                foreach (MonsterDefinition m in stand)
                {
                    int won = audit.WinsInOrdinaryGear(m, level);
                    output.WriteLine($"{id} {m.Name} {m.Id} level {m.Level} at {m.X}, {m.Z}: a captain of {level} won {won} %, {audit.Neighbours(m).Count} beside");
                    Assert.Empty(audit.Neighbours(m));
                    Assert.True(won >= 80, $"{id}: {won} %");
                }
            }
        }
    }

    [Client070InstallFact]
    public async Task The_weaker_Viking_counts_for_his_own_quest_alone()
    {
        (GameClient client, ClientSession s) = await JoinAsync("onlyviking");
        using GameClient _ = client;
        lock (Context.World.Sync)
        {
            MonsterDefinition weak = In(1035999, "Viking").Single(m => m.OnlyFor.Count > 0), strong = Context.Data.Monsters.Values.First(m => m.Name == "Viking Swordsman");
            int Count(int id) => s.Character.Quests.First(q => q.Id == id).Count;
            foreach (int id in new[] { 1060, 849, 5240200 }) s.Character.Quests.Add(new QuestProgress { Id = id });
            s.OnMonsterKilled(weak.Id);
            Assert.Equal((1, 0, 0), (Count(1060), Count(849), Count(5240200)));
            s.OnMonsterKilled(strong.Id);
            Assert.Equal((1, 1), (Count(849), Count(5240200)));
        }
    }

    /// <summary>The owner: "I want the amount of monsters close to what is being scanned in bbo" (docs/bbo-density-1229.csv).</summary>
    [Client070InstallFact]
    public void The_rare_pirates_stand_in_BBOs_numbers_one_at_a_time()
    {
        float alone = Context.Data.Rules.Combat.AggroRadius;
        foreach ((int scene, string name, int count) in new[] { (1001999, "Viking Lord", 2), (1003999, "Viking Lord", 3), (1007999, "Viking Lord", 3), (1035999, "Viking Lord", 3), (1505999, "Pirate King", 7), (1508018, "Vampire Bat", 6), (1007999, "Viking Swordsman", 0) })
        {
            MonsterDefinition[] stand = In(scene, name);
            if (name == "Viking Swordsman") // 63503: five of London's stand alone, however many there are
            {
                int lone = stand.Count(m => !Context.Data.Monsters.InScene(scene).Any(o => o != m && o.Aggressive && o.SummonedBy.Length == 0 && QuestAudit.Far(o.X, o.Z, m.X, m.Z) <= alone));
                Assert.True(lone >= 5, $"{lone} {name} stand alone in {scene}");
                continue;
            }
            Assert.True(stand.Length == count, $"{name} in {scene}: {stand.Length}, not {count}");
            foreach (MonsterDefinition m in stand)
            {
                MonsterDefinition next = Context.Data.Monsters.InScene(scene).Where(o => o != m && o.Aggressive && o.SummonedBy.Length == 0).MinBy(o => QuestAudit.Far(o.X, o.Z, m.X, m.Z))!;
                float gap = QuestAudit.Far(next.X, next.Z, m.X, m.Z);
                output.WriteLine($"{scene} {name} at {m.X}, {m.Z}: {next.Name} {gap:F1} m away");
                Assert.True(gap > alone, $"{scene} {name} {m.Id}: {next.Name} {gap:F1} m beside it");
            }
        }
    }

    /// <summary>A saved game with the task open goes on, also far below the level it is offered at now.</summary>
    [ClientInstallTheory]
    [InlineData(787, 3)] [InlineData(604, 3)] [InlineData(696, 0)] [InlineData(868, 0)] [InlineData(1078, 0)]
    [InlineData(591, 2)] [InlineData(86, 0)] [InlineData(119, 0)] [InlineData(90150, 0)] [InlineData(4030101, 2)] [InlineData(4080100, 0)]
    public async Task A_task_taken_before_the_change_can_be_finished(int id, int had)
    {
        (GameClient client, ClientSession s) = await JoinAsync($"oldsave{id}");
        using GameClient _ = client;
        lock (Context.World.Sync)
        {
            QuestDefinition q = QuestBook.For(Context.Settings).Find(id)!;
            Assert.True(q.MinLevel == 0 || s.ProfessionLevel < q.MinLevel);
            var open = new QuestProgress { Id = id, Count = had };
            if (q.Targets.Count > 0) open.Counts = new() { [q.Targets[0].Name] = had };
            s.Character.Quests.Add(open);
            Assert.True(s.QuestActive(id));
            if (q.Kind == QuestKind.Board)
            {
                Assert.NotNull(SeaBattleBook.For(Context.Settings).Find(q.TargetName));
                typeof(ClientSession).GetMethod("CountBoarding", BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(s, [q.TargetName, QuestKind.Board]);
            }
            else
                foreach ((string name, int left) in q.Targets.Count > 0 ? q.Targets.Select((t, i) => (t.Name, t.Amount - (i == 0 ? had : 0))).ToArray() : [(q.TargetName, q.Count - had)])
                {
                    MonsterDefinition foe = Context.Data.Monsters.Values.First(m => m.Scene > 0 && m.CountsFor(id) && (q.Targets.Count > 0 ? QuestNames.CountsFor(q, name, m.Name) : QuestNames.Matches(name, m.Name)));
                    for (int i = 0; i < left; i++) s.OnMonsterKilled(foe.Id);
                }
            Assert.True(open.Count >= q.Count, $"{id}: {open.Count} of {q.Count}");
        }
    }

    [Fact]
    public void Later_offers_hold_back_nothing_that_follows()
    {
        QuestBook book = QuestBook.For(Context.Settings);
        Assert.True(book.StepReached(book.Find(605)!, id => id == 603)); // 604 is for captains of 80
        Assert.True(book.StepReached(book.Find(606)!, id => id is 603 or 605));
        Assert.Equal(605, book.Find(603)!.Next);
        foreach (int late in new[] { 604, 696, 86, 119, 90150, 4080100, 787 })
            Assert.DoesNotContain(book.Quests, q => q.Prerequisites.Contains(late) && q.MinLevel < book.Find(late)!.MinLevel);
    }

    [Client070InstallFact]
    public async Task The_guard_of_Goree_lets_the_two_quests_in_free()
    {
        (GameClient client, ClientSession s) = await JoinAsync("goreefree");
        using GameClient _ = client;
        lock (Context.World.Sync)
        {
            SceneLink door = SceneLinks.Load(Context.Settings).Links.Single(l => l.Scene == 1038002 && l.TargetScene == 1038020);
            Assert.Equal(100_000, s.FeeOf(door));
            foreach (int id in new[] { 5330200, 9620901 })
            {
                var open = new QuestProgress { Id = id };
                s.Character.Quests.Add(open);
                Assert.Equal(0, s.FeeOf(door));
                s.Character.Quests.Remove(open);
            }
            Assert.Equal(100_000, s.FeeOf(door));
        }
    }
}
