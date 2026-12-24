using OpenVCO.Bots.Knowledge;
using OpenVCO.Bots.Navigation;
using OpenVCO.Bots.Perception;
using OpenVCO.Client;
using OpenVCO.Protocol;
using VoyageCentury.Core.Sessions;
using Xunit;
using Xunit.Abstractions;

namespace OpenVCO.Integration.Tests;

/// <summary>
/// "Auto Navigate" (Unity client feature, logic in OpenVCO.Bots VoyagePilot): from the high seas to a chosen port's berth
/// over the playerbot navigation, and a hard stop on any encounter that stays until the player resumes.
/// </summary>
[Collection("server")]
public sealed class AutoNavigateTests
{
    private static readonly TimeSpan Wait = TimeSpan.FromSeconds(10);

    private readonly ServerFixture _fixture;
    private readonly ITestOutputHelper _output;

    public AutoNavigateTests(ServerFixture fixture, ITestOutputHelper output)
    {
        _fixture = fixture;
        _output = output;
    }

    private static WorldAtlas Atlas => LazyAtlas.Value;
    private static readonly Lazy<WorldAtlas> LazyAtlas = new(() => WorldAtlas.Load(Path.Combine(TestEnvironment.RepositoryRoot, "data", "game"),
        OpenVCO.Formats.ClientVersion.GeneratedFolderName(OpenVCO.Formats.ClientVersion.Detect(TestEnvironment.ClientPath))));

    private World World => _fixture.Server!.Context.World;

    private void Say(string line)
    {
        try { _output.WriteLine($"{GameClock.Now:HH:mm:ss.f} {line}"); } catch (InvalidOperationException) { }
    }

    private async Task<GameClient> JoinAsync(string account)
    {
        var client = new GameClient(new GameClientOptions { Host = "127.0.0.1", ListPort = _fixture.Server!.ListPort, Account = account, Password = "secret" });
        client.SystemMessageReceived += message => Say("[sys] " + message.Text);
        await client.JoinAsync(account);
        Assert.True(await client.PumpUntilAsync(() => client.World.Self.MoveCount > 0 && client.World.Views.Count > 0, Wait), "not in the world");
        return client;
    }

    private static async Task GoAsync(GameClient client, int scene, bool ship = false)
    {
        client.Say((ship ? "/ship " : "/go ") + scene);
        Assert.True(await client.PumpUntilAsync(() => client.World.SceneId == scene && client.World.Self.MoveCount > 0, Wait), $"did not reach scene {scene}");
        await client.PumpUntilAsync(() => false, TimeSpan.FromMilliseconds(300));
    }

    /// <summary>Pumps the client and ticks the pilot (10 Hz, as a frame loop would) until the condition holds.</summary>
    /// <summary>Ticks every 100 ms of game time until the condition holds or the game-time timeout passes; with a gear the
    /// game clock runs fast while the ship is under way.</summary>
    private static async Task<bool> DriveAsync(GameClient client, Action tick, Func<bool> until, TimeSpan timeout, ClockGear? gear = null)
    {
        long deadline = GameClock.TickCount64 + (long)timeout.TotalMilliseconds;
        while (GameClock.TickCount64 < deadline)
        {
            client.Pump();
            tick();
            if (until()) return true;
            gear?.Shift();
            await GameClock.Delay(100);
        }
        return until();
    }

    private (VoyagePilot Pilot, Navigator Nav, BotPerception See) Pilot(GameClient client)
    {
        var see = new BotPerception(client, Atlas, () => GameClient.Now);
        var nav = new Navigator(client, see, TestEnvironment.ClientPath, line => Say("nav: " + line));
        return (new VoyagePilot(client, see, nav, line => Say("voyage: " + line)), nav, see);
    }

    private static PortDestination Port(string name) => PortDirectory.Build(Atlas).Single(port => port.Name == name);

    /// <summary>Sails out of Athens offshore onto the high seas (the Auto Navigate button shows only there).</summary>
    private async Task SailOutAsync(GameClient client, Navigator nav)
    {
        await GoAsync(client, 1024003, ship: true);
        nav.TravelTo(1000001);
        using ClockGear gear = ClockGear.WhileMoving(client);
        Assert.True(await DriveAsync(client, () => nav.Update(), () => client.World.SceneId == 1000001, TimeSpan.FromSeconds(120), gear),
            $"did not reach the high seas from Athens offshore (scene {client.World.SceneId}, {nav.LastFailure})");
        nav.Stop();
        gear.Dispose();
        await client.PumpUntilAsync(() => false, TimeSpan.FromMilliseconds(500));
    }

