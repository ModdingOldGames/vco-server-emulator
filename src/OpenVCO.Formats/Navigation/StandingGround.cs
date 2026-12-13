using System;
using System.Collections.Generic;
using System.Numerics;

namespace OpenVCO.Formats.Navigation
{
    /// <summary>
    /// Whether a person (an NPC) can stand at a point of a land scene, and the nearest point where one can. Three checks, from
    /// the same client data the server moves players on:
    /// <list type="bullet">
    /// <item>the cell is open on the scene's movement grid (<see cref="SceneNavigation"/>: the walk patch; off it means
    /// inside a building, a rock or a wall);</item>
    /// <item>no visible scene geometry (walls, posts, stall counters, awning poles, steps; sky models left out) crosses the
    /// body: a cylinder of <see cref="BodyRadius"/> between 0.5 and 1.5 m above the feet (the 0.70 town meshes put stalls and
    /// awnings in models the walk patch does not cut out; Athens, Pamafes stood in a stall wall, user report 2026-12-12);</item>
    /// <item>room: the grid is open <see cref="Room"/> around the point (not pressed against the edge of the walk patch).</item>
    /// </list>
    /// </summary>
    public sealed class StandingGround
    {
        /// <summary>Radius (m) of the body cylinder that no scene geometry may cross.</summary>
        public const float BodyRadius = 0.35f;

        /// <summary>Open ground (m) kept around the feet on the movement grid.</summary>
        public const float Room = 0.5f;

        /// <summary>Heights above the feet at which the body is tested against scene geometry.</summary>
        private static readonly float[] BodyHeights = { 0.5f, 1.0f, 1.5f };

        /// <summary>Triangles wider than this are sky domes and cloud planes, not walls.</summary>
        private const float MaxSolidExtent = 60f;

        private const float Bucket = 2f;

        /// <summary>What is wrong with a standing point.</summary>
        public enum Fault
        {
            None,
            /// <summary>Open, but closer than <see cref="Room"/> to the edge of the walk patch.</summary>
            Tight,
            /// <summary>Scene geometry crosses the body.</summary>
            InsideGeometry,
            /// <summary>Not on open ground of the movement grid.</summary>
            OffGrid,
        }

        private readonly Dictionary<(int, int), List<int>> _buckets = new Dictionary<(int, int), List<int>>();
        private readonly List<(Vector3 A, Vector3 B, Vector3 C)> _solids;

        public NavGrid Grid { get; }
        public OpenGroundMap? Ground { get; }

        private StandingGround(NavGrid grid, OpenGroundMap? ground, List<(Vector3 A, Vector3 B, Vector3 C)> solids)
        {
            Grid = grid;
            Ground = ground;
            _solids = new List<(Vector3, Vector3, Vector3)>();
            foreach ((Vector3 a, Vector3 b, Vector3 c) in solids)
            {
                float x0 = Math.Min(a.X, Math.Min(b.X, c.X)), x1 = Math.Max(a.X, Math.Max(b.X, c.X));
                float z0 = Math.Min(a.Z, Math.Min(b.Z, c.Z)), z1 = Math.Max(a.Z, Math.Max(b.Z, c.Z));
                if (x1 - x0 > MaxSolidExtent || z1 - z0 > MaxSolidExtent) continue;
                int index = _solids.Count;
                _solids.Add((a, b, c));
                for (int bx = (int)Math.Floor(x0 / Bucket); bx <= (int)Math.Floor(x1 / Bucket); bx++)
                for (int bz = (int)Math.Floor(z0 / Bucket); bz <= (int)Math.Floor(z1 / Bucket); bz++)
                {
                    if (!_buckets.TryGetValue((bx, bz), out List<int>? list)) _buckets[(bx, bz)] = list = new List<int>();
                    list.Add(index);
                }
            }
        }

        /// <summary>The standing ground of a land scene, or null where the server does not bound movement on land (no walk
        /// patch, or a sea-level one). <paramref name="resourcePath"/> is the client's resource folder, as the server's
        /// <see cref="SceneNavigation.ForMovement"/> takes it.</summary>
        public static StandingGround? Build(string resourcePath, int sceneId)
        {
            NavGrid? grid = SceneNavigation.ForMovement(resourcePath, sceneId, atSea: false);
            if (grid == null) return null;
            var locator = new ResourceLocator(resourcePath);
            return new StandingGround(grid, OpenGroundCache.Get(resourcePath, sceneId), NavGrid.LandTriangles(locator, sceneId));
        }

        /// <summary>The standing ground on a given walk grid (a land monster's: <see cref="SceneNavigation.ForLand"/>, which also
        /// takes the sea-level walk patch of an island scene).</summary>
        public static StandingGround ForGrid(string resourcePath, int sceneId, NavGrid grid)
            => new StandingGround(grid, OpenGroundCache.Get(resourcePath, sceneId), NavGrid.LandTriangles(new ResourceLocator(resourcePath), sceneId));

