using OpenVCO.Client;
using VoyageCentury.Core.Data;
using VoyageCentury.Core.Sessions;
using Xunit;
using Xunit.Abstractions;

namespace OpenVCO.Integration.Tests;

/// <summary>What a hard quest says before it is accepted, and where its link leads (coordinator 2026-12-30). After a run of the quest audit
/// with VCO_WRITE_QUEST_AUDIT=1, which writes the advice and the places of the links.</summary>
[Collection("server")]
public sealed class QuestHintTests(ServerFixture fixture, ITestOutputHelper output)
{
    [Client070InstallFact]
    public async Task A_hard_quest_says_so_before_it_is_accepted()
    {
        using var client = new GameClient(new GameClientOptions { Host = "127.0.0.1", ListPort = fixture.Server!.ListPort, Account = "questmark", Password = "secret", ClientVersion = OpenVCO.Protocol.ProtocolVersion.V070 });
        await client.JoinAsync("questmark");
        Assert.True(await client.PumpUntilAsync(() => client.World.Self.MoveCount > 0, TimeSpan.FromSeconds(10)));
        ServerContext context = fixture.Server.Context;
        lock (context.World.Sync)
        {
            ClientSession s = context.World.FindPlayer("questmark")!;
            QuestBook book = QuestBook.For(context.Settings);
            string Says(int quest, int level)
            {
                InstanceBalanceTests.EquipFighter(s, 0, "SKILL_SWORD", level);
                string says = s.AdviceText(book.Find(quest)!);
                output.WriteLine($"{quest} at {level}: {says}");
                return says;
            }
            // companions are enough
            foreach ((int quest, int level, string foe) in new[] { (838, 44, "Black Spider"), (840, 48, "Skeletal Knight"), (64201, 61, "Giant Lord") })
            {
                string says = Says(quest, level);
                Assert.Contains(foe, says);
                Assert.Contains("before that bring companions", says);
            }
            // they are not: no promise, but when to come back
            QuestAdvice chief = QuestAdvice.For(context.Settings)[859];
            Assert.InRange(chief.Party, 71, 119);
            string hard = Says(859, 70);
            Assert.Contains("Caveman Chieftain", hard);
            Assert.Contains("far too strong for you now, even with four companions", hard);
            Assert.Contains(chief.Party.ToString(), hard);
            Assert.DoesNotContain("before that bring", hard);
            Assert.DoesNotContain("even with four companions", Says(859, chief.Party));
        }
        lock (context.World.Sync)
        {
            // the highest level there is: do they win there?
            var audit = new QuestAudit(context, context.World.FindPlayer("questmark")!);
            foreach (QuestAdvice advice in QuestAdvice.For(context.Settings).Values.Where(a => a.Party >= 119).DistinctBy(a => a.Foe))
            {
                MonsterDefinition foe = audit.Easiest(advice.Foe);
                List<MonsterDefinition> beside = [.. audit.Neighbours(foe)];
                output.WriteLine($"at 120: {advice.Foe} (level {foe.Level}, {foe.Hp} HP, attack {foe.Attack}) with {beside.Count}: four companions win {audit.PartyWins(foe, beside, 120, 5, 40).Lives} % in gear ten levels older, {audit.PartyWins(foe, beside, 120, 5, 40, 0).Lives} % in gear of the level");
            }
        }
        foreach ((int quest, QuestAdvice advice) in QuestAdvice.For(context.Settings).Where(a => a.Value.Party > 0).OrderBy(a => a.Key))
            output.WriteLine($"even four companions are too few: {quest}, {advice.Foe} (level {advice.FoeLevel}), a party from {advice.Party}, alone from {advice.Alone}");
    }

    [Theory]
    [InlineData(838)]
    [InlineData(840)]
    public void The_link_leads_to_a_foe_that_stands_alone(int quest)
    {
        string[] lines = File.ReadAllLines(Path.Combine(TestEnvironment.RepositoryRoot, "docs", "quest-audit-spots.csv"));
        int beside = Array.IndexOf(lines[0].TrimStart('\uFEFF').Split(','), "attack_with_him"), id = Array.IndexOf(lines[0].TrimStart('\uFEFF').Split(','), "quest");
        string[] row = lines.Skip(1).Select(l => l.Split(',')).Single(r => r[id] == quest.ToString());
        Assert.Equal("0", row[beside]);
    }
}
