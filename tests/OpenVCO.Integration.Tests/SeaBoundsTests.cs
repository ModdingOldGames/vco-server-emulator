using OpenVCO.Client;
using OpenVCO.Protocol;
using OpenVCO.Formats.Navigation;
using VoyageCentury.Core.Data;
using VoyageCentury.Core.Sessions;
using Xunit;
using Xunit.Abstractions;

namespace OpenVCO.Integration.Tests;

/// <summary>
/// Ships stay on the scene's water and inside its bounds. Regression of the recorded Athens Offshore sea battle (2026-12-12):
/// a GM teleport put the ship down at (450, -150), inside the island, and the next order sailed her some 250 m through the
/// island model to the nearest water. Now every way a ship is put down (teleports, arrivals, NPC spawns and homes, encounter
/// and world-map spawns, drifters) lands on the main water, a ship found off it is put afloat before it sails, and every
/// destination is brought inside the scene's water (the 0.70 walk patch's main water, ClientSession.SeaBounds) first.
/// </summary>
[Collection("server")]
public sealed class SeaBoundsTests
{
    private static readonly TimeSpan Wait = TimeSpan.FromSeconds(10);
    private const int Offshore = 1024003;
    private const float StartX = 350f, StartZ = 300f;

    private readonly ServerFixture _fixture;
    private readonly ITestOutputHelper _output;

    public SeaBoundsTests(ServerFixture fixture, ITestOutputHelper output)
    {
        _fixture = fixture;
        _output = output;
    }

    private World World => _fixture.Server!.Context.World;

    private string ResourcePath => _fixture.Server!.Context.Settings.ResourcePath;

    private NavGrid Grid(int scene) => SceneNavigation.ForMovement(ResourcePath, scene, atSea: true)!;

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

    private static async Task ShipToAsync(GameClient client, int scene)
    {
        client.Say("/ship " + scene);
        Assert.True(await client.PumpUntilAsync(() => client.World.SceneId == scene && client.World.Self.MoveCount > 0, Wait), $"did not reach scene {scene}");
        await Pump(client, 300);
    }

    private static async Task TeleportAsync(GameClient client, float x, float z)
    {
        client.Say(FormattableString.Invariant($"/tp {x} {z} hold"));
        await Pump(client, 400);
    }

    /// <summary>Samples a position source until it stops moving (or the limit runs out).</summary>
    private async Task<List<(float X, float Z)>> TrackAsync(GameClient client, Func<(float X, float Z, bool Busy)> where, TimeSpan limit)
    {
        var samples = new List<(float X, float Z)>();
        DateTime end = GameClock.UtcNow + limit;
        int still = 0;
        while (GameClock.UtcNow < end && still < 6)
        {
            await Pump(client, 150);
            lock (World.Sync)
            {
                (float x, float z, bool busy) = where();
                if (samples.Count > 0 && MathF.Abs(samples[^1].X - x) < 0.01f && MathF.Abs(samples[^1].Z - z) < 0.01f && !busy) still++;
                else still = 0;
                samples.Add((x, z));
            }
        }
        return samples;
    }

    /// <summary>Every sample on an open cell of the mask (a leg may graze the edge of a closed cell: half a cell of slack),
    /// and inside the scene's water bounds.</summary>
    private static void AssertOnWater(NavGrid grid, List<(float X, float Z)> samples, string what)
    {
        (float minX, float maxX, float minZ, float maxZ) = ClientSession.SeaBounds(grid);
        float slack = grid.CellSize;
        foreach ((float x, float z) in samples)
        {
            Assert.True(x >= minX - slack && x <= maxX + slack && z >= minZ - slack && z <= maxZ + slack, $"{what}: ({x:F1}, {z:F1}) is outside the scene's water");
            if (grid.IsWalkable(x, z)) continue;
            bool edge = false;
            foreach ((float dx, float dz) in new[] { (0.5f, 0f), (-0.5f, 0f), (0f, 0.5f), (0f, -0.5f) })
                edge |= grid.IsWalkable(x + dx * grid.CellSize, z + dz * grid.CellSize);
            Assert.True(edge, $"{what}: ({x:F1}, {z:F1}) is on land");
        }
    }

