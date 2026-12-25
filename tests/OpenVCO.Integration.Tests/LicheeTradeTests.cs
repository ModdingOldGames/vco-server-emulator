using VoyageCentury.Core.Data;
using Xunit;
using Xunit.Abstractions;

namespace OpenVCO.Integration.Tests;

/// <summary>
/// Lichee is on sale in Edo, Malacca and Sri Lanka since 2026-12-24 (docs/values/world.csv): the price of the 2007 list, the
/// Aden quests that need it, and no trade route that beats the ones there were.
/// </summary>
[Collection("server")]
public sealed class LicheeTradeTests(ServerFixture fixture, ITestOutputHelper output)
{
    private const string Lichee = "IDName00003070";

    private GameplayData Gameplay => GameplayData.For(fixture.Server!.Settings);

    [Client070InstallFact]
    public void Three_ports_sell_it_for_143()
    {
        Assert.Equal(new[] { "Edo", "Malacca", "Sri Lanka" }, Gameplay.Ports.Where(p => p.Produces.ContainsKey(Lichee)).Select(p => p.Place).Order(StringComparer.Ordinal));
        Assert.All(Gameplay.Ports.Where(p => p.Produces.ContainsKey(Lichee)), p => Assert.Equal(143, p.Produces[Lichee]));
        Assert.Equal(143, fixture.Server!.Context.Data.PriceOf(Lichee));
    }

    /// <summary>Goods put on sale from the period's city lists since 2026-12-24.</summary>
    private static readonly string[] Added = [Lichee, "IDName00003513", "IDName00003450"];   // Kimono, Chinese Medical Liquor

    [Client070InstallFact]
    public void The_goods_put_on_sale_are_the_best_cargo_from_no_port()
    {
        foreach (string added in Added) BestFromNoPort(added);
    }

    private void BestFromNoPort(string added)
    {
        var market = Gameplay.Market;
        var data = fixture.Server!.Context.Data;
        var runs = new List<(string From, string To, string Item, double ByWeight, double BySilver)>();
        foreach (MarketPort from in Gameplay.Ports)
            foreach (MarketPort to in Gameplay.Ports.Where(p => p != from && p.Map == from.Map))
                foreach ((string item, int local) in from.Produces)
                {
                    if (to.Produces.ContainsKey(item)) continue;   // sold back below its price
                    int buy = local > 0 ? local : data.PriceOf(item);
                    double sell = data.PriceOf(item) * (100.0 + market.PremiumPercent(Gameplay.DistanceFromProducer(item, to))) / 100;
                    // the time of the voyage as ActivitySimulator.PlanTrade weighs it
                    double time = 90 + Math.Sqrt(Math.Pow(from.X - to.X, 2) + Math.Pow(from.Z - to.Z, 2)) / 10, gain = (sell - buy) / time;
                    runs.Add((from.Place, to.Place, item, gain / Math.Max(0.1, ItemCatalog.Weight(item)), gain / buy));
                }
        foreach (var port in runs.GroupBy(r => r.From).Where(g => g.Any(r => r.Item == added)))
        {
            var weight = port.MaxBy(r => r.ByWeight);
            var silver = port.MaxBy(r => r.BySilver);
            var ours = port.Where(r => r.Item == added).MaxBy(r => r.ByWeight);
            output.WriteLine($"{port.Key}: best by weight {data.NameOf(weight.Item)} to {weight.To} {weight.ByWeight:0.0000}, by silver {data.NameOf(silver.Item)} to {silver.To} {silver.BySilver:0.00000}; {data.NameOf(added)} to {ours.To} {ours.ByWeight:0.0000} / {ours.BySilver:0.00000}");
            // Chinese Medical Liquor is the best Zhigu has (0.23 a unit of weight), still under the best run there is (Reishi, 0.26)
            // Kimono at 256 (2007 list, owner's decision 2026-12-25) is the best Nagasaki has (Tourane, 0.16): its best round trip earns about
            // 8 % more than with the guess of 194, and at most 87 % of the best trip of the same ship elsewhere (docs/research/bbo-deep/econ.md)
            if (added != "IDName00003450" && (added, port.Key) != ("IDName00003513", "Nagasaki")) Assert.NotEqual(added, weight.Item);
        }
        // a trader buys goods up to his Purchasing level: at none of them does Lichee become the best run there is
        for (int level = Math.Max(3, ItemCatalog.Number(added, "Level", 1)); level <= 10; level++)
        {
            var open = runs.Where(r => ItemCatalog.Number(r.Item, "Level", 1) <= level).ToList();
            var w = open.MaxBy(r => r.ByWeight);
            var s = open.MaxBy(r => r.BySilver);
            var ours = open.Where(r => r.Item == added).MaxBy(r => r.ByWeight);
            output.WriteLine($"goods to level {level}: best by weight {data.NameOf(w.Item)} {w.From}-{w.To} {w.ByWeight:0.0000}, by silver {data.NameOf(s.Item)} {s.From}-{s.To} {s.BySilver:0.00000}; {data.NameOf(added)} {ours.ByWeight:0.0000} / {ours.BySilver:0.00000}");
            Assert.NotEqual(added, w.Item);
            Assert.NotEqual(added, s.Item);
        }
        var best = runs.MaxBy(r => r.ByWeight);
        var bestSilver = runs.MaxBy(r => r.BySilver);
        output.WriteLine($"best of all: {data.NameOf(best.Item)} {best.From}-{best.To} {best.ByWeight:0.0000}; by silver {data.NameOf(bestSilver.Item)} {bestSilver.From}-{bestSilver.To} {bestSilver.BySilver:0.00000}");
        Assert.NotEqual(added, best.Item);
        Assert.NotEqual(added, bestSilver.Item);
    }

    [Client070InstallFact]
    public void The_three_quests_of_Aden_are_offered_again()
    {
        QuestBook book = QuestBook.For(fixture.Server!.Settings);
        foreach (int id in new[] { 74401, 74402, 74403 }) Assert.True(book.Find(id) != null && !book.IsHidden(id), id.ToString());
    }
}
