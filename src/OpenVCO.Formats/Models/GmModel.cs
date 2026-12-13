using System;
using System.Collections.Generic;
using System.IO;
using System.Numerics;
using OpenVCO.Formats.IO;

namespace OpenVCO.Formats.Models
{
    /// <summary>
    /// A .GM model ("50.1" container: scene geometry, objects, ships, actors). Coordinates are kept exactly as
    /// stored: Direct3D left-handed, +Y up (the same handedness as Unity). See docs/formats.md for the byte layout.
    /// </summary>
    public sealed class GmModel
    {
        /// <summary>"50.1" read as a little-endian uint32.</summary>
        public const uint Magic = 0x312E3035;
        /// <summary>Header flag: an extra collision block follows the vertex buffers.</summary>
        public const uint CollisionFlag = 0x2;

        public uint Flags { get; set; }
        /// <summary>Axis-aligned bounding box size (max - min) over all vertices.</summary>
        public Vector3 BoundsSize { get; set; }
        /// <summary>Bounding box centre.</summary>
        public Vector3 BoundsCenter { get; set; }
        /// <summary>Bounding sphere radius around <see cref="BoundsCenter"/>.</summary>
        public float BoundsRadius { get; set; }

        /// <summary>Raw string table (NUL-separated names). All name fields are byte offsets into it.</summary>
        public byte[] StringTable { get; set; } = Array.Empty<byte>();
        /// <summary>The name table: offsets of every distinct string in <see cref="StringTable"/>.</summary>
        public int[] NameOffsets { get; set; } = Array.Empty<int>();
        /// <summary>Texture file names (e.g. "KA004t.tga"; the file on disk is name + ".tx").</summary>
        public string[] Textures { get; set; } = Array.Empty<string>();
        public GmMaterial[] Materials { get; set; } = Array.Empty<GmMaterial>();
        public GmLight[] Lights { get; set; } = Array.Empty<GmLight>();
        public GmLabel[] Labels { get; set; } = Array.Empty<GmLabel>();
        public GmObject[] Objects { get; set; } = Array.Empty<GmObject>();
        /// <summary>Shared 16-bit index list; triangles are consecutive triples. Indices are relative to each object's <see cref="GmObject.FirstVertex"/>.</summary>
        public ushort[] Indices { get; set; } = Array.Empty<ushort>();
        public GmVertexBuffer[] Buffers { get; set; } = Array.Empty<GmVertexBuffer>();
        /// <summary>Present when <see cref="Flags"/> has bit 1 (scene geometry): a coarse collision structure.</summary>
        public GmCollision? Collision { get; set; }

        public int TriangleCount => Indices.Length / 3;

        public int VertexCount
        {
            get
            {
                int total = 0;
                foreach (var buffer in Buffers) total += buffer.VertexCount;
                return total;
            }
        }

        public bool IsSkinned
        {
            get
            {
                foreach (var buffer in Buffers)
                    if (buffer.IsSkinned) return true;
                return false;
            }
        }

        public string GetString(int offset) => Latin1.CString(StringTable, offset);

        /// <summary>
        /// Replaces every vertex colour with the per-vertex colours from a .col file (D3DCOLOR, one uint per vertex,
        /// all buffers concatenated in order) - this is how the client applies baked scene lighting.
        /// </summary>
        public void ApplyVertexColors(uint[] colors)
        {
            if (colors.Length != VertexCount)
                throw new ArgumentException($"COL has {colors.Length} colours, model has {VertexCount} vertices.");
            int at = 0;
            foreach (var buffer in Buffers)
            {
                Array.Copy(colors, at, buffer.Colors, 0, buffer.VertexCount);
                at += buffer.VertexCount;
            }
        }

        /// <summary>
        /// The engine's COL rule (docs/formats.md, "Storm behaviour"): a .col file is applied only when its colour count
        /// equals the model's total vertex count; otherwise the whole file is ignored and the model keeps its own vertex
        /// colours. Returns false (model untouched) for a stale or damaged file.
        /// </summary>
        public bool TryApplyVertexColors(uint[] colors)
        {
            if (colors == null || colors.Length != VertexCount) return false;
            ApplyVertexColors(colors);
            return true;
        }

        /// <summary>The objects whose triangles form the collision faces (flag 0x10), in file order.</summary>
        public IEnumerable<GmObject> CollisionObjects
        {
            get
            {
                foreach (var obj in Objects)
                    if (obj.IsCollidable) yield return obj;
            }
        }

