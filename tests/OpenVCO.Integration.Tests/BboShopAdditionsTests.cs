using OpenVCO.Protocol;
using VoyageCentury.Core.Data;
using VoyageCentury.Core.Sessions;
using Xunit;

namespace OpenVCO.Integration.Tests;

/// <summary>The telescopes at the smiths and the Athens Tailor's Sewing Kit, as in BBO (owner 2026-12-25).</summary>
[Collection("server")]
public sealed class BboShopAdditionsTests(ServerFixture fixture)
{
    private static readonly string[] Telescopes = Enumerable.Range(4798, 9).Select(n => $"IDName{n:D8}").ToArray();
    private static readonly int[] Prices = [300, 1000, 2900, 6900, 12700, 21800, 34500, 51400, 73100];

    private GameData Data => fixture.Server!.Context.Data;

    private static bool IsSmith(NpcDefinition npc) => npc.Name is "Blacksmith" or "Weapon Store" && npc.Shop != null;

    [Client070InstallFact]
    public void Smiths_of_36_cities_sell_all_nine_telescopes_and_no_other_smith_sells_one()
    {
        var sellers = Data.Npcs.Values.Where(n => IsSmith(n) && n.Shop!.Values.Any(shelf => shelf.Any(Telescopes.Contains))).ToList();
        Assert.Equal(36, sellers.Select(n => n.Scene / 1000).Distinct().Count());
        Assert.All(sellers, n => Assert.Equal(Telescopes, n.Shop![ViewId.ShopEquip].Where(Telescopes.Contains).Order(StringComparer.Ordinal)));
        // Athens (made by hand), Beirut (seen by the user), London and Dakar (the server's price lists)
        foreach (int scene in new[] { 1024001, 1030001, 1007001, 1038002 }) Assert.Contains(sellers, n => n.Scene == scene);
        // BBO's New World smiths sell none; nothing shows them at Reykjavik or in the colonies, which copy the Athens stock
        Assert.DoesNotContain(sellers, n => n.Scene / 1000 is 1603 or 1701 or 1702 or 1703 or 1004);
        Assert.Equal(Telescopes[5..8], Data.Npcs[20557].Shop![ViewId.ShopEquip].Where(Telescopes.Contains)); // Hilaire in Tortue City, as before
    }

    [Client070InstallFact]
    public void Telescopes_cost_what_they_cost_in_BBO_and_sell_back_for_less()
    {
        Assert.Equal(Prices, Telescopes.Select(Data.ShopPriceOf));
        Assert.All(Telescopes, key => Assert.InRange(Data.SellBackOf(key), 1, Data.ShopPriceOf(key) - 1));
    }

    /// <summary>The dearest telescope takes the place of no ship: each grade still asks for its ship level and Maneuverability.</summary>
    [Fact]
    public void A_bought_telescope_replaces_no_ship()
    {
        Assert.Equal(1, DiscoveryBook.HighestGrade(9, 1, 11));
        for (int tier = 1; tier <= 9; tier++)
            Assert.Equal(tier == 9 ? 10 : tier, DiscoveryBook.HighestGrade(9, tier, 10 * tier + 1));
        Assert.Equal(3, DiscoveryBook.HighestGrade(9, 9, 24));
    }

    [Client070InstallFact]
    public void The_Athens_Tailor_sells_the_middle_sewing_kit()
    {
        Assert.Contains("IDName00003705", Data.Npcs[106].Shop![ViewId.ShopEquip]);
        Assert.Equal(17000, Data.ShopPriceOf("IDName00003705"));
    }

    [Client070InstallFact]
    public void The_drawings_of_the_Athens_Tailor_teach_something_cost_10_silver_and_no_quest_asks_for_one()
    {
        string[] drawings = ["IDName00003759", "IDName00003791", "IDName00003792", "IDName00003793", "IDName00003794"];
        RecipeBook book = RecipeBook.For(fixture.Server!.Settings);
        Assert.Equal(drawings, Data.Npcs[106].Shop![ViewId.ShopItem].Where(key => Data.NameOf(key).EndsWith("Drawing")).Order(StringComparer.Ordinal));
        Assert.All(drawings, drawing => Assert.True(book.IsDrawing(drawing) && book.TaughtBy(drawing).Any(), Data.NameOf(drawing)));
        string[] cheap = [.. drawings, "IDName00003758", "IDName00003761"]; // no shop sells these two any more (2026-12-26)
        Assert.All(cheap, drawing => Assert.Equal((10, 5), (Data.ShopPriceOf(drawing), Data.SellBackOf(drawing))));
        Assert.DoesNotContain(QuestBook.For(fixture.Server.Settings).Quests, q => cheap.Contains(q.Item) || q.Requires.Any(i => cheap.Contains(i.Name)));
        Assert.Equal(1000, Data.ShopPriceOf("IDName00003771")); // Magnate Dress Drawing: the others keep their prices
    }
}
