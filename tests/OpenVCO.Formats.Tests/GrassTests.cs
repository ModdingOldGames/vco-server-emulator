using System.Numerics;
using OpenVCO.Formats.Models;
using OpenVCO.Formats.Scenes;

namespace OpenVCO.Formats.Tests;

public class GrassTests
{
    private static byte[] Synthetic()
    {
        using var stream = new MemoryStream();
        using var w = new BinaryWriter(stream);
        w.Write("Grss1.00"u8.ToArray());
        w.Write(2); w.Write(1); w.Write(10f); w.Write(-20f); w.Write(3);
        // cell 0: empty (inverted bounds), cell 1: three tufts
        w.Write(0); w.Write(0); w.Write(0); w.Write(0); w.Write(0); w.Write(17.5f); w.Write(-7.5f);
        w.Write(0); w.Write(3); w.Write(1); w.Write(0); w.Write(0); w.Write(5.25f); w.Write(14f);
        foreach (var (x, z, size, frame, y, rot) in new (byte, byte, byte, byte, float, byte)[]
                 { (0, 63, 0xE0, 5, 5.25f, 0), (32, 16, 0x0F, 17, 6f, 255), (1, 2, 0x37, 255, 5.5f, 128) })
        {
            w.Write(x); w.Write(z); w.Write(size); w.Write(frame); w.Write(y); w.Write(rot); w.Write((byte)0);
        }
        return stream.ToArray();
    }

    [Fact]
    public void DecodesCellsAndTufts()
    {
        var grass = GrassFile.Read(Synthetic());
        Assert.Equal((2, 1, 10f, -20f, 3), (grass.Columns, grass.Rows, grass.OriginX, grass.OriginZ, grass.Count));
        Assert.Equal(2 * 28 + 30, grass.Body.Length);
        Assert.True(grass.Cells[0].IsEmpty);
        var cell = grass.GetCell(1, 0);
        Assert.Equal((0, 3, 1, 0, 0), (cell.FirstTuft, cell.Count, cell.Lod1Count, cell.Lod2Count, cell.Lod3Count));
        var t = grass.Tufts[1];
        Assert.Equal((1, 0, 1, 32, 16, 15, 0, 17, 255), (t.Column, t.Row, t.IndexInCell, (int)t.OffsetX, (int)t.OffsetZ, t.WidthStep, t.HeightStep, (int)t.Frame, (int)t.Rotation));
        // world position: origin + (column + offset/64) * BlockDist
        Assert.Equal(new Vector3(10f + 1.5f * 2f, 6f, -20f + 0.25f * 2f), grass.TuftPosition(t, 2f));

        var type = new GrassType { BlockDist = 2f, FrameColumns = 4, FrameRows = 4, MaxWidth = 0.6f, MaxHeight = 0.8f };
        Assert.Equal(0.6f, t.HalfWidth(type), 4);                      // width step 15 -> 1.0 x max
        Assert.Equal(0.7f * 0.8f, t.Height(type), 4);                  // height step 0 -> 0.7 x max
        Assert.Equal((1, 0), t.FrameCell(type));                       // 17 & 3 = 1, (17 / 4) & 3 = 0
        Assert.Equal((0.25f, 0f, 0.5f, 0.25f), t.FrameUV(type));
        Assert.Equal(2 * Math.PI, grass.Tufts[1].YawRadians, 4);
        Assert.Equal((3, 3), grass.Tufts[2].FrameCell(type));
    }

    [Fact]
    public void RejectsBrokenFiles()
    {
        var data = Synthetic();
        Assert.Throws<FormatException>(() => GrassFile.Read(data.Take(data.Length - 1).ToArray()));
        var badChain = (byte[])data.Clone();
        BitConverter.GetBytes(1).CopyTo(badChain, 28 + 28);           // cell 1 FirstTuft must be 0
        Assert.Throws<FormatException>(() => GrassFile.Read(badChain));
    }

    [Fact]
    public void LodFollowsTheClientCurve()
    {
        Assert.Equal((0, 1f), GrassRendering.Lod(5f)!.Value);
        Assert.Equal((0, 1f), GrassRendering.Lod(20f)!.Value);
        var mid = GrassRendering.Lod(60f)!.Value;                       // t = 0.5, 0.5^0.8 * 3.9999 = 2.297
        Assert.Equal(2, mid.Level);
        Assert.Equal(0.703f, mid.Shrink, 2);
        Assert.Equal(3, GrassRendering.Lod(99.9f)!.Value.Level);
        Assert.Null(GrassRendering.Lod(100f));
    }

