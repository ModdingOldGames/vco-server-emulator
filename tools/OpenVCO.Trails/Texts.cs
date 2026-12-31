using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using VoyageCentury.Core.Configuration;
using VoyageCentury.Core.Data;

namespace OpenVCO.Trails;

/// <summary>"check &lt;city&gt;": what is missing or wrong in a city's texts and data, without a server, a test program or the game
/// (docs/design/expedition-writing.md 6). The maps are checked by "make"; here only that they are there and have every place.</summary>
internal static class Texts
{
    public static int Check(string root, IReadOnlyList<string> cities)
    {
        var settings = EmulatorSettings.Load(root, Path.Combine(root, "config", "emulator.json"));
        OverlandBook book = OverlandBook.For(settings);
        int bad = 0;
        foreach (string key in cities.Count > 0 ? cities : book.Trips.Select(t => t.Key).ToList())
        {
            if (book.Trip(key) is not { } trip) { Console.WriteLine($"{key}: no such city, or its file can not be read (the reason stands above)"); bad++; continue; }
            List<string> closed = trip.Problems.ToList(), style = OverlandCheckup.Writing(trip).ToList();
            foreach (string item in trip.Finds().Where(i => !Known(root, i, key))) closed.Add($"no article {item}");
            List<OverlandStop> own = trip.Stops.Where(s => !s.Shared).ToList();
            Console.WriteLine($"{key}: {own.Count} own stops, {own.Sum(Words)} words, {(closed.Count == 0 ? "complete" : closed.Count + " things missing or wrong")}, {(style.Count == 0 ? "rules of writing kept" : style.Count + " rules of writing broken")}");
            foreach (string line in closed) Console.WriteLine("  WRONG " + line);
            foreach (string line in style) Console.WriteLine("  RULE  " + line);
            foreach (OverlandStop stop in trip.Stops.Where(s => s.Kind is not ("camp" or "last") && Words(s) is < 180 or > 520 && s.Kind != "camp")) Console.WriteLine($"  look  {stop.Key}: {Words(stop)} words, 350 to 450 are usual (a rest may be short)");
            foreach (var same in own.SelectMany(s => s.Talk.Select(p => (s.Key, p.Says)).Concat(s.Ends.Values.Select(e => (s.Key, e.Say)))).Where(t => t.Item2.Length > 40).GroupBy(t => t.Item2).Where(g => g.Count() > 1))
                Console.WriteLine($"  look  the same words twice: {same.First().Key}: {same.Key[..40]}...");
            foreach (string line in Ledger(root, key)) { Console.WriteLine("  LEDGER " + line); bad++; }
            bad += closed.Count + style.Count;
        }
        return bad == 0 ? 0 : 1;
    }

    /// <summary>The rows of docs/values/overland-&lt;city&gt;.csv that do not find their value, by the rules of ValueLedgerTests.</summary>
    private static IEnumerable<string> Ledger(string root, string city)
    {
        string path = Path.Combine(root, "docs", "values", $"overland-{city}.csv"); if (!File.Exists(path)) yield break;
        var files = new Dictionary<string, JsonNode?>(); int number = 1;
        foreach (string line in File.ReadLines(path).Skip(1))
        {
            number++; string[] row = line.Split(',', 5); if (row.Length < 5 || !row[1].EndsWith(".json")) continue;
            string? found = null;
            try
            {
                if (!files.TryGetValue(row[1], out JsonNode? at)) files[row[1]] = at = JsonNode.Parse(File.ReadAllText(Path.Combine(root, row[1])));
                foreach (Match m in Regex.Matches(row[2], @"([^.\[{]+)|\[(\d+)\]|\{([^=}]+)=([^}]*)\}"))
                    at = m.Groups[1].Success ? at![m.Groups[1].Value] : m.Groups[2].Success ? at![int.Parse(m.Groups[2].Value)] : at!.AsArray().Single(e => e![m.Groups[3].Value]?.ToString() == m.Groups[4].Value);
                found = at?.ToString();
            }
            catch (Exception) { }
            if (found == null) yield return $"line {number}: {row[2]} leads to nothing in {row[1]}";
            else if (!string.Equals(found, row[3], StringComparison.OrdinalIgnoreCase)) yield return $"line {number}: {row[2]} is {found}, the ledger says {row[3]}";
        }
    }

    // a city's own articles count before the generator has made them
    private static bool Known(string root, string item, string city)
        => ItemCatalog.Number(item, "Weight") > 0 || new[] { Path.Combine("overland", "articles", city + ".json"), Path.Combine("overland", "articles", "jewels.json"), "overland-articles.json", "pets.json" }
            .Select(f => Path.Combine(root, "data", "game", f)).Any(f => File.Exists(f) && File.ReadAllText(f).Contains($"\"{item}\""));

    private static int Words(OverlandStop stop)
        => new[] { stop.Hearsay, stop.Arrive }.Concat(stop.Talk.SelectMany(p => p.Answers.Select(a => a.Text).Concat(p.Instead.Select(i => i.Says)).Append(p.Says))).Concat(stop.Ends.Values.Select(e => e.Say))
            .Sum(t => t.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries).Length);
}
