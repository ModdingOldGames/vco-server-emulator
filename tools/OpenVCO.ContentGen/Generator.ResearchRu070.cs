using System.Globalization;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace OpenVCO.ContentGen;

/// <summary>
/// The Russian 2007 fan forum voyagecenturyonline.ru (IPB, data/game/research-070/ru-forum): "Всё про МОБОВ" (topic 986,
/// Aug-Sep 2007: 21 land mobs with HP/attack/defence/silver/drops, four islands, the Thassos bee quest, Barbarossa II), the
/// Merchant Guild Master lists of Athens/Istanbul/Beirut/Alexandria (topic 1027), the identifier list (topic 95), quest
/// walkthroughs (topics 862, 968, 1510) and rules from the "Морская Академия" sections, plus the site's own monster band list.
/// The RU players of 2007 played on IGG's English servers (Columbus, Magellan, Da Gama, James Cook; poll topic 76), so every row
/// is IGG English 2007 era (AGENTS.md tier 1). Each csv row carries game_version, source_url and post_date; rows cite as
/// "research &lt;table&gt;_ru #&lt;row&gt; (&lt;url&gt;, &lt;date&gt;) [&lt;confidence&gt;]".
/// </summary>
public sealed class ResearchRuTables
{
    public ResearchRuTables(string folder)
    {
        Folder = folder;
        Monsters = Read("monsters_found");
        Drops = Read("drops_found");
        Quests = Read("quests_found");
        Npcs = Read("npcs_found");
        Gathering = Read("gathering_found");
        Rules = Read("rules_found");
        Bands = Read("monster_bands_site");
    }

    public string Folder { get; }
    public bool Present => Monsters.Count > 0;
    public List<ResearchRow> Monsters { get; }
    public List<ResearchRow> Drops { get; }
    public List<ResearchRow> Quests { get; }
    public List<ResearchRow> Npcs { get; }
    public List<ResearchRow> Gathering { get; }
    public List<ResearchRow> Rules { get; }
    public List<ResearchRow> Bands { get; }

    public SortedDictionary<string, int> Counts() => new(StringComparer.Ordinal)
    {
        ["monsters_found_ru"] = Monsters.Count, ["drops_found_ru"] = Drops.Count, ["quests_found_ru"] = Quests.Count, ["npcs_found_ru"] = Npcs.Count,
        ["gathering_found_ru"] = Gathering.Count, ["rules_found_ru"] = Rules.Count, ["monster_bands_site_ru"] = Bands.Count,
    };

    private List<ResearchRow> Read(string stem)
    {
        var rows = new List<ResearchRow>();
        string path = Path.Combine(Folder, stem + ".csv");
        if (!File.Exists(path)) return rows;
        List<List<string>> cells = ResearchWorld070Tables.ReadCsv(File.ReadAllText(path, Encoding.UTF8).TrimStart('﻿'));
        if (cells.Count == 0) return rows;
        List<string> header = cells[0].Select(h => h.Trim()).ToList();
        for (int i = 1; i < cells.Count; i++)
        {
            if (cells[i].Count < 2) continue;
            var row = new SortedDictionary<string, string>(StringComparer.Ordinal);
            for (int c = 0; c < header.Count; c++) row[header[c]] = c < cells[i].Count ? cells[i][c].Trim() : "";
            rows.Add(new ResearchRow(stem + "_ru", rows.Count, JsonSerializer.SerializeToElement(row)));
        }
        return rows;
    }
}