    [ClientFact]
    public void ReadsGrassIni()
    {
        var ini = GrassIni.Load(ClientInstall.Resource(GrassIni.RelativePath));
        Assert.Equal(new[] { 0, 1, 2, 3, 4, 5 }, ini.Types.Keys.OrderBy(k => k).ToArray());
        var four = ini.Get(4);
        Assert.Equal(("grass/grass.tga", 1.6f, 4, 4, 0.6f, 0.8f), (four.TexturePath, four.BlockDist, four.FrameColumns, four.FrameRows, four.MaxWidth, four.MaxHeight));
        Assert.Equal(64, four.ViewRadiusCells);                         // trunc(100 / 1.6 + 0.5) + 1
        Assert.Equal(("grass/flower.tga", 2), (ini.Get(2).TexturePath, ini.Get(2).FrameColumns));
        Assert.Equal(1f, ini.Get(99).BlockDist);                        // client defaults for a missing section
        Assert.Null(four.Technique);
    }

    [ClientFact]
    public void AllGrassFilesDecode()
    {
        var failures = new List<string>();
        int files = 0;
        long tufts = 0;
        foreach (string file in ClientInstall.Files(".grs"))
        {
            files++;
            try
            {
                var grass = GrassFile.Load(file);
                Assert.Equal(grass.Count, grass.Tufts.Length);
                foreach (var cell in grass.Cells)
                {
                    Assert.Equal((cell.Count >> 1, cell.Count >> 2, cell.Count >> 3), (cell.Lod1Count, cell.Lod2Count, cell.Lod3Count));
                    Assert.InRange(cell.Count, 0, 18);                     // 12..18 random ray casts per cell
                    if (cell.IsEmpty) { Assert.True(cell.MinY > cell.BoundsTop); continue; }
                    float min = float.MaxValue;
                    bool topIsAStep = false;
                    for (int k = 0; k < cell.Count; k++)
                    {
                        var t = grass.Tufts[cell.FirstTuft + k];
                        Assert.True(t.OffsetX < 64 && t.OffsetZ < 64 && t.Reserved == 0);
                        min = Math.Min(min, t.Y);
                        topIsAStep |= cell.BoundsTop == t.HeightStep;
                    }
                    Assert.Equal(min, cell.MinY);
                    Assert.True(topIsAStep);                                // the generator bug: a height step, not a Y
                }
                tufts += grass.Count;
            }
            catch (Exception e) when (e is FormatException || e is Xunit.Sdk.XunitException)
            {
                failures.Add(Path.GetFileName(file) + ": " + e.Message);
            }
        }
        Assert.Empty(failures);
        Assert.True(files >= 56, files + " files");
        Assert.True(tufts > 1_500_000, tufts + " tufts");
    }

