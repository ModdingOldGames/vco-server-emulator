using System;
using System.Collections.Generic;
using System.Numerics;
using OpenVCO.Formats.IO;

namespace OpenVCO.Formats.Models
{
    /// <summary>
    /// One 24-byte node of the GM collision tree (a BSP over the collision faces). +0x00 plane normal (3 floats),
    /// +0x0C plane distance, +0x10 a packed u32, +0x14 the first face id. Packed bits, low to high: 22 bits child base index,
    /// 1 sign bit, 1 "has left child" bit, 4 bits face count (0..15), 2 bits right-child offset (0 = none), 2 bits type.
    /// The left child (negative side of the plane, dot(n, p) - d &lt; 0) is node <see cref="ChildBase"/>; the right child
    /// (non-negative side) is node ChildBase + RightOffset. The face ids are 24-bit little-endian values stored back to back
    /// from +0x14; more than one id runs on into the bytes of the following node records (docs/formats.md, "Storm behaviour").
    /// </summary>
    public readonly struct GmCollisionNode
    {
        public GmCollisionNode(Vector3 normal, float distance, uint packed)
        {
            Normal = normal;
            Distance = distance;
            Packed = packed;
        }

        public Vector3 Normal { get; }
        public float Distance { get; }
        public uint Packed { get; }

        public int ChildBase => (int)(Packed & 0x3FFFFF);
        public bool Sign => (Packed & (1u << 22)) != 0;
        public bool HasLeft => (Packed & (1u << 23)) != 0;
        public int FaceCount => (int)((Packed >> 24) & 0xF);
        public int RightOffset => (int)((Packed >> 28) & 0x3);
        public int Type => (int)(Packed >> 30);

        /// <summary>Index of the child on the negative side of the plane, or -1.</summary>
        public int Left => HasLeft ? ChildBase : -1;
        /// <summary>Index of the child on the non-negative side of the plane, or -1.</summary>
        public int Right => RightOffset != 0 ? ChildBase + RightOffset : -1;

        /// <summary>Signed distance of a point from the node plane.</summary>
        public float SignedDistance(Vector3 p) => Vector3.Dot(Normal, p) - Distance;
    }

    /// <summary>
    /// Optional block after the vertex buffers (header flag 2, scene geometry): the collision mesh and its BSP tree.
    /// Layout: int nodeCount, int vertexCount, int faceCount, then nodeCount*24 (<see cref="GmCollisionNode"/>),
    /// vertexCount*12 (welded positions) and faceCount*9 (three 24-bit little-endian vertex indices). The faces are the
    /// triangles of the objects with flag 0x10 in file order (<see cref="GmObject.ATriangles"/> maps a face back).
    /// </summary>
    public sealed class GmCollision
    {
        public const int NodeSize = 24;
        /// <summary>The fraction <see cref="Trace"/> returns for a miss (as the engine does).</summary>
        public const float Miss = 2f;

        private GmCollisionNode[]? _decoded;
        private int[]? _faceIndices;

        /// <summary>24-byte tree node records as stored (see <see cref="GmCollisionNode"/>).</summary>
        public byte[] Nodes { get; set; } = Array.Empty<byte>();
        public int NodeCount { get; set; }
        /// <summary>Collision vertex positions.</summary>
        public Vector3[] Vectors { get; set; } = Array.Empty<Vector3>();
        /// <summary>Raw 9-byte face records.</summary>
        public byte[] Faces { get; set; } = Array.Empty<byte>();
        public int FaceCount { get; set; }

        /// <summary>Face i uses Vectors[FaceIndices[3i..3i+2]] (decoded 24-bit indices).</summary>
        public int[] FaceIndices
        {
            get
            {
                if (_faceIndices != null && _faceIndices.Length == FaceCount * 3) return _faceIndices;
                var indices = new int[FaceCount * 3];
                for (int i = 0; i < indices.Length; i++)
                    indices[i] = Faces[i * 3] | (Faces[i * 3 + 1] << 8) | (Faces[i * 3 + 2] << 16);
                return _faceIndices = indices;
            }
        }

        /// <summary>All nodes decoded (node 0 is the root).</summary>
        public GmCollisionNode[] DecodedNodes
        {
            get
            {
                if (_decoded != null && _decoded.Length == NodeCount) return _decoded;
                var nodes = new GmCollisionNode[NodeCount];
                for (int i = 0; i < NodeCount; i++)
                {
                    int at = i * NodeSize;
                    nodes[i] = new GmCollisionNode(BinaryCursor.Vector3At(Nodes, at), BinaryCursor.SingleAt(Nodes, at + 12), BinaryCursor.UInt32At(Nodes, at + 16));
                }
                return _decoded = nodes;
            }
        }

