using System.Collections.Concurrent;
using OpenVCO.Bots.Knowledge;
using OpenVCO.Bots.Navigation;
using OpenVCO.Bots.Perception;
using OpenVCO.Client;
using OpenVCO.Formats.Navigation;
using OpenVCO.Protocol;
using VoyageCentury.Core.Configuration;
using VoyageCentury.Core.Data;
using Xunit;
using Xunit.Abstractions;

namespace OpenVCO.Integration.Tests;

/// <summary>
/// The markers of the ways out of a land scene (the gate 4000190 with its anchor and ring of light) stand on the ground a
/// player walks on, never up a door or inside a wall (owner report 2026-12-23: the Quanzhou Port tavern), and the way out works
/// there on foot and by auto navigation.
/// </summary>
[Collection("server")]
public sealed class ZoneMarkerGroundTests
{
    private const float HeightSlack = 0.3f;
    private const int QuanzhouPort = 1053002, QuanzhouTavern = 1053004;
    private static readonly TimeSpan Wait = TimeSpan.FromSeconds(10);
    private readonly ServerFixture _fixture;
    private readonly ITestOutputHelper _output;

    public ZoneMarkerGroundTests(ServerFixture fixture, ITestOutputHelper output)
    {
        _fixture = fixture;
        _output = output;
    }

    private EmulatorSettings Settings => _fixture.Server!.Settings;

    [Client070InstallFact]
    public void Every_land_exit_marker_stands_on_the_ground_its_visitors_walk_on()
    {
        SceneLinkData links = SceneLinks.Load(Settings);
        var faults = new ConcurrentBag<string>();
        int seen = 0, bare = 0;
        var scenes = links.Links.Where(l => !l.Sail && (l.HasObject || l.Radius > 0f && l.TargetScene > 0) && !_fixture.Server!.Context.Data.Scenes.IsSea(l.Scene)).GroupBy(l => l.Scene);
        Parallel.ForEach(scenes, new ParallelOptions { MaxDegreeOfParallelism = 6 }, scene =>
        {
            var arrivals = links.Links.Where(l => l.TargetScene == scene.Key).Select(l => (l.TargetX, l.TargetZ)).ToList();
            if (SpawnGround.Build(Settings.ResourcePath!, scene.Key, arrivals) is not { } ground)
            {
                // rooms the 0.70 client has no walk patch for: nothing to stand on, the server's height counts
                Interlocked.Add(ref bare, scene.Count());
                return;
            }
            if (OpenVCO.Formats.Scenes.RoomFile.IsRoom(scene.Key))
            {
                // one of our own rooms has no 0.70 scene file to measure, only its walk grid: the way out lies open on it
                foreach (SceneLink link in scene)
                    if (!ground.Grid.IsWalkable(link.X, link.Z)) faults.Add($"{scene.Key} {link.Id} '{link.Name}': not on the room's floor");
                return;
            }
            var shape = new TownSeatPlacementTests.Geometry(Settings.ResourcePath!, scene.Key);
            foreach (SceneLink link in scene)
            {
                Interlocked.Increment(ref seen);
                string who = $"{scene.Key} {link.Id} '{link.Name}' at {link.X}, {link.Y}, {link.Z}";
                if (OpenVCO.Formats.Scenes.RoomFile.IsRoom(link.TargetScene))
                {
                    // the door of one of our own houses is a leaf in the wall: one opens it from the ground before it
                    if (!DoorstepOf(link, ground)) faults.Add($"{who}: nobody can stand before it");
                    continue;
                }
                // the client sets a marker on the walk patch under it: without one it could only trust the server's height
                if ((shape.Floor(link.X, link.Z) ?? ground.FloorAt(link.X, link.Z)) is not { } floor) { faults.Add($"{who}: no walk patch under it"); continue; }
                if (MathF.Abs(link.Y - floor) > HeightSlack) faults.Add($"{who}: {link.Y - floor:+0.00;-0.00} m off the ground");
                // a floor at sea level does not bound the players' moves, so its grid says nothing about where they get
                if (SceneNavigation.ForMovement(Settings.ResourcePath, scene.Key, atSea: false) == null) continue;
                if (ground.Body.Check(link.X, link.Z, floor) is var fault and not (StandingGround.Fault.None or StandingGround.Fault.Tight)) faults.Add($"{who}: {fault}");
                // (a prologue scene the server enters by script has no way in to come from)
                if (arrivals.Count > 0 && !ground.Reachable(link.X, link.Z)) faults.Add($"{who}: no way in reaches it");
            }
        });
        _output.WriteLine($"{seen} land exit markers, {bare} in rooms without a walk patch");
        foreach (string fault in faults.Order()) _output.WriteLine(fault);
        Assert.True(seen > 300, $"only {seen} markers checked");
        Assert.True(faults.IsEmpty, string.Join("\n", faults.Order()));
    }

