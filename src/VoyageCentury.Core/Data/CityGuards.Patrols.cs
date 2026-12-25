using OpenVCO.Formats.Navigation;
using VoyageCentury.Core.Configuration;

namespace VoyageCentury.Core.Data;

/// <summary>
/// A guard patrol's beat (owner decision 2026-12-21, docs/research/town-guards.md "Patrols"): a closed loop of waypoints on
/// the walk grid of a city or dock scene, through its gates, quays, market squares and open squares, walked at a natural
/// pace with a pause at each stop. Built at load from the scene's walk grid, exits, NPCs and guard posts (no data file).
/// Positions along the loop are metres from its first stop (0 .. Length).
/// </summary>
public sealed class PatrolRoute
{
    public int Id { get; set; }
    public int Scene { get; init; }
    /// <summary>The loop's corners (the first again closes it, not listed twice).</summary>
    public IReadOnlyList<(float X, float Z)> Points { get; init; } = [];
    /// <summary>Distance along the loop to each corner (Points.Count + 1 entries: the last is Length, the first corner again).</summary>
    public float[] At { get; init; } = [];
    /// <summary>Corners where the patrol stops and looks around, with what is there ("gate", "quay", "market", "square").</summary>
    public IReadOnlyDictionary<int, string> Stops { get; init; } = new Dictionary<int, string>();
    /// <summary>How long it stands at a stop (s), where that is laid down (our own rooms); else PvpRules.PatrolPause.</summary>
    public IReadOnlyDictionary<int, int> Waits { get; init; } = new Dictionary<int, int>();

    /// <summary>A loop through given points, back to the first.</summary>
    public static PatrolRoute Through(int scene, IReadOnlyList<(float X, float Z, float Wait)> path)
    {
        var at = new float[path.Count + 1];
        for (int i = 0; i < path.Count; i++)
        {
            var (a, b) = (path[i], path[(i + 1) % path.Count]);
            at[i + 1] = at[i] + MathF.Sqrt((b.X - a.X) * (b.X - a.X) + (b.Z - a.Z) * (b.Z - a.Z));
        }
        var waits = Enumerable.Range(0, path.Count).Where(i => path[i].Wait > 0).ToDictionary(i => i, i => Math.Max(1, (int)path[i].Wait));
        return new PatrolRoute { Scene = scene, Points = path.Select(p => (p.X, p.Z)).ToList(), At = at, Waits = waits, Stops = waits.Keys.ToDictionary(i => i, _ => "post") };
    }

    public float Length => At[^1];
    /// <summary>Guards walking the loop (one, or a pair: the second keeps PvpRules.PatrolPairGap behind the first).</summary>
    public List<int> Guards { get; } = [];

    public float Wrap(float s)
    {
        float length = Length;
        s %= length;
        return s < 0 ? s + length : s;
    }

    /// <summary>Metres ahead along the loop from one position to another (0 .. Length).</summary>
    public float Ahead(float from, float to) => Wrap(to - from);

    /// <summary>The point at a position along the loop.</summary>
    public (float X, float Z) Position(float s)
    {
        s = Wrap(s);
        for (int k = 0; k < Points.Count; k++)
        {
            if (s > At[k + 1]) continue;
            (float ax, float az) = Points[k];
            (float bx, float bz) = Points[(k + 1) % Points.Count];
            float span = At[k + 1] - At[k], t = span > 1e-4f ? (s - At[k]) / span : 0f;
            return (ax + (bx - ax) * t, az + (bz - az) * t);
        }
        return Points[0];
    }

    /// <summary>The position of the next corner ahead of s (a corner at s itself counts as passed); Length for the first.</summary>
    public (int Corner, float At) NextCorner(float s)
    {
        s = Wrap(s);
        for (int k = 1; k < At.Length; k++)
            if (At[k] > s + 0.02f) return (k % Points.Count, At[k]);
        return (0, Length);
    }