    /// <summary>
    /// Every scene MODEL with grass= has FILENAME.grs (except four 0.70 scenes the client would generate at run time),
    /// the grid starts at the grass model's bbox corner with trunc(size / BlockDist) + 1 cells, and each tuft sits on the
    /// model's top surface at its X/Z. Two original data faults are expected: scene 1001999 reuses g11001001 (baked with
    /// type 0, BlockDist 1.0) as type 3 (BlockDist 1.2), and gr036001 was baked before its model was raised by about 7.
    /// </summary>
    [ClientFact]
    public void TuftsLandOnTheirGrassModel()
    {
        var locator = ClientInstall.Locator;
        var ini = GrassIni.Load(ClientInstall.Resource(GrassIni.RelativePath));
        var missing = new List<string>();
        var problems = new List<string>();
        int models = 0, checkedTufts = 0;
        foreach (string sceneFile in Directory.EnumerateFiles(ClientInstall.Resource("ini/scenes"), "*.ini"))
        {
            var scene = SceneDefinition.Load(sceneFile);
            foreach (var model in scene.Models)
            {
                string? grassValue = model.Section.Get("grass");
                if (grassValue == null) continue;
                models++;
                Assert.Equal("grass", model.Technique, ignoreCase: true);
                string? grsPath = locator.Find(GrassFile.RelativePathFor(model.FileName));
                if (grsPath == null) { missing.Add(scene.SceneId + ":" + model.FileName); continue; }
                var type = ini.Get(int.Parse(grassValue));
                var grass = GrassFile.Load(grsPath);
                var gm = GmModel.Load(locator.FindSceneModel(model)!.Value.Path);
                Vector3 lo = gm.BoundsCenter - gm.BoundsSize * 0.5f;
                if (Math.Abs(grass.OriginX - lo.X) > 0.01f || Math.Abs(grass.OriginZ - lo.Z) > 0.01f)
                    problems.Add($"{model.FileName}: origin {grass.OriginX},{grass.OriginZ} vs bbox corner {lo.X},{lo.Z}");
                float columns = gm.BoundsSize.X / type.BlockDist, rows = gm.BoundsSize.Z / type.BlockDist;
                if (grass.Columns < columns - 0.01f || grass.Columns > columns + 1 || grass.Rows < rows - 0.01f || grass.Rows > rows + 1)
                    problems.Add($"{scene.SceneId}:{model.FileName}: grid");
                var surface = new TopSurface(gm);
                int bad = 0, step = Math.Max(1, grass.Count / 400);
                for (int i = 0; i < grass.Count; i += step)
                {
                    var p = grass.TuftPosition(grass.Tufts[i], type.BlockDist);
                    float? top = surface.HeightAt(p.X, p.Z);
                    checkedTufts++;
                    if (top == null || Math.Abs(top.Value - p.Y) > 0.02f) bad++;
                }
                if (bad > 0) problems.Add($"{scene.SceneId}:{model.FileName}: tufts off the surface");
            }
        }
        Assert.Equal(new[] { "1001999:g11001001: grid", "1001999:g11001001: tufts off the surface", "1036001:gr036001: tufts off the surface" },
                     problems.OrderBy(p => p, StringComparer.Ordinal).ToArray());
        Assert.True(models >= 57 && checkedTufts > 10000, models + " models, " + checkedTufts + " tufts");
        Assert.True(missing.Count == 0 || missing.Count == 4, string.Join(", ", missing));
    }

    /// <summary>Highest triangle of a model at an X/Z (what the client's downward ray hits first).</summary>
    private sealed class TopSurface
    {
        private const float Bucket = 4f;
        private readonly Dictionary<(int, int), List<(Vector3 A, Vector3 B, Vector3 C)>> _grid = new();

        public TopSurface(GmModel gm)
        {
            foreach (var obj in gm.Objects)
            {
                var positions = gm.Buffers[obj.BufferIndex].Positions;
                foreach (var (a, b, c) in gm.ObjectTriangles(obj))
                {
                    var tri = (positions[a], positions[b], positions[c]);
                    int x0 = Cell(Math.Min(tri.Item1.X, Math.Min(tri.Item2.X, tri.Item3.X))), x1 = Cell(Math.Max(tri.Item1.X, Math.Max(tri.Item2.X, tri.Item3.X)));
                    int z0 = Cell(Math.Min(tri.Item1.Z, Math.Min(tri.Item2.Z, tri.Item3.Z))), z1 = Cell(Math.Max(tri.Item1.Z, Math.Max(tri.Item2.Z, tri.Item3.Z)));
                    for (int x = x0; x <= x1; x++)
                        for (int z = z0; z <= z1; z++)
                        {
                            if (!_grid.TryGetValue((x, z), out var list)) _grid[(x, z)] = list = new();
                            list.Add(tri);
                        }
                }
            }
        }

        private static int Cell(float v) => (int)Math.Floor(v / Bucket);

        public float? HeightAt(float x, float z)
        {
            if (!_grid.TryGetValue((Cell(x), Cell(z)), out var list)) return null;
            float? best = null;
            foreach (var (a, b, c) in list)
            {
                float d = (b.Z - c.Z) * (a.X - c.X) + (c.X - b.X) * (a.Z - c.Z);
                if (Math.Abs(d) < 1e-9f) continue;
                float u = ((b.Z - c.Z) * (x - c.X) + (c.X - b.X) * (z - c.Z)) / d;
                float v = ((c.Z - a.Z) * (x - c.X) + (a.X - c.X) * (z - c.Z)) / d;
                float w = 1 - u - v;
                const float eps = -1e-4f;
                if (u < eps || v < eps || w < eps) continue;
                float y = u * a.Y + v * b.Y + w * c.Y;
                if (best == null || y > best) best = y;
            }
            return best;
        }
    }
}