    [ClientInstallFact]
    public void Port_directory_lists_the_chart_ports_with_berths_dockers_and_regions()
    {
        List<PortDestination> ports = PortDirectory.Build(Atlas);
        foreach (PortDestination port in ports) _output.WriteLine(port + $" mark ({port.X:F0}, {port.Z:F0}) on {port.OceanScene}, docker {(port.DockX != null ? "yes" : "no")}");
        Assert.True(ports.Count >= 40, $"only {ports.Count} ports");
        PortDestination istanbul = Port("Istanbul");
        Assert.Equal(1000001, istanbul.OceanScene);
        Assert.Equal(1026003, istanbul.EntryScene);
        Assert.Equal(1026002, istanbul.DockScene);
        Assert.NotNull(istanbul.DockX);
        Assert.Equal("Docker", istanbul.DockerName);
        Assert.Equal("Mediterranean", istanbul.Region);
        Assert.Equal("Northern Europe", Port("London").Region);
        Assert.Equal("East Asia", Port("Nagasaki").Region);
        Assert.All(ports, port => Assert.False(PortDirectory.IsHighSeas(port.DockScene)));
        // every berth is reachable from its own chart, and the rough distance from Athens' mark to Istanbul is sensible
        Assert.Empty(ports.Where(port => Atlas.Route(port.OceanScene, port.DockScene) == null).Select(port => port.Name));
        PortDestination athens = Port("Athens");
        float distance = PortDirectory.SailingDistance(Atlas, 1000001, athens.X, athens.Z, istanbul, out float ocean);
        _output.WriteLine($"Athens mark -> Istanbul berth: {distance:F0} ({ocean:F0} on the high seas)");
        Assert.InRange(ocean, 60f, 200f);
        Assert.True(distance > ocean);
    }

    [ClientInstallFact]
    public async Task Auto_navigate_from_Athens_offshore_over_the_high_seas_docks_in_Istanbul()
    {
        using GameClient client = await JoinAsync("itnavistanbul");
        (VoyagePilot pilot, Navigator nav, BotPerception see) = Pilot(client);
        using (pilot)
        {
            await SailOutAsync(client, nav);
            PortDestination istanbul = Port("Istanbul");
            var visited = new List<int>();
            client.SceneEntered += scene => visited.Add(scene);
            Assert.True(pilot.Start(istanbul), pilot.Reason);
            Assert.Equal(VoyageState.Sailing, pilot.State);
            bool stopped;
            using (ClockGear gear = ClockGear.WhileMoving(client))
                stopped = await DriveAsync(client, pilot.Update, () => pilot.State != VoyageState.Sailing, TimeSpan.FromSeconds(420), gear);
            Assert.True(stopped, $"still sailing after 420 s in scene {client.World.SceneId}");
            Assert.True(pilot.State == VoyageState.Arrived, $"{pilot.State} {pilot.StopKind}: {pilot.Reason} (scene {client.World.SceneId})");
            Assert.Equal(1026002, client.World.SceneId);
            Assert.False(see.AtSea);
            // straight there: no detour through another port mark on the way (Thassos lies on the route)
            _output.WriteLine("scenes entered: " + string.Join(" > ", visited));
            Assert.Equal(new[] { 1026003, 1026002 }, visited.Distinct().ToArray());
            float toDocker = see.DistanceTo(istanbul.DockX!.Value, istanbul.DockZ!.Value);
            _output.WriteLine($"docked {toDocker:F1} m from the docker; sail-offs {nav.SailOffs}, landings {nav.Landings}, links {nav.LinksTaken}");
            Assert.True(toDocker <= 3f, $"{toDocker:F1} m from the berth spot");
            OpenVCO.Client.World.Entity? docker = see.Npcs.FirstOrDefault(npc => npc.Name == "Docker");
            Assert.NotNull(docker);
            float fromDocker = see.DistanceTo(docker!);
            _output.WriteLine($"{fromDocker:F1} m from the Docker");
            Assert.InRange(fromDocker, 0.8f, 5.5f);
        }
    }

