using OpenVCO.Formats;
using OpenVCO.Formats.Navigation;
using Xunit;
using Xunit.Abstractions;

namespace OpenVCO.Integration.Tests;

/// <summary>
/// Sea routes keep NavGrid.SeaClearance off rocks and piers (Unity report: ships drawn sailing through low rocks near the
/// ports): a ship ordered straight across a small rock of Athens Offshore is routed round it, and every point of the route
/// stays clear of the rock's cells.
/// </summary>
public sealed class SeaClearanceTests
{
    private readonly ITestOutputHelper _output;

    public SeaClearanceTests(ITestOutputHelper output) => _output = output;

    [ClientInstallFact]
    public void A_ship_ordered_across_a_rock_is_routed_round_it_with_clearance()
    {
        NavGrid? grid = NavGridCache.Get(TestEnvironment.ClientPath, 1024003);
        Assert.NotNull(grid);
        Assert.True(grid!.IsWaterLevel, "Athens Offshore has no sea grid");
        bool[] land = NavGrid.TerrainCells(new ResourceLocator(TestEnvironment.ClientPath), grid);
        int w = grid.Width, h = grid.Height;

        // small rocks: connected land components of 2..400 cells with open water all round them
        var seen = new bool[land.Length];
        var rocks = new List<List<int>>();
        for (int i = 0; i < land.Length; i++)
        {
            if (!land[i] || seen[i]) continue;
            var cells = new List<int>();
            var stack = new Stack<int>();
            stack.Push(i);
            seen[i] = true;
            while (stack.Count > 0 && cells.Count <= 400)
            {
                int c = stack.Pop();
                cells.Add(c);
                int cx = c % w, cz = c / w;
                foreach ((int dx, int dz) in new[] { (1, 0), (-1, 0), (0, 1), (0, -1) })
                {
                    int nx = cx + dx, nz = cz + dz;
                    if (nx < 0 || nz < 0 || nx >= w || nz >= h) continue;
                    int n = nz * w + nx;
                    if (land[n] && !seen[n]) { seen[n] = true; stack.Push(n); }
                }
            }
            if (cells.Count >= 2 && cells.Count <= 400) rocks.Add(cells);
        }
        _output.WriteLine($"cell {grid.CellSize:F2} m, {rocks.Count} small rocks");

        int tested = 0;
        foreach (List<int> rock in rocks)
        {
            float minX = float.MaxValue, maxX = float.MinValue, minZ = float.MaxValue, maxZ = float.MinValue;
            foreach (int c in rock)
            {
                (float x, float z) = grid.Center(c % w, c / w);
                minX = Math.Min(minX, x); maxX = Math.Max(maxX, x); minZ = Math.Min(minZ, z); maxZ = Math.Max(maxZ, z);
            }
            float cz0 = (minZ + maxZ) / 2, margin = NavGrid.SeaClearance + 15f;
            float sx = minX - margin, tx = maxX + margin;
            if (!grid.IsWalkable(sx, cz0) || !grid.IsWalkable(tx, cz0)) continue;
            // the straight course would cross the rock or pass it within the clearance
            Assert.False(grid.LineOfSightClear(sx, cz0, tx, cz0), "the straight course across the rock is accepted");
            List<(float X, float Z)>? path = grid.FindPath(sx, cz0, tx, cz0);
            if (path == null) continue;
            var points = new List<(float X, float Z)> { (sx, cz0) };
            points.AddRange(path);
            float nearest = float.MaxValue;
            for (int k = 1; k < points.Count; k++)
            {
                (float ax, float az) = points[k - 1];
                (float bx, float bz) = points[k];
                float len = MathF.Sqrt((bx - ax) * (bx - ax) + (bz - az) * (bz - az));
                int steps = Math.Max(1, (int)(len / 0.5f));
                for (int s = 0; s <= steps; s++)
                {
                    float px = ax + (bx - ax) * s / steps, pz = az + (bz - az) * s / steps;
                    foreach (int c in rock)
                    {
                        (float x, float z) = grid.Center(c % w, c / w);
                        nearest = Math.Min(nearest, MathF.Sqrt((px - x) * (px - x) + (pz - z) * (pz - z)));
                    }
                }
            }
            _output.WriteLine($"rock of {rock.Count} cells at ({minX:F0}, {cz0:F0}): route of {path.Count} legs, nearest {nearest:F1} m");
            Assert.True(nearest >= NavGrid.SeaClearance - grid.CellSize, $"the route passes {nearest:F1} m from the rock at ({minX:F0}, {cz0:F0})");
            if (++tested >= 5) break;
        }
        Assert.True(tested > 0, "no free-standing rock with open water on both sides was found");
    }
}
