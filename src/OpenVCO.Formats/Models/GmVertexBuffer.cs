using System;
using System.Numerics;
using OpenVCO.Formats.IO;

namespace OpenVCO.Formats.Models
{
    /// <summary>
    /// One vertex buffer. The type word selects the layout: bit 2 = skinned (one blend weight + packed bone indices
    /// after the position), bits 0-1 = number of extra UV sets. Stride = 36 + 8*(type&amp;3) + 8*(type&gt;&gt;2):
    /// <code>
    /// type 0: pos(12) normal(12) color(4) uv0(8)                        = 36  (D3DFVF_XYZ|NORMAL|DIFFUSE|TEX1)
    /// type 1: ... uv0 uv1                                                = 44  (TEX2)
    /// type 3: ... uv0..uv3                                               = 60  (TEX4)
    /// type 4: pos(12) weight(4) boneIdx(4 x u8) normal(12) color(4) uv0  = 44  (XYZB2|LASTBETA_UBYTE4)
    /// type 5: skinned + uv1                                              = 52
    /// </code>
    /// </summary>
    public sealed class GmVertexBuffer
    {
        public int Type { get; set; }
        public int Stride { get; set; }
        public int VertexCount { get; set; }
        public Vector3[] Positions { get; set; } = Array.Empty<Vector3>();
        public Vector3[] Normals { get; set; } = Array.Empty<Vector3>();
        /// <summary>D3DCOLOR (0xAARRGGBB). Overwritten by a .col file when the client applies baked lighting.</summary>
        public uint[] Colors { get; set; } = Array.Empty<uint>();
        /// <summary>UV sets (D3D convention: v=0 at the top of the image).</summary>
        public Vector2[][] UVs { get; set; } = Array.Empty<Vector2[]>();
        /// <summary>Skinned only: weight of <see cref="BoneIndices"/>[i*4+0]; the second bone gets 1 - weight.</summary>
        public float[]? BlendWeights { get; set; }
        /// <summary>Skinned only: 4 bytes per vertex; bytes 0 and 1 are skeleton bone indices (2-bone skinning).</summary>
        public byte[]? BoneIndices { get; set; }
        /// <summary>The weights of all four <see cref="BoneIndices"/> of each vertex, strongest first, or null: only our own models
        /// have them. A 0.70 file holds two bones, and <see cref="BlendWeights"/> stays the share of the first of the two strongest.</summary>
        public float[]? FourWeights { get; set; }
        /// <summary>The untouched vertex bytes.</summary>
        public byte[] Raw { get; set; } = Array.Empty<byte>();

        public bool IsSkinned => (Type & 4) != 0;
        public int UVSetCount => 1 + (Type & 3);

        public static int StrideOf(int type) => 36 + 8 * (type & 3) + 8 * (type >> 2);

        internal static GmVertexBuffer Read(BinaryCursor c, int type, int bytes)
        {
            if (type < 0 || type > 7) throw new FormatException($"Unsupported GM vertex type {type}.");
            int stride = StrideOf(type);
            if (bytes % stride != 0) throw new FormatException($"Vertex buffer of {bytes} bytes is not a multiple of stride {stride} (type {type}).");
            var raw = c.ReadBytes(bytes, "vertex buffer");
            int count = bytes / stride;
            var buffer = new GmVertexBuffer
            {
                Type = type,
                Stride = stride,
                VertexCount = count,
                Raw = raw,
                Positions = new Vector3[count],
                Normals = new Vector3[count],
                Colors = new uint[count],
                UVs = new Vector2[1 + (type & 3)][],
            };
            for (int s = 0; s < buffer.UVs.Length; s++) buffer.UVs[s] = new Vector2[count];
            bool skinned = (type & 4) != 0;
            if (skinned)
            {
                buffer.BlendWeights = new float[count];
                buffer.BoneIndices = new byte[count * 4];
            }
            var span = new ReadOnlySpan<byte>(raw);
            for (int i = 0; i < count; i++)
            {
                int o = i * stride;
                buffer.Positions[i] = BinaryCursor.Vector3At(span, o);
                o += 12;
                if (skinned)
                {
                    buffer.BlendWeights![i] = BinaryCursor.SingleAt(span, o);
                    for (int k = 0; k < 4; k++) buffer.BoneIndices![i * 4 + k] = raw[o + 4 + k];
                    o += 8;
                }
                buffer.Normals[i] = BinaryCursor.Vector3At(span, o);
                buffer.Colors[i] = BinaryCursor.UInt32At(span, o + 12);
                o += 16;
                for (int s = 0; s < buffer.UVs.Length; s++)
                {
                    buffer.UVs[s][i] = new Vector2(BinaryCursor.SingleAt(span, o), BinaryCursor.SingleAt(span, o + 4));
                    o += 8;
                }
            }
            return buffer;
        }
    }
}
