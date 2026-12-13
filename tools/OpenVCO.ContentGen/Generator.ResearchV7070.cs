using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;

namespace OpenVCO.ContentGen;

/// <summary>
/// The seventh 0.70 research run (data/game/research-070/v7, files named *_found_v4.csv and report_v4.md by the researcher, a new
/// run of 2026-12-11): the IGG English vc.igg.com 2008 task guides (Wayback), the 52pk 2007 pirate-boss ship compilation, the
/// official Snail tables of smuggler/armed/trade/patrol ships, colony and Costume Festival pages, 17173 discovery coordinates,
/// the archived IGG English forum and news pages. Only what no earlier research file holds is used: a row is dropped (counted
/// Known in research070.json WorldV7.Tables) when its value cells equal a row of research-070/*_found.csv, v3, v4, v5, v6,
/// ru-forum, forums-en, web, sfvc, igg-site, igg-forum, woniu or vcwiki, or when it restates a held fact under another schema (same quest id with the same
/// silver and EXP, same monster with the same HP, same drop pair, NPC in the same port, discovery at the same spot, item with
/// the same stats, the same rule text). The rest goes through the v5/v6 appliers and era rules (V5Era; AGENTS.md: igg and cn
/// rows may replace a guessed value only, later rows never do). Sea ships (pirate bosses, smuggler/armed/patrol captains) are
/// listed: sea NPCs are hand-made (seacombat.json). Runs after the igg-site pass, before the BBO pass and the refit.
/// Counts: summary.json "0.70 research v7 ..."; every conflict and note: research070.json WorldV7. docs/content-sources.md
/// "0.70 research v7".
/// </summary>
public sealed partial class Generator
{
    private ResearchV5Tables? _v7;
    private readonly SortedDictionary<string, int> _v7Applied = new(StringComparer.Ordinal);
    private readonly SortedDictionary<string, int> _v7Confirmed = new(StringComparer.Ordinal);
    private readonly SortedDictionary<string, List<string>> _v7Notes = new(StringComparer.Ordinal);
    private readonly SortedDictionary<string, List<string>> _v7Conflicts = new(StringComparer.Ordinal);
    private readonly SortedDictionary<string, int> _v7Eras = new(StringComparer.Ordinal);
    private readonly SortedDictionary<string, int> _v7Duplicates = new(StringComparer.Ordinal);
    private readonly SortedDictionary<string, int> _v7Restated = new(StringComparer.Ordinal);
    private readonly List<object> _v7Rules = new();
    private readonly List<object> _v7Shops = new();
    private readonly List<object> _v7Items = new();
    private readonly List<object> _v7EraHp = new();
    private readonly List<object> _v7Npcs = new();
    private readonly List<object> _v7SeaShips = new();
    private readonly List<(int Level, bool Boss, int Min, int Max, string Monster)> _v7SilverAnchors = new();
    private object? _v7SilverFit;
    private Dictionary<string, HashSet<string>>? _v7Facts;

    /// <summary>Folders under research-070 whose tables the v7 rows are checked against ("" = the folder itself).</summary>
    private static readonly string[] V7PriorFolders = { "", "v3", "v4", "v5", "v6", "ru-forum", "forums-en", "web", "sfvc", "igg-site", "igg-forum", "woniu", "vcwiki" };

    private static readonly Regex V7SeaShip = new(@"\bship\b|smuggl|armed|frigate|patrol|mercenary|first mate|trade-ship|fleet|captain grade|\(captain\)", RegexOptions.IgnoreCase | RegexOptions.Compiled);

    /// <summary>Exact value keys of every earlier row of that table (the v6 rule, over the v7 folder list).</summary>
    private ISet<string> V7PriorKeys(string stem, IReadOnlyList<string> columns)
    {
        var keys = new HashSet<string>(StringComparer.Ordinal);
        foreach (var (header, line) in V7PriorRows(stem))
            keys.Add(ResearchV5Tables.ValueKey(columns, c => header.IndexOf(c) is int at && at >= 0 && at < line.Count ? line[at] : ""));
        return keys;
    }