    /// <summary>The stop at position s (within 5 cm), or -1.</summary>
    public int StopAt(float s)
    {
        s = Wrap(s);
        foreach (int k in Stops.Keys)
            if (MathF.Abs(At[k] - s) < 0.05f || (k == 0 && Length - s < 0.05f)) return k;
        return -1;
    }
}

public static partial class CityGuards
{
    /// <summary>The patrols laid out at load: routes, the scenes left without and why, and the time it took (tests, docs).</summary>
    public sealed class PatrolReport
    {
        public List<PatrolRoute> Routes { get; } = [];
        public List<string> Skipped { get; } = [];
        public double Milliseconds { get; set; }
    }

    /// <summary>Metres between the first positions of two patrols of a town.</summary>
    public const float PatrolStartGap = 5f;

    private sealed record Anchor(float X, float Z, string Kind, float Room);

    /// <summary>
    /// Patrols for the guarded city and dock scenes with town guards: 2-4 loops by the size of the town (PvpRules.PatrolArea),
    /// every PatrolPairEvery-th walked by a pair. The stops are the walk-in gates (just inside), the quays (beside the sail
    /// point), the market squares (among clusters of NPCs) and the widest open squares; the legs between them follow the walk
    /// grid, keep to the middle of the street (a cost on cells near a wall), and go round NPCs, the standing guards and the exit
    /// triggers. The stops are cut among the routes by the farthest-apart seeds, so the loops cover different parts of the town.
    /// </summary>
    private static int InstallPatrols(EmulatorSettings settings, SceneLinkData links, Dictionary<int, MonsterDefinition> monsters, PvpRules rules, GuardLooks looks,
        CombatRuleSet combat, IReadOnlyDictionary<int, NpcDefinition>? npcs, IEnumerable<int> scenes, PatrolReport report, ref int id)
    {
        var watch = System.Diagnostics.Stopwatch.StartNew();
        int placed = 0, routeId = 1;
        // the towns are laid out side by side (each reads only its own grid), then numbered in scene order
        var people = (npcs?.Values ?? []).Where(n => n.Hidden.Length == 0).GroupBy(n => n.Scene).ToDictionary(g => g.Key, g => g.Select(n => (n.X, n.Z)).ToList());
        var posts = monsters.Values.Where(m => m.Guard).GroupBy(m => m.Scene).ToDictionary(g => g.Key, g => g.Select(m => (m.X, m.Z)).ToList());
        // like the townsfolk, a patrol keeps clear of every monster's beat and aggro reach (MonsterZones)
        var zones = monsters.Values.Where(MonsterZones.Counts).GroupBy(m => m.Scene).ToDictionary(g => g.Key, g => MonsterZones.Of(g, g.Key, combat));
        var laid = scenes.Distinct().OrderBy(s => s).AsParallel().AsOrdered().Select(scene =>
        {
            if (MonsterGround.Of(settings, scene) is not { } ground) return (scene, Ground: (SpawnGround?)null, Routes: new List<PatrolRoute>(), Why: "no walk grid");
            // patrols walk settled towns only, as the townsfolk do (no bandit camp or wild island; SettledGround)
            if (!SettledGround.IsTown(settings, scene, npcs?.Values ?? [], zones.GetValueOrDefault(scene) ?? []))
                return (scene, Ground: (SpawnGround?)null, Routes: new List<PatrolRoute>(), Why: "no settled town");
            List<SceneLink> exits = links.Links.Where(l => l.Scene == scene && !l.Sail).ToList();
            List<SceneLink> quays = links.Links.Where(l => l.Scene == scene && l.Sail).ToList();
            var layout = new PatrolLayout(ground, people.GetValueOrDefault(scene) ?? [], posts.GetValueOrDefault(scene) ?? [], exits, zones.GetValueOrDefault(scene) ?? []);
            List<Anchor> anchors = layout.Anchors(quays, rules);
            float area = ground.ReachableCells * ground.Grid.CellSize * ground.Grid.CellSize;
            int wanted = Math.Clamp(1 + (int)(area / Math.Max(1f, rules.PatrolArea)), rules.PatrolsMin, rules.PatrolsMax);
            List<PatrolRoute> routes = layout.Routes(anchors, wanted, rules, scene);
            return (scene, Ground: (SpawnGround?)ground, Routes: routes, Why: $"{anchors.Count} stops, no loop");
        }).ToList();
        foreach ((int scene, SpawnGround? ground, List<PatrolRoute> routes, string why) in laid)
        {
            if (ground == null || routes.Count == 0)
            {
                report.Skipped.Add($"{scene}: {why}");
                continue;
            }
            int group = scene / 1000;
            int model = looks.Of(group);
            var started = new List<(float X, float Z)>();
            for (int r = 0; r < routes.Count; r++)
            {
                PatrolRoute route = routes[r];
                route.Id = routeId++;
                bool pair = rules.PatrolPairEvery > 0 && r % rules.PatrolPairEvery == rules.PatrolPairEvery - 1;
                // the routes start at different stops so the patrols of a town are not all at their first stop together; routes
                // may share a stop, so one where another patrol starts is passed over (the stop farthest from them when all are)
                List<float> starts = route.Stops.Keys.OrderBy(k => k).Select(k => route.At[k]).ToList();
                starts = starts.Skip(r % starts.Count).Concat(starts.Take(r % starts.Count)).ToList();
                float Apart(float at) => started.Count == 0 ? float.MaxValue : Enumerable.Range(0, pair ? 2 : 1)
                    .Select(g => route.Position(at - g * rules.PatrolPairGap)).Min(p => started.Min(o => Distance(o.X, o.Z, p.X, p.Z)));
                float start = starts.Where(at => Apart(at) >= PatrolStartGap).Append(starts.MaxBy(Apart)).First();
                int leader = 0;
                for (int g = 0; g < (pair ? 2 : 1); g++)
                {
                    float s = route.Wrap(start - g * rules.PatrolPairGap);
                    (float x, float z) = route.Position(s);
                    started.Add((x, z));
                    MonsterDefinition guard = Guard(id++, scene, model, g == 0 ? "Guard" : "Soldier", x, ground.FloorAt(x, z) ?? 0f, z, rules, -1, -1f);
                    guard.TownGuard = true;
                    guard.Patrol = route;
                    guard.PatrolStart = s;
                    guard.PatrolLeader = leader;
                    if (g == 0) leader = guard.Id;
                    monsters[guard.Id] = guard;
                    route.Guards.Add(guard.Id);
                    placed++;
                }
                report.Routes.Add(route);
            }
        }
        report.Milliseconds = watch.Elapsed.TotalMilliseconds;
        return placed;
    }

