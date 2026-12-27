using System;
using System.Collections.Generic;

namespace OpenVCO.Formats.Navigation
{
    /// <summary>
    /// Where a land monster can stand, shared by the content generator (placement), the server (load-time check, monster
    /// movement) and the tests, from the same 0.70 client data the server moves players on:
    /// <list type="bullet">
    /// <item>the walk grid of the scene (<see cref="SceneNavigation.ForLand"/>: the walk patch; off it means inside a rock, a
    /// cliff, a wall or a building), with room for the creature's size (<see cref="Clearance"/>: every point of two rings
    /// around it open);</item>
    /// <item>no visible scene geometry (tree trunks, rocks, posts, walls the walk patch does not cut out) through the body
    /// (<see cref="StandingGround"/>'s body cylinder, 0.5-1.5 m above the feet);</item>
    /// <item>feet on the walk surface: the spawn height within <see cref="HeightSlack"/> of the walk patch below it (higher:
    /// floating, lower: under the ground);</item>
    /// <item>reachable on foot: on the part of the walk grid that the scene's entry points (link arrivals, the spawn point)
    /// stand on (a ledge, a roof or a pocket of walk patch with no way in cannot be reached).</item>
    /// </list>
    /// </summary>
    public sealed class SpawnGround
    {
        /// <summary>Metres the spawn height may differ from the walk surface below it.</summary>
        public const float HeightSlack = 1.5f;

        /// <summary>What is wrong with a monster's spot, worst first.</summary>
        public enum Fault
        {
            None,
            /// <summary>On the walk grid, but the creature's clearance reaches off it (pressed into a wall or a cliff).</summary>
            NoRoom,
            /// <summary>Visible scene geometry (a trunk, a rock, a post) crosses the body.</summary>
            InsideGeometry,
            /// <summary>Spawn height above the walk surface.</summary>
            Floating,
            /// <summary>Spawn height under the walk surface.</summary>
            Buried,
            /// <summary>On a part of the walk grid that no entry point of the scene reaches.</summary>
            Unreachable,
            /// <summary>Not on the walk grid (inside a rock, a wall, a building, on water).</summary>
            OffGrid,
        }

        private readonly int[] _component;
        private readonly HashSet<int> _reachable = new HashSet<int>();

        public NavGrid Grid { get; }
        public StandingGround Body { get; }
        public int SceneId { get; }

        /// <summary>Open cells reachable from the entry points.</summary>
        public int ReachableCells { get; }

        private SpawnGround(int sceneId, NavGrid grid, StandingGround body, IEnumerable<(float X, float Z)> entries)
        {
            SceneId = sceneId;
            Grid = grid;
            Body = body;
            _component = Label(grid, out int[] sizes);
            foreach ((float x, float z) in entries)
            {
                if (grid.NearestWalkable(x, z, 8) is not { } open) continue;
                (int cx, int cz) = grid.Cell(open.X, open.Z);
                int label = _component[cz * grid.Width + cx];
                if (label > 0) _reachable.Add(label);
            }
            // No entry point on the grid: the largest part of the walk patch counts as the scene.
            if (_reachable.Count == 0 && sizes.Length > 1)
            {
                int best = 1;
                for (int i = 2; i < sizes.Length; i++) if (sizes[i] > sizes[best]) best = i;
                _reachable.Add(best);
            }
            int count = 0;
            foreach (int label in _reachable) count += sizes[label];
            ReachableCells = count;
        }

        /// <summary>The spawn ground of a land scene, or null without a walk patch. <paramref name="entries"/>: where players
        /// come into the scene (link arrivals, the scene's spawn point). <paramref name="camps"/>: false = the map as 0.70 has it
        /// (the generated tables must not depend on the camps this process has loaded).</summary>
        public static SpawnGround? Build(string resourcePath, int sceneId, IEnumerable<(float X, float Z)> entries, bool camps = true)
        {
            NavGrid? grid = SceneNavigation.ForLand(resourcePath, sceneId, camps);
            if (grid == null) return null;
            return new SpawnGround(sceneId, grid, StandingGround.ForGrid(resourcePath, sceneId, grid), entries);
        }

