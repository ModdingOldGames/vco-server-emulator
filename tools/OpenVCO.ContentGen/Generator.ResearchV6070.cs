using System.Globalization;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace OpenVCO.ContentGen;

/// <summary>
/// The sixth 0.70 research run (data/game/research-070/v6, report.md "v3 report" with its Update 1-3 sections). The v6 tables
/// are cumulative: they repeat most of v5 (and some v3 rows) and add the 52pk 2004-2008 guides, the Sina 2005-04-28 item and
/// monster tables, the 17173 item tables and monster atlas, and the official Snail (vc.woniu.com) task encyclopedia (explorer,
/// story, event quests). Only what no earlier research file already holds is used: <see cref="ResearchV5Tables"/> with suffix
/// "v6" drops every row whose value cells equal a row of research-070/*_found.csv, v3, v4, v5, ru-forum or forums-en (counted as
/// Known in research070.json WorldV6.Tables). The rest goes through the v5 rules and era reading (<see cref="V5Era"/>: igg and
/// cn rows may replace a guessed value, later rows never do; AGENTS.md: BBO HP 2x, quest EXP inflation, no later strong early
/// gear). Rows the RU forum pass already imported (voyagecenturyonline.ru, restated with other columns) are counted as
/// duplicates. Rows cite as "research &lt;table&gt;_v6 #&lt;row&gt; ...". Runs after the forums-en pass and the item research,
/// just before the refit (so the refit sees the new sourced points). Counts: summary.json "0.70 research v6 ..."; every
/// conflict and note: research070.json WorldV6. docs/content-sources.md "0.70 research v6".
/// </summary>
public sealed partial class Generator
{
    private ResearchV5Tables? _v6;
    private readonly SortedDictionary<string, int> _v6Applied = new(StringComparer.Ordinal);
    private readonly SortedDictionary<string, int> _v6Confirmed = new(StringComparer.Ordinal);
    private readonly SortedDictionary<string, List<string>> _v6Notes = new(StringComparer.Ordinal);
    private readonly SortedDictionary<string, List<string>> _v6Conflicts = new(StringComparer.Ordinal);
    private readonly SortedDictionary<string, int> _v6Eras = new(StringComparer.Ordinal);
    // Not readonly (with _v6Items, _v6Npcs, _v6SilverAnchors): the v7 run reuses the v6 appliers with its own lists swapped in.
    private SortedDictionary<string, int> _v6Duplicates = new(StringComparer.Ordinal);
    private readonly List<object> _v6Rules = new();
    private readonly List<object> _v6Shops = new();
    private List<object> _v6Items = new();
    private readonly List<object> _v6EraHp = new();
    private List<object> _v6Npcs = new();
    private List<(int Level, bool Boss, int Min, int Max, string Monster)> _v6SilverAnchors = new();
    private object? _v6SilverFit;

    private static readonly string[] V6Domains = { "quests", "monsters", "drops", "discoveries", "npcs", "items", "rules" };

    /// <summary>Folders under research-070 whose *_found tables the v6 rows are checked against ("" = the folder itself).</summary>
    private static readonly string[] V6PriorFolders = { "", "v3", "v4", "v5", "ru-forum", "forums-en" };

    private const string RuForumHost = "voyagecenturyonline.ru";

    private void V6Duplicate(string domain, int n = 1) => _v6Duplicates[domain] = _v6Duplicates.GetValueOrDefault(domain) + n;

    /// <summary>Value keys (over the v6 table's value columns) of every earlier research row of that table.</summary>
    private ISet<string> V6PriorKeys(string stem, IReadOnlyList<string> columns)
    {
        var keys = new HashSet<string>(StringComparer.Ordinal);
        string root = Path.Combine(_gameFolder, "research-070");
        foreach (string sub in V6PriorFolders)
        {
            string dir = sub.Length == 0 ? root : Path.Combine(root, sub);
            if (!Directory.Exists(dir)) continue;
            foreach (string path in Directory.GetFiles(dir, stem + "*.csv").Where(f => Regex.IsMatch(Path.GetFileNameWithoutExtension(f), "^" + stem + @"(_[a-z]|_v\d)?$")).OrderBy(f => f, StringComparer.Ordinal))
            {
                List<List<string>> cells = ResearchWorld070Tables.ReadCsv(File.ReadAllText(path, Encoding.UTF8).TrimStart('﻿'));
                if (cells.Count == 0) continue;
                List<string> header = cells[0].Select(h => Regex.Replace(h.Trim(), @"\(.*$", "")).ToList();
                for (int i = 1; i < cells.Count; i++)
                {
                    if (cells[i].Count < 2) continue;
                    List<string> line = cells[i];
                    keys.Add(ResearchV5Tables.ValueKey(columns, c => header.IndexOf(c) is int at && at >= 0 && at < line.Count ? line[at] : ""));
                }
            }
        }
        return keys;
    }

