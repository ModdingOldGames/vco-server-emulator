using System.Globalization;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace OpenVCO.ContentGen;

/// <summary>
/// The fifth 0.70 research run (data/game/research-070/v5, report.md). The folder holds several overlapping runs of the same
/// prompt (monsters_found_a/b/c/d, drops_found_a/b, quests_found_a/b, rules_found_a/b/c/d; the d files lack game_version):
/// each table is the union of its variants, deduplicated on its value cells (game_version, version text, confidence and notes
/// left out), keeping the best-sourced copy (higher confidence, then a row with game_version, then the fuller row). Every row is
/// sorted into an era by its game_version (<see cref="V5Era"/>): "igg" (English 0.70 / IGG 2007-2009), "cn" (Chinese 2005-2009:
/// Snail vc.woniu.com, 17173, 52pk, Sina) or "later" (Atlantis 2010+, IGG live videos 2014-2022, the 2017 wiki). Only igg and
/// cn rows change data; later rows are compared and listed (AGENTS.md: BBO/later monster HP is 2x 0.70 in the open world, quest
/// EXP ~6x, later early gear never becomes starting gear), except where research070.json WorldV5 / Refit shows the value stable
/// across versions (Hurricane Island HP: <see cref="RefitMonsterHp070"/>). Rows cite as "research &lt;table&gt;_v5 #&lt;row&gt; ...".
/// </summary>
public sealed class ResearchV5Tables
{
    /// <summary>The v5 tables; <paramref name="suffix"/> names a later cumulative run (v6) and <paramref name="prior"/> gives, per
    /// stem and value columns, the value keys earlier research files already hold: such rows are dropped here (counted Known).</summary>
    public ResearchV5Tables(string folder, string suffix = "v5", Func<string, IReadOnlyList<string>, ISet<string>>? prior = null,
        Func<string, IReadOnlyDictionary<string, string>, bool>? restated = null)
    {
        Folder = folder;
        Suffix = suffix;
        _prior = prior;
        _restated = restated;
        Monsters = Merged("monsters_found");
        Drops = Merged("drops_found");
        Quests = Merged("quests_found");
        Rules = Merged("rules_found");
        Npcs = Merged("npcs_found");
        Items = Merged("items_found");
        Discoveries = Merged("discoveries_found");
        foreach (string raw in new[] { "discoveries_woniu_raw_393", "discoveries_52pk_raw_576" })
        {
            string path = Path.Combine(folder, raw + ".csv");
            RawCounts[raw] = File.Exists(path) ? Math.Max(0, ResearchWorld070Tables.ReadCsv(File.ReadAllText(path, Encoding.UTF8).TrimStart('﻿')).Count - 1) : 0;
        }
    }

    public string Folder { get; }
    public string Suffix { get; }
    private readonly Func<string, IReadOnlyList<string>, ISet<string>>? _prior;
    /// <summary>A later run's schema-free check (v7): the row restates a fact an earlier file holds under other columns (counted Known).</summary>
    private readonly Func<string, IReadOnlyDictionary<string, string>, bool>? _restated;
    public bool Present => Monsters.Count > 0 || Quests.Count > 0;
    public List<ResearchRow> Monsters { get; }
    public List<ResearchRow> Drops { get; }
    public List<ResearchRow> Quests { get; }
    public List<ResearchRow> Rules { get; }
    public List<ResearchRow> Npcs { get; }
    public List<ResearchRow> Items { get; }
    public List<ResearchRow> Discoveries { get; }
    public SortedDictionary<string, int> RawCounts { get; } = new(StringComparer.Ordinal);

    /// <summary>Rows read and rows kept per table (variants merged).</summary>
    public SortedDictionary<string, object> Merge { get; } = new(StringComparer.Ordinal);

    private static readonly HashSet<string> NotValue = new(StringComparer.Ordinal) { "game_version", "source_date_or_version", "confidence", "notes", "file" };

    /// <summary>A row's value key over the given columns (lower case, white space folded): the dedupe key of the runs.</summary>
    public static string ValueKey(IReadOnlyList<string> columns, Func<string, string> cell)
        => string.Join("\u001f", columns.Select(c => c + "=" + Regex.Replace(cell(c).Trim().ToLowerInvariant(), @"\s+", " ")));

    private static int Rank(string confidence) => confidence switch { "high" => 3, "medium" => 2, "low" => 1, _ => 0 };

