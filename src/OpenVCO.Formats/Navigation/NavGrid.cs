using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Numerics;
using OpenVCO.Formats;
using OpenVCO.Formats.Ini;
using OpenVCO.Formats.Models;
using OpenVCO.Formats.Scenes;

namespace OpenVCO.Formats.Navigation
{
    /// <summary>
    /// Walkability of one scene on a regular XZ grid, built from the client's own data: the scene's walk_patch GM
    /// (the surface the original client lets the player walk on; steep faces are dropped). In sea scenes the walk patch is
    /// the sailable water itself (a flat mesh at y = 0 with the islands and coasts cut out), so the same grid is the sea mask
    /// (see <see cref="IsWaterLevel"/> and <see cref="SceneNavigation"/>). Scenes without a walk patch
    /// fall back to the coarse resource/PATH/&lt;scene&gt;.path grid (framed by ini/window/map/&lt;scene&gt;.ini [Path]).
    /// Intersecting both is optional (usePathGrid): in Athens Port the PATH grid walls off the docker from the rest of the
    /// quay along straight bands that cross open walk patch, so it is not trusted by default. A* (8-neighbour, no corner cutting) plus line-of-sight smoothing gives waypoints.
    /// Immutable after building, so one instance is shared by all bots (see <see cref="NavGridCache"/>).
    /// </summary>
    public sealed class NavGrid
    {
        private readonly bool[] _open;
        /// <summary>Open cells within SeaClearance of land (sea grids; null elsewhere): avoided by route planning.</summary>
        private bool[]? _nearLand;

        private bool NearLand(int cx, int cz) => _nearLand != null && cx >= 0 && cz >= 0 && cx < Width && cz < Height && _nearLand[cz * Width + cx];

        /// <summary><see cref="LineOfSight"/> that also keeps <see cref="SeaClearance"/> off land, except within that distance of
        /// either end (a goal or start on the coast stays reachable). The same as LineOfSight on grids without clearance.</summary>
        public bool LineOfSightClear(float ax, float az, float bx, float bz)
        {
            if (_nearLand == null) return LineOfSight(ax, az, bx, bz);
            float dx = bx - ax, dz = bz - az;
            float length = (float)Math.Sqrt(dx * dx + dz * dz);
            float slack = SeaClearance + CellSize;
            float low = length > 0 ? slack / length : 1f, high = 1f - low;
            bool clear = true;
            Traverse(ax, az, bx, bz, (cx, cz, t0, t1) =>
            {
                if (!IsOpen(cx, cz) || (NearLand(cx, cz) && t1 > low && t0 < high)) clear = false;
                return clear;
            });
            return clear;
        }

        private NavGrid(int sceneId, float minX, float minZ, float cellSize, int width, int height, bool[] open, string source,
            float minHeight = 0, float maxHeight = 0)
        {
            MinHeight = minHeight;
            MaxHeight = maxHeight;
            SceneId = sceneId;
            MinX = minX;
            MinZ = minZ;
            CellSize = cellSize;
            Width = width;
            Height = height;
            _open = open;
            Source = source;
            int count = 0;
            foreach (bool cell in open) if (cell) count++;
            OpenCells = count;
        }

        public const string RoomSource = "room";

        /// <summary>The walk grid of one of our own rooms: its ground, less walls and what stands on it. Half-metre cells, so that
        /// one can pass between furniture.</summary>
        public static NavGrid FromRoom(Scenes.RoomFile room, IReadOnlyList<Scenes.RoomBlock> blocks)
        {
            const float cell = 0.5f;
            float minX = float.MaxValue, minZ = float.MaxValue, maxX = float.MinValue, maxZ = float.MinValue, minY = float.MaxValue, maxY = float.MinValue;
            foreach ((Vector3 a, Vector3 b, Vector3 c) in room.Floor)
                foreach (Vector3 p in new[] { a, b, c })
                {
                    minX = Math.Min(minX, p.X); maxX = Math.Max(maxX, p.X); minZ = Math.Min(minZ, p.Z); maxZ = Math.Max(maxZ, p.Z);
                    minY = Math.Min(minY, p.Y); maxY = Math.Max(maxY, p.Y);
                }
            minX -= 1; minZ -= 1; maxX += 1; maxZ += 1;
            int width = (int)Math.Ceiling((maxX - minX) / cell), height = (int)Math.Ceiling((maxZ - minZ) / cell);
            var open = new bool[width * height];
            for (int cz = 0; cz < height; cz++)
                for (int cx = 0; cx < width; cx++)
                {
                    float x = minX + (cx + 0.5f) * cell, z = minZ + (cz + 0.5f) * cell;
                    if (!(room.HeightAt(x, z) is float ground) || room.InWall(x, z, ground)) continue;
                    bool free = true;
                    foreach (Scenes.RoomBlock b in blocks)
                        if (b.Top > ground + Scenes.RoomFile.StepUp && b.Bottom < ground + Scenes.RoomFile.Headroom && b.Distance(x, z) < Scenes.RoomFile.Shoulder) { free = false; break; }
                    open[cz * width + cx] = free;
                }
            // an edge of more than a high step (a gallery above the floor beside it): the cells along it are closed on the high side
            const float drop = 0.65f;
            var floor = new float?[width * height];
            for (int i = 0; i < open.Length; i++) if (open[i]) floor[i] = room.HeightAt(minX + (i % width + 0.5f) * cell, minZ + (i / width + 0.5f) * cell);
            for (int cz = 1; cz < height - 1; cz++)
                for (int cx = 1; cx < width - 1; cx++)
                    if (floor[cz * width + cx] is float here)
                        for (int d = 0; d < 9; d++)
                            if (floor[(cz + d / 3 - 1) * width + cx + d % 3 - 1] is float beside && here - beside > drop) { open[cz * width + cx] = false; break; }
            return new NavGrid(room.Room, minX, minZ, cell, width, height, open, RoomSource, minY, maxY);
        }

        /// <summary>A copy of the grid with the cells closed whose middle the test names (furniture put down in a town).</summary>
        public NavGrid Without(Func<float, float, bool> closed)
        {
            var open = (bool[])_open.Clone();
            for (int cz = 0; cz < Height; cz++)
                for (int cx = 0; cx < Width; cx++)
                {
                    if (!open[cz * Width + cx]) continue;
                    (float x, float z) = Center(cx, cz);
                    if (closed(x, z)) open[cz * Width + cx] = false;
                }
            var less = new NavGrid(SceneId, MinX, MinZ, CellSize, Width, Height, open, Source, MinHeight, MaxHeight) { _nearLand = _nearLand };
            if (_ground != null)
            {
                less._ground = (bool[])_ground.Clone();
                for (int i = 0; i < _ground.Length; i++) if (_open[i] && !open[i]) less._ground[i] = false;
                less._fine = _fine!.ConvertAll(f => f.Without(this, closed));
            }
            return less;
        }

        // ---- small things on a coarse grid (camps) ----------------------------------------------------------------------

