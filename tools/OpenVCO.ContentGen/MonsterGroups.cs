using OpenVCO.Formats.Navigation;

namespace OpenVCO.ContentGen;

/// <summary>
/// Finds places for further groups of a scene's own ordinary monsters on its empty ground (data/game/monster-density.json,
/// docs/content-sources.md "Spawn counts"). A pure function of the walk grid, what already stands there and the plan, so the
/// result is the same on every run. One group after another goes to the emptiest open spot that keeps clear of gates, people,
/// the ways between the gates, resting places and finds, and (in the open) the edge of the map.
/// </summary>
public static class MonsterGroups
{
    /// <summary>A monster that stands there already. <see cref="Kind"/>: its name; elites and bosses have an empty one.</summary>
    public sealed record Standing(string Kind, float X, float Z);

    public class Plan
    {
        /// <summary>How many of each ordinary kind the scene has in the end (never fewer than stand there already).</summary>
        public Dictionary<string, int> Kinds { get; set; } = new();
        /// <summary>Monsters of one new group.</summary>
        public int GroupSize { get; set; } = 4;
        /// <summary>Metres between two of one group, and the group's radius.</summary>
        public float Apart { get; set; } = 2.6f;
        public float Radius { get; set; } = 6f;
        /// <summary>Metres kept clear of gates and arrivals, of people, of the straight ways between gates, of nodes and finds.</summary>
        public float Gates { get; set; } = 60f;
        public float People { get; set; } = 30f;
        public float Ways { get; set; } = 22f;
        public float Finds { get; set; } = 14f;
        /// <summary>Open ground around the middle of a group: keeps it off walls, cliffs and the edge of the map.</summary>
        public float Edge { get; set; } = 10f;
        /// <summary>Metres to the nearest monster of any other group; a new group stands no closer.</summary>
        public float Spacing { get; set; } = 32f;
        /// <summary>Each kind keeps to the part of the scene it already lives in (scenes with kinds of different levels).</summary>
        public bool Territories { get; set; }
        /// <summary>Where the first groups stand (x, z), instead of the emptiest spot: Oslo, whose emptiest ground lies between its groups and
        /// would shorten a strong captain's round.</summary>
        public List<float[]> At { get; set; } = new();
        /// <summary>Farthest a group stands from a gate; 0 = anywhere (the very large suburbs).</summary>
        public float Reach { get; set; }
    }

    public sealed record Spot(string Kind, int Group, float X, float Y, float Z);