    private List<ResearchRow> Merged(string stem)
    {
        string table = stem + "_" + Suffix;
        var best = new Dictionary<string, (int Score, int Order, SortedDictionary<string, string> Row)>(StringComparer.Ordinal);
        int read = 0, order = 0, known = 0;
        var files = Directory.Exists(Folder)
            ? Directory.GetFiles(Folder, stem + "*.csv").Where(f => Regex.IsMatch(Path.GetFileNameWithoutExtension(f), "^" + stem + @"(_[a-z]|_v\d)?$")).OrderBy(f => f, StringComparer.Ordinal).ToList()
            : new List<string>();
        foreach (string path in files)
        {
            List<List<string>> cells = ResearchWorld070Tables.ReadCsv(File.ReadAllText(path, Encoding.UTF8).TrimStart('﻿'));
            if (cells.Count == 0) continue;
            List<string> header = cells[0].Select(h => Regex.Replace(h.Trim(), @"\(.*$", "")).ToList();
            bool hasVersion = header.Contains("game_version");
            List<string> valueColumns = header.Where(h => !NotValue.Contains(h)).OrderBy(h => h, StringComparer.Ordinal).ToList();
            ISet<string>? earlier = _prior?.Invoke(stem, valueColumns);
            for (int i = 1; i < cells.Count; i++)
            {
                if (cells[i].Count < 2) continue;
                read++;
                var row = new SortedDictionary<string, string>(StringComparer.Ordinal);
                for (int c = 0; c < header.Count; c++) row[header[c]] = c < cells[i].Count ? cells[i][c].Trim() : "";
                if (!hasVersion) row["game_version"] = row.GetValueOrDefault("source_date_or_version") ?? "";
                row["file"] = Path.GetFileName(path);
                if (earlier != null && earlier.Contains(ValueKey(valueColumns, c => row.GetValueOrDefault(c) ?? ""))) { known++; continue; }
                if (_restated != null && _restated(stem, row)) { known++; continue; }
                string key = string.Join("\u001f", row.Where(kv => !NotValue.Contains(kv.Key)).Select(kv => kv.Key + "=" + Regex.Replace(kv.Value.ToLowerInvariant(), @"\s+", " ")));
                int score = Rank(row.GetValueOrDefault("confidence") ?? "") * 1000 + (hasVersion ? 500 : 0) + row.Count(kv => kv.Value.Length > 0);
                if (!best.TryGetValue(key, out var old) || score > old.Score) best[key] = (score, old.Row == null ? order++ : old.Order, row);
            }
        }
        var rows = new List<ResearchRow>();
        foreach (var kept in best.Values.OrderBy(v => v.Order))
            rows.Add(new ResearchRow(table, rows.Count, JsonSerializer.SerializeToElement(kept.Row)));
        Merge[table] = _prior == null ? new { Files = files.Select(Path.GetFileName).ToList(), Read = read, Kept = rows.Count }
            : new { Files = files.Select(Path.GetFileName).ToList(), Read = read, Known = known, Kept = rows.Count };
        return rows;
    }
}

/// <summary>
/// Applies the v5 research after the v4 pass (before the quest board audit) under the v3/v4 rules: a guessed value
/// ([low]/[estimate]/[server]) is replaced by an igg/cn row; a sourced value is kept and a different v5 value is a conflict;
/// later-era rows never change data here (they feed the era calibration of the refit). Counts: summary.json "0.70 research v5
/// ..."; every conflict and note: research070.json WorldV5. docs/content-sources.md "0.70 research v5".
/// </summary>
public sealed partial class Generator
{
    private ResearchV5Tables? _v5;
    // Not readonly: the v6 run (Generator.ResearchV6070.cs) reuses the v5 appliers with its own counters swapped in (_v5Run "v6").
    private SortedDictionary<string, int> _v5Applied = new(StringComparer.Ordinal);
    private SortedDictionary<string, int> _v5Confirmed = new(StringComparer.Ordinal);
    private SortedDictionary<string, List<string>> _v5Notes = new(StringComparer.Ordinal);
    private SortedDictionary<string, List<string>> _v5Conflicts = new(StringComparer.Ordinal);
    private readonly SortedDictionary<string, int> _v5Eras = new(StringComparer.Ordinal);
    private List<object> _v5Rules = new();
    private List<object> _v5Shops = new();
    private List<object> _v5Items = new();
    private List<object> _v5EraHp = new();

    /// <summary>The run the v5 appliers report as ("v5", or "v6" while the v6 pass reuses them).</summary>
    private string _v5Run = "v5";

    /// <summary>Later-era HP readings of our spawns (for the refit): the spawns, the reading, the row.</summary>
    private readonly List<(List<MonsterOut> Spawns, int Hp, ResearchRow Row, bool Clear)> _v5LaterHp = new();

    private static readonly string[] V5Domains = { "quests", "monsters", "drops", "discoveries", "npcs", "items", "rules" };

    private void V5Applied(string domain, int n = 1) => _v5Applied[domain] = _v5Applied.GetValueOrDefault(domain) + n;
    private void V5Confirmed(string domain, int n = 1) => _v5Confirmed[domain] = _v5Confirmed.GetValueOrDefault(domain) + n;

    private void V5Note(string domain, string text)
    {
        if (!_v5Notes.TryGetValue(domain, out List<string>? list)) _v5Notes[domain] = list = new List<string>();
        list.Add(text);
    }

    private void V5Conflict(string domain, string text)
    {
        if (!_v5Conflicts.TryGetValue(domain, out List<string>? list)) _v5Conflicts[domain] = list = new List<string>();
        list.Add(text);
    }