/// <summary>
/// Applies the RU forum rows after the v5 pass (before the quest board audit) under the v3-v5 rules: a guessed value is replaced
/// by a sourced 2007 one, a sourced value is kept and a different forum value is a conflict. Monster HP was counted by players
/// ("small inaccuracies allowed") [medium]; attack/defence come from the author's crude method (max damage dealt vs own attack)
/// [low] and are only compared. Silver ranges replace the [low] interpolated ones and become anchors of the silver-by-level
/// estimate (<see cref="RefitSilverRu070"/>). Counts: summary.json "RU forum 2007 ..."; every conflict and note:
/// research070.json RuForum. docs/content-sources.md "RU forum 2007".
/// </summary>
public sealed partial class Generator
{
    private ResearchRuTables? _ru;
    private readonly SortedDictionary<string, int> _ruApplied = new(StringComparer.Ordinal);
    private readonly SortedDictionary<string, int> _ruConfirmed = new(StringComparer.Ordinal);
    private readonly SortedDictionary<string, List<string>> _ruNotes = new(StringComparer.Ordinal);
    private readonly SortedDictionary<string, List<string>> _ruConflicts = new(StringComparer.Ordinal);
    private readonly List<object> _ruStats = new();
    private readonly List<object> _ruNames = new();
    private readonly List<(int Level, bool Boss, int Min, int Max, string Monster)> _ruSilverAnchors = new();
    private object? _ruSilverFit;

    private static readonly string[] RuDomains = { "monsters", "sea", "drops", "quests", "npcs", "bands" };

    private void RuApplied(string domain, int n = 1) => _ruApplied[domain] = _ruApplied.GetValueOrDefault(domain) + n;
    private void RuConfirmed(string domain, int n = 1) => _ruConfirmed[domain] = _ruConfirmed.GetValueOrDefault(domain) + n;

    private void RuNote(string domain, string text)
    {
        if (!_ruNotes.TryGetValue(domain, out List<string>? list)) _ruNotes[domain] = list = new List<string>();
        list.Add(text);
    }

    private void RuConflict(string domain, string text)
    {
        if (!_ruConflicts.TryGetValue(domain, out List<string>? list)) _ruConflicts[domain] = list = new List<string>();
        list.Add(text);
    }

    /// <summary>Runs right after the v5 pass.</summary>
    private void ApplyResearchRu070()
    {
        _ru = new ResearchRuTables(Path.Combine(_gameFolder, "research-070", "ru-forum"));
        if (!_ru.Present) { _notes.Add("RU forum 2007 research (research-070/ru-forum/*.csv) missing: not applied"); return; }
        ApplyRuMonsters(_ru);
        ApplyRuSea(_ru);
        ApplyListDrops(RuDropRows(_ru), "ru", "the RU forum 2007 list");
        ApplyRuQuests(_ru);
        ApplyRuNpcs(_ru);
        ApplyRuBands(_ru);
        RefitSilverRu070();
        foreach (string domain in RuDomains)
            _notes.Add($"RU forum 2007 {domain}: {_ruApplied.GetValueOrDefault(domain)} applied, {_ruConfirmed.GetValueOrDefault(domain)} confirmed, "
                + $"{_ruConflicts.GetValueOrDefault(domain)?.Count ?? 0} conflict(s), {_ruNotes.GetValueOrDefault(domain)?.Count ?? 0} note(s)");
    }

    private object RuReport() => new
    {
        Tables = _ru?.Counts() ?? new SortedDictionary<string, int>(StringComparer.Ordinal),
        Server = "RU players of 2007 played on IGG's English servers (Columbus, Magellan, Da Gama, James Cook; poll topic 76, 4.4-18.8.2007): IGG English 2007 era. "
            + "No Russian server in 2007; the site's news names Netville publisher for Russia/CIS in early 2008 (topic 1795, not archived).",
        Applied = _ruApplied,
        Confirmed = _ruConfirmed,
        Conflicts = _ruConflicts,
        Notes = _ruNotes,
        Stats = _ruStats,
        Names = _ruNames,
        SilverFit = _ruSilverFit,
        Gathering = _ru?.Gathering.Select(r => new { Place = r.Text("place"), Skill = r.Text("skill"), Resource = r.Text("resource"), Level = r.Text("resource_level"), Time = r.Text("time"), Source = Cite(r) }).ToList(),
        Rules = _ru?.Rules.Select(r => new { Topic = r.Text("topic"), Rule = r.Text("rule"), Value = r.Text("value"), Notes = r.Text("notes"), Source = Cite(r) }).ToList(),
    };

    // ----------------------------------------------------------------- monsters

    private static readonly Regex RuInterpolatedSilver = new(@"silver interpolated between [^;]*?\[low\]", RegexOptions.Compiled);

