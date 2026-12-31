using OpenVCO.Client;
using OpenVCO.Formats.Navigation;
using OpenVCO.Protocol;
using VoyageCentury.Core.Data;
using VoyageCentury.Core.Sessions;
using Xunit;
using Xunit.Abstractions;

namespace OpenVCO.Integration.Tests;

/// <summary>
/// Land collision (docs/hosting-and-bots.md "Land collision"): ships cannot sail through islands and coasts, walkers cannot
/// leave the walk patch. The masks are the client's walk patches (at sea the water mesh, minus visible land above the waterline).
/// </summary>
[Collection("server")]
public sealed class LandCollisionTests
{
    private static readonly TimeSpan Wait = TimeSpan.FromSeconds(10);

    // Athens Offshore, open water at (350, 300): the coast lies 74 units away along 150 degrees (more than 30 cells from any
    // water beyond 194 units); along 30 degrees a rock islet stands between 80 and 126 units out, open water behind it.
    private const int Offshore = 1024003;
    private const float StartX = 350f, StartZ = 300f;

    private readonly ServerFixture _fixture;
    private readonly ITestOutputHelper _output;

    public LandCollisionTests(ServerFixture fixture, ITestOutputHelper output)
    {
        _fixture = fixture;
        _output = output;
    }

    private World World => _fixture.Server!.Context.World;

    private string ResourcePath => _fixture.Server!.Context.Settings.ResourcePath;

    private async Task<GameClient> JoinAsync(string account)
    {
        var client = new GameClient(new GameClientOptions { Host = "127.0.0.1", ListPort = _fixture.Server!.ListPort, Account = account, Password = "secret" });
        await client.JoinAsync(Name(account));
        Assert.True(await client.PumpUntilAsync(() => client.World.Self.MoveCount > 0, Wait), "not in the world");
        return client;
    }

    private static string Name(string account) => account[..1].ToUpperInvariant() + account[1..];

    private ClientSession Session(GameClient client) => World.Sessions.First(s => s.Name == Name(client.Options.Account));

    private static async Task Pump(GameClient client, int ms = 400) => await client.PumpUntilAsync(() => false, TimeSpan.FromMilliseconds(ms));

    private static async Task GoAsync(GameClient client, int scene, bool ship = false)
    {
        client.Say((ship ? "/ship " : "/go ") + scene);
        Assert.True(await client.PumpUntilAsync(() => client.World.SceneId == scene && client.World.Self.MoveCount > 0, Wait), $"did not reach scene {scene}");
        await Pump(client, 300);
    }

    private static async Task TeleportAsync(GameClient client, float x, float z)
    {
        // "hold": the start point (350, 300) lies inside Athens Offshore's "Go ashore" circle (radius 45); without the hold the
        // once-a-second sea exit check took the ship ashore whenever its first tick in the scene came before the teleport.
        client.Say(FormattableString.Invariant($"/tp {x} {z} hold"));
        await Pump(client, 400);
    }

    private static (float X, float Z) Along(float degrees, float distance)
    {
        double angle = degrees * Math.PI / 180.0;
        return (StartX + (float)Math.Sin(angle) * distance, StartZ + (float)Math.Cos(angle) * distance);
    }

    /// <summary>Follows the server's position of the session until it stops; returns every sample.</summary>
    private T OnServer<T>(Func<T> read)
    {
        lock (World.Sync) return read();
    }

    private async Task<List<(float X, float Z)>> TrackAsync(GameClient client, TimeSpan limit)
    {
        var samples = new List<(float X, float Z)>();
        DateTime end = GameClock.UtcNow + limit;
        int still = 0;
        while (GameClock.UtcNow < end && still < 6)
        {
            await Pump(client, 150);
            lock (World.Sync)
            {
                ClientSession session = Session(client);
                (float x, float z) = session.Mover!.Now();
                if (samples.Count > 0 && MathF.Abs(samples[^1].X - x) < 0.01f && MathF.Abs(samples[^1].Z - z) < 0.01f && session.RouteLegsLeft == 0) still++;
                else still = 0;
                samples.Add((x, z));
            }
        }
        return samples;
    }

    private static void AssertOnMask(NavGrid grid, List<(float X, float Z)> samples, string what)
    {
        foreach ((float x, float z) in samples)
        {
            if (grid.IsWalkable(x, z)) continue;
            // Legs run between open cells and are checked every half cell: allow touching a blocked cell's edge.
            (float X, float Z)? open = grid.NearestWalkable(x, z, 1);
            Assert.True(open != null, $"{what}: ({x:F1}, {z:F1}) is on land, more than a cell from water");
        }
    }

