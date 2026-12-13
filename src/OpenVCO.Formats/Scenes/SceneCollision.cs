using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Numerics;
using OpenVCO.Formats.Models;

namespace OpenVCO.Formats.Scenes
{
    /// <summary>
    /// The collision trees (GM collision blocks, flag 0x10 objects) of a scene's models, for line-of-sight and ground traces:
    /// the engine's trace over every entity's tree, written from its description (docs/formats.md "Collision block").
    /// Every model with a collision block counts, drawn or not: in sea scenes the drawn island (objects 0xC0F) has none and
    /// its collision is the hidden camera-patch model "small" (0xC1F, a simplified hull). Left out: the walk patch (the
    /// walkable floor, the water plane at sea), helper models (locator, sound) and water/sea techniques.
    /// </summary>
    public sealed class SceneCollision
    {
        public SceneCollision(int sceneId) => SceneId = sceneId;

        public int SceneId { get; }
        public List<GmCollision> Trees { get; } = new List<GmCollision>();
        /// <summary>Model files that contributed a tree.</summary>
        public List<string> Models { get; } = new List<string>();
        public bool IsEmpty => Trees.Count == 0;

        /// <summary>Fraction (0..1) of the segment at the first collision face it crosses, or <see cref="GmCollision.Miss"/>.</summary>
        public float Trace(Vector3 from, Vector3 to)
        {
            float best = GmCollision.Miss;
            foreach (var tree in Trees)
            {
                float t = tree.Trace(from, to, out _);
                if (t < best) best = t;
            }
            return best;
        }

        public bool LineOfSight(Vector3 from, Vector3 to) => Trace(from, to) > 1f;

        /// <summary>True when no segment of the polyline crosses the collision mesh.</summary>
        public bool PathClear(IReadOnlyList<Vector3> points)
        {
            for (int i = 1; i < points.Count; i++)
                if (!LineOfSight(points[i - 1], points[i])) return false;
            return true;
        }

        /// <summary>Highest collision surface under (x, z) between two heights, or null.</summary>
        public float? HeightAt(float x, float z, float top = 500f, float bottom = -100f)
        {
            float t = Trace(new Vector3(x, top, z), new Vector3(x, bottom, z));
            return t > 1f ? (float?)null : top + (bottom - top) * t;
        }

        public static SceneCollision Build(ResourceLocator locator, int sceneId)
        {
            var result = new SceneCollision(sceneId);
            string? sceneFile = locator.FindScene(sceneId);
            if (sceneFile == null) return result;
            try
            {
                foreach (SceneModelEntry entry in SceneDefinition.Load(sceneFile).Models)
                {
                    string name = entry.FileName.ToLowerInvariant();
                    if (name.StartsWith("walk", StringComparison.Ordinal) || name == "locator" || name.StartsWith("sound", StringComparison.Ordinal)) continue;
                    string technique = (entry.Technique ?? "").ToLowerInvariant();
                    if (technique.Contains("water") || technique.Contains("sea")) continue;
                    (string Path, string Folder)? found = locator.FindSceneModel(entry);
                    if (found == null) continue;
                    try
                    {
                        var model = GmModel.Load(found.Value.Path);
                        if (model.Collision == null || model.Collision.FaceCount == 0) continue;
                        result.Trees.Add(model.Collision);
                        result.Models.Add(found.Value.Path);
                    }
                    catch (FormatException)
                    {
                    }
                }
            }
            catch (Exception exception) when (exception is System.IO.IOException || exception is FormatException || exception is UnauthorizedAccessException)
            {
            }
            return result;
        }
    }

    /// <summary>One <see cref="SceneCollision"/> per (client install, scene), built on first use.</summary>
    public static class SceneCollisionCache
    {
        private static readonly ConcurrentDictionary<string, ResourceLocator> Locators = new ConcurrentDictionary<string, ResourceLocator>(StringComparer.OrdinalIgnoreCase);
        private static readonly ConcurrentDictionary<(string, int), Lazy<SceneCollision?>> Scenes = new ConcurrentDictionary<(string, int), Lazy<SceneCollision?>>();

        public static SceneCollision? Get(string? clientPath, int sceneId)
        {
            if (string.IsNullOrEmpty(clientPath) || sceneId <= 0) return null;
            string root = clientPath!;
            var lazy = Scenes.GetOrAdd((root.ToLowerInvariant(), sceneId), key => new Lazy<SceneCollision?>(() =>
            {
                ResourceLocator locator = Locators.GetOrAdd(root, path => new ResourceLocator(path));
                lock (locator) return SceneCollision.Build(locator, sceneId);
            }));
            return lazy.Value;
        }

        /// <summary>The scene's collision when it is built; otherwise starts building it on a worker thread and returns null at
        /// once (for callers that must not wait, e.g. a game loop holding a lock: the first calls simply see no collision).</summary>
        public static SceneCollision? GetIfReady(string? clientPath, int sceneId)
        {
            if (string.IsNullOrEmpty(clientPath) || sceneId <= 0) return null;
            string root = clientPath!;
            var lazy = Scenes.GetOrAdd((root.ToLowerInvariant(), sceneId), key => new Lazy<SceneCollision?>(() =>
            {
                ResourceLocator locator = Locators.GetOrAdd(root, path => new ResourceLocator(path));
                lock (locator) return SceneCollision.Build(locator, sceneId);
            }));
            if (lazy.IsValueCreated) return lazy.Value;
            System.Threading.Tasks.Task.Run(() => { _ = lazy.Value; });
            return null;
        }
    }
}