    /// <summary>
    /// monsters_found_ru: HP replaces only a fitted HP (<see cref="V5HpEstimated"/>), else a difference is a conflict (ours is
    /// the 17173 2005 table [high]); attack/defence are listed beside ours (the forum's method reads them off damage numbers [low]);
    /// silver replaces an interpolated range [low] and is compared with a sourced one (overlapping ranges confirm).
    /// </summary>
    private void ApplyRuMonsters(ResearchRuTables w)
    {
        foreach (ResearchRow row in w.Monsters)
        {
            string name = row.Text("monster_name");
            if (Regex.IsMatch(row.Text("area"), @"^sea\b", RegexOptions.IgnoreCase)) continue; // ApplyRuSea
            List<MonsterOut> spawns = SpawnsNamed(V3MonsterAliases.GetValueOrDefault(name, name));
            if (spawns.Count == 0)
            {
                RuNote("monsters", $"{name}: no spawn of that name ({row.Text("area")}; HP {row.Text("hp")}, attack {row.Text("attack")}, defence {row.Text("defence")}, silver {row.Text("silver_min")}-{row.Text("silver_max")}) ({Cite(row)}): listed");
                continue;
            }
            MonsterOut m = spawns[0];
            var applied = new List<string>();
            var diffs = new List<string>();
            bool confirmed = false;
            if (Whole(row.Text("hp")) is int hp && hp > 0)
            {
                if (V5HpEstimated(m))
                {
                    foreach (MonsterOut s in spawns) { s.Source += $"; HP {hp} (was {s.Hp} [estimate]): RU forum 2007 player count {Cite(row)}"; s.Hp = hp; }
                    applied.Add($"HP {m.Hp}");
                }
                else if (hp == m.Hp) confirmed = true;
                else diffs.Add($"HP {hp} vs ours {m.Hp} ({(hp - m.Hp) * 100.0 / m.Hp:+0;-0}%)");
            }
            int? atk = Whole(row.Text("attack")), def = Whole(row.Text("defence"));
            if (atk != null || def != null)
                _ruStats.Add(new { Monster = name, Level = m.Level, Attack = atk, OurAttack = m.Attack, Defence = def, OurDefence = m.Defence, Note = "forum method (max hit/damage arithmetic) [low]: compared only", Source = Cite(row) });
            if (Whole(row.Text("silver_min")) is int min && min > 0)
            {
                int max = Whole(row.Text("silver_max")) ?? min;
                int ourMax = m.GoldMax ?? m.Gold;
                Match old = RuInterpolatedSilver.Match(m.Source);
                if (old.Success && row.Confidence != "low")
                {
                    foreach (MonsterOut s in spawns)
                    {
                        s.Source = s.Source.Replace(old.Value, $"silver {min}-{max}: RU forum 2007 observed range {Cite(row)} (was {s.Gold}-{s.GoldMax ?? s.Gold}, interpolated by level [low])");
                        s.Gold = min;
                        s.GoldMax = max > min ? max : null;
                    }
                    applied.Add($"silver {m.Gold}-{ourMax}->{min}-{max}");
                    _ruSilverAnchors.Add((m.Level, m.Tier == 2, min, max, name));
                }
                else if (min <= ourMax && max >= m.Gold) confirmed = true;
                else diffs.Add($"silver {min}-{max} vs ours {m.Gold}-{ourMax}");
            }
            if (row.Text("aggressive") is { Length: > 0 } aggr && (aggr == "true") != m.Aggressive)
                RuNote("monsters", $"{name}: forum calls it {(aggr == "true" ? "aggressive" : "passive")}, ours is {(m.Aggressive ? "aggressive" : "passive")} ({Cite(row)}): kept");
            if (applied.Count > 0) RuApplied("monsters");
            if (diffs.Count > 0)
                RuConflict("monsters", $"{name} (level {m.Level}): RU forum {string.Join(", ", diffs)} {Tag(row)} ({Cite(row)}): kept ours (sourced: {RuOurSource(m)})");
            else if (applied.Count == 0 && confirmed) RuConfirmed("monsters");
        }
    }