    /// <summary>Runs after the forums-en pass and the item research, before the BBO pass and the refit.</summary>
    private void ApplyResearchV6070()
    {
        _v6 = new ResearchV5Tables(Path.Combine(_gameFolder, "research-070", "v6"), "v6", V6PriorKeys);
        if (!_v6.Present) { _notes.Add("0.70 research v6 (research-070/v6/*.csv) missing: not applied"); return; }
        foreach (var rows in new[] { _v6.Monsters, _v6.Drops, _v6.Quests, _v6.Rules, _v6.Npcs, _v6.Items, _v6.Discoveries })
            foreach (ResearchRow row in rows)
                _v6Eras[row.Table + " " + V5Era(row)] = _v6Eras.GetValueOrDefault(row.Table + " " + V5Era(row)) + 1;
        // The v5 appliers report into the v6 counters while _v5Run is "v6".
        var saved = (_v5Applied, _v5Confirmed, _v5Notes, _v5Conflicts, _v5Rules, _v5Shops, _v5Items, _v5EraHp);
        (_v5Applied, _v5Confirmed, _v5Notes, _v5Conflicts, _v5Rules, _v5Shops, _v5Items, _v5EraHp) = (_v6Applied, _v6Confirmed, _v6Notes, _v6Conflicts, _v6Rules, _v6Shops, _v6Items, _v6EraHp);
        _v5Run = "v6";
        try
        {
            ApplyV6Monsters(_v6);
            ApplyListDrops(V6DropRows(_v6), "v6", "the 2005-2007 Chinese list");
            ApplyV5Discoveries(_v6);
            V6DiscoveryNotes(_v6);
            ApplyV6Quests(_v6);
            ApplyV6Npcs(_v6);
            ApplyV6Items(_v6);
            ApplyV5Rules(_v6);
        }
        finally
        {
            (_v5Applied, _v5Confirmed, _v5Notes, _v5Conflicts, _v5Rules, _v5Shops, _v5Items, _v5EraHp) = saved;
            _v5Run = "v5";
        }
        RefitSilverV6070();
        foreach (string domain in V6Domains)
            _notes.Add($"0.70 research v6 {domain}: {_v6Applied.GetValueOrDefault(domain)} applied, {_v6Confirmed.GetValueOrDefault(domain)} confirmed, "
                + $"{_v6Conflicts.GetValueOrDefault(domain)?.Count ?? 0} conflict(s), {_v6Notes.GetValueOrDefault(domain)?.Count ?? 0} note(s), {_v6Duplicates.GetValueOrDefault(domain)} duplicate(s) of the RU forum pass");
    }

    private object V6Report() => new
    {
        Tables = _v6?.Merge ?? new SortedDictionary<string, object>(),
        Eras = _v6Eras,
        Applied = _v6Applied,
        Confirmed = _v6Confirmed,
        Duplicates = _v6Duplicates,
        Conflicts = _v6Conflicts,
        Notes = _v6Notes,
        EraHp = _v6EraHp,
        SilverFit = _v6SilverFit,
        Items = _v6Items,
        Npcs = _v6Npcs,
        Rules = _v6Rules,
    };

    private static bool FromRuForum(ResearchRow row) => row.Text("source_url").Contains(RuForumHost, StringComparison.OrdinalIgnoreCase);

    /// <summary>"Anubis / 阿努比斯 (亚历山大郊外)", "goblins (野人)", "Barbarian Champion (野人族勇士, summoned by Patty)" -> the English name.</summary>
    private static string V6MonsterName(string raw)
    {
        string name = Regex.Replace(raw, @"\s*/\s*\S*\p{IsCJKUnifiedIdeographs}.*$", "");
        name = Regex.Replace(name, @"\s*\([^)]*\p{IsCJKUnifiedIdeographs}[^)]*\)\s*$", "");
        return name.Trim();
    }

    // ----------------------------------------------------------------- monsters

    private static readonly Regex V6EstimatedSilver = new(@"silver interpolated between [^;\[]*\[low\](?: \(was [^)]*\))?|silver of level \d+: RU forum 2007 anchor [^;\[]*\[low\]", RegexOptions.Compiled);