        /// <summary>The ground of one of our own rooms as its gates stand now.</summary>
        public static SpawnGround ForRoom(string resourcePath, Scenes.RoomFile room, NavGrid grid)
        {
            Scenes.RoomPlace entrance = room.Place("entrance")!;
            return new SpawnGround(room.Room, grid, StandingGround.ForGrid(resourcePath, room.Room, grid), new[] { (entrance.X, entrance.Z) });
        }

        /// <summary>Room a creature needs around its spot (m), by the model's height: 1 m, 2 m over 3 m, 3 m over 6 m.</summary>
        public static float Clearance(float height) => height > 6f ? 3f : height > 3f ? 2f : 1f;

        /// <summary>The spot and every point on two rings (half and full clearance, 8 directions) lie on open ground.</summary>
        public bool HasRoom(float x, float z, float clearance)
        {
            if (!Grid.IsWalkable(x, z)) return false;
            for (int ring = 1; ring <= 2; ring++)
            {
                float r = clearance * ring / 2f;
                for (int i = 0; i < 8; i++)
                {
                    double a = i * Math.PI / 4;
                    if (!Grid.IsWalkable(x + r * (float)Math.Cos(a), z + r * (float)Math.Sin(a))) return false;
                }
            }
            return true;
        }

        /// <summary>True when the cell of the point is open and on the part of the grid the entry points reach.</summary>
        public bool Reachable(float x, float z)
        {
            (int cx, int cz) = Grid.Cell(x, z);
            if (!Grid.IsOpen(cx, cz)) return false;
            return _reachable.Contains(_component[cz * Grid.Width + cx]);
        }

        /// <summary>Walk surface height at the point (the highest walk patch layer; null off the patch).</summary>
        public float? FloorAt(float x, float z) => Body.FloorAt(x, z);

        /// <summary>The worst fault of a spot (<paramref name="y"/>: the spawn height, NaN = not checked).</summary>
        public Fault Check(float x, float z, float y, float clearance)
        {
            if (!Grid.IsWalkable(x, z)) return Fault.OffGrid;
            if (!Reachable(x, z)) return Fault.Unreachable;
            float? floor = FloorAt(x, z);
            if (floor is float f && !float.IsNaN(y))
            {
                if (y > f + HeightSlack) return Fault.Floating;
                if (y < f - HeightSlack) return Fault.Buried;
            }
            float feet = floor ?? y;
            if (!float.IsNaN(feet) && Body.BodyBlocked(x, z, feet)) return Fault.InsideGeometry;
            if (!HasRoom(x, z, clearance)) return Fault.NoRoom;
            return Fault.None;
        }

        /// <summary>
        /// The nearest spot (rings 0.5 m apart, up to <paramref name="maxDistance"/>) with no fault for the clearance (the
        /// height taken from the walk surface there) that <paramref name="accept"/> takes, with its floor height; the clearance
        /// is halved down to 0.5 m when no spot has the full room. Null when there is none.
        /// </summary>
        public (float X, float Z, float Y)? Nearest(float x, float z, float clearance, Func<float, float, bool>? accept = null, float maxDistance = 40f)
        {
            for (float room = clearance; room >= 0.5f - 1e-3f; room /= 2f)
            {
                if (Spot(x, z, room, accept) is { } here) return here;
                const float step = 0.5f;
                for (float r = step; r <= maxDistance; r += step)
                {
                    int count = Math.Max(8, (int)(2 * Math.PI * r / step));
                    for (int i = 0; i < count; i++)
                    {
                        double a = i * 2 * Math.PI / count;
                        float px = (float)Math.Round(x + r * Math.Cos(a), 2), pz = (float)Math.Round(z + r * Math.Sin(a), 2);
                        if (Spot(px, pz, room, accept) is { } found) return found;
                    }
                }
            }
            return null;
        }