        /// <summary>True when visible scene geometry crosses the body cylinder standing at the point with its feet at
        /// <paramref name="feet"/>.</summary>
        public bool BodyBlocked(float x, float z, float feet) => CrossesBody(x, z, feet);

        private static readonly System.Collections.Concurrent.ConcurrentDictionary<(string, int), Lazy<StandingGround?>> Cache =
            new System.Collections.Concurrent.ConcurrentDictionary<(string, int), Lazy<StandingGround?>>();

        /// <summary><see cref="Build"/>, built once per resource folder and scene (thread-safe).</summary>
        public static StandingGround? Get(string? resourcePath, int sceneId)
        {
            if (string.IsNullOrEmpty(resourcePath) || sceneId <= 0) return null;
            string root = resourcePath!;
            return Cache.GetOrAdd((root.ToLowerInvariant(), sceneId), key => new Lazy<StandingGround?>(() => Build(root, sceneId))).Value;
        }

        /// <summary>Walk surface height at the point (null off the walk patch).</summary>
        public float? FloorAt(float x, float z)
        {
            if (Ground == null) return null;
            (int cx, int cz) = Ground.Cell(x, z);
            float y = Ground.Ground(cx, cz);
            return float.IsNaN(y) ? (float?)null : y;
        }

        /// <summary>The worst fault of the point (<paramref name="feetY"/>: the height used where the walk patch gives none).</summary>
        public Fault Check(float x, float z, float feetY = float.NaN)
        {
            if (!Grid.IsWalkable(x, z)) return Fault.OffGrid;
            float feet = FloorAt(x, z) ?? feetY;
            if (!float.IsNaN(feet) && CrossesBody(x, z, feet)) return Fault.InsideGeometry;
            for (int i = 0; i < 8; i++)
            {
                double a = i * Math.PI / 4;
                if (!Grid.IsWalkable(x + Room * (float)Math.Cos(a), z + Room * (float)Math.Sin(a))) return Fault.Tight;
            }
            return Fault.None;
        }

        /// <summary>
        /// The nearest point (rings 0.5 m apart, up to <paramref name="maxDistance"/>) with no fault that
        /// <paramref name="accept"/> takes (the caller's own rule: away from other NPCs, say). Null when there is none.
        /// </summary>
        public (float X, float Z)? Nearest(float x, float z, Func<float, float, bool>? accept = null, float maxDistance = 30f)
        {
            if (Check(x, z) == Fault.None && (accept == null || accept(x, z))) return (x, z);
            const float step = 0.5f;
            for (float r = step; r <= maxDistance; r += step)
            {
                int count = Math.Max(8, (int)(2 * Math.PI * r / step));
                for (int i = 0; i < count; i++)
                {
                    double a = i * 2 * Math.PI / count;
                    float px = (float)Math.Round(x + r * Math.Cos(a), 2), pz = (float)Math.Round(z + r * Math.Sin(a), 2);
                    if (Check(px, pz) == Fault.None && (accept == null || accept(px, pz))) return (px, pz);
                }
            }
            return null;
        }

        /// <summary>Clear distance (m) an NPC needs in front of its face: no wall closer along its facing.</summary>
        public const float FacingClear = 1.5f;

        /// <summary>Heights above the feet a face ray is tested at: chest and head, above stall counters (about 1 m), so a
        /// keeper behind a counter may face over it, but not into a wall, a post or a closed shutter.</summary>
        private static readonly float[] FaceHeights = { 1.2f, 1.7f };

        /// <summary>Distance (m, at most <paramref name="max"/>) from the point along the heading (tenths of a degree, 0 = +Z,
        /// clockwise: atan2(dx, dz), the protocol's orient) to the first closed cell of the walk grid (a building, a wall, a
        /// counter: the walk patch leaves them out) or scene geometry at chest or head height, whichever is nearer.</summary>
        public float ClearAhead(float x, float z, int tenths, float feetY = float.NaN, float max = 12f)
        {
            double angle = tenths * Math.PI / 1800.0;
            float sin = (float)Math.Sin(angle), cos = (float)Math.Cos(angle);
            float best = max;
            for (float d = 0.25f; d <= max; d += 0.25f)
                if (!Grid.IsWalkable(x + d * sin, z + d * cos))
                {
                    best = d;
                    break;
                }
            float feet = FloorAt(x, z) ?? feetY;
            if (float.IsNaN(feet)) return best;
            var from = new Vector2(x, z);
            var to = new Vector2(x + best * sin, z + best * cos);
            float reach = best;
            var seen = new HashSet<int>();
            for (int bx = (int)Math.Floor(Math.Min(from.X, to.X) / Bucket); bx <= (int)Math.Floor(Math.Max(from.X, to.X) / Bucket); bx++)
            for (int bz = (int)Math.Floor(Math.Min(from.Y, to.Y) / Bucket); bz <= (int)Math.Floor(Math.Max(from.Y, to.Y) / Bucket); bz++)
            {
                if (!_buckets.TryGetValue((bx, bz), out List<int>? list)) continue;
                foreach (int index in list)
                {
                    if (!seen.Add(index)) continue;
                    (Vector3 a, Vector3 b, Vector3 c) = _solids[index];
                    foreach (float h in FaceHeights)
                        if (Slice(a, b, c, feet + h) is (Vector2, Vector2) cut && Cross(from, to, cut.Item1, cut.Item2) is float t)
                            best = Math.Min(best, t * reach);
                }
            }
            return best;
        }

