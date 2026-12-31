using OpenVCO.Formats.Navigation;
using VoyageCentury.Core.Data;
using VoyageCentury.Core.Sessions;
using Xunit;
using Xunit.Abstractions;

namespace OpenVCO.Integration.Tests;

/// <summary>
/// MINE-01: the ore heaps of the Athens Suburb Mining District (1024999) floated on and beside the boulders. Every ring
/// object of a district (ore heaps, plants) stands on the walk surface of the district's floor, clear of low rocks.
/// </summary>
[Collection("server")]
public sealed class GatherSpotGroundTests
{
    private readonly ServerFixture _fixture;
    private readonly ITestOutputHelper _output;

    public GatherSpotGroundTests(ServerFixture fixture, ITestOutputHelper output) { _fixture = fixture; _output = output; }

    /// <summary>Player report 2026-12-28: the target frame stayed empty for plants, trees and ore. Each shows the article it gives.</summary>
    [Client070InstallFact]
    public void Every_plant_tree_and_ore_heap_has_a_picture()
    {
        var data = _fixture.Server!.Context.Data;
        var spots = ClientSession.BuildGatherSpots(GameplayData.For(_fixture.Server.Settings), data.Scenes);
        Assert.NotEmpty(spots);
        string pictures = Path.Combine(data.Scenes.ResourcePath, "TEXTURES", "prop");
        var without = spots.Select(spot => (spot.Node.Name, spot.Model, Photo: ClientSession.GatherPicture(data, spot))).Distinct()
            .Where(s => s.Photo <= 0 || !Directory.EnumerateFiles(pictures, s.Photo + ".*").Any()).ToList();
        foreach (var picture in spots.Select(spot => (spot.Node.Skill, spot.Model, Photo: ClientSession.GatherPicture(data, spot))).Distinct()) _output.WriteLine(picture.ToString());
        Assert.True(without.Count == 0, string.Join("; ", without));
    }

    [Client070InstallFact]
    public void Ore_heaps_stand_on_the_mine_floor()
    {
        var gameplay = GameplayData.For(_fixture.Server!.Settings);
        var scenes = _fixture.Server.Context.Data.Scenes;
        var spots = ClientSession.BuildGatherSpots(gameplay, scenes);
        var mine = spots.Where(s => s.Node.Scene == 1024999 && s.SelectState == ClientSession.OreSelectState).ToList();
        Assert.NotEmpty(mine);
        var map = OpenGroundCache.Get(scenes.ResourcePath, 1024999);
        Assert.NotNull(map);
        foreach (var s in mine)
        {
            (int cx, int cz) = map!.Cell(s.X, s.Z);
            float ground = map.Ground(cx, cz);
            _output.WriteLine($"{s.Id} ({s.X:0.0}, {s.Y:0.00}, {s.Z:0.0}) ground {ground:0.00}");
            Assert.False(float.IsNaN(ground), $"ore heap {s.Id} off the walk surface");
            Assert.InRange(s.Y - ground, -0.05f, 0.05f);
            Assert.InRange(ground - s.Node.Y, -0.6f, 0.6f);
            for (int dz = -2; dz <= 2; dz++)
            for (int dx = -2; dx <= 2; dx++)
            {
                if ((dx * dx + dz * dz) * map.CellSize * map.CellSize > 2.25f) continue;
                float top = map.Top(cx + dx, cz + dz);
                Assert.False(!float.IsNaN(top) && top - ground > 0.3f && top - ground < 2.5f, $"ore heap {s.Id} against a rock");
            }
        }
    }
}
