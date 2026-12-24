using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using OpenVCO.Formats.Models;
using OpenVCO.Formats.Scenes;

namespace OpenVCO.Formats.Navigation
{
    /// <summary>A place to sit: where the hips go (Y = seat top), which way the sitter faces, and the open floor point in front
    /// of it where one stands before sitting down and after getting up.</summary>
    public sealed class SeatPlace
    {
        public int Index { get; set; }
        public float X { get; set; }
        public float Y { get; set; }
        public float Z { get; set; }
        /// <summary>Facing of the sitter, tenths of a degree (the protocol's orient: 0 = +Z, atan2(dx, dz)).</summary>
        public int Heading { get; set; }
        /// <summary>"bench", "chair", "stool" (a seat with no table or back found), "floor" (a place on the floor at a low table:
        /// Edo, floor seating), or "authored".</summary>
        public string Kind { get; set; } = "";
        /// <summary>Height of the seat top above the floor in front of it (m).</summary>
        public float Rise { get; set; }
        public float StandX { get; set; }
        public float StandZ { get; set; }
        /// <summary>A table in front of the seat (a drinker's seat).</summary>
        public bool AtTable { get; set; }
        /// <summary>A step of a flight of stairs, no seat (SeatFinder.Find drops it).</summary>
        internal bool OnStair { get; set; }

        public override string ToString() => $"{Kind} {Index} ({X:F2}, {Y:F2}, {Z:F2}) facing {Heading / 10}";
    }

    /// <summary>
    /// Finds seats in a scene's own geometry (OpenVCO addition, docs/city-life.md "Seats"). The 0.70 scenes carry no seat
    /// data; their furniture is plain mesh (tavern benches and chairs are separate models such as SCENE/026/004/yizi.gm,
    /// "yizi" = chair). A seat is a small flat, upward-facing patch of mesh (welded triangles, normal within 25 degrees of
    /// up, height spread under 6 cm) 0.33-0.72 m above the walk patch below it, not itself walkable floor, 0.22-0.7 m
    /// deep and up to 3.2 m long. A long patch is a bench and seats one person per 0.6 m; a short one is a chair or stool.
    /// The sitter faces a table (a flat patch 0.62-1.1 m above the floor) within 1.3 m in front, else away from a back
    /// rest (geometry rising 0.3 m over the seat just behind it), else the open walkable side. Every seat needs a walkable
    /// floor point within 1 m in front of it. Seats closer than 0.5 m to one another are merged.
    /// </summary>
    public static class SeatFinder
    {
        public const float MinRise = 0.33f, MaxRise = 0.72f, MinDepth = 0.22f, MaxDepth = 0.7f, MaxLength = 3.2f, BenchPitch = 0.6f;
        public const float TableMin = 0.62f, TableMax = 1.1f;
        /// <summary>A low table (floor seating): both sides at least this (m), 0.3-0.56 m high; floor places this far from its edge.</summary>
        private const float LowTableSide = 0.55f, FloorGap = 0.42f;

        private static readonly System.Collections.Concurrent.ConcurrentDictionary<(string, int), Lazy<List<SeatPlace>>> Cache =
            new System.Collections.Concurrent.ConcurrentDictionary<(string, int), Lazy<List<SeatPlace>>>();

        /// <summary><see cref="Find"/>, once per resource folder and scene (thread-safe); empty when the scene has none.</summary>
        public static IReadOnlyList<SeatPlace> Get(string? resourcePath, int sceneId)
        {
            if (string.IsNullOrEmpty(resourcePath) || sceneId <= 0) return Array.Empty<SeatPlace>();
            string root = resourcePath!;
            return Cache.GetOrAdd((root.ToLowerInvariant(), sceneId), key => new Lazy<List<SeatPlace>>(() =>
            {
                try { return Find(root, sceneId); }
                catch (Exception e) when (e is System.IO.IOException || e is FormatException || e is IndexOutOfRangeException
                    || e is ArgumentException || e is UnauthorizedAccessException || e is System.IO.InvalidDataException) { return new List<SeatPlace>(); }
            })).Value;
        }