    private IEnumerable<(List<string> Header, List<string> Line)> V7PriorRows(string stem)
    {
        string root = Path.Combine(_gameFolder, "research-070");
        foreach (string sub in V7PriorFolders)
        {
            string dir = sub.Length == 0 ? root : Path.Combine(root, sub);
            if (!Directory.Exists(dir)) continue;
            foreach (string path in Directory.GetFiles(dir, stem + "*.csv").Where(f => Regex.IsMatch(Path.GetFileNameWithoutExtension(f), "^" + stem + @"(_[a-z]+|_v\d)?$")).OrderBy(f => f, StringComparer.Ordinal))
            {
                List<List<string>> cells = ResearchWorld070Tables.ReadCsv(File.ReadAllText(path, Encoding.UTF8).TrimStart('\uFEFF'));
                if (cells.Count == 0) continue;
                List<string> header = cells[0].Select(h => Regex.Replace(h.Trim(), @"\(.*$", "")).ToList();
                for (int i = 1; i < cells.Count; i++)
                    if (cells[i].Count >= 2) yield return (header, cells[i]);
            }
        }
    }

    private static string V7Fold(string text) => Regex.Replace(text.ToLowerInvariant(), @"[^\p{L}\p{N}]+", "");
    private static string V7Digits(string text) => Regex.Replace(text, @"[^\d]", "");

    /// <summary>The schema-free fact a row states (null: too thin to compare). Column names differ between the folders, so each
    /// fact reads the first column of a list that the row has.</summary>
    private static string? V7Fact(string stem, Func<string, string> cell)
    {
        string First(params string[] columns) => columns.Select(cell).FirstOrDefault(v => v.Trim().Length > 0)?.Trim() ?? "";
        switch (stem)
        {
            case "quests_found":
            {
                string id = V7Digits(First("quest_id", "no"));
                string silver = V7Digits(First("silver")), exp = V7Digits(First("experience", "skill_exp"));
                return id.Length == 0 || (silver.Length == 0 && exp.Length == 0) ? null : $"{id}|{silver}|{exp}";
            }
            case "monsters_found":
            {
                string name = V7Fold(V6MonsterName(First("monster_name", "name"))), hp = V7Digits(First("hp"));
                return name.Length == 0 || hp.Length == 0 ? null : $"{name}|{hp}|{V7Digits(First("attack"))}";
            }
            case "drops_found":
            {
                string monster = V7Fold(V6MonsterName(First("monster_name", "monster"))), item = V7Fold(Regex.Replace(First("item_name_or_key", "item", "item_name"), @"\s*/.*$", ""));
                return monster.Length == 0 || item.Length == 0 ? null : $"{monster}|{item}";
            }
            case "npcs_found":
            {
                string name = V7Fold(Regex.Replace(First("npc_name", "name"), @"\s*[/(].*$", "")), port = V7Fold(First("port", "city"));
                return name.Length == 0 || port.Length == 0 ? null : $"{name}|{port}";
            }
            case "discoveries_found":
            {
                string name = V7Fold(First("name", "discovery")), at = V7Digits(First("coordinates"));
                return name.Length == 0 || at.Length == 0 ? null : $"{name}|{at}";
            }
            case "items_found":
            {
                string name = V7Fold(First("item_key", "english_name", "name"));
                string stats = string.Join(",", new[] { "attack", "defence", "hit", "dodge", "hp" }.Select(c => V7Digits(cell(c))));
                return name.Length == 0 || stats.Replace(",", "").Length == 0 ? null : $"{name}|{stats}";
            }
            case "rules_found":
            {
                string rule = V7Fold(First("rule", "text"));
                return rule.Length < 20 ? null : rule;
            }
            default: return null;
        }
    }