        /// <summary>Whole cells of the grid cut into cells of half a metre or less, where small things stand: a tent wall falls
        /// between the middles of 1 m cells, and big maps have cells of more than 2 m.</summary>
        private sealed class Fine
        {
            public int X, Z, W, H, K, First;
            public bool[] Open = Array.Empty<bool>();
            public int Width => W * K;
            public int Height => H * K;
            public bool Has(int cx, int cz) => cx >= X && cz >= Z && cx < X + W && cz < Z + H;
            public bool At(int fx, int fz) => fx >= 0 && fz >= 0 && fx < Width && fz < Height && Open[fz * Width + fx];
            public (int X, int Z) Cell(NavGrid g, float x, float z) => ((int)Math.Floor((x - g.MinX) / g.CellSize * K) - X * K, (int)Math.Floor((z - g.MinZ) / g.CellSize * K) - Z * K);
            public (float X, float Z) Center(NavGrid g, int fx, int fz) => (g.MinX + (X + (fx + 0.5f) / K) * g.CellSize, g.MinZ + (Z + (fz + 0.5f) / K) * g.CellSize);

            public Fine Without(NavGrid g, Func<float, float, bool> closed)
            {
                var open = (bool[])Open.Clone();
                for (int i = 0; i < open.Length; i++) if (open[i]) { (float x, float z) = Center(g, i % Width, i / Width); if (closed(x, z)) open[i] = false; }
                return new Fine { X = X, Z = Z, W = W, H = H, K = K, First = First, Open = open };
            }
        }

        private const float FineCell = 0.5f;
        private List<Fine>? _fine;
        /// <summary>With fine parts: the cells as the map has them. <see cref="IsOpen"/> then says whether one can stand in the middle.</summary>
        private bool[]? _ground;

        private Fine? FineAt(int cx, int cz)
        {
            if (_fine != null) foreach (Fine f in _fine) if (f.Has(cx, cz)) return f;
            return null;
        }

        /// <summary>A copy of the grid with small things put on it, exact to half a metre within the given circles; way finding, lines of
        /// sight and standing go by it. Cells keep their size and number.</summary>
        public NavGrid WithSmallThings(IEnumerable<(float X, float Z, float Radius)> areas, Func<float, float, bool> closed)
        {
            var open = (bool[])_open.Clone();
            var fine = new List<Fine>();
            foreach ((float x, float z, float radius) in areas)
            {
                (int x0, int z0) = Cell(x - radius, z - radius);
                (int x1, int z1) = Cell(x + radius, z + radius);
                x0 = Math.Max(0, x0); z0 = Math.Max(0, z0); x1 = Math.Min(Width - 1, x1); z1 = Math.Min(Height - 1, z1);
                if (x1 < x0 || z1 < z0) continue;
                // two that touch become one
                for (int i = fine.Count - 1; i >= 0; i--)
                {
                    Fine f = fine[i];
                    if (f.X > x1 || f.Z > z1 || f.X + f.W <= x0 || f.Z + f.H <= z0) continue;
                    x0 = Math.Min(x0, f.X); z0 = Math.Min(z0, f.Z); x1 = Math.Max(x1, f.X + f.W - 1); z1 = Math.Max(z1, f.Z + f.H - 1);
                    fine.RemoveAt(i);
                    i = fine.Count;
                }
                fine.Add(new Fine { X = x0, Z = z0, W = x1 - x0 + 1, H = z1 - z0 + 1, K = Math.Max(1, (int)Math.Ceiling(CellSize / FineCell)) });
            }
            int first = Width * Height;
            foreach (Fine f in fine)
            {
                f.First = first;
                f.Open = new bool[f.Width * f.Height];
                first += f.Open.Length;
                for (int i = 0; i < f.Open.Length; i++)
                {
                    int fx = i % f.Width, fz = i / f.Width;
                    (float x, float z) = f.Center(this, fx, fz);
                    f.Open[i] = _open[(f.Z + fz / f.K) * Width + f.X + fx / f.K] && !closed(x, z);
                }
                for (int cz = f.Z; cz < f.Z + f.H; cz++)
                    for (int cx = f.X; cx < f.X + f.W; cx++)
                    {
                        (float x, float z) = Center(cx, cz);
                        (int fx, int fz) = f.Cell(this, x, z);
                        if (!f.At(fx, fz)) open[cz * Width + cx] = false;
                    }
            }
            return new NavGrid(SceneId, MinX, MinZ, CellSize, Width, Height, open, Source, MinHeight, MaxHeight) { _nearLand = _nearLand, _ground = _open, _fine = fine };
        }

        /// <summary>The segment inside a fine part: false as soon as the visitor is done; t runs along the whole segment.</summary>
        private void TraverseFine(Fine f, float ax, float az, float bx, float bz, Func<int, int, float, bool> visit)
        {
            float cell = CellSize / f.K, minX = MinX + f.X * CellSize, minZ = MinZ + f.Z * CellSize, dx = bx - ax, dz = bz - az, from = 0, to = 1;
            bool Clip(float at, float step, float lo, float hi)
            {
                if (Math.Abs(step) < 1e-9f) return at >= lo && at <= hi;
                float t0 = (lo - at) / step, t1 = (hi - at) / step;
                from = Math.Max(from, Math.Min(t0, t1)); to = Math.Min(to, Math.Max(t0, t1));
                return from <= to;
            }
            if (!Clip(ax, dx, minX, minX + f.W * CellSize) || !Clip(az, dz, minZ, minZ + f.H * CellSize)) return;
            float start = from, share = to - from;
            Traverse(ax + dx * from, az + dz * from, ax + dx * to, az + dz * to, minX, minZ, cell,
                (fx, fz, t0, t1) => fx < 0 || fz < 0 || fx >= f.Width || fz >= f.Height || visit(fx, fz, start + share * t0));
        }

