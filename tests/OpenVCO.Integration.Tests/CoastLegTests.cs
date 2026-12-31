using OpenVCO.Bots.Knowledge;
using OpenVCO.Bots.Navigation;
using OpenVCO.Bots.Perception;
using OpenVCO.Client;
using OpenVCO.Formats.Navigation;
using OpenVCO.Protocol;
using VoyageCentury.Core.Sessions;
using Xunit;
using Xunit.Abstractions;

namespace OpenVCO.Integration.Tests;

/// <summary>The autopilot off a coast: narrow water with many corners is sailed in one course, and a leg is given up only when the
/// ship no longer comes nearer.</summary>
[Collection("server")]
public sealed class CoastLegTests(ServerFixture fixture, ITestOutputHelper output)
{
    [Fact]
    public void A_slow_ship_that_comes_nearer_keeps_her_time()
    {
        var clock = new LegClock(0, 200f);
        for (int s = 1; s <= 900; s++) Assert.False(clock.Over(s, 200f - s * 0.2f), $"given up after {s} s");
    }

    [Fact]
    public void A_ship_that_circles_or_hangs_is_given_up()
    {
        var circles = new LegClock(0, 200f);
        var hangs = new LegClock(0, 200f);
        for (int s = 1; s <= 240; s++)
        {
            Assert.False(circles.Over(s, 200f + 4f * MathF.Sin(s / 5f)));
            Assert.False(hangs.Over(s, 200f));
        }
        Assert.True(circles.Over(241, 200f + 4f * MathF.Sin(241 / 5f)));
        Assert.True(hangs.Over(241, 200f));
    }

    /// <summary>Out of a port to the high seas and in from there to the quay. Genoa's way out has eight points and Alexandria's two, the
    /// others are straight; no other chart port has corners on its way out.</summary>
    [ClientInstallTheory]
    [InlineData("itcoastgenoa", 1018003, 1000001, 4)]
    [InlineData("itcoastalex", 1032003, 1000001, 2)]
    [InlineData("itcoastathens", 1024003, 1000001, 1)]
    [InlineData("itcoastgenoain", 1018003, 1018002, 0)]
    [InlineData("itcoastalexin", 1032003, 1032002, 0)]
    public async Task A_ship_sails_the_coast_in_few_orders(string account, int from, int to, int corners)
    {
        using GameClient client = await OffshoreAsync(account, from);
        (Navigator nav, BotPerception see) = Autopilot(client);
        if (corners > 0) Assert.True(Points(see, from, to) >= corners, "the way has fewer corners than before");
        nav.TravelTo(to);
        await SailAsync(client, nav, () => client.World.SceneId == to);
        Assert.True(client.World.SceneId == to, $"scene {client.World.SceneId}: {nav.LastFailure}");
        // corners go out as one order; a straight way is asked for again up to twice, as on land
        if (corners > 0) Assert.InRange(nav.MovesIssued, 1, corners > 1 ? 2 : 3);
    }

    /// <summary>The whole way is one order, so whatever breaks it off in the middle must be noticed and the way planned anew.</summary>
    [ClientInstallTheory]
    [InlineData("itcoasthand", "steered by hand")]
    [InlineData("itcoaststop", "stopped")]
    [InlineData("itcoastresume", "autopilot stopped and started again")]
    public async Task A_way_broken_off_in_the_middle_is_planned_anew(string account, string how)
    {
        const int offshore = 1018003, highSeas = 1000001;
        using GameClient client = await OffshoreAsync(account, offshore);
        (Navigator nav, BotPerception see) = Autopilot(client);
        (float startX, float startZ) = see.Position;
        float Gone() => see.DistanceTo(startX, startZ);
        nav.TravelTo(highSeas);
        await SailAsync(client, nav, () => Gone() > 40f);
        Assert.True(Gone() > 40f && client.World.SceneId == offshore, "never got under way");
        int orders = nav.MovesIssued;
        float broken = Gone();
        switch (how)
        {
            case "steered by hand":
                client.MoveTo(startX, startZ);
                await SailAsync(client, nav, () => Gone() < broken - 10f);
                Assert.True(Gone() < broken - 10f, "the order by hand was not sailed");
                break;
            case "stopped":
                client.Stop();
                break;
            default:
                nav.Stop();
                Assert.True(await client.PumpUntilAsync(() => !see.IsMoving, TimeSpan.FromSeconds(15)), "did not come to rest");
                Assert.Equal(orders, nav.MovesIssued);
                nav.TravelTo(highSeas);
                break;
        }
        await SailAsync(client, nav, () => client.World.SceneId == highSeas);
        Assert.True(client.World.SceneId == highSeas, $"{how}: still off Genoa, {nav.LastFailure}");
        Assert.InRange(nav.MovesIssued, orders + 1, orders + 3);
    }