    /// <summary>The walk grid of one town seen for patrols: room to the nearest wall per cell and the cells a patrol keeps off.</summary>
    private sealed class PatrolLayout
    {
        private readonly SpawnGround _ground;
        private readonly NavGrid _grid;
        private readonly int _w, _h;
        /// <summary>Metres from the cell to the nearest closed cell (8-neighbour rings, capped at 8 m).</summary>
        private readonly float[] _room;
        private readonly bool[] _blocked;
        private readonly List<(float X, float Z)> _people;
        private readonly List<SceneLink> _exits;

        /// <summary>A patrol keeps this far from an NPC or a standing guard (m).</summary>
        private const float Keep = 1.5f;

        public PatrolLayout(SpawnGround ground, List<(float X, float Z)> people, List<(float X, float Z)> posts, List<SceneLink> exits, List<MonsterZones.Zone> zones)
        {
            _ground = ground;
            _grid = ground.Grid;
            _w = _grid.Width;
            _h = _grid.Height;
            _people = people;
            _exits = exits;
            // room: breadth-first rings from every closed cell (and the grid's edge)
            var ring = new int[_w * _h];
            var queue = new Queue<int>();
            for (int z = 0; z < _h; z++)
            for (int x = 0; x < _w; x++)
            {
                int i = z * _w + x;
                if (!_grid.IsOpen(x, z)) { ring[i] = 0; queue.Enqueue(i); }
                else ring[i] = x == 0 || z == 0 || x == _w - 1 || z == _h - 1 ? 1 : int.MaxValue;
                if (ring[i] == 1) queue.Enqueue(i);
            }
            int cap = Math.Max(1, (int)MathF.Ceiling(8f / _grid.CellSize));
            while (queue.Count > 0)
            {
                int i = queue.Dequeue();
                if (ring[i] >= cap) continue;
                int cx = i % _w, cz = i / _w;
                for (int dz = -1; dz <= 1; dz++)
                for (int dx = -1; dx <= 1; dx++)
                {
                    int nx = cx + dx, nz = cz + dz;
                    if (nx < 0 || nz < 0 || nx >= _w || nz >= _h) continue;
                    int n = nz * _w + nx;
                    if (ring[n] <= ring[i] + 1) continue;
                    ring[n] = ring[i] + 1;
                    queue.Enqueue(n);
                }
            }
            _room = new float[_w * _h];
            for (int i = 0; i < ring.Length; i++) _room[i] = Math.Min(cap, ring[i] == int.MaxValue ? cap : ring[i]) * _grid.CellSize - _grid.CellSize / 2f;
            // kept off: NPCs, standing guards, exit triggers
            _blocked = new bool[_w * _h];
            _wild = new bool[_w * _h];
            void Disc(float x, float z, float radius)
            {
                (int cx, int cz) = _grid.Cell(x, z);
                int r = (int)MathF.Ceiling(radius / _grid.CellSize) + 1;
                for (int dz = -r; dz <= r; dz++)
                for (int dx = -r; dx <= r; dx++)
                {
                    int nx = cx + dx, nz = cz + dz;
                    if (nx < 0 || nz < 0 || nx >= _w || nz >= _h) continue;
                    (float px, float pz) = _grid.Center(nx, nz);
                    if (Distance(px, pz, x, z) < radius) _blocked[nz * _w + nx] = true;
                }
            }
            foreach ((float x, float z) in people) Disc(x, z, Keep);
            foreach ((float x, float z) in posts) Disc(x, z, Keep);
            foreach (SceneLink exit in exits) Disc(exit.X, exit.Z, Edge(exit));
            // a monster's beat and aggro reach: not walked at all (unlike the discs above, no way through)
            foreach (MonsterZones.Zone zone in zones)
            {
                (int cx, int cz) = _grid.Cell(zone.X, zone.Z);
                int r = (int)MathF.Ceiling(zone.Radius / _grid.CellSize) + 1;
                for (int dz = -r; dz <= r; dz++)
                for (int dx = -r; dx <= r; dx++)
                {
                    int nx = cx + dx, nz = cz + dz;
                    if (!Inside(nx, nz)) continue;
                    (float px, float pz) = _grid.Center(nx, nz);
                    if (zone.Covers(px, pz)) { _blocked[nz * _w + nx] = true; _wild[nz * _w + nx] = true; }
                }
            }
        }