    /// <summary>
    /// monsters_found_v6 by kind of row: the Sina 2005-04-28 table (level, boss flag and silver per kill of 135 monsters: the level
    /// is compared, the silver replaces a still-interpolated range [low] and becomes an anchor of the silver refit), the 17173
    /// atlas and 52pk 2005 spawn lists (display tier / area only: names checked), the 52pk 2007 Hurricane Island figures ("about"
    /// HP: compared within 10 %), RU forum rows the RU pass imported (duplicates), and full stat rows (the v5 rule).
    /// </summary>
    private void ApplyV6Monsters(ResearchV5Tables w)
    {
        var full = new List<ResearchRow>();
        var areaOnly = new List<string>();
        var areaUnknown = new SortedSet<string>(StringComparer.Ordinal);
        foreach (ResearchRow row in w.Monsters)
        {
            string name = V6MonsterName(row.Text("monster_name"));
            List<MonsterOut> spawns = SpawnsNamed(V3MonsterAliases.GetValueOrDefault(name, name));
            if (FromRuForum(row) && _ru != null)
            {
                ResearchRow? same = _ru.Monsters.FirstOrDefault(r => Norm(r.Text("monster_name")) == Norm(name) && r.Text("hp") == row.Text("hp"));
                if (same != null) { V6Duplicate("monsters"); continue; }
            }
            if (!V5Trusted(row)) { if (spawns.Count > 0) V5LaterMonster(row, spawns); else V5Note("monsters", $"{name}: later-era row, no monster of that name ({Cite(row)})"); continue; }
            string level = row.Text("level");
            bool statless = new[] { "hp", "attack", "defence", "hit", "dodge", "kill_exp", "silver_min" }.All(c => row.Text(c).Length == 0);
            if (Regex.IsMatch(level, @"display tier", RegexOptions.IgnoreCase) || (statless && level.Length == 0))
            {
                if (spawns.Count > 0 || (name.EndsWith("s", StringComparison.Ordinal) && SpawnsNamed(name[..^1]).Count > 0)) areaOnly.Add(name);
                else areaUnknown.Add($"{name} ({row.Text("area")})");
                continue;
            }
            if (row.Text("source_url").Contains("sina", StringComparison.OrdinalIgnoreCase) && row.Text("silver_min").Length > 0 && row.Text("attack").Length == 0)
            {
                V6SinaMonster(row, name, spawns);
                continue;
            }
            if (Regex.IsMatch(row.Text("hp"), @"about|≈|~|左右", RegexOptions.IgnoreCase))
            {
                V6ApproxHp(row, name, spawns);
                continue;
            }
            full.Add(row);
        }
        if (areaOnly.Count > 0) V5Note("monsters", $"{areaOnly.Count} 17173 atlas / 52pk 2005 spawn-area rows (display tier 0-10 or area only, no stats) name monsters we spawn: listed");
        if (areaUnknown.Count > 0) V5Note("monsters", $"{areaUnknown.Count} atlas / spawn-area names with no spawn of that name: {string.Join(", ", areaUnknown)}");
        ApplyV5Monsters(full);
    }

    /// <summary>A Sina 2005 row: level (compared) and silver per kill (replaces an interpolated [low] range).</summary>
    private void V6SinaMonster(ResearchRow row, string name, List<MonsterOut> spawns)
    {
        if (spawns.Count == 0) { V5Note("monsters", $"{name}: Sina 2005 row (level {row.Text("level")}, silver {row.Text("silver_min")}), no monster of that name ({Cite(row)})"); return; }
        MonsterOut m = spawns[0];
        bool boss = Regex.IsMatch(row.Text("level"), "boss", RegexOptions.IgnoreCase);
        int? level = Whole(row.Text("level"));
        Match range = Regex.Match(row.Text("silver_min") + (row.Text("silver_max").Length > 0 ? "-" + row.Text("silver_max") : ""), @"(\d+)\s*-\s*(\d+)");
        var diffs = new List<string>();
        var applied = new List<string>();
        if (level is int lv && lv != m.Level) diffs.Add($"level {lv} vs ours {m.Level}");
        if (range.Success)
        {
            int min = int.Parse(range.Groups[1].Value, CultureInfo.InvariantCulture), max = int.Parse(range.Groups[2].Value, CultureInfo.InvariantCulture);
            int ourMax = m.GoldMax ?? m.Gold;
            bool sameLevel = level == null || level == m.Level;
            var estimated = spawns.Where(s => V6EstimatedSilver.IsMatch(s.Source)).ToList();
            if (min == m.Gold && max == ourMax) { }
            else if (estimated.Count > 0 && sameLevel)
            {
                foreach (MonsterOut s in estimated)
                {
                    Match old = V6EstimatedSilver.Match(s.Source);
                    s.Source = s.Source.Remove(old.Index, old.Length).Insert(old.Index, $"silver {min}-{max}: {_v5Run} Sina 2005 monster table {Cite(row)} (was {s.Gold}-{s.GoldMax ?? s.Gold} [low])");
                    s.Gold = min;
                    s.GoldMax = max > min ? max : null;
                }
                applied.Add($"silver {m.Gold}-{ourMax}->{min}-{max}");
                _v6SilverAnchors.Add((m.Level, m.Tier == 2 || boss, min, max, name));
            }
            else if (min <= ourMax && max >= m.Gold) { }
            else diffs.Add($"silver {min}-{max} vs ours {m.Gold}-{ourMax}");
        }
        if (applied.Count > 0) V5Applied("monsters");
        if (diffs.Count > 0) V5Conflict("monsters", $"{name}: Sina 2005 {string.Join(", ", diffs)} {Tag(row)} ({Cite(row)}): kept ours");
        else if (applied.Count == 0) V5Confirmed("monsters");
    }