    private static IEnumerable<int> SeaScenes(string client)
    {
        string folder = Path.Combine(client, "resource", "ini", "scenes");
        var ids = new List<int>();
        foreach (string file in Directory.GetFiles(folder, "*.ini"))
            if (int.TryParse(Path.GetFileNameWithoutExtension(file), out int id)) ids.Add(id);
        ids.Sort();
        return ids;
    }

    private static string KindOf(int scene) => scene / 1000 == 1000 ? "world map" : scene % 1000 == 3 && scene < 1100000 ? "offshore" : "other sea";

    [ClientInstallFact]
    public void Out_of_bounds_destinations_are_brought_back_onto_the_water_in_every_sea_scene()
    {
        string client = TestEnvironment.ClientPath!;
        var tested = new Dictionary<string, int>();
        foreach (int scene in SeaScenes(client))
        {
            NavGrid? grid = SceneNavigation.ForMovement(client, scene, atSea: true);
            if (grid == null || !grid.IsWaterLevel) continue;
            (float minX, float maxX, float minZ, float maxZ) = ClientSession.SeaBounds(grid);
            float cx = (minX + maxX) / 2, cz = (minZ + maxZ) / 2;
            // a start on the main water near the middle
            (float X, float Z)? start = ClientSession.Afloat(grid, cx, cz);
            Assert.True(start != null, $"{scene}: no main water");
            (float sx, float sz) = start!.Value;
            Assert.True(ClientSession.InMainWater(grid, sx, sz));
            float reachX = (maxX - minX) / 2 + 800f, reachZ = (maxZ - minZ) / 2 + 800f;
            for (int k = 0; k < 8; k++)
            {
                double a = k * Math.PI / 4;
                float gx = cx + (float)Math.Sin(a) * reachX, gz = cz + (float)Math.Cos(a) * reachZ;
                (float clampX, float clampZ) = ClientSession.ClampToSea(grid, gx, gz);
                Assert.True(clampX >= minX && clampX <= maxX && clampZ >= minZ && clampZ <= maxZ, $"{scene}: clamp of ({gx:F0}, {gz:F0}) left the bounds");
                List<(float X, float Z)> legs = ClientSession.PlanRoute(grid, sx, sz, gx, gz);
                Assert.NotEmpty(legs);
                (float ex, float ez) = legs[^1];
                Assert.True(ex >= minX - grid.CellSize && ex <= maxX + grid.CellSize && ez >= minZ - grid.CellSize && ez <= maxZ + grid.CellSize,
                    $"{scene} ({KindOf(scene)}): order to ({gx:F0}, {gz:F0}) ends outside the water at ({ex:F1}, {ez:F1})");
                Assert.True(grid.IsWalkable(ex, ez), $"{scene}: order to ({gx:F0}, {gz:F0}) ends on land at ({ex:F1}, {ez:F1})");
                (float px, float pz) = (sx, sz);
                foreach ((float lx, float lz) in legs)
                {
                    Assert.True(grid.LineOfSight(px, pz, lx, lz), $"{scene}: a leg ({px:F1}, {pz:F1}) -> ({lx:F1}, {lz:F1}) crosses land");
                    (px, pz) = (lx, lz);
                }
                // a point put down out there floats inside the bounds, on the main water
                (float X, float Z)? afloat = ClientSession.Afloat(grid, gx, gz);
                Assert.True(afloat != null && ClientSession.InMainWater(grid, afloat.Value.X, afloat.Value.Z), $"{scene}: ({gx:F0}, {gz:F0}) is not put afloat");
            }
            tested[KindOf(scene)] = tested.GetValueOrDefault(KindOf(scene)) + 1;
        }
        foreach ((string kind, int count) in tested) _output.WriteLine($"{kind}: {count} scenes");
        Assert.True(tested.GetValueOrDefault("world map") >= 3, "the world map scenes were not tested");
        Assert.True(tested.GetValueOrDefault("offshore") >= 20, "the offshore scenes were not tested");
        Assert.True(tested.GetValueOrDefault("other sea") >= 1, "no other sea scene (instance waters) was tested");
    }