    private static string RuOurSource(MonsterOut m)
    {
        Match hp = Regex.Match(m.Source, @"HP \d+ and kill EXP \d+ documented[^;]*?research (\S+ #\d+)");
        return hp.Success ? $"HP {hp.Groups[1].Value} 17173 2005 table" : "see Source";
    }

    // ----------------------------------------------------------------- sea

    /// <summary>The pirate bosses are hand-made (data/game/seacombat.json): the forum's ship numbers are compared, the boarding
    /// stats of the captain are listed.</summary>
    private void ApplyRuSea(ResearchRuTables w)
    {
        JsonElement? sea = File.Exists(Path.Combine(_gameFolder, "seacombat.json")) ? ReadJson("seacombat.json") : null;
        foreach (ResearchRow row in w.Monsters.Where(r => Regex.IsMatch(r.Text("area"), @"^sea\b", RegexOptions.IgnoreCase)))
        {
            string name = row.Text("monster_name");
            JsonElement? hit = null;
            if (sea is JsonElement root)
                foreach (JsonElement list in root.EnumerateObject().Select(p => p.Value).Where(v => v.ValueKind == JsonValueKind.Array))
                    foreach (JsonElement e in list.EnumerateArray())
                        if (e.ValueKind == JsonValueKind.Object && e.TryGetProperty("Name", out JsonElement n) && n.GetString() == name) hit ??= e;
            if (hit is not JsonElement npc) { RuNote("sea", $"{name}: no sea NPC of that name in seacombat.json ({Cite(row)})"); continue; }
            string notes = row.Text("notes");
            var checks = new List<string>();
            var diffs = new List<string>();
            void Compare(string label, string pattern, string property)
            {
                Match v = Regex.Match(notes, pattern);
                if (!v.Success || !npc.TryGetProperty(property, out JsonElement ours) || ours.ValueKind != JsonValueKind.Number) return;
                int theirs = int.Parse(v.Groups[1].Value, CultureInfo.InvariantCulture);
                if (theirs == ours.GetInt32()) checks.Add($"{label} {theirs}"); else diffs.Add($"{label} {theirs} vs {ours.GetInt32()}");
            }
            Compare("sailors", @"sailors (\d+)", "Sailors");
            Compare("hull", @"hull (\d+)", "Hull");
            Compare("sail", @"sail (\d+)", "Sail");
            if (Whole(row.Text("respawn_seconds")) is int respawn && npc.TryGetProperty("RespawnSeconds", out JsonElement r) && r.ValueKind == JsonValueKind.Number)
            {
                if (r.GetInt32() == respawn) checks.Add($"respawn {respawn} s"); else diffs.Add($"respawn {respawn} vs {r.GetInt32()}");
            }
            Match spot = Regex.Match(row.Text("area"), @"\((-?\d+(?:\.\d+)?),\s*(-?\d+(?:\.\d+)?)\)");
            if (spot.Success && npc.TryGetProperty("Points", out JsonElement points) && points.GetArrayLength() > 0)
            {
                float x = float.Parse(spot.Groups[1].Value, CultureInfo.InvariantCulture), z = float.Parse(spot.Groups[2].Value, CultureInfo.InvariantCulture);
                JsonElement p = points[0];
                float d = MathF.Sqrt(MathF.Pow(p[0].GetSingle() - x, 2) + MathF.Pow(p[1].GetSingle() - z, 2));
                if (d <= 15f) checks.Add($"spot within {d:0} of ({x}, {z})"); else diffs.Add($"spot ({x}, {z}) is {d:0} from ours");
            }
            if (diffs.Count > 0) RuConflict("sea", $"{name}: {string.Join(", ", diffs)} ({Cite(row)}): seacombat.json is hand-made, kept");
            else RuConfirmed("sea");
            RuNote("sea", $"{name}: {string.Join(", ", checks)} match seacombat.json; captain HP {row.Text("hp")}, attack {row.Text("attack")}, defence {row.Text("defence")}, hit {row.Text("hit")}, dodge {row.Text("dodge")}, grapple 230 listed (boarding stats are not in seacombat.json) ({Cite(row)})");
        }
    }

    // ----------------------------------------------------------------- drops