    /// <summary>A guide's rounded HP ("about 300000"): compared with ours, never applied.</summary>
    private void V6ApproxHp(ResearchRow row, string name, List<MonsterOut> spawns)
    {
        int? hp = Whole(Regex.Replace(row.Text("hp"), @"[^\d]", ""));
        if (Regex.IsMatch(row.Text("area"), @"hurricane|cliff valley|ancient grave|giant ship|lizard cave|mine", RegexOptions.IgnoreCase)) spawns = spawns.Where(InHurricane).ToList();
        if (spawns.Count == 0 || hp == null) { V5Note("monsters", $"{name}: HP '{row.Text("hp")}' ({row.Text("area")}), no spawn of that name ({Cite(row)}): listed"); return; }
        // Several spawns can share the name (Patty's summoned Barbarian Champions beside the floor's own): any one within 10 % confirms.
        MonsterOut m = spawns.OrderBy(s => Math.Abs(Math.Log((double)Math.Max(1, s.Hp) / hp.Value))).First();
        double ratio = (double)m.Hp / hp.Value;
        if (Math.Abs(ratio - 1) <= 0.10) V5Confirmed("monsters");
        else V5Conflict("monsters", $"{name}: guide HP '{row.Text("hp")}' vs ours {m.Hp} ({ratio:0.00}x) {Tag(row)} ({Cite(row)}): kept ours ({(V5HpEstimated(m) ? "estimate; a rounded figure is not a data point" : "sourced")})");
    }

    // ----------------------------------------------------------------- silver refit

    /// <summary>
    /// The silver-by-level estimate once more: spawns still on an interpolated range [low] are re-interpolated over the Sina 2005
    /// levels, the RU forum 2007 anchors and the levels the v6 Sina monster table now documents (median per level and rank). Still [low].
    /// </summary>
    private void RefitSilverV6070()
    {
        if (_v6SilverAnchors.Count == 0) { _v6SilverFit = new { Anchors = 0 }; return; }
        var points = new Dictionary<(int Level, bool Boss), (int Min, int Max, string Source)>();
        foreach (var (level, v) in SinaSilverByLevel)
        {
            points[(level, false)] = (v.Min, v.Max, "Sina 2005");
            points[(level, true)] = (v.BossMin, v.BossMax, "Sina 2005");
        }
        foreach (var g in _ruSilverAnchors.GroupBy(a => (a.Level, a.Boss)))
            points[g.Key] = (MedianInt(g.Select(a => a.Min)), MedianInt(g.Select(a => a.Max)), "RU forum 2007");
        foreach (var g in _v6SilverAnchors.GroupBy(a => (a.Level, a.Boss)))
            if (!points.ContainsKey(g.Key)) points[g.Key] = (MedianInt(g.Select(a => a.Min)), MedianInt(g.Select(a => a.Max)), "v6 Sina 2005 monster table");
        int changed = 0, kept = 0;
        var moves = new List<string>();
        foreach (MonsterOut m in _monsters)
        {
            Match old = V6EstimatedSilver.Match(m.Source);
            if (!old.Success) continue;
            bool boss = m.Tier == 2;
            int min, max;
            string text;
            if (points.TryGetValue((m.Level, boss), out var exact))
            {
                (min, max) = (exact.Min, exact.Max);
                text = $"silver of level {m.Level}: {exact.Source} level anchor (v6 refit) [low]";
            }
            else
            {
                var below = points.Where(p => p.Key.Boss == boss && p.Key.Level < m.Level).OrderByDescending(p => p.Key.Level).Select(p => ((int Level, bool Boss, int Min, int Max, string Source)?)(p.Key.Level, p.Key.Boss, p.Value.Min, p.Value.Max, p.Value.Source)).FirstOrDefault();
                var above = points.Where(p => p.Key.Boss == boss && p.Key.Level > m.Level).OrderBy(p => p.Key.Level).Select(p => ((int Level, bool Boss, int Min, int Max, string Source)?)(p.Key.Level, p.Key.Boss, p.Value.Min, p.Value.Max, p.Value.Source)).FirstOrDefault();
                if (below is not { } lo || above is not { } hi) { kept++; continue; }
                float t = (m.Level - lo.Level) / (float)(hi.Level - lo.Level);
                min = (int)MathF.Round(lo.Min + (hi.Min - lo.Min) * t);
                max = (int)MathF.Round(lo.Max + (hi.Max - lo.Max) * t);
                text = $"silver interpolated between levels {lo.Level} ({lo.Source}) and {hi.Level} ({hi.Source}) (v6 refit) [low]";
            }
            if (min == m.Gold && max == (m.GoldMax ?? m.Gold)) { kept++; continue; }
            moves.Add($"{m.Name} L{m.Level}{(boss ? " boss" : "")} {m.Gold}-{m.GoldMax ?? m.Gold} -> {min}-{max}");
            m.Source = m.Source.Remove(old.Index, old.Length).Insert(old.Index, $"{text} (was {m.Gold}-{m.GoldMax ?? m.Gold})");
            m.Gold = min;
            m.GoldMax = max > min ? max : null;
            changed++;
        }
        _v6SilverFit = new
        {
            Anchors = _v6SilverAnchors.GroupBy(a => (a.Level, a.Boss)).OrderBy(g => g.Key.Level).Select(g => new { g.Key.Level, g.Key.Boss, Silver = $"{MedianInt(g.Select(a => a.Min))}-{MedianInt(g.Select(a => a.Max))}", Monsters = g.Select(a => a.Monster).Distinct().ToList() }).ToList(),
            SpawnsChanged = changed, SpawnsKept = kept, Changes = moves.Distinct().ToList(),
        };
        _notes.Add($"0.70 research v6 silver fit: {_v6SilverAnchors.Select(a => (a.Level, a.Boss)).Distinct().Count()} Sina 2005 monster-table level anchors, {changed} interpolated spawns re-estimated, {kept} kept");
    }