    [ClientInstallFact]
    public async Task A_ship_teleported_onto_the_island_floats_and_never_sails_over_land()
    {
        using GameClient client = await JoinAsync("itboundsisle");
        await ShipToAsync(client, Offshore);
        NavGrid grid = Grid(Offshore);
        // the recorded case: /tp 450 -150 (inside the island), then an order to (404, 281) beyond it
        Assert.False(grid.IsWalkable(450f, -150f), "(450, -150) is expected inside the Athens island");
        await TeleportAsync(client, 450f, -150f);
        lock (World.Sync)
        {
            (float x, float z) = Session(client).Mover!.Now();
            _output.WriteLine($"put down at ({x:F1}, {z:F1})");
            Assert.True(ClientSession.InMainWater(grid, x, z), $"the teleport left the ship on land at ({x:F1}, {z:F1})");
        }
        client.MoveTo(404.4f, 281f);
        List<(float X, float Z)> track = await TrackAsync(client, () =>
        {
            ClientSession s = Session(client);
            (float x, float z) = s.Mover!.Now();
            return (x, z, s.RouteLegsLeft > 0);
        }, TimeSpan.FromSeconds(90));
        _output.WriteLine($"{track.Count} samples, ended at ({track[^1].X:F1}, {track[^1].Z:F1})");
        AssertOnWater(grid, track, "ship");
    }

    [ClientInstallFact]
    public async Task A_ship_ordered_across_the_island_goes_round_it()
    {
        using GameClient client = await JoinAsync("itboundsacross");
        await ShipToAsync(client, Offshore);
        await TeleportAsync(client, StartX, StartZ);
        NavGrid grid = Grid(Offshore);
        // the main water within 500 units whose straight course from the start crosses the most land
        (float X, float Z)? beyond = null;
        int most = 0;
        for (int degrees = 0; degrees < 360; degrees += 5)
        for (float d = 150f; d <= 500f; d += 25f)
        {
            float x = StartX + MathF.Sin(degrees * MathF.PI / 180f) * d, z = StartZ + MathF.Cos(degrees * MathF.PI / 180f) * d;
            if (!ClientSession.InMainWater(grid, x, z)) continue;
            int land = 0;
            for (int s = 1; s < 100; s++)
                if (!grid.IsWalkable(StartX + (x - StartX) * s / 100f, StartZ + (z - StartZ) * s / 100f)) land++;
            if (land > most) (most, beyond) = (land, (x, z));
        }
        Assert.True(beyond != null && most >= 20, "no water behind land within 500 units");
        _output.WriteLine($"{most} % of the straight course is land");
        (float tx, float tz) = beyond!.Value;
        Assert.False(grid.LineOfSight(StartX, StartZ, tx, tz), "the straight course should cross the island");
        client.MoveTo(tx, tz);
        List<(float X, float Z)> track = await TrackAsync(client, () =>
        {
            ClientSession s = Session(client);
            (float x, float z) = s.Mover!.Now();
            return (x, z, s.RouteLegsLeft > 0);
        }, TimeSpan.FromSeconds(150));
        (float ex, float ez) = track[^1];
        _output.WriteLine($"ordered to ({tx:F1}, {tz:F1}), {track.Count} samples, ended at ({ex:F1}, {ez:F1})");
        AssertOnWater(grid, track, "ship");
    }

    [ClientInstallFact]
    public async Task A_click_far_outside_the_scene_stops_inside_it_on_the_water()
    {
        using GameClient client = await JoinAsync("itboundsedge");
        await ShipToAsync(client, Offshore);
        NavGrid grid = Grid(Offshore);
        (float minX, float maxX, float minZ, float maxZ) = ClientSession.SeaBounds(grid);
        // start near the west edge of the water, click 3 km further west
        (float X, float Z) start = ClientSession.Afloat(grid, minX + 60f, (minZ + maxZ) / 2)!.Value;
        await TeleportAsync(client, start.X, start.Z);
        client.MoveTo(minX - 3000f, start.Z);
        List<(float X, float Z)> track = await TrackAsync(client, () =>
        {
            ClientSession s = Session(client);
            (float x, float z) = s.Mover!.Now();
            return (x, z, s.RouteLegsLeft > 0);
        }, TimeSpan.FromSeconds(30));
        (float ex, float ez) = track[^1];
        _output.WriteLine($"bounds x[{minX:F0}, {maxX:F0}] z[{minZ:F0}, {maxZ:F0}]; from ({start.X:F1}, {start.Z:F1}) ended at ({ex:F1}, {ez:F1})");
        AssertOnWater(grid, track, "ship");
        Assert.True(ex < start.X - 20f, "the ship did not sail towards the edge at all");
    }