    /// <summary>True when an earlier research file states the same fact under its own schema (counted Known).</summary>
    private bool V7Restated(string stem, IReadOnlyDictionary<string, string> row)
    {
        _v7Facts ??= new Dictionary<string, HashSet<string>>(StringComparer.Ordinal);
        if (!_v7Facts.TryGetValue(stem, out HashSet<string>? facts))
        {
            _v7Facts[stem] = facts = new HashSet<string>(StringComparer.Ordinal);
            foreach (var (header, line) in V7PriorRows(stem))
                if (V7Fact(stem, c => header.IndexOf(c) is int at && at >= 0 && at < line.Count ? line[at] : "") is { } fact) facts.Add(fact);
        }
        string? mine = V7Fact(stem, c => row.GetValueOrDefault(c) ?? "");
        if (mine == null || !facts.Contains(mine)) return false;
        _v7Restated[stem] = _v7Restated.GetValueOrDefault(stem) + 1;
        return true;
    }

    /// <summary>Runs after the igg-site pass, before the BBO pass and the refit.</summary>
    private void ApplyResearchV7070()
    {
        _v7 = new ResearchV5Tables(Path.Combine(_gameFolder, "research-070", "v7"), "v7", V7PriorKeys, V7Restated);
        if (!_v7.Present) { _notes.Add("0.70 research v7 (research-070/v7/*.csv) missing: not applied"); return; }
        foreach (var rows in new[] { _v7.Monsters, _v7.Drops, _v7.Quests, _v7.Rules, _v7.Npcs, _v7.Items, _v7.Discoveries })
            foreach (ResearchRow row in rows)
                _v7Eras[row.Table + " " + V5Era(row)] = _v7Eras.GetValueOrDefault(row.Table + " " + V5Era(row)) + 1;
        // The v5 and v6 appliers report into the v7 counters while _v5Run is "v7".
        var saved5 = (_v5Applied, _v5Confirmed, _v5Notes, _v5Conflicts, _v5Rules, _v5Shops, _v5Items, _v5EraHp);
        var saved6 = (_v6Duplicates, _v6Items, _v6Npcs, _v6SilverAnchors);
        (_v5Applied, _v5Confirmed, _v5Notes, _v5Conflicts, _v5Rules, _v5Shops, _v5Items, _v5EraHp) = (_v7Applied, _v7Confirmed, _v7Notes, _v7Conflicts, _v7Rules, _v7Shops, _v7Items, _v7EraHp);
        (_v6Duplicates, _v6Items, _v6Npcs, _v6SilverAnchors) = (_v7Duplicates, _v7Items, _v7Npcs, _v7SilverAnchors);
        _v5Run = "v7";
        try
        {
            V7SeaShips(_v7);
            ApplyV6Monsters(_v7);
            ApplyListDrops(V6DropRows(_v7), "v7", "the 2007-2009 list");
            ApplyV5Discoveries(_v7);
            V6DiscoveryNotes(_v7);
            ApplyV6Quests(_v7);
            V7KnownQuestConflicts();
            ApplyV6Npcs(_v7);
            ApplyV6Items(_v7);
            ApplyV5Rules(_v7);
        }
        finally
        {
            (_v5Applied, _v5Confirmed, _v5Notes, _v5Conflicts, _v5Rules, _v5Shops, _v5Items, _v5EraHp) = saved5;
            (_v6Duplicates, _v6Items, _v6Npcs, _v6SilverAnchors) = saved6;
            _v5Run = "v5";
        }
        RefitSilverV7070();
        foreach (string domain in V6Domains)
            _notes.Add($"0.70 research v7 {domain}: {_v7Applied.GetValueOrDefault(domain)} applied, {_v7Confirmed.GetValueOrDefault(domain)} confirmed, "
                + $"{_v7Conflicts.GetValueOrDefault(domain)?.Count ?? 0} conflict(s), {_v7Notes.GetValueOrDefault(domain)?.Count ?? 0} note(s), "
                + $"{_v7Restated.GetValueOrDefault(domain + "_found")} restated earlier facts, {_v7Duplicates.GetValueOrDefault(domain)} duplicate(s) of the RU forum pass");
    }