    // ----------------------------------------------------------------- drops

    /// <summary>Chinese 2005-2007 drop lists (Sina 2005, 52pk 2004-2007) for the shared list rule: monster names to English, silver
    /// and "discovery item" cells and sea captains/fleets dropped (notes), rows the RU pass imported counted as duplicates.</summary>
    private IEnumerable<ResearchRow> V6DropRows(ResearchV5Tables w)
    {
        int sea = 0, later = 0, coin = 0;
        var unknownItems = new SortedSet<string>(StringComparer.Ordinal);
        var rows = new List<ResearchRow>();
        foreach (ResearchRow row in w.Drops)
        {
            if (FromRuForum(row) && _ru != null) { V6Duplicate("drops"); continue; }
            string monster = row.Text("monster_name");
            if (Regex.IsMatch(monster, @"Captain \(|Raider \(|-class |battlefield|frigate|fleet|\(captain\)|pirate leader", RegexOptions.IgnoreCase)) { sea++; continue; }
            if (!V5Trusted(row)) { later++; continue; }
            string item = row.Text("item_name_or_key");
            if (NotAnItem.IsMatch(item) || Regex.IsMatch(item, "银币|钱|silver", RegexOptions.IgnoreCase)) { coin++; continue; }
            var cells = JsonSerializer.Deserialize<SortedDictionary<string, string>>(row.Row.GetRawText()) ?? new();
            item = Regex.Replace(item, @"\s*\[([^\]]*\p{IsCJKUnifiedIdeographs}[^\]]*)\]\s*$", " ($1)");
            // This pass runs after the item research: an article the server has no record of is not created here (it would keep
            // the placeholder icon); it is listed instead.
            if (V4ItemKey(item) is { } key && !KnownItem(key)) { unknownItems.Add($"{item} ({key})"); continue; }
            cells["item_name_or_key"] = item.Trim();
            cells["monster_name"] = V6MonsterName(monster);
            rows.Add(new ResearchRow(row.Table, row.Index, JsonSerializer.SerializeToElement(cells)));
        }
        if (sea > 0) V5Note("drops", $"{sea} sea-battlefield captain / royal fleet rows (52pk 2007-04-12, 2007-09-08): sea NPC loot is hand-made (seanpcs.json): listed");
        if (coin > 0) V5Note("drops", $"{coin} silver / discovery-item cells (Sina 2005 silver per kill is compared on the monsters; discovery items come from exploration): not drops");
        if (later > 0) V5Note("drops", $"{later} later-era rows: not applied");
        if (unknownItems.Count > 0) V5Note("drops", $"{unknownItems.Count} listed articles the server has no record of (not created after the item pass): {string.Join(", ", unknownItems)}");
        return rows;
    }

    // ----------------------------------------------------------------- discoveries

    /// <summary>What the discovery model cannot take: appraisal rewards of treasure-map antiques (52pk 2007/2008), explorer-quest
    /// targets without coordinates or a matched name, inshore-fishing shells by port (Snail).</summary>
    private void V6DiscoveryNotes(ResearchV5Tables w)
    {
        int rewards = 0, unmatched = 0, fishing = 0, nameless = 0;
        foreach (ResearchRow row in w.Discoveries)
        {
            bool known = _discoveries.Any(d => Norm(d.Name) == Norm(row.Text("name")));
            if (!known) unmatched++;
            if (row.Text("reward").Length > 0) rewards++;
            if (row.Text("location_description").Contains("inshore fishing", StringComparison.OrdinalIgnoreCase)) fishing++;
            if (row.Text("coordinates").Length == 0 && row.Text("reward").Length == 0) nameless++;
        }
        V5Note("discoveries", $"{rewards} appraisal rewards of treasure-map antiques (silver + reputation, 52pk 2007-07-15/2008-01-17): the discovery model has no appraisal reward: listed");
        V5Note("discoveries", $"{fishing} inshore-fishing shells by port (Snail gkbl, tool level 1/31/61): fishing yields are not discoveries: listed");
        V5Note("discoveries", $"{unmatched} rows name no discovery of ours (\"(not matched)\" or a translation), {nameless} have no coordinates: listed");
    }

    // ----------------------------------------------------------------- quests

