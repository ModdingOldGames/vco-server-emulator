using System.Numerics;
using OpenVCO.Formats;
using OpenVCO.Formats.Navigation;
using OpenVCO.Formats.Scenes;
using OpenVCO.Formats.Trails;

namespace OpenVCO.Trails;

/// <summary>Three faults one sees only by walking: something solid one walks into, a spot a changing map leaves the captain in, and
/// ground that is open to walk on, or looks like it, and is not reached. In every state something of the map comes and goes with.</summary>
static class Solids
{
    /// <summary>A body between these heights over the ground, at this distance from the middle of a square, stands in something. Dry: the water he may be left in.</summary>
    const float Knee = 0.45f, Chest = 1.4f, Core = 0.2f;
    public const float Small = 0.5f; public const int Enough = 3;

    // corn, vines, hedges and reeds: one goes through them
    static readonly HashSet<string> Plants = new(StringComparer.OrdinalIgnoreCase) { "1037002002.bmp", "ays031.bmp", "n03S041.bmp", "y011.bmp", "sqz013.bmp", "green_wns.bmp", "ylsd011.bmp", "br016.bmp" };
    public static bool Soft(string picture) => Plants.Contains(picture);

    public sealed record Fault(string What, float Area, float X, float Z, string Picture, string When);

    public static List<Fault> Run(Maker m, ResourceLocator game)
    {
        var room = RoomFile.Parse(m.Room.Write().Split('\n')); var faults = new List<Fault>(); var way = room.Place("entrance"); if (way == null) return faults;
        var things = m.Trail.Bodies.Where(b => !b.Cutout && !Surface.IsWater(b) && !Soft(b.Texture)).Select(b => (Mesh: b, b.When, At: (Func<Vector3, Vector3>)(p => p), Name: "built"))
            .Concat(m.Trail.Props.SelectMany(p => Surface.Load(p.Thing, game).Select(k => (Mesh: k, p.When, At: (Func<Vector3, Vector3>)p.Place, Name: p.Thing.Key)))).ToList();
        foreach (string state in things.Select(t => t.When).Concat(m.Trail.Bodies.Select(b => b.When)).Append("").Distinct().ToList())
        {
            if (Surface.Trick(m, state) || m.Through.Contains(state)) continue;
            var when = RoomWhen.Parse(state);
            var grid = NavGrid.FromRoom(room, room.Blocks.Where(b => Surface.Covers(b.When, when)).ToList()); int w = grid.Width; float cell = grid.CellSize;
            var start = grid.Cell(way.X, way.Z); if (!grid.IsOpen(start.X, start.Z)) continue;
            var steps = Check.Flood(grid, start);
            foreach (var of in things.Where(t => t.When == state).GroupBy(t => (t.Mesh.Texture, t.Name)))
            {
                var hit = new int[steps.Length]; foreach (var t in of) Mark(t.Mesh, t.At, grid, room, steps, hit);
                foreach (var group in Surface.Groups(hit.Select(h => h >= Enough).ToArray(), w))
                {
                    if (group.Count * cell * cell < Small) continue;
                    var (x, z) = grid.Center(group.MaxBy(i => hit[i]) % w, group.MaxBy(i => hit[i]) / w); faults.Add(new("solid", group.Count * cell * cell, x, z, of.Key.Name + " " + of.Key.Texture, state));
                }
            }
            // open and never reached
            var lost = new bool[steps.Length]; for (int i = 0; i < lost.Length; i++) lost[i] = grid.IsOpen(i % w, i / w) && steps[i] < 0;
            foreach (var group in Surface.Groups(lost, w)) if (group.Count * cell * cell >= 3) { var (x, z) = grid.Center(group[group.Count / 2] % w, group[group.Count / 2] / w); faults.Add(new("cut off", group.Count * cell * cell, x, z, "", state)); }
        }
        // where the water that comes in puts somebody down who stood in its way
        var before = room.Grid(); var from = before.Cell(way.X, way.Z);
        if (before.IsOpen(from.X, from.Z))
            foreach (string state in m.Trail.Bodies.Where(b => Surface.IsWater(b) && b.When.Length > 0).Select(b => b.When).Distinct())
            {
                var when = RoomWhen.Parse(state); var after = NavGrid.FromRoom(room, room.Blocks.Where(b => Surface.Covers(b.When, when)).ToList()); if (!after.IsOpen(from.X, from.Z)) continue;
                var was = Check.Flood(before, from); var home = Check.Flood(after, from); var spots = Enumerable.Range(0, home.Length).Where(i => home[i] >= 0).ToList();
                var on = new Surface(m, game, after.MinX + after.CellSize / 2, after.MinZ + after.CellSize / 2, after.CellSize, after.Width, after.Height);
                float Deep(int i) { float most = 0; var (x, z) = on.At(i); foreach (var s in on.Seen) if (s.Water && (s.When == "" || s.When == state) && !float.IsNaN(s.Top[i])) most = Math.Max(most, s.Top[i] - (room.HeightAt(x, z) ?? 0)); return most; }
                var wet = new bool[home.Length]; float worst = 0;
                for (int i = 0; i < was.Length; i++)
                {
                    if (was[i] < 0 || home[i] >= 0) continue;
                    var (x, z) = after.Center(i % after.Width, i / after.Width); int to = spots.MinBy(k => { var (a, b) = after.Center(k % after.Width, k / after.Width); return (a - x) * (a - x) + (b - z) * (b - z); });
                    if (Deep(to) > (m.Wading.Contains(state) ? Surface.Wade : Surface.Dry) + 0.1f) { wet[to] = true; worst = Math.Max(worst, Deep(to)); }
                }
                int n = wet.Count(v => v); if (n > 0) { var (x, z) = after.Center(Array.IndexOf(wet, true) % after.Width, Array.IndexOf(wet, true) / after.Width); faults.Add(new($"left {worst:0.00} m deep", n * 0.25f, x, z, "water", state)); }
            }
        return faults;
    }

    public static void Mark(TrailMesh b, Func<Vector3, Vector3> at, NavGrid grid, RoomFile room, int[] steps, int[] hit)
    {
        for (int i = 0; i + 2 < b.Index.Count; i += 3)
        {
            Vector3 p = at(b.Pos[b.Index[i]]), q = at(b.Pos[b.Index[i + 1]]), r = at(b.Pos[b.Index[i + 2]]);
            // stalks, leaves and cords give way: a face counts from a hand's breadth on
            float longest = MathF.Max((q - p).Length(), MathF.Max((r - p).Length(), (r - q).Length())); if (Vector3.Cross(q - p, r - p).Length() < 0.12f * longest) continue;
            int n = Math.Clamp((int)MathF.Ceiling(MathF.Max((q - p).Length(), MathF.Max((r - p).Length(), (r - q).Length())) / 0.12f), 1, 400);
            for (int u = 0; u <= n; u++) for (int v = 0; v <= n - u; v++)
            {
                var s = p + (q - p) * ((float)u / n) + (r - p) * ((float)v / n); var c = grid.Cell(s.X, s.Z);
                if (c.X < 0 || c.Z < 0 || c.X >= grid.Width || c.Z >= grid.Height || steps[c.Z * grid.Width + c.X] < 0) continue;
                var (x, z) = grid.Center(c.X, c.Z); if ((s.X - x) * (s.X - x) + (s.Z - z) * (s.Z - z) > Core * Core) continue;
                float up = s.Y - (room.HeightAt(x, z) ?? 0); if (up > Knee && up < Chest) hit[c.Z * grid.Width + c.X]++;
            }
        }
    }
}