    /// <summary>Drop rows for the shared list rule (ApplyListDrops): treasure map pieces ("very small chance", no rate known) and
    /// sea boss loot are notes; everything else goes through the v4/v5 rule (guessed tables become own tables with [low] chances,
    /// a sourced table gets missing items and keeps the rest).</summary>
    private IEnumerable<ResearchRow> RuDropRows(ResearchRuTables w)
    {
        var maps = new SortedSet<string>(StringComparer.Ordinal);
        foreach (ResearchRow row in w.Drops)
        {
            string item = row.Text("item_name_or_key");
            if (Regex.IsMatch(item, @"treasure map piece", RegexOptions.IgnoreCase)) { maps.Add($"{row.Text("monster_name")}: {item}"); continue; }
            if (row.Confidence == "low") { RuNote("drops", $"{row.Text("monster_name")}: '{item}' {Tag(row)} ({Cite(row)}): listed"); continue; }
            yield return row;
        }
        if (maps.Count > 0)
            RuNote("drops", $"{maps.Count} treasure map piece drops ({string.Join("; ", maps)}): the forum calls them very rare and gives no rate; not added (AGENTS.md: no drop rate above the sources)");
    }

    // ----------------------------------------------------------------- quests

    private V3Reward RuQuestReward(ResearchRow row)
    {
        var extra = new SortedDictionary<string, int>(StringComparer.Ordinal);
        foreach (Match x in Regex.Matches(row.Text("extra_experience"), @"(SKILL_[A-Z_]+)\s*=\s*(\d+)"))
            extra[x.Groups[1].Value] = int.Parse(x.Groups[2].Value, CultureInfo.InvariantCulture);
        int? exp = Whole(row.Text("experience"));
        string? skill = exp is > 0 ? V3Skill(row.Text("experience_skill")) : null;
        if (exp is > 0 && skill == null) exp = null;
        (List<QuestItemOut> items, bool choice, List<string> notes) = V3Items(row.Text("items"));
        return new V3Reward(Whole(row.Text("silver")), exp, skill, extra, Whole(row.Text("reputation")), Whole(row.Text("amity")), items, choice, notes);
    }

    /// <summary>
    /// quests_found_ru by quest id (the csv maps the forum's 2007 English names to the 0.70 task.ini ids by the city list order
    /// and meaning). A sourced quest whose reward the forum lists under another quest of the same giver is an order-match shift of
    /// the earlier source (Istanbul 72605-72609 and Alexandria 73201 took a neighbour's 17173/StrategyWiki line): the forum's own
    /// line replaces it. Otherwise the v4 reward rule (guessed: the whole row; sourced: compared, a difference is a conflict).
    /// </summary>
    private void ApplyRuQuests(ResearchRuTables w)
    {
        var byId = _quests.GroupBy(q => q.Id).ToDictionary(g => g.Key, g => g.First());
        foreach (ResearchRow row in w.Quests)
        {
            string name = row.Text("quest_name"), giver = row.Text("giver");
            V3Reward r = RuQuestReward(row);
            string summary = $"silver {r.Silver:N0}, {r.Experience:N0} {r.Skill ?? "EXP"}, reputation {r.Reputation}";
            if (Whole(row.Text("quest_id")) is not int id || !byId.TryGetValue(id, out QuestOut? quest))
            {
                RuNote("quests", $"'{name}' ({giver}){(row.Text("quest_id").Length > 0 ? $" id {row.Text("quest_id")}" : "")}: no such quest in quests.json; forum reward {summary}, items '{row.Text("items")}' ({Cite(row)}): listed");
                continue;
            }
            if (Norm(Regex.Replace(quest.Name, @"\s*\(\d+/\d+\)$", "")) != Norm(name)) _ruNames.Add(new { Id = id, Forum = name, Ours = quest.Name, Giver = giver });
            foreach (string n in r.Notes) RuNote("quests", $"{id} '{quest.Name}': {n}");
            int rs = r.Silver ?? 0, re = r.Experience ?? 0, rr = r.Reputation ?? 0;
            bool differs = quest.Gold != rs || quest.Experience != re || quest.Reputation != rr;
            ResearchRow? neighbour = differs && ExistingRewardTag(quest.Source) != null && quest.Gold + quest.Experience > 0
                ? w.Quests.FirstOrDefault(o => o.Text("giver") == giver && o.Text("quest_id") != row.Text("quest_id")
                    && (Whole(o.Text("silver")) ?? 0) == quest.Gold && (Whole(o.Text("experience")) ?? 0) == quest.Experience && (Whole(o.Text("reputation")) ?? 0) == quest.Reputation)
                : null;
            if (neighbour != null)
            {
                string was = $"silver {quest.Gold}, {quest.Experience} {quest.Skill ?? "EXP"}, reputation {quest.Reputation}, amity {quest.Amity}{(quest.RewardItems is { Count: > 0 } ri ? ", items " + string.Join("/", ri.Select(i => NameOf(i.Name))) : "")}";
                quest.Gold = rs;
                quest.Experience = re;
                quest.Skill = re > 0 ? r.Skill ?? quest.Skill : null;
                quest.Reputation = rr;
                quest.Amity = r.Amity ?? 0;
                quest.RewardItems = r.Items.Count > 0 ? r.Items : null;
                quest.RewardChoice = r.Choice ? true : null;
                quest.Source += $"; rewards ru (corrected to silver {rs}, {re} {quest.Skill ?? "EXP"}, reputation {rr}, amity {quest.Amity}: the earlier order match had put the line of '{neighbour.Text("quest_name")}' ({neighbour.Text("quest_id")}) here, was {was}): {Cite(row)} matched by name and city order";
                RuApplied("quests");
                RuNote("quests", $"{id} '{quest.Name}' = forum '{name}': order-match shift corrected (ours was the forum's '{neighbour.Text("quest_name")}' line: {was})");
                continue;
            }
            ApplyV4Reward(quest, r, row, "quests", "matched by name and city order (RU forum)", "ru");
        }
    }