    /// <summary>A row that gives only part of the reward (no silver cell, or the source says it lists only EXP): on a guessed quest
    /// it would zero what it does not list, so it is compared only.</summary>
    private static bool V6PartialQuestRow(ResearchRow row)
        => row.Text("silver").Length == 0 && !Regex.IsMatch(row.Text("notes"), @"No silver or exp reward is listed", RegexOptions.IgnoreCase)
           || Regex.IsMatch(row.Text("notes"), @"gives exp only|exp only|reward not visible|rewards? not given", RegexOptions.IgnoreCase);

    /// <summary>quests_found_v6 by quest id under the v5 rule, best row first (Snail &gt; 17173 &gt; other, then confidence). A partial row
    /// fills a sourced quest's empty fields and is compared on a guessed one.</summary>
    private void ApplyV6Quests(ResearchV5Tables w)
    {
        var byId = _quests.GroupBy(q => q.Id).ToDictionary(g => g.Key, g => g.First());
        V6Duplicate("quests", w.Quests.Count(r => FromRuForum(r) && _ru != null));
        foreach (var group in w.Quests.Where(r => !(FromRuForum(r) && _ru != null)).GroupBy(r => r.Text("quest_id")).OrderBy(g => int.TryParse(g.Key, out int v) ? v : int.MaxValue).ThenBy(g => g.Key, StringComparer.Ordinal))
        {
            if (!int.TryParse(group.Key, out int id) || !byId.TryGetValue(id, out QuestOut? quest))
            {
                foreach (ResearchRow row in group)
                    V5Note("quests", $"{(group.Key.Length == 0 ? "(no id)" : group.Key)} '{row.Text("quest_name")}' [{V5Era(row)}]: no quest with that id{(V5Trusted(row) ? "" : " (later era)")}");
                continue;
            }
            foreach (ResearchRow row in group.OrderByDescending(r => V5Trusted(r)).ThenByDescending(r => V5SourceRank(r)).ThenByDescending(r => V4Rank(r.Confidence)).ThenBy(r => r.Index))
            {
                if (V6ChoiceRow(row)) { V5Note("quests", $"{id} '{quest.Name}': a choice between rewards ('{row.Text("silver")}' / '{row.Text("experience")}') ({Cite(row)}): not applied"); continue; }
                if (quest.Category == "Story" && !V6Corroborated(row, group))
                {
                    V5Note("quests", $"{id} '{quest.Name}': story-chain step matched by the researcher's own id mapping, one source only (silver '{row.Text("silver")}', EXP '{row.Text("experience")}', reputation '{row.Text("reputation")}') ({Cite(row)}): not applied");
                    continue;
                }
                if (!V5Trusted(row)) { V5Note("quests", $"{id} '{quest.Name}': later-era row ({Cite(row)}): not applied"); continue; }
                V3Reward? r = V5QuestReward(row, out string? why);
                if (r == null) { V5Note("quests", $"{id} '{quest.Name}': {why} ({Cite(row)}): not applied"); continue; }
                if (why != null) V5Note("quests", $"{id} '{quest.Name}': {why}");
                foreach (string n in r.Notes) V5Note("quests", $"{id} '{quest.Name}': {n}");
                if (!V4HasReward(r)) { V5Note("quests", $"{id} '{quest.Name}': no reward the server models in the row ({Cite(row)})"); continue; }
                if (V6PartialQuestRow(row) && ExistingRewardTag(quest.Source) == null)
                {
                    var diffs = new List<string>();
                    if (r.Silver is int s && s != quest.Gold) diffs.Add($"silver {s} vs {quest.Gold}");
                    if (r.Experience is int e && e != quest.Experience) diffs.Add($"EXP {e} {r.Skill} vs {quest.Experience} {quest.Skill}");
                    if (r.Reputation is int rep && rep != quest.Reputation) diffs.Add($"reputation {rep} vs {quest.Reputation}");
                    if (diffs.Count == 0) V5Confirmed("quests");
                    else V5Note("quests", $"{id} '{quest.Name}': partial row ({string.Join("; ", diffs)}) {Tag(row)} ({Cite(row)}): ours is guessed, but the row does not list the whole reward: not applied");
                    continue;
                }
                ApplyV4Reward(quest, r, row, "quests", "matched by id", _v5Run);
            }
        }
    }

    /// <summary>A reward cell that offers a choice ("Choice: 50000, or 5000 + 100 reputation", "A: ... or B: ...", "(option 2)").</summary>
    private static bool V6ChoiceRow(ResearchRow row)
        => new[] { "silver", "experience", "reputation" }.Any(c => Regex.IsMatch(row.Text(c), @"\bchoice\b|\boption\b|\bor\b|(?:^|\s)[AB]:|\(A\)|\(B\)", RegexOptions.IgnoreCase));

    /// <summary>A story-chain row counts only when a second source agrees: another row of the same id from another page with
    /// the same silver, or the row's notes say another guide matches.</summary>
    private static bool V6Corroborated(ResearchRow row, IEnumerable<ResearchRow> group)
    {
        if (Regex.IsMatch(row.Text("notes"), @"\bmatches\b", RegexOptions.IgnoreCase) && !Regex.IsMatch(row.Text("notes"), @"does not match|doesn't match", RegexOptions.IgnoreCase)) return true;
        int? silver = Whole(row.Text("silver"));
        return silver != null && group.Any(o => o.Index != row.Index && o.Text("source_url") != row.Text("source_url") && Whole(o.Text("silver")) == silver);
    }

