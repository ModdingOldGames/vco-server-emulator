using System.Text.Json;
using OpenVCO.Bots.Behaviours;
using OpenVCO.Bots.Knowledge;
using OpenVCO.Client;
using VoyageCentury.Core.Data;
using VoyageCentury.Core.Persistence;
using VoyageCentury.Core.Sessions;
using Xunit;
using Xunit.Abstractions;

namespace OpenVCO.Integration.Tests;

/// <summary>
/// Quests with several targets whose names hold each other ("Viking" and "Viking Lord", quest 849): a kill counts for the target
/// that names it best and never for the general one, whatever is killed first (Lorântes, 2026-12-26). The server, the bots and the
/// Voyage Log's links share one rule, TargetNames.Best.
/// </summary>
[Collection("server")]
public sealed class QuestTargetCountTests(ServerFixture fixture, ITestOutputHelper output)
{
    private static readonly TimeSpan Wait = TimeSpan.FromSeconds(10);

    private ServerContext Context => fixture.Server!.Context;

    private World World => Context.World;

    private QuestBook Book => QuestBook.For(fixture.Server!.Settings);

    /// <summary>The quests with a target that also fits another target's name.</summary>
    private static readonly int[] Known = [122, 826, 849, 60802, 64701, 6510102];

    private static string[] Names(QuestDefinition q) => q.Targets.Select(t => t.Name).ToArray();

    private List<QuestDefinition> Nested() => Book.Quests.Where(q => q.Kind == QuestKind.Kill && q.Targets.Count > 1
        && q.Targets.Any(a => q.Targets.Any(b => a.Name != b.Name && QuestNames.Matches(a.Name, b.Name)))).OrderBy(q => q.Id).ToList();

    [Fact]
    public void A_kill_goes_to_the_target_that_names_it_best()
    {
        string[] raid = ["Viking", "Viking Lord"];
        foreach (string[] order in new[] { raid, raid.Reverse().ToArray() })
        {
            Assert.Equal(["Viking Lord"], TargetNames.Best(order, "Viking Lord"));
            Assert.Equal(["Viking"], TargetNames.Best(order, "Viking"));
            Assert.Equal(["Viking"], TargetNames.Best(order, "Viking Axeman"));
            Assert.Empty(TargetNames.Best(order, "Bull Frog"));
        }
        // no equal name: the longest one held in it; ships as well
        Assert.Equal(["Cave Lizard"], TargetNames.Best(["Lizard", "Cave Lizard"], "Steel skin cave lizard"));
        Assert.Equal(["Crete Falcon Armed Ship"], TargetNames.Best(["Falcon Armed Ship", "Crete Falcon Armed Ship"], "Crete Falcon Armed Ship"));
        Assert.Equal(["Falcon Armed Ship"], TargetNames.Best(["Falcon Armed Ship", "Crete Falcon Armed Ship"], "Cape of Good Hope Falcon Armed Ship"));
        // one target alone: as before
        Assert.Equal(["Viking"], TargetNames.Best(["Viking"], "Viking Lord"));
    }

    [Client070InstallFact]
    public async Task Every_quest_with_such_names_counts_right_in_both_orders()
    {
        List<QuestDefinition> nested = Nested();
        foreach (QuestDefinition q in nested) output.WriteLine($"{q.Id} {q.Name}: {string.Join(", ", q.Targets.Select(t => $"{t.Amount} {t.Name}"))}");
        Assert.Equal(Known, nested.Select(q => q.Id));
        using var client = new GameClient(new GameClientOptions { Host = "127.0.0.1", ListPort = fixture.Server!.ListPort, Account = "leadercount", Password = "secret" });
        await client.JoinAsync("leadercount");
        ClientSession? s = null;
        Assert.True(await client.PumpUntilAsync(() => { lock (World.Sync) return (s = World.Sessions.LastOrDefault(o => o.Name == "leadercount" && o.InWorld)) != null; }, Wait), "not in the world");
        lock (World.Sync)
        {
            foreach (QuestDefinition q in nested)
                foreach (bool backwards in new[] { false, true })
                {
                    List<QuestItem> order = backwards ? q.Targets.AsEnumerable().Reverse().ToList() : [.. q.Targets];
                    s!.Character.Quests.RemoveAll(p => p.Id == q.Id);
                    var row = new QuestProgress { Id = q.Id, Terms = QuestProgress.CurrentTerms };
                    s.Character.Quests.Add(row);
                    int total = 0;
                    foreach (QuestItem target in order)
                    {
                        MonsterDefinition prey = Context.Data.Monsters.Values.Where(m => QuestNames.CountsFor(q, target.Name, m.Name))
                            .OrderBy(m => m.Name == target.Name ? 0 : 1).ThenBy(m => m.Id).First();
                        // one too many: it must not spill over to another target
                        for (int i = 0; i < Math.Max(1, target.Amount) + (target == order[^1] ? 0 : 1); i++) s.OnMonsterKilled(prey.Id);
                        total += Math.Max(1, target.Amount);
                        Assert.Equal(Math.Max(1, target.Amount), row.Counts![target.Name]);
                        Assert.Equal(total, row.Count);
                    }
                    Assert.Equal(q.Count, row.Count);
                }
            s!.Character.Quests.RemoveAll(p => Known.Contains(p.Id));
        }
    }