        /// <summary>A* over cells and, in the fine parts, their small cells; costs in cells. Otherwise as <see cref="FindPath"/>.</summary>
        private List<(float X, float Z)>? FindPathFine((float X, float Z) start, (float X, float Z) goal, int maxExpanded)
        {
            int cells = Width * Height;
            int Id((float X, float Z) p)
            {
                (int cx, int cz) = Cell(p.X, p.Z);
                if (!(FineAt(cx, cz) is Fine f)) return cz * Width + cx;
                (int fx, int fz) = f.Cell(this, p.X, p.Z);
                return f.First + fz * f.Width + fx;
            }
            Fine Part(int id) { foreach (Fine f in _fine!) if (id < f.First + f.Open.Length) return f; throw new InvalidOperationException(); }
            (float X, float Z) At(int id)
            {
                if (id < cells) return Center(id % Width, id / Width);
                Fine f = Part(id);
                return f.Center(this, (id - f.First) % f.Width, (id - f.First) / f.Width);
            }
            float Far((float X, float Z) a, (float X, float Z) b) => (float)Math.Sqrt((a.X - b.X) * (a.X - b.X) + (a.Z - b.Z) * (a.Z - b.Z)) / CellSize;
            bool Coarse(int cx, int cz) => cx >= 0 && cz >= 0 && cx < Width && cz < Height && _ground![cz * Width + cx] && FineAt(cx, cz) == null;
            var near = new List<int>(16);
            void Neighbours(int id)
            {
                near.Clear();
                if (id < cells)
                {
                    int cx = id % Width, cz = id / Width;
                    for (int dz = -1; dz <= 1; dz++)
                    for (int dx = -1; dx <= 1; dx++)
                    {
                        if (dx == 0 && dz == 0) continue;
                        int nx = cx + dx, nz = cz + dz;
                        if (Coarse(nx, nz)) { if (dx == 0 || dz == 0 || (Coarse(nx, cz) && Coarse(cx, nz))) near.Add(nz * Width + nx); continue; }
                        if ((dx != 0 && dz != 0) || !(FineAt(nx, nz) is Fine f)) continue;
                        // the small cells along the edge between the two
                        for (int i = 0; i < f.K; i++)
                        {
                            int fx = (nx - f.X) * f.K + (dx > 0 ? 0 : dx < 0 ? f.K - 1 : i), fz = (nz - f.Z) * f.K + (dz > 0 ? 0 : dz < 0 ? f.K - 1 : i);
                            if (f.At(fx, fz)) near.Add(f.First + fz * f.Width + fx);
                        }
                    }
                    return;
                }
                Fine own = Part(id);
                int x = (id - own.First) % own.Width, z = (id - own.First) / own.Width;
                for (int dz = -1; dz <= 1; dz++)
                for (int dx = -1; dx <= 1; dx++)
                {
                    if (dx == 0 && dz == 0) continue;
                    int nx = x + dx, nz = z + dz;
                    if (own.At(nx, nz)) { if (dx == 0 || dz == 0 || (own.At(nx, z) && own.At(x, nz))) near.Add(own.First + nz * own.Width + nx); continue; }
                    if ((dx != 0 && dz != 0) || (nx >= 0 && nz >= 0 && nx < own.Width && nz < own.Height)) continue;
                    int cx = own.X + (int)Math.Floor(nx / (float)own.K), cz = own.Z + (int)Math.Floor(nz / (float)own.K);
                    if (Coarse(cx, cz)) near.Add(cz * Width + cx);
                }
            }
            int from = Id(start), to = Id(goal);
            var cost = new Dictionary<int, float> { [from] = 0 };
            var parent = new Dictionary<int, int>();
            var done = new HashSet<int>();
            var open = new MinHeap();
            open.Push(from, Far(At(from), At(to)));
            while (open.Count > 0)
            {
                int current = open.Pop();
                if (current == to)
                {
                    var way = new List<(float X, float Z)>();
                    for (int i = current; i != from; i = parent[i]) way.Add(At(i));
                    way.Reverse();
                    return Smooth(way, start, goal);
                }
                if (!done.Add(current)) continue;
                if (done.Count > maxExpanded) return null;
                (float X, float Z) here = At(current);
                Neighbours(current);
                foreach (int next in near)
                {
                    if (done.Contains(next)) continue;
                    (float X, float Z) there = At(next);
                    float candidate = cost[current] + Far(here, there);
                    if (cost.TryGetValue(next, out float known) && known <= candidate) continue;
                    cost[next] = candidate;
                    parent[next] = current;
                    open.Push(next, candidate + Far(there, At(to)));
                }
            }
            return null;
        }

        public int SceneId { get; }
        public float MinX { get; }
        public float MinZ { get; }
        public float CellSize { get; }
        public int Width { get; }
        public int Height { get; }
        public int OpenCells { get; }

        /// <summary>"walk_patch+path", "walk_patch", "walk_patch+terrain" (sea) or "path".</summary>
        public string Source { get; }

        /// <summary>Lowest and highest walk patch vertex (0 for a PATH-only grid).</summary>
        public float MinHeight { get; }
        public float MaxHeight { get; }

        /// <summary>True when the grid comes from a walk patch that lies flat at sea level: the water of a sea scene.</summary>
        public bool IsWaterLevel => Source.StartsWith("walk_patch", StringComparison.Ordinal) && MinHeight > -0.6f && MaxHeight < 0.6f;

        public bool IsOpen(int cx, int cz) => cx >= 0 && cz >= 0 && cx < Width && cz < Height && _open[cz * Width + cx];

        public (int X, int Z) Cell(float x, float z) => ((int)Math.Floor((x - MinX) / CellSize), (int)Math.Floor((z - MinZ) / CellSize));

        public (float X, float Z) Center(int cx, int cz) => (MinX + (cx + 0.5f) * CellSize, MinZ + (cz + 0.5f) * CellSize);

        public bool IsWalkable(float x, float z)
        {
            (int cx, int cz) = Cell(x, z);
            if (!(FineAt(cx, cz) is Fine f)) return IsOpen(cx, cz);
            (int fx, int fz) = f.Cell(this, x, z);
            return f.At(fx, fz);
        }

        /// <summary>Nearest open cell centre within maxCells rings (or null).</summary>
        public (float X, float Z)? NearestWalkable(float x, float z, int maxCells = 12)
        {
            (int cx, int cz) = Cell(x, z);
            if (FineAt(cx, cz) is Fine f)
            {
                (int fx, int fz) = f.Cell(this, x, z);
                if (f.At(fx, fz)) return (x, z);
                (float X, float Z)? small = null;
                float least = (float)maxCells * maxCells * CellSize * CellSize;
                for (int i = 0; i < f.Open.Length; i++)
                {
                    if (!f.Open[i]) continue;
                    (float px, float pz) = f.Center(this, i % f.Width, i / f.Width);
                    float d = (px - x) * (px - x) + (pz - z) * (pz - z);
                    if (d < least) { least = d; small = (px, pz); }
                }
                if (small != null) return small;
            }
            else if (IsOpen(cx, cz)) return (x, z);
            for (int ring = 1; ring <= maxCells; ring++)
            {
                float best = float.MaxValue;
                (float X, float Z)? found = null;
                for (int dz = -ring; dz <= ring; dz++)
                for (int dx = -ring; dx <= ring; dx++)
                {
                    if (Math.Abs(dx) != ring && Math.Abs(dz) != ring) continue;
                    if (!IsOpen(cx + dx, cz + dz)) continue;
                    (float px, float pz) = Center(cx + dx, cz + dz);
                    float d = (px - x) * (px - x) + (pz - z) * (pz - z);
                    if (d < best)
                    {
                        best = d;
                        found = (px, pz);
                    }
                }
                if (found != null) return found;
            }
            return null;
        }

        /// <summary>True when the straight segment stays on open cells: every cell it passes through, however briefly, is
        /// open (a supercover walk of the grid, so no corner of a closed cell is cut, as sampling would).</summary>
        public bool LineOfSight(float ax, float az, float bx, float bz)
        {
            bool clear = true;
            Traverse(ax, az, bx, bz, (cx, cz, t0, t1) => clear = FineAt(cx, cz) != null || IsOpen(cx, cz));
            if (clear && _fine != null)
                foreach (Fine f in _fine)
                    if (clear) TraverseFine(f, ax, az, bx, bz, (fx, fz, t) => clear = f.At(fx, fz));
            return clear;
        }

        /// <summary>
        /// The furthest point of the straight segment a -&gt; b that is reached without entering a closed cell: b itself
        /// when the whole segment is open, a when a is already blocked.
        /// </summary>
        public (float X, float Z) ClipToOpen(float ax, float az, float bx, float bz)
        {
            float stop = 1f;
            bool blocked = false;
            Traverse(ax, az, bx, bz, (cx, cz, t0, t1) =>
            {
                if (FineAt(cx, cz) != null || IsOpen(cx, cz)) return true;
                blocked = true;
                stop = t0;
                return false;
            });
            if (_fine != null)
                foreach (Fine f in _fine)
                    TraverseFine(f, ax, az, bx, bz, (fx, fz, t) =>
                    {
                        if (f.At(fx, fz)) return true;
                        blocked = true;
                        stop = Math.Min(stop, t);
                        return false;
                    });
            if (!blocked) return (bx, bz);
            float dx = bx - ax, dz = bz - az;
            float length = (float)Math.Sqrt(dx * dx + dz * dz);
            // stop just short of the closed cell's edge
            float t = length > 0 ? Math.Max(0f, stop - Math.Min(0.05f, CellSize * 0.01f) / length) : 0f;
            (float X, float Z) end = (ax + dx * t, az + dz * t);
            return IsWalkable(end.X, end.Z) ? end : (ax, az);
        }

