using System.Globalization;
using System.Text;
using OpenVCO.Bots.Knowledge;
using VoyageCentury.Core.Data;
using Xunit;
using Xunit.Abstractions;

namespace OpenVCO.Integration.Tests;

/// <summary>data/game/sea-distances.json against the sea charts. Run with UPDATE_SEA_DISTANCES=1 to write it anew.</summary>
[Collection("server")]
public sealed class SeaDistancesTests(ServerFixture fixture, ITestOutputHelper output)
{
    [ClientInstallFact]
    public void The_file_holds_the_way_round_the_land_between_all_ports()
    {
        var settings = fixture.Server!.Settings;
        WorldAtlas atlas = WorldAtlas.Load(settings.Resolve(Path.Combine("data", "game")), Path.GetFileName(GeneratedContent.Folder(settings)));
        List<(string Place, int Dock)> ports = SeaDistances.Ports(settings, atlas);
        string source = Path.Combine(TestEnvironment.RepositoryRoot, "data", "game", "sea-distances.json");
        if (Environment.GetEnvironmentVariable("UPDATE_SEA_DISTANCES") == "1")
        {
            var rows = new SortedDictionary<string, string>(StringComparer.Ordinal);
            for (int i = 0; i < ports.Count; i++)
                for (int k = 0; k < ports.Count; k++)
                    if (i != k && SeaDistances.Measure(settings, atlas, ports[i].Dock, ports[k].Dock) is { } way)
                        rows[SeaDistances.Key(ports[i].Place, ports[k].Place)] = string.Create(CultureInfo.InvariantCulture, $"[{way.Ocean:0.#}, {way.Near:0.#}]");
            File.WriteAllText(source, "{\n" + string.Join(",\n", rows.Select(r => $" \"{r.Key}\": {r.Value}")) + "\n}\n", new UTF8Encoding(false));
            output.WriteLine($"{ports.Count} ports, {rows.Count} ways");
            return;
        }
        SeaDistances ways = SeaDistances.For(settings);
        output.WriteLine($"{ports.Count} ports, {ways.Count} ways");
        // every yard's town is among them
        Assert.Empty(ShipCatalog.Load(settings).Rebuilds.SelectMany(step => step.Cities).Distinct().Where(city => ports.All(port => port.Place != city)));
        // some of them measured again
        foreach ((string a, string b) in new[] { ("Athens", "Algiers"), ("Athens", "Amsterdam"), ("Athens", "Seville"), ("Lisbon", "London"), ("Bombay", "Muscat"), ("Athens", "Bombay") })
        {
            SeaDistances.Way now = SeaDistances.Measure(settings, atlas, ports.First(p => p.Place == a).Dock, ports.First(p => p.Place == b).Dock)!.Value, kept = ways.Between(a, b)!.Value;
            output.WriteLine($"{a} - {b}: {kept} now {now}");
            Assert.InRange(kept.Ocean, now.Ocean * 0.98f - 1, now.Ocean * 1.02f + 1);
        }
        // through Gibraltar, not over the Alps; Hamburg's mark lies in a pocket of water of its own
        Assert.True(ways.Between("Hamburg", "Venice")!.Value.Ocean > ways.Between("Lisbon", "Venice")!.Value.Ocean);
        // nowhere is a detour by a third port much shorter: that was a line across the land (the 40: a harbour is left up to that far from where it is entered)
        foreach (var a in ports) foreach (var b in ports) foreach (var c in ports)
            if (a.Place != b.Place && c.Place != a.Place && c.Place != b.Place && ways.Between(a.Place, b.Place) is { } straight && ways.Between(a.Place, c.Place) is { } first && ways.Between(c.Place, b.Place) is { } second)
                Assert.True(straight.Ocean <= (first.Ocean + second.Ocean) * 1.05f + 40, $"{a.Place} - {b.Place} {straight.Ocean}, by {c.Place} {first.Ocean + second.Ocean}");
        Assert.True(ways.Between("Athens", "Seville")!.Value.Ocean < ways.Between("Athens", "Amsterdam")!.Value.Ocean);
        Assert.True(ways.Between("Athens", "Lisbon")!.Value.Ocean < ways.Between("Athens", "London")!.Value.Ocean);
    }
}
