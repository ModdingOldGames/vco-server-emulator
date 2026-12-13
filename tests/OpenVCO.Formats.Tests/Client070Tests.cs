using OpenVCO.Formats.Actors;
using OpenVCO.Formats.Animation;
using OpenVCO.Formats.Scenes;
using OpenVCO.Formats.Ui;

namespace OpenVCO.Formats.Tests;

/// <summary>
/// The 0.70 (Sept 2009) client, the primary target: every bulk reader test runs again against it
/// ($VCO_CLIENT_PATH_070), plus the 0.70-only data (animation_new, damaged COL files, changed UI layouts).
/// </summary>
public class Client070Tests
{
    [Client070Fact] public void AllTexturesParse() { using (ClientInstall.Use070()) new TxTextureTests().AllClientTexturesParse(); }
    [Client070Fact] public void AllModelsParse() { using (ClientInstall.Use070()) new GmModelTests().AllClientModelsParse(); }
    [Client070Fact] public void AllAnimationFilesParse() { using (ClientInstall.Use070()) new AnimationTests().AllAnimationFilesParse(); }
    [Client070Fact] public void AllSceneInisAndPathGridsParse() { using (ClientInstall.Use070()) new SceneTests().AllSceneInisAndPathGridsParse(); }
    [Client070Fact] public void AthensSceneDefinition() { using (ClientInstall.Use070()) new SceneTests().ReadsAthensSceneDefinition(); }
    [Client070Fact] public void SceneModelHasMatchingCol() { using (ClientInstall.Use070()) new GmModelTests().SceneModelHasCollisionBlockAndMatchingCol(); }
    [Client070Fact] public void ManSkeletonMatchesBindPose() { using (ClientInstall.Use070()) new AnimationTests().ManSkeletonMatchesActorBindPose(); }
    [Client070Fact] public void PlayerAssembles() { using (ClientInstall.Use070()) new ActorTests().AssemblesAPlayerFromAppearanceProperties(); }
    [Client070Fact] public void NpcsAndCreaturesResolve() { using (ClientInstall.Use070()) new ActorTests().ResolvesNpcAndCreatureModels(); }
    [Client070Fact] public void EveryActorResolvesConsistently() { using (ClientInstall.Use070()) new ActorTests().EveryActorResolvesConsistently(); }
    [Client070Fact] public void UiTablesLoad() { using (ClientInstall.Use070()) new UiTests().LoadsTheInstallTables(); }
    [Client070Fact] public void GrassIniReads() { using (ClientInstall.Use070()) new GrassTests().ReadsGrassIni(); }
    [Client070Fact] public void AllGrassFilesDecode() { using (ClientInstall.Use070()) new GrassTests().AllGrassFilesDecode(); }
    [Client070Fact] public void GrassTuftsLandOnTheirModel() { using (ClientInstall.Use070()) new GrassTests().TuftsLandOnTheirGrassModel(); }

    [Client070Fact]
    public void DetectsTheClientVersion()
    {
        Assert.Equal(ClientVersion.V070, ClientVersion.Detect(ClientInstall.Path070));
        Assert.Equal(ClientVersion.V070, ClientVersion.Detect(System.IO.Path.Combine(ClientInstall.Path070, "resource")));
        if (ClientInstall.Available) Assert.Equal(ClientVersion.V121, ClientVersion.Detect(ClientInstall.DefaultPath));
        Assert.Null(ClientVersion.Detect(System.IO.Path.GetTempPath()));
        Assert.Equal("generated-121", ClientVersion.GeneratedFolderName(ClientVersion.Parse("1.21")));
        Assert.Equal("generated", ClientVersion.GeneratedFolderName(ClientVersion.Parse("auto") ?? ClientVersion.Default));
    }

    [Client070Fact]
    public void ColFilesReadLenientlyIncludingTheDamagedOnes()
    {
        int damaged = 0, files = 0;
        foreach (string file in ClientInstall.Files070(".col"))
        {
            files++;
            var colors = ColFile.Load(file);
            long size = new FileInfo(file).Length;
            Assert.Equal(size / 4, colors.Length);
            if (!ColFile.IsWholeSize(size)) damaged++;
        }
        Assert.True(files > 3000);
        Assert.Equal(5, damaged);                                            // SENG_3/0/4 (scene 011), LEAF_4 (601), TREE_0 (701)
    }

    [Client070Fact]
    public void NewActionSetIsUsedWhenOldActionIsOff()
    {
        var locator = new ResourceLocator(ClientInstall.Path070);
        Assert.True(locator.HasNewActionSet);
        var old = new ActorResolver(locator).Resolve(3001001, ActorTests.Player)!;
        Assert.DoesNotContain("animation_new", old.AnPath!, StringComparison.OrdinalIgnoreCase);
        locator = new ResourceLocator(ClientInstall.Path070) { NewActions = true };
        var fresh = new ActorResolver(locator).Resolve(3001001, ActorTests.Player)!;
        Assert.Contains("animation_new", fresh.AnPath!, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("animation_new", fresh.AniPath!, StringComparison.OrdinalIgnoreCase);
        Assert.Contains(Path.DirectorySeparatorChar + "animation" + Path.DirectorySeparatorChar, fresh.BonPath!, StringComparison.OrdinalIgnoreCase);
        var an = AnFile.Load(fresh.AnPath!);
        Assert.Equal(AnFile.Load(old.AnPath!).BoneCount, an.BoneCount);   // same skeleton, fewer frames
        var clips = AniFile.Load(fresh.AniPath!);
        Assert.Contains(clips.Clips, c => c.Name.Equals("standing0", StringComparison.OrdinalIgnoreCase));
    }

    [Client070Fact]
    public void UiWindowsBuildWith070Layouts()
    {
        UiLibrary lib;
        using (ClientInstall.Use070()) lib = UiLibrary.Load(ClientInstall.Locator);
        var goods = lib.Open("dlgRoleGoods")!;
        Assert.Equal(349, goods.Width);
        Assert.Equal(190, goods.Height);                                     // 188 in 1.21
        var login = lib.Open("login")!;
        Assert.Equal(UiControlKind.InputBox, login.Find("wndAccount")!.Find("Input_account")!.Kind);
        var hud = lib.Open("hud")!;
        Assert.NotEmpty(hud.Find("ControlPanel")!.Children);
    }
}
