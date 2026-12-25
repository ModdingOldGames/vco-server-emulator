using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Numerics;

namespace OpenVCO.Formats.Models
{
    /// <summary>
    /// Two 0.70 heads lack one corner point of the cheek, and with it every triangle around it, so one sees through the
    /// face (player report 2026-12-24, the Seville Arena Manager; the later BBO client has the same file). The heads are symmetrical, and
    /// the other cheek has the point: it is mirrored in memory after loading, and the triangles are drawn between it and the
    /// head's own edge points, with their own texture coordinates. No file is changed. All 434 people and creatures were
    /// looked at from both sides; these two are the only ones.
    /// </summary>
    public static class HeadRepairs
    {
        /// <summary>How far a mirrored edge point may lie from the head's own (m): 3205017 is not quite symmetrical.</summary>
        private const float Near = 0.01f;

        /// <summary>Head model -> the point of the whole cheek whose mirror image is missing (x, y; the head's front/back is z).</summary>
        private static readonly Dictionary<string, Vector2> Missing = new(StringComparer.OrdinalIgnoreCase)
        {
            ["320204415"] = new(-0.056f, 1.667f), // 3202044: the Arena Manager and many dockers of the East
            ["320501715"] = new(-0.057f, 1.693f), // 3205017
        };

        public static IEnumerable<string> Models => Missing.Keys;

        /// <summary>Closes the hole of a model that is in the table; gives the number of triangles added (0: not in the table,
        /// or this file has no such hole, as in an install whose files were changed).</summary>
        public static int Apply(string path, GmModel model)
        {
            if (!Missing.TryGetValue(Path.GetFileNameWithoutExtension(path), out Vector2 point)) return 0;
            if (model.Objects.Length != 1 || model.Buffers.Length != 1 || model.Buffers[0].IsSkinned) return 0;
            GmObject head = model.Objects[0];
            GmVertexBuffer buffer = model.Buffers[0];
            if (head.FirstVertex != 0 || head.VertexCount != buffer.VertexCount || (head.FirstTriangle + head.TriangleCount) * 3 != model.Indices.Length) return 0;

            bool Lone(int v) => MathF.Abs(buffer.Positions[v].X - point.X) < 0.002f && MathF.Abs(buffer.Positions[v].Y - point.Y) < 0.002f;
            var around = model.ObjectTriangles(head).Where(t => Lone(t.A) || Lone(t.B) || Lone(t.C)).ToList();
            if (around.Count == 0) return 0;

            var added = new Dictionary<int, int>(); // point of the whole cheek -> its new mirror image
            var from = new List<int>();
            var indices = new List<ushort>(model.Indices);
            foreach ((int a, int b, int c) in around)
            {
                int ma = Mirror(a), mb = Mirror(b), mc = Mirror(c);
                if (ma < 0 || mb < 0 || mc < 0) return 0;
                // a mirror image turns the other way round
                indices.Add((ushort)ma);
                indices.Add((ushort)mc);
                indices.Add((ushort)mb);
            }

            int count = buffer.VertexCount;
            buffer.Positions = Grow(buffer.Positions, v => new Vector3(-v.X, v.Y, v.Z));
            buffer.Normals = Grow(buffer.Normals, v => new Vector3(-v.X, v.Y, v.Z));
            buffer.Colors = Grow(buffer.Colors, v => v);
            for (int s = 0; s < buffer.UVs.Length; s++) buffer.UVs[s] = Grow(buffer.UVs[s], v => v);
            buffer.VertexCount = head.VertexCount = count + from.Count;
            head.TriangleCount += around.Count;
            model.Indices = indices.ToArray();
            return around.Count;

            int Mirror(int v)
            {
                if (Lone(v))
                {
                    if (!added.TryGetValue(v, out int made))
                    {
                        added[v] = made = buffer.VertexCount + from.Count;
                        from.Add(v);
                    }
                    return made;
                }
                Vector3 at = buffer.Positions[v];
                at.X = -at.X;
                Vector2 uv = buffer.UVs[0][v];
                int best = -1;
                float least = float.MaxValue;
                for (int i = 0; i < buffer.VertexCount; i++)
                {
                    float d = Vector3.Distance(buffer.Positions[i], at);
                    if (d > Near) continue;
                    // of the points in one place, the one that carries the same piece of the picture
                    float score = d + Vector2.Distance(buffer.UVs[0][i], uv);
                    if (score < least) (best, least) = (i, score);
                }
                return best;
            }

            T[] Grow<T>(T[] old, Func<T, T> mirrored) => old.Concat(from.Select(v => mirrored(old[v]))).ToArray();
        }
    }
}