        /// <summary>Sum of the triangles of the collision objects (equals the collision block's face count).</summary>
        public int CollisionTriangleCount
        {
            get
            {
                int total = 0;
                foreach (var obj in CollisionObjects) total += obj.TriangleCount;
                return total;
            }
        }

        /// <summary>Maps a collision face id back to its object and the triangle within it, using the running totals at
        /// object +0x64 (<see cref="GmObject.ATriangles"/>). Null when out of range.</summary>
        public (GmObject Object, int Triangle)? CollisionFaceOwner(int face)
        {
            if (face < 0) return null;
            foreach (var obj in CollisionObjects)
                if (face < obj.ATriangles)
                {
                    int triangle = face - (obj.ATriangles - obj.TriangleCount);
                    return triangle >= 0 && triangle < obj.TriangleCount ? (obj, triangle) : ((GmObject, int)?)null;
                }
            return null;
        }

        /// <summary>Global triangle list of one object as absolute vertex indices into its buffer.</summary>
        public IEnumerable<(int A, int B, int C)> ObjectTriangles(GmObject obj)
        {
            for (int t = 0; t < obj.TriangleCount; t++)
            {
                int at = (obj.FirstTriangle + t) * 3;
                yield return (obj.FirstVertex + Indices[at], obj.FirstVertex + Indices[at + 1], obj.FirstVertex + Indices[at + 2]);
            }
        }

        public static GmModel Load(string path) => Read(File.ReadAllBytes(path));

        public static GmModel Read(Stream stream)
        {
            using var memory = new MemoryStream();
            stream.CopyTo(memory);
            return Read(memory.ToArray());
        }

        public static GmModel Read(byte[] data)
        {
            var c = new BinaryCursor(data);
            uint magic = c.ReadUInt32();
            if (magic != Magic) throw new FormatException("Not a GM file (missing \"50.1\" magic).");
            var model = new GmModel { Flags = c.ReadUInt32() };
            int stringBytes = c.ReadCount("string table bytes");
            int nameCount = c.ReadCount("name");
            int textureCount = c.ReadCount("texture");
            int materialCount = c.ReadCount("material");
            int lightCount = c.ReadCount("light");
            int labelCount = c.ReadCount("label");
            int objectCount = c.ReadCount("object");
            int triangleCount = c.ReadCount("triangle");
            int bufferCount = c.ReadCount("buffer", 4096);
            model.BoundsSize = c.ReadVector3();
            model.BoundsCenter = c.ReadVector3();
            model.BoundsRadius = c.ReadSingle();

            model.StringTable = c.ReadBytes(stringBytes, "string table");
            model.NameOffsets = ReadInts(c, nameCount, "name table");
            var textureOffsets = ReadInts(c, textureCount, "texture table");
            model.Textures = new string[textureCount];
            for (int i = 0; i < textureCount; i++) model.Textures[i] = model.GetString(textureOffsets[i]);

            model.Materials = new GmMaterial[materialCount];
            for (int i = 0; i < materialCount; i++) model.Materials[i] = GmMaterial.Read(c, model);
            model.Lights = new GmLight[lightCount];
            for (int i = 0; i < lightCount; i++) model.Lights[i] = GmLight.Read(c, model);
            model.Labels = new GmLabel[labelCount];
            for (int i = 0; i < labelCount; i++) model.Labels[i] = GmLabel.Read(c, model);
            model.Objects = new GmObject[objectCount];
            for (int i = 0; i < objectCount; i++) model.Objects[i] = GmObject.Read(c, model);

            c.Require(triangleCount * 6, "index list");
            model.Indices = new ushort[triangleCount * 3];
            for (int i = 0; i < model.Indices.Length; i++) model.Indices[i] = c.ReadUInt16();

            var headers = new (int Type, int Bytes)[bufferCount];
            for (int i = 0; i < bufferCount; i++) headers[i] = (c.ReadInt32(), c.ReadCount("vertex buffer bytes", int.MaxValue));
            model.Buffers = new GmVertexBuffer[bufferCount];
            for (int i = 0; i < bufferCount; i++)
                model.Buffers[i] = GmVertexBuffer.Read(c, headers[i].Type, headers[i].Bytes);

            if ((model.Flags & CollisionFlag) != 0) model.Collision = GmCollision.Read(c);
            if (c.Remaining != 0)
                throw new FormatException($"{c.Remaining} unexpected trailing bytes after GM data.");
            model.Validate();
            return model;
        }

