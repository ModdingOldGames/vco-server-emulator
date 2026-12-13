using System.Numerics;
using OpenVCO.Formats.Animation;
using OpenVCO.Formats.Ini;

namespace OpenVCO.Formats.Tests;

public class AnimationTests
{
    private static byte[] BuildAn(bool withStart)
    {
        using var stream = new MemoryStream();
        using var w = new BinaryWriter(stream);
        w.Write(2); w.Write(2); w.Write(15f);
        w.Write(-1); w.Write(0);
        if (withStart) { w.Write(0f); w.Write(1f); w.Write(0f); w.Write(1f); w.Write(0f); w.Write(0f); }
        for (int f = 0; f < 2; f++) { w.Write(0f); w.Write(0.5f); w.Write(0f); }
        var q = Quaternion.CreateFromAxisAngle(Vector3.UnitY, 0.5f);
        for (int b = 0; b < 2; b++)
            for (int f = 0; f < 2; f++)
            {
                var r = f == 0 ? Quaternion.Identity : q;
                w.Write(r.X); w.Write(r.Y); w.Write(r.Z); w.Write(r.W);
            }
        return stream.ToArray();
    }

    [Fact]
    public void ParsesAnWithAndWithoutStartPositions()
    {
        var plain = AnFile.Read(BuildAn(false));
        Assert.Null(plain.StartPositions);
        Assert.Equal(new[] { -1, 0 }, plain.Parents);
        var embedded = AnFile.Read(BuildAn(true));
        Assert.Equal(new Vector3(1, 0, 0), embedded.StartPositions![1]);
    }

    [Fact]
    public void SkinMatricesAreIdentityAtBindFrame()
    {
        var an = AnFile.Read(BuildAn(false));
        var bon = new BonFile { Offsets = new[] { new Vector3(0, 1, 0), new Vector3(1, 0, 0) }, RootScale = new Vector3(1, 2, 1) };
        var skeleton = new Skeleton(an, bon);
        // root: (0, 0.5, 0) scaled by (1, 2, 1) = (0, 1, 0) = its BON offset, so frame 0 equals the bind pose.
        foreach (var m in skeleton.SkinMatrices(0))
            Assert.True(Matrix4x4.Identity.Equals(Round(m)), m.ToString());
        Assert.Equal(new Vector3(1, 1, 0), skeleton.BindWorld[1].Translation);
    }

    private static Matrix4x4 Round(Matrix4x4 m)
    {
        static float R(float v) => MathF.Round(v, 4) + 0f;
        return new Matrix4x4(R(m.M11), R(m.M12), R(m.M13), R(m.M14), R(m.M21), R(m.M22), R(m.M23), R(m.M24), R(m.M31), R(m.M32), R(m.M33), R(m.M34), R(m.M41), R(m.M42), R(m.M43), R(m.M44));
    }

    [Fact]
    public void ParsesAniClipsAndEvents()
    {
        var ani = AniFile.Parse(IniFile.Parse("""
            animation = man.an

            [walking0]
            start_time = 64
            end_time = 90
            event = "t, 139, s_head", 204, normal
            """));
        Assert.Equal("man.an", ani.AnimationFile);
        var clip = ani.Find("WALKING0")!;
        Assert.Equal((64, 90), (clip.StartFrame, clip.EndFrame));
        Assert.Equal(("t, 139, s_head", 204, "normal"), (clip.Events[0].Name, clip.Events[0].Frame, clip.Events[0].Mode));
    }

    [ClientFact]
    public void ManSkeletonMatchesActorBindPose()
    {
        var an = AnFile.Load(ClientInstall.Resource("animation/man.AN"));
        var bon = BonFile.Load(ClientInstall.Resource("animation/3201001.BON"));
        Assert.Equal(26, an.BoneCount);
        var skeleton = new Skeleton(an, bon);
        // Frame 0 is the bind pose: the root's animated translation scaled by the BON root scale lands on its BON offset.
        Assert.True(Vector3.Distance(an.RootPositions[0] * bon.RootScale, bon.Offsets[0]) < 1e-3f);
        foreach (var m in skeleton.SkinMatrices(0))
            Assert.True(Vector3.Distance(m.Translation, Vector3.Zero) < 1e-3f);

        // Skinned vertices of the body keep their edge lengths when deformed by a walking frame.
        var gm = Models.GmModel.Load(ClientInstall.Resource("MODELS/object/3201001.GM"));
        var skin = skeleton.SkinMatrices(70);
        var buffer = gm.Buffers[0];
        Vector3 Deform(int v)
        {
            float w = buffer.BlendWeights![v];
            return Vector3.Transform(buffer.Positions[v], skin[buffer.BoneIndices![v * 4]]) * w
                 + Vector3.Transform(buffer.Positions[v], skin[buffer.BoneIndices![v * 4 + 1]]) * (1 - w);
        }
        double distortion = 0;
        int edges = 0;
        foreach (var obj in gm.Objects)
            foreach (var (a, b, _) in gm.ObjectTriangles(obj))
            {
                float before = Vector3.Distance(buffer.Positions[a], buffer.Positions[b]);
                if (before < 1e-4f) continue;
                distortion += Math.Abs(Vector3.Distance(Deform(a), Deform(b)) - before) / before;
                edges++;
            }
        Assert.True(distortion / edges < 0.05, $"mean edge distortion {distortion / edges:P1}");
    }

    [ClientFact]
    public void AllAnimationFilesParse()
    {
        var failures = new List<string>();
        foreach (string file in ClientInstall.Files(".an"))
            try { AnFile.Load(file); } catch (FormatException e) { failures.Add(file + ": " + e.Message); }
        foreach (string file in ClientInstall.Files(".bon"))
            try { BonFile.Load(file); } catch (FormatException e) { failures.Add(file + ": " + e.Message); }
        foreach (string file in ClientInstall.Files(".ani"))
            try { AniFile.Load(file); } catch (FormatException e) { failures.Add(file + ": " + e.Message); }
        Assert.Empty(failures);
    }
}