        /// <summary>Cells in a monster zone (MonsterZones): never on a patrol's loop.</summary>
        private readonly bool[] _wild;
        private bool Wild(float x, float z)
        {
            (int cx, int cz) = _grid.Cell(x, z);
            return Inside(cx, cz) && _wild[cz * _w + cx];
        }

        private bool Inside(int cx, int cz) => cx >= 0 && cz >= 0 && cx < _w && cz < _h;

        /// <summary>Room (m) to the nearest wall at a point; 0 off the grid.</summary>
        public float Room(float x, float z)
        {
            (int cx, int cz) = _grid.Cell(x, z);
            return Inside(cx, cz) && _grid.IsOpen(cx, cz) ? _room[cz * _w + cx] : 0f;
        }

        private bool Blocked(float x, float z)
        {
            (int cx, int cz) = _grid.Cell(x, z);
            return !Inside(cx, cz) || _blocked[cz * _w + cx];
        }

        /// <summary>A stop may stand here: open ground the entries reach, room for the body, off NPCs, posts and exits.</summary>
        private bool Usable(float x, float z)
            => _ground.Reachable(x, z) && !Blocked(x, z) && _ground.Check(x, z, _ground.FloorAt(x, z) ?? float.NaN, 1f) == SpawnGround.Fault.None;