        private void Validate()
        {
            foreach (var obj in Objects)
            {
                if (obj.BufferIndex < 0 || obj.BufferIndex >= Buffers.Length)
                    throw new FormatException($"Object '{obj.Name}' references buffer {obj.BufferIndex} of {Buffers.Length}.");
                var buffer = Buffers[obj.BufferIndex];
                if (obj.FirstVertex < 0 || obj.VertexCount < 0 || obj.FirstVertex + obj.VertexCount > buffer.VertexCount)
                    throw new FormatException($"Object '{obj.Name}' vertex range {obj.FirstVertex}+{obj.VertexCount} outside buffer of {buffer.VertexCount}.");
                if (obj.FirstTriangle < 0 || obj.TriangleCount < 0 || obj.FirstTriangle + obj.TriangleCount > TriangleCount)
                    throw new FormatException($"Object '{obj.Name}' triangle range outside index list.");
                for (int t = obj.FirstTriangle * 3; t < (obj.FirstTriangle + obj.TriangleCount) * 3; t++)
                    if (Indices[t] >= obj.VertexCount)
                        throw new FormatException($"Object '{obj.Name}' index {Indices[t]} >= vertex count {obj.VertexCount}.");
            }
        }

        internal static int[] ReadInts(BinaryCursor c, int count, string what)
        {
            c.Require(count * 4, what);
            var values = new int[count];
            for (int i = 0; i < count; i++) values[i] = c.ReadInt32();
            return values;
        }
    }

    /// <summary>56-byte material record (the same record as the Storm engine's geometry material, "Storm behaviour" in
    /// docs/formats.md).</summary>
    public sealed class GmMaterial
    {
        public const int Size = 56;
        public const int MaxLayers = 4;

        /// <summary>Parent (multi-)material name from the exporter.</summary>
        public string ParentName { get; set; } = string.Empty;
        /// <summary>Sub-material name.</summary>
        public string Name { get; set; } = string.Empty;
        /// <summary>The four floats at +8 as stored: (diffuse, specular, specular power, self-illumination).</summary>
        public Vector4 Parameters { get; set; }
        /// <summary>+0x08: diffuse factor (grey; scenes 0.4/0.5, actors 0.5).</summary>
        public float Diffuse => Parameters.X;
        /// <summary>+0x0C: specular factor (grey).</summary>
        public float Specular => Parameters.Y;
        /// <summary>+0x10: specular power (gloss; 10 or 316 on scenes, 0 on actors).</summary>
        public float Power => Parameters.Z;
        /// <summary>+0x14: self-illumination (0 in every shipped file; the engine does not use it).</summary>
        public float SelfIllumination => Parameters.W;
        /// <summary>Per-layer kind at +0x18 (0 = unused, 1 = base/diffuse map, 2 = second map: detail/bump/lightmap, 3 = a
        /// VCO-only kind, drawn like 1 by the material setup).</summary>
        public int[] LayerKinds { get; set; } = new int[MaxLayers];
        /// <summary>Per-layer index into <see cref="GmModel.Textures"/> at +0x28; -1 when unused.</summary>
        public int[] LayerTextures { get; set; } = new int[MaxLayers];

        /// <summary>Texture index of the first used layer, or -1.</summary>
        public int DiffuseTexture
        {
            get
            {
                for (int i = 0; i < MaxLayers; i++)
                    if (LayerKinds[i] != 0 && LayerTextures[i] >= 0) return LayerTextures[i];
                return -1;
            }
        }

        internal static GmMaterial Read(BinaryCursor c, GmModel model)
        {
            var m = new GmMaterial
            {
                ParentName = model.GetString(c.ReadInt32()),
                Name = model.GetString(c.ReadInt32()),
                Parameters = new Vector4(c.ReadSingle(), c.ReadSingle(), c.ReadSingle(), c.ReadSingle()),
            };
            for (int i = 0; i < MaxLayers; i++) m.LayerKinds[i] = c.ReadInt32();
            for (int i = 0; i < MaxLayers; i++) m.LayerTextures[i] = c.ReadInt32();
            return m;
        }

        public override string ToString() => ParentName + "/" + Name;
    }

    /// <summary>GM light type (+0x04 of the light record).</summary>
    public enum GmLightType
    {
        Point = 0,
        Spot = 1,
        Directional = 2,
    }

