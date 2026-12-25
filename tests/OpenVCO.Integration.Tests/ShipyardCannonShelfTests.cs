using VoyageCentury.Core.Data;
using Xunit;

namespace OpenVCO.Integration.Tests;

/// <summary>
/// SHOP-02 (Soldier96 2026-12-24, Seville: "for some reason the cannons are all level 1"): every shipyard sold the one grade-1
/// Cannon. Now the grade-1 Cannon stays at every shipyard (a new captain finds it wherever the first quests send him) and the
/// higher grades are sold where the period sources sell them: Athens grade 2 (BBO shop survey), Algiers 3-4 (IGG 2007 "lvl 31
/// skill equipment" [estimate]), Seville 5-7 (IGG 2007 "Ship Equipment lvl 5-7"), Hamburg 7-8 and the New World 10 (BBO shop
/// survey), Tortue 7 (Almanac), Muscat 9 (IGG 2007 + BBO), Zhigu 10 (IGG 2007).
/// </summary>
[Collection("server")]
public sealed class ShipyardCannonShelfTests
{
    private readonly ServerFixture _fixture;

    public ShipyardCannonShelfTests(ServerFixture fixture) => _fixture = fixture;

    private static readonly (string Port, int Low, int High)[] Bands =
    [
        ("Athens", 1, 2), ("Algiers", 1, 4), ("Seville", 1, 7), ("Hamburg", 1, 8), ("Tortue", 1, 7), ("Muscat", 1, 9),
        ("Zhigu", 1, 10), ("Cruz", 1, 10), ("San Francisco", 1, 10),
    ];

    [Fact]
    public void Every_shipyard_sells_the_grade_1_cannon_and_the_source_ports_their_grades()
    {
        var settings = _fixture.Server!.Settings;
        List<CannonDefinition> cannons = SeaNpcs.Load(settings).Cannons;
        List<ShipyardPort> yards = GameplayData.For(settings).Shipyards;
        var places = yards.Select(y => y.Place).ToHashSet(StringComparer.OrdinalIgnoreCase);
        foreach (CannonDefinition c in cannons.Where(c => c.Ports.Count > 0))
            foreach (string port in c.Ports)
                Assert.True(places.Contains(port), $"{c.Name} names the shipyard {port}, which does not exist");
        foreach (ShipyardPort yard in yards)
        {
            var grades = cannons.Where(c => c.SoldAt(yard.Place)).Select(c => c.Grade).ToHashSet();
            Assert.True(grades.Contains(1), $"{yard.Place} sells no grade-1 cannon");
            (string Port, int Low, int High) band = Bands.FirstOrDefault(b => b.Port.Equals(yard.Place, StringComparison.OrdinalIgnoreCase));
            if (band.Port == null) Assert.Equal(new[] { 1 }, grades.OrderBy(g => g).ToArray());
            else Assert.True(grades.Max() == band.High && grades.Min() == 1, $"{yard.Place} sells grades {string.Join(",", grades.OrderBy(g => g))}, the sources {band.Low}-{band.High}");
        }
        // Seville, the reported port: every 0.70 gun type of grades 5, 6 and 7
        foreach (int grade in new[] { 5, 6, 7 })
            Assert.True(cannons.Count(c => c.Grade == grade && c.SoldAt("Seville")) >= 3, $"Seville sells too few grade-{grade} guns");
    }
}