    // The shared reward/drop code of the v4 pass reports to the run that calls it.
    private void RunNote(string run, string domain, string text) { if (run == "ru") RuNote(domain, text); else if (run is "v5" or "v6" or "v7") V5Note(domain, text); else V4Note(domain, text); }
    private void RunConflict(string run, string domain, string text) { if (run == "ru") RuConflict(domain, text); else if (run is "v5" or "v6" or "v7") V5Conflict(domain, text); else V4Conflict(domain, text); }
    private void RunConfirmed(string run, string domain) { if (run == "ru") RuConfirmed(domain); else if (run is "v5" or "v6" or "v7") V5Confirmed(domain); else V4Confirmed(domain); }
    private void RunApplied(string run, string domain) { if (run == "ru") RuApplied(domain); else if (run is "v5" or "v6" or "v7") V5Applied(domain); else V4Applied(domain); }

    /// <summary>"igg" (English 0.70 / IGG 2007-2009), "cn" (Chinese 2005-2009) or "later" (2010+ IGG builds, videos, the 2017 wiki).</summary>
    private static string V5Era(ResearchRow row)
    {
        string text = row.Text("game_version") + " | " + row.Text("source_date_or_version");
        if (Regex.IsMatch(text, @"atlantis|march to glory|cretan|new era|live (?:igg )?build|igg live|live wiki|wiki 2017|wiki \(?2017|fandom|\bbbo\b|not in 0\.70|\b20(?:1\d|2\d)\b|\bvideo\b", RegexOptions.IgnoreCase))
            return "later";
        if (Regex.IsMatch(text, @"chinese|航海世纪|woniu|17173|52pk|sina", RegexOptions.IgnoreCase)) return "cn";
        return "igg";
    }

    private static bool V5Trusted(ResearchRow row) => V5Era(row) != "later";

    /// <summary>Runs right after the v4 pass.</summary>
    private void ApplyResearchV5070()
    {
        _v5 = new ResearchV5Tables(Path.Combine(_gameFolder, "research-070", "v5"));
        if (!_v5.Present) { _notes.Add("0.70 research v5 (research-070/v5/*.csv) missing: not applied"); return; }
        foreach (var rows in new[] { _v5.Monsters, _v5.Drops, _v5.Quests, _v5.Rules, _v5.Npcs, _v5.Items, _v5.Discoveries })
            foreach (ResearchRow row in rows)
                _v5Eras[row.Table + " " + V5Era(row)] = _v5Eras.GetValueOrDefault(row.Table + " " + V5Era(row)) + 1;
        ApplyV5Monsters(_v5.Monsters);
        ApplyListDrops(V5DropRows(_v5), "v5", "the Snail / 52pk list");
        ApplyV5Discoveries(_v5);
        ApplyV5Quests(_v5);
        ApplyV5Shops(_v5);
        ApplyV5Items(_v5);
        ApplyV5Rules(_v5);
        foreach (string domain in V5Domains)
            _notes.Add($"0.70 research v5 {domain}: {_v5Applied.GetValueOrDefault(domain)} applied, {_v5Confirmed.GetValueOrDefault(domain)} confirmed, "
                + $"{_v5Conflicts.GetValueOrDefault(domain)?.Count ?? 0} conflict(s), {_v5Notes.GetValueOrDefault(domain)?.Count ?? 0} note(s)");
    }

    private object V5Report() => new
    {
        Tables = _v5?.Merge ?? new SortedDictionary<string, object>(),
        Raw = _v5?.RawCounts,
        Eras = _v5Eras,
        Applied = _v5Applied,
        Confirmed = _v5Confirmed,
        Conflicts = _v5Conflicts,
        Notes = _v5Notes,
        EraHp = _v5EraHp,
        Shops = _v5Shops,
        Items = _v5Items,
        Rules = _v5Rules,
    };

    // ----------------------------------------------------------------- monsters