    [ClientInstallFact]
    public void Sea_scenes_use_the_water_mesh_as_mask_and_npc_ships_are_on_water()
    {
        NavGrid? grid = SceneNavigation.ForMovement(ResourcePath, Offshore, atSea: true);
        Assert.NotNull(grid);
        Assert.True(grid!.IsWaterLevel);
        Assert.True(grid.IsWalkable(StartX, StartZ));
        Assert.False(grid.IsWalkable(Along(150f, 120f).X, Along(150f, 120f).Z), "the coast is not land");
        Assert.False(grid.IsWalkable(Along(30f, 100f).X, Along(30f, 100f).Z), "the rock islet (not cut out of the water mesh) is not land");
        Assert.NotNull(SceneNavigation.ForMovement(ResourcePath, 1000001, atSea: true));
        Assert.Null(SceneNavigation.ForMovement(ResourcePath, Offshore, atSea: false)); // walking an island is not bounded by water
        Assert.Null(SceneNavigation.ForMovement(ResourcePath, 1024002, atSea: true));
        foreach (SeaNpcDefinition ship in SeaWorld.Of(_fixture.Server!.Context).Data.Ships)
        {
            NavGrid? sea = SceneNavigation.ForMovement(ResourcePath, ship.Scene, atSea: true);
            if (sea != null) Assert.True(sea.IsWalkable(ship.X, ship.Z), $"{ship.Name} ({ship.Id}) is on land in {ship.Scene}");
        }
    }

    [ClientInstallFact]
    public async Task Ship_sailing_at_land_stops_at_the_coast()
    {
        using GameClient client = await JoinAsync("itlandstop");
        await GoAsync(client, Offshore, ship: true);
        await TeleportAsync(client, StartX, StartZ);
        NavGrid grid = SceneNavigation.ForMovement(ResourcePath, Offshore, atSea: true)!;
        // Deep inland (220 units along 150 degrees is more than 24 cells from any water): no route, the ship stops where
        // the straight course meets the coast (74 units out).
        (float tx, float tz) = Along(150f, 220f);
        Assert.Null(grid.NearestWalkable(tx, tz, 24));
        client.MoveTo(tx, tz);
        // the click lies 150 degrees off her bow: she first turns at her own rate (5 degrees a second for the starter ship), so
        // the time allowed is a full circle at that rate and the way to the coast, and she must have stopped by then
        double allowed = OnServer(() => 3600.0 / Session(client).ManoeuvreSettings().TurnRate + 76.0 / Session(client).ShipSpeed);
        List<(float X, float Z)> track = await TrackAsync(client, TimeSpan.FromSeconds(allowed));
        Assert.True(OnServer(() => Session(client).RouteLegsLeft == 0 && Session(client).Mover!.SecondsLeft <= 0f), $"still under way after {allowed:F0} s");
        (float ex, float ez) = track[^1];
        float sailed = MathF.Sqrt((ex - StartX) * (ex - StartX) + (ez - StartZ) * (ez - StartZ));
        _output.WriteLine($"stopped at ({ex:F1}, {ez:F1}) after {sailed:F1} units, {track.Count} samples");
        AssertOnMask(grid, track, "ship");
        Assert.True(grid.IsWalkable(ex, ez), "the ship ended on land");
        Assert.InRange(sailed, 62f, 76f);
        (float cx, float cz) = client.World.Self.PositionAt(GameClient.Now);
        Assert.True(MathF.Abs(cx - ex) < 2f && MathF.Abs(cz - ez) < 2f, $"the client was told another end ({cx:F1}, {cz:F1})");
    }

    [ClientInstallFact]
    public async Task Ship_sailing_to_water_behind_land_is_routed_around_it()
    {
        using GameClient client = await JoinAsync("itlandroute");
        await GoAsync(client, Offshore, ship: true);
        await TeleportAsync(client, StartX, StartZ);
        NavGrid grid = SceneNavigation.ForMovement(ResourcePath, Offshore, atSea: true)!;
        (float tx, float tz) = Along(30f, 136f);
        Assert.True(grid.IsWalkable(tx, tz));
        Assert.False(grid.LineOfSight(StartX, StartZ, tx, tz));
        int moves = client.World.Self.MoveCount;
        client.MoveTo(tx, tz);
        await Pump(client, 300);
        lock (World.Sync) Assert.True(Session(client).RouteLegsLeft > 0, "no route around the islet");
        List<(float X, float Z)> track = await TrackAsync(client, TimeSpan.FromSeconds(45));
        (float ex, float ez) = track[^1];
        _output.WriteLine($"arrived at ({ex:F1}, {ez:F1}), {client.World.Self.MoveCount - moves} placements");
        AssertOnMask(grid, track, "ship");
        Assert.True(MathF.Abs(ex - tx) < 1f && MathF.Abs(ez - tz) < 1f, "the ship did not reach the water behind the islet");
        Assert.True(client.World.Self.MoveCount - moves >= 2, "the client was not sent the legs");
    }

