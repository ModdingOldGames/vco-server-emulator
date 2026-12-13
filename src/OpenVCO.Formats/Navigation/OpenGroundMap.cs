using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Numerics;
using OpenVCO.Formats.Models;
using OpenVCO.Formats.Scenes;

namespace OpenVCO.Formats.Navigation
{
    /// <summary>
    /// Arrival points on open ground with headroom. A scene entered without a link arrival (colonies, GM /go) used the walk
    /// patch's middle vertex, which in the colony scenes lies under a hut roof: the follow camera behind and above the player
    /// then sits inside the roof (Unity) or a wall (the original 0.70 client, audit 107/108). This map samples, on a 1 m grid,
    /// the walk surface (walk_patch) and the highest visible geometry (every drawn model and the camera patches, water and
    /// helper models left out). A good arrival is a walkable cell whose neighbourhood within <c>openRadius</c> is walkable at
    /// about the same height and where nothing within <c>clearRadius</c> (the camera's reach) rises more than
    /// <c>headroom</c> above the feet: no roof, wall, trunk or cliff for the camera to sit in.
    /// </summary>
    public sealed class OpenGroundMap
    {
        public float MinX { get; }
        public float MinZ { get; }
        public float CellSize { get; }
        public int Width { get; }
        public int Height { get; }
        private readonly float[] _ground;
        private readonly float[] _top;

        private OpenGroundMap(float minX, float minZ, float cell, int width, int height, float[] ground, float[] top)
        {
            MinX = minX; MinZ = minZ; CellSize = cell; Width = width; Height = height; _ground = ground; _top = top;
        }

        /// <summary>Walk surface height of the cell (NaN: not walkable).</summary>
        public float Ground(int cx, int cz) => In(cx, cz) ? _ground[cz * Width + cx] : float.NaN;

        /// <summary>Height of the highest visible geometry over the cell (NaN: none).</summary>
        public float Top(int cx, int cz) => In(cx, cz) ? _top[cz * Width + cx] : float.NaN;

        private bool In(int cx, int cz) => cx >= 0 && cz >= 0 && cx < Width && cz < Height;

        public (int X, int Z) Cell(float x, float z) => ((int)Math.Floor((x - MinX) / CellSize), (int)Math.Floor((z - MinZ) / CellSize));

        public (float X, float Z) Center(int cx, int cz) => (MinX + (cx + 0.5f) * CellSize, MinZ + (cz + 0.5f) * CellSize);

        /// <summary>How far geometry rises above the feet within <paramref name="radius"/> of a cell (negative or 0: open sky).</summary>
        public float Overhead(int cx, int cz, float radius)
        {
            float ground = Ground(cx, cz);
            if (float.IsNaN(ground)) return float.PositiveInfinity;
            int r = (int)Math.Ceiling(radius / CellSize);
            float worst = float.NegativeInfinity;
            for (int dz = -r; dz <= r; dz++)
            for (int dx = -r; dx <= r; dx++)
            {
                if ((dx * dx + dz * dz) * CellSize * CellSize > radius * radius) continue;
                float top = Top(cx + dx, cz + dz);
                if (!float.IsNaN(top)) worst = Math.Max(worst, top - ground);
            }
            return worst;
        }

        /// <summary>Whether every cell within <paramref name="radius"/> is walkable within <paramref name="step"/> of the
        /// cell's own height (a flat, open patch of ground).</summary>
        public bool OpenAround(int cx, int cz, float radius, float step = 0.8f)
        {
            float ground = Ground(cx, cz);
            if (float.IsNaN(ground)) return false;
            int r = (int)Math.Ceiling(radius / CellSize);
            for (int dz = -r; dz <= r; dz++)
            for (int dx = -r; dx <= r; dx++)
            {
                if ((dx * dx + dz * dz) * CellSize * CellSize > radius * radius) continue;
                float g = Ground(cx + dx, cz + dz);
                if (float.IsNaN(g) || Math.Abs(g - ground) > step) return false;
            }
            return true;
        }

