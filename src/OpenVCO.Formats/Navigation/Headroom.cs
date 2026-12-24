using System;
using System.Collections.Concurrent;
using System.Numerics;
using OpenVCO.Formats.Models;
using OpenVCO.Formats.Scenes;

namespace OpenVCO.Formats.Navigation
{
    /// <summary>
    /// Where something hangs low over the streets of a scene: arches, awnings, stall roofs, branches between
    /// <see cref="From"/> and <see cref="To"/> metres over the ground. Walkers pass under them, an open parasol would not
    /// (docs/city-life.md "Parasols").
    /// </summary>
    public sealed class Headroom
    {
        public const float From = 1.75f, To = 2.65f, Cell = 0.5f;

        private readonly float _minX, _minZ;
        private readonly int _width, _height;
        private readonly bool[] _low;

        /// <summary>How many half-metre cells have something low over them.</summary>
        public int LowCells { get; private set; }

        private Headroom(NavGrid grid)
        {
            _minX = grid.MinX;
            _minZ = grid.MinZ;
            _width = (int)(grid.Width * grid.CellSize / Cell) + 1;
            _height = (int)(grid.Height * grid.CellSize / Cell) + 1;
            _low = new bool[_width * _height];
        }

        /// <summary>Whether something hangs low within the distance (m) of the point.</summary>
        public bool LowNear(float x, float z, float within)
        {
            int x0 = (int)MathF.Floor((x - within - _minX) / Cell), x1 = (int)MathF.Floor((x + within - _minX) / Cell);
            int z0 = (int)MathF.Floor((z - within - _minZ) / Cell), z1 = (int)MathF.Floor((z + within - _minZ) / Cell);
            for (int cz = Math.Max(0, z0); cz <= Math.Min(_height - 1, z1); cz++)
                for (int cx = Math.Max(0, x0); cx <= Math.Min(_width - 1, x1); cx++)
                    if (_low[cz * _width + cx]) return true;
            return false;
        }

        private static readonly ConcurrentDictionary<(string, int), Lazy<Headroom?>> Cache = new ConcurrentDictionary<(string, int), Lazy<Headroom?>>();

        /// <summary>The scene's headroom, read once (about a second); null without a walk patch.</summary>
        public static Headroom? Get(string? resourcePath, int sceneId)
        {
            if (string.IsNullOrEmpty(resourcePath) || sceneId <= 0) return null;
            string root = resourcePath!;
            return Cache.GetOrAdd((root.ToLowerInvariant(), sceneId), key => new Lazy<Headroom?>(() =>
            {
                try { return Read(root, sceneId); }
                catch (Exception e) when (e is System.IO.IOException || e is FormatException || e is IndexOutOfRangeException || e is ArgumentException || e is UnauthorizedAccessException) { return null; }
            })).Value;
        }

        private static Headroom? Read(string resourcePath, int sceneId)
        {
            NavGrid? grid = SceneNavigation.ForLand(resourcePath, sceneId);
            StandingGround? ground = SeatFinder.GroundOf(resourcePath, sceneId);
            var locator = new ResourceLocator(resourcePath);
            string? sceneFile = locator.FindScene(sceneId);
            if (grid == null || ground == null || sceneFile == null) return null;
            var room = new Headroom(grid);
            // the floor under each cell (NaN: nobody walks there or near)
            var floor = new float[room._low.Length];
            for (int cz = 0; cz < room._height; cz++)
                for (int cx = 0; cx < room._width; cx++)
                {
                    float x = room._minX + (cx + 0.5f) * Cell, z = room._minZ + (cz + 0.5f) * Cell;
                    (float X, float Z)? at = grid.IsWalkable(x, z) ? (x, z) : grid.NearestWalkable(x, z, 1);
                    floor[cz * room._width + cx] = at.HasValue ? ground.FloorAt(at.Value.X, at.Value.Z) ?? float.NaN : float.NaN;
                }
            SceneDefinition scene = SceneDefinition.Load(sceneFile);
            foreach (SceneModelEntry entry in scene.Models)
            {
                if (ReferenceEquals(entry, scene.WalkPatch) || !entry.Visible) continue;
                string technique = (entry.Technique ?? "").ToLowerInvariant(), file = (entry.FileName ?? "").ToLowerInvariant();
                if (technique.Contains("water") || technique.Contains("sea") || technique.Contains("sky") || file.StartsWith("water", StringComparison.Ordinal)
                    || file == "locator" || file.StartsWith("walk", StringComparison.Ordinal) || file.StartsWith("sky", StringComparison.Ordinal)) continue;
                (string Path, string Folder)? found = locator.FindSceneModel(entry);
                if (found == null) continue;
                GmModel model;
                try { model = GmModel.Load(found.Value.Path); }
                catch (Exception e) when (e is System.IO.IOException || e is FormatException || e is IndexOutOfRangeException || e is ArgumentException) { continue; }
                foreach (GmObject obj in model.Objects)
                {
                    if (!obj.IsVisible || obj.BufferIndex < 0 || obj.BufferIndex >= model.Buffers.Length) continue;
                    Vector3[] p = model.Buffers[obj.BufferIndex].Positions;
                    foreach ((int a, int b, int c) in model.ObjectTriangles(obj))
                        if (a < p.Length && b < p.Length && c < p.Length) room.Mark(floor, p[a], p[b], p[c]);
                }
            }
            foreach (bool low in room._low) if (low) room.LowCells++;
            return room;
        }

        /// <summary>Samples the triangle every 0.3 m and marks the cells it hangs low over.</summary>
        private void Mark(float[] floor, Vector3 a, Vector3 b, Vector3 c)
        {
            float longest = MathF.Sqrt(MathF.Max((b - a).LengthSquared(), MathF.Max((c - a).LengthSquared(), (c - b).LengthSquared())));
            if (longest > 120f) return; // ground and backdrops
            int n = Math.Max(1, (int)MathF.Ceiling(longest / 0.3f));
            for (int i = 0; i <= n; i++)
                for (int j = 0; j <= n - i; j++)
                {
                    Vector3 p = a + (b - a) * ((float)i / n) + (c - a) * ((float)j / n);
                    int cx = (int)MathF.Floor((p.X - _minX) / Cell), cz = (int)MathF.Floor((p.Z - _minZ) / Cell);
                    if (cx < 0 || cz < 0 || cx >= _width || cz >= _height) continue;
                    float over = p.Y - floor[cz * _width + cx];
                    if (over > From && over < To) _low[cz * _width + cx] = true;
                }
        }
    }
}