        /// <summary>
        /// Walks every cell the segment a -&gt; b touches, in order, with the segment parameters (0..1) where it enters
        /// and leaves the cell; stops when the visitor returns false. Where the segment passes exactly through a cell corner
        /// both cells beside the corner are visited as well (conservative).
        /// </summary>
        private void Traverse(float ax, float az, float bx, float bz, Func<int, int, float, float, bool> visit)
            => Traverse(ax, az, bx, bz, MinX, MinZ, CellSize, visit);

        private static void Traverse(float ax, float az, float bx, float bz, float minX, float minZ, float cell, Func<int, int, float, float, bool> visit)
        {
            double x0 = (ax - minX) / cell, z0 = (az - minZ) / cell;
            double x1 = (bx - minX) / cell, z1 = (bz - minZ) / cell;
            int cx = (int)Math.Floor(x0), cz = (int)Math.Floor(z0);
            int ex = (int)Math.Floor(x1), ez = (int)Math.Floor(z1);
            double dx = x1 - x0, dz = z1 - z0;
            int stepX = dx > 0 ? 1 : dx < 0 ? -1 : 0, stepZ = dz > 0 ? 1 : dz < 0 ? -1 : 0;
            double tDeltaX = stepX != 0 ? Math.Abs(1.0 / dx) : double.PositiveInfinity;
            double tDeltaZ = stepZ != 0 ? Math.Abs(1.0 / dz) : double.PositiveInfinity;
            double tMaxX = stepX > 0 ? (cx + 1 - x0) / dx : stepX < 0 ? (x0 - cx) / -dx : double.PositiveInfinity;
            double tMaxZ = stepZ > 0 ? (cz + 1 - z0) / dz : stepZ < 0 ? (z0 - cz) / -dz : double.PositiveInfinity;
            double t = 0;
            int guard = Math.Abs(ex - cx) + Math.Abs(ez - cz) + 4;
            while (true)
            {
                double next = Math.Min(Math.Min(tMaxX, tMaxZ), 1.0);
                if (!visit(cx, cz, (float)t, (float)next)) return;
                if ((cx == ex && cz == ez) || next >= 1.0 || --guard < 0) return;
                t = next;
                if (Math.Abs(tMaxX - tMaxZ) < 1e-9)
                {
                    // through a corner: the two cells beside it are touched too
                    if (!visit(cx + stepX, cz, (float)t, (float)t)) return;
                    if (!visit(cx, cz + stepZ, (float)t, (float)t)) return;
                    cx += stepX; cz += stepZ;
                    tMaxX += tDeltaX; tMaxZ += tDeltaZ;
                    guard--;
                }
                else if (tMaxX < tMaxZ)
                {
                    cx += stepX;
                    tMaxX += tDeltaX;
                }
                else
                {
                    cz += stepZ;
                    tMaxZ += tDeltaZ;
                }
            }
        }

        /// <summary>
        /// Waypoints from start to target (start excluded, target included, possibly snapped to the nearest open cell within
        /// goalSnapCells rings), or null when no path exists within the search budget.
        /// </summary>
        public List<(float X, float Z)>? FindPath(float sx, float sz, float tx, float tz, int maxExpanded = 250000, int goalSnapCells = 16)
        {
            (float X, float Z)? start = NearestWalkable(sx, sz, 8);
            (float X, float Z)? goal = NearestWalkable(tx, tz, goalSnapCells);
            if (start == null || goal == null) return null;
            if (LineOfSightClear(start.Value.X, start.Value.Z, goal.Value.X, goal.Value.Z))
                return new List<(float, float)> { goal.Value };
            if (_fine != null) return FindPathFine(start.Value, goal.Value, maxExpanded);

            (int scx, int scz) = Cell(start.Value.X, start.Value.Z);
            (int gcx, int gcz) = Cell(goal.Value.X, goal.Value.Z);
            int startIndex = scz * Width + scx, goalIndex = gcz * Width + gcx;
            var cost = new Dictionary<int, float> { [startIndex] = 0 };
            var parent = new Dictionary<int, int>();
            var closed = new HashSet<int>();
            var open = new MinHeap();
            open.Push(startIndex, Heuristic(scx, scz, gcx, gcz));
            int expanded = 0;
            while (open.Count > 0)
            {
                int current = open.Pop();
                if (current == goalIndex) return Smooth(Reconstruct(parent, current, startIndex), start.Value, goal.Value);
                if (!closed.Add(current)) continue;
                if (++expanded > maxExpanded) return null;
                int cx = current % Width, cz = current / Width;
                float g = cost[current];
                for (int dz = -1; dz <= 1; dz++)
                for (int dx = -1; dx <= 1; dx++)
                {
                    if (dx == 0 && dz == 0) continue;
                    int nx = cx + dx, nz = cz + dz;
                    if (!IsOpen(nx, nz)) continue;
                    if (dx != 0 && dz != 0 && (!IsOpen(cx + dx, cz) || !IsOpen(cx, cz + dz))) continue;
                    int next = nz * Width + nx;
                    if (closed.Contains(next)) continue;
                    float step = dx != 0 && dz != 0 ? 1.41421356f : 1f;
                    if (NearLand(nx, nz)) step *= 6f; // keep off the rocks where the water allows
                    float candidate = g + step;
                    if (cost.TryGetValue(next, out float known) && known <= candidate) continue;
                    cost[next] = candidate;
                    parent[next] = current;
                    open.Push(next, candidate + Heuristic(nx, nz, gcx, gcz));
                }
            }
            return null;
        }

        private static float Heuristic(int ax, int az, int bx, int bz)
        {
            int dx = Math.Abs(ax - bx), dz = Math.Abs(az - bz);
            return Math.Max(dx, dz) + 0.41421356f * Math.Min(dx, dz);
        }

        private List<(float X, float Z)> Reconstruct(Dictionary<int, int> parent, int current, int start)
        {
            var cells = new List<(float, float)>();
            while (current != start)
            {
                cells.Add(Center(current % Width, current / Width));
                current = parent[current];
            }
            cells.Reverse();
            return cells;
        }

        private List<(float X, float Z)> Smooth(List<(float X, float Z)> cells, (float X, float Z) start, (float X, float Z) goal)
        {
            if (cells.Count > 0) cells[cells.Count - 1] = goal;
            var result = new List<(float, float)>();
            (float X, float Z) anchor = start;
            int i = 0;
            while (i < cells.Count)
            {
                int furthest = i;
                for (int j = cells.Count - 1; j > i; j--)
                {
                    if (LineOfSightClear(anchor.X, anchor.Z, cells[j].X, cells[j].Z))
                    {
                        furthest = j;
                        break;
                    }
                }
                result.Add(cells[furthest]);
                anchor = cells[furthest];
                i = furthest + 1;
            }
            return result;
        }

        // ---- building ---------------------------------------------------------------------------------------------------