    /// <summary>
    /// monsters_found_v5. igg/cn rows (Snail land-monster pages, the IGG 2007 walkthrough): level/attack/defence/hit/dodge,
    /// kill EXP and silver are compared and fill only unsourced values of the same level (the v4 rule). Snail captain and raider
    /// grades are sea NPCs the land data has no spawn for (they equal the gaps2 boarding-captain lines: note). Later-era rows
    /// (videos 2014-2016, the 2017 wiki) never change data here: an HP reading of one of our spawns is kept for the refit
    /// (<see cref="RefitMonsterHp070"/>), with its ratio to a documented 0.70 HP where we have one (research070.json WorldV5.EraHp).
    /// </summary>
    private void ApplyV5Monsters(IEnumerable<ResearchRow> monsters)
    {
        var sea = new List<string>();
        var unknown = new SortedSet<string>(StringComparer.Ordinal);
        foreach (ResearchRow row in monsters)
        {
            string name = row.Text("monster_name");
            if (Regex.IsMatch(name, @"\((?:pirate ship|pirate boss|pirate ship captain)", RegexOptions.IgnoreCase) || Regex.IsMatch(name, @"Captain \(|Raider \(|-class ", RegexOptions.IgnoreCase))
            {
                sea.Add(name);
                continue;
            }
            string clean = Regex.Replace(name, @"\s*\((?:tameable variant|instance variant)[^)]*\)\s*$", "", RegexOptions.IgnoreCase).Trim();
            List<MonsterOut> spawns = SpawnsNamed(clean);
            string area = row.Text("area");
            if (spawns.Count > 1 && Regex.IsMatch(area, @"hurricane|cliff valley|ancient grave|giant ship|lizard cave|mine cave", RegexOptions.IgnoreCase))
            {
                var inside = spawns.Where(s => s.Scene / 100 == 16010).ToList();
                if (inside.Count > 0) spawns = inside;
            }
            if (spawns.Count == 0) { unknown.Add(name); continue; }
            MonsterOut m = spawns[0];
            if (!V5Trusted(row)) { V5LaterMonster(row, spawns); continue; }
            if (clean != name) { V5Confirmed("monsters"); continue; } // a tameable twin of a monster we have: stats noted on the wild one
            bool statsSourced = Regex.IsMatch(m.Source, @"level, attack, defence, accuracy, dodge[^;]*|\[(?:high|medium)\][^;]*(?:attack|defence)|Atk/Def/Acc/Dod match", RegexOptions.IgnoreCase);
            int? level = Whole(row.Text("level"));
            bool sameLevel = level == null || level == m.Level;
            var applied = new List<string>();
            var diffs = new List<string>();
            if (level is int lv && lv != m.Level) diffs.Add($"level {m.Level} vs {lv}");
            void Stat(string label, string column, int ours, Action<MonsterOut, int> set)
            {
                if (Whole(row.Text(column)) is not int v || v == ours) return;
                if (statsSourced || !sameLevel) diffs.Add($"{label} {ours} vs {v}");
                else { foreach (MonsterOut s in spawns) set(s, v); applied.Add($"{label} {ours}->{v}"); }
            }
            Stat("attack", "attack", m.Attack, (s, v) => s.Attack = v);
            Stat("defence", "defence", m.Defence, (s, v) => s.Defence = v);
            Stat("hit", "hit", m.Hit, (s, v) => s.Hit = v);
            Stat("dodge", "dodge", m.Dodge, (s, v) => s.Dodge = v);
            if (Whole(row.Text("kill_exp")) is int exp && exp != m.KillExp)
            {
                if (m.Source.Contains("kill EXP: 17173 2005 normal kill EXP of the level", StringComparison.Ordinal) && sameLevel)
                {
                    foreach (MonsterOut s in spawns) s.KillExp = exp;
                    applied.Add($"kill EXP {m.KillExp}->{exp}");
                }
                else diffs.Add($"kill EXP {m.KillExp} vs {exp}");
            }
            if (Whole(row.Text("hp")) is int hp && hp != m.Hp) diffs.Add($"HP {m.Hp} vs {hp}");
            if (applied.Count > 0)
            {
                foreach (MonsterOut s in spawns) s.Source += $"; {_v5Run} {string.Join(", ", applied)}: {Cite(row)}";
                V5Applied("monsters");
            }
            if (diffs.Count > 0)
                V5Conflict("monsters", $"{name}: research {string.Join(", ", diffs)} {Tag(row)} ({Cite(row)}): kept ours ({(statsSourced ? "sourced stats" : "level of the client reading")})");
            else if (applied.Count == 0) V5Confirmed("monsters");
        }
        if (sea.Count > 0)
            V5Note("monsters", $"{sea.Count} sea rows (Snail captain grades 1-18 with HP/attack/defence, raider grades with hull/sail/sailors, the 2017 wiki pirate bosses): the land data has no spawn for them; the captain HP lines equal gaps2_land_monster_hp (boarding captains, already the HP-fit points) and the raider hulls belong to the hand-made sea NPCs (data/game/seanpcs.json, not generated): listed");
        if (unknown.Count > 0)
            V5Note("monsters", $"no monster of that name: {string.Join(", ", unknown)}");
    }

    /// <summary>A later-era row: HP, kill EXP and silver against ours (never applied here).</summary>
    private void V5LaterMonster(ResearchRow row, List<MonsterOut> spawns)
    {
        MonsterOut m = spawns[0];
        string notes = row.Text("notes");
        int? hp = Whole(Regex.Replace(row.Text("hp"), @"[≈~,\s]", ""));
        if (hp is int reading && reading > 0)
        {
            bool estimated = V5HpEstimated(m);
            bool clear = !Regex.IsMatch(notes + " " + row.Text("hp"), @"uncertain|ambiguous|could be|maybe|≈|~|not visible|partly hidden", RegexOptions.IgnoreCase);
            _v5LaterHp.Add((spawns, reading, row, clear));
            _v5EraHp.Add(new
            {
                Monster = m.Name, Level = m.Level, Scene = m.Scene, Ours = m.Hp, OursEstimated = estimated, Later = reading,
                Ratio = Math.Round((double)reading / Math.Max(1, m.Hp), 3), Clear = clear, Era = row.Text("game_version"), Source = Cite(row),
            });
        }
        if (Whole(row.Text("kill_exp")) is int exp && m.KillExp is int ours)
        {
            if (exp == ours) V5Confirmed("monsters");
            else V5Note("monsters", $"{m.Name}: kill EXP {exp} in a later build {Tag(row)} vs ours {ours} ({Cite(row)}): not applied (later era)");
        }
        if (Whole(row.Text("silver_min")) is int silver)
        {
            int max = Whole(row.Text("silver_max")) ?? silver;
            if (silver >= m.Gold && max <= (m.GoldMax ?? m.Gold) + Math.Max(2, m.Gold / 10)) V5Confirmed("monsters");
            else V5Note("monsters", $"{m.Name}: silver {silver}-{max} in a later build vs ours {m.Gold}-{m.GoldMax ?? m.Gold} ({Cite(row)}): not applied");
        }
    }

