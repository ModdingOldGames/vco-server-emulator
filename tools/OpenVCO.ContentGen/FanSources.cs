using System.Globalization;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace OpenVCO.ContentGen;

public sealed class FanSource
{
    public string Title { get; set; } = "";
    public string Author { get; set; } = "";
    public string Url { get; set; } = "";
    public string Retrieved { get; set; } = "";
    public string Confidence { get; set; } = "";
    public string Note { get; set; } = "";
}

public sealed class FanEntry
{
    public string Name { get; set; } = "";
    public int? Price { get; set; }
    public int? Level { get; set; }
    public string? Category { get; set; }
}

public sealed class FanPort
{
    public string Name { get; set; } = "";
    public List<FanEntry> Goods { get; set; } = new();
    public Dictionary<string, List<FanEntry>> Shops { get; set; } = new();
    public List<string> Enemies { get; set; } = new();
    public List<string> Plants { get; set; } = new();
}

public sealed class FanGameFaqs
{
    public FanSource Source { get; set; } = new();
    public List<FanPort> Ports { get; set; } = new();
}

public sealed class FanGood
{
    public string Name { get; set; } = "";
    public double Weight { get; set; }
    public int Level { get; set; }
    public List<string> Cities { get; set; } = new();
}

public sealed class FanFandomGoods
{
    public FanSource Source { get; set; } = new();
    public List<FanGood> Goods { get; set; } = new();
}

/// <summary>Turns downloaded fan pages into fact tables (names, prices, lists). The page text itself is not kept.</summary>
public static class FanSources
{
    private static readonly Regex LevelSuffix = new(@"\s*\(\s*lvl\s*(\d+)\s*\)\s*$", RegexOptions.IgnoreCase);
    private static readonly Regex LevelOnly = new(@"^\(\s*lvl\s*(\d+)\s*\)$", RegexOptions.IgnoreCase);

    public static void ParseGameFaqs(string input, string output)
    {
        string text = File.ReadAllText(input).Replace("\r\n", "\n");
        int start = text.IndexOf("PPPP    OOO", StringComparison.Ordinal);
        int end = text.IndexOf("Character Development\n*", start, StringComparison.Ordinal);
        if (start < 0) throw new FormatException("ports section not found");
        string ports = end > start ? text[start..end] : text[start..];
        var result = new FanGameFaqs
        {
            Source = new FanSource
            {
                Title = "Voyage Century FAQ v0.20 (Ports section)",
                Author = "VKen85",
                Url = "https://gamefaqs.gamespot.com/pc/936963-voyage-century/faqs/46352",
                Retrieved = "2026-12-04 via https://web.archive.org/web/2010id_/http://www.gamefaqs.com/pc/936963-voyage-century/faqs/46352",
                Confidence = "medium: written Jan-Feb 2007 against the English open beta, same era as the 1.21 client; prices are the author's observed buy prices",
                Note = "Facts only (names, prices, lists); the FAQ text is not redistributed.",
            },
        };
        foreach (string block in Regex.Split(ports, @"\n\|~+\\_+\n").Skip(1))
        {
            Match name = Regex.Match(block, @"\|=+\n\| ([^\n]+)\n\|=+");
            if (!name.Success) continue;
            var port = new FanPort { Name = name.Groups[1].Value.Split('/')[0].Split('(')[0].Trim() };
            var headers = Regex.Matches(block, @"\|(?:-+|_+)\n\| ([^\n]+)\n\|(?:-+|\^+)\n");
            for (int i = 0; i < headers.Count; i++)
            {
                string header = headers[i].Groups[1].Value.Trim();
                int from = headers[i].Index + headers[i].Length;
                int to = i + 1 < headers.Count ? headers[i + 1].Index : block.Length;
                List<string> lines = block[from..to].Split('\n')
                    .Where(line => line.StartsWith('|')).Select(line => line[1..].Trim())
                    .TakeWhile(line => !line.StartsWith("~~~")).ToList();
                if (header.StartsWith("Goods", StringComparison.OrdinalIgnoreCase))
                {
                    foreach (string line in lines.Where(l => l.Length > 0))
                    {
                        string[] parts = line.Split(" - ");
                        int? price = parts.Length > 1 && int.TryParse(parts[1].Trim(), out int p) ? p : null;
                        port.Goods.Add(new FanEntry { Name = parts[0].Trim(), Price = price });
                    }
                }
                else if (header.StartsWith("Enemies", StringComparison.OrdinalIgnoreCase))
                {
                    port.Enemies.AddRange(lines.Where(l => l.Length > 0 && !l.StartsWith("Arranged", StringComparison.OrdinalIgnoreCase))
                        .Select(l => l.Split('(')[0].Trim()));
                }
                else if (header.StartsWith("Plants", StringComparison.OrdinalIgnoreCase))
                {
                    port.Plants.AddRange(lines.Where(l => l.Length > 0));
                }
                else if (!Regex.IsMatch(header, "^(Lumber|Wood|Ore|Ores|Fish|Shells)$", RegexOptions.IgnoreCase))
                {
                    port.Shops[header] = ShopEntries(lines);
                }
            }
            result.Ports.Add(port);
        }
        Json.Write(output, result);
        Console.WriteLine($"{result.Ports.Count} ports -> {output}");
    }