        /// <summary>Builds the grid of a scene, or null when the install has neither a walk patch nor a PATH grid for it.</summary>
        public static NavGrid? Build(ResourceLocator locator, int sceneId, float cellSize = 1f, bool usePathGrid = false, float minNormalY = 0.45f)
        {
            List<(Vector2 A, Vector2 B, Vector2 C)> triangles = WalkTriangles(locator, sceneId, minNormalY, out float minY, out float maxY);
            (PathGrid Grid, float MinX, float MinZ, float CellX, float CellZ)? path = usePathGrid || triangles.Count == 0 ? LoadPath(locator, sceneId) : null;

            if (triangles.Count == 0)
            {
                if (path == null) return null;
                var p = path.Value;
                var cells = new bool[p.Grid.Columns * p.Grid.Rows];
                for (int r = 0; r < p.Grid.Rows; r++)
                for (int c = 0; c < p.Grid.Columns; c++)
                    cells[(p.Grid.Rows - 1 - r) * p.Grid.Columns + c] = p.Grid.IsOpen(c, r);
                return new NavGrid(sceneId, p.MinX, p.MinZ, p.CellX, p.Grid.Columns, p.Grid.Rows, cells, "path");
            }

            float minX = float.MaxValue, minZ = float.MaxValue, maxX = float.MinValue, maxZ = float.MinValue;
            foreach ((Vector2 a, Vector2 b, Vector2 c) in triangles)
            {
                minX = Math.Min(minX, Math.Min(a.X, Math.Min(b.X, c.X)));
                maxX = Math.Max(maxX, Math.Max(a.X, Math.Max(b.X, c.X)));
                minZ = Math.Min(minZ, Math.Min(a.Y, Math.Min(b.Y, c.Y)));
                maxZ = Math.Max(maxZ, Math.Max(a.Y, Math.Max(b.Y, c.Y)));
            }
            minX -= 2; minZ -= 2; maxX += 2; maxZ += 2;
            float extent = Math.Max(maxX - minX, maxZ - minZ);
            // The narrow river mouths at Hamburg and Suez need finer cells than the open sea.
            float maxDimension = sceneId is 1000001 or 1000003 ? 2048f : 1024f;
            cellSize = Math.Max(cellSize, extent / maxDimension);
            int width = Math.Max(1, (int)Math.Ceiling((maxX - minX) / cellSize));
            int height = Math.Max(1, (int)Math.Ceiling((maxZ - minZ) / cellSize));
            var open = new bool[width * height];
            foreach ((Vector2 a, Vector2 b, Vector2 c) in triangles) Rasterize(open, width, height, minX, minZ, cellSize, a, b, c);
            // On land, a path, ledge or stair narrower than a cell, or two parts of the walk patch that meet only at a corner
            // (the tip of one triangle on the tip of the next), miss every cell centre: the walk patch falls apart at 1 m cells
            // (Reykjavik Suburb: the way down to the southern shore meets the rest at one corner; nobody could walk there, nor
            // reach its 39 monsters). Such gaps are bridged: the cells along the long edge of each thin triangle and from each
            // triangle corner in toward its middle are opened where they join two parts that were apart, and nowhere else.
            if (!(minY > -0.6f && maxY < 0.6f)) BridgeGaps(open, width, height, minX, minZ, cellSize, triangles);

            string source = "walk_patch";
            if (path != null)
            {
                // The PATH grid's orientation is not stored with it; take the reading that agrees best with the walk patch
                // and only use it when it keeps nearly all of the patch (a mismatch would wall areas off).
                bool[]? best = null;
                int bestKept = -1, before = 0;
                foreach (bool open1 in open) if (open1) before++;
                for (int variant = 0; variant < 4; variant++)
                {
                    bool[] merged = Intersect(open, width, minX, minZ, cellSize, path.Value, flipRows: variant % 2 == 0, transpose: variant >= 2, out int kept);
                    if (kept > bestKept)
                    {
                        bestKept = kept;
                        best = merged;
                    }
                }
                if (best != null && bestKept >= before * 0.85)
                {
                    open = best;
                    source = "walk_patch+path";
                }
            }
            // A sea-level walk patch is the water of a sea scene, but it only approximates the coast (34 triangles around
            // the whole Greek coast in Athens Offshore) and does not cut out small islands and rocks at all, which ships
            // would sail through. So the visible scene geometry rising above the waterline is cut out as well.
            if (minY > -0.6f && maxY < 0.6f)
            {
                if (CutTerrain(locator, sceneId, open, width, height, minX, minZ, cellSize) > 0) source = "walk_patch+terrain";
            }
            var built = new NavGrid(sceneId, minX, minZ, cellSize, width, height, open, source, minY, maxY);
            // a ship is not a point: routes keep SeaClearance metres off every rock, pier and coast where they can (hulls of
            // 4-12 m beam were drawn through low rocks; Unity report), while moves stay valid up to the water's edge so the
            // port marks and exits on the coast are still reached (soft clearance: planning only)
            if (built.IsWaterLevel && sceneId / 1000 != 1000)
            {
                var near = (bool[])open.Clone();
                Dilate(near, width, height, (int)Math.Ceiling(SeaClearance / cellSize));
                built._nearLand = new bool[open.Length];
                for (int i = 0; i < open.Length; i++) built._nearLand[i] = open[i] && !near[i];
            }
            return built;
        }

        /// <summary>Height above which visible scene geometry counts as land at sea (the water is at y = 0).</summary>
        public const float LandAboveWater = 0.2f;

        /// <summary>Metres sea routes keep off land and rocks (half the beam of the common hulls).</summary>
        public const float SeaClearance = 3f;

        /// <summary>Closes every open cell within &lt;paramref name="cells"/&gt; cells of a closed one (square neighbourhood).</summary>
        private static void Dilate(bool[] open, int width, int height, int cells)
        {
            if (cells <= 0) return;
            var src = (bool[])open.Clone();
            for (int z = 0; z < height; z++)
            for (int x = 0; x < width; x++)
            {
                if (!src[z * width + x]) continue;
                bool near = false;
                for (int dz = -cells; dz <= cells && !near; dz++)
                for (int dx = -cells; dx <= cells && !near; dx++)
                {
                    int nx = x + dx, nz = z + dz;
                    if (nx < 0 || nz < 0 || nx >= width || nz >= height) continue;
                    if (!src[nz * width + nx]) near = true;
                }
                if (near) open[z * width + x] = false;
            }
        }

        /// <summary>The cells of a sea grid that lie under scene geometry above the waterline (rocks, piers, coast), on the
        /// grid's own frame: true = land. For checks of the clearance kept by the routes.</summary>
        public static bool[] TerrainCells(ResourceLocator locator, NavGrid grid)
        {
            var open = new bool[grid.Width * grid.Height];
            for (int i = 0; i < open.Length; i++) open[i] = true;
            CutTerrain(locator, grid.SceneId, open, grid.Width, grid.Height, grid.MinX, grid.MinZ, grid.CellSize);
            var land = new bool[open.Length];
            for (int i = 0; i < open.Length; i++) land[i] = !open[i];
            return land;
        }