    public static List<Spot> Fill(SpawnGround ground, Plan plan, IReadOnlyList<Standing> standing, IReadOnlyList<(float X, float Z)> gates,
        IReadOnlyList<(float X, float Z)> people, IReadOnlyList<(float X, float Z)> finds, Func<string, float> clearanceOf)
    {
        NavGrid grid = ground.Grid;
        var spots = new List<Spot>();
        var left = new SortedDictionary<string, int>(StringComparer.Ordinal);
        foreach ((string kind, int total) in plan.Kinds)
            if (total - standing.Count(s => s.Kind == kind) is > 0 and int more) left[kind] = more;
        if (left.Count == 0) return spots;

        // where the middle of a group may be: a lattice of about 2.5 m over the reachable ground
        float[] edge = EdgeDistance(grid);
        List<(float X, float Z)> ways = Ways(ground, gates);
        int stride = Math.Max(1, (int)(2.5f / grid.CellSize));
        var middles = new List<(float X, float Z)>();
        var empty = new List<float>();
        for (int cz = 0; cz < grid.Height; cz += stride)
        for (int cx = 0; cx < grid.Width; cx += stride)
        {
            if (!grid.IsOpen(cx, cz) || edge[cz * grid.Width + cx] * grid.CellSize < plan.Edge) continue;
            (float x, float z) = grid.Center(cx, cz);
            if (!ground.Reachable(x, z) || Near(gates, x, z, plan.Gates) || Near(people, x, z, plan.People) || Near(ways, x, z, plan.Ways) || Near(finds, x, z, plan.Finds)) continue;
            if (plan.Reach > 0f && gates.Count > 0 && !Near(gates, x, z, plan.Reach)) continue;
            middles.Add((x, z));
            empty.Add(standing.Count == 0 ? 1e6f : standing.Min(s => Distance(s.X, s.Z, x, z)));
        }

        var middlesOf = standing.Where(s => s.Kind.Length > 0).GroupBy(s => s.Kind).ToDictionary(g => g.Key, g => g.Select(s => (s.X, s.Z)).ToList());
        int group = 0;
        while (left.Count > 0)
        {
            int best = -1;
            for (int i = 0; i < middles.Count; i++)
                if (empty[i] >= plan.Spacing && (best < 0 || empty[i] > empty[best])) best = i;
            if (group < plan.At.Count)
                for (int i = 0; i < middles.Count; i++)
                    if (empty[i] >= plan.Spacing && Distance(middles[i].X, middles[i].Z, plan.At[group][0], plan.At[group][1]) < Distance(middles[best].X, middles[best].Z, plan.At[group][0], plan.At[group][1])) best = i;
            if (best < 0) break; // no room for another group: the scene keeps fewer than planned
            (float mx, float mz) = middles[best];
            string kind = plan.Territories
                ? left.Keys.OrderBy(k => middlesOf.TryGetValue(k, out var home) ? home.Min(h => Distance(h.Item1, h.Item2, mx, mz)) : float.MaxValue).ThenBy(k => k, StringComparer.Ordinal).First()
                : left.OrderByDescending(l => l.Value).ThenBy(l => l.Key, StringComparer.Ordinal).First().Key;
            // no single stragglers: 5 left of groups of 4 become 3 and 2
            int wanted = left[kind] <= plan.GroupSize ? left[kind] : left[kind] == plan.GroupSize + 1 ? (left[kind] + 1) / 2 : plan.GroupSize;
            List<(float X, float Y, float Z)> members = Members(ground, mx, mz, wanted, plan.Radius, plan.Apart, clearanceOf(kind), group);
            if (members.Count < Math.Min(2, wanted)) { empty[best] = -1f; continue; }
            foreach ((float x, float y, float z) in members)
            {
                spots.Add(new Spot(kind, group, x, y, z));
                for (int i = 0; i < middles.Count; i++) empty[i] = Math.Min(empty[i], Distance(x, z, middles[i].X, middles[i].Z));
            }
            if ((left[kind] -= members.Count) <= 0) left.Remove(kind);
            group++;
        }
        return spots;
    }

    /// <summary>Up to <paramref name="wanted"/> places of one group around a middle: open ground with room for the model, in sight of the first.</summary>
    public static List<(float X, float Y, float Z)> Members(SpawnGround ground, float mx, float mz, int wanted, float radius, float apart, float clearance, int group)
    {
        var members = new List<(float X, float Y, float Z)>();
        for (int step = 0; members.Count < wanted && step < 60; step++)
        {
            double angle = (step * 2.399963 + group * 1.1) % (Math.PI * 2);
            // the first one stands in the middle, or as near to it as there is room
            float r = members.Count == 0 ? step * 0.1f : radius * MathF.Sqrt((step % 12 + 1) / 12f);
            float x = MathF.Round(mx + r * (float)Math.Cos(angle), 2), z = MathF.Round(mz + r * (float)Math.Sin(angle), 2);
            if (ground.FloorAt(x, z) is not float floor || ground.Check(x, z, floor, clearance) != SpawnGround.Fault.None) continue;
            if (members.Any(o => Distance(o.X, o.Z, x, z) < Math.Max(apart, clearance + 0.4f))) continue;
            if (members.Count > 0 && !ground.Grid.LineOfSight(members[0].X, members[0].Z, x, z)) continue;
            members.Add((x, MathF.Round(floor + 0.05f, 2), z));
        }
        return members;
    }