        /// <summary>
        /// The heading (tenths of a degree) that looks into the most open space: 32 directions, each scored by the clear
        /// distance ahead summed with its neighbours (a street, not a slit between two posts); only directions with
        /// <see cref="FacingClear"/> ahead are taken when there are any.
        /// </summary>
        public int OpenFacing(float x, float z, float feetY = float.NaN)
        {
            const int count = 32;
            var clear = new float[count];
            for (int i = 0; i < count; i++) clear[i] = ClearAhead(x, z, i * 3600 / count, feetY);
            int best = 0;
            float bestScore = float.MinValue;
            for (int i = 0; i < count; i++)
            {
                float score = 0f;
                for (int k = -2; k <= 2; k++) score += clear[(i + k + count) % count] * (k == 0 ? 2f : 1f);
                if (clear[i] < FacingClear) score -= 1000f;
                if (score > bestScore + 1e-3f)
                {
                    bestScore = score;
                    best = i;
                }
            }
            return best * 3600 / count;
        }

        /// <summary>Where segment p0-p1 crosses segment q0-q1: the parameter along p (0..1), or null.</summary>
        private static float? Cross(Vector2 p0, Vector2 p1, Vector2 q0, Vector2 q1)
        {
            Vector2 r = p1 - p0, s = q1 - q0;
            float d = r.X * s.Y - r.Y * s.X;
            if (Math.Abs(d) < 1e-9f) return null;
            Vector2 w = q0 - p0;
            float t = (w.X * s.Y - w.Y * s.X) / d, u = (w.X * r.Y - w.Y * r.X) / d;
            return t >= 0f && t <= 1f && u >= 0f && u <= 1f ? t : (float?)null;
        }

        private bool CrossesBody(float x, float z, float feet)
        {
            var seen = new HashSet<int>();
            var p = new Vector2(x, z);
            for (int bx = (int)Math.Floor((x - BodyRadius) / Bucket); bx <= (int)Math.Floor((x + BodyRadius) / Bucket); bx++)
            for (int bz = (int)Math.Floor((z - BodyRadius) / Bucket); bz <= (int)Math.Floor((z + BodyRadius) / Bucket); bz++)
            {
                if (!_buckets.TryGetValue((bx, bz), out List<int>? list)) continue;
                foreach (int index in list)
                {
                    if (!seen.Add(index)) continue;
                    (Vector3 a, Vector3 b, Vector3 c) = _solids[index];
                    foreach (float h in BodyHeights)
                        if (Slice(a, b, c, feet + h) is (Vector2, Vector2) cut && Distance(p, cut.Item1, cut.Item2) < BodyRadius) return true;
                }
            }
            return false;
        }

        /// <summary>The segment where the triangle crosses the horizontal plane y (XZ), or null.</summary>
        private static (Vector2, Vector2)? Slice(Vector3 a, Vector3 b, Vector3 c, float y)
        {
            Vector2? first = null, second = null;
            void Edge(Vector3 p, Vector3 q)
            {
                if ((p.Y - y) * (q.Y - y) >= 0) return;
                float t = (y - p.Y) / (q.Y - p.Y);
                var point = new Vector2(p.X + (q.X - p.X) * t, p.Z + (q.Z - p.Z) * t);
                if (first == null) first = point;
                else second ??= point;
            }
            Edge(a, b);
            Edge(b, c);
            Edge(c, a);
            return first is Vector2 f && second is Vector2 s ? (f, s) : ((Vector2, Vector2)?)null;
        }

        private static float Distance(Vector2 p, Vector2 a, Vector2 b)
        {
            Vector2 ab = b - a;
            float length = ab.LengthSquared();
            float t = length < 1e-8f ? 0f : Math.Max(0f, Math.Min(1f, Vector2.Dot(p - a, ab) / length));
            return Vector2.Distance(p, a + ab * t);
        }
    }
}