        /// <summary>The triangles of the visible scene geometry that rise above <see cref="LandAboveWater"/> (terrain, trees,
        /// rocks, piers; helper, camera-patch and water models skipped), world frame. At sea this is the land.</summary>
        public static List<(Vector3 A, Vector3 B, Vector3 C)> LandTriangles(ResourceLocator locator, int sceneId)
        {
            if (Scenes.Rooms.Get(sceneId) is Scenes.RoomFile room) return new List<(Vector3 A, Vector3 B, Vector3 C)>(room.Floor);
            var result = new List<(Vector3, Vector3, Vector3)>();
            string? sceneFile = locator.FindScene(sceneId);
            if (sceneFile == null) return result;
            try
            {
                foreach (SceneModelEntry entry in SceneDefinition.Load(sceneFile).Models)
                {
                    if (!entry.Visible || entry.IsCameraPatch) continue;
                    string technique = (entry.Technique ?? "").ToLowerInvariant();
                    if (technique.Contains("water") || technique.Contains("sea")) continue;
                    (string Path, string Folder)? found = locator.FindSceneModel(entry);
                    if (found == null) continue;
                    GmModel model;
                    try { model = GmModel.Load(found.Value.Path); }
                    catch (FormatException) { continue; }
                    foreach (GmObject obj in model.Objects)
                    {
                        if (obj.BufferIndex < 0 || obj.BufferIndex >= model.Buffers.Length) continue;
                        Vector3[] positions = model.Buffers[obj.BufferIndex].Positions;
                        foreach ((int ia, int ib, int ic) in model.ObjectTriangles(obj))
                        {
                            if (ia >= positions.Length || ib >= positions.Length || ic >= positions.Length) continue;
                            Vector3 a = positions[ia], b = positions[ib], c = positions[ic];
                            if (Math.Max(a.Y, Math.Max(b.Y, c.Y)) <= LandAboveWater) continue;
                            result.Add((a, b, c));
                        }
                    }
                }
            }
            catch (Exception exception) when (exception is System.IO.IOException || exception is FormatException || exception is UnauthorizedAccessException)
            {
            }
            return result;
        }

        /// <summary>Closes every open cell whose centre lies under visible scene geometry higher than
        /// <see cref="LandAboveWater"/> (see <see cref="LandTriangles"/>). Returns the cells closed.</summary>
        private static int CutTerrain(ResourceLocator locator, int sceneId, bool[] open, int width, int height, float minX, float minZ, float cell)
        {
            int closed = 0;
            foreach ((Vector3 a, Vector3 b, Vector3 c) in LandTriangles(locator, sceneId))
            {
                closed += CloseUnder(open, width, height, minX, minZ, cell, a, b, c);
                // small rocks may cover no cell centre: their raised vertices close their own cells
                foreach (Vector3 v in new[] { a, b, c })
                {
                    if (v.Y <= LandAboveWater) continue;
                    int vx = (int)Math.Floor((v.X - minX) / cell), vz = (int)Math.Floor((v.Z - minZ) / cell);
                    if (vx < 0 || vz < 0 || vx >= width || vz >= height || !open[vz * width + vx]) continue;
                    open[vz * width + vx] = false;
                    closed++;
                }
            }
            return closed;
        }

        /// <summary>Closes every open cell that any part of the triangle above &lt;see cref="LandAboveWater"/&gt; overlaps, however
        /// little (an open cell then holds no land at all: testing the cell centres only left cells open that were half beach,
        /// and ships were drawn over the beach of Athens Offshore). Returns the cells closed.</summary>
        private static int CloseUnder(bool[] open, int width, int height, float minX, float minZ, float cell, Vector3 a, Vector3 b, Vector3 c)
        {
            List<Vector2> polygon = AboveWater(a, b, c);
            if (polygon.Count < 3) return 0;
            float pMinX = float.MaxValue, pMaxX = float.MinValue, pMinZ = float.MaxValue, pMaxZ = float.MinValue;
            foreach (Vector2 p in polygon)
            {
                pMinX = Math.Min(pMinX, p.X); pMaxX = Math.Max(pMaxX, p.X);
                pMinZ = Math.Min(pMinZ, p.Y); pMaxZ = Math.Max(pMaxZ, p.Y);
            }
            int x0 = Math.Max(0, (int)Math.Floor((pMinX - minX) / cell));
            int x1 = Math.Min(width - 1, (int)Math.Floor((pMaxX - minX) / cell));
            int z0 = Math.Max(0, (int)Math.Floor((pMinZ - minZ) / cell));
            int z1 = Math.Min(height - 1, (int)Math.Floor((pMaxZ - minZ) / cell));
            int closed = 0;
            for (int z = z0; z <= z1; z++)
            for (int x = x0; x <= x1; x++)
            {
                int index = z * width + x;
                if (!open[index]) continue;
                float cx0 = minX + x * cell, cz0 = minZ + z * cell;
                if (!Overlaps(polygon, cx0, cz0, cx0 + cell, cz0 + cell)) continue;
                open[index] = false;
                closed++;
            }
            return closed;
        }

        /// <summary>The part of the triangle higher than &lt;see cref="LandAboveWater"/&gt;, projected on XZ (a convex polygon of
        /// 0, 3 or 4 corners).</summary>
        private static List<Vector2> AboveWater(Vector3 a, Vector3 b, Vector3 c)
        {
            var result = new List<Vector2>(4);
            Vector3[] corners = { a, b, c };
            for (int i = 0; i < 3; i++)
            {
                Vector3 p = corners[i], q = corners[(i + 1) % 3];
                bool pIn = p.Y > LandAboveWater, qIn = q.Y > LandAboveWater;
                if (pIn) result.Add(new Vector2(p.X, p.Z));
                if (pIn != qIn)
                {
                    float t = (LandAboveWater - p.Y) / (q.Y - p.Y);
                    result.Add(new Vector2(p.X + (q.X - p.X) * t, p.Z + (q.Z - p.Z) * t));
                }
            }
            return result;
        }

        /// <summary>True when the convex polygon and the rectangle overlap or touch (separating axis test).</summary>
        private static bool Overlaps(List<Vector2> polygon, float rMinX, float rMinZ, float rMaxX, float rMaxZ)
        {
            const float Epsilon = 1e-4f;
            float pMinX = float.MaxValue, pMaxX = float.MinValue, pMinZ = float.MaxValue, pMaxZ = float.MinValue;
            foreach (Vector2 p in polygon)
            {
                pMinX = Math.Min(pMinX, p.X); pMaxX = Math.Max(pMaxX, p.X);
                pMinZ = Math.Min(pMinZ, p.Y); pMaxZ = Math.Max(pMaxZ, p.Y);
            }
            if (pMaxX < rMinX - Epsilon || pMinX > rMaxX + Epsilon || pMaxZ < rMinZ - Epsilon || pMinZ > rMaxZ + Epsilon) return false;
            Vector2[] rect = { new Vector2(rMinX, rMinZ), new Vector2(rMaxX, rMinZ), new Vector2(rMaxX, rMaxZ), new Vector2(rMinX, rMaxZ) };
            for (int i = 0; i < polygon.Count; i++)
            {
                Vector2 p = polygon[i], q = polygon[(i + 1) % polygon.Count];
                var axis = new Vector2(-(q.Y - p.Y), q.X - p.X);
                if (axis.LengthSquared() < 1e-12f) continue;
                float polyMin = float.MaxValue, polyMax = float.MinValue, rectMin = float.MaxValue, rectMax = float.MinValue;
                foreach (Vector2 v in polygon)
                {
                    float d = Vector2.Dot(axis, v);
                    polyMin = Math.Min(polyMin, d); polyMax = Math.Max(polyMax, d);
                }
                foreach (Vector2 v in rect)
                {
                    float d = Vector2.Dot(axis, v);
                    rectMin = Math.Min(rectMin, d); rectMax = Math.Max(rectMax, d);
                }
                float slack = Epsilon * axis.Length();
                if (polyMax < rectMin - slack || rectMax < polyMin - slack) return false;
            }
            return true;
        }