        public GmCollisionNode Node(int index) => DecodedNodes[index];

        /// <summary>The face ids stored at a node (read from +0x14 on, running into the following node records).</summary>
        public int[] NodeFaces(int index)
        {
            var node = DecodedNodes[index];
            var faces = new int[node.FaceCount];
            int at = index * NodeSize + 20;
            for (int i = 0; i < faces.Length; i++, at += 3)
            {
                if (at + 3 > Nodes.Length) throw new FormatException($"Collision node {index} face list runs past the node table.");
                faces[i] = Nodes[at] | (Nodes[at + 1] << 8) | (Nodes[at + 2] << 16);
            }
            return faces;
        }

        /// <summary>The three corners of a collision face.</summary>
        public (Vector3 A, Vector3 B, Vector3 C) Face(int face)
        {
            int[] indices = FaceIndices;
            return (Vectors[indices[face * 3]], Vectors[indices[face * 3 + 1]], Vectors[indices[face * 3 + 2]]);
        }

        /// <summary>
        /// Traces the segment from -&gt; to through the tree. Returns the fraction (0..1) of the segment at the first face
        /// it crosses, or <see cref="Miss"/> (2) when it crosses none; <paramref name="face"/> is the face id or -1.
        /// Faces are hit from either side.
        /// </summary>
        public float Trace(Vector3 from, Vector3 to, out int face)
        {
            face = -1;
            if (NodeCount == 0 || FaceCount == 0) return Miss;
            var nodes = DecodedNodes;
            double best = double.MaxValue;
            int bestFace = -1;
            var stack = new Stack<int>();
            stack.Push(0);
            var visited = new HashSet<int>();
            Vector3 dir = to - from;
            while (stack.Count > 0)
            {
                int index = stack.Pop();
                if (index < 0 || index >= nodes.Length || !visited.Add(index)) continue;
                var node = nodes[index];
                if (node.FaceCount > 0)
                    foreach (int f in NodeFaces(index))
                    {
                        if (f < 0 || f >= FaceCount) continue;
                        double t = SegmentTriangle(from, dir, f);
                        if (t >= 0 && t <= 1 && t < best) { best = t; bestFace = f; }
                    }
                float d0 = node.SignedDistance(from), d1 = node.SignedDistance(to);
                const float eps = 1e-3f;
                // the side the segment starts on is searched last (stack), so the near side pops first
                bool nearLeft = d0 < 0;
                int near = nearLeft ? node.Left : node.Right, far = nearLeft ? node.Right : node.Left;
                bool needLeft = Math.Min(d0, d1) < eps, needRight = Math.Max(d0, d1) > -eps;
                bool needFar = nearLeft ? needRight : needLeft;
                bool needNear = nearLeft ? needLeft : needRight;
                if (needFar && far >= 0) stack.Push(far);
                if (needNear && near >= 0) stack.Push(near);
            }
            face = bestFace;
            return bestFace < 0 ? Miss : (float)best;
        }

        /// <summary>Highest collision surface under (x, z) between two heights, or null (a vertical trace down).</summary>
        public float? HeightAt(float x, float z, float top, float bottom)
        {
            float t = Trace(new Vector3(x, top, z), new Vector3(x, bottom, z), out _);
            return t > 1f ? (float?)null : top + (bottom - top) * t;
        }

        /// <summary>True when nothing of the collision mesh lies on the segment.</summary>
        public bool LineOfSight(Vector3 from, Vector3 to) => Trace(from, to, out _) > 1f;

        /// <summary>Every collision face within a sphere (a tree walk keeping the sides of each plane the sphere reaches,
        /// then an exact closest-point test per face). Each face is reported once.</summary>
        public List<int> FacesInSphere(Vector3 center, float radius)
        {
            var result = new List<int>();
            if (NodeCount == 0) return result;
            var nodes = DecodedNodes;
            var seen = new HashSet<int>();
            var visited = new HashSet<int>();
            var stack = new Stack<int>();
            stack.Push(0);
            while (stack.Count > 0)
            {
                int index = stack.Pop();
                if (index < 0 || index >= nodes.Length || !visited.Add(index)) continue;
                var node = nodes[index];
                foreach (int f in NodeFaces(index))
                {
                    if (f < 0 || f >= FaceCount || !seen.Add(f)) continue;
                    var (a, b, c) = Face(f);
                    if (Vector3.DistanceSquared(ClosestPoint(center, a, b, c), center) <= radius * radius) result.Add(f);
                }
                float d = node.SignedDistance(center);
                if (d < radius && node.Left >= 0) stack.Push(node.Left);
                if (d > -radius && node.Right >= 0) stack.Push(node.Right);
            }
            return result;
        }