    private object V7Report() => new
    {
        Tables = _v7?.Merge ?? new SortedDictionary<string, object>(),
        Restated = _v7Restated,
        Eras = _v7Eras,
        Applied = _v7Applied,
        Confirmed = _v7Confirmed,
        Duplicates = _v7Duplicates,
        Conflicts = _v7Conflicts,
        Notes = _v7Notes,
        EraHp = _v7EraHp,
        SilverFit = _v7SilverFit,
        SeaShips = _v7SeaShips,
        Items = _v7Items,
        Npcs = _v7Npcs,
        Rules = _v7Rules,
    };

    /// <summary>Pirate-boss ships (52pk 2007, IGG forum) and the Snail smuggler/armed/trade/patrol ship tables: sea NPC stats and
    /// loot are hand-made (seacombat.json), so these rows are listed (research070.json WorldV7.SeaShips) and taken out of the
    /// land monster and drop passes.</summary>
    private void V7SeaShips(ResearchV5Tables w)
    {
        bool Sea(ResearchRow r) => V7SeaShip.IsMatch(r.Text("monster_name")) || V7SeaShip.IsMatch(r.Text("level")) || V7SeaShip.IsMatch(r.Text("area"));
        foreach (ResearchRow row in w.Monsters.Where(Sea))
            _v7SeaShips.Add(new { Ship = row.Text("monster_name"), Level = row.Text("level"), Hp = row.Text("hp"), Attack = row.Text("attack"), Defence = row.Text("defence"),
                Hit = row.Text("hit"), Dodge = row.Text("dodge"), Area = row.Text("area"), Respawn = row.Text("respawn_seconds"), Era = V5Era(row), Source = Cite(row) });
        int ships = w.Monsters.RemoveAll(Sea), loot = w.Drops.RemoveAll(Sea);
        if (ships + loot > 0)
            V5Note("monsters", $"{ships} sea-ship stat rows and {loot} sea-ship drop rows (pirate bosses 52pk 2007-06-28 / IGG forum, Snail smuggler, armed, trade, patrol ships): sea NPCs are hand-made (seacombat.json): listed in WorldV7.SeaShips");
    }

    /// <summary>Quest rewards where the 2008-09 fan sources and the official IGG tables disagree; ours follows the official table.</summary>
    private void V7KnownQuestConflicts()
    {
        QuestOut? q = _quests.FirstOrDefault(x => x.Id == 74102);
        if (q != null && q.Gold == 80_000_000)
            V5Conflict("quests", "74102 'Plantation Expansion': silver 80,000,000 in the official IGG task tables (vc.igg.com 2007-10 (v3), 2008-12 (v7), 2009 (igg-site)) "
                + "and the 17173 mission table; fr.wikibooks 2008-09 (web), the sfvc forum, 52pk 2007-03-11 (v6) and BBO 1.9 give 8,000,000: kept the official 80,000,000");
    }

    /// <summary>The v6 silver refit again with the v7 anchors, when the v7 tables brought any (Sina-style silver per kill).</summary>
    private void RefitSilverV7070()
    {
        if (_v7SilverAnchors.Count == 0) { _v7SilverFit = new { Anchors = 0 }; return; }
        var (anchors, fit) = (_v6SilverAnchors.ToList(), _v6SilverFit);
        _v6SilverAnchors.AddRange(_v7SilverAnchors);
        int notes = _notes.Count;
        RefitSilverV6070();
        _v7SilverFit = _v6SilverFit;
        for (int i = notes; i < _notes.Count; i++) _notes[i] = _notes[i].Replace("research v6 silver fit", "research v7 silver fit (v6 + v7 anchors)", StringComparison.Ordinal);
        _v6SilverAnchors.Clear();
        _v6SilverAnchors.AddRange(anchors);
        _v6SilverFit = fit;
    }
}
