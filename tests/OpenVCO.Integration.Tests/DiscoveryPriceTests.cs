using VoyageCentury.Core.Configuration;
using VoyageCentury.Core.Data;
using Xunit;

namespace OpenVCO.Integration.Tests;

/// <summary>What authenticating a find pays (docs/exploration-research.md, docs/research/bbo-deep/sea.md section 13): a period
/// price first, then the pay measured in the later live game, then our band by route and grade.</summary>
public sealed class DiscoveryPriceTests
{
    private readonly DiscoveryBook _book;

    public DiscoveryPriceTests()
    {
        string root = TestEnvironment.RepositoryRoot;
        EmulatorSettings settings = EmulatorSettings.Load(root, Path.Combine(root, "config", "emulator.json"));
        if (TestEnvironment.ClientPath != null) settings.ClientPath = TestEnvironment.ClientPath;
        _book = DiscoveryBook.For(settings);
    }

    [Theory]
    [InlineData(1000005, 762, 52)]
    [InlineData(1000006, 905, 70)]
    [InlineData(1000038, 1511, 165)]
    [InlineData(1000039, 1511, 165)]
    [InlineData(1000040, 1511, 165)]
    [InlineData(1000050, 1802, 221)]
    [InlineData(1000082, 2032, 270)]
    [InlineData(4000901, 1741, 320)]
    public void A_find_without_a_period_price_pays_what_was_measured(int id, int silver, int reputation)
    {
        var find = _book.ById[id];
        Assert.Equal((silver, reputation), (find.Silver, find.Reputation));
        Assert.StartsWith("bbo/bbo_authentications_1225.csv", find.PriceSource);
    }

    [Fact]
    public void Period_prices_and_unmeasured_finds_stay_as_they_were()
    {
        Assert.Equal((762, 52), (_book.ById[1000004].Silver, _book.ById[1000004].Reputation));
        Assert.StartsWith("exploration/appraisals.csv", _book.ById[1000004].PriceSource);
        Assert.Equal(8, _book.Spots.Count(d => d.PriceSource.StartsWith("bbo/", StringComparison.Ordinal)));
        // the band of an unmeasured land find of grade five
        Assert.All(_book.Spots.Where(d => d.Route == "land" && d.Grade == 5 && d.PriceSource.StartsWith("Estimate", StringComparison.Ordinal)),
            d => Assert.Equal((1586, 171), (d.Silver, d.Reputation)));
    }
}
