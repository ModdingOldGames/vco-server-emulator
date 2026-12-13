using System.Text.Json;

namespace OpenVCO.ContentGen;

/// <summary>
/// The 0.70 research tables (data/game/research-070/*.json, copied from research_070/tables; report
/// RESEARCH_REPORT_070.md): 2008-2009 patch notes, professions and route points, the work stunt trees, Hurricane Island /
/// Maya / 0.70 team instances, colonies and their 32 development talents, arenas, other 0.70 systems, the 856 buffs, item
/// mall and pets, New World, ships, xinwuqi weapons, 2008-2009 events and monster spawn spots. Every row carries
/// source_url, source_date_or_version, confidence (high/medium/low) and notes; the generator keeps them in the Source
/// strings it writes (ResearchRow.Cite). See docs/content-sources.md "0.70 research import".
/// </summary>
public sealed class Research070Tables
{
    public Research070Tables(string folder)
    {
        Folder = folder;
        Patches = Rows("secA_patches_2007_2009");
        Professions = Rows("secB_professions_overview_and_points");
        Stunts = Rows("secB_skill_routes_and_work_stunts");
        Instances = Rows("secC_instances_hurricane_mayan_070");
        Colonies = Rows("secD_colonies_levels_and_rules");
        Talents = Rows("secD_colony_32_talents");
        Arenas = Rows("secE_arenas_070");
        Buffs = Rows("secF_buffs_856_070");
        Mall = Rows("secF_item_mall_and_pets_070");
        Systems = Rows("secF_systems_070_rules");
        NewWorld = Rows("secG_newworld_ships_creatures_070");
        Weapons = Rows("secG_xinwuqi_and_070_weapons");
        Events = Rows("secH_events_2008_2009");
        Spawns = Rows("secI_monster_spawns_and_coords");
    }

    public string Folder { get; }
    public bool Present => Professions.Count > 0;
    public List<ResearchRow> Patches { get; }
    public List<ResearchRow> Professions { get; }
    public List<ResearchRow> Stunts { get; }
    public List<ResearchRow> Instances { get; }
    public List<ResearchRow> Colonies { get; }
    public List<ResearchRow> Talents { get; }
    public List<ResearchRow> Arenas { get; }
    public List<ResearchRow> Buffs { get; }
    public List<ResearchRow> Mall { get; }
    public List<ResearchRow> Systems { get; }
    public List<ResearchRow> NewWorld { get; }
    public List<ResearchRow> Weapons { get; }
    public List<ResearchRow> Events { get; }
    public List<ResearchRow> Spawns { get; }

    /// <summary>All rows of all tables (counts for summary.json).</summary>
    public IEnumerable<(string Table, int Rows)> Counts()
        => new[] { Patches, Professions, Stunts, Instances, Colonies, Talents, Arenas, Buffs, Mall, Systems, NewWorld, Weapons, Events, Spawns }
            .Where(t => t.Count > 0).Select(t => (t[0].Table, t.Count));

    /// <summary>The first row of a table whose column contains the text (case-insensitive).</summary>
    public static ResearchRow? Find(IEnumerable<ResearchRow> rows, string column, string text)
        => rows.FirstOrDefault(r => r.Text(column).Contains(text, StringComparison.OrdinalIgnoreCase));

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