        /// <summary>The best usable spot (most room, then nearest) on rings round a point, up to maxDistance.</summary>
        private (float X, float Z, float Room)? Best(float x, float z, float minDistance, float maxDistance, float enough)
        {
            (float X, float Z, float Room)? best = null;
            float bestScore = float.MinValue;
            for (float r = minDistance; r <= maxDistance + 1e-3f; r += 0.5f)
            {
                int count = r < 0.25f ? 1 : Math.Max(8, (int)(2 * MathF.PI * r / 0.75f));
                for (int i = 0; i < count; i++)
                {
                    float a = i * 2 * MathF.PI / count, px = x + r * MathF.Cos(a), pz = z + r * MathF.Sin(a);
                    float room = Room(px, pz), score = Math.Min(room, enough) * 10f - r;
                    // the cheap test first: the full ground check only for a spot that would be the best yet
                    if (room <= 0f || score <= bestScore || !Usable(px, pz)) continue;
                    (bestScore, best) = (score, (px, pz, room));
                }
            }
            return best;
        }

        public List<Anchor> Anchors(List<SceneLink> quays, PvpRules rules)
        {
            var found = new List<Anchor>();
            // gates: just inside each walk-in exit
            foreach (SceneLink exit in _exits.OrderBy(e => e.Id))
                if (Best(exit.X, exit.Z, Edge(exit) + 1.5f, Edge(exit) + 6f, 3f) is { } spot) found.Add(new Anchor(spot.X, spot.Z, "gate", spot.Room));
            // quays: beside the sail point (it may lie on the water)
            foreach (SceneLink quay in quays.OrderBy(q => q.Id))
                if (Best(quay.X, quay.Z, 0f, 15f, 2f) is { } spot) found.Add(new Anchor(spot.X, spot.Z, "quay", spot.Room));
            // market squares: among two or more NPCs standing within 12 m of one another
            var clusters = new List<List<(float X, float Z)>>();
            foreach ((float X, float Z) person in _people)
            {
                List<List<(float X, float Z)>> near = clusters.Where(c => c.Any(p => Distance(p.X, p.Z, person.X, person.Z) < 12f)).ToList();
                var merged = new List<(float X, float Z)> { person };
                foreach (List<(float X, float Z)> c in near) { merged.AddRange(c); clusters.Remove(c); }
                clusters.Add(merged);
            }
            foreach (List<(float X, float Z)> cluster in clusters.Where(c => c.Count >= 2).OrderByDescending(c => c.Count).ThenBy(c => c.Min(p => p.X)))
                if (Best(cluster.Average(p => p.X), cluster.Average(p => p.Z), 0f, 12f, 3f) is { } spot) found.Add(new Anchor(spot.X, spot.Z, "market", spot.Room));
            // open squares: open places (PatrolSquareRoom to the nearest wall) where the town is, 25 m apart: the busiest first (NPCs
            // and exits within 30 m), then the widest; an empty field at the edge of the map is no square
            var places = _people.Concat(_exits.Select(e => (e.X, e.Z))).Concat(quays.Select(q => (q.X, q.Z))).ToList();
            var squares = new List<(float X, float Z, float Room, int Busy)>();
            // how many places lie within 30 m of each cell: each place stamps its disc
            var busyMap = new byte[_w * _h];
            int reach = (int)MathF.Ceiling(30f / _grid.CellSize);
            foreach ((float X, float Z) p in places)
            {
                (int pcx, int pcz) = _grid.Cell(p.X, p.Z);
                for (int dz = -reach; dz <= reach; dz++)
                for (int dx = -reach; dx <= reach; dx++)
                {
                    int nx = pcx + dx, nz = pcz + dz;
                    if (!Inside(nx, nz) || (dx * dx + dz * dz) * _grid.CellSize * _grid.CellSize >= 900f) continue;
                    int n = nz * _w + nx;
                    if (busyMap[n] < 255) busyMap[n]++;
                }
            }
            for (int z = 0; z < _h; z++)
            for (int x = 0; x < _w; x++)
            {
                float room = _room[z * _w + x];
                if (room < rules.PatrolSquareRoom || !_grid.IsOpen(x, z)) continue;
                int busy = busyMap[z * _w + x];
                if (busy == 0 && places.Count > 0) continue;
                (float px, float pz) = _grid.Center(x, z);
                squares.Add((px, pz, room, busy));
            }
            int taken = 0;
            foreach ((float x, float z, float room, _) in squares.OrderByDescending(s => Math.Min(s.Busy, 6)).ThenByDescending(s => s.Room).ThenBy(s => s.X).ThenBy(s => s.Z))
            {
                if (taken >= 6) break;
                if (found.Any(a => a.Kind == "square" && Distance(a.X, a.Z, x, z) < 25f)) continue;
                if (!Usable(x, z)) continue;
                found.Add(new Anchor(x, z, "square", room));
                taken++;
            }
            // the streets of a quarter with no square: a wide street (3 m to the walls) among NPCs, 30 m from every other stop
            foreach ((float px, float pz) in _people.OrderBy(p => p.X).ThenBy(p => p.Z))
            {
                if (taken >= 10) break;
                if (found.Any(a => Distance(a.X, a.Z, px, pz) < 30f)) continue;
                if (Best(px, pz, 2f, 12f, 3f) is not { } street || street.Room < 2.5f) continue;
                if (found.Any(a => Distance(a.X, a.Z, street.X, street.Z) < 25f)) continue;
                found.Add(new Anchor(street.X, street.Z, "street", street.Room));
                taken++;
            }
            // one stop per place: a later one within 8 m of an earlier (gates first) goes
            var kept = new List<Anchor>();
            foreach (Anchor anchor in found)
                if (!kept.Any(k => Distance(k.X, k.Z, anchor.X, anchor.Z) < 8f)) kept.Add(anchor);
            return kept;
        }