    [ClientInstallFact]
    public async Task Native_path_through_land_is_validated()
    {
        using GameClient client = await JoinAsync("itlandnative");
        await GoAsync(client, Offshore, ship: true);
        await TeleportAsync(client, StartX, StartZ);
        (float tx, float tz) = Along(30f, 136f);
        client.Send(ClientPackets.NativePath(new[] { (tx, tz) }));
        await Pump(client, 400);
        lock (World.Sync)
        {
            ClientSession session = Session(client);
            Assert.True(session.RouteLegsLeft > 0, "the native path went straight through the islet");
            Assert.Equal(tx, session.RouteEnd.X, 2);
            Assert.Equal(tz, session.RouteEnd.Z, 2);
        }
    }

    [ClientInstallFact]
    public async Task Ship_sailing_onto_a_port_mark_on_the_coast_still_enters_the_port()
    {
        using GameClient client = await JoinAsync("itlandport");
        await GoAsync(client, 1000001, ship: true);
        SceneLink athens = SceneLinks.Load(_fixture.Server!.Context.Settings).InScene(1000001).First(link => link.TargetScene == Offshore);
        NavGrid grid = SceneNavigation.ForMovement(ResourcePath, 1000001, atSea: true)!;
        Assert.False(grid.IsWalkable(athens.X, athens.Z), "the Athens mark is expected on the coast");
        (float X, float Z) water = grid.NearestWalkable(athens.X, athens.Z, 30)!.Value;
        // Start 30 units out to sea from the coast point nearest the mark.
        float dx = water.X - athens.X, dz = water.Z - athens.Z, length = MathF.Max(0.01f, MathF.Sqrt(dx * dx + dz * dz));
        (float sx, float sz) = (water.X + dx / length * 30f, water.Z + dz / length * 30f);
        sx = grid.NearestWalkable(sx, sz, 10)!.Value.X;
        sz = grid.NearestWalkable(sx, sz, 10)!.Value.Z;
        await TeleportAsync(client, sx, sz);
        // World-map exits are taken by a click on the port mark (d71d216): the server sails the ship to the coast in front of
        // the mark and puts it into the port; a plain move onto the mark only sails there.
        client.Interact(athens.Id);
        Assert.True(await client.PumpUntilAsync(() => client.World.SceneId == Offshore, TimeSpan.FromSeconds(60)), "the ship stopped at the coast and never entered Athens");
    }

    [ClientInstallFact]
    public async Task Walker_cannot_leave_the_walk_patch()
    {
        using GameClient client = await JoinAsync("itlandwalk");
        await GoAsync(client, 1024002);
        NavGrid grid = SceneNavigation.ForMovement(ResourcePath, 1024002, atSea: false)!;
        Assert.NotNull(grid);
        float sx, sz;
        lock (World.Sync) (sx, sz) = Session(client).Mover!.Now();
        Assert.True(grid.IsWalkable(sx, sz));
        // The nearest edge of the patch: a point 80 units out, far off the patch, whose straight line leaves it soonest.
        (float X, float Z)? target = null;
        float best = float.MaxValue;
        for (int degrees = 0; degrees < 360; degrees += 10)
        {
            double angle = degrees * Math.PI / 180.0;
            (float x, float z) = (sx + (float)Math.Sin(angle) * 80f, sz + (float)Math.Cos(angle) * 80f);
            if (grid.IsWalkable(x, z) || grid.NearestWalkable(x, z, 16) != null) continue;
            (float clipX, float clipZ) = grid.ClipToOpen(sx, sz, x, z);
            float inside = MathF.Sqrt((clipX - sx) * (clipX - sx) + (clipZ - sz) * (clipZ - sz));
            if (inside < best)
            {
                best = inside;
                target = (x, z);
            }
        }
        Assert.True(target != null, "no direction leaves the walk patch within 80 units");
        (float tx, float tz) = target!.Value;
        client.MoveTo(tx, tz);
        List<(float X, float Z)> track = await TrackAsync(client, TimeSpan.FromSeconds(30));
        (float ex, float ez) = track[^1];
        _output.WriteLine($"walked from ({sx:F1}, {sz:F1}) towards ({tx:F1}, {tz:F1}), stopped at ({ex:F1}, {ez:F1})");
        AssertOnMask(grid, track, "walker");
        Assert.True(grid.IsWalkable(ex, ez), "the walker ended off the walk patch");
    }
}