    /// <summary>80-byte light record (only a handful of scene GMs have them, all "firelight" point lights). Field order as in
    /// the Storm engine's geometry light record (docs/formats.md, "Storm behaviour").</summary>
    public sealed class GmLight
    {
        public const int Size = 80;
        /// <summary><see cref="Flags"/> bit: the light casts shadows.</summary>
        public const int ShadowFlag = 0x1;

        /// <summary>+0x00: flags (bit 0 = casts shadows).</summary>
        public int Flags { get; set; }
        /// <summary>+0x04: light type (0 point, 1 spot, 2 directional).</summary>
        public GmLightType Type { get; set; }
        /// <summary>Raw +0x04 (same as <see cref="Type"/>); kept for older callers.</summary>
        public int Unknown04 => (int)Type;
        /// <summary>+0x08: group name (string offset; the loader replaces it with a handle).</summary>
        public string NodeName { get; set; } = string.Empty;
        /// <summary>Alias of <see cref="NodeName"/>.</summary>
        public string Group => NodeName;
        /// <summary>+0x0C: light name (e.g. "firelight").</summary>
        public string Name { get; set; } = string.Empty;
        /// <summary>+0x10: RGB colour 0..1.</summary>
        public Vector3 Color { get; set; }
        /// <summary>+0x1C: range (4..18 seen).</summary>
        public float Range { get; set; }
        /// <summary>+0x20: position (model space).</summary>
        public Vector3 Position { get; set; }
        /// <summary>+0x2C,+0x30,+0x34: constant, linear and quadratic attenuation, Direct3D style:
        /// intensity = 1 / (X + Y d + Z d^2) within <see cref="Range"/>.</summary>
        public Vector3 Attenuation { get; set; }
        /// <summary>+0x38: inner cone angle (radians, spot lights).</summary>
        public float Inner { get; set; }
        /// <summary>+0x3C: outer cone angle (radians, spot lights).</summary>
        public float Outer { get; set; }
        /// <summary>+0x40: falloff between the cones (spot lights).</summary>
        public float Falloff { get; set; }
        /// <summary>+0x44: direction (spot and directional lights).</summary>
        public Vector3 Direction { get; set; }
        /// <summary>+0x38..+0x4F as stored (the spot/direction fields; exporter garbage on the shipped point lights).</summary>
        public byte[] Tail { get; set; } = Array.Empty<byte>();

        public bool CastsShadows => (Flags & ShadowFlag) != 0;

        /// <summary>Direct3D point-light attenuation at a distance: 0 beyond the range.</summary>
        public float AttenuationAt(float distance)
        {
            if (distance > Range) return 0f;
            float denominator = Attenuation.X + Attenuation.Y * distance + Attenuation.Z * distance * distance;
            return denominator <= 1e-6f ? 1f : 1f / denominator;
        }

        internal static GmLight Read(BinaryCursor c, GmModel model)
        {
            var light = new GmLight
            {
                Flags = c.ReadInt32(),
                Type = (GmLightType)c.ReadInt32(),
                NodeName = model.GetString(c.ReadInt32()),
                Name = model.GetString(c.ReadInt32()),
                Color = c.ReadVector3(),
                Range = c.ReadSingle(),
                Position = c.ReadVector3(),
                Attenuation = c.ReadVector3(),
            };
            light.Tail = c.ReadBytes(24, "light tail");
            light.Inner = BinaryCursor.SingleAt(light.Tail, 0);
            light.Outer = BinaryCursor.SingleAt(light.Tail, 4);
            light.Falloff = BinaryCursor.SingleAt(light.Tail, 8);
            light.Direction = BinaryCursor.Vector3At(light.Tail, 12);
            return light;
        }
    }

    /// <summary>
    /// 108-byte label (attachment point / locator): a named 4x4 matrix optionally bound to skeleton bones.
    /// Actor models use them for weapon/head/foot attachment ("s_weapon" on "Bip01 R Hand"); scene "locator" GMs use them for
    /// points of interest (group "locator": start, out; "npc"; "particles"; "sound").
    /// </summary>
    public sealed class GmLabel
    {
        public const int Size = 108;
        public const int MaxBones = 4;

