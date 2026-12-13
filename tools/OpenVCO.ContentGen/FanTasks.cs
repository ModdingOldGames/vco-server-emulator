using System.Globalization;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace OpenVCO.ContentGen;

public sealed class FanTaskGood
{
    public string Name { get; set; } = "";
    public int Quantity { get; set; }
    public string? City { get; set; }
}

public sealed class FanTask
{
    public string City { get; set; } = "";
    public int Index { get; set; }
    public string Name { get; set; } = "";
    public int PurchasingLevel { get; set; }
    public List<FanTaskGood> Goods { get; set; } = new();
    public int? Eloquence { get; set; }
    public int? Silver { get; set; }
    public int? Reputation { get; set; }
    public int? Amity { get; set; }
    public string? Misc { get; set; }
}

public sealed class FanFandomTasks
{
    public FanSource Source { get; set; } = new();
    public List<FanTask> Tasks { get; set; } = new();
}

/// <summary>Voyage Century Wiki "Merchant Tasks": per-city merchant alliance tasks (goods, quantities, rewards).</summary>
public static class FanTasks
{
    private static readonly Regex Link = new(@"\[\[(?!File:)([^\]|]*)(?:\|([^\]]*))?\]\]");

    public static void ParseMerchantTasks(string input, string output)
    {
        string text = File.ReadAllText(input);
        if (text.TrimStart().StartsWith("{", StringComparison.Ordinal))
        {
            using JsonDocument document = JsonDocument.Parse(text);
            text = document.RootElement.GetProperty("parse").GetProperty("wikitext").GetProperty("*").GetString() ?? "";
        }
        text = text.Replace("\r\n", "\n");
        var result = new FanFandomTasks
        {
            Source = new FanSource
            {
                Title = "Merchant Tasks",
                Author = "Voyage Century Wiki contributors (CC BY-SA)",
                Url = "https://voyagecentury.fandom.com/wiki/Merchant_Tasks",
                Retrieved = "2026-12-04 via api.php?action=parse&prop=wikitext",
                Confidence = "low-medium: the task names, goods and order match the 1.21 client's task titles (task.ini 7xxyy) for the cities checked; reward amounts are from later versions (2009+)",
                Note = "Facts only (task name, purchasing level, goods, quantities, rewards). Page text not kept.",
            },
        };
        foreach (Match section in Regex.Matches(text, @"^==\s*([^=]+?)\s*==\s*$(.*?)(?=^==[^=]|\z)", RegexOptions.Multiline | RegexOptions.Singleline))
        {
            string city = section.Groups[1].Value.Trim();
            if (city.StartsWith("Tips", StringComparison.OrdinalIgnoreCase)) continue;
            int index = 0;
            foreach (string row in section.Groups[2].Value.Split("\n|-"))
            {
                List<string> cells = Cells(row);
                if (cells.Count < 9) continue;
                string name = Plain(cells[0]);
                if (name.Length == 0 || !int.TryParse(Plain(cells[1]), out int level)) continue;
                index++;
                List<string> goods = Link.Matches(cells[2]).Select(m => (m.Groups[2].Success && m.Groups[2].Value.Length > 0 ? m.Groups[2].Value : m.Groups[1].Value).Replace(" (good)", "").Trim()).ToList();
                List<int> quantities = Regex.Matches(cells[3], @"\d[\d,]*").Select(m => Number(m.Value) ?? 0).ToList();
                List<string> cities = cells[4].Split('\n').Select(Plain).Where(c => c.Length > 0).ToList();
                var task = new FanTask
                {
                    City = city,
                    Index = index,
                    Name = name,
                    PurchasingLevel = level,
                    Eloquence = Number(Plain(cells[5])),
                    Silver = Number(Plain(cells[6])),
                    Reputation = Number(Plain(cells[7])),
                    Amity = Number(Plain(cells[8])),
                    Misc = cells.Count > 9 && Plain(cells[9]) is { Length: > 1 } misc ? misc : null,
                };
                for (int i = 0; i < goods.Count; i++)
                    task.Goods.Add(new FanTaskGood { Name = goods[i], Quantity = i < quantities.Count ? quantities[i] : 0, City = i < cities.Count ? cities[i] : cities.LastOrDefault() });
                result.Tasks.Add(task);
            }
        }
        Json.Write(output, result);
        Console.WriteLine($"{result.Tasks.Count} merchant tasks -> {output}");
    }

    private static List<string> Cells(string row)
    {
        var cells = new List<string>();
        foreach (string raw in row.Split('\n'))
        {
            string line = raw.TrimEnd();
            if (line.StartsWith("|}") || line.StartsWith("{|") || line.StartsWith("!")) continue;
            if (line.StartsWith('|')) cells.Add(line[1..].Trim());
            else if (cells.Count > 0) cells[^1] += "\n" + line.Trim();
        }
        return cells;
    }

    private static string Plain(string cell)
    {
        string text = Link.Replace(cell, m => m.Groups[2].Success && m.Groups[2].Value.Length > 0 ? m.Groups[2].Value : m.Groups[1].Value);
        text = Regex.Replace(text, @"\[\[File:[^\]]*\]\]", "");
        text = Regex.Replace(text, @"^\s*(scope|style|rowspan|colspan)=""[^""]*""\s*\|", "");
        return text.Replace("\n", " ").Trim();
    }

    private static int? Number(string text)
    {
        Match m = Regex.Match(text ?? "", @"\d[\d,]*");
        return m.Success && int.TryParse(m.Value.Replace(",", ""), NumberStyles.Integer, CultureInfo.InvariantCulture, out int value) ? value : null;
    }
}