        private static bool[] Intersect(bool[] open, int width, float minX, float minZ, float cellSize,
            (PathGrid Grid, float MinX, float MinZ, float CellX, float CellZ) p, bool flipRows, bool transpose, out int kept)
        {
            var merged = (bool[])open.Clone();
            kept = 0;
            for (int i = 0; i < merged.Length; i++)
            {
                if (!merged[i]) continue;
                float x = minX + (i % width + 0.5f) * cellSize, z = minZ + (i / width + 0.5f) * cellSize;
                int u = (int)Math.Floor((x - p.MinX) / p.CellX);
                int v = (int)Math.Floor((z - p.MinZ) / p.CellZ);
                if (flipRows) v = p.Grid.Rows - 1 - v;
                int column = transpose ? v : u, row = transpose ? u : v;
                bool inside = column >= 0 && row >= 0 && column < p.Grid.Columns && row < p.Grid.Rows;
                if (inside && !p.Grid.IsOpen(column, row)) merged[i] = false;
                if (merged[i]) kept++;
            }
            return merged;
        }

        private static void Rasterize(bool[] open, int width, int height, float minX, float minZ, float cell, Vector2 a, Vector2 b, Vector2 c)
        {
            int x0 = Math.Max(0, (int)Math.Floor((Math.Min(a.X, Math.Min(b.X, c.X)) - minX) / cell));
            int x1 = Math.Min(width - 1, (int)Math.Floor((Math.Max(a.X, Math.Max(b.X, c.X)) - minX) / cell));
            int z0 = Math.Max(0, (int)Math.Floor((Math.Min(a.Y, Math.Min(b.Y, c.Y)) - minZ) / cell));
            int z1 = Math.Min(height - 1, (int)Math.Floor((Math.Max(a.Y, Math.Max(b.Y, c.Y)) - minZ) / cell));
            bool any = false;
            for (int z = z0; z <= z1; z++)
            for (int x = x0; x <= x1; x++)
            {
                var p = new Vector2(minX + (x + 0.5f) * cell, minZ + (z + 0.5f) * cell);
                if (!Inside(p, a, b, c)) continue;
                open[z * width + x] = true;
                any = true;
            }
            if (any) return;
            Vector2 centroid = (a + b + c) / 3f;
            int cx = (int)Math.Floor((centroid.X - minX) / cell), cz = (int)Math.Floor((centroid.Y - minZ) / cell);
            if (cx >= 0 && cz >= 0 && cx < width && cz < height) open[cz * width + cx] = true;
        }

        /// <summary>Opens the cells of thin strips and triangle corners (<see cref="OpenThinStrip"/>, <see cref="OpenCorners"/>)
        /// that join parts of the open grid which were not connected (8 neighbours, no corner cutting).</summary>
        private static void BridgeGaps(bool[] open, int width, int height, float minX, float minZ, float cell, List<(Vector2 A, Vector2 B, Vector2 C)> triangles)
        {
            var extra = (bool[])open.Clone();
            foreach ((Vector2 a, Vector2 b, Vector2 c) in triangles)
            {
                OpenThinStrip(extra, width, height, minX, minZ, cell, a, b, c);
                OpenCorners(extra, width, height, minX, minZ, cell, a, b, c);
            }
            int[] part = Parts(open, width, height);
            var seen = new bool[open.Length];
            var cluster = new List<int>();
            var touched = new HashSet<int>();
            var stack = new Stack<int>();
            for (int start = 0; start < open.Length; start++)
            {
                if (!extra[start] || open[start] || seen[start]) continue;
                cluster.Clear();
                touched.Clear();
                seen[start] = true;
                stack.Push(start);
                while (stack.Count > 0)
                {
                    int i = stack.Pop();
                    cluster.Add(i);
                    int x = i % width, z = i / width;
                    for (int dz = -1; dz <= 1; dz++)
                    for (int dx = -1; dx <= 1; dx++)
                    {
                        if (dx == 0 && dz == 0) continue;
                        int nx = x + dx, nz = z + dz;
                        if (nx < 0 || nz < 0 || nx >= width || nz >= height) continue;
                        int n = nz * width + nx;
                        if (open[n]) { if (dx == 0 || dz == 0) touched.Add(part[n]); continue; }
                        if (!extra[n] || seen[n]) continue;
                        seen[n] = true;
                        stack.Push(n);
                    }
                }
                if (touched.Count >= 2) foreach (int i in cluster) open[i] = true;
            }
        }

        /// <summary>Labels of the connected parts of an open mask (8 neighbours, no corner cutting; 0 = closed).</summary>
        private static int[] Parts(bool[] open, int width, int height)
        {
            var label = new int[open.Length];
            var stack = new Stack<int>();
            int next = 0;
            for (int start = 0; start < open.Length; start++)
            {
                if (!open[start] || label[start] != 0) continue;
                label[start] = ++next;
                stack.Push(start);
                while (stack.Count > 0)
                {
                    int i = stack.Pop();
                    int x = i % width, z = i / width;
                    for (int dz = -1; dz <= 1; dz++)
                    for (int dx = -1; dx <= 1; dx++)
                    {
                        if (dx == 0 && dz == 0) continue;
                        int nx = x + dx, nz = z + dz;
                        if (nx < 0 || nz < 0 || nx >= width || nz >= height) continue;
                        int n = nz * width + nx;
                        if (!open[n] || label[n] != 0) continue;
                        if (dx != 0 && dz != 0 && (!open[z * width + nx] || !open[nz * width + x])) continue;
                        label[n] = next;
                        stack.Push(n);
                    }
                }
            }
            return label;
        }

        /// <summary>Opens the cells along the longest edge of a triangle narrower than a cell (its height over that edge).</summary>
        private static void OpenThinStrip(bool[] open, int width, int height, float minX, float minZ, float cell, Vector2 a, Vector2 b, Vector2 c)
        {
            Vector2 p = a, q = b;
            float longest = Vector2.Distance(a, b);
            if (Vector2.Distance(b, c) > longest) { p = b; q = c; longest = Vector2.Distance(b, c); }
            if (Vector2.Distance(c, a) > longest) { p = c; q = a; longest = Vector2.Distance(c, a); }
            if (longest < 1e-4f) return;
            float area2 = Math.Abs((b.X - a.X) * (c.Y - a.Y) - (c.X - a.X) * (b.Y - a.Y));
            if (area2 / longest >= cell) return;
            int steps = (int)Math.Ceiling(longest / (cell * 0.25f));
            for (int i = 0; i <= steps; i++)
            {
                Vector2 s = Vector2.Lerp(p, q, i / (float)steps);
                int x = (int)Math.Floor((s.X - minX) / cell), z = (int)Math.Floor((s.Y - minZ) / cell);
                if (x >= 0 && z >= 0 && x < width && z < height) open[z * width + x] = true;
            }
        }

        /// <summary>Opens the cells on the way from each corner of a triangle toward its centroid, up to 1.5 cells in (inside
        /// the triangle), so triangles that meet at a corner share an open cell.</summary>
        private static void OpenCorners(bool[] open, int width, int height, float minX, float minZ, float cell, Vector2 a, Vector2 b, Vector2 c)
        {
            Vector2 centroid = (a + b + c) / 3f;
            foreach (Vector2 corner in new[] { a, b, c })
            {
                float length = Vector2.Distance(corner, centroid);
                if (length < 1e-4f) continue;
                float reach = Math.Min(length, 1.5f * cell);
                int steps = (int)Math.Ceiling(reach / (cell * 0.1f));
                for (int i = 0; i <= steps; i++)
                {
                    Vector2 s = corner + (centroid - corner) * (reach / length * i / steps);
                    int x = (int)Math.Floor((s.X - minX) / cell), z = (int)Math.Floor((s.Y - minZ) / cell);
                    if (x >= 0 && z >= 0 && x < width && z < height) open[z * width + x] = true;
                }
            }
        }

