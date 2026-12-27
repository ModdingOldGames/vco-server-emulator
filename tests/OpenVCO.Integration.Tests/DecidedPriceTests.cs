using VoyageCentury.Core.Data;
using Xunit;

namespace OpenVCO.Integration.Tests;

/// <summary>The gathered articles that had a placeholder price (Generator.DecidedPrices, owner's decision 2026-12-26).</summary>
[Collection("server")]
public sealed class DecidedPriceTests
{
    private const string Sisal = "IDName00000249";
    private readonly ServerFixture _fixture;

    public DecidedPriceTests(ServerFixture fixture) => _fixture = fixture;

    private GameData Data => _fixture.Server!.Context.Data;

    [ClientInstallTheory]
    [InlineData("CJ002235", 40)]
    [InlineData("CJ002237", 126)]
    [InlineData("CJ002238", 100)]
    [InlineData("IDName00003520", 100)]
    [InlineData("IDName00003529", 120)]
    [InlineData("CJ002241", 160)]
    [InlineData("IDName_CJ002193", 1900)]
    [InlineData("IDName00000263", 48)]
    [InlineData(Sisal, 116)]
    [InlineData("IDName00000269", 100)]
    [InlineData("IDName00000270", 100)]
    [InlineData("IDName00003890", 116)]
    [InlineData("IDName00003892", 232)]
    public void A_merchant_pays_half_the_decided_price_and_no_shop_sells_the_article(string item, int price)
    {
        Assert.Equal(price, Data.PriceOf(item));
        Assert.Equal(price / 2, Data.SellBackOf(item));
        Assert.DoesNotContain(Data.Npcs.Values, npc => npc.Shop != null && npc.Shop.Values.Any(shelf => shelf.Contains(item)));
    }

    /// <summary>A hawser brings no more than the Sisal Hemp in it, or sewing would bring the old price back.</summary>
    [ClientInstallFact]
    public void The_sisal_hawsers_are_worth_their_sisal()
    {
        foreach ((string hawser, int sisal) in new[] { ("IDName00003890", 1), ("IDName00003892", 2) })
            Assert.Equal(sisal * Data.PriceOf(Sisal), Data.PriceOf(hawser));
    }

    /// <summary>Rewards were set before the prices fell and stay what they were.</summary>
    [ClientInstallTheory]
    [InlineData(235, 50000)]
    [InlineData(253, 80000)]
    [InlineData(83601, 300000)]
    [InlineData(84202, 200000)]
    public void Tasks_that_ask_for_the_crops_pay_as_before(int quest, int silver)
        => Assert.Equal(silver, QuestBook.For(_fixture.Server!.Settings).Find(quest)!.Gold);
}