    // ----------------------------------------------------------------- NPCs, bands

    /// <summary>npcs_found_ru: the 2007 identifier list and island NPCs, compared by name with npcs.json (listed, never placed: the
    /// coordinates are scene-local or the island entrance).</summary>
    private void ApplyRuNpcs(ResearchRuTables w)
    {
        var missing = new List<string>();
        foreach (ResearchRow row in w.Npcs)
        {
            string name = row.Text("npc_name");
            if (name.Length == 0) continue;
            if (_npcs.Any(n => Norm(n.Name) == Norm(name) || Norm(n.Name).Contains(Norm(name), StringComparison.Ordinal))) RuConfirmed("npcs");
            else missing.Add($"{name} ({row.Text("port")}, {row.Text("role")})");
        }
        if (missing.Count > 0) RuNote("npcs", $"{missing.Count} forum NPCs with no npcs.json NPC of that name: {string.Join("; ", missing)}");
    }

    /// <summary>monster_bands_site_ru (the site's 0-10 band list): names checked against the spawns (listed).</summary>
    private void ApplyRuBands(ResearchRuTables w)
    {
        var missing = new List<string>();
        foreach (ResearchRow row in w.Bands)
        {
            string name = Regex.Replace(row.Text("monster_name"), @"\s*\(.*$", "").Trim();
            if (SpawnsNamed(V3MonsterAliases.GetValueOrDefault(name, name)).Count > 0 || (name.EndsWith("s", StringComparison.Ordinal) && SpawnsNamed(name[..^1]).Count > 0)) RuConfirmed("bands");
            else missing.Add($"{name} (band {row.Text("level_band")}, {row.Text("area")})");
        }
        if (missing.Count > 0) RuNote("bands", $"{missing.Count} site names with no spawn of that name (spelling or not spawned): {string.Join("; ", missing)}");
    }

    // ----------------------------------------------------------------- silver by level

