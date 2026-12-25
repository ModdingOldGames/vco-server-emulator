using System.Numerics;
using OpenVCO.Formats.Models;

namespace OpenVCO.Formats.Tests;

public class HeadRepairTests
{
    /// <summary>Player report 2026-12-24: one saw through the Seville Arena Manager's left cheek. After the repair every piece
    /// of the lower face has its mirror image, and the mesh keeps its numbers in order.</summary>
    [Theory]
    [InlineData("320204415", 8)]
    [InlineData("320501715", 2)]
    public void The_cheek_missing_in_the_original_file_is_closed(string head, int triangles)
    {
        if (!ClientInstall.Available070) return;
        string path = Path.Combine(ClientInstall.Path070, "resource", "MODELS", "object", head + ".GM");
        GmModel model = GmModel.Load(path);
        (int points, int before) = (model.VertexCount, model.TriangleCount);
        int open = OneSided(model);

        Assert.Equal(triangles, HeadRepairs.Apply(path, model));

        Assert.Equal(triangles, open - OneSided(model)); // the second head is not quite symmetrical elsewhere
        Assert.Equal(before + triangles, model.TriangleCount);
        Assert.Equal(model.TriangleCount, model.Objects[0].TriangleCount);
        Assert.InRange(model.VertexCount, points + 1, points + 3);
        GmVertexBuffer buffer = model.Buffers[0];
        Assert.All(new[] { buffer.Positions.Length, buffer.Normals.Length, buffer.Colors.Length, buffer.UVs[0].Length, model.Objects[0].VertexCount }, n => Assert.Equal(buffer.VertexCount, n));
        Assert.All(model.Indices, i => Assert.InRange(i, 0, buffer.VertexCount - 1));
    }

    [Fact]
    public void Other_heads_stay_as_they_are()
    {
        if (!ClientInstall.Available070) return;
        string path = Path.Combine(ClientInstall.Path070, "resource", "MODELS", "object", "320200115.GM");
        GmModel model = GmModel.Load(path);
        int before = model.TriangleCount;
        Assert.Equal(0, HeadRepairs.Apply(path, model));
        Assert.Equal(before, model.TriangleCount);
    }

    /// <summary>Triangles of the cheeks (between jaw and ear, outside the middle) with nothing at their mirror image.</summary>
    private static int OneSided(GmModel model)
    {
        Vector3[] p = model.Buffers[0].Positions;
        var all = model.ObjectTriangles(model.Objects[0]).Select(t => (p[t.A] + p[t.B] + p[t.C]) / 3f).ToList();
        return all.Count(c => c.Y < 1.715f && MathF.Abs(c.X) > 0.03f && !all.Any(o => Vector3.Distance(o, new Vector3(-c.X, c.Y, c.Z)) < 0.01f));
    }
}