        private sealed class Patch
        {
            public float MinX = float.MaxValue, MaxX = float.MinValue, MinZ = float.MaxValue, MaxZ = float.MinValue, MinY = float.MaxValue, MaxY = float.MinValue;
            public Vector2 Axis = Vector2.UnitX;
            public float Length, Depth;
            public Vector2 Center;
        }

        private static readonly System.Collections.Concurrent.ConcurrentDictionary<(string, int), Lazy<StandingGround?>> Grounds =
            new System.Collections.Concurrent.ConcurrentDictionary<(string, int), Lazy<StandingGround?>>();

        /// <summary>The scene's standing ground; an interior whose walk patch lies near y = 0 (Edo, Seoul, Beijing taverns) reads
        /// as sea level to the movement grid, so its land grid (<see cref="SceneNavigation.ForLand"/>) is used.</summary>
        public static StandingGround? GroundOf(string resourcePath, int sceneId)
            => StandingGround.Get(resourcePath, sceneId) ?? Grounds.GetOrAdd((resourcePath.ToLowerInvariant(), sceneId), _ => new Lazy<StandingGround?>(() =>
                SceneNavigation.ForLand(resourcePath, sceneId) is NavGrid grid ? StandingGround.ForGrid(resourcePath, sceneId, grid) : null)).Value;

        /// <summary>The seats of a land scene (none without a walk patch).</summary>
        public static List<SeatPlace> Find(string resourcePath, int sceneId)
        {
            var result = new List<SeatPlace>();
            StandingGround? ground = GroundOf(resourcePath, sceneId);
            if (ground == null) return result;
            var locator = new ResourceLocator(resourcePath);
            string? sceneFile = locator.FindScene(sceneId);
            if (sceneFile == null) return result;
            SceneDefinition scene = SceneDefinition.Load(sceneFile);
            var seats = new List<Patch>();
            var tables = new List<Patch>();
            var lowTables = new List<(Patch Table, float Floor)>();
            var treads = new List<Patch>();
            foreach (SceneModelEntry entry in scene.Models)
            {
                if (ReferenceEquals(entry, scene.WalkPatch) || !entry.Visible) continue;
                string technique = (entry.Technique ?? "").ToLowerInvariant();
                string file = (entry.FileName ?? "").ToLowerInvariant();
                if (technique.Contains("water") || technique.Contains("sea") || technique.Contains("sky") || file.StartsWith("water", StringComparison.Ordinal)
                    || file == "locator" || file.StartsWith("walk", StringComparison.Ordinal) || file.StartsWith("sky", StringComparison.Ordinal)) continue;
                (string Path, string Folder)? found = locator.FindSceneModel(entry);
                if (found == null) continue;
                GmModel model;
                try { model = GmModel.Load(found.Value.Path); }
                catch (Exception e) when (e is System.IO.IOException || e is FormatException || e is IndexOutOfRangeException || e is ArgumentException) { continue; }
                foreach (Patch patch in FlatPatches(model))
                {
                    if (patch.Length >= 0.5f && patch.Depth >= 0.12f) treads.Add(patch);
                    float? floor = FloorBelow(ground, patch);
                    if (floor == null) continue;
                    float rise = patch.MaxY - floor.Value;
                    if (patch.Depth >= LowTableSide && patch.Length >= LowTableSide && patch.Length <= 1.6f && rise >= 0.3f && rise <= 0.56f)
                        lowTables.Add((patch, floor.Value));
                    else if (patch.Depth >= MinDepth && patch.Depth <= MaxDepth && patch.Length <= MaxLength && rise >= MinRise && rise <= MaxRise)
                        seats.Add(patch);
                    else if (rise >= TableMin && rise <= TableMax && patch.Depth >= 0.4f && patch.Length <= 6f) tables.Add(patch);
                }
            }
            foreach (Patch patch in seats) Place(ground, patch, tables, treads, result);
            // floor seating (Edo, Seoul): places on the floor round low tables, in a scene with (next to) no chairs or benches
            foreach ((Patch table, float floor) in lowTables)
                if (result.Count(s => s.Kind != "floor") < 4) PlaceFloor(ground, table, floor, result);
            // merge near duplicates (two-sided planks, overlapping models)
            var kept = new List<SeatPlace>();
            foreach (SeatPlace s in result.OrderBy(s => s.AtTable ? 0 : 1))
                if (!kept.Any(k => (k.X - s.X) * (k.X - s.X) + (k.Z - s.Z) * (k.Z - s.Z) < 0.25f)) kept.Add(s);
            kept.RemoveAll(s => s.OnStair); // only now: else the step beside it, merged away so far, would come up
            kept.Sort((a, b) => a.X != b.X ? a.X.CompareTo(b.X) : a.Z.CompareTo(b.Z));
            for (int i = 0; i < kept.Count; i++) kept[i].Index = i;
            return kept;
        }