    // ----------------------------------------------------------------- NPCs

    /// <summary>npcs_found_v6: story and event NPCs of the 52pk 2005-2007 guides and the Snail event pages, by English name (the
    /// part before " / ") and port. Present in that port: confirmed; elsewhere or missing: listed. Positions are text or 2005 town
    /// coordinates in an unverified system: never moved.</summary>
    private void ApplyV6Npcs(ResearchV5Tables w)
    {
        var missing = new List<string>();
        foreach (ResearchRow row in w.Npcs)
        {
            if (FromRuForum(row) && _ru != null) { V6Duplicate("npcs"); continue; }
            string english = Regex.Replace(Regex.Replace(row.Text("npc_name"), @"\s*/.*$", ""), @"\s*\(.*$", "").Trim().TrimEnd('?');
            if (english.Length == 0) english = row.Text("npc_name");
            string port = row.Text("port");
            var named = _npcs.Where(n => Norm(n.Name) == Norm(english)).ToList();
            var places = Regex.Split(port, @",|\band\b").Select(p => FindPlace(Regex.Replace(p, @"\(.*$|suburb", "").Trim())).Where(p => p != null).ToList();
            bool here = named.Any(n => places.Contains(PlaceOfScene(n.Scene)));
            string result = named.Count == 0 ? "no NPC of that name" : here ? "present" : "elsewhere: " + string.Join(", ", named.Select(n => PlaceOfScene(n.Scene)).Distinct());
            if (here) V5Confirmed("npcs");
            else missing.Add($"{english} ({port}): {result}");
            _v6Npcs.Add(new { Npc = row.Text("npc_name"), Port = port, Role = row.Text("role"), Where = row.Text("location_description"), Coordinates = row.Text("coordinates"), Result = result, Source = Cite(row) });
        }
        if (missing.Count > 0) V5Note("npcs", $"{missing.Count} guide NPCs not found in that port (Chinese-version event placements, names in the guide author's translation): {string.Join("; ", missing)}");
    }

    // ----------------------------------------------------------------- items

    private static readonly (string Column, string Prop, string Label)[] V6ItemStats =
    {
        ("attack", "AddAT", "attack"), ("defence", "AddDF", "defence"), ("hit", "AddHitRatio", "hit"), ("dodge", "AddDodgeRatio", "dodge"),
        ("hp", "AddMaxHP", "HP"), ("sp", "AddMaxSP", "SP"), ("need_skill_level", "NeedSkillLevel", "skill level"),
    };

    private static readonly Regex V6EstimatedStats = new(@"stats estimate|stats: [^|;]*\[estimate\]|quality variant of [^|;]*\[low\]|catalogue guess \[estimate\]", RegexOptions.Compiled);

    /// <summary>Source preference among item rows of one article: the 17173 item tables, then 52pk, then the early Sina 2005 build.</summary>
    private static int V6ItemRank(ResearchRow row)
    {
        string url = row.Text("source_url");
        if (url.Contains("17173", StringComparison.Ordinal)) return 3;
        if (url.Contains("woniu", StringComparison.Ordinal)) return 3;
        if (url.Contains("52pk", StringComparison.Ordinal)) return 2;
        return 1;
    }

