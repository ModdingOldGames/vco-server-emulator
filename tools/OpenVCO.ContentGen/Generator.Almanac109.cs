using System.Globalization;

namespace OpenVCO.ContentGen;

/// <summary>
/// The fan "VCO Almanac" (Cangoo; 1.05 full install 2008-11/12, 1.09 update 2009-03-18): a German/English community
/// reference of the 0.70-era IGG game, a 2007-2009 period source [medium]. tools/research/almanac_109.py turns its Data/*.data
/// files into data/game/research-070/almanac-109/*.csv; tools/research/almanac_109_crossref.py compares them with this
/// content and writes almanac_apply.csv: the values to take, each with the Almanac row it comes from. Every comparison and
/// decision: docs/research/almanac-109-crossref.md.
/// <list type="bullet">
/// <item>Only where ours was an estimate, a fit, a guess or BBO-derived (0.70 client data and other period sources are kept;
/// their disagreements are documented as conflicts), or where the Almanac's period value is the slower one (AGENTS.md).</item>
/// <item>Targets: discovery (world-map spot), monster (kill EXP), item (stats, durability, price via ItemPropsResearch),
/// quest (silver, reputation). Sea-boss respawns (hand-made seacombat.json) are edited in that file, not here.</item>
/// </list>
/// Every value cites "VCO Almanac 1.09 (2008) &lt;file&gt; #&lt;row&gt;" and [medium], so the handbook shows a guide marker.
/// </summary>
public sealed partial class Generator
{
    private const string AlmanacCite = "VCO Almanac 1.09 (2008)";

    private void ApplyAlmanac109()
    {
        string path = Path.Combine(_gameFolder, "research-070", "almanac-109", "almanac_apply.csv");
        if (!File.Exists(path))
        {
            _notes.Add("Almanac 1.09: " + path + " missing; run tools/research/almanac_109_crossref.py");
            return;
        }
        var counts = new SortedDictionary<string, int>(StringComparer.Ordinal);
        foreach (ItemCsv.Row row in ItemCsv.Read(path))
        {
            string target = row["target"], key = row["key"], field = row["field"], value = row["value"], old = row["old"];
            string cite = row["cite"];
            string was = old.Length > 0 ? $" (was {old})" : "";
            bool done = target switch
            {
                "discovery" => AlmanacDiscovery(key, value, cite, was),
                "monster" => AlmanacMonster(key, field, value, cite, was),
                "item" => AlmanacItem(key, field, value, cite, was),
                "quest" => AlmanacQuest(key, field, value, cite, was),
                "seaspawn" => true, // data/game/seacombat.json (hand-made) carries these
                _ => false,
            };
            string bucket = $"{target} {(done ? "applied" : "not found")}";
            counts[bucket] = counts.GetValueOrDefault(bucket) + 1;
        }
        _notes.Add("Almanac 1.09: " + string.Join(", ", counts.Select(p => $"{p.Value} {p.Key}")));
    }

    private bool AlmanacDiscovery(string key, string value, string cite, string was)
    {
        DiscoveryOut? d = _discoveries.FirstOrDefault(x => x.Id.ToString(CultureInfo.InvariantCulture) == key);
        string[] parts = value.Split('|');
        if (d == null || parts.Length != 3) return false;
        d.Scene = int.Parse(parts[0], CultureInfo.InvariantCulture);
        d.X = float.Parse(parts[1], CultureInfo.InvariantCulture);
        d.Z = float.Parse(parts[2], CultureInfo.InvariantCulture);
        d.Source += $"; spot ({parts[1]}, {parts[2]}) on the world map{was}: {cite} [medium]";
        return true;
    }

    private bool AlmanacMonster(string name, string field, string value, string cite, string was)
    {
        if (field != "KillExp") return false;
        int exp = int.Parse(value, CultureInfo.InvariantCulture);
        bool any = false;
        foreach (MonsterOut m in _monsters.Where(m => m.Name == name))
        {
            m.KillExp = exp;
            m.Source += $"; kill EXP {exp}{was}: {cite} [medium]";
            any = true;
        }
        return any;
    }

    private bool AlmanacItem(string key, string field, string value, string cite, string was)
    {
        if (!_itemProps.ContainsKey(key) && !_researchProps.ContainsKey(key) && !_handProps.TryGetProperty(key, out _)) return false;
        int number = (int)Math.Round(double.Parse(value, CultureInfo.InvariantCulture));
        if (field == "Price")
        {
            if (!_goods.TryGetValue(key, out GoodsOut? goods)) return false;
            goods.Price = number;
            _goodsSources[key] = (_goodsSources.TryGetValue(key, out string? old) && old.Length > 0 ? old + " | " : "") + $"Price {number}{was}: {cite} [medium]";
            return true;
        }
        Research(key, field, number, $"{cite}{was} [medium]");
        if (field == "DFGMax") Research(key, "DFG", number, $"{cite}: DFG = DFGMax (a new copy is whole) [medium]");
        return true;
    }

    private bool AlmanacQuest(string key, string field, string value, string cite, string was)
    {
        QuestOut? q = _quests.FirstOrDefault(x => x.Id.ToString(CultureInfo.InvariantCulture) == key);
        if (q == null) return false;
        int number = int.Parse(value, CultureInfo.InvariantCulture);
        switch (field)
        {
            case "Gold": q.Gold = number; q.Source += $"; reward silver {number}{was}: {cite} [medium]"; return true;
            case "Reputation": q.Reputation = number; q.Source += $"; reward reputation {number}{was}: {cite} [medium]"; return true;
            default: return false;
        }
    }
}