    /// <summary>A task under way from before: its Lord was counted as a Viking, so ten "Vikings" are full and one Lord finishes it.</summary>
    [Client070InstallFact]
    public async Task A_raid_under_way_needs_one_Lord_and_its_links_lead_to_the_right_ones()
    {
        QuestDefinition raid = Book.Find(849)!;
        using var client = new GameClient(new GameClientOptions { Host = "127.0.0.1", ListPort = fixture.Server!.ListPort, Account = "leaderold", Password = "secret" });
        await client.JoinAsync("leaderold");
        ClientSession? s = null;
        Assert.True(await client.PumpUntilAsync(() => { lock (World.Sync) return (s = World.Sessions.LastOrDefault(o => o.Name == "leaderold" && o.InWorld)) != null; }, Wait), "not in the world");
        lock (World.Sync)
        {
            MonsterDefinition lord = Context.Data.Monsters.Values.First(m => m.Name == "Viking Lord");
            var row = new QuestProgress { Id = raid.Id, Terms = QuestProgress.CurrentTerms, Count = 10, Counts = new() { ["Viking"] = 10 } };
            s!.Character.Quests.Add(row);
            // the log's links: the Lords are nobody's "Viking"
            HashSet<(int, float, float)> Spots(string name)
            {
                var hunts = (System.Collections.IEnumerable)typeof(ClientSession).GetMethod("JournalHunts", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)!.Invoke(s, [raid, row])!;
                return JsonSerializer.SerializeToElement(hunts.Cast<object>().ToArray()).EnumerateArray().Single(l => l.GetProperty("Name").GetString() == name).GetProperty("Spots").EnumerateArray()
                    .Select(p => (p.GetProperty("Scene").GetInt32(), p.GetProperty("X").GetSingle(), p.GetProperty("Z").GetSingle())).ToHashSet();
            }
            HashSet<(int, float, float)> Homes(Func<MonsterDefinition, bool> which) => Context.Data.Monsters.Values.Where(m => m.Scene > 0 && m.Bounty == null && which(m)).Select(m => (m.Scene, m.X, m.Z)).ToHashSet();
            // "Viking" are all the ordinary ones, in five suburbs; not the guards of a treasure, not the strong one who is back after
            // twenty minutes, not the weak one who counts for 1060 alone
            bool Ordinary(MonsterDefinition m) => m.Name is "Viking Swordsman" or "Viking Axeman" or "Viking Gunner" && m.SummonedBy.Length == 0;
            HashSet<(int, float, float)> all = Homes(Ordinary), alone = [(1007999, 61, 75), (1007999, 40, 75), (1007999, 61, 54), (1007999, 61, 96), (1007999, 82, 82)];
            Assert.Equal([1001999, 1003999, 1004999, 1007999, 1035999], all.Select(p => p.Item1).Distinct().Order());
            Assert.ProperSuperset(alone, all);
            // the five of London stand alone; everywhere else at least two more join in (ClientSession.VoyageLog.cs: near his own level a
            // captain is led to where one or two attack, from fifteen below his reach on to all of them)
            float sight = Context.Data.Rules.Combat.AggroRadius;
            int Beside(MonsterDefinition m) => Context.Data.Monsters.InScene(m.Scene).Count(o => o.Id != m.Id && o.Aggressive && o.SummonedBy.Length == 0 && QuestAudit.Far(o.X, o.Z, m.X, m.Z) < sight);
            Assert.Equal(alone, Homes(m => Ordinary(m) && Beside(m) == 0));
            Assert.Equal(alone, Homes(m => Ordinary(m) && Beside(m) <= 1));
            foreach ((int skill, HashSet<(int, float, float)> led) in new[] { (1, alone), (62, alone), (71, alone), (72, all), (100, all) })
            {
                Research070Helpers.SetSkill(Context, s, "SKILL_SWORD", skill);
                Assert.Equal(Homes(m => m.Name == "Viking Lord"), Spots("Viking Lord"));
                Assert.Equal(led, Spots("Viking"));
            }
            var audit = new QuestAudit(Context, s);
            MonsterDefinition single = Context.Data.Monsters.Values.First(m => Ordinary(m) && Beside(m) == 0), group = Context.Data.Monsters.Values.Where(Ordinary).MaxBy(Beside)!;
            foreach (int level in new[] { 62, 72 })
                output.WriteLine($"a captain of {level} in ordinary gear wins {audit.WinsInOrdinaryGear(single, level)} % against one, {audit.WinsInOrdinaryGear(group, level)} % where {Beside(group)} more join in");
            Assert.True(audit.WinsInOrdinaryGear(single, 62) > audit.WinsInOrdinaryGear(group, 62));
            s.OnMonsterKilled(lord.Id);
            Assert.Equal(raid.Count, row.Count);
            Assert.Equal(1, row.Counts["Viking Lord"]);
        }
    }

    [Client070InstallFact]
    public void Bots_count_as_the_server_does()
    {
        foreach (QuestDefinition q in Nested())
            foreach (bool backwards in new[] { false, true })
            {
                List<(string Name, int Amount)> targets = q.Targets.Select(t => (t.Name, Math.Max(1, t.Amount))).ToList();
                List<string> creatures = Context.Data.Monsters.Values.Select(m => m.Name).Distinct().Where(n => QuestNames.Best(q, n).Count > 0).OrderBy(n => n).ToList();
                if (backwards) creatures.Reverse();
                foreach (string creature in creatures)
                {
                    // only this one killed, more than any target asks for
                    Dictionary<string, int> counted = QuestBehaviour.Counted(targets, new Dictionary<string, int> { [creature] = 50 }, new Dictionary<string, int>());
                    string meant = Assert.Single(QuestNames.Best(q, creature));
                    Assert.All(targets, t => Assert.Equal(t.Name == meant ? t.Amount : 0, counted[t.Name]));
                }
            }
    }
}
