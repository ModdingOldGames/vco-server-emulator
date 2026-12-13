using System.Numerics;
using System.Text.Json.Nodes;
using OpenVCO.Formats.Animation;
using OpenVCO.Formats.Models;
using OpenVCO.Formats.Textures;

namespace OpenVCO.Dump;

/// <summary>
/// Converts GM models to glTF. The client data is Direct3D left-handed Y-up; glTF is right-handed Y-up, so Z is mirrored
/// (positions, normals, matrices, quaternions) and triangle winding is reversed (D3D front faces are clockwise).
/// </summary>
public sealed class GltfExporter
{
    private readonly Glb _glb;
    private readonly Dictionary<string, int> _textures = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, int> _materials = new(StringComparer.Ordinal);

    public GltfExporter(Glb glb) => _glb = glb;

    public bool Verbose { get; set; }
    public int MissingTextures { get; private set; }

    public static Vector3 Mirror(Vector3 v) => new(v.X, v.Y, -v.Z);
    public static Quaternion Mirror(Quaternion q) => new(-q.X, -q.Y, q.Z, q.W);

    /// <summary>Mirrors Z of a row-vector D3D matrix; the result's row-major floats are glTF's column-major array.</summary>
    public static float[] MirrorMatrix(Matrix4x4 m)
    {
        var s = Matrix4x4.CreateScale(1, 1, -1);
        var r = s * m * s;
        return [r.M11, r.M12, r.M13, r.M14, r.M21, r.M22, r.M23, r.M24, r.M31, r.M32, r.M33, r.M34, r.M41, r.M42, r.M43, r.M44];
    }

    private int Texture(string? path)
    {
        if (path == null) return -1;
        if (_textures.TryGetValue(path, out int index)) return index;
        try
        {
            var tx = TxTexture.Load(path);
            var rgba = tx.DecodeRgba32();
            index = _glb.AddImagePng(Png.Encode(tx.LevelWidth(0), tx.LevelHeight(0), rgba), Path.GetFileName(path));
            bool alpha = false;
            for (int i = 3; i < rgba.Length; i += 4)
                if (rgba[i] < 250) { alpha = true; break; }
            if (alpha) _alphaTextures.Add(index);
        }
        catch (Exception e)
        {
            Console.Error.WriteLine($"  texture {path}: {e.Message}");
            index = -1;
        }
        _textures[path] = index;
        return index;
    }

    private readonly HashSet<int> _alphaTextures = [];

    private int Material(GmModel model, int materialIndex, Func<string, string?> findTexture, bool doubleSided)
    {
        var material = materialIndex >= 0 && materialIndex < model.Materials.Length ? model.Materials[materialIndex] : null;
        int textureIndex = material?.DiffuseTexture ?? -1;
        string? textureName = textureIndex >= 0 && textureIndex < model.Textures.Length ? model.Textures[textureIndex] : null;
        string? texturePath = textureName != null ? findTexture(textureName) : null;
        if (textureName != null && texturePath == null)
        {
            MissingTextures++;
            if (Verbose) Console.Error.WriteLine($"  missing texture {textureName}");
        }
        string key = (texturePath ?? "<none>") + "|" + doubleSided;
        if (_materials.TryGetValue(key, out int existing)) return existing;
        int gltfTexture = Texture(texturePath);
        var pbr = new JsonObject { ["metallicFactor"] = 0.0, ["roughnessFactor"] = 1.0 };
        if (gltfTexture >= 0) pbr["baseColorTexture"] = new JsonObject { ["index"] = gltfTexture };
        var json = new JsonObject
        {
            ["name"] = material != null ? material.Name : "default",
            ["pbrMetallicRoughness"] = pbr,
            ["doubleSided"] = doubleSided,
        };
        if (gltfTexture >= 0 && _alphaTextures.Contains(gltfTexture))
        {
            json["alphaMode"] = "MASK";
            json["alphaCutoff"] = 0.5;
        }
        _glb.Materials.Add(json);
        _materials[key] = _glb.Materials.Count - 1;
        return _glb.Materials.Count - 1;
    }