    /// <summary>
    /// The silver-by-level estimate: the spawns still on "silver interpolated between Sina levels A and B [low]" are interpolated
    /// again over the Sina 2005 levels plus the levels the RU forum now documents (median of the applied ranges per level and rank).
    /// The Sina 2005 levels stay; a level with a forum anchor uses it directly. Still [low].
    /// </summary>
    private void RefitSilverRu070()
    {
        var anchors = _ruSilverAnchors.GroupBy(a => (a.Level, a.Boss)).ToDictionary(g => g.Key, g => (Min: MedianInt(g.Select(a => a.Min)), Max: MedianInt(g.Select(a => a.Max)), Monsters: g.Select(a => a.Monster).Distinct().ToList()));
        (int Min, int Max)? At(int level, bool boss)
        {
            if (anchors.TryGetValue((level, boss), out var a)) return (a.Min, a.Max);
            if (SinaSilverByLevel.TryGetValue(level, out var s)) return boss ? (s.BossMin, s.BossMax) : (s.Min, s.Max);
            return null;
        }
        var levels = SinaSilverByLevel.Keys.Concat(anchors.Keys.Select(k => k.Level)).Distinct().OrderBy(l => l).ToList();
        int changed = 0, kept = 0;
        var moves = new List<object>();
        foreach (MonsterOut m in _monsters)
        {
            Match old = Regex.Match(m.Source, @"silver interpolated between Sina levels (\d+) and (\d+) \[low\]");
            if (!old.Success) continue;
            bool boss = m.Tier == 2;
            int level = m.Level;
            (int Min, int Max)? exact = anchors.ContainsKey((level, boss)) ? At(level, boss) : null;
            int below = levels.Where(l => l < level && At(l, boss) != null).DefaultIfEmpty(-1).Max();
            int above = levels.Where(l => l > level && At(l, boss) != null).DefaultIfEmpty(-1).Min();
            if (exact == null && (below < 0 || above < 0 || (below == int.Parse(old.Groups[1].Value) && above == int.Parse(old.Groups[2].Value)))) { kept++; continue; }
            int min, max;
            string text;
            if (exact is { } e) { (min, max) = e; text = $"silver of level {level}: RU forum 2007 anchor (median of {string.Join(", ", anchors[(level, boss)].Monsters)}) [low]"; }
            else
            {
                var lo = At(below, boss)!.Value;
                var hi = At(above, boss)!.Value;
                float t = (level - below) / (float)(above - below);
                min = (int)MathF.Round(lo.Min + (hi.Min - lo.Min) * t);
                max = (int)MathF.Round(lo.Max + (hi.Max - lo.Max) * t);
                string Src(int l) => anchors.ContainsKey((l, boss)) ? $"{l} (RU forum 2007)" : $"{l} (Sina 2005)";
                text = $"silver interpolated between levels {Src(below)} and {Src(above)} [low]";
            }
            if (min == m.Gold && max == (m.GoldMax ?? m.Gold) && text == old.Value) { kept++; continue; }
            moves.Add(new { m.Name, m.Level, Boss = boss, Was = $"{m.Gold}-{m.GoldMax ?? m.Gold}", Now = $"{min}-{max}" });
            m.Source = m.Source.Replace(old.Value, $"{text} (was {m.Gold}-{m.GoldMax ?? m.Gold} between Sina levels {old.Groups[1].Value} and {old.Groups[2].Value})");
            m.Gold = min;
            m.GoldMax = max > min ? max : null;
            changed++;
        }
        var distinct = moves.GroupBy(o => JsonSerializer.Serialize(o)).Select(g => g.First()).ToList();
        _ruSilverFit = new
        {
            Anchors = anchors.OrderBy(a => a.Key.Level).ThenBy(a => a.Key.Boss).Select(a => new { a.Key.Level, a.Key.Boss, Silver = $"{a.Value.Min}-{a.Value.Max}", a.Value.Monsters }).ToList(),
            SinaLevels = SinaSilverByLevel.Keys.ToList(),
            SpawnsChanged = changed, SpawnsKept = kept, Changes = distinct,
        };
        _notes.Add($"RU forum 2007 silver fit: {anchors.Count} level anchors ({string.Join(", ", anchors.OrderBy(a => a.Key.Level).Select(a => $"{a.Key.Level}{(a.Key.Boss ? " boss" : "")} {a.Value.Min}-{a.Value.Max}"))}), {changed} interpolated spawns re-estimated, {kept} kept");
    }
}