        /// <summary>Diagnostics (OpenVCO.Dump seats --surfaces): every flat patch of the scene with its rise over the floor.</summary>
        public static List<(float X, float Z, float Y, float Rise, float Length, float Depth)> Surfaces(string resourcePath, int sceneId)
        {
            var list = new List<(float, float, float, float, float, float)>();
            StandingGround? ground = GroundOf(resourcePath, sceneId);
            var locator = new ResourceLocator(resourcePath);
            string? sceneFile = locator.FindScene(sceneId);
            if (ground == null || sceneFile == null) return list;
            foreach (SceneModelEntry entry in SceneDefinition.Load(sceneFile).Models)
            {
                (string Path, string Folder)? found = locator.FindSceneModel(entry);
                if (found == null || !entry.Visible) continue;
                foreach (Patch p in FlatPatches(GmModel.Load(found.Value.Path)))
                {
                    float? f = ground.FloorAt(p.Center.X, p.Center.Y);
                    if (p.Length > 4f) continue;
                    list.Add((p.Center.X, p.Center.Y, p.MaxY, f == null ? float.NaN : p.MaxY - f.Value, p.Length, p.Depth));
                }
            }
            return list;
        }

        private static float? FloorBelow(StandingGround ground, Patch p)
        {
            float best = float.NaN;
            foreach ((float x, float z) in new[] { (p.Center.X, p.Center.Y), (p.MinX - 0.4f, p.Center.Y), (p.MaxX + 0.4f, p.Center.Y), (p.Center.X, p.MinZ - 0.4f), (p.Center.X, p.MaxZ + 0.4f) })
            {
                float? f = ground.FloorAt(x, z);
                if (f == null || f.Value > p.MaxY) continue;
                if (float.IsNaN(best) || f.Value > best) best = f.Value;
            }
            if (float.IsNaN(best)) return null;
            // the patch is walkable floor itself (a step, a quay edge): not a seat
            float? under = ground.FloorAt(p.Center.X, p.Center.Y);
            if (under != null && Math.Abs(under.Value - p.MaxY) < 0.2f && ground.Grid.IsWalkable(p.Center.X, p.Center.Y)) return null;
            return best;
        }

