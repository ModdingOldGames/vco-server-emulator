using OpenVCO.Formats.Textures;

namespace OpenVCO.Formats.Tests;

public class TxTextureTests
{
    private static byte[] Build(uint flags, int width, int height, int mips, TxFormat format, params byte[][] levels)
    {
        using var stream = new MemoryStream();
        using var writer = new BinaryWriter(stream);
        writer.Write(flags);
        writer.Write(width);
        writer.Write(height);
        writer.Write(mips);
        writer.Write((uint)format);
        writer.Write(levels[0].Length);
        foreach (var level in levels) writer.Write(level);
        return stream.ToArray();
    }

    [Fact]
    public void DecodesDxt1SolidBlock()
    {
        // c0 = pure red (0xF800), c1 = black, all indices 0.
        var block = new byte[] { 0x00, 0xF8, 0x00, 0x00, 0, 0, 0, 0 };
        var tx = TxTexture.Read(Build(0, 4, 4, 1, TxFormat.Dxt1, block));
        Assert.Equal(TxFormat.Dxt1, tx.Format);
        var rgba = tx.DecodeRgba32();
        Assert.Equal(new byte[] { 255, 0, 0, 255 }, rgba[..4]);
    }

    [Fact]
    public void ReadsMipChainOfArgb()
    {
        var level0 = Enumerable.Repeat(new byte[] { 10, 20, 30, 40 }, 4).SelectMany(x => x).ToArray(); // 2x2
        var level1 = new byte[] { 1, 2, 3, 4 };
        var tx = TxTexture.Read(Build(0, 2, 2, 2, TxFormat.A8R8G8B8, level0, level1));
        Assert.Equal(2, tx.LevelCount);
        Assert.Equal(new byte[] { 30, 20, 10, 40 }, tx.DecodeRgba32()[..4]);
        Assert.Equal(new byte[] { 3, 2, 1, 4 }, tx.DecodeRgba32(1));
    }

    [Fact]
    public void CubeMapWithFaceBitsHasOneLevelPerFace()
    {
        var face = new byte[4 * 4 * 2];
        var tx = TxTexture.Read(Build(0xFE02, 4, 4, 6, TxFormat.R5G6B5, face, face, face, face, face, face));
        Assert.True(tx.IsCubeMap);
        Assert.Equal(6, tx.FaceCount);
        Assert.Equal(1, tx.LevelCount);
    }

    [ClientFact]
    public void ReadsKnownClientTexture()
    {
        var tx = TxTexture.Load(ClientInstall.Resource("TEXTURES/025s.bmp.tx"));
        Assert.Equal((256, 256, TxFormat.Dxt5, 7), (tx.Width, tx.Height, tx.Format, tx.LevelCount));
        Assert.Equal(65536, tx.FirstLevelSize);
        Assert.Equal(256 * 256 * 4, tx.DecodeRgba32().Length);
    }

    [ClientFact]
    public void AllClientTexturesParse()
    {
        var failures = new List<string>();
        int count = 0;
        foreach (string file in ClientInstall.Files(".tx"))
        {
            count++;
            try { TxTexture.Load(file); }
            catch (FormatException e) { failures.Add(file + ": " + e.Message); }
        }
        Assert.True(count > 10000, "expected the full texture set");
        Assert.Empty(failures);
    }
}