    /// <summary>True while a spawn's HP is still the generator's fit (no documented value replaced it).</summary>
    private static bool V5HpEstimated(MonsterOut m)
    {
        if (!m.Source.Contains("HP fit", StringComparison.Ordinal)) return false;
        if (m.Source.Contains("factor of the documented Hurricane/Mayan lines", StringComparison.Ordinal))
            return m.Hp == LandHpFit.Family070(m.Attack, m.Defence, m.Tier) || m.Source.Contains("HP refit", StringComparison.Ordinal);
        return !Regex.IsMatch(m.Source, @"HP \d+ (?:and kill EXP \d+ documented|\(was |research )|HP \d+->\d+: research|HP \d+ \[(?:high|medium)\]");
    }

    // ----------------------------------------------------------------- drops

    /// <summary>Snail and 52pk drop lists for the shared list rule (ApplyListDrops): "English [中文]" item cells become
    /// "English (中文)" so the Chinese name resolves; sea rows (captains, raiders) and later-era rows are notes.</summary>
    private IEnumerable<ResearchRow> V5DropRows(ResearchV5Tables w)
    {
        int sea = 0, later = 0;
        var rows = new List<ResearchRow>();
        foreach (ResearchRow row in w.Drops)
        {
            string monster = row.Text("monster_name");
            if (Regex.IsMatch(monster, @"Captain \(|Raider \(|-class ", RegexOptions.IgnoreCase)) { sea++; continue; }
            if (!V5Trusted(row))
            {
                later++;
                continue;
            }
            var cells = JsonSerializer.Deserialize<SortedDictionary<string, string>>(row.Row.GetRawText()) ?? new();
            string item = cells.GetValueOrDefault("item_name_or_key") ?? "";
            item = Regex.Replace(item, @"\s*\[([^\]]*\p{IsCJKUnifiedIdeographs}[^\]]*)\]\s*$", " ($1)");
            item = Regex.Replace(item, @"/[^(/]*(?=\s*\()", "").Trim();
            cells["item_name_or_key"] = item;
            cells["monster_name"] = Regex.Replace(monster, @"\s*\(\p{IsCJKUnifiedIdeographs}[^)]*\)\s*$", "").Trim();
            rows.Add(new ResearchRow(row.Table, row.Index, JsonSerializer.SerializeToElement(cells)));
        }
        if (sea > 0) V5Note("drops", $"{sea} captain/raider spoils rows (blueprints by rank, coins): sea NPC loot is hand-made (seanpcs.json): listed");
        if (later > 0) V5Note("drops", $"{later} later-era rows (2010 videos: Turtle Shell on every kill, 20-21 silver): the 0.70 tables keep their chances (silver equals ours)");
        return rows;
    }

    // ----------------------------------------------------------------- discoveries

