using System.Diagnostics;
using System.Numerics;
using OpenVCO.Formats;
using OpenVCO.Formats.Navigation;
using VoyageCentury.Core.Sessions;
using Xunit;
using Xunit.Abstractions;

namespace OpenVCO.Integration.Tests;

/// <summary>
/// Sweep over every sea scene with land in it (the installed client's data, 0.70 or 1.21): seeded random moves from the
/// main water to water and to clicks anywhere (the coast, inland) are planned the way the server plans a ship's move
/// (ClientSession.PlanRoute: straight, routed round land, snapped to the coast) and sailed as the manoeuvre the server
/// sends and dead-reckons (ClientSession.PlanManoeuvre: arcs as short chords). Every route leg and every chord is sampled
/// at a fine spacing against the land itself, the visible scene geometry rising above NavGrid.LandAboveWater (not the
/// grid), and no sample may lie on it. Regression of Athens Offshore: a move to (330, 200) ran the ship over the beach near
/// (316, 214), through grid cells that were open because only their centres were tested against the coast.
/// </summary>
public sealed class SeaLandSweepTests
{
    /// <summary>Moves per scene (VCO_SEA_SWEEP_MOVES raises it for a deeper run).</summary>
    private static readonly int MovesPerScene = int.TryParse(Environment.GetEnvironmentVariable("VCO_SEA_SWEEP_MOVES"), out int moves) && moves > 0 ? moves : 40;

    private readonly ITestOutputHelper _output;

    public SeaLandSweepTests(ITestOutputHelper output) => _output = output;

    [ClientInstallFact]
    public void Ship_moves_never_cross_land_in_any_sea_scene()
    {
        string client = TestEnvironment.ClientPath!;
        var locator = new ResourceLocator(client);
        var failures = new List<string>();
        int scenes = 0, moves = 0, chordsChecked = 0, manoeuvres = 0, onLand = 0;
        long samples = 0;
        var clock = Stopwatch.StartNew();
        foreach (int scene in SeaScenes(client))
        {
            NavGrid? grid = SceneNavigation.ForMovement(client, scene, atSea: true);
            if (grid == null) continue;
            var land = new LandIndex(NavGrid.LandTriangles(locator, scene));
            if (land.Count == 0) continue;
            scenes++;
            var random = new Random(scene);
            var water = new List<int>();
            for (int i = 0; i < grid.Width * grid.Height; i++)
            {
                (float x, float z) = grid.Center(i % grid.Width, i / grid.Width);
                if (grid.IsOpen(i % grid.Width, i / grid.Width) && ClientSession.InMainWater(grid, x, z)) water.Add(i);
            }
            if (water.Count == 0) continue;
            int sceneFailures = 0;
            float spacing = MathF.Min(0.5f, grid.CellSize / 4f);
            for (int n = 0; n < MovesPerScene; n++)
            {
                int from = water[random.Next(water.Count)];
                (float sx, float sz) = grid.Center(from % grid.Width, from / grid.Width);
                float gx, gz;
                if (n % 4 == 3)
                {
                    // a click anywhere: often on land, the ship stops at the coast
                    gx = grid.MinX + (float)random.NextDouble() * grid.Width * grid.CellSize;
                    gz = grid.MinZ + (float)random.NextDouble() * grid.Height * grid.CellSize;
                }
                else
                {
                    int to = water[random.Next(water.Count)];
                    (gx, gz) = grid.Center(to % grid.Width, to / grid.Width);
                    // anywhere inside the cell, not only at its centre
                    gx += ((float)random.NextDouble() - 0.5f) * grid.CellSize;
                    gz += ((float)random.NextDouble() - 0.5f) * grid.CellSize;
                }
                moves++;
                List<(float X, float Z)> legs = ClientSession.PlanRoute(grid, sx, sz, gx, gz);
                var points = new List<(float X, float Z)> { (sx, sz) };
                points.AddRange(legs);
                string? hit = null;
                for (int k = 1; k < points.Count && hit == null; k++)
                    hit = FirstLand(land, points[k - 1], points[k], spacing, ref samples);
                if (hit != null)
                {
                    sceneFailures++;
                    if (failures.Count < 40) failures.Add($"{scene} route ({sx:F1}, {sz:F1}) -> ({gx:F1}, {gz:F1}): {legs.Count} legs, on land at {hit}");
                    continue;
                }
                var settings = new ManeuverSettings { CruiseSpeed = 6f + (float)random.NextDouble() * 10f, TurnRate = random.Next(2) == 0 ? 150 : 600 };
                List<ManeuverLeg>? chords = ClientSession.PlanManoeuvre(grid, sx, sz, random.Next(3600), legs, settings);
                if (chords == null) continue;
                manoeuvres++;
                foreach (ManeuverLeg chord in chords)
                {
                    chordsChecked++;
                    hit = FirstLand(land, (chord.FromX, chord.FromZ), (chord.ToX, chord.ToZ), spacing, ref samples);
                    if (hit == null) continue;
                    sceneFailures++;
                    if (failures.Count < 40) failures.Add($"{scene} manoeuvre ({sx:F1}, {sz:F1}) -> ({gx:F1}, {gz:F1}): chord ({chord.FromX:F1}, {chord.FromZ:F1}) -> ({chord.ToX:F1}, {chord.ToZ:F1}) on land at {hit}");
                    break;
                }
            }
            onLand += sceneFailures;
            _output.WriteLine($"scene {scene}: cell {grid.CellSize:F2} m, {land.Count} land triangles, {MovesPerScene} moves, {sceneFailures} on land");
        }
        _output.WriteLine($"{scenes} scenes, {moves} moves, {manoeuvres} manoeuvres ({chordsChecked} chords), {samples} samples, {onLand} moves on land, {clock.Elapsed.TotalSeconds:F0} s");
        foreach (string failure in failures) _output.WriteLine(failure);
        Assert.True(scenes >= 5, $"only {scenes} sea scenes with land found");
        Assert.True(onLand == 0, $"{onLand} of {moves} moves cross land (first ones listed in the output)");
    }