        /// <summary>
        /// The walkable point nearest (x, z) (within <paramref name="maxSearch"/>) with open ground around and headroom:
        /// tries the camera reach <paramref name="clearRadius"/> first, then smaller reaches down to 3 m. Null when no cell
        /// qualifies. <paramref name="walkable"/> may add a check of its own (the server's movement grid).
        /// </summary>
        public Vector3? Find(float x, float z, float clearRadius = 6f, float headroom = 2.5f, float openRadius = 2f, float maxSearch = 90f,
            Func<float, float, bool>? walkable = null)
        {
            (int sx, int sz) = Cell(x, z);
            int maxCells = (int)Math.Ceiling(maxSearch / CellSize);
            var order = new List<(int Dx, int Dz, int D2)>();
            for (int dz = -maxCells; dz <= maxCells; dz++)
            for (int dx = -maxCells; dx <= maxCells; dx++)
            {
                int d2 = dx * dx + dz * dz;
                if (d2 <= maxCells * maxCells) order.Add((dx, dz, d2));
            }
            order.Sort((a, b) => a.D2.CompareTo(b.D2));
            for (float reach = clearRadius; reach >= 3f - 1e-3f; reach -= 1f)
            {
                foreach ((int dx, int dz, int _) in order)
                {
                    int cx = sx + dx, cz = sz + dz;
                    float ground = Ground(cx, cz);
                    if (float.IsNaN(ground)) continue;
                    if (!OpenAround(cx, cz, openRadius)) continue;
                    if (Overhead(cx, cz, reach) > headroom) continue;
                    (float px, float pz) = Center(cx, cz);
                    if (walkable != null && !walkable(px, pz)) continue;
                    return new Vector3(px, ground, pz);
                }
            }
            return null;
        }

        /// <summary>Builds the map of a scene (null without a walk patch).</summary>
        public static OpenGroundMap? Build(ResourceLocator locator, int sceneId, float cellSize = 1f)
        {
            string? sceneFile = locator.FindScene(sceneId);
            if (sceneFile == null) return null;
            SceneDefinition scene;
            try { scene = SceneDefinition.Load(sceneFile); }
            catch (Exception exception) when (exception is System.IO.IOException || exception is FormatException) { return null; }
            SceneModelEntry? patch = scene.WalkPatch;
            if (patch == null) return null;
            List<(Vector3, Vector3, Vector3)> walk = Triangles(locator, patch, 0.45f);
            if (walk.Count == 0) return null;
            float minX = float.MaxValue, minZ = float.MaxValue, maxX = float.MinValue, maxZ = float.MinValue;
            foreach ((Vector3 a, Vector3 b, Vector3 c) in walk)
            {
                minX = Math.Min(minX, Math.Min(a.X, Math.Min(b.X, c.X)));
                maxX = Math.Max(maxX, Math.Max(a.X, Math.Max(b.X, c.X)));
                minZ = Math.Min(minZ, Math.Min(a.Z, Math.Min(b.Z, c.Z)));
                maxZ = Math.Max(maxZ, Math.Max(a.Z, Math.Max(b.Z, c.Z)));
            }
            minX -= 8; minZ -= 8; maxX += 8; maxZ += 8;
            cellSize = Math.Max(cellSize, Math.Max(maxX - minX, maxZ - minZ) / 1024f);
            int width = Math.Max(1, (int)Math.Ceiling((maxX - minX) / cellSize));
            int height = Math.Max(1, (int)Math.Ceiling((maxZ - minZ) / cellSize));
            var ground = new float[width * height];
            var top = new float[width * height];
            for (int i = 0; i < ground.Length; i++) { ground[i] = float.NaN; top[i] = float.NaN; }
            foreach ((Vector3 a, Vector3 b, Vector3 c) in walk) Sample(ground, width, height, minX, minZ, cellSize, a, b, c, false);
            foreach (SceneModelEntry entry in scene.Models)
            {
                if (ReferenceEquals(entry, patch) || (!entry.Visible && !entry.IsCameraPatch)) continue;
                string technique = (entry.Technique ?? "").ToLowerInvariant();
                string file = (entry.FileName ?? "").ToLowerInvariant();
                if (technique.Contains("water") || technique.Contains("sea") || file.StartsWith("water", StringComparison.Ordinal)
                    || file == "locator" || file.StartsWith("walk", StringComparison.Ordinal)) continue;
                foreach ((Vector3 a, Vector3 b, Vector3 c) in Triangles(locator, entry, -1f))
                    Sample(top, width, height, minX, minZ, cellSize, a, b, c, true);
            }
            return new OpenGroundMap(minX, minZ, cellSize, width, height, ground, top);
        }