    /// <summary>discoveries_found_v5 (17173 2005-2008, 52pk 2008, Snail 2008 with coordinates): the v4 rule. The coordinate
    /// system is checked first against the spots the world/v4 passes already placed (identity if most named pairs lie within
    /// 20); only guessed spots move.</summary>
    private void ApplyV5Discoveries(ResearchV5Tables w)
    {
        var ports = _ports.Where(p => p.Map > 0 && _scenes.ContainsKey(p.Map)).ToList();
        var pairs = new List<float>();
        foreach (ResearchRow row in w.Discoveries)
        {
            Match c = Coordinates.Match(row.Text("coordinates"));
            if (!c.Success) continue;
            float x = float.Parse(c.Groups[1].Value, CultureInfo.InvariantCulture), z = float.Parse(c.Groups[2].Value.Replace(" ", ""), CultureInfo.InvariantCulture);
            foreach (DiscoveryOut d in _discoveries.Where(d => Norm(d.Name) == Norm(row.Text("name")) && !GuessedSpot.IsMatch(d.Source)))
                pairs.Add(MathF.Sqrt((d.X - x) * (d.X - x) + (d.Z - z) * (d.Z - z)));
        }
        int within = pairs.Count(p => p <= 20f);
        bool identity = pairs.Count > 0 && within * 2 >= pairs.Count;
        V5Note("discoveries", $"coordinate check: {within} of {pairs.Count} named pairs within 20 of a spot already placed: {(identity ? "identity (research x, y = our world-map X, Z)" : "not the identity: nothing placed")}");
        if (!identity) return;
        var done = new HashSet<int>();
        foreach (ResearchRow row in w.Discoveries.OrderByDescending(r => r.Confidence == "medium").ThenBy(r => r.Index))
        {
            string name = row.Text("name").Trim();
            var hits = _discoveries.Where(d => Norm(d.Name) == Norm(name)).ToList();
            if (hits.Count == 0) continue;
            Match c = Coordinates.Match(row.Text("coordinates"));
            if (!c.Success) continue;
            float x = float.Parse(c.Groups[1].Value, CultureInfo.InvariantCulture), z = float.Parse(c.Groups[2].Value.Replace(" ", ""), CultureInfo.InvariantCulture);
            PortOut? near = ports.OrderBy(p => (p.X - x) * (p.X - x) + (p.Z - z) * (p.Z - z)).ThenBy(p => p.Place, StringComparer.Ordinal).FirstOrDefault();
            float distance = near == null ? float.MaxValue : MathF.Sqrt((near.X - x) * (near.X - x) + (near.Z - z) * (near.Z - z));
            if (near == null || distance > 600f) { V5Note("discoveries", $"{name}: ({x}, {z}) is {distance:0} from the nearest port: not placed"); continue; }
            foreach (DiscoveryOut d in hits)
            {
                if (!done.Add(d.Id)) continue;
                Match guessed = GuessedSpot.Match(d.Source);
                if (!guessed.Success)
                {
                    float apart = MathF.Sqrt((d.X - x) * (d.X - x) + (d.Z - z) * (d.Z - z));
                    if (apart > 30f) V5Conflict("discoveries", $"{d.Name}: research spot ({x}, {z}) {Tag(row)} is {apart:0} from ours ({d.X}, {d.Z}): kept");
                    else V5Confirmed("discoveries");
                    continue;
                }
                d.Scene = near.Map;
                (d.X, d.Z) = (R2(x), R2(z));
                d.Source = d.Source.Replace(guessed.Value, $"spot ({x}, {z}) on the world map near {near.Place}: {_v5Run} {Cite(row)} (identity)");
                V5Applied("discoveries");
            }
        }
    }

    // ----------------------------------------------------------------- quests

    /// <summary>Source preference among rows of one quest: the Snail guide, then the 17173 mission database, then others.</summary>
    private static int V5SourceRank(ResearchRow row)
    {
        string url = row.Text("source_url");
        if (url.Contains("woniu", StringComparison.Ordinal)) return 3;
        if (url.Contains("/mission/", StringComparison.Ordinal)) return 2;
        return 1;
    }

    private static readonly Regex V5Choice = new(@"\(A\)|\(B\)|\s/\s", RegexOptions.Compiled);

    /// <summary>A v5 quest row as a reward: Chinese skill words (机动 = Maneuver = SKILL_NAVIGATE, 口才/经验 = Eloquence), skill
    /// bundles written in the experience cell, "friendship +N" as amity, "reward: 中文 xN" items by their Chinese name.</summary>
    private V3Reward? V5QuestReward(ResearchRow row, out string? why)
    {
        why = null;
        string silverText = row.Text("silver"), expText = row.Text("experience"), skillText = row.Text("experience_skill");
        if (V5Choice.IsMatch(silverText) || V5Choice.IsMatch(expText)) { why = "a choice between currency bundles (A/B)"; return null; }
        var extra = new SortedDictionary<string, int>(StringComparer.Ordinal);
        int? exp = null;
        string? skill = null;
        if (skillText.Contains("named in experience column", StringComparison.Ordinal) || Regex.IsMatch(expText, @"[A-Za-z]"))
        {
            var bundles = V4SkillBundles(expText);
            foreach ((string s, int v) in bundles)
            {
                if (skill == null) { skill = s; exp = v; }
                else if (s != skill) extra[s] = v;
            }
            if (bundles.Count == 0 && expText.Length > 0) { why = $"EXP '{expText}' names no skill of the server"; }
        }
        else
        {
            exp = Whole(expText);
            skill = Regex.IsMatch(skillText, @"\bSKILL_[A-Z_]+") ? V3Skill(skillText)
                : Regex.IsMatch(skillText, "机动|Maneuver|Voyage", RegexOptions.IgnoreCase) ? "SKILL_NAVIGATE"
                : Regex.IsMatch(skillText, "口才|Eloquence|经验", RegexOptions.IgnoreCase) ? "SKILL_SPEECHCRAFT"
                : Regex.IsMatch(skillText, "海战|Sea ?battle", RegexOptions.IgnoreCase) ? "SKILL_SEABATTLE" : null;
            if (exp != null && skill == null) { why = $"EXP {exp} '{skillText}' names no skill of the server"; exp = null; }
        }
        int? amity = null;
        Match friend = Regex.Match(row.Text("items") + " " + row.Text("notes"), @"friendship \+(\d+)", RegexOptions.IgnoreCase);
        if (friend.Success && int.Parse(friend.Groups[1].Value) is int a && a <= 50) amity = a;
        var items = new List<QuestItemOut>();
        var notes = new List<string>();
        foreach (Match it in Regex.Matches(row.Text("items"), @"reward:\s*([^;,]+?)\s*x\s*(\d+)"))
        {
            string chinese = it.Groups[1].Value.Trim();
            string? key = KeyOfChinese(chinese);
            if (key != null && KnownItem(key)) items.Add(new QuestItemOut { Name = key, Amount = int.Parse(it.Groups[2].Value) });
            else notes.Add($"reward '{chinese}' is no server item");
        }
        int? silver = Whole(silverText), rep = Whole(row.Text("reputation"));
        bool nothingListed = silver == null && exp == null && rep == null && Regex.IsMatch(row.Text("notes"), @"No silver or exp reward is listed", RegexOptions.IgnoreCase);
        if (nothingListed) { silver = 0; exp = 0; }
        return new V3Reward(silver, exp, skill, extra, rep, amity, items, false, notes);
    }

