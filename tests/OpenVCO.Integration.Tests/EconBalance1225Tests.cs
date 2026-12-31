using VoyageCentury.Core.Data;
using VoyageCentury.Core.Sessions;
using Xunit;

namespace OpenVCO.Integration.Tests;

/// <summary>The owner's decisions of 2026-12-25 on the BBO economy data (docs/research/bbo-deep/econ.md): potions and ship parts succeed
/// at a flat 60 % whatever the skill, and the trade goods whose price was a guess cost what BBO's traders ask.</summary>
[Collection("server")]
public sealed class EconBalance1225Tests
{
    private readonly ServerFixture _fixture;

    public EconBalance1225Tests(ServerFixture fixture) => _fixture = fixture;

    [ClientInstallFact]
    public void Potions_and_ship_parts_succeed_at_sixty_percent_at_every_skill()
    {
        RecipeBook book = RecipeBook.For(_fixture.Server!.Context.Settings);
        List<RecipeDefinition> all = book.All.Where(r => r.FlatSuccess).ToList();
        // the potions and foods one learns on an expedition follow the same rule; every other one is an older recipe
        List<RecipeDefinition> flat = all.Where(r => !System.Text.RegularExpressions.Regex.IsMatch(r.Name, "^OVR1[0-9]{3,4}$")).ToList();
        Assert.Equal(15, flat.Count(r => r.Category == "SKILL_ALCHEMY"));
        Assert.Equal(98, flat.Count(r => r.Category == "SKILL_SHIPBUILDING"));
        Assert.Equal(113, flat.Count);
        foreach (RecipeDefinition recipe in all)
        {
            Assert.All(new[] { recipe.SkillLevel, recipe.SkillLevel + 5, 120 }, level => Assert.Equal(60, book.Chance(recipe, level)));
            Assert.Equal(70, book.Chance(recipe, 120, 10)); // the craft's success stunt still counts
        }
    }

    [ClientInstallFact]
    public void Other_crafts_and_the_ship_chests_still_get_better_with_the_skill()
    {
        RecipeBook book = RecipeBook.For(_fixture.Server!.Context.Settings);
        List<RecipeDefinition> rising = book.All.Where(r => r.SuccessPercent > 0 && !r.FlatSuccess).ToList();
        Assert.Contains(rising, r => r.Category == "SKILL_FOUNDRY");
        Assert.Contains(rising, r => r.Category == "SKILL_SEWING");
        Assert.Equal(3, rising.Count(r => r.Category == "SKILL_SHIPBUILDING"));
        Assert.All(rising, r => Assert.Equal(95, book.Chance(r, r.SkillLevel + 10)));
    }

    [ClientInstallFact]
    public void The_guessed_goods_cost_what_bbo_asks_and_never_sell_at_a_gain_where_they_are_made()
    {
        var context = _fixture.Server!.Context;
        List<MarketPort> ports = GameplayData.For(context.Settings).Ports;
        var prices = new Dictionary<string, int>
        {
            ["IDName00003503"] = 416,
            ["IDName00003449"] = 246,
            ["IDName00003451"] = 248,
            ["IDName00003467"] = 211,
            ["IDName00003468"] = 247,
            ["IDName00003474"] = 141,
            ["IDName00003484"] = 248,
            ["IDName00000271"] = 226,
            ["IDName00002789"] = 340,
            ["IDName00003466"] = 377,
            ["IDName00003480"] = 377,
            ["IDName00003481"] = 302,
            ["IDName00003495"] = 491,
            ["IDName00003497"] = 490,
            ["IDName00003498"] = 566,
            ["IDName00000274"] = 277,
            ["IDName00003499"] = 514,
            ["IDName00003509"] = 791,
            ["IDName00003470"] = 610,
        };
        foreach ((string good, int price) in prices)
        {
            Assert.Equal(price, context.Data.PriceOf(good));
            var makers = ports.Where(p => p.Produces.ContainsKey(good)).ToList();
            Assert.NotEmpty(makers);
            Assert.All(makers, p => Assert.Equal(price, p.Produces[good]));
        }
        Assert.Equal(50, GameplayData.For(context.Settings).Market.SellBackPercent);
        Assert.Equal(128, context.Data.PriceOf("IDName00000266")); // Coffee has a 2007 price and keeps it
    }
}