    /// <summary>Adds the model as one mesh (one primitive per GM object) and returns the mesh index.</summary>
    public int AddMesh(GmModel model, string name, Func<string, string?> findTexture, bool vertexColors, bool doubleSided = false)
    {
        var primitives = new JsonArray();
        foreach (var obj in model.Objects)
        {
            if (obj.TriangleCount == 0 || obj.VertexCount == 0) continue;
            var buffer = model.Buffers[obj.BufferIndex];
            int n = obj.VertexCount;
            var positions = new float[n * 3];
            var normals = new float[n * 3];
            var uvs = new float[n * 2];
            var colors = new float[n * 4];
            for (int i = 0; i < n; i++)
            {
                int v = obj.FirstVertex + i;
                var p = Mirror(buffer.Positions[v]);
                positions[i * 3] = p.X; positions[i * 3 + 1] = p.Y; positions[i * 3 + 2] = p.Z;
                var nrm = buffer.Normals[v];
                float len = nrm.Length();
                nrm = len > 1e-6f ? Mirror(nrm / len) : Vector3.UnitY;
                normals[i * 3] = nrm.X; normals[i * 3 + 1] = nrm.Y; normals[i * 3 + 2] = nrm.Z;
                var uv = buffer.UVs[0][v];
                uvs[i * 2] = float.IsFinite(uv.X) ? uv.X : 0;
                uvs[i * 2 + 1] = float.IsFinite(uv.Y) ? uv.Y : 0;
                uint c = buffer.Colors[v];
                colors[i * 4] = ((c >> 16) & 0xFF) / 255f;
                colors[i * 4 + 1] = ((c >> 8) & 0xFF) / 255f;
                colors[i * 4 + 2] = (c & 0xFF) / 255f;
                colors[i * 4 + 3] = 1f;
            }
            var indices = new uint[obj.TriangleCount * 3];
            for (int t = 0; t < obj.TriangleCount; t++)
            {
                int at = (obj.FirstTriangle + t) * 3;
                indices[t * 3] = model.Indices[at];
                indices[t * 3 + 1] = model.Indices[at + 2];
                indices[t * 3 + 2] = model.Indices[at + 1];
            }
            var attributes = new JsonObject
            {
                ["POSITION"] = _glb.AddFloats(positions, "VEC3", 3, withBounds: true),
                ["NORMAL"] = _glb.AddFloats(normals, "VEC3", 3),
                ["TEXCOORD_0"] = _glb.AddFloats(uvs, "VEC2", 2),
            };
            if (vertexColors) attributes["COLOR_0"] = _glb.AddFloats(colors, "VEC4", 4);
            if (buffer.IsSkinned && Skinned)
            {
                var joints = new byte[n * 4];
                var weights = new float[n * 4];
                for (int i = 0; i < n; i++)
                {
                    int v = obj.FirstVertex + i;
                    float w = Math.Clamp(buffer.BlendWeights![v], 0f, 1f);
                    joints[i * 4] = buffer.BoneIndices![v * 4];
                    joints[i * 4 + 1] = buffer.BoneIndices![v * 4 + 1];
                    weights[i * 4] = w;
                    weights[i * 4 + 1] = 1 - w;
                    if (joints[i * 4 + 1] == joints[i * 4]) { weights[i * 4] = 1; weights[i * 4 + 1] = 0; }
                }
                attributes["JOINTS_0"] = _glb.AddAccessor(_glb.AddView(joints, 34962), Glb.UnsignedByte, n, "VEC4");
                attributes["WEIGHTS_0"] = _glb.AddFloats(weights, "VEC4", 4);
            }
            primitives.Add(new JsonObject
            {
                ["attributes"] = attributes,
                ["indices"] = _glb.AddIndices(indices),
                ["material"] = Material(model, obj.MaterialIndex, findTexture, doubleSided),
            });
        }
        _glb.Meshes.Add(new JsonObject { ["name"] = name, ["primitives"] = primitives });
        return _glb.Meshes.Count - 1;
    }

    /// <summary>When true, skinned buffers emit JOINTS_0/WEIGHTS_0 (only valid if a skin is attached).</summary>
    public bool Skinned { get; set; }