        /// <summary>+0: owner/bone node name (e.g. "Bip01 R Hand") or the label's group name.</summary>
        public string NodeName { get; set; } = string.Empty;
        /// <summary>Alias of <see cref="NodeName"/>: the label group ("locator", "npc", "particles", "geometry", ...).</summary>
        public string Group => NodeName;
        /// <summary>+4: label name (e.g. "s_weapon").</summary>
        public string Name { get; set; } = string.Empty;
        /// <summary>+8: int, 0 in all shipped files.</summary>
        public int Unknown08 { get; set; }
        /// <summary>+0xC: 4x4 row-major D3D matrix (row-vector convention: translation in M41..M43). Relative to the bone for actor labels.</summary>
        public Matrix4x4 Matrix { get; set; }
        /// <summary>+0x4C: skeleton bone index the label follows (actors), 0 otherwise. Same as <c>Bones[0]</c>.</summary>
        public int BoneIndex { get; set; }
        /// <summary>+0x4C..+0x5B: four bone slots (slot 0 = <see cref="BoneIndex"/>; the others are zero or exporter garbage,
        /// small ints on RigidBone labels).</summary>
        public int[] Bones { get; set; } = new int[MaxBones];
        /// <summary>+0x5C..+0x6B: four bone weights (floats; the RigidBone ints land here too, read as raw bits).</summary>
        public float[] Weights { get; set; } = new float[MaxBones];
        /// <summary>+0x50..+0x6B as stored (bones 1..3 and the weights).</summary>
        public byte[] Tail { get; set; } = Array.Empty<byte>();

        internal static GmLabel Read(BinaryCursor c, GmModel model)
        {
            var label = new GmLabel
            {
                NodeName = model.GetString(c.ReadInt32()),
                Name = model.GetString(c.ReadInt32()),
                Unknown08 = c.ReadInt32(),
            };
            var m = new float[16];
            for (int i = 0; i < 16; i++) m[i] = c.ReadSingle();
            label.Matrix = new Matrix4x4(m[0], m[1], m[2], m[3], m[4], m[5], m[6], m[7], m[8], m[9], m[10], m[11], m[12], m[13], m[14], m[15]);
            label.BoneIndex = c.ReadInt32();
            label.Tail = c.ReadBytes(28, "label tail");
            label.Bones[0] = label.BoneIndex;
            for (int i = 1; i < MaxBones; i++) label.Bones[i] = BinaryCursor.Int32At(label.Tail, (i - 1) * 4);
            for (int i = 0; i < MaxBones; i++) label.Weights[i] = BinaryCursor.SingleAt(label.Tail, 12 + i * 4);
            return label;
        }

        public Vector3 Position => new Vector3(Matrix.M41, Matrix.M42, Matrix.M43);

        /// <summary>The label's forward axis (matrix row 3, the local +Z axis), not normalised.</summary>
        public Vector3 Forward => new Vector3(Matrix.M31, Matrix.M32, Matrix.M33);

        /// <summary>Facing of a locator about +Y in radians, 0 = +Z, clockwise seen from above (+X = pi/2):
        /// atan2 of the forward axis' X and Z (the locator rule of the engine, docs/formats.md).</summary>
        public float Yaw => (float)Math.Atan2(Matrix.M31, Matrix.M33);

        /// <summary><see cref="Yaw"/> in tenths of a degree, 0..3599 (the server's heading unit).</summary>
        public int YawTenths
        {
            get
            {
                int t = (int)Math.Round(Yaw * 1800.0 / Math.PI) % 3600;
                return t < 0 ? t + 3600 : t;
            }
        }

        public override string ToString() => NodeName + "/" + Name;
    }

    /// <summary>Object (mesh part) flags at +0x08. Bits 0x1..0x80 are the Storm engine's geometry object flags; 0x400 and
    /// 0x800 are VCO additions whose meaning is unknown (kept raw).</summary>
    [Flags]
    public enum GmObjectFlags : uint
    {
        None = 0,
        /// <summary>Drawn. Objects without it are invisible (collision walls).</summary>
        Visible = 0x1,
        /// <summary>Lit by static lights.</summary>
        StaticLight = 0x2,
        /// <summary>Lit by dynamic lights.</summary>
        DynamicLight = 0x4,
        /// <summary>Casts shadows.</summary>
        CastShadow = 0x8,
        /// <summary>Part of the collision tree (its triangles are BSP faces).</summary>
        Collision = 0x10,
        /// <summary>Vertex weights present.</summary>
        VertexWeight = 0x20,
        /// <summary>Merged by the exporter.</summary>
        Merge = 0x40,
        /// <summary>Single-sided.</summary>
        SingleSided = 0x80,
        /// <summary>VCO-only, meaning unknown (scene parts 0x41F/0xC1F).</summary>
        Vco400 = 0x400,
        /// <summary>VCO-only, meaning unknown (actors 0x801, scene parts 0xC1F).</summary>
        Vco800 = 0x800,
    }