        /// <summary>Brute-force trace over every face (reference for tests and tiny meshes).</summary>
        public float TraceAllFaces(Vector3 from, Vector3 to, out int face)
        {
            double best = double.MaxValue;
            face = -1;
            Vector3 dir = to - from;
            for (int f = 0; f < FaceCount; f++)
            {
                double t = SegmentTriangle(from, dir, f);
                if (t >= 0 && t <= 1 && t < best) { best = t; face = f; }
            }
            return face < 0 ? Miss : (float)best;
        }

        /// <summary>Segment parameter of the crossing with a face (double-sided Moller-Trumbore), or -1.</summary>
        private double SegmentTriangle(Vector3 origin, Vector3 dir, int f)
        {
            var (a, b, c) = Face(f);
            double e1x = b.X - a.X, e1y = b.Y - a.Y, e1z = b.Z - a.Z;
            double e2x = c.X - a.X, e2y = c.Y - a.Y, e2z = c.Z - a.Z;
            double px = dir.Y * e2z - dir.Z * e2y, py = dir.Z * e2x - dir.X * e2z, pz = dir.X * e2y - dir.Y * e2x;
            double det = e1x * px + e1y * py + e1z * pz;
            if (Math.Abs(det) < 1e-12) return -1;
            double inv = 1.0 / det;
            double sx = origin.X - a.X, sy = origin.Y - a.Y, sz = origin.Z - a.Z;
            double u = (sx * px + sy * py + sz * pz) * inv;
            if (u < 0 || u > 1) return -1;
            double qx = sy * e1z - sz * e1y, qy = sz * e1x - sx * e1z, qz = sx * e1y - sy * e1x;
            double v = (dir.X * qx + dir.Y * qy + dir.Z * qz) * inv;
            if (v < 0 || u + v > 1) return -1;
            return (e2x * qx + e2y * qy + e2z * qz) * inv;
        }

        private static Vector3 ClosestPoint(Vector3 p, Vector3 a, Vector3 b, Vector3 c)
        {
            Vector3 ab = b - a, ac = c - a, ap = p - a;
            float d1 = Vector3.Dot(ab, ap), d2 = Vector3.Dot(ac, ap);
            if (d1 <= 0 && d2 <= 0) return a;
            Vector3 bp = p - b;
            float d3 = Vector3.Dot(ab, bp), d4 = Vector3.Dot(ac, bp);
            if (d3 >= 0 && d4 <= d3) return b;
            float vc = d1 * d4 - d3 * d2;
            if (vc <= 0 && d1 >= 0 && d3 <= 0) return a + ab * (d1 / (d1 - d3));
            Vector3 cp = p - c;
            float d5 = Vector3.Dot(ab, cp), d6 = Vector3.Dot(ac, cp);
            if (d6 >= 0 && d5 <= d6) return c;
            float vb = d5 * d2 - d1 * d6;
            if (vb <= 0 && d2 >= 0 && d6 <= 0) return a + ac * (d2 / (d2 - d6));
            float va = d3 * d6 - d5 * d4;
            if (va <= 0 && d4 - d3 >= 0 && d5 - d6 >= 0) return b + (c - b) * ((d4 - d3) / ((d4 - d3) + (d5 - d6)));
            float denom = 1f / (va + vb + vc);
            return a + ab * (vb * denom) + ac * (vc * denom);
        }

        internal static GmCollision Read(BinaryCursor c)
        {
            int nodes = c.ReadCount("collision node");
            int vectors = c.ReadCount("collision vector");
            int faces = c.ReadCount("collision face");
            var collision = new GmCollision
            {
                NodeCount = nodes,
                Nodes = c.ReadBytes(nodes * NodeSize, "collision nodes"),
                Vectors = new Vector3[vectors],
                FaceCount = faces,
            };
            c.Require(vectors * 12, "collision vectors");
            for (int i = 0; i < vectors; i++) collision.Vectors[i] = c.ReadVector3();
            collision.Faces = c.ReadBytes(faces * 9, "collision faces");
            return collision;
        }
    }
}
