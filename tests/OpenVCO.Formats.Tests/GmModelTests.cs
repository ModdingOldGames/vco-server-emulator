using System.Numerics;
using System.Text;
using OpenVCO.Formats.Models;

namespace OpenVCO.Formats.Tests;

public class GmModelTests
{
    /// <summary>Builds a minimal valid GM: one textured triangle, one material, one label.</summary>
    public static byte[] BuildTriangle()
    {
        var strings = Encoding.ASCII.GetBytes("mat\0tex.tga\0obj\0lbl\0");
        using var stream = new MemoryStream();
        using var w = new BinaryWriter(stream);
        w.Write(GmModel.Magic);
        w.Write(0u);                 // flags
        w.Write(strings.Length);
        w.Write(4);                  // names
        w.Write(1);                  // textures
        w.Write(1);                  // materials
        w.Write(0);                  // lights
        w.Write(1);                  // labels
        w.Write(1);                  // objects
        w.Write(1);                  // triangles
        w.Write(1);                  // buffers
        foreach (float f in new[] { 1f, 1f, 0f, 0.5f, 0.5f, 0f, 0.71f }) w.Write(f);
        w.Write(strings);
        foreach (int o in new[] { 0, 4, 12, 16 }) w.Write(o);
        w.Write(4);                  // texture name offset
        // material
        w.Write(0); w.Write(0);
        foreach (float f in new[] { 0.5f, 0.5f, 10f, 0f }) w.Write(f);
        foreach (int k in new[] { 1, 0, 0, 0 }) w.Write(k);
        foreach (int t in new[] { 0, -1, -1, -1 }) w.Write(t);
        // label
        w.Write(16); w.Write(16); w.Write(0);
        var m = Matrix4x4.CreateTranslation(1, 2, 3);
        foreach (float f in new[] { m.M11, m.M12, m.M13, m.M14, m.M21, m.M22, m.M23, m.M24, m.M31, m.M32, m.M33, m.M34, m.M41, m.M42, m.M43, m.M44 }) w.Write(f);
        w.Write(7);
        w.Write(new byte[28]);
        // object
        w.Write(0); w.Write(12); w.Write(1u);
        foreach (float f in new[] { 0.5f, 0.5f, 0f, 0.71f }) w.Write(f);
        w.Write(0); w.Write(1); w.Write(0); w.Write(3); w.Write(0); w.Write(0);
        w.Write(new byte[48]);
        w.Write(1);
        // indices
        w.Write((ushort)0); w.Write((ushort)1); w.Write((ushort)2);
        // buffer table + data (type 0, stride 36)
        w.Write(0); w.Write(3 * 36);
        var positions = new[] { new Vector3(0, 0, 0), new Vector3(0, 1, 0), new Vector3(1, 0, 0) };
        foreach (var p in positions)
        {
            w.Write(p.X); w.Write(p.Y); w.Write(p.Z);
            w.Write(0f); w.Write(0f); w.Write(-1f);
            w.Write(0xFF7F7F7Fu);
            w.Write(p.X); w.Write(p.Y);
        }
        return stream.ToArray();
    }

    [Fact]
    public void ParsesSyntheticModel()
    {
        var gm = GmModel.Read(BuildTriangle());
        Assert.Equal(new[] { "tex.tga" }, gm.Textures);
        Assert.Equal("mat", gm.Materials[0].Name);
        Assert.Equal(0, gm.Materials[0].DiffuseTexture);
        Assert.Equal("obj", gm.Objects[0].Name);
        Assert.Equal(3, gm.VertexCount);
        Assert.Equal(1, gm.TriangleCount);
        Assert.Equal(new Vector3(1, 2, 3), gm.Labels[0].Position);
        Assert.Equal(7, gm.Labels[0].BoneIndex);
        Assert.Equal(0xFF7F7F7Fu, gm.Buffers[0].Colors[0]);
        Assert.Equal(new Vector2(0, 1), gm.Buffers[0].UVs[0][1]);
        gm.ApplyVertexColors(new uint[] { 1, 2, 3 });
        Assert.Equal(3u, gm.Buffers[0].Colors[2]);
    }

    [Fact]
    public void RejectsTruncatedModel()
    {
        var data = BuildTriangle();
        Assert.Throws<FormatException>(() => GmModel.Read(data[..^10]));
    }

    [Fact]
    public void StrideFollowsTypeBits()
    {
        Assert.Equal(36, GmVertexBuffer.StrideOf(0));
        Assert.Equal(44, GmVertexBuffer.StrideOf(1));
        Assert.Equal(60, GmVertexBuffer.StrideOf(3));
        Assert.Equal(44, GmVertexBuffer.StrideOf(4));
        Assert.Equal(52, GmVertexBuffer.StrideOf(5));
    }

    [ClientFact]
    public void ReadsSeagull()
    {
        var gm = GmModel.Load(ClientInstall.Resource("MODELS/seagull.gm"));
        Assert.Equal(new[] { "KA004t.tga" }, gm.Textures);
        Assert.Single(gm.Objects);
        Assert.Equal((48, 36), (gm.VertexCount, gm.TriangleCount));
        Assert.Equal(3.716f, gm.BoundsSize.X, 3);
    }

    [ClientFact]
    public void ReadsSkinnedActorWithLabels()
    {
        var gm = GmModel.Load(ClientInstall.Resource("MODELS/object/3201001.GM"));
        Assert.True(gm.IsSkinned);
        Assert.Equal(4, gm.Buffers[0].Type);
        var weapon = gm.Labels.Single(l => l.Name == "s_weapon");
        Assert.Equal("Bip01 R Hand", weapon.NodeName);
        Assert.Equal(19, weapon.BoneIndex);
        Assert.All(gm.Buffers[0].BoneIndices!, index => Assert.InRange(index, 0, 25));
    }

    [ClientFact]
    public void SceneModelHasCollisionBlockAndMatchingCol()
    {
        var gm = GmModel.Load(ClientInstall.Resource("MODELS/scene/001/001/1001001.gm"));
        Assert.NotNull(gm.Collision);
        Assert.Equal(gm.TriangleCount, gm.Collision!.FaceCount);
        Assert.All(gm.Collision.FaceIndices, i => Assert.InRange(i, 0, gm.Collision.Vectors.Length - 1));
        var colors = Scenes.ColFile.Load(ClientInstall.Resource("MODELS/scene/001/001/1001001_0.COL"));
        Assert.Equal(gm.VertexCount, colors.Length);
        gm.ApplyVertexColors(colors);
    }

    [ClientFact]
    public void AllClientModelsParse()
    {
        var failures = new List<string>();
        int count = 0;
        foreach (string file in ClientInstall.Files(".gm"))
        {
            count++;
            try { GmModel.Load(file); }
            catch (FormatException e) { failures.Add(file + ": " + e.Message); }
        }
        Assert.True(count > 6000);
        Assert.Empty(failures);
    }
}
