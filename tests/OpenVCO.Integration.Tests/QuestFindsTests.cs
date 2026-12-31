using OpenVCO.Client;
using OpenVCO.Protocol;
using System.Text.Json;
using VoyageCentury.Core.Data;
using VoyageCentury.Core.Persistence;
using VoyageCentury.Core.Sessions;
using Xunit;
using Xunit.Abstractions;

namespace OpenVCO.Integration.Tests;

/// <summary>What a task asks for and only luck gave (owner 2026-12-29): while it is open a map of the treasure's level or higher leads
/// there, once, and the ships whose captains have the drawing give it up on 30 of 100; without the task nothing changes.</summary>
[Collection("server")]
public sealed class QuestFindsTests(ServerFixture fixture, ITestOutputHelper output)
{
    private const int Hannibal = 4040200, Mystic = 85802;
    private const string Tome = "IDName00000899", WaterTitan = "IDName00004047";
    private ServerContext Context => fixture.Server!.Context;

    private async Task<(GameClient, ClientSession)> JoinAsync(string account)
    {
        var client = new GameClient(new GameClientOptions { Host = "127.0.0.1", ListPort = fixture.Server!.ListPort, Account = account, Password = "secret", ClientVersion = ProtocolVersion.V070 });
        await client.JoinAsync(account);
        Assert.True(await client.PumpUntilAsync(() => client.World.Self.MoveCount > 0, TimeSpan.FromSeconds(10)), "not in the world");
        lock (Context.World.Sync) return (client, Context.World.FindPlayer(account)!);
    }

    private static void Open(ClientSession s, int quest)
    {
        s.Character.Quests.Clear();
        s.Character.Quests.Add(new QuestProgress { Id = quest, Terms = QuestProgress.CurrentTerms });
    }

    [Client070InstallFact]
    public async Task A_map_leads_to_the_treasure_a_task_asks_for_once()
    {
        var (client, s) = await JoinAsync("questmap");
            lock (Context.World.Sync)
            {
                var random = new Random(7);
                s.Character.Quests.Clear();
                Assert.Null(s.MapForTask(4, 0, random));
                Open(s, Hannibal);
                string advice = s.AdviceText(QuestBook.For(Context.Settings).Find(Hannibal)!);
                output.WriteLine(advice);
                Assert.Contains("a treasure map of level 3 or higher leads to Tome of Hannibal", advice);
                Assert.Contains("Barcelona", advice);
                Assert.Null(s.MapForTask(2, 0, random)); // the map's level is below the treasure's
                TreasureMapRecord map = s.MapForTask(3, 1, random)!;
                Assert.Equal((Tome, 3, 1, false), (map.Treasure, map.Level, map.Material, map.Authenticated));
                Assert.Contains(map.Spot, TreasureBook.For(Context.Settings).ByKey[Tome].Spots);
                Assert.Null(s.MapForTask(3, 1, random)); // once for the task, so nobody digs it up again and again
                Assert.DoesNotContain("Tome of Hannibal", s.AdviceText(QuestBook.For(Context.Settings).Find(Hannibal)!));
                Open(s, Hannibal);
                Assert.Equal(Tome, s.MapForTask(4, 0, random)!.Treasure);
                Open(s, Hannibal);
            }
        using (client)
        {
            client.Say("/give TreasureMap3 1");
            Assert.True(await client.PumpUntilAsync(() => { lock (Context.World.Sync) return s.TreasureMaps.Any(m => m.Treasure == Tome); }, TimeSpan.FromSeconds(10)), "the map in the bag leads elsewhere");
            lock (Context.World.Sync)
            {
                Open(s, Hannibal);
                Assert.Null(s.MapForTask(3, 0, new Random(7))); // a map to it is in the bag already
            }
            client.Say($"/give {Tome} 1");
            Assert.True(await client.PumpUntilAsync(() => { lock (Context.World.Sync) return s.Owned(Tome) > 0; }, TimeSpan.FromSeconds(10)), "no treasure given");
            lock (Context.World.Sync) Assert.Null(s.MapForTask(4, 0, new Random(7))); // it is had already
        }
    }

    [Client070InstallFact]
    public async Task A_captain_gives_up_the_drawing_a_task_asks_for()
    {
        var (client, s) = await JoinAsync("questdrawing");
        using (client)
            lock (Context.World.Sync)
            {
                var ship = new SeaNpcDefinition { Name = "Hilton Laces", Rank = 9 };
                double Share(string name) { var random = new Random(11); ship.Name = name; int got = 0; for (int i = 0; i < 5000; i++) if (s.RollCaptainsDrawing(ship, random) == WaterTitan) got++; return got / 50.0; }
                s.Character.Quests.Clear();
                double before = Share("Hilton Laces");
                Open(s, Mystic);
                double open = Share("Hilton Laces"), other = Share("Edward Teach (Blackbeard)");
                string advice = s.AdviceText(QuestBook.For(Context.Settings).Find(Mystic)!);
                output.WriteLine($"without the task {before} %, with it {open} %, another captain {other} %; {advice}");
                Assert.InRange(before, 0, 2);
                Assert.InRange(open, 27, 33);
                Assert.InRange(other, 0, 2);
                Assert.Contains("on 30 of 100 of these ships you sink: ", advice);
                Assert.Contains("Hilton Laces", advice);
            }
    }

    [Client070InstallFact]
    public async Task The_offer_of_the_Coquilhatville_sailboat_names_its_cost()
    {
        var (client, s) = await JoinAsync("questcost");
        using (client)
            lock (Context.World.Sync)
            {
                string advice = s.AdviceText(QuestBook.For(Context.Settings).Find(240)!);
                output.WriteLine(advice);
                Assert.Matches("You will need about [0-9]+0,000 silver for it", advice);
            }
    }

    [Fact]
    public void An_old_task_record_loads() => Assert.Null(JsonSerializer.Deserialize<QuestProgress>("{\"Id\":127,\"Count\":1}")!.Mapped);
}
