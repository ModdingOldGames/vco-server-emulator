using System.Diagnostics;
using OpenVCO.Client;
using OpenVCO.Protocol;
using OpenVCO.Client.World;
using OpenVCO.Formats.Navigation;
using VoyageCentury.Core.Sessions;
using Xunit;
using Xunit.Abstractions;

namespace OpenVCO.Integration.Tests;

/// <summary>
/// Soldier96 rc8 MOVE-01 ("there is some delays in the movement", walking round Athens Port): how long a walk order takes to
/// come back as the own placement, and how long a walker stands at each corner of a routed walk before the next leg arrives.
/// The server routes a walker round obstacles with A* and sends one leg at a time (ClientSession.Navigation.cs); each leg
/// used to go out 0.15 s after the one before had ended (ClientSession.Travel.cs TimeToDestination's pad), so the client
/// stood still and switched to its standing clip at every corner.
/// </summary>
[Collection("server")]
public sealed class MovementLatencyTests
{
    private const int AthensPort = 1024002;
    private static readonly TimeSpan Wait = TimeSpan.FromSeconds(10);

    private readonly ServerFixture _fixture;
    private readonly ITestOutputHelper _output;

    public MovementLatencyTests(ServerFixture fixture, ITestOutputHelper output)
    {
        _fixture = fixture;
        _output = output;
    }

    private World World => _fixture.Server!.Context.World;

    /// <summary>Pumps without GameClient.PumpUntilAsync's 15 ms sleep, so the times are those of the packets' arrival.</summary>
    private static bool SpinUntil(GameClient client, Func<bool> condition, TimeSpan timeout)
    {
        var clock = Stopwatch.StartNew();
        while (clock.Elapsed < timeout)
        {
            client.Pump();
            if (condition()) return true;
            Thread.Yield();
        }
        return false;
    }

    [ClientInstallFact]
    public async Task Walk_orders_answer_at_once_and_route_legs_follow_without_a_stop()
    {
        using var client = new GameClient(new GameClientOptions { Host = "127.0.0.1", ListPort = _fixture.Server!.ListPort, Account = "itmovelag", Password = "secret" });
        await client.JoinAsync("Itmovelag");
        Assert.True(await client.PumpUntilAsync(() => client.World.Self.MoveCount > 0, Wait), "not in the world");
        client.Say("/go " + AthensPort);
        Assert.True(await client.PumpUntilAsync(() => client.World.SceneId == AthensPort && client.World.Self.MoveCount > 0, Wait), "not in Athens Port");
        await client.PumpUntilAsync(() => false, TimeSpan.FromMilliseconds(500));
        Entity self = client.World.Self;
        NavGrid grid = SceneNavigation.ForMovement(_fixture.Server!.Context.Settings.ResourcePath, AthensPort, atSea: false)!;

        // 1. Order to answer: short straight walks back and forth from where the character stands.
        (float sx, float sz) = self.PositionAt(GameClient.Now);
        var answers = new List<double>();
        for (int i = 0; i < 8; i++)
        {
            float a = i * MathF.PI / 4f;
            (float tx, float tz) = (sx + 3f * MathF.Cos(a), sz + 3f * MathF.Sin(a));
            if (!grid.IsWalkable(tx, tz) || !grid.LineOfSightClear(sx, sz, tx, tz)) continue;
            int count = self.MoveCount;
            var clock = Stopwatch.StartNew();
            client.MoveTo(tx, tz);
            Assert.True(SpinUntil(client, () => self.MoveCount != count, Wait), "no answer to a walk order");
            answers.Add(clock.Elapsed.TotalMilliseconds);
            await client.PumpUntilAsync(() => !self.IsMoving(GameClient.Now), Wait);
            client.MoveTo(sx, sz);
            await client.PumpUntilAsync(() => false, TimeSpan.FromMilliseconds(50));
            await client.PumpUntilAsync(() => !self.IsMoving(GameClient.Now), Wait);
        }
        Assert.NotEmpty(answers);

        // 2. A routed walk: a goal the straight line cannot reach, three or more legs.
        (sx, sz) = self.PositionAt(GameClient.Now);
        (float X, float Z)? goal = null;
        for (float r = 20f; r <= 90f && goal == null; r += 5f)
            for (int k = 0; k < 36 && goal == null; k++)
            {
                float a = k * MathF.PI / 18f;
                float gx = sx + r * MathF.Cos(a), gz = sz + r * MathF.Sin(a);
                if (!grid.IsWalkable(gx, gz) || grid.LineOfSightClear(sx, sz, gx, gz)) continue;
                if (grid.FindPath(sx, sz, gx, gz, 200000, 0) is { Count: >= 3 }) goal = (gx, gz);
            }
        Assert.True(goal != null, "no routed goal near the Athens Port arrival");
        var gaps = new List<double>();
        int legs = 0;
        double arrival = double.NaN;
        client.MoveTo(goal.Value.X, goal.Value.Z);
        var end = GameClock.UtcNow + TimeSpan.FromSeconds(60);
        while (GameClock.UtcNow < end)
        {
            int count = self.MoveCount;
            double left = double.IsNaN(arrival) ? 0 : Math.Max(0, arrival - GameClient.Now);
            if (!SpinUntil(client, () => self.MoveCount != count, TimeSpan.FromSeconds(left + 1.5))) break;
            double now = GameClient.Now;
            if (!double.IsNaN(arrival)) gaps.Add((now - arrival) * 1000.0);
            legs++;
            float dx = self.DestX - self.X, dz = self.DestZ - self.Z;
            arrival = self.MoveStartTime + MathF.Sqrt(dx * dx + dz * dz) / Math.Max(0.01f, self.Speed);
        }
        double Median(List<double> v) { var s = v.OrderBy(x => x).ToList(); return s[s.Count / 2]; }
        _output.WriteLine($"order -> own placement: median {Median(answers):F1} ms, max {answers.Max():F1} ms ({answers.Count} orders)");
        _output.WriteLine($"routed walk to ({goal.Value.X:F1}, {goal.Value.Z:F1}): {legs} legs; standing at a corner: " +
            (gaps.Count > 0 ? $"median {Median(gaps):F1} ms, max {gaps.Max():F1} ms" : "none") + " [" + string.Join(", ", gaps.Select(g => g.ToString("F0"))) + "]");
        Assert.True(legs >= 2, "the routed walk came as one leg");
        Assert.True(Median(answers) < 50, $"a walk order took {Median(answers):F1} ms to answer");
        // the next leg reaches the client before (or within a frame or two after) the walker reaches the corner
        Assert.True(gaps.Max() < 40, $"the walker stood {gaps.Max():F0} ms at a corner");
    }
}
