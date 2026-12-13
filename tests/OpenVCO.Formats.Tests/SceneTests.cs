using OpenVCO.Formats.Misc;
using OpenVCO.Formats.Scenes;

namespace OpenVCO.Formats.Tests;

public class SceneTests
{
    [Fact]
    public void DecodesPathRuns()
    {
        var data = new List<byte>();
        foreach (int v in new[] { 2, 2, 3, -1 }) data.AddRange(BitConverter.GetBytes(v));
        var grid = PathGrid.Read(data.ToArray());
        Assert.Equal((2, 2), (grid.Columns, grid.Rows));
        Assert.True(grid.IsOpen(0, 0));
        Assert.False(grid.IsOpen(1, 1));
    }

    [Fact]
    public void DecodesFolderInfo()
    {
        using var stream = new MemoryStream();
        using var w = new BinaryWriter(stream);
        w.Write(new byte[6]);
        w.Write(1u);
        w.Write((ushort)5);
        w.Write("a.ini"u8.ToArray());
        w.Write(123u);
        w.Write(2u);
        var info = FolderInfo.Read(stream.ToArray());
        Assert.Equal(("a.ini", 123u, 2u), (info.Entries[0].Name, info.Entries[0].Size, info.Entries[0].Version));
    }

    [ClientFact]
    public void ReadsAthensSceneDefinition()
    {
        var locator = ClientInstall.Locator;
        var scene = SceneDefinition.Load(locator.FindScene(1001001)!);
        Assert.True(scene.IsCity);
        Assert.Equal("walk_patch", scene.WalkPatch!.FileName);
        var main = scene.Models[0];
        Assert.Equal("1001001", main.FileName);
        Assert.Equal("SCENE/001/001/1001001.GM", main.ModelFile);
        Assert.Contains(@"SCENE\001\001\", main.TexturePaths);
        foreach (var model in scene.Models.Where(m => m.FileName != "BAIYUN"))
            Assert.NotNull(locator.FindSceneModel(model));
        Assert.Equal(30, scene.PreloadModels.Count);
    }

    [ClientFact]
    public void AllSceneInisAndPathGridsParse()
    {
        var failures = new List<string>();
        foreach (string file in Directory.EnumerateFiles(ClientInstall.Resource("ini/scenes"), "*.ini"))
            try { SceneDefinition.Load(file); } catch (FormatException e) { failures.Add(file + ": " + e.Message); }
        foreach (string file in ClientInstall.Files(".path"))
            try { PathGrid.Load(file); } catch (FormatException e) { failures.Add(file + ": " + e.Message); }
        Assert.Empty(failures);
    }

    [ClientFact]
    public void ObjectDefinitionNamesAnimationAndBone()
    {
        var definition = ObjectDefinition.Load(ClientInstall.Resource("ini/objects/3201001.ini"));
        Assert.Equal("object\\3201001", definition.Main.Model);
        Assert.Equal("man", definition.Main.Animation);
        Assert.Equal("3201001", definition.Main.Bone);
        Assert.Contains(definition.Parts, p => p.SectionName == "HeadT");
    }
}