    /// <summary>quests_found_v5 by quest id: igg/cn rows under the v4 reward rule (a guessed quest takes the whole row, a
    /// sourced one only what it lacks, differences are conflicts). The Snail refine table ("no silver or exp reward is listed")
    /// zeroes the 10,000 / 400,000 placeholder of the purify/refine exchanges. Later-era rows: notes.</summary>
    private void ApplyV5Quests(ResearchV5Tables w)
    {
        var byId = _quests.GroupBy(q => q.Id).ToDictionary(g => g.Key, g => g.First());
        foreach (var group in w.Quests.GroupBy(r => r.Text("quest_id")).OrderBy(g => int.TryParse(g.Key, out int v) ? v : int.MaxValue))
        {
            if (!int.TryParse(group.Key, out int id) || !byId.TryGetValue(id, out QuestOut? quest))
            {
                foreach (ResearchRow row in group)
                    V5Note("quests", $"{(group.Key.Length == 0 ? "(no id)" : group.Key)} '{row.Text("quest_name")}' [{V5Era(row)}]: no quest with that id{(V5Trusted(row) ? "" : " (later era)")}: {Regex.Replace(row.Text("notes"), @"\s+", " ")}");
                continue;
            }
            foreach (ResearchRow row in group.OrderByDescending(r => V5Trusted(r)).ThenByDescending(r => V5SourceRank(r)).ThenByDescending(r => V4Rank(r.Confidence)).ThenBy(r => r.Index))
            {
                if (!V5Trusted(row)) { V5Note("quests", $"{id} '{quest.Name}': later-era row ({Cite(row)}): not applied"); continue; }
                V3Reward? r = V5QuestReward(row, out string? why);
                if (r == null) { V5Note("quests", $"{id} '{quest.Name}': {why} ({Cite(row)}): not applied"); continue; }
                if (why != null) V5Note("quests", $"{id} '{quest.Name}': {why}");
                foreach (string n in r.Notes) V5Note("quests", $"{id} '{quest.Name}': {n}");
                if (!V4HasReward(r)) { V5Note("quests", $"{id} '{quest.Name}': no reward the server models in the row ({Cite(row)})"); continue; }
                ApplyV4Reward(quest, r, row, "quests", "matched by id", _v5Run);
            }
        }
    }

    // ----------------------------------------------------------------- NPC shops

    private static readonly Dictionary<string, string[]> V5ShopRoles = new(StringComparer.OrdinalIgnoreCase)
    {
        ["Blacksmith"] = new[] { "Blacksmith", "Weapon Store" }, ["Tailor"] = new[] { "Tailor" }, ["Item Seller"] = new[] { "Items Store" },
        ["Alchemist"] = new[] { "Alchemist" }, ["Shipyard"] = new[] { "Shipyard Boss" },
    };

