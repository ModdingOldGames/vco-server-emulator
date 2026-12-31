using System.Text.Json;
using VoyageCentury.Core.Data;
using VoyageCentury.Core.Persistence;
using Xunit;

namespace OpenVCO.Integration.Tests;

/// <summary>Land drops after the BBO import of 2026-12-29 (docs/bbo-ingest-1229.md): the doubled Fine Wool, Spun Gold, leather.</summary>
[Collection("server")]
public sealed class LandDrops1229Tests(ServerFixture fixture)
{
    private const string Wool = "IDName00000248", FineWool = "IDName00000250", WoolSeedSlot = "IDName00004417", SpunGold = "IDName00000252";

    private int Percent(string monster, string item)
        => GameplayData.For(fixture.Server!.Settings).LootTables["research:" + monster].Where(d => d.Item == item).Sum(d => d.ChancePercent);

    [ClientInstallTheory]
    [InlineData("Goat")]
    [InlineData("Bellwether")]
    public void Fine_wool_falls_half_as_often_as_wool(string monster)
    {
        Assert.Equal((30, 15, 0), (Percent(monster, Wool), Percent(monster, FineWool), Percent(monster, WoolSeedSlot)));
        RecipeIngredient cloth = Assert.Single(RecipeBook.For(fixture.Server!.Settings).ByName["IDName00003840"].Ingredients);
        Assert.Equal((FineWool, 5), (cloth.Name, cloth.Amount));
    }

    [Fact]
    public void Saved_cashmere_becomes_fine_wool()
    {
        var bag = JsonSerializer.Deserialize<Dictionary<int, ItemStack>>($$$"""{"3":{"Name":"{{{WoolSeedSlot}}}","Photo":190419,"Amount":17}}""")!;
        Assert.Equal((FineWool, 190419, 17), (bag[3].Name, bag[3].Photo, bag[3].Amount));
    }

    [ClientInstallFact]
    public void Spun_gold_falls_from_the_level_50_spiders_as_on_bbo()
        => Assert.Equal((7, 7, 7, 30), (Percent("Dead Skin Spider", SpunGold), Percent("Giant Tarantula", SpunGold), Percent("Poisonous Tarantula", SpunGold), Percent("Black Spider", SpunGold)));

    /// <summary>Level 1 leather of hares and foxes and level 2 leather of goats, bellwethers and reindeer: the same chance a kill.</summary>
    [ClientInstallFact]
    public void Level_1_and_level_2_leather_fall_alike()
    {
        Assert.All(new[] { "Hare", "Red Fox" }, m => Assert.Equal(30, Percent(m, "IDName_CJ002171")));
        Assert.All(new[] { "Goat", "Bellwether", "Reindeer" }, m => Assert.Equal(30, Percent(m, "IDName_CJ002172")));
    }
}