    /// <summary>
    /// items_found_v6: the 17173 item tables (weapons, clothes, hats, tools by skill level), the Sina 2005-04-28 tables (quality
    /// variants 高级/轻巧/宽刃 with their own attack/hit/defence) and 52pk treasure/relic posts. Resolved by item key, else Chinese
    /// name (mapped.ini), else English name. A hand-made article (data/game/itemprops.json: the 0.70 client values) is compared only;
    /// a generated one takes the stats where its stats are still an estimate (a quality variant's copy of its base [low], a
    /// catalogue guess) and compares otherwise. A weapon of level 20 or less with attack 25+ is rejected (AGENTS.md). Prices,
    /// durability and weight are listed only (scales differ between builds).
    /// </summary>
    private void ApplyV6Items(ResearchV5Tables w)
    {
        var unresolved = new List<string>();
        var done = new Dictionary<string, HashSet<string>>(StringComparer.Ordinal);
        foreach (ResearchRow row in w.Items.OrderByDescending(V6ItemRank).ThenByDescending(r => V4Rank(r.Confidence)).ThenBy(r => r.Index))
        {
            string cn = row.Text("chinese_name"), en = Regex.Replace(row.Text("english_name"), @"^\(not in your list\)\s*", "");
            string keyCell = row.Text("item_key");
            string? key = Regex.IsMatch(keyCell, @"^[A-Za-z]+\d+$") && KnownItem(keyCell) ? keyCell
                : (cn.Length > 0 ? KeyOfChinese(cn) : null) is { } byCn && KnownItem(byCn) ? byCn
                : en.Length > 0 && V4ItemKey(en) is { } byEn && KnownItem(byEn) ? byEn : null;
            string label = cn.Length > 0 ? cn + (en.Length > 0 ? $" ({en})" : "") : en;
            if (key == null) { unresolved.Add(label); continue; }
            int? attack = Whole(row.Text("attack"));
            int? need = Whole(row.Text("need_skill_level")) ?? Whole(Regex.Match(row.Text("need_skill"), @"\d+").Value);
            int? level = Whole(row.Text("level"));
            if (attack is >= 25 && (need ?? level) is <= 20)
            {
                V5Note("items", $"{label} {key}: attack {attack} at level {need ?? level}: a strong early weapon, rejected (AGENTS.md) ({Cite(row)})");
                _v6Items.Add(new { Item = label, Key = key, Result = "rejected: strong early weapon", Source = Cite(row) });
                continue;
            }
            bool hand = HandHasProps(key);
            JsonElement handProps = hand ? _handProps.GetProperty(key) : default;
            Dictionary<string, object>? props = hand ? null : _itemProps.GetValueOrDefault(key);
            if (!hand && props == null) { unresolved.Add($"{label} ({key}: no props)"); continue; }
            string source = _goodsSources.GetValueOrDefault(key) ?? "";
            bool estimated = !hand && V6EstimatedStats.IsMatch(source) && !source.Contains("stats researched", StringComparison.Ordinal);
            // From v7 on, stats an earlier pass already took from a source ("... (were the estimate)": v6, woniu) are sourced: compared only.
            if (_v5Run == "v7" && source.Contains("(were the estimate)", StringComparison.Ordinal)) estimated = false;
            if (!done.TryGetValue(key, out HashSet<string>? taken)) done[key] = taken = new HashSet<string>(StringComparer.Ordinal);
            int? Ours(string prop)
            {
                if (hand) return handProps.TryGetProperty(prop, out JsonElement v) && v.ValueKind == JsonValueKind.Number ? v.GetInt32() : null;
                return props!.TryGetValue(prop, out object? o) ? Convert.ToInt32(o is JsonElement je ? je.GetInt32() : o, CultureInfo.InvariantCulture) : null;
            }
            var applied = new List<string>();
            var diffs = new List<string>();
            int same = 0;
            foreach ((string column, string prop, string name) in V6ItemStats)
            {
                int? theirs = Whole(row.Text(column));
                if (theirs == null) continue;
                int? ours = Ours(prop);
                if (ours == theirs) { same++; continue; }
                if (ours == null && theirs == 0) { same++; continue; }
                if (estimated && !taken.Contains(prop) && prop != "NeedSkillLevel")
                {
                    if (props!.ContainsKey("AddAT") || props.ContainsKey("AddDF") || props.ContainsKey("NeedSkill"))
                    {
                        if (applied.Count == 0) _itemProps[key] = props = new Dictionary<string, object>(props); // a quality variant may share its base's props
                        props[prop] = theirs.Value;
                        taken.Add(prop);
                        applied.Add($"{name} {(ours?.ToString(CultureInfo.InvariantCulture) ?? "-")}->{theirs}");
                        continue;
                    }
                }
                diffs.Add($"{name} {theirs} vs ours {(ours?.ToString(CultureInfo.InvariantCulture) ?? "-")}"
                    + (hand ? "" : prop == "NeedSkillLevel" ? " (requirement: compared only)" : taken.Contains(prop) ? $" (set by a better {_v5Run} row)" : estimated ? " (an article without combat stats: not added)" : ""));
            }
            string extras = string.Join(", ", new[] { ("price", row.Text("price")), ("durability", row.Text("durability")), ("bonuses", row.Text("other_bonuses").Trim(' ', ';')), ("effect", row.Text("special_effect")) }
                .Where(x => x.Item2.Length > 0).Select(x => $"{x.Item1} {x.Item2}"));
            string result;
            if (applied.Count > 0)
            {
                _goodsSources[key] = source + (source.Length > 0 ? " | " : "") + $"{_v5Run} stats {string.Join(", ", applied)} (were the estimate): {Cite(row)}";
                V5Applied("items");
                result = "applied " + string.Join(", ", applied);
            }
            else if (diffs.Count == 0 && same > 0) { V5Confirmed("items"); result = "confirmed"; }
            else if (diffs.Count == 0) { result = "no stat to compare"; }
            else result = "differs";
            if (diffs.Count > 0)
                V5Conflict("items", $"{label} {key}: {string.Join(", ", diffs)} {Tag(row)} ({Cite(row)}): kept ours ({(hand ? "0.70 hand-made props" : estimated ? "see each value" : "sourced")})");
            _v6Items.Add(new { Item = label, Key = key, Hand = hand, Result = result, Differs = diffs, Extras = extras, Source = Cite(row) });
        }
        if (unresolved.Count > 0) V5Note("items", $"{unresolved.Count} rows name no server article (officer/dragon ranks of the Chinese build, tools of other names, treasure articles): {string.Join(", ", unresolved.Distinct())}");
    }
}