    private static List<FanEntry> ShopEntries(List<string> lines)
    {
        var entries = new List<FanEntry>();
        string category = "";
        string sub = "";
        int? level = null;
        foreach (string raw in lines)
        {
            string line = raw.Trim();
            if (line.Length == 0)
            {
                level = null;
                continue;
            }
            if (line.StartsWith('*'))
            {
                category = line.TrimStart('*').Trim();
                sub = "";
                level = null;
                if (category.StartsWith("*")) category = "";
                continue;
            }
            if (line.StartsWith('-'))
            {
                sub = line.TrimStart('-').Trim();
                Match subLevel = LevelSuffix.Match(sub);
                level = subLevel.Success ? int.Parse(subLevel.Groups[1].Value, CultureInfo.InvariantCulture) : null;
                continue;
            }
            Match only = LevelOnly.Match(line);
            if (only.Success)
            {
                level = int.Parse(only.Groups[1].Value, CultureInfo.InvariantCulture);
                continue;
            }
            if (sub.StartsWith("Drawings", StringComparison.OrdinalIgnoreCase) || category.Length == 0 && line.Contains("Available")) continue;
            Match suffix = LevelSuffix.Match(line);
            string name = suffix.Success ? line[..suffix.Index].Trim() : line;
            int? itemLevel = suffix.Success ? int.Parse(suffix.Groups[1].Value, CultureInfo.InvariantCulture) : level;
            name = Regex.Replace(name, @"\(lvl\s*\d+\)", "", RegexOptions.IgnoreCase).Trim();
            if (name.Length == 0) continue;
            entries.Add(new FanEntry { Name = name, Level = itemLevel, Category = category.Length > 0 ? category : null });
        }
        return entries;
    }

    public static void ParseFandomGoods(string input, string output)
    {
        using JsonDocument document = JsonDocument.Parse(File.ReadAllText(input));
        string wikitext = document.RootElement.GetProperty("parse").GetProperty("wikitext").GetProperty("*").GetString() ?? "";
        var result = new FanFandomGoods
        {
            Source = new FanSource
            {
                Title = "List of trade goods",
                Author = "Voyage Century Wiki contributors (CC BY-SA)",
                Url = "https://voyagecentury.fandom.com/wiki/List_of_trade_goods",
                Retrieved = "2026-12-04 via api.php?action=parse&prop=wikitext",
                Confidence = "low-medium: the wiki documents later versions (2009-2023); only cities that exist in the 1.21 client are used, and weights/levels may have been rebalanced",
                Note = "Facts only (name, weight, level, source cities).",
            },
        };
        foreach (string row in wikitext.Split("\n|-"))
        {
            List<string> cells = row.Split('\n').Where(l => l.StartsWith('|') && !l.StartsWith("|}") && !l.StartsWith("|-"))
                .Select(l => l[1..].Trim()).ToList();
            if (cells.Count < 4 || !cells[0].StartsWith("[[File:", StringComparison.Ordinal)) continue;
            string name = Regex.Replace(cells[1], @"\[\[(?:[^\]|]*\|)?([^\]]*)\]\]", "$1").Trim();
            if (!double.TryParse(cells[2], NumberStyles.Float, CultureInfo.InvariantCulture, out double weight)) continue;
            if (!int.TryParse(cells[3], out int level)) continue;
            result.Goods.Add(new FanGood
            {
                Name = name,
                Weight = weight,
                Level = level,
                Cities = cells.Skip(4).Select(c => Regex.Replace(c, @"\[\[(?:[^\]|]*\|)?([^\]]*)\]\]", "$1").Trim()).Where(c => c.Length > 0).ToList(),
            });
        }
        Json.Write(output, result);
        Console.WriteLine($"{result.Goods.Count} goods -> {output}");
    }
}