    private static readonly Lazy<WorldAtlas> Atlas = new(() => WorldAtlas.Load(Path.Combine(TestEnvironment.RepositoryRoot, "data", "game"),
        OpenVCO.Formats.ClientVersion.GeneratedFolderName(OpenVCO.Formats.ClientVersion.Detect(TestEnvironment.ClientPath))));

    private async Task<GameClient> OffshoreAsync(string account, int scene)
    {
        var client = new GameClient(new GameClientOptions { Host = "127.0.0.1", ListPort = fixture.Server!.ListPort, Account = account, Password = "secret" });
        await client.JoinAsync(account);
        Assert.True(await client.PumpUntilAsync(() => client.World.Self.MoveCount > 0, TimeSpan.FromSeconds(10)), "not in the world");
        client.Say("/ship " + scene);
        Assert.True(await client.PumpUntilAsync(() => client.World.SceneId == scene && client.World.Self.MoveCount > 0, TimeSpan.FromSeconds(10)), $"not in {scene}");
        // "/ship" lays her somewhere on the map: to the place where a captain comes out of the port
        AtlasLink outOfPort = Atlas.Value.LinksFrom(scene - 1).First(link => link.TargetScene == scene);
        lock (fixture.Server!.Context.World.Sync)
            fixture.Server!.Context.World.Sessions.First(s => s.Name == account).EnterScene(scene, new System.Numerics.Vector3(outOfPort.TargetX, 0, outOfPort.TargetZ));
        bool There()
        {
            (float x, float z) = client.World.Self.PositionAt(GameClient.Now);
            return client.World.SceneId == scene && MathF.Abs(x - outOfPort.TargetX) < 25f && MathF.Abs(z - outOfPort.TargetZ) < 25f;
        }
        Assert.True(await client.PumpUntilAsync(There, TimeSpan.FromSeconds(10)), $"not off the port of {scene}");
        await client.PumpUntilAsync(() => false, TimeSpan.FromMilliseconds(300));
        return client;
    }

    private (Navigator Nav, BotPerception See) Autopilot(GameClient client)
    {
        var see = new BotPerception(client, Atlas.Value, () => GameClient.Now);
        return (new Navigator(client, see, TestEnvironment.ClientPath, line => output.WriteLine(line)), see);
    }

    private int Points(BotPerception see, int from, int to)
    {
        AtlasLink exit = Atlas.Value.LinksFrom(from).First(link => link.TargetScene == to);
        (float x, float z) = see.Position;
        int points = SceneNavigation.ForMovement(TestEnvironment.ClientPath, from, atSea: true)?.FindPath(x, z, exit.X, exit.Z)?.Count ?? 0;
        output.WriteLine($"from ({x:F0}, {z:F0}), {points} points");
        return points;
    }

    private async Task SailAsync(GameClient client, Navigator nav, Func<bool> until)
    {
        double started = GameClient.Now;
        long deadline = GameClock.TickCount64 + 400_000;
        using ClockGear gear = ClockGear.WhileMoving(client);
        while (!until() && nav.TravelStatus != NavStatus.Failed && GameClock.TickCount64 < deadline)
        {
            client.Pump();
            nav.Update();
            gear.Shift();
            await GameClock.Delay(100);
        }
        output.WriteLine($"{GameClient.Now - started:F0} s, {nav.MovesIssued} orders so far, scene {client.World.SceneId}");
    }
}
