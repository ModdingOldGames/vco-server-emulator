using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.CompilerServices;
using OpenVCO.Bots.Knowledge;
using OpenVCO.Formats.Navigation;

namespace OpenVCO.Bots.Navigation
{
    /// <summary>
    /// Any point of the high-seas charts as a destination of "Auto Navigate", and the way a voyage takes over the charts. A
    /// point has no name: what lies there, discovered or not, is not told.
    /// </summary>
    public static class SeaChart
    {
        /// <summary>What a chosen point is called in the messages.</summary>
        public const string PointName = "the marked point";

        private static readonly ConditionalWeakTable<NavGrid, bool[]> Waters = new ConditionalWeakTable<NavGrid, bool[]>();

        /// <summary>The destination for a click at (x, z) on a chart; a click on land or on a lake takes the nearest sea, one
        /// inside a passage or harbour mark the water before it. Null for a scene that is no chart.</summary>
        public static PortDestination? PointAt(WorldAtlas atlas, string? clientPath, int scene, float x, float z)
        {
            if (!PortDirectory.IsHighSeas(scene)) return null;
            NavGrid? grid = SceneNavigation.ForMovement(clientPath, scene, atSea: true);
            if (grid != null) (x, z) = NearestSea(grid, x, z);
            (x, z) = Navigator.OutsideExits(atlas, scene, x, z);
            if (grid != null) (x, z) = NearestSea(grid, x, z);
            return new PortDestination { Name = PointName, IsPoint = true, OceanScene = scene, EntryScene = scene, DockScene = scene, X = x, Z = z, DockX = x, DockZ = z };
        }

        /// <summary>The point itself on the chart's main water, else the middle of the nearest cell of it.</summary>
        public static (float X, float Z) NearestSea(NavGrid grid, float x, float z)
        {
            bool[] sea = Waters.GetValue(grid, MainWater);
            (int cx, int cz) = grid.Cell(x, z);
            if (cx >= 0 && cz >= 0 && cx < grid.Width && cz < grid.Height && sea[cz * grid.Width + cx]) return (x, z);
            int best = -1;
            long near = long.MaxValue;
            for (int i = 0; i < sea.Length; i++)
            {
                if (!sea[i]) continue;
                long dx = i % grid.Width - cx, dz = i / grid.Width - cz, d = dx * dx + dz * dz;
                if (d < near) { near = d; best = i; }
            }
            return best < 0 ? (x, z) : grid.Center(best % grid.Width, best / grid.Width);
        }

        private static bool[] MainWater(NavGrid grid)
        {
            int w = grid.Width, h = grid.Height;
            var label = new int[w * h];
            var queue = new Queue<int>();
            int next = 0, best = 0, most = 0;
            for (int start = 0; start < label.Length; start++)
            {
                if (label[start] != 0 || !grid.IsOpen(start % w, start / w)) continue;
                int id = ++next, size = 0;
                label[start] = id;
                queue.Enqueue(start);
                while (queue.Count > 0)
                {
                    int cell = queue.Dequeue(), cx = cell % w, cz = cell / w;
                    size++;
                    for (int k = 0; k < 4; k++)
                    {
                        int nx = cx + (k == 0 ? 1 : k == 1 ? -1 : 0), nz = cz + (k == 2 ? 1 : k == 3 ? -1 : 0);
                        if (!grid.IsOpen(nx, nz) || label[nz * w + nx] != 0) continue;
                        label[nz * w + nx] = id;
                        queue.Enqueue(nz * w + nx);
                    }
                }
                if (size > most) (best, most) = (id, size);
            }
            return label.Select(l => best != 0 && l == best).ToArray();
        }

        /// <summary>The way from a place of a scene to a destination, as far as it lies on the charts: one line round the land for
        /// each chart sailed, to the passage onto the next chart, the harbour mark or the point.</summary>
        public static List<(int Scene, List<(float X, float Z)> Line)> Way(WorldAtlas atlas, string? clientPath, int scene, float x, float z, PortDestination to)
        {
            var way = new List<(int, List<(float, float)>)>();
            foreach (RouteStep step in atlas.Route(scene, to.DockScene) ?? new List<RouteStep>())
            {
                AtlasLink? link = step.Link;
                if (PortDirectory.IsHighSeas(step.Scene))
                {
                    (float X, float Z) end = link != null ? (link.X, link.Z) : (to.DockX ?? to.X, to.DockZ ?? to.Z);
                    var line = new List<(float, float)> { (x, z) };
                    List<(float X, float Z)>? path = SceneNavigation.ForMovement(clientPath, step.Scene, atSea: true)?.FindPath(x, z, end.X, end.Z, PathBudget, 48);
                    if (path != null) line.AddRange(path.Select(p => (p.X, p.Z)));
                    else line.Add(end);
                    way.Add((step.Scene, line));
                }
                if (link == null) break;
                (x, z) = (link.TargetX, link.TargetZ);
            }
            return way;
        }

        /// <summary>Cells the search may look at: enough for the longest way on a chart.</summary>
        public const int PathBudget = 400000;
    }
}
