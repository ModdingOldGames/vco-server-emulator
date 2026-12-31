using System;
using System.Collections.Generic;
using System.Numerics;
using OpenVCO.Formats.Models;

namespace OpenVCO.Formats.Trails
{
    /// <summary>Triangles that share a picture, where they stand (x east, y up, z north). Corners go clockwise seen from the front, as in
    /// the 0.70 models and in Unity; v grows downwards in the picture, as in the 0.70 models.</summary>
    public sealed class TrailMesh
    {
        /// <summary>Name of a 0.70 texture and the folders it is looked for in, "SCENE/024/001;SCENE".</summary>
        public string Texture = "", Folders = "";
        /// <summary>Transparent parts of the picture are holes; both sides are drawn; the corners' alpha lays it softly over what is
        /// behind; the camera stops at it.</summary>
        public bool Cutout, TwoSided, Soft, Camera;
        /// <summary>Which states of the map it is there in, as a room writes conditions ("slab=there"); "" = always.</summary>
        public string When = "";
        /// <summary>Above 0: the picture is laid on from the sides, this many metres of the map wide, and the drawing works out where
        /// from the place alone (a cliff). Never written to a file.</summary>
        public float Side;
        public readonly List<Vector3> Pos = new List<Vector3>(), Nrm = new List<Vector3>();
        public readonly List<Vector2> Uv = new List<Vector2>();
        /// <summary>The baked light, twice what multiplies the picture (128 = as painted), and the alpha.</summary>
        public readonly List<uint> Rgba = new List<uint>();
        public readonly List<int> Index = new List<int>();

        public int Add(Vector3 p, Vector3 n, Vector2 uv) { Pos.Add(p); Nrm.Add(n); Uv.Add(uv); return Pos.Count - 1; }
        public void Tri(int a, int b, int c) { Index.Add(a); Index.Add(b); Index.Add(c); }

        public static uint Pack(Vector3 light, float alpha = 1)
        {
            static uint B(float v) => (uint)(Math.Max(0, Math.Min(1, v)) * 255 + 0.5f);
            return B(light.X) | B(light.Y) << 8 | B(light.Z) << 16 | B(alpha) << 24;
        }

        public static Vector4 Unpack(uint c) => new Vector4((c & 255) / 255f, (c >> 8 & 255) / 255f, (c >> 16 & 255) / 255f, (c >> 24) / 255f);
    }

    /// <summary>A 0.70 model, or a thing cut out of a 0.70 scene, that a map of ours uses. Nothing of it is shipped: the maker and the
    /// game read it from the player's own install, both with this code, so that corner n is the same corner in both.</summary>
    public sealed class TrailThing
    {
        /// <summary>"object/4000118.gm", "scene/024/999/tree.gm".</summary>
        public string Model = "";
        public string Folders = "";
        /// <summary>The box a thing is cut out with; size zero = the whole model.</summary>
        public Vector3 Center, Size;

        public string Key => Model + "|" + Center + "|" + Size;

        /// <summary>The thing standing on the ground round its middle (cut things) or as the file has it (whole models).</summary>
        public List<TrailMesh> Load(ResourceLocator game)
        {
            string? path = game.FindModel(Model);
            if (path == null) throw new FormatException("no model " + Model);
            GmModel gm = GmModel.Load(path);
            bool cut = Size != Vector3.Zero;
            Vector3 lo = Center - Size / 2 - new Vector3(0.02f), hi = Center + Size / 2 + new Vector3(0.02f), foot = cut ? new Vector3(Center.X, Center.Y - Size.Y / 2, Center.Z) : Vector3.Zero;
            var result = new List<TrailMesh>();
            var by = new Dictionary<string, TrailMesh>();
            foreach (GmObject o in gm.Objects)
            {
                if (o.TriangleCount == 0 || !o.IsVisible || o.BufferIndex >= gm.Buffers.Length) continue;
                GmVertexBuffer b = gm.Buffers[o.BufferIndex];
                int t = o.MaterialIndex >= 0 && o.MaterialIndex < gm.Materials.Length ? gm.Materials[o.MaterialIndex].DiffuseTexture : -1;
                string texture = t >= 0 && t < gm.Textures.Length ? gm.Textures[t] : "";
                if (!by.TryGetValue(texture, out TrailMesh? mesh)) { mesh = new TrailMesh { Texture = texture, Folders = Folders, Cutout = true, TwoSided = true }; by[texture] = mesh; }
                var at = new Dictionary<int, int>();
                int Corner(int v)
                {
                    if (at.TryGetValue(v, out int k)) return k;
                    Vector3 n = b.Normals.Length > v ? b.Normals[v] : Vector3.UnitY;
                    Vector2 uv = b.UVs.Length > 0 && b.UVs[0].Length > v ? b.UVs[0][v] : Vector2.Zero;
                    return at[v] = mesh.Add(b.Positions[v] - foot, n.LengthSquared() > 1e-8f ? Vector3.Normalize(n) : Vector3.UnitY, uv);
                }
                for (int i = o.FirstTriangle * 3; i < (o.FirstTriangle + o.TriangleCount) * 3; i += 3)
                {
                    int x = o.FirstVertex + gm.Indices[i], y = o.FirstVertex + gm.Indices[i + 1], z = o.FirstVertex + gm.Indices[i + 2];
                    if (x >= b.Positions.Length || y >= b.Positions.Length || z >= b.Positions.Length) continue;
                    if (cut)
                    {
                        Vector3 m = (b.Positions[x] + b.Positions[y] + b.Positions[z]) / 3;
                        if (m.X < lo.X || m.Y < lo.Y || m.Z < lo.Z || m.X > hi.X || m.Y > hi.Y || m.Z > hi.Z) continue;
                    }
                    mesh.Tri(Corner(x), Corner(y), Corner(z));
                }
            }
            foreach (TrailMesh m in by.Values) if (m.Index.Count > 0) result.Add(m);
            if (result.Count == 0) throw new FormatException("nothing to see in " + Model);
            return result;
        }
    }
}