        private static void Place(StandingGround ground, Patch p, List<Patch> tables, List<Patch> treads, List<SeatPlace> into)
        {
            Vector2 axis = p.Axis, side = new Vector2(-axis.Y, axis.X);
            int count = p.Length >= 1.0f ? Math.Max(1, (int)Math.Floor((p.Length + 0.1f) / BenchPitch)) : 1;
            string kind = count > 1 ? "bench" : "chair";
            for (int i = 0; i < count; i++)
            {
                float along = count == 1 ? 0 : (i - (count - 1) / 2f) * (p.Length / count);
                Vector2 at = p.Center + axis * along;
                // facing: a table in front, else away from a back rest, else the open walkable side
                Vector2? face = null;
                bool atTable = false;
                foreach (Vector2 dir in new[] { side, -side, axis, -axis })
                {
                    if (count > 1 && Math.Abs(Vector2.Dot(dir, axis)) > 0.5f) continue;
                    foreach (Patch t in tables)
                    {
                        Vector2 probe = at + dir * 0.75f;
                        if (probe.X >= t.MinX - 0.25f && probe.X <= t.MaxX + 0.25f && probe.Y >= t.MinZ - 0.25f && probe.Y <= t.MaxZ + 0.25f && t.MinY > p.MaxY + 0.1f)
                        { face = dir; atTable = true; break; }
                    }
                    if (face != null) break;
                }
                OpenGroundMap? map = ground.Ground;
                if (face == null && map != null)
                {
                    foreach (Vector2 dir in new[] { side, -side, axis, -axis })
                    {
                        if (count > 1 && Math.Abs(Vector2.Dot(dir, axis)) > 0.5f) continue;
                        Vector2 back = at - dir * 0.35f;
                        (int bx, int bz) = map.Cell(back.X, back.Y);
                        float top = map.Top(bx, bz);
                        if (!float.IsNaN(top) && top > p.MaxY + 0.3f && top < p.MaxY + 1.4f) { face = dir; break; }
                    }
                }
                Vector2? stand = null;
                // at a table the sitter gets up on the open side, away from the table (the floor in front is under its top)
                foreach (Vector2 dir in face == null ? new[] { side, -side, axis, -axis } : atTable ? new[] { -face.Value } : new[] { face.Value })
                {
                    if (face == null && count > 1 && Math.Abs(Vector2.Dot(dir, axis)) > 0.5f) continue;
                    for (float d = 0.55f; d <= 1.0f && stand == null; d += 0.15f)
                    {
                        Vector2 s = at + dir * (d + p.Depth * 0.5f);
                        if (!ground.Grid.IsWalkable(s.X, s.Y)) continue;
                        stand = s;
                        face ??= dir;
                    }
                    if (stand != null) break;
                }
                if (stand == null && face != null && atTable)
                {
                    // at a table with no room behind: get up sideways along the bench, else towards the table
                    foreach (Vector2 dir in new[] { axis, -axis, face.Value })
                    {
                        for (float d = 0.5f; d <= 1.6f && stand == null; d += 0.2f)
                        {
                            Vector2 s = at + dir * (d + (count > 1 ? p.Length * 0.5f : 0));
                            if (ground.Grid.IsWalkable(s.X, s.Y)) stand = s;
                        }
                        if (stand != null) break;
                    }
                }
                if (stand == null || face == null) continue;
                float floor = ground.FloorAt(stand.Value.X, stand.Value.Y) ?? p.MaxY - 0.45f;
                double deg = Math.Atan2(face.Value.X, face.Value.Y) * 180 / Math.PI;
                into.Add(new SeatPlace
                {
                    X = (float)Math.Round(at.X, 2), Z = (float)Math.Round(at.Y, 2), Y = (float)Math.Round(p.MaxY, 2),
                    Heading = ((int)Math.Round(deg * 10) % 3600 + 3600) % 3600,
                    Kind = atTable || count > 1 ? kind : (kind == "chair" ? "stool" : kind),
                    Rise = (float)Math.Round(p.MaxY - floor, 2),
                    StandX = (float)Math.Round(stand.Value.X, 2), StandZ = (float)Math.Round(stand.Value.Y, 2),
                    AtTable = atTable,
                    OnStair = !atTable && IsStair(p, at, face.Value, floor, treads),
                });
            }
        }

        /// <summary>The "bench" is a step of a flight of stairs: where the shins and boots would be lies the next tread, over the floor
        /// one stands on and under the seat.</summary>
        private static bool IsStair(Patch p, Vector2 at, Vector2 face, float floor, List<Patch> treads)
        {
            foreach (Patch t in treads)
            {
                if (t == p || t.MaxY < floor + 0.08f || t.MaxY > p.MaxY - 0.08f) continue;
                foreach (float d in new[] { 0.1f, 0.25f, 0.4f })
                {
                    Vector2 q = at + face * (p.Depth * 0.5f + d) - t.Center;
                    if (Math.Abs(Vector2.Dot(q, t.Axis)) <= t.Length * 0.5f && Math.Abs(Vector2.Dot(q, new Vector2(-t.Axis.Y, t.Axis.X))) <= t.Depth * 0.5f) return true;
                }
            }
            return false;
        }