    /// <summary>Whether there is open ground within the reach of a door that one can walk to from where one comes in.</summary>
    private static bool DoorstepOf(SceneLink door, SpawnGround ground)
    {
        for (float r = 0; r <= door.Radius * 0.9f; r += 0.3f)
            for (int turn = 0; turn < 24; turn++)
            {
                (float x, float z) = (door.X + r * MathF.Sin(turn * MathF.PI / 12), door.Z + r * MathF.Cos(turn * MathF.PI / 12));
                if (ground.Grid.IsWalkable(x, z) && ground.Reachable(x, z) && ground.FloorAt(x, z) is { } floor && MathF.Abs(floor - door.Y) < 1.5f
                    && ground.Body.Check(x, z, floor) is StandingGround.Fault.None or StandingGround.Fault.Tight) return true;
            }
        return false;
    }

    [Client070InstallFact]
    public async Task The_Quanzhou_tavern_opens_on_foot_and_by_auto_navigation()
    {
        SceneLink door = SceneLinks.Load(Settings).InScene(QuanzhouPort).Single(l => l.TargetScene == QuanzhouTavern);
        using var client = new GameClient(new GameClientOptions { Host = "127.0.0.1", ListPort = _fixture.Server!.ListPort, Account = "itzonemark", Password = "secret" });
        await client.JoinAsync("itzonemark");
        Assert.True(await client.PumpUntilAsync(() => client.World.Self.MoveCount > 0 && client.World.Views.Count > 0, Wait), "not in the world");

        await GoAsync(client);
        // on foot from where the owner stood, onto the ring: the way out fires at the ground there
        client.MoveTo(door.X, door.Z);
        Assert.True(await client.PumpUntilAsync(() => client.World.SceneId == QuanzhouTavern, TimeSpan.FromSeconds(20)), "walking onto the ring did not open the tavern");

        await GoAsync(client);
        WorldAtlas atlas = WorldAtlas.Load(Path.Combine(TestEnvironment.RepositoryRoot, "data", "game"),
            OpenVCO.Formats.ClientVersion.GeneratedFolderName(OpenVCO.Formats.ClientVersion.Detect(TestEnvironment.ClientPath)));
        var nav = new Navigator(client, new BotPerception(client, atlas, () => GameClient.Now), TestEnvironment.ClientPath, line => _output.WriteLine("nav: " + line));
        nav.TravelTo(QuanzhouTavern);
        DateTime until = DateTime.UtcNow.AddSeconds(30);
        while (DateTime.UtcNow < until && client.World.SceneId != QuanzhouTavern)
        {
            client.Pump();
            nav.Update();
            await Task.Delay(100);
        }
        Assert.True(client.World.SceneId == QuanzhouTavern, $"auto navigation did not reach the tavern: {nav.LastFailure}");
        nav.Stop();
    }

    private static async Task GoAsync(GameClient client)
    {
        client.Say("/go " + QuanzhouPort);
        Assert.True(await client.PumpUntilAsync(() => client.World.SceneId == QuanzhouPort && client.World.Self.MoveCount > 0, Wait), "did not reach Quanzhou Port");
        await client.PumpUntilAsync(() => false, TimeSpan.FromMilliseconds(400));
        client.Say("/tp 10.5 6.8");
        await client.PumpUntilAsync(() => false, TimeSpan.FromMilliseconds(500));
        Assert.Equal(QuanzhouPort, client.World.SceneId);
    }
}
