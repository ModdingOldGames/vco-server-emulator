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
        /// <summary>Two numbers: the scene's ordinary monsters stand singly instead of in groups, all of them (also those that stood there
        /// before), each with at most one neighbour this many metres away (from, to), and these pairs evenly over the whole floor.</summary>
        public float[]? Singly { get; set; }
        /// <summary>Where BBO's stand: of each kind its spots (x, z, how many). Then <see cref="AtSpots"/> places the scene's monsters, also the
        /// strong ones of <see cref="Strong"/>, each as near to such a spot as the limits below allow.</summary>
        public Dictionary<string, List<float[]>> Spots { get; set; } = new();
        /// <summary>Where the monsters at <see cref="Spots"/> stand: metres to a wall and to a find, if not those of the groups.</summary>
        public float? SpotEdge { get; set; }
        public float? SpotFinds { get; set; }
        /// <summary>Kinds of which a captain meets one at a time: metres to the next of the kind. They keep out of sight of all others and of finds.</summary>
        public Dictionary<string, float> Lone { get; set; } = new();
        /// <summary>How many of each strong kind (back after five minutes or more) the scene has in the end; the first keeps its place.</summary>
        public Dictionary<string, int> Strong { get; set; } = new();
        /// <summary>The most ordinary ones that can come at a captain at one place, wherever they have strolled; a strong one comes alone. 0: no
        /// limit, as everywhere with spots of BBO's (owner 2026-12-30: "there should be no limit", "players can always take bots").</summary>
        public int AtOnce { get; set; }
        /// <summary>The spots and numbers are our own estimate: BBO was not scanned there.</summary>
        public bool Estimate { get; set; }
        /// <summary>The farthest a monster may stand from its spot on BBO; one that finds no place there stays away.</summary>
        public float Drift { get; set; } = 120f;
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

    /// <summary>
    /// Places for all ordinary monsters of a scene that stand singly (<see cref="Plan.Singly"/>): loose pairs, spread so that no part of the
    /// reachable ground lies far from one. The pairs start on the emptiest ground, then each moves to the middle of the ground nearest to it
    /// until nothing changes. <paramref name="kinds"/>: how many of each kind; <paramref name="fixedOnes"/>: bosses and quest monsters, which stay.
    /// </summary>
    public static List<Spot> Scatter(SpawnGround ground, Plan plan, IReadOnlyDictionary<string, int> kinds, IReadOnlyList<Standing> fixedOnes,
        IReadOnlyList<(float X, float Z)> gates, IReadOnlyList<(float X, float Z)> people, IReadOnlyList<(float X, float Z)> finds, Func<string, float> clearanceOf)
    {
        NavGrid grid = ground.Grid;
        (float from, float to) = (plan.Singly![0], plan.Singly[1]);
        float[] edge = EdgeDistance(grid);
        bool Free(float x, float z)
        {
            (int cx, int cz) = grid.Cell(x, z);
            return grid.IsOpen(cx, cz) && edge[cz * grid.Width + cx] * grid.CellSize >= plan.Edge && ground.Reachable(x, z)
                && !Near(gates, x, z, plan.Gates) && !Near(people, x, z, plan.People) && !Near(finds, x, z, plan.Finds)
                && fixedOnes.All(f => Distance(f.X, f.Z, x, z) >= plan.Spacing);
        }
        int stride = Math.Max(1, (int)(2.5f / grid.CellSize));
        var floor = new List<(float X, float Z)>();
        for (int cz = 0; cz < grid.Height; cz += stride)
        for (int cx = 0; cx < grid.Width; cx += stride)
            if (grid.IsOpen(cx, cz) && grid.Center(cx, cz) is var (x, z) && ground.Reachable(x, z)) floor.Add((x, z));
        List<(float X, float Z)> free = floor.Where(p => Free(p.X, p.Z)).ToList();
        var spots = new List<Spot>();
        if (free.Count == 0) return spots;

        // pairs of one kind, a last odd one alone; the kinds take turns, so that each lives in every part of the floor
        var left = new SortedDictionary<string, int>(StringComparer.Ordinal);
        foreach ((string kind, int count) in kinds) if (count > 0) left[kind] = count;
        var total = new Dictionary<string, int>(left);
        var pairs = new List<(string Kind, int Count)>();
        while (left.Count > 0)
        {
            string kind = left.OrderByDescending(l => l.Value / (float)total[l.Key]).ThenBy(l => l.Key, StringComparer.Ordinal).First().Key;
            int count = Math.Min(2, left[kind]);
            pairs.Add((kind, count));
            if ((left[kind] -= count) <= 0) left.Remove(kind);
        }

        var middles = new List<(float X, float Z)>();
        List<(float X, float Z)> stay = fixedOnes.Select(f => (f.X, f.Z)).ToList();
        for (int i = 0; i < pairs.Count; i++)
            middles.Add(free.MaxBy(p => stay.Concat(middles).Select(m => Distance(m.X, m.Z, p.X, p.Z)).DefaultIfEmpty(0f).Min()));
        // far ground pulls harder (its distance squared), and the round whose emptiest spot is nearest to a monster counts
        (float Empty, List<(float X, float Z)> Middles) best = (float.MaxValue, middles);
        for (int round = 0; round < 60; round++)
        {
            float empty = floor.Max(p => stay.Concat(middles).Min(m => Distance(m.X, m.Z, p.X, p.Z)));
            if (empty < best.Empty) best = (empty, [.. middles]);
            var sum = new (double X, double Z, double Weight)[middles.Count];
            foreach ((float x, float z) in floor)
            {
                int nearest = Enumerable.Range(0, middles.Count).MinBy(i => Distance(middles[i].X, middles[i].Z, x, z));
                float away = Distance(middles[nearest].X, middles[nearest].Z, x, z);
                if (stay.Any(s => Distance(s.X, s.Z, x, z) < away)) continue;
                double weight = away * away;
                sum[nearest] = (sum[nearest].X + x * weight, sum[nearest].Z + z * weight, sum[nearest].Weight + weight);
            }
            bool moved = false;
            for (int i = 0; i < middles.Count; i++)
            {
                if (sum[i].Weight <= 0) continue;
                (float x, float z) = ((float)(sum[i].X / sum[i].Weight), (float)(sum[i].Z / sum[i].Weight));
                (float X, float Z) next = free.MinBy(p => Distance(p.X, p.Z, x, z));
                moved |= next != middles[i];
                middles[i] = next;
            }
            if (!moved) break;
        }
        middles = best.Middles;

        for (int i = 0; i < pairs.Count; i++)
        {
            (string kind, int count) = pairs[i];
            float clearance = clearanceOf(kind);
            (float X, float Y, float Z)? Place(double x, double z)
            {
                (float px, float pz) = (MathF.Round((float)x, 2), MathF.Round((float)z, 2));
                if (!Free(px, pz) || ground.FloorAt(px, pz) is not float height || ground.Check(px, pz, height, clearance) != SpawnGround.Fault.None) return null;
                // the next pair keeps farther away than the two of a pair from each other
                return spots.Any(s => Distance(s.X, s.Z, px, pz) < to + 2f) ? null : (px, MathF.Round(height + 0.05f, 2), pz);
            }
            List<(float X, float Y, float Z)>? Members((float X, float Z) middle)
            {
                if (count == 1) return Place(middle.X, middle.Z) is { } one ? [one] : null;
                for (int step = 0; step < 16; step++)
                {
                    double angle = i * 1.1 + step * Math.PI / 16, half = (from + (to - from) * (step % 4) / 3f) / 2;
                    if (Place(middle.X + half * Math.Cos(angle), middle.Z + half * Math.Sin(angle)) is { } a
                        && Place(middle.X - half * Math.Cos(angle), middle.Z - half * Math.Sin(angle)) is { } b
                        && grid.LineOfSight(a.X, a.Z, b.X, b.Z)) return [a, b];
                }
                return null;
            }
            List<(float X, float Y, float Z)>? members = free.OrderBy(p => Distance(p.X, p.Z, middles[i].X, middles[i].Z)).Select(Members).FirstOrDefault(m => m != null);
            if (members != null) spots.AddRange(members.Select(m => new Spot(kind, i, m.X, m.Y, m.Z)));
        }
        return spots;
    }

    /// <summary>Sight and stroll of an idle monster (rules.json AggroRadius and MonsterWanderRadius): from this near it can come at a captain.</summary>
    public const float Comes = 17f;
    /// <summary>World.ReachDetour: a monster goes for a captain it need not walk much farther to than the straight line.</summary>
    private const float Detour = 6f;

    /// <summary>
    /// Places near the spots BBO's monsters stand at (<see cref="Plan.Spots"/>), strong kinds first, then the ordinary ones in turns. Where the
    /// plan has a limit (<see cref="Plan.AtOnce"/>), a place is taken only if nowhere on the walkable ground more than that many ordinary ones, or a
    /// strong one and anything else, can come at a captain. <paramref name="kinds"/>: how many to place; <paramref name="fixedOnes"/>: what keeps its place (strong ones and bosses with
    /// an empty kind).
    /// </summary>
    public static List<Spot> AtSpots(SpawnGround ground, Plan plan, IReadOnlyDictionary<string, int> kinds, IReadOnlyList<Standing> fixedOnes,
        IReadOnlyList<(float X, float Z)> gates, IReadOnlyList<(float X, float Z)> people, IReadOnlyList<(float X, float Z)> finds, Func<string, float> clearanceOf)
    {
        NavGrid grid = ground.Grid;
        float[] edge = EdgeDistance(grid);
        List<(float X, float Z)> ways = plan.Ways > 0f ? Ways(ground, gates) : [];
        int stride = Math.Max(1, (int)(2f / grid.CellSize));
        var floor = new List<(float X, float Z)>();
        for (int cz = 0; cz < grid.Height; cz += stride)
        for (int cx = 0; cx < grid.Width; cx += stride)
            if (grid.IsOpen(cx, cz) && grid.Center(cx, cz) is var (x, z) && ground.Reachable(x, z)) floor.Add((x, z));
        // the floor in squares of Comes metres, so that a place looks only at the ground around it
        ILookup<(int, int), int> square = Enumerable.Range(0, floor.Count).ToLookup(i => ((int)MathF.Floor(floor[i].X / Comes), (int)MathF.Floor(floor[i].Z / Comes)));
        List<int> Around(float x, float z)
        {
            (int sx, int sz) = ((int)MathF.Floor(x / Comes), (int)MathF.Floor(z / Comes));
            var points = new List<int>();
            for (int dz = -1; dz <= 1; dz++)
            for (int dx = -1; dx <= 1; dx++)
                foreach (int i in square[(sx + dx, sz + dz)])
                    if (Distance(floor[i].X, floor[i].Z, x, z) is var straight && straight <= Comes
                        && (grid.LineOfSight(x, z, floor[i].X, floor[i].Z) || ground.WalkDistance(x, z, floor[i].X, floor[i].Z, straight + Detour) <= straight + Detour)) points.Add(i);
            return points;
        }
        var load = new int[floor.Count];
        foreach (Standing one in plan.AtOnce > 0 ? fixedOnes : [])
            foreach (int i in Around(one.X, one.Z)) load[i] += one.Kind.Length == 0 ? plan.AtOnce : 1;
        List<(float X, float Z)> free = floor.Where(p => grid.Cell(p.X, p.Z) is var (cx, cz) && edge[cz * grid.Width + cx] * grid.CellSize >= (plan.SpotEdge ?? plan.Edge)
            && !Near(gates, p.X, p.Z, plan.Gates) && !Near(people, p.X, p.Z, plan.People) && !Near(ways, p.X, p.Z, plan.Ways) && !Near(finds, p.X, p.Z, plan.SpotFinds ?? plan.Finds)).ToList();

        // each monster with the spot it stands at on BBO; the ones that stand here already take the spots nearest to them
        var wanted = new List<(string Kind, float X, float Z, bool Strong, float Turn)>();
        foreach ((string kind, int count) in kinds.OrderBy(k => k.Key, StringComparer.Ordinal))
        {
            List<(float X, float Z)> places = plan.Spots.TryGetValue(kind, out var known) ? known.SelectMany(s => Enumerable.Repeat((s[0], s[1]), (int)s[2])).ToList() : [];
            // more spots than monsters: the ones over wait for a spot that has no room here
            var spare = new List<(float X, float Z)>();
            while (places.Count > count)
            {
                int near = Enumerable.Range(0, places.Count).MinBy(i => fixedOnes.Select(f => Distance(f.X, f.Z, places[i].X, places[i].Z)).DefaultIfEmpty(0f).Min());
                spare.Add(places[near]);
                places.RemoveAt(near);
            }
            for (int i = 0; i < places.Count; i++) wanted.Add((kind, places[i].X, places[i].Z, plan.Strong.ContainsKey(kind), (i + 0.5f) / places.Count));
            for (int i = 0; i < spare.Count; i++) wanted.Add((kind, spare[i].X, spare[i].Z, plan.Strong.ContainsKey(kind), 1f + (i + 0.5f) / spare.Count));
        }
        var spots = new List<Spot>();
        foreach ((string kind, float sx, float sz, bool strong, _) in wanted.OrderByDescending(w => w.Strong).ThenBy(w => w.Turn).ThenBy(w => w.Kind, StringComparer.Ordinal))
        {
            if (spots.Count(s => s.Kind == kind) >= kinds[kind]) continue;
            int weight = strong ? plan.AtOnce : 1;
            float clearance = clearanceOf(kind);
            foreach ((float x, float z) in free.Where(p => Distance(p.X, p.Z, sx, sz) <= plan.Drift).OrderBy(p => Distance(p.X, p.Z, sx, sz)))
            {
                (float px, float pz) = (MathF.Round(x, 2), MathF.Round(z, 2));
                if (plan.Lone.TryGetValue(kind, out float own) && (Near(finds, px, pz, Comes + 1f)
                    || spots.Select(s => (s.Kind, s.X, s.Z)).Concat(fixedOnes.Select(f => (f.Kind, f.X, f.Z))).Any(o => Distance(o.Item2, o.Item3, px, pz) < (o.Item1 == kind ? own : Comes + 1f)))) continue;
                if (spots.Any(s => Distance(s.X, s.Z, px, pz) < plan.Apart) || fixedOnes.Any(f => Distance(f.X, f.Z, px, pz) < Math.Min(plan.Apart, 2f)) || ground.FloorAt(px, pz) is not float height || ground.Check(px, pz, height, clearance) != SpawnGround.Fault.None) continue;
                // two of a kind so near each other pass for one pack (SpawnAudit): no wall or cliff between them
                if (spots.Where(s => s.Kind == kind).Select(s => (s.X, s.Z)).Concat(fixedOnes.Where(f => f.Kind == kind).Select(f => (f.X, f.Z)))
                    .Any(s => Distance(s.Item1, s.Item2, px, pz) is var d && d <= SpawnAudit.PackLink && !(ground.WalkDistance(s.Item1, s.Item2, px, pz, SpawnAudit.PackReach) <= d * 1.5f + 4f))) continue;
                List<int> around = plan.AtOnce > 0 ? Around(px, pz) : [];
                if (around.Exists(i => load[i] + weight > plan.AtOnce)) continue;
                foreach (int i in around) load[i] += weight;
                spots.Add(new Spot(kind, spots.Count, px, MathF.Round(height + 0.05f, 2), pz));
                break;
            }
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