        /// <summary>Floor places on each open side of a low table (a Japanese or Korean tavern: patrons sit on the floor), facing it,
        /// with a stand point further out.</summary>
        private static void PlaceFloor(StandingGround ground, Patch t, float floor, List<SeatPlace> into)
        {
            float hx = (t.MaxX - t.MinX) * 0.5f, hz = (t.MaxZ - t.MinZ) * 0.5f;
            var centre = new Vector2((t.MinX + t.MaxX) * 0.5f, (t.MinZ + t.MaxZ) * 0.5f);
            foreach ((Vector2 dir, float half, float along) in new[] { (Vector2.UnitX, hx, hz), (-Vector2.UnitX, hx, hz), (Vector2.UnitY, hz, hx), (-Vector2.UnitY, hz, hx) })
            // a long side seats one per 0.9 m (up to three), spread along it
            for (int k = 0, n = Math.Max(1, Math.Min(3, (int)Math.Floor((2f * along + 0.2f) / 0.9f))); k < n; k++)
            {
                Vector2 side = new Vector2(-dir.Y, dir.X);
                Vector2 at = centre + dir * (half + FloorGap) + side * ((k - (n - 1) * 0.5f) * (2f * along / n));
                // the floor must be there (a tatami platform may lie off the movement grid: the sitter is set down, not walked)
                float? y = ground.FloorAt(at.X, at.Y);
                if (y == null || Math.Abs(y.Value - floor) > 0.15f) continue;
                Vector2? stand = null;
                for (float d = 0.5f; d <= 2.0f && stand == null; d += 0.25f)
                {
                    Vector2 s = at + dir * d;
                    if (ground.Grid.IsWalkable(s.X, s.Y)) stand = s;
                }
                if (stand == null) continue;
                double deg = Math.Atan2(-dir.X, -dir.Y) * 180 / Math.PI;
                into.Add(new SeatPlace
                {
                    X = (float)Math.Round(at.X, 2), Z = (float)Math.Round(at.Y, 2), Y = (float)Math.Round(y.Value, 2),
                    Heading = ((int)Math.Round(deg * 10) % 3600 + 3600) % 3600,
                    Kind = "floor",
                    Rise = 0f,
                    StandX = (float)Math.Round(stand.Value.X, 2), StandZ = (float)Math.Round(stand.Value.Y, 2),
                    AtTable = true,
                });
            }
        }