    /// <summary>
    /// npcs_found_v5: the Snail city pages (vc.woniu.com/2j csgk, (c)2008 [medium]): what each city's blacksmith, tailor,
    /// alchemist, item seller and shipyard sell, in Chinese; and the 35 appraisers. Articles that resolve by their Chinese name to
    /// a server item go to the NPC's shop where its stock is a copy or [low]/[medium]/[estimate] (a hand-made shop is compared
    /// only); "及制作图纸" (and its drawing) and classes of articles are notes. Appraisers: compared by city (listed).
    /// </summary>
    private void ApplyV5Shops(ResearchV5Tables w)
    {
        int appraisers = 0;
        foreach (ResearchRow row in w.Npcs)
        {
            string port = row.Text("port"), role = Regex.Replace(row.Text("role"), @"\s*\(.*$", "").Trim(), stock = row.Text("shop_items");
            if (role.StartsWith("Appraiser", StringComparison.Ordinal)) { appraisers++; continue; }
            string? place = FindPlace(port) ?? FindPlace(port == "Alexandria" ? "Alexander" : port);
            string[]? roles = V5ShopRoles.GetValueOrDefault(role);
            if (place == null || roles == null || stock.Length == 0)
            {
                _v5Shops.Add(new { Port = port, Role = role, Result = place == null ? "no such port" : roles == null ? "no shop role of the server" : "no stock" });
                continue;
            }
            var npcs = _npcs.Where(n => roles.Contains(n.Role) && PlaceOfScene(n.Scene) == place).OrderBy(n => n.Id).ToList();
            if (npcs.Count == 0) { _v5Shops.Add(new { Port = port, Role = role, Result = "no NPC of that role" }); continue; }
            var keys = new List<string>();
            var missing = new List<string>();
            foreach (string raw in Regex.Split(Regex.Replace(stock, "(?:及)?制作图纸(?:图纸)?", ""), @"[、，,；;\s]+"))
            {
                string name = raw.Trim();
                if (name.Length == 0) continue;
                string? key = KeyOfChinese(name);
                if (key == null || !KnownItem(key)) { missing.Add(name); continue; }
                // the item-mall NEW_ series are hand placeholders (the Sewing Kit NEW_010 shares its Chinese name with the real
                // sewing tool IDName00003705): never put one on a shelf (rc10 integrity audit)
                if (key.StartsWith("NEW_", StringComparison.Ordinal)) { missing.Add(name + " (item-mall placeholder)"); continue; }
                if (!keys.Contains(key)) keys.Add(key);
            }
            var added = new List<string>();
            int present = 0;
            foreach (NpcOut npc in npcs)
            {
                string? stockSource = npc.ShopSources?.GetValueOrDefault("Stock");
                bool replaceable = stockSource != null && npc.ShopSources != null && Regex.IsMatch(stockSource, @"copy of|\[(?:low|medium|estimate)\]");
                foreach (string key in keys)
                {
                    npc.Shop ??= new SortedDictionary<int, List<string>>();
                    if (npc.Shop.Values.Any(l => l.Contains(key))) { present++; continue; }
                    if (!replaceable) continue;
                    string? type = V4GoodsType(key);
                    int view = type != null && V4GearTypes.Contains(type) ? 15 : 17;
                    if (!npc.Shop.TryGetValue(view, out List<string>? shelf)) npc.Shop[view] = shelf = new List<string>();
                    shelf.Add(key);
                    added.Add(NameOf(key));
                }
            }
            if (added.Count > 0)
            {
                foreach (NpcOut npc in npcs)
                {
                    npc.ShopSources ??= new Dictionary<string, string>();
                    npc.ShopSources["V5"] = $"added {string.Join(", ", added.Distinct())}: Snail city page {Cite(row)}";
                }
                V5Applied("npcs");
            }
            else if (keys.Count > 0) V5Confirmed("npcs");
            _v5Shops.Add(new { Port = port, Role = role, Resolved = keys.Select(NameOf).ToList(), Added = added.Distinct().ToList(), AlreadyStocked = present, Unresolved = missing });
        }
        if (appraisers > 0)
        {
            int ours = _npcs.Count(n => Regex.IsMatch(n.Name + " " + n.Role, "apprais|authenticat|identif", RegexOptions.IgnoreCase));
            V5Note("npcs", $"{appraisers} Snail appraisers (one per city, some in the tavern) vs {ours} appraiser/authenticator NPCs of ours: the logbook hand-in already goes to tavern keepers and adventurer alliance masters (v4 rules): listed");
        }
    }

    // ----------------------------------------------------------------- items

    /// <summary>items_found_v5: 43 tooltips of the 2017 wiki (later era). Listed only: 17 are later expansions' items (not in
    /// 0.70); the 26 "existed since Alpha" carry 2017 stats, which are not applied (AGENTS.md: later strong early gear never
    /// becomes starting gear; 0.70 values such as Short Gun 7 and Cutlass 4 stay). A low-level weapon of 25+ attack is flagged.</summary>
    private void ApplyV5Items(ResearchV5Tables w)
    {
        foreach (ResearchRow row in w.Items)
        {
            string name = row.Text("english_name");
            string? key = V4ItemKey(name);
            bool ours = key != null && KnownItem(key);
            int? attack = Whole(row.Text("attack"));
            int? level = Whole(Regex.Match(row.Text("need_skill") + " " + row.Text("level"), @"\d+").Value);
            bool strongEarly = attack is >= 25 && level is <= 20;
            string verdict = Regex.IsMatch(row.Text("game_version"), @"not in 0\.70", RegexOptions.IgnoreCase) ? "a later expansion's item: not in 0.70"
                : strongEarly ? "later-era strong early weapon: rejected (AGENTS.md)" : "2017 stats: listed, 0.70 values kept";
            _v5Items.Add(new { Item = name, Key = ours ? key : null, Attack = attack, Level = level, Price = row.Text("price"), Verdict = verdict, Source = Cite(row) });
            V5Note("items", $"{name}{(ours ? $" ({key})" : "")}: {verdict}");
        }
    }

    // ----------------------------------------------------------------- rules

    /// <summary>rules_found_v5: listed with their era (research070.json WorldV5.Rules); none changes a server setting.</summary>
    private void ApplyV5Rules(ResearchV5Tables w)
    {
        foreach (ResearchRow row in w.Rules)
        {
            string era = V5Era(row);
            _v5Rules.Add(new { Topic = row.Text("topic"), Rule = row.Text("rule"), Value = row.Text("value"), Unit = row.Text("unit"), Era = era, Source = Cite(row) });
            V5Note("rules", $"[{era}] {row.Text("topic")}: {Regex.Replace(row.Text("rule"), @"\s+", " ")} = {row.Text("value")} {row.Text("unit")}".TrimEnd());
        }
    }
}