        private static List<(Vector3, Vector3, Vector3)> Triangles(ResourceLocator locator, SceneModelEntry entry, float minNormalY)
        {
            var result = new List<(Vector3, Vector3, Vector3)>();
            (string Path, string Folder)? found = locator.FindSceneModel(entry);
            if (found == null) return result;
            GmModel model;
            try { model = GmModel.Load(found.Value.Path); }
            catch (Exception exception) when (exception is System.IO.IOException || exception is FormatException || exception is IndexOutOfRangeException
                || exception is ArgumentException || exception is UnauthorizedAccessException) { return result; }
            foreach (GmObject obj in model.Objects)
            {
                if (obj.BufferIndex < 0 || obj.BufferIndex >= model.Buffers.Length) continue;
                Vector3[] positions = model.Buffers[obj.BufferIndex].Positions;
                foreach ((int ia, int ib, int ic) in model.ObjectTriangles(obj))
                {
                    if (ia >= positions.Length || ib >= positions.Length || ic >= positions.Length) continue;
                    Vector3 a = positions[ia], b = positions[ib], c = positions[ic];
                    if (minNormalY > 0f)
                    {
                        Vector3 normal = Vector3.Cross(b - a, c - a);
                        float length = normal.Length();
                        if (length < 1e-6f || Math.Abs(normal.Y) / length < minNormalY) continue;
                    }
                    result.Add((a, b, c));
                }
            }
            return result;
        }

        /// <summary>Writes the triangle's height at every cell centre it covers (keeping the highest), and its vertices into
        /// their own cells when <paramref name="vertices"/> (thin trunks and posts cover no centre).</summary>
        private static void Sample(float[] map, int width, int height, float minX, float minZ, float cell, Vector3 a, Vector3 b, Vector3 c, bool vertices)
        {
            int x0 = Math.Max(0, (int)Math.Floor((Math.Min(a.X, Math.Min(b.X, c.X)) - minX) / cell));
            int x1 = Math.Min(width - 1, (int)Math.Floor((Math.Max(a.X, Math.Max(b.X, c.X)) - minX) / cell));
            int z0 = Math.Max(0, (int)Math.Floor((Math.Min(a.Z, Math.Min(b.Z, c.Z)) - minZ) / cell));
            int z1 = Math.Min(height - 1, (int)Math.Floor((Math.Max(a.Z, Math.Max(b.Z, c.Z)) - minZ) / cell));
            float det = (b.Z - c.Z) * (a.X - c.X) + (c.X - b.X) * (a.Z - c.Z);
            if (Math.Abs(det) > 1e-9f)
            {
                for (int z = z0; z <= z1; z++)
                for (int x = x0; x <= x1; x++)
                {
                    float px = minX + (x + 0.5f) * cell, pz = minZ + (z + 0.5f) * cell;
                    float l1 = ((b.Z - c.Z) * (px - c.X) + (c.X - b.X) * (pz - c.Z)) / det;
                    float l2 = ((c.Z - a.Z) * (px - c.X) + (a.X - c.X) * (pz - c.Z)) / det;
                    float l3 = 1f - l1 - l2;
                    if (l1 < -1e-4f || l2 < -1e-4f || l3 < -1e-4f) continue;
                    float y = l1 * a.Y + l2 * b.Y + l3 * c.Y;
                    int i = z * width + x;
                    if (float.IsNaN(map[i]) || y > map[i]) map[i] = y;
                }
            }
            if (!vertices) return;
            foreach (Vector3 v in new[] { a, b, c })
            {
                int x = (int)Math.Floor((v.X - minX) / cell), z = (int)Math.Floor((v.Z - minZ) / cell);
                if (x < 0 || z < 0 || x >= width || z >= height) continue;
                int i = z * width + x;
                if (float.IsNaN(map[i]) || v.Y > map[i]) map[i] = v.Y;
            }
        }
    }

    /// <summary>Process-wide cache of <see cref="OpenGroundMap"/>s by client resource path and scene.</summary>
    public static class OpenGroundCache
    {
        private static readonly ConcurrentDictionary<string, ResourceLocator> Locators = new ConcurrentDictionary<string, ResourceLocator>(StringComparer.OrdinalIgnoreCase);
        private static readonly ConcurrentDictionary<(string, int), Lazy<OpenGroundMap?>> Maps = new ConcurrentDictionary<(string, int), Lazy<OpenGroundMap?>>();

        public static OpenGroundMap? Get(string? resourcePath, int sceneId)
        {
            if (string.IsNullOrEmpty(resourcePath) || sceneId <= 0) return null;
            string root = resourcePath!;
            return Maps.GetOrAdd((root.ToLowerInvariant(), sceneId), key => new Lazy<OpenGroundMap?>(() =>
            {
                ResourceLocator locator = Locators.GetOrAdd(root, path => new ResourceLocator(path));
                lock (locator) return OpenGroundMap.Build(locator, sceneId);
            })).Value;
        }
    }
}
