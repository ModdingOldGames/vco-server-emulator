using System;
using System.Collections.Concurrent;
using System.Numerics;
using OpenVCO.Formats.Models;
using OpenVCO.Formats.Scenes;

namespace OpenVCO.Formats.Navigation
{
    /// <summary>
    /// The highest surface over every half-metre of a town, seen from the sky: rain lands there and not below it
    /// (docs/city-weather.md "Roofs"). Never changed once made, so any thread may ask.
    /// </summary>
    public sealed class RoofMap
    {
        public const float Cell = 0.5f;
        /// <summary>Metres around the walkable ground that the map still covers (what a camera looks at from the street).</summary>
        public const float Margin = 30f;
        /// <summary>Something this far over a point is a roof over it (less is the ground, a step, a table).</summary>
        public const float Clearance = 1.6f;
        /// <summary>Nothing over this height keeps rain off: sky pieces and backdrops.</summary>
        private const float Highest = 90f;

        private readonly float[] _top;

        public float MinX { get; }
        public float MinZ { get; }
        public int Width { get; }
        public int Height { get; }

        /// <summary>Row by row from (MinX, MinZ): the height of the top surface, NaN where there is none.</summary>
        public ReadOnlySpan<float> Tops => _top;

        private RoofMap(NavGrid grid)
        {
            MinX = grid.MinX - Margin;
            MinZ = grid.MinZ - Margin;
            Width = (int)MathF.Ceiling((grid.Width * grid.CellSize + 2 * Margin) / Cell);
            Height = (int)MathF.Ceiling((grid.Height * grid.CellSize + 2 * Margin) / Cell);
            _top = new float[Width * Height];
            Array.Fill(_top, float.NaN);
        }

        /// <summary>Height of the top surface at a point; NaN outside the map and where there is none.</summary>
        public float TopAt(float x, float z)
        {
            int cx = (int)MathF.Floor((x - MinX) / Cell), cz = (int)MathF.Floor((z - MinZ) / Cell);
            return cx < 0 || cz < 0 || cx >= Width || cz >= Height ? float.NaN : _top[cz * Width + cx];
        }

        /// <summary>Whether something keeps the rain off a point (its height is that of the ground there).</summary>
        public bool Sheltered(float x, float y, float z) => TopAt(x, z) > y + Clearance; // false for NaN

        private static readonly ConcurrentDictionary<(string, int), Lazy<RoofMap?>> Cache = new ConcurrentDictionary<(string, int), Lazy<RoofMap?>>();

        /// <summary>The scene's roofs, read once; null without a walk patch or scene file.</summary>
        public static RoofMap? Get(string? resourcePath, int sceneId)
        {
            if (string.IsNullOrEmpty(resourcePath) || sceneId <= 0) return null;
            string root = resourcePath!;
            return Cache.GetOrAdd((root.ToLowerInvariant(), sceneId), key => new Lazy<RoofMap?>(() =>
            {
                try { return Read(root, sceneId); }
                catch (Exception e) when (e is System.IO.IOException || e is FormatException || e is IndexOutOfRangeException || e is ArgumentException || e is UnauthorizedAccessException) { return null; }
            })).Value;
        }

        private static RoofMap? Read(string resourcePath, int sceneId)
        {
            NavGrid? grid = SceneNavigation.ForLand(resourcePath, sceneId);
            var locator = new ResourceLocator(resourcePath);
            string? sceneFile = locator.FindScene(sceneId);
            if (grid == null || sceneFile == null) return null;
            var map = new RoofMap(grid);
            SceneDefinition scene = SceneDefinition.Load(sceneFile);
            foreach (SceneModelEntry entry in scene.Models)
            {
                if (ReferenceEquals(entry, scene.WalkPatch) || !entry.Visible) continue;
                string technique = (entry.Technique ?? "").ToLowerInvariant(), file = (entry.FileName ?? "").ToLowerInvariant();
                if (technique.Contains("water") || technique.Contains("sea") || technique.Contains("sky") || file.StartsWith("water", StringComparison.Ordinal)
                    || file == "locator" || file.StartsWith("walk", StringComparison.Ordinal) || file.StartsWith("sky", StringComparison.Ordinal)
                    || file.StartsWith("sound", StringComparison.Ordinal)) continue;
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
                        if (a < p.Length && b < p.Length && c < p.Length) map.Lay(p[a], p[b], p[c]);
                }
            }
            return map;
        }

        /// <summary>Raises every cell whose middle lies under the triangle to its height there.</summary>
        private void Lay(Vector3 a, Vector3 b, Vector3 c)
        {
            if (MathF.Max(a.Y, MathF.Max(b.Y, c.Y)) > Highest) return;
            float area = (b.X - a.X) * (c.Z - a.Z) - (c.X - a.X) * (b.Z - a.Z);
            if (MathF.Abs(area) < 1e-5f) return; // a wall
            int x0 = Math.Max(0, (int)MathF.Ceiling((MathF.Min(a.X, MathF.Min(b.X, c.X)) - MinX) / Cell - 0.5f));
            int x1 = Math.Min(Width - 1, (int)MathF.Floor((MathF.Max(a.X, MathF.Max(b.X, c.X)) - MinX) / Cell - 0.5f));
            int z0 = Math.Max(0, (int)MathF.Ceiling((MathF.Min(a.Z, MathF.Min(b.Z, c.Z)) - MinZ) / Cell - 0.5f));
            int z1 = Math.Min(Height - 1, (int)MathF.Floor((MathF.Max(a.Z, MathF.Max(b.Z, c.Z)) - MinZ) / Cell - 0.5f));
            for (int cz = z0; cz <= z1; cz++)
            {
                float z = MinZ + (cz + 0.5f) * Cell;
                for (int cx = x0; cx <= x1; cx++)
                {
                    float x = MinX + (cx + 0.5f) * Cell;
                    float v = ((x - a.X) * (c.Z - a.Z) - (c.X - a.X) * (z - a.Z)) / area;
                    float w = ((b.X - a.X) * (z - a.Z) - (x - a.X) * (b.Z - a.Z)) / area;
                    if (v < -1e-4f || w < -1e-4f || v + w > 1.0001f) continue;
                    float y = a.Y + v * (b.Y - a.Y) + w * (c.Y - a.Y);
                    ref float top = ref _top[cz * Width + cx];
                    if (!(top >= y)) top = y;
                }
            }
        }
    }
}