    /// <summary>104-byte object (mesh part) record. Vertices are already in model space; there is no per-object transform.</summary>
    public sealed class GmObject
    {
        public const int Size = 104;

        /// <summary>+0: usually empty (parent name).</summary>
        public string ParentName { get; set; } = string.Empty;
        /// <summary>+4: node name from the exporter (e.g. "Object1048", "3201001").</summary>
        public string Name { get; set; } = string.Empty;
        /// <summary>+8: flags (<see cref="GmObjectFlags"/>): 0x1 drawn, 0x10 collision; 0x400/0x800 VCO-only.</summary>
        public uint Flags { get; set; }
        /// <summary>+0xC: bounding sphere centre (= bbox centre of the object's vertices).</summary>
        public Vector3 BoundsCenter { get; set; }
        /// <summary>+0x18: bounding sphere radius.</summary>
        public float BoundsRadius { get; set; }
        /// <summary>+0x1C: vertex buffer index.</summary>
        public int BufferIndex { get; set; }
        /// <summary>+0x20: triangle count.</summary>
        public int TriangleCount { get; set; }
        /// <summary>+0x24: first triangle in <see cref="GmModel.Indices"/> (in triangles, not indices).</summary>
        public int FirstTriangle { get; set; }
        /// <summary>+0x28: number of vertices used.</summary>
        public int VertexCount { get; set; }
        /// <summary>+0x2C: first vertex in the buffer; triangle indices are relative to it.</summary>
        public int FirstVertex { get; set; }
        /// <summary>+0x30: material index.</summary>
        public int MaterialIndex { get; set; }
        /// <summary>+0x34..+0x63: 8 light slots and 4 bone slots the loader never reads (exporter memory).</summary>
        public byte[] Unused { get; set; } = Array.Empty<byte>();
        /// <summary>+0x64: running total of collision triangles (see <see cref="ATriangles"/>).</summary>
        public int Extra { get; set; }

        public GmObjectFlags FlagBits => (GmObjectFlags)Flags;
        public bool IsVisible => (Flags & (uint)GmObjectFlags.Visible) != 0;
        public bool IsCollidable => (Flags & (uint)GmObjectFlags.Collision) != 0;
        public bool HasFlag(GmObjectFlags flag) => (Flags & (uint)flag) == (uint)flag;

        /// <summary>+0x64 "atriangles": on collision objects (0x10) the inclusive running total of BSP faces over the collision
        /// objects in file order, so BSP face f belongs to the first collision object with f &lt; ATriangles, triangle
        /// f - (ATriangles - TriangleCount). Garbage on other objects.</summary>
        public int ATriangles => Extra;

        /// <summary>The 8 light slots at +0x34 (never read; exporter memory).</summary>
        public int[] LightSlots => Ints(0, 8);
        /// <summary>The 4 bone slots at +0x54 (never read; exporter memory).</summary>
        public int[] BoneSlots => Ints(32, 4);

        private int[] Ints(int offset, int count)
        {
            var values = new int[count];
            if (Unused.Length < offset + count * 4) return values;
            for (int i = 0; i < count; i++) values[i] = BinaryCursor.Int32At(Unused, offset + i * 4);
            return values;
        }

        internal static GmObject Read(BinaryCursor c, GmModel model) => new GmObject
        {
            ParentName = model.GetString(c.ReadInt32()),
            Name = model.GetString(c.ReadInt32()),
            Flags = c.ReadUInt32(),
            BoundsCenter = c.ReadVector3(),
            BoundsRadius = c.ReadSingle(),
            BufferIndex = c.ReadInt32(),
            TriangleCount = c.ReadInt32(),
            FirstTriangle = c.ReadInt32(),
            VertexCount = c.ReadInt32(),
            FirstVertex = c.ReadInt32(),
            MaterialIndex = c.ReadInt32(),
            Unused = c.ReadBytes(48, "object padding"),
            Extra = c.ReadInt32(),
        };

        public override string ToString() => Name + " (" + TriangleCount + " tris)";
    }
}