    private static float Distance(float ax, float az, float bx, float bz) => MathF.Sqrt((ax - bx) * (ax - bx) + (az - bz) * (az - bz));

    private static bool Near(IReadOnlyList<(float X, float Z)> points, float x, float z, float radius)
    {
        foreach ((float px, float pz) in points)
            if ((px - x) * (px - x) + (pz - z) * (pz - z) < radius * radius) return true;
        return false;
    }

    /// <summary>Cells to the nearest closed cell (two sweeps, 1 and 1.41 a step).</summary>
    private static float[] EdgeDistance(NavGrid grid)
    {
        int w = grid.Width, h = grid.Height;
        var d = new float[w * h];
        float At(int x, int z) => x < 0 || z < 0 || x >= w || z >= h ? 0f : d[z * w + x];
        for (int z = 0; z < h; z++)
        for (int x = 0; x < w; x++)
            d[z * w + x] = grid.IsOpen(x, z) ? Math.Min(Math.Min(At(x - 1, z), At(x, z - 1)) + 1f, Math.Min(At(x - 1, z - 1), At(x + 1, z - 1)) + 1.41421356f) : 0f;
        for (int z = h - 1; z >= 0; z--)
        for (int x = w - 1; x >= 0; x--)
            d[z * w + x] = Math.Min(d[z * w + x], Math.Min(Math.Min(At(x + 1, z), At(x, z + 1)) + 1f, Math.Min(At(x + 1, z + 1), At(x - 1, z + 1)) + 1.41421356f));
        return d;
    }

    /// <summary>Points every few metres on the shortest ways between the scene's gates.</summary>
    private static List<(float X, float Z)> Ways(SpawnGround ground, IReadOnlyList<(float X, float Z)> gates)
    {
        NavGrid grid = ground.Grid;
        int w = grid.Width;
        var ends = new List<int>();
        foreach ((float x, float z) in gates)
            if (grid.NearestWalkable(x, z, 12) is { } open && ground.Reachable(open.X, open.Z))
            {
                (int cx, int cz) = grid.Cell(open.X, open.Z);
                if (ends.All(e => Math.Abs(e % w - cx) + Math.Abs(e / w - cz) > 12)) ends.Add(cz * w + cx);
            }
        var points = new List<(float X, float Z)>();
        for (int a = 0; a + 1 < ends.Count; a++)
        {
            var from = new int[w * grid.Height];
            var cost = new float[from.Length];
            Array.Fill(cost, float.MaxValue);
            Array.Fill(from, -1);
            var queue = new PriorityQueue<int, (float, int)>();
            cost[ends[a]] = 0f;
            queue.Enqueue(ends[a], (0f, ends[a]));
            while (queue.TryDequeue(out int cell, out (float Cost, int) at))
            {
                if (at.Cost > cost[cell]) continue;
                int cx = cell % w, cz = cell / w;
                for (int dz = -1; dz <= 1; dz++)
                for (int dx = -1; dx <= 1; dx++)
                {
                    if (dx == 0 && dz == 0 || !grid.IsOpen(cx + dx, cz + dz)) continue;
                    if (dx != 0 && dz != 0 && (!grid.IsOpen(cx + dx, cz) || !grid.IsOpen(cx, cz + dz))) continue;
                    int next = (cz + dz) * w + cx + dx;
                    float c = at.Cost + (dx != 0 && dz != 0 ? 1.41421356f : 1f);
                    if (c >= cost[next]) continue;
                    cost[next] = c;
                    from[next] = cell;
                    queue.Enqueue(next, (c, next));
                }
            }
            int every = Math.Max(1, (int)(3f / grid.CellSize));
            foreach (int end in ends.Skip(a + 1))
                for (int cell = end, n = 0; cell >= 0 && cost[end] < float.MaxValue; cell = from[cell], n++)
                    if (n % every == 0) points.Add(grid.Center(cell % w, cell / w));
        }
        return points;
    }
}
