using System.Text.Json;
using System.Text.RegularExpressions;

namespace OpenVCO.ContentGen;

/// <summary>
/// The 2007 research tables (data/game/research/*.json, copied from research_2007/tables): public 2005-2007 portal
/// databases, 2007 player guides and version-tagged wiki pages. Every row carries source_url, source_date_or_version,
/// confidence (high/medium/low) and notes; the generator keeps them in the Source strings it writes.
/// See docs/content-sources.md "2007 research import".
/// </summary>
public sealed class ResearchTables
{
    public ResearchTables(string folder)
    {
        Folder = folder;
        LandMonsters = Rows("sec1_land_monsters");
        SinaDrops = Rows("sec1_sina_2005_monster_drops");
        Dungeons = Rows("sec1_dungeons_and_instances");
        TradeGoods = Rows("sec4_sina_2005_trade_goods");
        AllianceQuests = Rows("sec5_17173_alliance_quests_2005_2007");
        Tools = Rows("sec4_potions_molds_tools_weapons");
        Authenticators = Rows("sec5_authenticators");
        DocumentedHp = Rows("gaps2_land_monster_hp");
        Gaps3Hp = Rows("gaps3_land_monster_hp");
        Gaps3Respawn = Rows("gaps3_respawn");
        Gaps3Leveling = Rows("gaps3_leveling");
    }

    public string Folder { get; }
    public bool Present => LandMonsters.Count > 0;
    public List<ResearchRow> LandMonsters { get; }
    public List<ResearchRow> SinaDrops { get; }
    public List<ResearchRow> Dungeons { get; }
    public List<ResearchRow> TradeGoods { get; }
    public List<ResearchRow> AllianceQuests { get; }
    public List<ResearchRow> Tools { get; }
    public List<ResearchRow> Authenticators { get; }
    /// <summary>Documented monster HP (research_2007/RESEARCH_GAPS2.md); rows marked apply_to_server "yes" override the formula HP.</summary>
    public List<ResearchRow> DocumentedHp { get; }
    /// <summary>Third gaps pass (research_gaps3, RESEARCH_GAPS3.md Q1): the 2005-03-25 17173 table of every open-world land
    /// monster (HP, kill EXP, AI target, poison level, drop rates) plus later cross-checks (WikiHouse 2007, BBO 2011 videos).</summary>
    public List<ResearchRow> Gaps3Hp { get; }
    /// <summary>Q2: stopwatch respawn, corpse fade and pack counts (Generator.Respawn.cs).</summary>
    public List<ResearchRow> Gaps3Respawn { get; }
    /// <summary>Q3: kill speed, XP per hour and time-to-level benchmarks (validation only: tests/Gaps3PacingTests).</summary>
    public List<ResearchRow> Gaps3Leveling { get; }

    private List<ResearchRow> Rows(string table)
    {
        string path = Path.Combine(Folder, table + ".json");
        if (!File.Exists(path)) return new List<ResearchRow>();
        using JsonDocument document = JsonDocument.Parse(File.ReadAllText(path));
        var rows = new List<ResearchRow>();
        int index = 0;
        foreach (JsonElement row in document.RootElement.EnumerateArray())
            rows.Add(new ResearchRow(table, index++, row.Clone()));
        return rows;
    }
}

/// <summary>One research row: typed accessors over the JSON object.</summary>
public sealed class ResearchRow
{
    public ResearchRow(string table, int index, JsonElement row)
    {
        Table = table;
        Index = index;
        Row = row;
    }

    public string Table { get; }
    public int Index { get; }
    public JsonElement Row { get; }

    public string Text(string column)
    {
        if (!Row.TryGetProperty(column, out JsonElement value)) return "";
        return value.ValueKind switch
        {
            JsonValueKind.String => HiddenCells.Reveal((value.GetString() ?? "").Trim()),
            JsonValueKind.Number => value.GetRawText(),
            JsonValueKind.True => "true",
            JsonValueKind.False => "false",
            _ => "",
        };
    }

    public int? Int(string column)
    {
        Match m = Regex.Match(Text(column), @"-?\d+");
        return m.Success ? int.Parse(m.Value) : null;
    }

    public bool Flag(string column) => Text(column).Equals("true", StringComparison.OrdinalIgnoreCase);

    public string Confidence => Text("confidence") is { Length: > 0 } c ? c : "low";

    /// <summary>"table #row (first source url, version) [confidence]" for Source strings.</summary>
    public string Cite()
    {
        string url = Text("source_url").Split('|')[0].Trim();
        string version = Text("source_date_or_version");
        return $"research {Table} #{Index} ({url}{(version.Length > 0 ? ", " + version : "")}) [{Confidence}]";
    }

    /// <summary>A "min-max" range (silver drops), tolerant of spaces and a trailing word.</summary>
    public (int Min, int Max)? Range(string column)
    {
        Match m = Regex.Match(Text(column), @"(\d+)\s*-\s*(\d+)");
        return m.Success ? (int.Parse(m.Groups[1].Value), int.Parse(m.Groups[2].Value)) : null;
    }
}