        private (float X, float Z, float Y)? Spot(float x, float z, float clearance, Func<float, float, bool>? accept)
        {
            float? floor = FloorAt(x, z);
            if (Check(x, z, floor ?? float.NaN, clearance) != Fault.None) return null;
            if (accept != null && !accept(x, z)) return null;
            return (x, z, floor ?? 0f);
        }

        /// <summary>
        /// Walking distance (m) between two points over the grid (8 neighbours, no corner cutting), searched up to
        /// <paramref name="max"/>; null when b is not reached within it (behind a wall, across a cliff).
        /// </summary>
        public float? WalkDistance(float ax, float az, float bx, float bz, float max)
        {
            if (!Grid.IsWalkable(ax, az) || !Grid.IsWalkable(bx, bz)) return null;
            if (Grid.LineOfSight(ax, az, bx, bz))
                return (float)Math.Sqrt((ax - bx) * (ax - bx) + (az - bz) * (az - bz));
            (int sx, int sz) = Grid.Cell(ax, az);
            (int gx, int gz) = Grid.Cell(bx, bz);
            int w = Grid.Width;
            float limit = max / Grid.CellSize;
            var cost = new Dictionary<int, float> { [sz * w + sx] = 0f };
            var queue = new SortedSet<(float Cost, int Cell)> { (0f, sz * w + sx) };
            while (queue.Count > 0)
            {
                (float c, int cell) = queue.Min;
                queue.Remove(queue.Min);
                if (cell == gz * w + gx) return c * Grid.CellSize;
                if (c > limit) return null;
                if (cost.TryGetValue(cell, out float known) && known < c) continue;
                int cx = cell % w, cz = cell / w;
                for (int dz = -1; dz <= 1; dz++)
                for (int dx = -1; dx <= 1; dx++)
                {
                    if (dx == 0 && dz == 0) continue;
                    int nx = cx + dx, nz = cz + dz;
                    if (!Grid.IsOpen(nx, nz)) continue;
                    if (dx != 0 && dz != 0 && (!Grid.IsOpen(cx + dx, cz) || !Grid.IsOpen(cx, cz + dz))) continue;
                    float next = c + (dx != 0 && dz != 0 ? 1.41421356f : 1f);
                    int index = nz * w + nx;
                    if (cost.TryGetValue(index, out float old) && old <= next) continue;
                    cost[index] = next;
                    queue.Add((next, index));
                }
            }
            return null;
        }

        /// <summary>Connected parts of the open grid (8 neighbours, no corner cutting, as the path search moves): label per
        /// cell (0 = closed) and the size of each label.</summary>
        private static int[] Label(NavGrid grid, out int[] sizes)
        {
            int w = grid.Width, h = grid.Height;
            var label = new int[w * h];
            var size = new List<int> { 0 };
            var stack = new Stack<int>();
            for (int start = 0; start < label.Length; start++)
            {
                if (label[start] != 0 || !grid.IsOpen(start % w, start / w)) continue;
                int id = size.Count, count = 0;
                size.Add(0);
                label[start] = id;
                stack.Push(start);
                while (stack.Count > 0)
                {
                    int cell = stack.Pop();
                    count++;
                    int cx = cell % w, cz = cell / w;
                    for (int dz = -1; dz <= 1; dz++)
                    for (int dx = -1; dx <= 1; dx++)
                    {
                        if (dx == 0 && dz == 0) continue;
                        int nx = cx + dx, nz = cz + dz;
                        if (!grid.IsOpen(nx, nz)) continue;
                        if (dx != 0 && dz != 0 && (!grid.IsOpen(cx + dx, cz) || !grid.IsOpen(cx, cz + dz))) continue;
                        int index = nz * w + nx;
                        if (label[index] != 0) continue;
                        label[index] = id;
                        stack.Push(index);
                    }
                }
                size[id] = count;
            }
            sizes = size.ToArray();
            return label;
        }
    }
}