        /// <summary>Connected groups of upward-facing triangles of one model whose heights agree within 6 cm.</summary>
        private static IEnumerable<Patch> FlatPatches(GmModel model)
        {
            foreach (GmObject obj in model.Objects)
            {
                if (obj.BufferIndex < 0 || obj.BufferIndex >= model.Buffers.Length) continue;
                Vector3[] pos = model.Buffers[obj.BufferIndex].Positions;
                var tris = new List<(int A, int B, int C)>();
                foreach ((int a, int b, int c) in model.ObjectTriangles(obj))
                {
                    if (a >= pos.Length || b >= pos.Length || c >= pos.Length) continue;
                    Vector3 n = Vector3.Cross(pos[b] - pos[a], pos[c] - pos[a]);
                    float len = n.Length();
                    if (len < 1e-7f || n.Y / len < 0.9f) continue;
                    // skip big ground slabs and sky
                    float ex = Math.Max(Math.Abs(pos[a].X - pos[b].X), Math.Max(Math.Abs(pos[a].X - pos[c].X), Math.Abs(pos[b].X - pos[c].X)));
                    float ez = Math.Max(Math.Abs(pos[a].Z - pos[b].Z), Math.Max(Math.Abs(pos[a].Z - pos[c].Z), Math.Abs(pos[b].Z - pos[c].Z)));
                    if (ex > 6f || ez > 6f) continue;
                    tris.Add((a, b, c));
                }
                if (tris.Count == 0) continue;
                // weld by position (1 cm) and union triangles that share a welded vertex
                var weld = new Dictionary<(int, int, int), int>();
                int Key(int i)
                {
                    Vector3 v = pos[i];
                    var k = ((int)Math.Round(v.X * 100), (int)Math.Round(v.Y * 100), (int)Math.Round(v.Z * 100));
                    if (!weld.TryGetValue(k, out int id)) weld[k] = id = weld.Count;
                    return id;
                }
                var parent = new List<int>();
                int Root(int x) { while (parent[x] != x) { parent[x] = parent[parent[x]]; x = parent[x]; } return x; }
                var triIds = new (int, int, int)[tris.Count];
                for (int t = 0; t < tris.Count; t++)
                {
                    int ka = Key(tris[t].A), kb = Key(tris[t].B), kc = Key(tris[t].C);
                    while (parent.Count < weld.Count) parent.Add(parent.Count);
                    triIds[t] = (ka, kb, kc);
                    int ra = Root(ka), rb = Root(kb), rc = Root(kc);
                    parent[rb] = ra; parent[Root(rc)] = Root(ra);
                }
                var groups = new Dictionary<int, List<int>>();
                for (int t = 0; t < tris.Count; t++)
                {
                    int r = Root(triIds[t].Item1);
                    if (!groups.TryGetValue(r, out List<int>? list)) groups[r] = list = new List<int>();
                    list.Add(t);
                }
                foreach (List<int> group in groups.Values)
                {
                    var p = new Patch();
                    var points = new List<Vector2>();
                    foreach (int t in group)
                        foreach (int i in new[] { tris[t].A, tris[t].B, tris[t].C })
                        {
                            Vector3 v = pos[i];
                            p.MinX = Math.Min(p.MinX, v.X); p.MaxX = Math.Max(p.MaxX, v.X);
                            p.MinZ = Math.Min(p.MinZ, v.Z); p.MaxZ = Math.Max(p.MaxZ, v.Z);
                            p.MinY = Math.Min(p.MinY, v.Y); p.MaxY = Math.Max(p.MaxY, v.Y);
                            points.Add(new Vector2(v.X, v.Z));
                        }
                    if (p.MaxY - p.MinY > 0.06f) continue;
                    // principal axis of the patch (benches stand at any angle)
                    Vector2 mean = Vector2.Zero;
                    foreach (Vector2 q in points) mean += q;
                    mean /= points.Count;
                    float sxx = 0, szz = 0, sxz = 0;
                    foreach (Vector2 q in points) { Vector2 d = q - mean; sxx += d.X * d.X; szz += d.Y * d.Y; sxz += d.X * d.Y; }
                    double angle = 0.5 * Math.Atan2(2 * sxz, sxx - szz);
                    var axis = new Vector2((float)Math.Cos(angle), (float)Math.Sin(angle));
                    var side = new Vector2(-axis.Y, axis.X);
                    float a0 = float.MaxValue, a1 = float.MinValue, s0 = float.MaxValue, s1 = float.MinValue;
                    foreach (Vector2 q in points)
                    {
                        float u = Vector2.Dot(q, axis), w = Vector2.Dot(q, side);
                        a0 = Math.Min(a0, u); a1 = Math.Max(a1, u); s0 = Math.Min(s0, w); s1 = Math.Max(s1, w);
                    }
                    p.Length = a1 - a0; p.Depth = s1 - s0;
                    if (p.Depth > p.Length) { (p.Length, p.Depth) = (p.Depth, p.Length); (axis, side) = (side, -axis); float t0 = a0, t1 = a1; a0 = s0; a1 = s1; s0 = -t1; s1 = -t0; }
                    p.Axis = axis;
                    p.Center = axis * ((a0 + a1) / 2) + side * ((s0 + s1) / 2);
                    yield return p;
                }
            }
        }
    }
}
