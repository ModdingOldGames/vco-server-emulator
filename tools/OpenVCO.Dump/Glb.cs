using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace OpenVCO.Dump;

/// <summary>Tiny glTF 2.0 binary (GLB) builder.</summary>
public sealed class Glb
{
    private readonly MemoryStream _bin = new();
    public JsonArray BufferViews { get; } = [];
    public JsonArray Accessors { get; } = [];
    public JsonArray Meshes { get; } = [];
    public JsonArray Nodes { get; } = [];
    public JsonArray Materials { get; } = [];
    public JsonArray Textures { get; } = [];
    public JsonArray Images { get; } = [];
    public JsonArray Samplers { get; } = [];
    public JsonArray Skins { get; } = [];
    public JsonArray Animations { get; } = [];
    public JsonArray SceneNodes { get; } = [];

    public const int Float = 5126, UnsignedShort = 5123, UnsignedInt = 5125, UnsignedByte = 5121;

    public int AddView(ReadOnlySpan<byte> data, int? target = null, int? byteStride = null)
    {
        while (_bin.Length % 4 != 0) _bin.WriteByte(0);
        long offset = _bin.Length;
        _bin.Write(data);
        var view = new JsonObject { ["buffer"] = 0, ["byteOffset"] = offset, ["byteLength"] = data.Length };
        if (target.HasValue) view["target"] = target.Value;
        if (byteStride.HasValue) view["byteStride"] = byteStride.Value;
        BufferViews.Add(view);
        return BufferViews.Count - 1;
    }

    public int AddAccessor(int view, int componentType, int count, string type, bool normalized = false, float[]? min = null, float[]? max = null)
    {
        var accessor = new JsonObject { ["bufferView"] = view, ["componentType"] = componentType, ["count"] = count, ["type"] = type };
        if (normalized) accessor["normalized"] = true;
        if (min != null) accessor["min"] = new JsonArray(min.Select(v => (JsonNode)v).ToArray());
        if (max != null) accessor["max"] = new JsonArray(max.Select(v => (JsonNode)v).ToArray());
        Accessors.Add(accessor);
        return Accessors.Count - 1;
    }

    public int AddFloats(float[] values, string type, int components, int? target = 34962, bool withBounds = false)
    {
        var bytes = new byte[values.Length * 4];
        Buffer.BlockCopy(values, 0, bytes, 0, bytes.Length);
        int view = AddView(bytes, target);
        float[]? min = null, max = null;
        if (withBounds && values.Length >= components)
        {
            min = new float[components];
            max = new float[components];
            for (int c = 0; c < components; c++) { min[c] = float.MaxValue; max[c] = float.MinValue; }
            for (int i = 0; i < values.Length; i++)
            {
                int c = i % components;
                min[c] = Math.Min(min[c], values[i]);
                max[c] = Math.Max(max[c], values[i]);
            }
        }
        return AddAccessor(view, Float, values.Length / components, type, false, min, max);
    }

    public int AddIndices(uint[] indices)
    {
        var bytes = new byte[indices.Length * 4];
        Buffer.BlockCopy(indices, 0, bytes, 0, bytes.Length);
        return AddAccessor(AddView(bytes, 34963), UnsignedInt, indices.Length, "SCALAR");
    }

    public int AddImagePng(byte[] png, string name)
    {
        int view = AddView(png);
        Images.Add(new JsonObject { ["bufferView"] = view, ["mimeType"] = "image/png", ["name"] = name });
        if (Samplers.Count == 0) Samplers.Add(new JsonObject { ["magFilter"] = 9729, ["minFilter"] = 9987, ["wrapS"] = 10497, ["wrapT"] = 10497 });
        Textures.Add(new JsonObject { ["sampler"] = 0, ["source"] = Images.Count - 1 });
        return Textures.Count - 1;
    }

    public int AddNode(JsonObject node, bool root = false)
    {
        Nodes.Add(node);
        int index = Nodes.Count - 1;
        if (root) SceneNodes.Add(index);
        return index;
    }

    public byte[] ToBytes()
    {
        var root = new JsonObject
        {
            ["asset"] = new JsonObject { ["version"] = "2.0", ["generator"] = "OpenVCO.Dump" },
            ["scene"] = 0,
            ["scenes"] = new JsonArray(new JsonObject { ["nodes"] = SceneNodes.DeepClone() }),
            ["nodes"] = Nodes.DeepClone(),
        };
        void Put(string key, JsonArray array)
        {
            if (array.Count > 0) root[key] = array.DeepClone();
        }
        Put("meshes", Meshes);
        Put("materials", Materials);
        Put("textures", Textures);
        Put("images", Images);
        Put("samplers", Samplers);
        Put("skins", Skins);
        Put("animations", Animations);
        Put("accessors", Accessors);
        Put("bufferViews", BufferViews);
        while (_bin.Length % 4 != 0) _bin.WriteByte(0);
        root["buffers"] = new JsonArray(new JsonObject { ["byteLength"] = _bin.Length });
        var json = Encoding.UTF8.GetBytes(root.ToJsonString(new JsonSerializerOptions { WriteIndented = false }));
        int jsonPadded = (json.Length + 3) & ~3;
        var bin = _bin.ToArray();
        using var output = new MemoryStream();
        using var writer = new BinaryWriter(output);
        writer.Write(0x46546C67);
        writer.Write(2);
        writer.Write(12 + 8 + jsonPadded + 8 + bin.Length);
        writer.Write(jsonPadded);
        writer.Write(0x4E4F534A);
        writer.Write(json);
        for (int i = json.Length; i < jsonPadded; i++) writer.Write((byte)' ');
        writer.Write(bin.Length);
        writer.Write(0x004E4942);
        writer.Write(bin);
        writer.Flush();
        return output.ToArray();
    }
}