        public List<PatrolRoute> Routes(List<Anchor> anchors, int wanted, PvpRules rules, int scene)
        {
            var routes = new List<PatrolRoute>();
            if (anchors.Count < 2) return routes;
            wanted = Math.Min(wanted, Math.Max(1, anchors.Count / 2));
            // seeds far apart: a gate (or the stop with most room) first, then each time the stop farthest from the seeds
            var seeds = new List<Anchor> { anchors.Where(a => a.Kind == "gate").OrderByDescending(a => a.Room).FirstOrDefault() ?? anchors.OrderByDescending(a => a.Room).First() };
            while (seeds.Count < wanted)
                seeds.Add(anchors.Where(a => !seeds.Contains(a)).OrderByDescending(a => seeds.Min(s => Distance(s.X, s.Z, a.X, a.Z))).First());
            var groups = seeds.Select(s => new List<Anchor>()).ToList();
            var taken = new List<HashSet<Anchor>>();
            foreach (Anchor anchor in anchors)
                groups[Enumerable.Range(0, seeds.Count).MinBy(i => Distance(seeds[i].X, seeds[i].Z, anchor.X, anchor.Z))].Add(anchor);
            for (int g = 0; g < groups.Count; g++)
            {
                List<Anchor> stops = groups[g];
                // at least three stops: the nearest of the other groups' stops are shared
                float cx = stops.Average(a => a.X), cz = stops.Average(a => a.Z);
                foreach (Anchor extra in anchors.Where(a => !stops.Contains(a)).OrderBy(a => Distance(cx, cz, a.X, a.Z)).ToList())
                {
                    if (stops.Count >= 3) break;
                    stops.Add(extra);
                }
                // at most five, the ones nearest the seed
                stops = stops.OrderBy(a => Distance(seeds[g].X, seeds[g].Z, a.X, a.Z)).Take(rules.PatrolStopsMax).ToList();
                for (int attempt = 0; attempt < 4 && stops.Count >= 2; attempt++)
                {
                    float mx = stops.Average(a => a.X), mz = stops.Average(a => a.Z);
                    List<Anchor> loop = stops.OrderBy(a => MathF.Atan2(a.Z - mz, a.X - mx)).ToList();
                    (List<(float X, float Z)> Points, List<int> StopCorners)? built = Build(loop, out int failed);
                    if (built == null)
                    {
                        stops.Remove(loop[failed]);
                        continue;
                    }
                    var points = built.Value.Points;
                    var at = new float[points.Count + 1];
                    for (int k = 0; k < points.Count; k++)
                        at[k + 1] = at[k] + Distance(points[k].X, points[k].Z, points[(k + 1) % points.Count].X, points[(k + 1) % points.Count].Z);
                    if (at[^1] > rules.PatrolLengthMax)
                    {
                        // too long a round: the stop farthest from the middle goes
                        stops.Remove(loop.MaxBy(a => Distance(mx, mz, a.X, a.Z))!);
                        continue;
                    }
                    if (at[^1] < rules.PatrolLengthMin) break;
                    // not the same round twice (two seeds whose groups ended with the same stops)
                    if (taken.Any(t => t.SetEquals(loop))) break;
                    taken.Add(loop.ToHashSet());
                    var stopKinds = new Dictionary<int, string>();
                    for (int i = 0; i < loop.Count; i++) stopKinds[built.Value.StopCorners[i]] = loop[i].Kind;
                    routes.Add(new PatrolRoute { Scene = scene, Points = points, At = at, Stops = stopKinds });
                    break;
                }
            }
            return routes;
        }

