using VoyageCentury.Core.Data;
using VoyageCentury.Core.Hosting;
using VoyageCentury.Core.Sessions;
using OpenVCO.Bots.Knowledge;
using Xunit;
using Xunit.Abstractions;

namespace OpenVCO.Integration.Tests;

/// <summary>
/// The BBO live survey applied by Generator.BboSpawns070 (docs/research/bbo-atlas-spawns.md): guard posts with their facing,
/// wild plant spots with the Crops070 plant models, spawns in BBO's regions on open ground, documented 0.70 HP kept.
/// </summary>
[Collection("server")]
public sealed class BboSpawnsTests
{
    private readonly ServerFixture _fixture;
    private readonly ITestOutputHelper _output;

    public BboSpawnsTests(ServerFixture fixture, ITestOutputHelper output)
    {
        _fixture = fixture;
        _output = output;
    }

    private EmbeddedServer Server => _fixture.Server!;

    [Client070InstallFact]
    public void Bbo_guard_posts_stand_on_open_ground_with_their_facing()
    {
        (List<CityGuards.Post> posts, HashSet<int> surveyed) = CityGuards.LoadPosts(Server.Settings);
        Assert.True(posts.Count >= 300, $"only {posts.Count} BBO guard posts");
        List<MonsterDefinition> guards = Server.Context.Data.Monsters.Values.Where(m => m.Guard).ToList();
        _output.WriteLine($"{posts.Count} posts in {surveyed.Count} scenes; {guards.Count} guards loaded");
        // Beirut Suburb: the posts BBO shows, facing as seen; in the towns only the town guards (TownGuardsTests), in their
        // guarded cities and docks
        List<MonsterDefinition> beirut = guards.Where(g => g.Scene == 1030999).ToList();
        Assert.NotEmpty(beirut);
        Assert.All(beirut, g => Assert.InRange(g.Facing, 0, 3599));
        Assert.All(guards, g => Assert.True(g.TownGuard ? PvpRules.Default.Guarded(g.Scene, pirate: false) : g.Scene % 1000 == 999, $"guard {g.Id} in scene {g.Scene}"));
        Assert.Contains(guards, g => g.TownGuard && g.Scene == 1030001 && g.Facing >= 0);
        // Athens Suburb: BBO saw no guards there, the gate guess stays
        Assert.Contains(guards, g => g.Scene == 1024999 && g.Facing < 0);
        Assert.DoesNotContain(guards, g => PvpRules.Default.SafeGroups.Contains(g.Scene / 1000) || PvpRules.Default.PirateHavenGroups.Contains(g.Scene / 1000));
        var problems = new List<string>();
        foreach (MonsterDefinition g in guards.Where(g => g.Facing >= 0))
            if (ContentFixes.LandGrid(Server.Settings, g.Scene) is { } grid && !grid.IsWalkable(g.X, g.Z))
                problems.Add($"{g.Scene} {g.Name} ({g.Id}) off the walk grid at ({g.X:F1}, {g.Z:F1})");
        foreach (string p in problems.Take(20)) _output.WriteLine(p);
        Assert.Empty(problems);
    }

    [Client070InstallFact]
    public void Wild_plants_stand_where_bbo_shows_them_with_their_crop_models()
    {
        GameplayData gameplay = GameplayData.For(Server.Settings);
        Assert.True(gameplay.WildPlants.Count >= 300, $"only {gameplay.WildPlants.Count} wild plant spots");
        Assert.All(gameplay.WildPlants, w => Assert.NotNull(Crops070.ByCrop(w.Crop)));
        var spots = ClientSession.BuildGatherSpots(gameplay, Server.Context.Data.Scenes);
        // Athens Suburb: BBO's hemp, flax and cotton spots, served as the agricultural district's plants
        List<WildPlantSpot> athens = gameplay.WildPlants.Where(w => w.Scene == 1024999).ToList();
        Assert.NotEmpty(athens);
        foreach (WildPlantSpot w in athens.Take(10))
            Assert.Contains(spots, s => s.Node.Scene == 1024999 && s.Node.Skill == ClientSession.PlantingSkill && s.Model == Crops070.ByCrop(w.Crop)!.Model
                                        && MathF.Abs(s.X - w.X) < 0.01f && MathF.Abs(s.Z - w.Z) < 0.01f);
        // a scene with spots but no district (Thassos) still serves them, picking only; the district's own spots lie in its fields
        Assert.Contains(spots, s => s.Node.Scene == 1502001 && s.Node.Id == "1502001-wild");
        Assert.All(spots.Where(s => s.Node.Scene == 1024999 && s.Node.Skill == ClientSession.PlantingSkill && !s.Node.Id.EndsWith("-wild")),
            s => Assert.True(ClientSession.InDistrict(s.Node, s.X, s.Z), $"{s.Id} outside its district"));
    }

    [Client070InstallFact]
    public void Bbo_spawn_regions_keep_documented_hp()
    {
        GameData data = Server.Context.Data;
        // documented 0.70 HP stays where BBO shows another value (Tomb Raiders: 0.70 190 HP, BBO 2880)
        MonsterDefinition raider = data.Monsters.Values.First(m => m.Name == "Tomb Raider Swordsman" && m.Scene == 1032999);
        Assert.Equal(190, raider.Hp);
        // BBO's concurrent count in its regions (Seville Suburb: 11 jackals seen at once)
        List<MonsterDefinition> regional = data.Monsters.Values.Where(m => m.Scene == 1012999 && m.Name == "Jackal").ToList();
        Assert.True(regional.Count >= 8, $"{regional.Count} jackals in Seville Suburb (BBO: 11)");
    }

    [Client070InstallFact]
    public void A_story_article_a_bbo_placed_monster_drops_stays_a_task_article()
    {
        // Abdallah (Thassos, new to us from BBO) drops Quality Brandy (RU forum 2007); the story 518 step still asks for it
        Assert.Equal("Task", ItemCatalog.Text("IDName00004508", "GoodsType"));
        GameplayData gameplay = GameplayData.For(Server.Settings);
        MonsterDefinition abdallah = Server.Context.Data.Monsters.Values.First(m => m.Name == "Abdallah" && m.Scene == 1502001);
        Assert.Contains(gameplay.LootTables[abdallah.Loot!], d => d.Item == "IDName00004508");
    }
}