    [ClientInstallFact]
    public async Task An_encounter_stops_auto_navigate_at_once_and_it_stays_stopped_until_resume()
    {
        using GameClient client = await JoinAsync("itnavpirates");
        client.Say("/money 100000");
        (VoyagePilot pilot, Navigator nav, BotPerception see) = Pilot(client);
        using (pilot)
        {
            await SailOutAsync(client, nav);
            Assert.True(pilot.Start(Port("Istanbul")), pilot.Reason);
            Assert.True(await DriveAsync(client, pilot.Update, () => see.IsMoving, TimeSpan.FromSeconds(10)), "the ship did not get under way");
            await DriveAsync(client, pilot.Update, () => false, TimeSpan.FromSeconds(2));
            Assert.Equal(VoyageState.Sailing, pilot.State);
            // Meet the pirates in open water: a ship stopped beside a sea exit can glide into it (the route from Athens passes
            // the Thassos exit), which takes it off the sea and no Resume is possible.
            VoyageCentury.Core.Data.SceneLinkData links = VoyageCentury.Core.Data.SceneLinks.Load(_fixture.Server!.Context.Settings);
            bool OpenWater()
            {
                lock (World.Sync)
                {
                    ClientSession s = World.Sessions.First(x => x.Name == "itnavpirates");
                    if (s.Mover == null) return false;
                    (float x, float z) = s.Mover.Now();
                    return s.Scene == 1000001 && links.InScene(s.Scene).All(l => l.DistanceTo(x, z) > l.Radius + 12f);
                }
            }
            // How long that takes hangs on the wind of the day (WindRules: light or contrary wind sails far slower), so the clock
            // runs fast while she is under way.
            using (ClockGear gear = ClockGear.WhileMoving(client, fast: 5))
                Assert.True(await DriveAsync(client, pilot.Update, OpenWater, TimeSpan.FromSeconds(120), gear), "the route never left the sea exits behind");
            Assert.Equal(VoyageState.Sailing, pilot.State);

            client.Say("/encounter");
            Assert.True(await DriveAsync(client, pilot.Update, () => pilot.State != VoyageState.Sailing, TimeSpan.FromSeconds(3)), "the encounter did not stop the voyage");
            Assert.Equal(VoyageState.Stopped, pilot.State);
            Assert.Equal(VoyageStop.Encounter, pilot.StopKind);
            Say("stop reason: " + pilot.Reason);
            // The player answers the pirates at once (pays the bribe when one was asked) ...
            bool bribe;
            lock (World.Sync) bribe = SeaWorld.Of(_fixture.Server!.Context).PendingFor(World.Sessions.First(s => s.Name == "itnavpirates")) != null;
            if (bribe) client.Command(SeaWorld.PirateAnswerCommand + " 1");
            int moves = nav.MovesIssued;

            // ... and the voyage stays stopped: no more orders from the navigator, the ship comes to rest, nothing resumes.
            Assert.True(await DriveAsync(client, pilot.Update, () => !see.IsMoving, TimeSpan.FromSeconds(5)), "the ship kept sailing after the stop");
            await DriveAsync(client, pilot.Update, () => pilot.State != VoyageState.Stopped, TimeSpan.FromSeconds(8));
            Assert.Equal(VoyageState.Stopped, pilot.State);
            Assert.Equal(VoyageStop.Encounter, pilot.StopKind);
            Assert.Equal(moves, nav.MovesIssued);
            Assert.True(pilot.CanResume);

            // Only the player's Resume sails on.
            Assert.True(pilot.Resume(), pilot.Reason);
            Assert.Equal(VoyageState.Sailing, pilot.State);
            // On the high seas the navigator sails to the next port mark by clicking it (the server sails the ship there,
            // d71d216), which issues no MoveTo: the ship getting under way again is the sign that Resume sailed on.
            Assert.True(await DriveAsync(client, pilot.Update, () => nav.MovesIssued > moves || see.IsMoving || pilot.State != VoyageState.Sailing, TimeSpan.FromSeconds(10)),
                "Resume did not get the ship under way");
            Say($"after resume: {pilot.State} {pilot.StopKind} {pilot.Reason}");
            if (bribe) Assert.Equal(VoyageState.Sailing, pilot.State);
            pilot.Cancel();
            Assert.Equal(VoyageState.Idle, pilot.State);
        }
    }

    [ClientInstallFact]
    public async Task A_hull_hit_or_a_manual_order_stops_auto_navigate()
    {
        using GameClient client = await JoinAsync("itnavhit");
        (VoyagePilot pilot, Navigator nav, BotPerception see) = Pilot(client);
        using (pilot)
        {
            await SailOutAsync(client, nav);
            Assert.True(pilot.Start(Port("Istanbul")), pilot.Reason);
            await DriveAsync(client, pilot.Update, () => false, TimeSpan.FromSeconds(2));
            int hull;
            lock (World.Sync) hull = World.Sessions.First(s => s.Name == "itnavhit").ShipHullMax;
            client.Say("/hull " + (hull * 9 / 10));
            Assert.True(await DriveAsync(client, pilot.Update, () => pilot.State != VoyageState.Sailing, TimeSpan.FromSeconds(4)), "a hull loss did not stop the voyage");
            Assert.Equal(VoyageStop.UnderFire, pilot.StopKind);

            Assert.True(pilot.Resume(), pilot.Reason);
            pilot.Interrupt(VoyageStop.Manual, "You took the helm: Auto Navigate stopped.");
            Assert.Equal(VoyageState.Stopped, pilot.State);
            Assert.Equal(VoyageStop.Manual, pilot.StopKind);

            // Heavily damaged: will not start.
            client.Say("/hull " + Math.Max(1, hull / 5));
            await DriveAsync(client, () => { }, () => false, TimeSpan.FromSeconds(1));
            Assert.False(pilot.Resume());
            Assert.Contains("repair", pilot.Reason, StringComparison.OrdinalIgnoreCase);
        }
    }
}
