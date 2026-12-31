using OpenVCO.Client;
using OpenVCO.Formats.Navigation;
using OpenVCO.Protocol;
using VoyageCentury.Core.Data;
using VoyageCentury.Core.Sessions;
using Xunit;
using Xunit.Abstractions;

namespace OpenVCO.Integration.Tests;

/// <summary>The level-20 groups of the fleet quests 787, 794 and 795: a captain of 20 alone, in gear of level ten, wins about seven of
/// ten where they stand together (794, owner 2026-12-29); at 787 and 795 they stand apart, so that he meets one at a time whatever his
/// weapon. They stand only for these three quests.</summary>
[Collection("server")]
public sealed class FleetQuestFightTests(ServerFixture fixture, ITestOutputHelper output)
{
    [Client070InstallFact]
    public async Task A_lone_captain_of_twenty_wins_about_seven_of_ten()
    {
        ServerContext context = fixture.Server!.Context;
        using var client = new GameClient(new GameClientOptions { Host = "127.0.0.1", ListPort = fixture.Server!.ListPort, Account = "fleetfights", Password = "secret", ClientVersion = ProtocolVersion.V070 });
        await client.JoinAsync("fleetfights");
        Assert.True(await client.PumpUntilAsync(() => client.World.Self.MoveCount > 0, TimeSpan.FromSeconds(10)), "not in the world");
        lock (context.World.Sync)
        {
            var audit = new QuestAudit(context, context.World.FindPlayer("fleetfights")!);
            foreach ((int id, string name) in new[] { (787, "Small Wildman"), (794, "Reykjavik Monster"), (795, "Imperial's Grave Robber") })
            {
                Assert.Equal(name, audit.Book.Find(id)!.TargetName);
                // where most of them stand together: at 787 and 795 all alike, at 794 one spot has three beside it and one none
                MonsterDefinition monster = context.Data.Monsters.Values.Where(m => m.Name == name).OrderByDescending(m => audit.Neighbours(m).Count).ThenBy(m => m.Id).First();
                int won = audit.WinsInOrdinaryGear(monster, 20);
                output.WriteLine($"{id} {name}: attack {monster.Attack}, won {won} %, {audit.Neighbours(monster).Count} beside");
                if (id == 794) Assert.InRange(won, 60, 85);
            }
            // 787 and 795: whoever walks up to one is seen by no other, also when both stroll; four at once beat an axe of 20 and a blade of 16
            float alone = context.Data.Rules.Combat.AggroRadius + context.Data.Rules.Combat.MonsterWanderRadius;
            foreach ((string name, int scene, int count) in new[] { ("Small Wildman", 1602101, 4), ("Imperial's Grave Robber", 1058999, 8) })
            {
                List<MonsterDefinition> all = context.Data.Monsters.InScene(scene).Where(m => m.Aggressive && m.SummonedBy.Length == 0).ToList(), band = all.Where(m => m.Name == name).ToList();
                Assert.Equal(count, band.Count);
                foreach (MonsterDefinition m in band)
                {
                    MonsterDefinition next = all.Where(o => o != m).MinBy(o => QuestAudit.Far(o.X, o.Z, m.X, m.Z))!;
                    Assert.True(QuestAudit.Far(next.X, next.Z, m.X, m.Z) > alone, $"{name} {m.Id}: {next.Name} {QuestAudit.Far(next.X, next.Z, m.X, m.Z):F1} m beside it");
                }
                foreach (string weapon in new[] { "SKILL_SWORD", "SKILL_FALCHION", "SKILL_AXE", "SKILL_SHOT" })
                {
                    int ready = audit.Wins(band[0], weapon, 16, 10, true);
                    output.WriteLine($"  {name}, {weapon}: skill 16, gear 10 {ready} %, skill 1, gear 1 {audit.Wins(band[0], weapon, 1, 1, true)} %");
                    Assert.True(ready >= 90, $"{name}, {weapon}: {ready} %");
                }
            }
            // 794: BBO has them among pirates of 44; ours stand out of the pirates' reach, and so does the way from the city gate
            float reach = context.Data.Rules.Combat.AggroRadius + context.Data.Rules.Combat.MonsterWanderRadius;
            var pirates = context.Data.Monsters.InScene(1004999).Where(m => m.Aggressive && m.Level > 25 && m.SummonedBy.Length == 0).ToList();
            float Clear(float x, float z) => pirates.Min(p => QuestAudit.Far(p.X, p.Z, x, z));
            NavGrid grid = SceneNavigation.ForMovement(TestEnvironment.ClientPath, 1004999, false)!;
            foreach (MonsterDefinition m in context.Data.Monsters.Values.Where(m => m.Name == "Reykjavik Monster"))
            {
                Assert.True(Clear(m.X, m.Z) > reach, $"{m.Id} at {m.X}, {m.Z}: a strong one {Clear(m.X, m.Z):F1} m away");
                (float X, float Z) at = (-108.78f, -81.49f); // where the city gate leads to (link 50015)
                float nearest = float.MaxValue;
                foreach ((float X, float Z) to in grid.FindPath(at.X, at.Z, m.X, m.Z)!)
                {
                    int steps = 1 + (int)QuestAudit.Far(at.X, at.Z, to.X, to.Z);
                    for (int i = 0; i <= steps; i++) nearest = Math.Min(nearest, Clear(at.X + (to.X - at.X) * i / steps, at.Z + (to.Z - at.Z) * i / steps));
                    at = to;
                }
                output.WriteLine($"794 {m.Id} at {m.X}, {m.Z}: strong ones {Clear(m.X, m.Z):F1} m away, {nearest:F1} m from the way");
                output.WriteLine($"  won {audit.WinsInOrdinaryGear(m, 20)} %, beside it {string.Join(", ", audit.Neighbours(m).Select(o => $"{o.Name} {QuestAudit.Far(o.X, o.Z, m.X, m.Z):F0} m"))}");
                Assert.True(nearest > reach, $"the way to {m.Id} passes a strong one at {nearest:F1} m");
            }
        }
    }
}