    /// <summary>Builds the joint hierarchy in bind pose, a skin, and optional animations. Returns (skin index, root joint node).</summary>
    public (int Skin, int RootNode) AddSkeleton(Skeleton skeleton, string name, AniFile? clips, int maxClips)
    {
        int count = skeleton.BoneCount;
        int firstNode = _glb.Nodes.Count;
        var children = new List<int>[count];
        for (int b = 0; b < count; b++) children[b] = [];
        for (int b = 1; b < count; b++)
            if (skeleton.Parents[b] >= 0) children[skeleton.Parents[b]].Add(firstNode + b);
        for (int b = 0; b < count; b++)
        {
            var local = skeleton.Local(b, 0, useBindRoot: true);
            Matrix4x4.Decompose(local, out _, out var rotation, out var translation);
            var t = Mirror(translation);
            var r = Mirror(Quaternion.Normalize(rotation));
            var node = new JsonObject
            {
                ["name"] = b == 0 ? name + "_root" : "bone" + b,
                ["translation"] = new JsonArray(t.X, t.Y, t.Z),
                ["rotation"] = new JsonArray(r.X, r.Y, r.Z, r.W),
            };
            if (children[b].Count > 0) node["children"] = new JsonArray(children[b].Select(c => (JsonNode)c).ToArray());
            _glb.Nodes.Add(node);
        }
        var inverse = new float[count * 16];
        for (int b = 0; b < count; b++) MirrorMatrix(skeleton.InverseBind[b]).CopyTo(inverse, b * 16);
        int ibm = _glb.AddFloats(inverse, "MAT4", 16, target: null);
        _glb.Skins.Add(new JsonObject
        {
            ["name"] = name,
            ["inverseBindMatrices"] = ibm,
            ["skeleton"] = firstNode,
            ["joints"] = new JsonArray(Enumerable.Range(firstNode, count).Select(i => (JsonNode)i).ToArray()),
        });
        int skin = _glb.Skins.Count - 1;
        if (clips != null)
        {
            int added = 0;
            foreach (var clip in clips.Clips)
            {
                if (added >= maxClips) break;
                if (AddClip(skeleton, clip, firstNode)) added++;
            }
        }
        return (skin, firstNode);
    }

    private bool AddClip(Skeleton skeleton, AnimationClip clip, int firstNode)
    {
        var an = skeleton.Animation;
        int start = Math.Clamp(clip.StartFrame, 0, an.FrameCount - 1);
        int end = Math.Clamp(clip.EndFrame, start, an.FrameCount - 1);
        int frames = end - start + 1;
        if (frames < 2) return false;
        var times = new float[frames];
        for (int f = 0; f < frames; f++) times[f] = f / an.FramesPerSecond;
        int timeAccessor = _glb.AddFloats(times, "SCALAR", 1, target: null, withBounds: true);
        var samplers = new JsonArray();
        var channels = new JsonArray();
        for (int b = 0; b < skeleton.BoneCount; b++)
        {
            var rotations = new float[frames * 4];
            for (int f = 0; f < frames; f++)
            {
                var q = Mirror(Quaternion.Normalize(an.Rotations[b][start + f]));
                rotations[f * 4] = q.X; rotations[f * 4 + 1] = q.Y; rotations[f * 4 + 2] = q.Z; rotations[f * 4 + 3] = q.W;
            }
            samplers.Add(new JsonObject { ["input"] = timeAccessor, ["output"] = _glb.AddFloats(rotations, "VEC4", 4, target: null), ["interpolation"] = "LINEAR" });
            channels.Add(new JsonObject { ["sampler"] = samplers.Count - 1, ["target"] = new JsonObject { ["node"] = firstNode + b, ["path"] = "rotation" } });
        }
        var translations = new float[frames * 3];
        for (int f = 0; f < frames; f++)
        {
            var t = Mirror(an.RootPositions[start + f] * skeleton.RootScale);
            translations[f * 3] = t.X; translations[f * 3 + 1] = t.Y; translations[f * 3 + 2] = t.Z;
        }
        samplers.Add(new JsonObject { ["input"] = timeAccessor, ["output"] = _glb.AddFloats(translations, "VEC3", 3, target: null), ["interpolation"] = "LINEAR" });
        channels.Add(new JsonObject { ["sampler"] = samplers.Count - 1, ["target"] = new JsonObject { ["node"] = firstNode, ["path"] = "translation" } });
        _glb.Animations.Add(new JsonObject { ["name"] = clip.Name, ["samplers"] = samplers, ["channels"] = channels });
        return true;
    }
}
