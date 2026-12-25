using OpenVCO.Bots.Knowledge;
using VoyageCentury.Core.Data;
using Xunit;

namespace OpenVCO.Integration.Tests;

/// <summary>
/// What the BBO checkpoint 20261225T0655Z showed to be plain gaps on our side (docs/research/bbo-deep/econ.md, "What was changed"):
/// the ten ores have the grades of the 2008 list, four traders sell the goods their 2007 list names, Aden's coffee costs what it
/// costs elsewhere, ship-building uses the measured compose timer, and a crop shows the level of its seed.
/// </summary>
[Collection("server")]
public sealed class EconFixes1225Tests
{
    private const string GenericOre = "IDName00004592", Coffee = "IDName00000266";
    private static readonly string[] Ores =
    [
        "IDName00004591", "IDName00004593", "IDName00004594", "IDName00004595", "IDName00004596",
        "IDName00004597", "IDName00004598", "IDName00004599", "IDName00004600", "IDName00004601",
    ];

    private readonly ServerFixture _fixture;

    public EconFixes1225Tests(ServerFixture fixture) => _fixture = fixture;

    [ClientInstallFact]
    public void The_ten_ores_have_the_grades_of_the_2008_list_and_every_one_can_be_mined()
    {
        var context = _fixture.Server!.Context;
        List<ResourceNode> mines = GameplayData.For(context.Settings).Nodes.Where(n => n.Skill == "SKILL_MINING").ToList();
        Assert.NotEmpty(mines);
        for (int i = 0; i < Ores.Length; i++)
        {
            Assert.Equal(i + 1, ItemCatalog.Number(Ores[i], "Level"));
            var yields = mines.SelectMany(n => n.Yields).Where(y => y.Item == Ores[i]).ToList();
            Assert.True(yields.Count > 0, $"no mine gives {context.Data.NameOf(Ores[i])}");
            Assert.All(yields, y => Assert.Equal(i + 1, y.Level));
        }
        Assert.DoesNotContain(mines, n => n.Yields.Any(y => y.Item == GenericOre));
        Assert.True(context.Data.PriceOf(GenericOre) > 0, "the generic Ore must stay an article for the bags that hold it");
    }

    [ClientInstallFact]
    public void Athens_gives_iron_ore_at_study_two_and_no_fewer_finds_than_before()
    {
        ResourceNode mine = GameplayData.For(_fixture.Server!.Context.Settings).Nodes.Single(n => n.Scene == 1024999 && n.Skill == "SKILL_MINING");
        var share = GatheringRules.Distribution(mine.Yields).ToDictionary(d => d.Yield.Item, d => (d.Yield.Level, d.Probability));
        Assert.Equal((1, 0.6), share["IDName00004591"]);
        Assert.Equal((2, 0.3), share["IDName00004593"]);
        Assert.Equal(3, share["IDName00004594"].Level);
        Assert.Equal(1.0, share.Values.Sum(v => v.Probability), 6);
    }

    [ClientInstallFact]
    public void The_traders_sell_what_their_2007_list_names()
    {
        List<MarketPort> ports = GameplayData.For(_fixture.Server!.Context.Settings).Ports;
        int Price(string place, string good) => ports.Single(p => p.Place == place).Produces.GetValueOrDefault(good);
        Assert.Equal(26, Price("Beirut", "IDName00000913"));    // Tomato
        Assert.Equal(256, Price("Beirut", "IDName00003500"));   // Jewelry
        Assert.Equal(256, Price("Genoa", "IDName00003500"));
        Assert.Equal(248, Price("Malacca", "IDName00003451"));  // Marijuana (BBO price, no 2007 one)
        Assert.Equal(142, Price("Seoul", "IDName00003430"));    // Kimchi
        Assert.Equal(256, Price("Edo", "IDName00003513"));      // Kimono
        Assert.Equal(256, Price("Nagasaki", "IDName00003513"));
        // Coffee: one price in every port that grows it; carried to the next port it earns no more than Aden's other goods
        Assert.All(ports.Where(p => p.Produces.ContainsKey(Coffee)), p => Assert.Equal(128, p.Produces[Coffee]));
    }

    [Fact]
    public void Ship_building_uses_the_measured_compose_timer()
    {
        var rules = new RecipeRules();
        var figurehead = new RecipeDefinition { Name = "IDName00003990", Category = "SKILL_SHIPBUILDING", Seconds = 5 };
        Assert.Equal(5000, rules.CraftMilliseconds(figurehead, 1));   // BBO's 10 s would be slower than ours
        Assert.Equal(3000, rules.CraftMilliseconds(figurehead, 3));
        Assert.Equal(1000, rules.CraftMilliseconds(figurehead, 6));
        var hat = new RecipeDefinition { Name = "IDName00003541", Category = "SKILL_SEWING", Seconds = 5 };
        Assert.Equal(5000, rules.CraftMilliseconds(hat, 40));
    }

    [ClientInstallFact]
    public void A_crop_shows_the_level_of_its_seed()
    {
        Assert.NotNull(_fixture.Server);
        foreach ((string crop, int level) in new[] { ("IDName00000247", 3), ("IDName00000258", 2), ("IDName00000259", 2), ("IDName00000263", 3), ("IDName00000264", 4), ("IDName00000252", 8) })
        {
            Assert.Equal(level, ItemCatalog.Number(crop, "Level"));
            Assert.Equal(level, Crops070.ByCrop(crop)!.Level);
        }
    }
}