        private static bool Inside(Vector2 p, Vector2 a, Vector2 b, Vector2 c)
        {
            float d1 = Cross(p, a, b), d2 = Cross(p, b, c), d3 = Cross(p, c, a);
            bool negative = d1 < 0 || d2 < 0 || d3 < 0;
            bool positive = d1 > 0 || d2 > 0 || d3 > 0;
            return !(negative && positive);
        }

        private static float Cross(Vector2 p, Vector2 a, Vector2 b) => (p.X - b.X) * (a.Y - b.Y) - (a.X - b.X) * (p.Y - b.Y);

        /// <summary>The faces of the walk patch, for the height of the ground at a point (camps).</summary>
        public static List<(Vector3 A, Vector3 B, Vector3 C)> WalkSurface(ResourceLocator locator, int sceneId)
        {
            var result = new List<(Vector3, Vector3, Vector3)>();
            string? file = locator.FindScene(sceneId);
            SceneModelEntry? patch = file == null ? null : SceneDefinition.Load(file).WalkPatch;
            if (patch == null || locator.FindSceneModel(patch) is not (string, string) found) return result;
            GmModel model = GmModel.Load(found.Item1);
            foreach (GmObject obj in model.Objects)
            {
                if (obj.BufferIndex < 0 || obj.BufferIndex >= model.Buffers.Length) continue;
                Vector3[] at = model.Buffers[obj.BufferIndex].Positions;
                foreach ((int a, int b, int c) in model.ObjectTriangles(obj)) if (a < at.Length && b < at.Length && c < at.Length) result.Add((at[a], at[b], at[c]));
            }
            return result;
        }

        private static List<(Vector2, Vector2, Vector2)> WalkTriangles(ResourceLocator locator, int sceneId, float minNormalY, out float minY, out float maxY)
        {
            minY = float.MaxValue;
            maxY = float.MinValue;
            var result = new List<(Vector2, Vector2, Vector2)>();
            string? sceneFile = locator.FindScene(sceneId);
            if (sceneFile == null) return result;
            try
            {
                SceneModelEntry? patch = SceneDefinition.Load(sceneFile).WalkPatch;
                if (patch == null) return result;
                (string Path, string Folder)? found = locator.FindSceneModel(patch);
                if (found == null) return result;
                GmModel model = GmModel.Load(found.Value.Path);
                foreach (GmObject obj in model.Objects)
                {
                    if (obj.BufferIndex < 0 || obj.BufferIndex >= model.Buffers.Length) continue;
                    Vector3[] positions = model.Buffers[obj.BufferIndex].Positions;
                    foreach ((int ia, int ib, int ic) in model.ObjectTriangles(obj))
                    {
                        if (ia >= positions.Length || ib >= positions.Length || ic >= positions.Length) continue;
                        Vector3 a = positions[ia], b = positions[ib], c = positions[ic];
                        Vector3 normal = Vector3.Cross(b - a, c - a);
                        float length = normal.Length();
                        if (length < 1e-6f || Math.Abs(normal.Y) / length < minNormalY) continue;
                        result.Add((new Vector2(a.X, a.Z), new Vector2(b.X, b.Z), new Vector2(c.X, c.Z)));
                        minY = Math.Min(minY, Math.Min(a.Y, Math.Min(b.Y, c.Y)));
                        maxY = Math.Max(maxY, Math.Max(a.Y, Math.Max(b.Y, c.Y)));
                    }
                }
            }
            catch (Exception exception) when (exception is System.IO.IOException || exception is FormatException || exception is IndexOutOfRangeException
                || exception is ArgumentException || exception is UnauthorizedAccessException)
            {
                result.Clear();
            }
            return result;
        }

        private static (PathGrid, float, float, float, float)? LoadPath(ResourceLocator locator, int sceneId)
        {
            // a stand-in tavern / church walks on its template's grid, framed by the template's map
            int files = locator.Find("PATH/" + sceneId + ".path") == null ? Scenes.SceneStandIns.FilesOf(sceneId) : sceneId;
            string? file = locator.Find("PATH/" + files + ".path");
            string? map = locator.Find("ini/window/map/" + files + ".ini");
            if (file == null || map == null) return null;
            try
            {
                IniFile ini = IniFile.Load(map);
                IniSection section = ini.GetSection("Path") ?? ini.Global;
                float? cx = section.GetFloat("centerx"), cz = section.GetFloat("centerz"), w = section.GetFloat("width");
                float h = section.GetFloat("height") ?? w ?? 0;
                if (cx == null || cz == null || w == null || w <= 0 || h <= 0) return null;
                PathGrid grid = PathGrid.Load(file);
                return (grid, cx.Value - w.Value / 2, cz.Value - h / 2, w.Value / grid.Columns, h / grid.Rows);
            }
            catch (Exception exception) when (exception is System.IO.IOException || exception is FormatException || exception is UnauthorizedAccessException)
            {
                return null;
            }
        }

        private sealed class MinHeap
        {
            private readonly List<(int Item, float Priority)> _items = new List<(int, float)>();

            public int Count => _items.Count;

            public void Push(int item, float priority)
            {
                _items.Add((item, priority));
                int i = _items.Count - 1;
                while (i > 0)
                {
                    int up = (i - 1) / 2;
                    if (_items[up].Priority <= _items[i].Priority) break;
                    (_items[up], _items[i]) = (_items[i], _items[up]);
                    i = up;
                }
            }

            public int Pop()
            {
                int top = _items[0].Item;
                int last = _items.Count - 1;
                _items[0] = _items[last];
                _items.RemoveAt(last);
                int i = 0;
                while (true)
                {
                    int left = 2 * i + 1, right = left + 1, smallest = i;
                    if (left < _items.Count && _items[left].Priority < _items[smallest].Priority) smallest = left;
                    if (right < _items.Count && _items[right].Priority < _items[smallest].Priority) smallest = right;
                    if (smallest == i) break;
                    (_items[smallest], _items[i]) = (_items[i], _items[smallest]);
                    i = smallest;
                }
                return top;
            }
        }
    }

    /// <summary>Process-wide cache of built grids, keyed by client install and scene (built once, lazily, thread-safe).</summary>
    public static class NavGridCache
    {
        private static readonly ConcurrentDictionary<string, ResourceLocator> Locators = new ConcurrentDictionary<string, ResourceLocator>(StringComparer.OrdinalIgnoreCase);
        private static readonly ConcurrentDictionary<(string, int), Lazy<NavGrid?>> Grids = new ConcurrentDictionary<(string, int), Lazy<NavGrid?>>();

        /// <param name="camps">False: the 0.70 map as it is, for a client that does not show our camps.</param>
        public static NavGrid? Get(string? clientPath, int sceneId, bool camps = true)
        {
            if (Scenes.RoomFile.IsRoom(sceneId)) return Scenes.Rooms.Get(sceneId)?.Grid();
            if (string.IsNullOrEmpty(clientPath) || sceneId <= 0) return null;
            string root = clientPath!;
            Lazy<NavGrid?> lazy = Grids.GetOrAdd((root.ToLowerInvariant(), sceneId), key => new Lazy<NavGrid?>(() =>
            {
                ResourceLocator locator = Locators.GetOrAdd(root, path => new ResourceLocator(path));
                lock (locator) return NavGrid.Build(locator, sceneId);
            }));
            NavGrid? grid = lazy.Value;
            return camps && grid != null ? Scenes.Camps.Close(grid) : grid;
        }
    }
}