    [ClientInstallFact]
    public async Task Npc_ships_put_down_on_land_float_and_chase_round_the_island()
    {
        using GameClient client = await JoinAsync("itboundsnpc");
        await ShipToAsync(client, Offshore);
        await TeleportAsync(client, StartX, StartZ);
        NavGrid grid = Grid(Offshore);
        SeaWorld sea = SeaWorld.Of(_fixture.Server!.Context);
        foreach (SeaNpcDefinition ship in sea.Data.Ships.Where(s => s.Scene == Offshore))
            Assert.True(ClientSession.InMainWater(grid, ship.X, ship.Z), $"{ship.Name} ({ship.Id}) is not on the main water");
        // the flashing places (treasure pieces) a ship explores lie on water it can reach too
        foreach (TreasurePieceSpot spot in TreasureBook.For(_fixture.Server!.Settings).PieceSpots)
        {
            if (SceneNavigation.ForMovement(ResourcePath, spot.Scene, atSea: true) is not { IsWaterLevel: true } spotGrid) continue;
            Assert.True(ClientSession.InMainWater(spotGrid, spot.X, spot.Z), $"flashing place {spot.Id} in {spot.Scene} lies off the water at ({spot.X:F1}, {spot.Z:F1})");
        }
        SeaNpcState pirate;
        lock (World.Sync)
        {
            // put down inside the island (the recorded teleport spot) and far outside the scene
            SeaNpcDefinition outside = SeaContent.Pirate(sea.Combat, 949_990, Offshore, "", 1, "Armed", 9000f, 9000f);
            SeaNpcState lost = sea.Spawn(outside);
            Assert.True(ClientSession.InMainWater(grid, lost.Position.X, lost.Position.Z), $"a ship put down at (9000, 9000) stays at ({lost.Position.X:F1}, {lost.Position.Z:F1})");
            sea.Despawn(outside.Id);
            SeaNpcDefinition definition = SeaContent.Pirate(sea.Combat, 949_991, Offshore, "", 1, "Armed", 450f, -150f);
            definition.Ai = "Hunter";
            definition.AggroRadius = 3000f;
            definition.LeashRadius = 6000f;
            definition.FleePercent = 0;
            definition.RespawnSeconds = 0;
            pirate = sea.Spawn(definition);
            (float px, float pz) = pirate.Position;
            _output.WriteLine($"pirate put down at ({px:F1}, {pz:F1})");
            Assert.True(ClientSession.InMainWater(grid, px, pz), $"the pirate stays on land at ({px:F1}, {pz:F1})");
            ClientSession me = Session(client);
            pirate.Target = me;
            pirate.Mode = SeaNpcMode.Chase;
            pirate.AggroUntil = GameClock.TickCount64 + 120_000;
            pirate.NextShotAt = GameClock.TickCount64 + 120_000; // sail, do not shoot: this test is about the course
        }
        try
        {
            var track = new List<(float X, float Z)>();
            DateTime end = GameClock.UtcNow + TimeSpan.FromSeconds(25);
            while (GameClock.UtcNow < end)
            {
                await Pump(client, 200);
                lock (World.Sync) track.Add(pirate.Position);
            }
            _output.WriteLine($"{track.Count} samples, {pirate.Legs} legs, ended at ({track[^1].X:F1}, {track[^1].Z:F1})");
            AssertOnWater(grid, track, "pirate");
            Assert.True(pirate.Legs > 0, "the pirate never sailed");
        }
        finally
        {
            lock (World.Sync) sea.Despawn(949_991);
        }
    }
}