    [ClientInstallFact]
    public void Athens_Offshore_moves_to_the_beach_stop_short_of_it()
    {
        string client = TestEnvironment.ClientPath!;
        NavGrid? grid = SceneNavigation.ForMovement(client, 1024003, atSea: true);
        Assert.NotNull(grid);
        var land = new LandIndex(NavGrid.LandTriangles(new ResourceLocator(client), 1024003));
        // the reported spot: no open cell of the mask holds any of the beach
        for (float z = 190; z <= 240; z += 0.25f)
        for (float x = 290; x <= 345; x += 0.25f)
            if (grid!.IsWalkable(x, z)) Assert.True(land.HeightAt(x, z) == null, $"open water at ({x:F2}, {z:F2}) is beach");
        // moves to (330, 200) from all round the bay, as the report
        long samples = 0;
        int moves = 0;
        for (int angle = 0; angle < 360; angle += 10)
        for (float distance = 40; distance <= 200; distance += 40)
        {
            float sx = 330 + distance * MathF.Sin(angle * MathF.PI / 180), sz = 200 + distance * MathF.Cos(angle * MathF.PI / 180);
            if (!grid!.IsWalkable(sx, sz) || !ClientSession.InMainWater(grid, sx, sz)) continue;
            moves++;
            List<(float X, float Z)> legs = ClientSession.PlanRoute(grid, sx, sz, 330, 200);
            var points = new List<(float X, float Z)> { (sx, sz) };
            points.AddRange(legs);
            for (int k = 1; k < points.Count; k++)
                Assert.True(FirstLand(land, points[k - 1], points[k], 0.25f, ref samples) == null, $"the move from ({sx:F0}, {sz:F0}) crosses the beach");
            foreach (ManeuverLeg chord in ClientSession.PlanManoeuvre(grid, sx, sz, 0, legs, new ManeuverSettings()) ?? [])
                Assert.True(FirstLand(land, (chord.FromX, chord.FromZ), (chord.ToX, chord.ToZ), 0.25f, ref samples) == null, $"the manoeuvre from ({sx:F0}, {sz:F0}) crosses the beach");
            // the ship stops off the beach, not at the waterline: no land within 3 m of the stop point (the drawn hull)
            (float ex, float ez) = legs[^1];
            for (int k = 0; k < 24; k++)
            for (float r = 1f; r <= 3f; r += 1f)
            {
                float px = ex + r * MathF.Cos(k * MathF.PI / 12f), pz = ez + r * MathF.Sin(k * MathF.PI / 12f);
                Assert.True(land.HeightAt(px, pz) == null, $"the move from ({sx:F0}, {sz:F0}) stops at ({ex:F1}, {ez:F1}) with land {r} m away at ({px:F1}, {pz:F1})");
            }
        }
        _output.WriteLine($"{moves} moves to (330, 200), {samples} samples");
        Assert.True(moves > 10);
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

    /// <summary>The first sample of the segment that lies on land, as text, or null.</summary>
    private static string? FirstLand(LandIndex land, (float X, float Z) a, (float X, float Z) b, float spacing, ref long samples)
    {
        float dx = b.X - a.X, dz = b.Z - a.Z;
        float length = MathF.Sqrt(dx * dx + dz * dz);
        int steps = Math.Max(1, (int)MathF.Ceiling(length / spacing));
        for (int i = 0; i <= steps; i++)
        {
            float x = a.X + dx * i / steps, z = a.Z + dz * i / steps;
            samples++;
            float? height = land.HeightAt(x, z);
            if (height != null) return $"({x:F1}, {z:F1}), {height:F2} m up";
        }
        return null;
    }

    /// <summary>Land triangles bucketed on a coarse XZ grid; HeightAt is the highest land surface above the waterline
    /// threshold at a point, or null.</summary>
    private sealed class LandIndex
    {
        private const float Bucket = 16f;
        private readonly List<(Vector3 A, Vector3 B, Vector3 C)> _triangles;
        private readonly Dictionary<(int, int), List<int>> _buckets = new();

        public LandIndex(List<(Vector3 A, Vector3 B, Vector3 C)> triangles)
        {
            _triangles = triangles;
            for (int i = 0; i < triangles.Count; i++)
            {
                (Vector3 a, Vector3 b, Vector3 c) = triangles[i];
                int x0 = (int)MathF.Floor(MathF.Min(a.X, MathF.Min(b.X, c.X)) / Bucket), x1 = (int)MathF.Floor(MathF.Max(a.X, MathF.Max(b.X, c.X)) / Bucket);
                int z0 = (int)MathF.Floor(MathF.Min(a.Z, MathF.Min(b.Z, c.Z)) / Bucket), z1 = (int)MathF.Floor(MathF.Max(a.Z, MathF.Max(b.Z, c.Z)) / Bucket);
                if ((long)(x1 - x0 + 1) * (z1 - z0 + 1) > 1_000_000) continue; // degenerate
                for (int bz = z0; bz <= z1; bz++)
                for (int bx = x0; bx <= x1; bx++)
                {
                    if (!_buckets.TryGetValue((bx, bz), out List<int>? list)) _buckets[(bx, bz)] = list = new List<int>();
                    list.Add(i);
                }
            }
        }

        public int Count => _triangles.Count;

        public float? HeightAt(float x, float z)
        {
            if (!_buckets.TryGetValue(((int)MathF.Floor(x / Bucket), (int)MathF.Floor(z / Bucket)), out List<int>? list)) return null;
            float? best = null;
            foreach (int i in list)
            {
                (Vector3 a, Vector3 b, Vector3 c) = _triangles[i];
                float det = (b.X - a.X) * (c.Z - a.Z) - (c.X - a.X) * (b.Z - a.Z);
                if (MathF.Abs(det) < 1e-6f) continue;
                float u = ((x - a.X) * (c.Z - a.Z) - (c.X - a.X) * (z - a.Z)) / det;
                float v = ((b.X - a.X) * (z - a.Z) - (x - a.X) * (b.Z - a.Z)) / det;
                if (u < 0 || v < 0 || u + v > 1) continue;
                float y = a.Y + u * (b.Y - a.Y) + v * (c.Y - a.Y);
                if (y > NavGrid.LandAboveWater && (best == null || y > best)) best = y;
            }
            return best;
        }
    }
}