        /// <summary>The loop through the stops in order: the corners and which corner each stop is; null with the index of the
        /// stop whose leg found no way (failed).</summary>
        private (List<(float X, float Z)> Points, List<int> StopCorners)? Build(List<Anchor> loop, out int failed)
        {
            var points = new List<(float X, float Z)>();
            var corners = new List<int>();
            failed = 0;
            for (int i = 0; i < loop.Count; i++)
            {
                Anchor from = loop[i], to = loop[(i + 1) % loop.Count];
                List<(float X, float Z)>? leg = Path(from.X, from.Z, to.X, to.Z);
                if (leg == null)
                {
                    failed = (i + 1) % loop.Count;
                    return null;
                }
                corners.Add(points.Count);
                points.Add((from.X, from.Z));
                // the leg's corners without its end (the next stop adds itself)
                foreach ((float X, float Z) p in leg.Take(leg.Count - 1))
                    if (Distance(points[^1].X, points[^1].Z, p.X, p.Z) > 0.3f) points.Add(p);
            }
            return (points, corners);
        }

        /// <summary>A* over the grid from a to b, dearer near walls, off the blocked cells; smoothed into straight legs that stay
        /// on open ground, off the blocked cells and as far from walls as the cells they replace. Corners after a, b included.</summary>
        private List<(float X, float Z)>? Path(float ax, float az, float bx, float bz)
        {
            (int sx, int sz) = _grid.Cell(ax, az);
            (int gx, int gz) = _grid.Cell(bx, bz);
            if (!Inside(sx, sz) || !Inside(gx, gz)) return null;
            int start = sz * _w + sx, goal = gz * _w + gx;
            var cost = new float[_w * _h];
            Array.Fill(cost, float.MaxValue);
            cost[start] = 0f;
            var parent = new int[_w * _h];
            Array.Fill(parent, -1);
            var closed = new bool[_w * _h];
            var open = new PriorityQueue<int, float>();
            open.Enqueue(start, 0f);
            int expanded = 0;
            float comfort = 3f;
            while (open.Count > 0)
            {
                int current = open.Dequeue();
                if (current == goal) break;
                if (closed[current]) continue;
                closed[current] = true;
                if (++expanded > 200_000) return null;
                int cx = current % _w, cz = current / _w;
                float g = cost[current];
                for (int dz = -1; dz <= 1; dz++)
                for (int dx = -1; dx <= 1; dx++)
                {
                    if (dx == 0 && dz == 0) continue;
                    int nx = cx + dx, nz = cz + dz;
                    if (!_grid.IsOpen(nx, nz)) continue;
                    if (dx != 0 && dz != 0 && (!_grid.IsOpen(cx + dx, cz) || !_grid.IsOpen(cx, cz + dz))) continue;
                    int next = nz * _w + nx;
                    if (_wild[next] || (_blocked[next] && next != goal && !_blocked[start])) continue;
                    float step = (dx != 0 && dz != 0 ? 1.41421356f : 1f) * (1f + 2f * Math.Max(0f, comfort - _room[next]) / comfort);
                    float candidate = g + step;
                    if (closed[next] || cost[next] <= candidate) continue;
                    cost[next] = candidate;
                    parent[next] = current;
                    int hx = Math.Abs(nx - gx), hz = Math.Abs(nz - gz);
                    open.Enqueue(next, candidate + Math.Max(hx, hz) + 0.41421356f * Math.Min(hx, hz));
                }
            }
            if (parent[goal] < 0 && goal != start) return null;
            var cells = new List<(float X, float Z)>();
            for (int c = goal; c != start; c = parent[c]) cells.Add(_grid.Center(c % _w, c / _w));
            cells.Reverse();
            if (cells.Count > 0) cells[^1] = (bx, bz);
            else cells.Add((bx, bz));
            // smoothing: from each corner the farthest later cell reached in a straight line no worse than the cells between
            var result = new List<(float X, float Z)>();
            (float X, float Z) anchor = (ax, az);
            int i = 0;
            while (i < cells.Count)
            {
                int furthest = i;
                float least = float.MaxValue;
                // forward until the first cell no longer seen in a straight line (cheap; the A* cells already keep a good line)
                for (int j = i; j < cells.Count; j++)
                {
                    least = Math.Min(least, Room(cells[j].X, cells[j].Z));
                    if (!Straight(anchor.X, anchor.Z, cells[j].X, cells[j].Z, Math.Min(least, comfort))) break;
                    furthest = j;
                }
                result.Add(cells[furthest]);
                anchor = cells[furthest];
                i = furthest + 1;
            }
            return result;
        }

        /// <summary>A straight leg on open ground (the grid's own line of sight), off the blocked cells, no nearer a wall than
        /// the given room (sampled every 0.25 m).</summary>
        public bool Straight(float ax, float az, float bx, float bz, float room)
        {
            if (!_grid.LineOfSight(ax, az, bx, bz)) return false;
            float length = Distance(ax, az, bx, bz);
            int samples = Math.Max(1, (int)(length / 0.25f));
            for (int k = 1; k < samples; k++)
            {
                float t = (float)k / samples, x = ax + (bx - ax) * t, z = az + (bz - az) * t;
                if (Wild(x, z) || (Blocked(x, z) && !Blocked(ax, az) && !Blocked(bx, bz))) return false;
                if (Room(x, z) < room - 1e-3f) return false;
            }
            return true;
        }
    }
}
