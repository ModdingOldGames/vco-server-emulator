using System.Globalization;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace OpenVCO.ContentGen;

/// <summary>
/// The fourth 0.70 research run (data/game/research-070/v4, report_v4.md): the Wayback copies of IGG's English sites
/// 2007-2011 (vc.igg.com news and guide pages, the official forum's archiver view). Confidence (report_v4.md): IGG English
/// 2008-2009 = high, IGG 2007 = medium, 2010-2011 forum guides = low. Rows load as <see cref="ResearchRow"/>s of the tables
/// "quests_found_v4", "story_chain_rewards_v4", ... so <see cref="ResearchRow.Cite"/> works as for the other research tables.
/// discoveries_tid16264.csv (x, z, name + source; 1,096 spots of forum tid 16264) is read only to check the coordinate system.
/// </summary>
public sealed class ResearchV4Tables
{
    public ResearchV4Tables(string folder)
    {
        Folder = folder;
        Quests = Rows("quests_found_v4");
        Chains = Rows("story_chain_rewards_v4");
        Discoveries = Rows("discoveries_found_v4");
        Drops = Rows("drops_found_v4");
        Monsters = Rows("monsters_found_v4");
        Items = Rows("items_found_v4");
        Npcs = Rows("npcs_found_v4");
        Rules = Rows("rules_found_v4");
        string spots = Path.Combine(folder, "discoveries_tid16264.csv");
        if (!File.Exists(spots)) return;
        foreach (List<string> parts in ResearchWorld070Tables.ReadCsv(File.ReadAllText(spots, Encoding.UTF8).TrimStart('\uFEFF')).Skip(1))
        {
            if (parts.Count >= 3 && float.TryParse(parts[0], NumberStyles.Float, CultureInfo.InvariantCulture, out float x)
                && float.TryParse(parts[1], NumberStyles.Float, CultureInfo.InvariantCulture, out float z))
                RawSpots.Add((x, z, parts[2].Trim()));
        }
    }

    public string Folder { get; }
    public bool Present => Quests.Count > 0 || Discoveries.Count > 0;
    public List<ResearchRow> Quests { get; }
    public List<ResearchRow> Chains { get; }
    public List<ResearchRow> Discoveries { get; }
    public List<ResearchRow> Drops { get; }
    public List<ResearchRow> Monsters { get; }
    public List<ResearchRow> Items { get; }
    public List<ResearchRow> Npcs { get; }
    public List<ResearchRow> Rules { get; }
    public List<(float X, float Z, string Name)> RawSpots { get; } = new();

    private List<ResearchRow> Rows(string table)
    {
        string path = Path.Combine(Folder, table + ".csv");
        var rows = new List<ResearchRow>();
        if (!File.Exists(path)) return rows;
        List<List<string>> cells = ResearchWorld070Tables.ReadCsv(File.ReadAllText(path, Encoding.UTF8).TrimStart('﻿'));
        if (cells.Count == 0) return rows;
        List<string> header = cells[0].Select(h => Regex.Replace(h.Trim(), @"\(.*$", "")).ToList();
        for (int i = 1; i < cells.Count; i++)
        {
            if (cells[i].Count < 2) continue;
            var row = new SortedDictionary<string, string>(StringComparer.Ordinal);
            for (int c = 0; c < header.Count; c++) row[header[c]] = c < cells[i].Count ? cells[i][c] : "";
            rows.Add(new ResearchRow(table, rows.Count, JsonSerializer.SerializeToElement(row)));
        }
        return rows;
    }
}

/// <summary>
/// Applies the v4 research (ResearchV4Tables) after the v3 pass, with its rules plus one: a value tagged [low]/[estimate] is
/// replaced; a sourced value is kept and a differing v4 value becomes a conflict, except that a v4 row of confidence high (IGG
/// English 2008-2009) replaces a [medium]/[low] research value (the old value goes to the Source and a note). Missing parts of a
/// sourced record are filled. Item lists the quests really ask for ("rewards" that are costs: 1.14 purify/refine, 1.15 and
/// Tortue jewellery exchanges, colony payments) are checked against the quest's Fee / Requires / Bring objective ("costs").
/// Counts, conflicts and notes: summary.json notes "0.70 research v4 ..." and research070.json WorldV4. docs/content-sources.md
/// "0.70 research v4".
/// </summary>
public sealed partial class Generator
{
    private ResearchV4Tables? _v4;
    private readonly SortedDictionary<string, int> _v4Applied = new(StringComparer.Ordinal);
    private readonly SortedDictionary<string, int> _v4Confirmed = new(StringComparer.Ordinal);
    private readonly SortedDictionary<string, List<string>> _v4Notes = new(StringComparer.Ordinal);
    private readonly SortedDictionary<string, List<string>> _v4Conflicts = new(StringComparer.Ordinal);
    private readonly List<object> _v4Rules = new();
    private readonly List<object> _v4Chains = new();
    private readonly List<object> _v4Shops = new();
    private object? _v4Transform;

    private static readonly string[] V4Domains = { "quests", "costs", "chains", "discoveries", "drops", "monsters", "items", "npcs", "rules" };

    private void V4Applied(string domain, int n = 1) => _v4Applied[domain] = _v4Applied.GetValueOrDefault(domain) + n;
    private void V4Confirmed(string domain, int n = 1) => _v4Confirmed[domain] = _v4Confirmed.GetValueOrDefault(domain) + n;

    private void V4Note(string domain, string text)
    {
        if (!_v4Notes.TryGetValue(domain, out List<string>? list)) _v4Notes[domain] = list = new List<string>();
        list.Add(text);
    }

    private void V4Conflict(string domain, string text)
    {
        if (!_v4Conflicts.TryGetValue(domain, out List<string>? list)) _v4Conflicts[domain] = list = new List<string>();
        list.Add(text);
    }

    private static int V4Rank(string? confidence) => confidence switch { "high" => 3, "medium" => 2, "low" => 1, _ => 0 };

    /// <summary>Runs right after the v3 pass (before the quest board audit): everything but the item texts.</summary>
    private void ApplyResearchV4070()
    {
        _v4 = new ResearchV4Tables(Path.Combine(_gameFolder, "research-070", "v4"));
        if (!_v4.Present) { _notes.Add("0.70 research v4 (research-070/v4/*_v4.csv) missing: not applied"); return; }
        ApplyV4Monsters(_v4);
        ApplyV4Drops(_v4);
        ApplyV4Discoveries(_v4);
        ApplyV4Quests(_v4);
        ApplyV4BuildingFinds(_v4);
        ApplyV4Chains(_v4);
        ApplyV4Shops(_v4);
        ApplyV4Rules(_v4);
    }

    /// <summary>Runs after the item research (which rewrites the article sources and stats): item texts, the purified-gear
    /// repair rule, then the summary notes of every domain.</summary>
    private void ApplyResearchV4070Items()
    {
        if (_v4 == null || !_v4.Present) return;
        ApplyV4Items(_v4);
        ApplyV4UnrepairableRule(_v4);
        foreach (string domain in V4Domains)
            _notes.Add($"0.70 research v4 {domain}: {_v4Applied.GetValueOrDefault(domain)} applied, {_v4Confirmed.GetValueOrDefault(domain)} confirmed, "
                + $"{_v4Conflicts.GetValueOrDefault(domain)?.Count ?? 0} conflict(s), {_v4Notes.GetValueOrDefault(domain)?.Count ?? 0} note(s)");
    }

    private object V4Report() => new
    {
        Tables = _v4 == null ? new Dictionary<string, int>() : new Dictionary<string, int>
        {
            ["quests_found_v4"] = _v4.Quests.Count, ["story_chain_rewards_v4"] = _v4.Chains.Count, ["discoveries_found_v4"] = _v4.Discoveries.Count,
            ["drops_found_v4"] = _v4.Drops.Count, ["monsters_found_v4"] = _v4.Monsters.Count, ["items_found_v4"] = _v4.Items.Count,
            ["npcs_found_v4"] = _v4.Npcs.Count, ["rules_found_v4"] = _v4.Rules.Count, ["discoveries_tid16264"] = _v4.RawSpots.Count,
        },
        DiscoveryTransform = _v4Transform,
        Applied = _v4Applied,
        Confirmed = _v4Confirmed,
        Conflicts = _v4Conflicts,
        Notes = _v4Notes,
        Chains = _v4Chains,
        Shops = _v4Shops,
        Rules = _v4Rules,
    };

    // ----------------------------------------------------------------- monsters

    /// <summary>
    /// monsters_found_v4: the 2010 IGG forum Monsters Guide (instance stats, [low]), IGG's 2007 Hurricane strategy (boss
    /// behaviour), the T-Rex weekly respawn and the "Lv0-10 monsters never attack first" rule. A stat is replaced only where ours
    /// is unsourced ([server]/[estimate]) and the row describes the same level: a row for another level (the 2010 guide lists
    /// later versions of the Rain Forest and Hurricane monsters) would put one level's stats on another's HP and kill EXP, so it
    /// stays a note. Levels are never moved (they drive the HP fit and the kill EXP).
    /// </summary>
    private void ApplyV4Monsters(ResearchV4Tables w)
    {
        foreach (ResearchRow row in w.Monsters)
        {
            string name = row.Text("monster_name");
            if (name.StartsWith("ALL Lv0-10", StringComparison.OrdinalIgnoreCase)) { ApplyV4PassiveRule(row); continue; }
            List<MonsterOut> spawns = SpawnsNamed(name);
            if (spawns.Count == 0) { V4Note("monsters", $"{name} ({row.Text("area")}): no monster of that name ({Cite(row)})"); continue; }
            MonsterOut m = spawns[0];
            string notes = Regex.Replace(row.Text("notes"), @"\s+", " ");
            if (name == "Hydra")
            {
                V4Note("monsters", $"Hydra: research lists the old Hydra (HP {row.Text("hp")}, attack {row.Text("attack")}, defence {row.Text("defence")}; 'stats have been raised, new stats unknown') {Tag(row)}: ours kept (HP {m.Hp}, attack {m.Attack})");
                continue;
            }
            bool statsSourced = Regex.IsMatch(m.Source, @"level, attack, defence, accuracy, dodge[^;]*|\[(?:high|medium)\][^;]*(?:attack|defence)", RegexOptions.IgnoreCase);
            int? level = Whole(row.Text("level"));
            bool sameLevel = level == null || level == m.Level;
            var applied = new List<string>();
            var diffs = new List<string>();
            var variant = new List<string>();
            if (level is int lv && lv != m.Level) diffs.Add($"level {m.Level} vs {lv}");
            void Stat(string label, string column, int ours, Action<MonsterOut, int> set)
            {
                if (Whole(row.Text(column)) is not int v || v == ours) return;
                if (statsSourced) diffs.Add($"{label} {ours} vs {v}");
                else if (!sameLevel) variant.Add($"{label} {v}");
                else { foreach (MonsterOut s in spawns) set(s, v); applied.Add($"{label} {ours}->{v}"); }
            }
            Stat("attack", "attack", m.Attack, (s, v) => s.Attack = v);
            Stat("defence", "defence", m.Defence, (s, v) => s.Defence = v);
            Stat("hit", "hit", m.Hit, (s, v) => s.Hit = v);
            Stat("dodge", "dodge", m.Dodge, (s, v) => s.Dodge = v);
            if (Whole(row.Text("respawn_seconds")) is int respawn && spawns.Any(s => s.RespawnSeconds != respawn))
            {
                foreach (MonsterOut s in spawns) { s.RespawnSeconds = respawn; s.RespawnMaxSeconds = null; }
                applied.Add($"respawn {m.RespawnSeconds?.ToString() ?? "default"} s -> {respawn} s (once a week)");
            }
            if (notes.Contains("Does not drop coin", StringComparison.OrdinalIgnoreCase) && spawns.Any(s => s.Gold != 0 || s.GoldMax != null))
            {
                foreach (MonsterOut s in spawns) { s.Gold = 0; s.GoldMax = null; }
                applied.Add($"silver {m.Gold}->0 (no coin: a Merchant Alliance quest monster)");
            }
            string aggressive = row.Text("aggressive").ToLowerInvariant();
            if (aggressive is "yes" or "no" && spawns.Any(s => s.Aggressive != (aggressive == "yes")))
                diffs.Add($"aggressive {m.Aggressive} vs {aggressive}");
            if (applied.Count > 0)
            {
                foreach (MonsterOut s in spawns) s.Source += $"; v4 {string.Join(", ", applied)}: {Cite(row)}";
                V4Applied("monsters");
            }
            if (variant.Count > 0)
                V4Note("monsters", $"{name}: research stats {string.Join(", ", variant)} are for level {level}, ours is level {m.Level} {Tag(row)}: not applied (another version of the monster)");
            if (diffs.Count > 0)
                V4Conflict("monsters", $"{name}: research {string.Join(", ", diffs)} {Tag(row)} ({Cite(row)}): kept ours ({(statsSourced ? "sourced stats" : "level from the client floor reading, which the HP fit and kill EXP follow")})");
            else if (applied.Count == 0 && variant.Count == 0) V4Confirmed("monsters");
            string behaviour = V4BossBehaviour(name, notes);
            if (behaviour.Length > 0) V4Note("monsters", behaviour);
        }
    }

    /// <summary>IGG's 2007 Hurricane strategy against the boss rules of research070.json Bosses.</summary>
    private string V4BossBehaviour(string name, string notes)
    {
        R070Boss? boss = _r070Bosses.FirstOrDefault(b => Norm(b.Name) == Norm(name));
        if (!notes.StartsWith("behaviour", StringComparison.Ordinal) && !notes.Contains("IGG suggests", StringComparison.Ordinal)) return "";
        if (boss == null) return $"{name}: '{notes}' (no boss rule of that name)";
        string verdict = boss.Key switch
        {
            "hurricane-2f" when boss.SummonEverySeconds == 30 && boss.SummonBelowPercent is >= 60 and <= 67 && boss.SummonCount >= 8
                => $"confirms the boss rule (summons {boss.SummonCount} every {boss.SummonEverySeconds} s below {boss.SummonBelowPercent} %)",
            "hurricane-4f" when boss.SummonOnDeath && boss.DefenceLoss > 0
                => $"confirms the boss rule (skeleton form on death, armour break -{boss.DefenceLoss} defence for {boss.DefenceLossSeconds} s)",
            "hurricane-1f" => "the crazy (enraged) state below an HP threshold and the 'Rowan Blow' stun have no boss-rule setting: listed",
            "hurricane-3f" => "advice only (no rule)",
            _ => "differs from the boss rule: kept",
        };
        return $"{name} ({boss.Key}): '{notes}': {verdict}";
    }

    /// <summary>"Level 0 - 10 Monsters will not initiate an attack": every land spawn of level 10 or less is checked.</summary>
    private void ApplyV4PassiveRule(ResearchRow row)
    {
        var low = _monsters.Where(m => m.Level <= 10).ToList();
        var aggressive = low.Where(m => m.Aggressive).ToList();
        V4Confirmed("monsters");
        foreach (var group in aggressive.GroupBy(m => m.Name).OrderBy(g => g.Key, StringComparer.Ordinal))
        {
            MonsterOut m = group.First();
            bool sourced = Regex.IsMatch(m.Source, @"aggression '[^']*bosses aggressive|\[(?:high|medium)\][^;]*aggress", RegexOptions.IgnoreCase);
            V4Conflict("monsters", $"{m.Name} (level {m.Level}, {group.Count()} spawn(s)) is aggressive: research rule 'Lv0-10 monsters never attack first' {Tag(row)} ({Cite(row)}) "
                + (sourced ? "vs the sourced flag (StrategyWiki 'passive (bosses aggressive)' [medium]: the level-10 quest bosses attack): kept" : "kept (no lower-confidence flag to replace)"));
        }
        V4Note("monsters", $"Lv0-10 passive rule: {low.Count - aggressive.Count} of {low.Count} land spawns of level 0-10 are already passive; {aggressive.Count} aggressive (quest bosses, listed as conflicts)");
    }

    // ----------------------------------------------------------------- drops

    /// <summary>2010 Monsters Guide spellings of namelist items.</summary>
    private static readonly Dictionary<string, string> V4ItemAliases = new(StringComparer.OrdinalIgnoreCase)
    {
        ["Crab Pincers"] = "Crab Pincer", ["Spines"] = "Spine", ["Pilrose Antler"] = "Pilose Antler", ["Rare Young Pilrose Antler"] = "Rare Young Pilose Antler",
        ["Key to the Pyramid"] = "Key of the Pyramid", ["Bat Teeth"] = "Bat Tooth", ["Ossessian Skull"] = "Ossesian Skull",
        ["passport to Goree Island Dungeon"] = "Goree Island Dungeon Passport", ["passport to Congo forest"] = "Congo Jungle Passport",
        ["Goree Island Dungeon licence"] = "Goree Island Dungeon Passport", ["Congo Forest licence"] = "Congo Jungle Passport",
        ["Cannon shells"] = "Cannon Balls", ["Polearm Golum Fragments"] = "Polearm Golum Fragment", ["Scimitar Golum Fragments"] = "Scimitar Golum Fragment",
        ["Swordsman Golum Fragments"] = "Swordsman Golum Fragment", ["Golum Knight Fragments"] = "Golum Knight Fragment",
    };

    /// <summary>A v4 item cell ("Bee Sting (L7 prey, rare)", "Low-level Healing Potion x1") as an item key (namelist), or null.</summary>
    private string? V4ItemKey(string raw)
    {
        string text = Regex.Replace(raw, @"\s*\((?![^)]*\p{IsCJKUnifiedIdeographs})[^)]*\)", "").Trim();
        text = Regex.Replace(text, @"\s+L\d+$", "").Trim().Trim('"', '“', '”').Trim();
        if (text.Length == 0) return null;
        string alias = V4ItemAliases.GetValueOrDefault(text, text);
        if (V3ItemKey(alias) is { } key && KnownItem(key)) return key;
        if (alias.Contains("'s ") && V3ItemKey(alias.Replace("'s ", " ")) is { } plain && KnownItem(plain)) return plain;
        // Server-only articles the journal pass registered (Trade Voucher propDJ3102, ...): by catalogue name, singular too.
        _v4GoodsByName ??= _goods.Keys.GroupBy(k => Norm(NameOf(k))).ToDictionary(g => g.Key, g => g.OrderBy(k => k, StringComparer.Ordinal).First());
        string n = Norm(alias);
        return _v4GoodsByName.GetValueOrDefault(n) ?? (n.EndsWith("s") ? _v4GoodsByName.GetValueOrDefault(n[..^1]) : null) ?? V3ItemKey(alias);
    }

    private Dictionary<string, string>? _v4GoodsByName;

    /// <summary>The 2010 IGG Monsters Guide lists (no chances), as the v3 Snail lists: a monster on a guessed table (model keyword
    /// or level tier) gets its own table from the list, chances [low] (the world-pass rule); a sourced table gets the listed items
    /// it lacks ([low] chances) and its unlisted items stay (conflict note).</summary>
    private void ApplyV4Drops(ResearchV4Tables w) => ApplyListDrops(w.Drops, "v4", "the 2010 guide list");

    /// <summary>Drop lists without chances (v4 2010 IGG guide, v5 Snail/52pk lists): see ApplyV4Drops.</summary>
    private void ApplyListDrops(IEnumerable<ResearchRow> rows, string run, string listName)
    {
        foreach (var group in rows.GroupBy(r => r.Text("monster_name")))
        {
            string monster = group.Key;
            ResearchRow first = group.First();
            List<MonsterOut> spawns = SpawnsNamed(V3MonsterAliases.GetValueOrDefault(monster, monster));
            if (spawns.Count == 0) { RunNote(run, "drops", $"{monster}: no such monster ({Cite(first)})"); continue; }
            bool boss = spawns.Any(s => s.Tier == 2 || s.Boss != null);
            var listed = new List<(string Key, ResearchRow Row)>();
            var missing = new List<string>();
            foreach (ResearchRow row in group)
            {
                string item = row.Text("item_name_or_key");
                if (Regex.IsMatch(item, @"^(?:coin|map pieces?|lvl \d+ non-pirate jewels|special weapon skill manuals)", RegexOptions.IgnoreCase)) { missing.Add($"'{item}' (a class, not one item)"); continue; }
                string? key = V4ItemKey(item);
                if (key == null) { missing.Add($"'{item}'"); continue; }
                bool equipment = EquipmentWords.IsMatch(NameOf(key)) && !Regex.IsMatch(NameOf(key), "(fang|tooth|teeth|claw|horn|tusk)$", RegexOptions.IgnoreCase);
                if (!KnownItem(key) && equipment) { missing.Add($"'{item}' ({key}, equipment the server does not know)"); continue; }
                if (!KnownItem(key)) EnsureItem(key, 190101, 15 + 12 * Math.Max(0, spawns[0].Level / 10), "Material", 11, Math.Max(1, spawns[0].Level / 20 + 1),
                    $"monster drop ({Cite(row)}); photo of Hide [low]; price 15+12*L [low]");
                if (!listed.Any(l => l.Key == key)) listed.Add((key, row));
            }
            if (missing.Count > 0) RunNote(run, "drops", $"{monster}: {string.Join(", ", missing)} not applied (no namelist item / not one item)");
            if (listed.Count == 0) continue;
            string? TableOf(MonsterOut s) => s.Loot ?? (_lootByModel.TryGetValue(s.Model, out string? t) ? t : null);
            bool Guessed(string? table) => table == null || table.StartsWith("model", StringComparison.Ordinal);
            foreach (string? table in spawns.Select(TableOf).Distinct().ToList())
            {
                if (Guessed(table))
                {
                    string own = "research:" + spawns[0].Name;
                    var drops = new List<LootOut>();
                    foreach ((string key, _) in listed) drops.Add(new LootOut { Item = key, ChancePercent = WorldChance(key, drops.Count, boss) });
                    _lootTables[own] = drops;
                    foreach (MonsterOut s in spawns.Where(s => TableOf(s) == table))
                    {
                        s.Loot = own;
                        s.Source += $"; drops {string.Join(", ", listed.Select(l => NameOf(l.Key)))}: {run} {Cite(first)} (chances [low]); was {(table ?? "the level tier table")} [low]";
                    }
                    RunApplied(run, "drops");
                    continue;
                }
                if (!_lootTables.TryGetValue(table!, out List<LootOut>? list)) _lootTables[table!] = list = new List<LootOut>();
                var added = new List<string>();
                foreach ((string key, ResearchRow row) in listed)
                {
                    if (list.Any(d => d.Item == key)) continue;
                    int chance = WorldChance(key, list.Count, boss);
                    list.Add(new LootOut { Item = key, ChancePercent = chance });
                    added.Add($"{NameOf(key)} {chance}% [low]");
                }
                var unlisted = list.Where(d => listed.All(l => l.Key != d.Item)).Select(d => NameOf(d.Item)).ToList();
                if (unlisted.Count > 0) RunConflict(run, "drops", $"{monster} ({table}): {string.Join(", ", unlisted)} not in {listName} ({Cite(first)}): kept (other source)");
                if (added.Count == 0) { RunConfirmed(run, "drops"); continue; }
                foreach (MonsterOut s in spawns.Where(s => TableOf(s) == table))
                    s.Source += $"; drops added {string.Join(", ", added)}: {run} {Cite(first)}";
                RunApplied(run, "drops");
            }
        }
    }

    // ----------------------------------------------------------------- discoveries

    /// <summary>A spot the generator or the v3 pass still guesses (no coordinates).</summary>
    private static readonly Regex GuessedSpot = new(@"spot near [^(;]+ \((?:region band \d+ for grade \d+|IGG birth place .*?no coordinates)\) \[low\]", RegexOptions.Compiled);

    /// <summary>
    /// discoveries_found_v4: coordinates of 486 discoveries from forum tid 16264 (2007-2010). The coordinate system is the one the
    /// 17173 spots of the world pass use (the in-game X/Z readout = our world-map X/Z): checked on the raw list of the same thread
    /// against every discovery the world pass already placed (offset and spread go to research070.json WorldV4.DiscoveryTransform),
    /// so the transform is the identity and the scene is the nearest port's world map (ApplyWorld070Discoveries, at most 600 away).
    /// Only guessed spots move; a research spot of the world pass stays (a difference over 30 is a conflict). Fuzzy name matches
    /// (spelling variants of the source) are applied when the source name and ours are close (similarity 0.75 or more on letters
    /// and digits), else noted.
    /// </summary>
    private void ApplyV4Discoveries(ResearchV4Tables w)
    {
        _v4Transform = V4DiscoveryTransform(w);
        var ports = _ports.Where(p => p.Map > 0 && _scenes.ContainsKey(p.Map)).ToList();
        var done = new Dictionary<int, (int Row, float X, float Z)>();
        int gradeDiffers = 0;
        foreach (ResearchRow row in w.Discoveries)
        {
            if (row.Text("category").StartsWith("building", StringComparison.Ordinal)) continue; // ApplyV4BuildingFinds
            string name = row.Text("name").Trim();
            string notes = row.Text("notes");
            Match fuzzy = Regex.Match(notes, @"match fuzzy");
            string sourceName = Regex.Match(notes, @"source name '([^']*)'").Groups[1].Value;
            if (fuzzy.Success)
            {
                double best = sourceName.Split('=').Select(s => V4Similarity(s, name)).DefaultIfEmpty(0).Max();
                if (best < 0.75) { V4Note("discoveries", $"{name}: fuzzy match of the source name '{sourceName}' (similarity {best:0.00}) not clear: not applied"); continue; }
            }
            var hits = _discoveries.Where(d => Norm(d.Name) == Norm(name)).ToList();
            if (hits.Count == 0) { V4Note("discoveries", $"{name}: no discovery of that name"); continue; }
            Match c = Coordinates.Match(row.Text("coordinates"));
            if (!c.Success) { V4Note("discoveries", $"{name}: no coordinates"); continue; }
            float x = float.Parse(c.Groups[1].Value, CultureInfo.InvariantCulture), z = float.Parse(c.Groups[2].Value.Replace(" ", ""), CultureInfo.InvariantCulture);
            PortOut? near = ports.OrderBy(p => (p.X - x) * (p.X - x) + (p.Z - z) * (p.Z - z)).ThenBy(p => p.Place, StringComparer.Ordinal).FirstOrDefault();
            float distance = near == null ? float.MaxValue : MathF.Sqrt((near.X - x) * (near.X - x) + (near.Z - z) * (near.Z - z));
            if (near == null || distance > 600f) { V4Note("discoveries", $"{name}: ({x}, {z}) is {distance:0} from the nearest port: not placed"); continue; }
            Match grade = Regex.Match(row.Text("grade"), @"(\d+)");
            foreach (DiscoveryOut d in hits)
            {
                if (done.TryGetValue(d.Id, out var firstSpot))
                {
                    float apart = MathF.Sqrt((firstSpot.X - x) * (firstSpot.X - x) + (firstSpot.Z - z) * (firstSpot.Z - z));
                    if (apart > 30f) V4Note("discoveries", $"{d.Name}: second research spot ({x}, {z}) row #{row.Index} ignored (first row #{firstSpot.Row})");
                    continue;
                }
                done[d.Id] = (row.Index, x, z);
                if (grade.Success && int.Parse(grade.Groups[1].Value) != d.Grade) gradeDiffers++;
                Match guessed = GuessedSpot.Match(d.Source);
                string how = fuzzy.Success ? $" (source name '{sourceName}')" : "";
                if (!guessed.Success)
                {
                    float apart = MathF.Sqrt((d.X - x) * (d.X - x) + (d.Z - z) * (d.Z - z));
                    if (apart > 30f) V4Conflict("discoveries", $"{d.Name}: research spot ({x}, {z}) {Tag(row)} is {apart:0} from ours ({d.X}, {d.Z}, a research spot of the world pass): kept");
                    else V4Confirmed("discoveries");
                    continue;
                }
                d.Scene = near.Map;
                (d.X, d.Z) = (R2(x), R2(z));
                d.Source = d.Source.Replace(guessed.Value, $"spot ({x}, {z}) on the world map near {near.Place}{how}: v4 {Cite(row)} (IGG coordinates = 17173 system, identity)");
                V4Applied("discoveries");
            }
        }
        if (gradeDiffers > 0) V4Conflict("discoveries", $"{gradeDiffers} research grade(s) differ from finding_*.ini (client grade kept)");
    }

    /// <summary>Raw tid 16264 spots against the discoveries the world pass placed from 17173 (same name): mean offset and spread.</summary>
    private object V4DiscoveryTransform(ResearchV4Tables w)
    {
        var placed = _discoveries.Where(d => d.Source.Contains("research discoveries_found #", StringComparison.Ordinal) || Regex.IsMatch(d.Source, @"spot \(-?\d"))
            .GroupBy(d => Norm(d.Name)).ToDictionary(g => g.Key, g => g.First());
        var pairs = new List<(float Dx, float Dz)>();
        foreach ((float x, float z, string name) in w.RawSpots)
            if (placed.TryGetValue(Norm(name), out DiscoveryOut? d)) pairs.Add((d.X - x, d.Z - z));
        var close = pairs.Where(p => MathF.Sqrt(p.Dx * p.Dx + p.Dz * p.Dz) <= 20f).ToList();
        double mx = close.Count == 0 ? 0 : close.Average(p => p.Dx), mz = close.Count == 0 ? 0 : close.Average(p => p.Dz);
        string verdict = close.Count >= pairs.Count / 2 && Math.Abs(mx) < 2 && Math.Abs(mz) < 2
            ? "identity: research (x, z) = our world-map (X, Z); scene = the nearest port's world map"
            : "not the identity: check before applying";
        _notes.Add($"0.70 research v4 discoveries: coordinate check {pairs.Count} named pairs, {close.Count} within 20 (mean offset {mx:0.00}, {mz:0.00}): {verdict}");
        return new { Pairs = pairs.Count, Within20 = close.Count, MeanOffsetX = Math.Round(mx, 2), MeanOffsetZ = Math.Round(mz, 2), Verdict = verdict };
    }

    /// <summary>1 - Levenshtein distance / longer length, on lower-case letters and digits.</summary>
    private static double V4Similarity(string a, string b)
    {
        string x = Regex.Replace(a.ToLowerInvariant(), "[^a-z0-9]", ""), y = Regex.Replace(b.ToLowerInvariant(), "[^a-z0-9]", "");
        if (x.Length == 0 || y.Length == 0) return 0;
        var prev = new int[y.Length + 1];
        var cur = new int[y.Length + 1];
        for (int j = 0; j <= y.Length; j++) prev[j] = j;
        for (int i = 1; i <= x.Length; i++)
        {
            cur[0] = i;
            for (int j = 1; j <= y.Length; j++)
                cur[j] = Math.Min(Math.Min(cur[j - 1] + 1, prev[j] + 1), prev[j - 1] + (x[i - 1] == y[j - 1] ? 0 : 1));
            (prev, cur) = (cur, prev);
        }
        return 1.0 - (double)prev[y.Length] / Math.Max(x.Length, y.Length);
    }

    // ----------------------------------------------------------------- quests

    /// <summary>The confidence tag of the research that set a quest's rewards; null = guessed ([low]/[estimate] or a server
    /// formula), "high" for the client's own NewTask rewards.</summary>
    private static readonly Regex RewardCiteTag = new(@"rewards (?:confirmed by |(?:v\d |ru )?\([^;]*?\): )research \S+ #\d+ \(.*?\) \[(high|medium|low)\]", RegexOptions.Compiled);

    private static string? ExistingRewardTag(string source)
    {
        MatchCollection cites = RewardCiteTag.Matches(source);
        if (cites.Count > 0) return cites[^1].Groups[1].Value;
        if (source.Contains("matched by alliance/city/order [medium]: rewards '", StringComparison.Ordinal)) return "medium";
        if (source.Contains("rewards [high]", StringComparison.Ordinal)) return "high";
        return SourcedRewards.IsMatch(source) ? "medium" : null;
    }

    private static readonly (string Pattern, string Skill)[] V4SkillWords =
    {
        ("eloquence", "SKILL_SPEECHCRAFT"), ("voyage", "SKILL_NAVIGATE"), ("navigation", "SKILL_NAVIGATE"), ("sea ?battle", "SKILL_SEABATTLE"),
        ("bare ?hand(?:ed)?", "SKILL_HAND"), ("forging", "SKILL_FOUNDRY"), ("planting", "SKILL_PLANTING"), ("alchemy", "SKILL_ALCHEMY"),
        ("ship-?building", "SKILL_SHIPBUILDING"),
    };

    private static string? V4SkillOf(string word)
    {
        foreach ((string pattern, string skill) in V4SkillWords)
            if (Regex.IsMatch(word, "^" + pattern + "$", RegexOptions.IgnoreCase)) return skill;
        return null;
    }

    /// <summary>Skill bundles written out ("Eloquence 50000, Sea Battle 100000", "+ bare hand exp 80000").</summary>
    private static List<(string Skill, int Value)> V4SkillBundles(string text)
    {
        var list = new List<(string, int)>();
        foreach (Match m in Regex.Matches(text, @"(eloquence|voyage|sea ?battle|bare ?hand(?:ed)?)\s*(?:exp(?:erience)?\s*)?\+?\s*(\d[\d,]*)", RegexOptions.IgnoreCase))
            if (V4SkillOf(m.Groups[1].Value) is { } skill && Whole(m.Groups[2].Value) is int v) list.Add((skill, v));
        return list;
    }

    /// <summary>Amity gains in a notes cell ("also amity with Spain +6", "Amity +5 Kingdom of Greece"): the first gain up to
    /// 50 is the quest's amity, the rest notes (one amity per quest).</summary>
    private static (int? Amity, List<string> Notes) V4Amity(string text)
    {
        int? amity = null;
        var notes = new List<string>();
        foreach (Match m in Regex.Matches(text, @"amity(?: with)?\s*([A-Za-z ]*?)\s*([+-])(\d+)", RegexOptions.IgnoreCase))
        {
            int v = int.Parse(m.Groups[3].Value) * (m.Groups[2].Value == "-" ? -1 : 1);
            if (v > 0 && v <= 50 && amity == null) amity = v;
            else notes.Add($"amity {m.Groups[1].Value.Trim()} {m.Groups[2].Value}{m.Groups[3].Value} not modelled (one amity per quest, gains up to 50)");
        }
        return (amity, notes);
    }

    /// <summary>The items cell: "X x1; Y", "choose-one: A | B" (items, or currency bundles: then the row is a choice the
    /// quest system cannot express), "choose by sex: A | B" (a choice set; the sex rule is not modelled), "(costs ...)" (a cost:
    /// <see cref="ApplyV4Costs"/>), titles, buffs and random prizes (not modelled).</summary>
    private (List<QuestItemOut> Items, bool Choice, bool CurrencyChoice, List<string> Notes) V4Items(string cell)
    {
        var items = new List<QuestItemOut>();
        var notes = new List<string>();
        string text = Regex.Replace(cell, @"\s*\(costs [^)]*\)", "").Trim();
        Match choose = Regex.Match(text, @"^choose(?:-one| by sex| one)[^:]*:\s*(.+)$", RegexOptions.IgnoreCase);
        if (choose.Success)
        {
            var options = choose.Groups[1].Value.Split('|').Select(o => Regex.Replace(o.Trim(), @"^[A-E]\)\s*", "")).ToList();
            if (options.Any(o => Regex.IsMatch(o, @"\b(silver|exp|reputation)\b", RegexOptions.IgnoreCase)))
                return (items, false, true, new List<string> { $"'{cell}' is a choice between currency bundles (RewardChoice chooses items only)" });
            var keys = options.Select(o => (Name: o, Key: V4ItemKey(o))).ToList();
            if (keys.Count > 1 && keys.All(k => k.Key != null && KnownItem(k.Key)))
            {
                foreach (var k in keys) items.Add(new QuestItemOut { Name = k.Key!, Amount = 1 });
                if (Regex.IsMatch(cell, "by sex", RegexOptions.IgnoreCase)) notes.Add("choice by sex: offered as a free choice (the sex rule is not modelled)");
                return (items, true, false, notes);
            }
            notes.Add($"choice '{cell}': {string.Join(", ", keys.Where(k => k.Key == null || !KnownItem(k.Key)).Select(k => k.Name))} not a server item");
            return (items, false, false, notes);
        }
        foreach (string raw in text.Split(';'))
        {
            string part = raw.Trim();
            if (part.Length == 0) continue;
            if (Regex.IsMatch(part, @"^(?:title|buff)\b", RegexOptions.IgnoreCase)) { notes.Add($"'{part}' not modelled"); continue; }
            if (Regex.IsMatch(part, @"^(?:random|a costume set)\b", RegexOptions.IgnoreCase)) { notes.Add($"'{part}' (a random or class-dependent prize) not modelled"); continue; }
            Match counted = Regex.Match(part, @"^(.*?)(?:\s*x\s*(\d+))?(?:\s*\([^)]*\))?$");
            string name = counted.Groups[1].Value.Trim();
            int amount = counted.Groups[2].Success ? int.Parse(counted.Groups[2].Value) : 1;
            string? key = V4ItemKey(name);
            if (key == null || !KnownItem(key)) { notes.Add($"'{part}' not a server item"); continue; }
            items.Add(new QuestItemOut { Name = key, Amount = amount });
        }
        return (items, false, false, notes);
    }

    private V3Reward V4QuestReward(ResearchRow row, out bool currencyChoice)
    {
        var notes = new List<string>();
        string skillText = row.Text("experience_skill");
        string topLevel = Regex.Replace(skillText, @"\([^)]*\)", " ");
        int? exp = Whole(row.Text("experience"));
        var extra = new SortedDictionary<string, int>(StringComparer.Ordinal);
        var tokens = Regex.Matches(topLevel, @"\bSKILL_[A-Z_]+|\bPROFESSION\b").Select(m => ResearchSkills.GetValueOrDefault(m.Value, m.Value)).Select(s => V4SkillKeys.GetValueOrDefault(s, s)).Distinct().ToList();
        string? skill = tokens.FirstOrDefault();
        foreach (string s in tokens.Skip(1)) if (exp is int each) extra[s] = each;
        var bundles = V4SkillBundles(topLevel).Concat(Regex.Matches(skillText, @"\(\+([^)]*)\)").SelectMany(m => V4SkillBundles(m.Groups[1].Value))).ToList();
        if (skill == null && exp != null && skillText.Length > 0)
        {
            Match word = Regex.Match(skillText, @"\(([A-Za-z -]+)\)\s*$");
            skill = word.Success ? V4SkillOf(word.Groups[1].Value.Trim()) : null;
            if (skill == null)
            {
                notes.Add($"EXP {exp} '{skillText}' names no skill of the server");
                exp = null;
            }
        }
        foreach ((string s, int v) in bundles)
        {
            if (skill == null && exp == null) { skill = s; exp = v; continue; }
            if (s != skill) extra[s] = v;
        }
        (int? amity, List<string> amityNotes) = V4Amity(row.Text("notes"));
        notes.AddRange(amityNotes);
        (List<QuestItemOut> items, bool choice, bool currency, List<string> itemNotes) = V4Items(row.Text("items"));
        notes.AddRange(itemNotes);
        currencyChoice = currency;
        return new V3Reward(Whole(row.Text("silver")), exp, skill, extra, Whole(row.Text("reputation")), amity, items, choice, notes);
    }

    private static bool V4HasReward(V3Reward r) => r.Silver != null || r.Experience != null || r.Reputation != null || r.Items.Count > 0 || r.Extra.Count > 0;

    private static int V4Chain(int id) => id >= 1_000_000 ? id / 10000 : id;

    /// <summary>quests_found_v4 by quest id, highest confidence first: rewards under the override rules; costs checked.</summary>
    private void ApplyV4Quests(ResearchV4Tables w)
    {
        foreach (var group in w.Quests.GroupBy(r => r.Text("quest_id")).OrderBy(g => int.TryParse(g.Key, out int v) ? v : int.MaxValue))
        {
            if (!int.TryParse(group.Key, out int id) || _quests.FirstOrDefault(q => q.Id == id) is not { } quest)
            {
                V4Note("quests", $"{group.Key} '{group.First().Text("quest_name")}': no quest with that id");
                continue;
            }
            foreach (ResearchRow row in group.OrderByDescending(r => V4Rank(r.Confidence)).ThenBy(r => r.Index))
            {
                if (Norm(Regex.Replace(quest.Name, @"\s*\(\d+/\d+\)$", "")) != Norm(Regex.Replace(row.Text("quest_name"), @"\s*\(\d+/\d+\)$", "")))
                    V4Note("quests", $"{id}: research name '{row.Text("quest_name")}' vs '{quest.Name}' (matched by id)");
                ApplyV4Costs(quest, row);
                V3Reward r = V4QuestReward(row, out bool currency);
                foreach (string n in r.Notes) V4Note("quests", $"{id} '{quest.Name}': {n}");
                if (currency) continue;
                if (!V4HasReward(r))
                {
                    string none = row.Text("notes");
                    if (Regex.IsMatch(none, @"quest bonus: None", RegexOptions.IgnoreCase) && quest.Gold == 0 && quest.Experience == 0 && quest.Reputation == 0)
                    {
                        V4Confirmed("quests");
                        if (GuessedRewardsV3.IsMatch(quest.Source)) quest.Source = GuessedRewardsV3.Replace(quest.Source, _ => $"no rewards (quest bonus: None) confirmed by {Cite(row)}", 1);
                    }
                    else V4Note("quests", $"{id} '{quest.Name}': no reward the server models in the row ({Cite(row)}): not applied");
                    continue;
                }
                if (quest.Category == "Story" && V4PaidElsewhere(quest, r) is { } elsewhere)
                {
                    V4Note("quests", $"{id} '{quest.Name}': the whole-quest reward (silver {r.Silver}, reputation {r.Reputation}) is already paid on {elsewhere.Id} '{elsewhere.Name}' (v3): not applied twice");
                    continue;
                }
                ApplyV4Reward(quest, r, row, "quests", $"matched by id");
            }
        }
    }

    /// <summary>Another step of the same story chain that already pays these rewards (the v3 sheet put a whole-quest reward on the
    /// chain's first id).</summary>
    private QuestOut? V4PaidElsewhere(QuestOut quest, V3Reward r)
        => _quests.FirstOrDefault(q => q.Id != quest.Id && q.Category == "Story" && V4Chain(q.Id) == V4Chain(quest.Id) && ExistingRewardTag(q.Source) != null
            && (r.Silver ?? 0) == q.Gold && (r.Reputation ?? 0) == q.Reputation && (r.Silver ?? 0) + (r.Reputation ?? 0) > 0);

    /// <summary>Puts one v4 reward on a quest; returns the change list ("" when nothing changed).</summary>
    private string ApplyV4Reward(QuestOut quest, V3Reward r, ResearchRow row, string domain, string how, string run = "v4")
    {
        string? tag = ExistingRewardTag(quest.Source);
        bool guessed = tag == null;
        bool overrides = guessed || (row.Confidence == "high" && V4Rank(tag) < 3);
        string cite = Cite(row);
        var changes = new List<string>();
        var diffs = new List<string>();
        var olds = new List<string>();
        int? silver = r.Silver, exp = r.Experience, rep = r.Reputation, amity = r.Amity;
        if (silver is >= V3SilverTypo) { RunNote(run, domain, $"{quest.Id} '{quest.Name}': research silver {silver:N0} read as a typo (guard {V3SilverTypo:N0}): kept {quest.Gold:N0}"); silver = null; }
        if (rep is < 0) { RunNote(run, domain, $"{quest.Id} '{quest.Name}': research reputation {rep} (a loss) is not modelled: kept {quest.Reputation}"); rep = null; }
        if (guessed)
        {
            // The row lists the whole reward: what it does not list is not paid.
            silver ??= 0;
            rep ??= 0;
            amity ??= 0;
            exp ??= 0;
        }
        void Field(string label, int? research, int ours, Action<int> set)
        {
            if (research is not int v || v == ours) return;
            if (overrides || ours == 0)
            {
                set(v);
                changes.Add($"{label} {ours}->{v}");
                if (!guessed && ours != 0) olds.Add($"{label} {ours}");
            }
            else diffs.Add($"{label} {v} vs {ours}");
        }
        Field("silver", silver, quest.Gold, v => quest.Gold = v);
        bool expFilled = false;
        if (exp is int e && (e != quest.Experience || (e > 0 && r.Skill != null && r.Skill != quest.Skill)))
        {
            if (overrides || quest.Experience == 0)
            {
                changes.Add(e == 0 ? $"EXP {quest.Experience} {quest.Skill}->0" : $"EXP {quest.Experience} {quest.Skill}->{e} {r.Skill ?? quest.Skill}");
                if (!guessed && quest.Experience != 0) olds.Add($"EXP {quest.Experience} {quest.Skill}");
                quest.Experience = e;
                if (e == 0) quest.Skill = null;
                else if (r.Skill != null) quest.Skill = r.Skill;
                expFilled = true;
            }
            else diffs.Add($"EXP {e} {r.Skill} vs {quest.Experience} {quest.Skill}");
        }
        var wanted = new SortedDictionary<string, int>(r.Extra.Where(x => x.Key != quest.Skill).ToDictionary(x => x.Key, x => x.Value), StringComparer.Ordinal);
        if (guessed)
        {
            bool same = (quest.SkillRewards?.Count ?? 0) == wanted.Count && wanted.All(x => quest.SkillRewards!.TryGetValue(x.Key, out int v) && v == x.Value);
            if (!same)
            {
                quest.SkillRewards = wanted.Count == 0 ? null : wanted;
                changes.Add(wanted.Count == 0 ? "skill rewards removed" : string.Join(", ", wanted.Select(x => $"{x.Key} +{x.Value}")));
            }
        }
        else
            foreach ((string s, int v) in wanted)
            {
                int? old = quest.SkillRewards != null && quest.SkillRewards.TryGetValue(s, out int o) ? o : null;
                if (old == v) continue;
                if (old == null || overrides || expFilled)
                {
                    quest.SkillRewards ??= new SortedDictionary<string, int>(StringComparer.Ordinal);
                    quest.SkillRewards[s] = v;
                    changes.Add($"{s} {(old?.ToString() ?? "0")}->{v}");
                    if (old != null) olds.Add($"{s} {old}");
                }
                else diffs.Add($"{s} {v} vs {old}");
            }
        Field("reputation", rep, quest.Reputation, v => quest.Reputation = v);
        Field("amity", amity, quest.Amity, v => quest.Amity = v);
        if (r.Items.Count > 0)
        {
            var old = quest.RewardItems ?? new List<QuestItemOut>();
            bool same = old.Count == r.Items.Count && old.All(o => r.Items.Any(n => n.Name == o.Name && n.Amount == o.Amount));
            string Show(IEnumerable<QuestItemOut> list) => string.Join(", ", list.Select(i => $"{NameOf(i.Name)} x{i.Amount}"));
            if (!same && (old.Count == 0 || overrides))
            {
                if (old.Count > 0) olds.Add("items " + Show(old));
                quest.RewardItems = r.Items;
                quest.RewardChoice = r.Choice ? true : null;
                changes.Add((r.Choice ? "choose one of " : "items ") + Show(r.Items));
            }
            else if (!same) diffs.Add($"items {Show(r.Items)} vs {Show(old)}");
        }
        if (diffs.Count > 0) RunConflict(run, domain, $"{quest.Id} '{quest.Name}': research {string.Join("; ", diffs)} {Tag(row)} ({cite}): kept the [{tag}] values");
        if (changes.Count == 0)
        {
            if (diffs.Count == 0) RunConfirmed(run, domain);
            if (guessed)
                quest.Source = GuessedRewardsV3.IsMatch(quest.Source) ? GuessedRewardsV3.Replace(quest.Source, _ => $"rewards confirmed by {cite}", 1) : quest.Source + $"; rewards confirmed by {cite}";
            return "";
        }
        string text = $"rewards {run} ({string.Join(", ", changes)}): {cite} {how}";
        if (olds.Count > 0)
        {
            text = $"{run} [high] over [{tag}] (was {string.Join(", ", olds)}): " + text;
            RunNote(run, domain, $"{quest.Id} '{quest.Name}': the [high] IGG value replaced the [{tag}] one (was {string.Join(", ", olds)})");
        }
        if (guessed && GuessedRewardsV3.IsMatch(quest.Source)) quest.Source = GuessedRewardsV3.Replace(quest.Source, _ => text, 1);
        else quest.Source += (guessed ? "; " : overrides ? "; " : "; filled by ") + text;
        RunApplied(run, domain);
        return string.Join(", ", changes);
    }

    private static readonly Dictionary<string, string> V4SkillKeys = new(StringComparer.Ordinal)
    {
        ["SKILL_PLANT"] = "SKILL_PLANTING", ["SKILL_SHIPBUILD"] = "SKILL_SHIPBUILDING", ["SKILL_FORGE"] = "SKILL_FOUNDRY", ["SKILL_FISHING"] = "SKILL_HALIEUTICS",
    };

    // ----------------------------------------------------------------- costs

    /// <summary>
    /// What a quest really asks for, from a v4 row: "(costs 300 Trade Vouchers)", "costs 700 Evidence of Hunt", "hands in A + B +
    /// 10000000 silver", "15 Santa Claus's Trust -> 1", "pay 25,000,000 silver", "collect 1 X", "for every 100 Anchovy". Silver is
    /// the quest's Fee (paid at the hand-in for any kind but Earn); items are the Bring objective (Item x Count, or Requires for
    /// several). A cost the client's objective already states is confirmed; a different amount stays a conflict (the 0.70 client's
    /// own task text is kept over the 2008 IGG figure: the exchange rates changed between versions); a missing part is filled when
    /// the quest is a Bring quest whose objective is one of the listed items.
    /// </summary>
    private void ApplyV4Costs(QuestOut quest, ResearchRow row)
    {
        string text = row.Text("items") + " | " + row.Text("notes");
        var items = new List<(string Name, int Amount)>();
        int? silver = null;
        foreach (Match m in Regex.Matches(text, @"\(costs (\d[\d,]*) ([^)]+)\)|\bcosts (\d[\d,]*) (Evidence of Hunt)|exchange: (\d+) ([^-]+?) ->|for every (\d+) (\w+) ->|(\d+) (Redeeming Vouchers? of (?:(?!->).)+?) ->"))
        {
            for (int g = 1; g < m.Groups.Count; g += 2)
                if (m.Groups[g].Success) { items.Add((m.Groups[g + 1].Value.Trim(), Whole(m.Groups[g].Value) ?? 1)); break; }
        }
        Match hands = Regex.Match(text, @"hands in (.+?) \+ (\d[\d,]*) silver");
        if (hands.Success)
        {
            foreach (string part in hands.Groups[1].Value.Split(" + ")) items.Add((part.Trim(), 1));
            silver = Whole(hands.Groups[2].Value);
        }
        Match pay = Regex.Match(text, @"pay (\d[\d,]*) silver");
        if (pay.Success) silver = Whole(pay.Groups[1].Value);
        foreach (Match m in Regex.Matches(text, @"collect (\d+) ([A-Z][A-Za-z ]+?)(?:;|$| \|)")) items.Add((m.Groups[2].Value.Trim(), int.Parse(m.Groups[1].Value)));
        if (items.Count == 0 && silver == null) return;
        string cite = Cite(row);
        var confirmed = new List<string>();
        var diffs = new List<string>();
        var unknown = new List<string>();
        var filled = new List<string>();
        if (silver is int fee)
        {
            if ((quest.Fee ?? 0) == fee) confirmed.Add($"fee {fee:N0}");
            else if ((quest.Fee ?? 0) == 0 && quest.Kind != "Earn") { quest.Fee = fee; filled.Add($"fee {fee:N0} silver (paid at the hand-in)"); }
            else diffs.Add($"fee {fee:N0} vs {quest.Fee:N0}");
        }
        var keyed = new List<(string Key, int Amount, string Name)>();
        foreach ((string name, int amount) in items)
        {
            string? key = V4ItemKey(Regex.Replace(name, @"\s+(?:from|for|\().*$", ""));
            if (key == null || !KnownItem(key)) { unknown.Add(name); continue; }
            keyed.Add((key, amount, name));
        }
        var requires = quest.Requires ?? new List<QuestItemOut>();
        foreach ((string key, int amount, string name) in keyed)
        {
            int? ours = requires.FirstOrDefault(i => i.Name == key)?.Amount ?? (quest.Item == key ? quest.Count : null);
            if (ours == amount) confirmed.Add($"{amount} {NameOf(key)}");
            else if (ours != null) diffs.Add($"{amount} {NameOf(key)} vs {ours} (client task text)");
        }
        var absent = keyed.Where(k => requires.All(i => i.Name != k.Key) && quest.Item != k.Key).ToList();
        if (absent.Count > 0)
        {
            bool fill = quest.Kind == "Bring" && unknown.Count == 0 && (requires.Count == 0 ? keyed.Any(k => k.Key == quest.Item) : true);
            if (fill)
            {
                var list = requires.Count > 0 ? requires.ToList() : new List<QuestItemOut> { new() { Name = quest.Item!, Amount = Math.Max(1, quest.Count) } };
                foreach (var a in absent) list.Add(new QuestItemOut { Name = a.Key, Amount = a.Amount });
                quest.Requires = list;
                filled.Add("hand in " + string.Join(" + ", list.Select(i => $"{i.Amount} {NameOf(i.Name)}")));
            }
            else diffs.Add($"also asks for {string.Join(", ", absent.Select(a => $"{a.Amount} {NameOf(a.Key)}"))} (not modelled: {(quest.Kind == "Bring" ? "an item of the list is no server item" : quest.Kind + " quest")})");
        }
        if (unknown.Count > 0) V4Note("costs", $"{quest.Id} '{quest.Name}': cost item(s) {string.Join(", ", unknown)} not server items ({cite})");
        if (filled.Count > 0)
        {
            quest.Source += $"; cost {string.Join(", ", filled)}: v4 {cite}";
            V4Applied("costs");
        }
        if (diffs.Count > 0) V4Conflict("costs", $"{quest.Id} '{quest.Name}': research cost {string.Join("; ", diffs)} {Tag(row)} ({cite}): kept ours");
        if (filled.Count == 0 && diffs.Count == 0 && confirmed.Count > 0) V4Confirmed("costs");
    }

    // ----------------------------------------------------------------- building finds

    /// <summary>"10000 silver, 5000 Eloquence, 200 reputation, Amity Ottoman Empire +10", "Sea Battle +80000, Silver +78000,
    /// Reputation +150, title 'X', Broad Espandon Sword": the whole reward (the largest skill bundle is the EXP, the others
    /// SkillRewards); null for a choice ("choose-one", "several rewards").</summary>
    private V3Reward? V4RewardText(string raw)
    {
        string text = Regex.Replace(raw.Trim(), @"^quest reward:\s*", "", RegexOptions.IgnoreCase);
        if (Regex.IsMatch(text, @"choose-one|several rewards|\bA\)", RegexOptions.IgnoreCase) || text.Length == 0) return null;
        var notes = new List<string>();
        int silver = 0, rep = 0;
        int? amity = null;
        var skills = new SortedDictionary<string, int>(StringComparer.Ordinal);
        var items = new List<QuestItemOut>();
        foreach (string raw2 in Regex.Split(text, @",\s*(?![^()]*\))"))
        {
            string part = raw2.Trim().TrimEnd('.');
            if (part.Length == 0) continue;
            Match value = Regex.Match(part, @"^(?:(\d[\d,]*)\s+)?(silver|reputation|rep|eloquence|voyage|sea battle|bare hand)(?:\s+exp)?(?:\s*\+?\s*(\d[\d,]*))?\??(?:\s*\(.*\))?$", RegexOptions.IgnoreCase);
            if (value.Success && Whole(value.Groups[1].Success ? value.Groups[1].Value : value.Groups[3].Value) is int v)
            {
                string what = value.Groups[2].Value.ToLowerInvariant();
                if (what == "silver") silver += v;
                else if (what is "reputation" or "rep") rep += v;
                else if (V4SkillOf(what) is { } skill) skills[skill] = skills.GetValueOrDefault(skill) + v;
                continue;
            }
            Match am = Regex.Match(part, @"^(?:amity\s+)?([A-Za-z ]+?)\s*([+-])(\d+)\s*(?:\(\??\))?$", RegexOptions.IgnoreCase);
            if (am.Success)
            {
                int a = int.Parse(am.Groups[3].Value) * (am.Groups[2].Value == "-" ? -1 : 1);
                if (a > 0 && a <= 50 && amity == null) amity = a;
                else notes.Add($"amity {am.Groups[1].Value.Trim()} {am.Groups[2].Value}{am.Groups[3].Value} not modelled (one amity per quest, gains up to 50)");
                continue;
            }
            if (Regex.IsMatch(part, @"^title\b", RegexOptions.IgnoreCase) || part.StartsWith("'", StringComparison.Ordinal)) { notes.Add($"'{part}' (titles are not modelled)"); continue; }
            string name = Regex.Replace(part, @"^(?:item|a)\s+", "", RegexOptions.IgnoreCase).Trim();
            if (V4ItemKey(name) is { } key && KnownItem(key)) items.Add(new QuestItemOut { Name = key, Amount = 1 });
            else notes.Add($"reward '{part}' not a server item");
        }
        string? main = skills.OrderByDescending(s => s.Value).ThenBy(s => s.Key, StringComparer.Ordinal).Select(s => s.Key).FirstOrDefault();
        var extra = new SortedDictionary<string, int>(skills.Where(s => s.Key != main).ToDictionary(s => s.Key, s => s.Value), StringComparer.Ordinal);
        return new V3Reward(silver, main == null ? null : skills[main], main, extra, rep, amity, items, false, notes);
    }

    /// <summary>The seven "Building Finding" rows (IGG news 775/786/801/822, 2008, [high]): the reward of the quest that finds the
    /// building, on the step that pays it (the one whose reward is sourced, else the last step).</summary>
    private void ApplyV4BuildingFinds(ResearchV4Tables w)
    {
        foreach (ResearchRow row in w.Discoveries.Where(r => r.Text("category").StartsWith("building", StringComparison.Ordinal)))
        {
            string find = row.Text("name");
            string questName = Regex.Match(row.Text("location_description"), @"quest '([^']+)'").Groups[1].Value;
            string Base(string n) => Norm(Regex.Replace(Regex.Replace(n, @"\s*\(\d+/\d+\)$", ""), "^London ", ""));
            var steps = _quests.Where(q => questName.Length > 0 && Base(q.Name) == Base(questName)).OrderBy(q => q.Id).ToList();
            if (steps.Count == 0) { V4Note("discoveries", $"building find {find}: no quest named '{questName}' ({Cite(row)})"); continue; }
            QuestOut quest = steps.LastOrDefault(q => ExistingRewardTag(q.Source) != null) ?? steps[^1];
            V3Reward? r = V4RewardText(row.Text("reward"));
            if (r == null) { V4Note("discoveries", $"building find {find}: reward '{row.Text("reward")}' is a choice: not applied"); continue; }
            foreach (string n in r.Notes) V4Note("discoveries", $"building find {find} -> {quest.Id} '{quest.Name}': {n}");
            if (!V4HasReward(r) || (r.Silver == 0 && r.Reputation == 0 && r.Experience == null && r.Items.Count == 0))
            {
                V4Note("discoveries", $"building find {find} -> {quest.Id} '{quest.Name}': no reward the server models ('{row.Text("reward")}')");
                continue;
            }
            ApplyV4Reward(quest, r, row, "discoveries", $"building find '{find}' (quest '{questName}')");
        }
    }

    // ----------------------------------------------------------------- story chains

    /// <summary>story_chain_rewards_v4: chain-level rewards of 15 chains from the 2007 storyline guide [medium]. Every chain was
    /// already mapped (or listed as notes) by the v3 pass from the Task Guide sheet, also [medium]: equal confidence, so each
    /// sub-quest's reward is compared with the v3 stage of the same name; differences are conflicts, choices notes.</summary>
    private void ApplyV4Chains(ResearchV4Tables w)
    {
        var stages = _v3?.Stages ?? new List<ResearchRow>();
        foreach (ResearchRow row in w.Chains)
        {
            string chain = Regex.Replace(row.Text("our_chain"), @"\s*\(\d+ ids\)$", "");
            string sub = row.Text("guide_subquest");
            string tail = Norm(sub.Contains(':') ? sub[(sub.IndexOf(':') + 1)..] : Regex.Replace(sub, @"\s*\(.*\)$", ""));
            var matches = stages.Where(s => Norm(s.Text("stage_name")) == Norm(sub.Replace(":", " -")) || Norm(s.Text("stage_name")).EndsWith(" " + tail, StringComparison.Ordinal)
                || Norm(s.Text("stage_name")) == tail).ToList();
            V3Reward? mine = V4RewardText(row.Text("reward_text"));
            string verdict;
            if (mine == null) { verdict = "choice between bundles: not expressible (notes only)"; V4Note("chains", $"{chain}: '{sub}': {verdict} ({row.Text("reward_text")})"); }
            else if (matches.Count != 1) { verdict = matches.Count == 0 ? "no v3 stage of that name" : "several v3 stages match"; V4Note("chains", $"{chain}: '{sub}': {verdict} ({row.Text("reward_text")})"); }
            else
            {
                V3Reward? sheet = V3StageReward(matches[0]);
                if (sheet == null) { verdict = $"v3 stage '{matches[0].Text("stage_name")}' is a choice (skipped by v3)"; V4Note("chains", $"{chain}: '{sub}': {verdict}; v4 lists '{row.Text("reward_text")}'"); }
                else
                {
                    string Sum(V3Reward x)
                    {
                        var all = new SortedDictionary<string, int>(x.Extra, StringComparer.Ordinal);
                        if (x.Skill != null && x.Experience is int e) all[x.Skill] = all.GetValueOrDefault(x.Skill) + e;
                        return $"silver {x.Silver ?? 0}, reputation {x.Reputation ?? 0}, " + string.Join(", ", all.Select(s => $"{s.Key} {s.Value}"));
                    }
                    string a = Sum(mine), b = Sum(sheet);
                    if (a == b) { verdict = "confirms the v3 stage"; V4Confirmed("chains"); }
                    else { verdict = $"differs from the v3 stage ({b}): kept v3 (equal confidence)"; V4Conflict("chains", $"{chain}: '{sub}': v4 {a} {Tag(row)} vs v3 '{matches[0].Text("stage_name")}' {b} [medium]: kept v3 ({Cite(row)})"); }
                }
            }
            _v4Chains.Add(new { Chain = chain, SubQuest = sub, Reward = row.Text("reward_text"), Result = verdict });
        }
    }

    // ----------------------------------------------------------------- NPC shops

    private static readonly Dictionary<string, string[]> V4ShopRoles = new(StringComparer.OrdinalIgnoreCase)
    {
        ["Blacksmith"] = new[] { "Blacksmith", "Weapon Store" }, ["Tailor"] = new[] { "Tailor" }, ["Item Seller"] = new[] { "Items Store" },
        ["Item Trader"] = new[] { "Items Store" }, ["Shipyard Boss"] = new[] { "Shipyard Boss" },
    };

    private static readonly HashSet<string> V4GearTypes = new(StringComparer.Ordinal) { "Sword", "Falchion", "Axe", "Gun", "Tool", "Clothes", "Hat", "Necklace", "Ring", "Badge" };

    private string? V4GoodsType(string key)
        => _itemProps.TryGetValue(key, out Dictionary<string, object>? props) && props.TryGetValue("GoodsType", out object? t) ? t as string
            : _handProps.TryGetProperty(key, out JsonElement hand) && hand.TryGetProperty("GoodsType", out JsonElement ht) ? ht.GetString() : null;

    /// <summary>
    /// npcs_found_v4: the official City page (vc.igg.com getting ac=12 aid=317, Wayback 2008-06, [high]): what the Shipyard Boss,
    /// Blacksmith, Tailor and Item Seller of 40 ports sell. Most cells are classes ("tools and weapons Lvl 1-11", "mines lvl 2-4");
    /// named articles that are server items are added to that NPC's shop where its stock is copied or from the GameFAQs lists
    /// [medium] (a hand-made shop is compared only); drawings are not server items (notes). Shipyards: the rams and hooks of the
    /// levels the page names ("Lvl 1-11 skill equipment" = levels 1-2, "lvl 9 cannon, grapple, ram", "lvl 10 ship equipment"),
    /// over the fandom port list [low]. Prices: dungeon licences 100,000 (the passport's price where ours is an estimate); the
    /// London Item Seller prices are for articles the server lacks (notes). Mines, paint, cannon and armour classes: the server
    /// has no such articles (notes).
    /// </summary>
    private void ApplyV4Shops(ResearchV4Tables w)
    {
        foreach (ResearchRow row in w.Npcs)
        {
            string port = row.Text("port"), role = row.Text("role"), stock = row.Text("shop_items");
            string? place = FindPlace(port) ?? FindPlace(port == "Alexandria" ? "Alexander" : port);
            var added = new List<string>();
            var notes = new List<string>();
            bool licence = Regex.IsMatch(stock, "licence", RegexOptions.IgnoreCase);
            string[]? roles = licence ? new[] { "Items Store" } : V4ShopRoles.GetValueOrDefault(role);
            if (place == null || roles == null)
            {
                V4Note("npcs", $"{port} {role}: '{stock}' ({(place == null ? "no such port" : "no shop role of the server")})");
                _v4Shops.Add(new { Port = port, Role = role, Stock = stock, Result = "note" });
                continue;
            }
            var npcs = _npcs.Where(n => roles.Contains(n.Role) && PlaceOfScene(n.Scene) == place).OrderBy(n => n.Id).ToList();
            if (npcs.Count == 0)
            {
                V4Note("npcs", $"{port} {role}: no {string.Join("/", roles)} NPC in {place} ('{stock}')");
                _v4Shops.Add(new { Port = port, Role = role, Stock = stock, Result = "no NPC" });
                continue;
            }
            foreach (NpcOut npc in npcs)
            {
                string? stockSource = npc.ShopSources?.GetValueOrDefault("Stock");
                bool replaceable = stockSource == null ? false : Regex.IsMatch(stockSource, @"copy of|\[(?:low|medium|estimate)\]");
                if (role == "Shipyard Boss") replaceable = true; // rams/hooks: fandom port list [low]
                if (npc.ShopSources == null && role != "Shipyard Boss") replaceable = false; // hand-made shop: compare only
                foreach (string raw in stock.Split(';'))
                {
                    string segment = raw.Trim();
                    if (role == "Shipyard Boss") { V4ShipyardSegment(npc, segment, replaceable, added, notes); continue; }
                    Match priced = Regex.Match(segment, @"(\d[\d,.]*)\s*(k|M|silver)\b");
                    string name = Regex.Replace(segment, @"\s*\(.*$", "").Trim();
                    name = Regex.Replace(name, @"\s+(?:lvl|Lvl)\s*\d+(?:-\d+)?$|\s+\d[\d,]*\s+silver$", "").Trim();
                    if (Regex.IsMatch(name, @"^(?:tools|Lvl|lvl|L\d|in Beijing|its drawing|municipal|no |assembles|sells)", RegexOptions.IgnoreCase) || Regex.IsMatch(name, @"\b(?:and|drawings|clothes|uniforms|dresses)\b", RegexOptions.IgnoreCase))
                    {
                        notes.Add($"'{segment}' (a class of articles)");
                        continue;
                    }
                    string? key = V4ItemKey(name);
                    if (key == null || !KnownItem(key)) { notes.Add($"'{segment}' (no server item{(Regex.IsMatch(name, "drawing", RegexOptions.IgnoreCase) ? ": drawings are not articles of the server" : "")})"); continue; }
                    string? type = V4GoodsType(key);
                    int view = type != null && V4GearTypes.Contains(type) ? 15 : 17;
                    npc.Shop ??= new SortedDictionary<int, List<string>>();
                    bool present = npc.Shop.Values.Any(l => l.Contains(key));
                    if (!present && replaceable)
                    {
                        if (!npc.Shop.TryGetValue(view, out List<string>? shelf)) npc.Shop[view] = shelf = new List<string>();
                        shelf.Add(key);
                        added.Add(NameOf(key));
                    }
                    else if (!present) notes.Add($"'{segment}' ({NameOf(key)}) not in the hand-made shop: kept as is");
                    if (priced.Success && V4Price(priced.Groups[1].Value, priced.Groups[2].Value) is int price) V4ApplyPrice(key, price, row, notes);
                }
            }
            string result = added.Count > 0 ? "added " + string.Join(", ", added.Distinct()) : notes.Count > 0 ? "notes" : "confirmed";
            if (added.Count > 0)
            {
                foreach (NpcOut npc in npcs)
                {
                    npc.ShopSources ??= new Dictionary<string, string>();
                    npc.ShopSources["V4"] = $"added {string.Join(", ", added.Distinct())}: IGG City page {Cite(row)}";
                }
                V4Applied("npcs");
            }
            else if (notes.Count == 0) V4Confirmed("npcs");
            foreach (string n in notes.Distinct()) V4Note("npcs", $"{port} {role}: {n}");
            _v4Shops.Add(new { Port = port, Role = role, Stock = stock, Result = result });
        }
    }

    private static int? V4Price(string number, string unit)
    {
        if (!double.TryParse(number.Replace(",", ""), NumberStyles.Float, CultureInfo.InvariantCulture, out double v)) return null;
        double silver = unit switch { "k" => v * 1000, "M" => v * 1_000_000, _ => v };
        return silver is > 0 and <= int.MaxValue ? (int)Math.Round(silver) : null;
    }

    private void V4ApplyPrice(string key, int price, ResearchRow row, List<string> notes)
    {
        if (HandHasGoods(key) || !_goods.TryGetValue(key, out GoodsOut? goods)) { notes.Add($"price {price:N0} for {NameOf(key)}: hand-made price kept"); return; }
        if (goods.Price == price) return;
        string source = _goodsSources.GetValueOrDefault(key) ?? "";
        if (Regex.IsMatch(source, @"price[^;|]*\[(?:high|medium)\]", RegexOptions.IgnoreCase)) { V4Conflict("npcs", $"{NameOf(key)} ({key}): IGG price {price:N0} vs {goods.Price:N0} (sourced): kept"); return; }
        notes.Add($"price of {NameOf(key)} {goods.Price:N0} -> {price:N0}");
        goods.Price = price;
        _goodsSources[key] = source + $" | price {price:N0}: v4 IGG City page {Cite(row)}";
    }

    /// <summary>A shipyard cell: the ram/hook levels it names, added to view 18 (the fandom list [low] is replaceable).</summary>
    private void V4ShipyardSegment(NpcOut npc, string segment, bool replaceable, List<string> added, List<string> notes)
    {
        var levels = new List<int>();
        Match skill = Regex.Match(segment, @"^Lvl (\d+)(?:-(\d+))? skill equipment", RegexOptions.IgnoreCase);
        Match level = Regex.Match(segment, @"^(?:ship equipment )?lvl (\d+)(?:-(\d+))? (?:ship equipment|cannon|equipment)|^ship equipment lvl (\d+)(?:-(\d+))?", RegexOptions.IgnoreCase);
        if (skill.Success)
        {
            int from = int.Parse(skill.Groups[1].Value), to = skill.Groups[2].Success ? int.Parse(skill.Groups[2].Value) : from;
            for (int s = from; s <= to; s += 10) levels.Add(s / 10 + 1);
            if (!levels.Contains(to / 10 + 1)) levels.Add(to / 10 + 1);
        }
        else if (level.Success)
        {
            int g = level.Groups[1].Success ? 1 : 3;
            int from = int.Parse(level.Groups[g].Value), to = level.Groups[g + 1].Success ? int.Parse(level.Groups[g + 1].Value) : from;
            for (int l = from; l <= to; l++) levels.Add(l);
        }
        if (Regex.IsMatch(segment, @"\bmines?\b|paint|dye|canister|punching ball|reconstructs|repair|sells nothing", RegexOptions.IgnoreCase) && levels.Count == 0)
        {
            notes.Add($"'{segment}' (mines, paint, shot types and rebuilds: no such shop articles in the server)");
            return;
        }
        if (levels.Count == 0) { notes.Add($"'{segment}' (no level named)"); return; }
        var arms = _shipArms.Where(a => levels.Contains(a.Level)).OrderBy(a => a.Level).ThenBy(a => a.Type, StringComparer.Ordinal).ToList();
        npc.Shop ??= new SortedDictionary<int, List<string>>();
        if (!npc.Shop.TryGetValue(18, out List<string>? shelf)) npc.Shop[18] = shelf = new List<string>();
        foreach (var arm in arms.Where(a => !shelf.Contains(a.Key)))
        {
            if (!replaceable) { notes.Add($"{NameOf(arm.Key)} (level {arm.Level}) not in the hand-made shipyard"); continue; }
            shelf.Add(arm.Key);
            added.Add($"{NameOf(arm.Key)} (L{arm.Level})");
        }
        if (Regex.IsMatch(segment, @"cannons?|armou?r|mines", RegexOptions.IgnoreCase)) notes.Add($"'{segment}': cannons/armour/mines of those levels are no shop articles of the server (rams and hooks only)");
    }

    // ----------------------------------------------------------------- rules

    /// <summary>The 32 rules (IGG news/guide pages, the official forum) against data/game/rules.json, generated data and server
    /// code. "applied" rows changed code or data in this commit (see docs/content-sources.md "0.70 research v4").</summary>
    private void ApplyV4Rules(ResearchV4Tables w)
    {
        foreach (ResearchRow row in w.Rules)
        {
            string topic = row.Text("topic"), rule = row.Text("rule");
            (string kind, string mapping) = (topic, rule) switch
            {
                ("equip", _) => ("confirms", "ClientSession.Inventory: a right-click on gear wears it (InventoryCommands RightClick)"),
                ("warnings", _) => ("none", "a client-side prompt (the client raises it from the SP / load properties the server sends): no server setting"),
                ("skills", var r) when r.StartsWith("Skill level cap") => ("conflict", "rules.json Skills.PhaseTwoCap 100 [high] (research sec3) vs 120 (v0.30 patch list [high]): equal confidence, kept; a cap change moves every skill curve, the item requirements and the profession bands"),
                ("skills", var r) when r.StartsWith("Skill stages") => ("confirms", "rules.json Skills.PhaseOneCap 31 / PhaseTwoCap 100 / PromotedSkillLimit 7, skills.json 17 skills"),
                ("skills", var r) when r.StartsWith("Special-skill") => ("confirms", "rules.json Skills.LevelsPerStuntPoint 4; birth-city tutors teach up to stunt level 3 (skills.json Tutors)"),
                ("shop_tortue_black_market", _) => ("none", "the Black Market Merchants (Tortue) sell articles; amity for Trade Vouchers is not modelled [low]"),
                ("stamina", _) => ("confirms", "rules.json Character.PotionPerSecond 5 / PotionPerHealingLevel 1"),
                ("warehouse", var r) when r.StartsWith("Warehouse slots") => ("confirms", "rules.json Economy.WarehouseSlots 18 / WarehouseLoad 500"),
                ("warehouse", var r) when r.StartsWith("Extra warehouses") => ("none", "one warehouse per character, opened at any Warehouse Manager (no per-city warehouses, no move fee)"),
                ("warehouse", var r) when r.StartsWith("Warehouse load expansion") => ("confirms", "rules.json Economy.WarehouseLoadPrice 500 a load (sold in lots, WarehouseLoadLots); there the slots do not grow, rows of slots are ours"),
                ("bank", var r) when r.StartsWith("Bank interest") => ("confirms", "no interest; the banker's box opens at every bank and cannot be robbed"),
                ("bank", var r) when r.StartsWith("Bank coffer") => ("applied", "Economy.SharedStorageSlots 240 -> 120 and new Economy.SharedStorageLoad 50,000 (rules.json and GameRules defaults; ClientSession.WarehouseDeposit checks the load): the banker's box of the server is the coffer. Existing contents are grandfathered: stacks in slots above 120 or over the load stay and can be taken out (and topped up in place); only new stacks need a free slot within 120 and room within 50,000"),
                ("stall", _) => ("none", "stall models and their skill requirements are client data; no stall fee (none in the server either)"),
                ("pk", _) => ("confirms", "PvpRules PinkNotoriety 1 (attacking an ordinary player) / RedNotoriety 2 (killing one); guards and prison (PvpRules)"),
                ("death_penalty", _) => ("none", "no rate given; PvpRules keeps its drop rule"),
                ("durability_zero", var r) when r.StartsWith("Gathering tools") => ("confirms", "ClientSession.Repair WearFloor: a gathering tool stops at 1 DFG and is unrepairable"),
                ("durability_zero", _) => ("none", "gear stops working at 0 DFG in the server, at 1 in the source: one point apart, not changed [medium]"),
                ("smelting", _) => ("confirms", "generated recipes.json: 3 ores -> 1 metal (makingitem.ini [high]), SuccessPercent 0 (never fails); stamina per smelt: no server setting"),
                ("lumber", _) => ("confirms", "generated recipes.json: 3 logs -> 1 timber, never fails (v3)"),
                ("trade_tax", _) => ("none", "rules.json Economy.TradeTaxPercent is flat (1 %); amity-dependent tax: no figures"),
                ("logbook", _) => ("confirms", "ClientSession.Discovery: the logbook goes to an identifier (tavern keepers, adventurer alliance masters) for silver and reputation by grade"),
                ("storm", _) => ("none", "no sea storms for players (only the boss storm circle)"),
                ("ship_repair", _) => ("confirms", "the Shipyard Boss repairs the ship (ClientSession.Fleet AskShipRepair); players repairing their own ship: not modelled"),
                ("repair_self", var r) when r.StartsWith("Self-repair rate") => ("none", "no repair over time by the player's own craft skill (a new timed action): listed"),
                ("repair_self", var r) when r.StartsWith("Self-repair max") => ("applied", "ClientSession.RepairAtStall: a stall owner who cannot make the article (no recipe or skill below its level) repairs it at the cost of max durability, as an NPC (FleetRules.RepairMaxLossPercent); one who can make it also restores the lost maximum (MaxLoss 0)"),
                ("repair_self", _) => ("none", "jewellery repairs: no rule beyond the stall rule above [low]"),
                ("purified_items", _) => ("applied", "Purified/Refined gear is Unrepairable (items.json ItemProps; ClientSession.Repair refuses NPC and stall repairs)"),
                ("refined_items", _) => ("none", "skill 119 for Refined White Dragon armour: player quote [low], item requirements kept"),
                ("fishing", _) => ("none", "gathering never fails in the server; a fishing success curve (40 % at level 1) is [low] with no curve: listed"),
                ("fishing_exchange", _) => ("none", "the Fishing Day exchanges are quests 96-107 (quests domain)"),
                ("holy_water", _) => ("none", "no curse effect on accessories in the server"),
                _ => ("none", "no server setting"),
            };
            _v4Rules.Add(new { Topic = topic, Rule = rule, Value = row.Text("value"), Result = kind, Mapping = mapping, Source = Cite(row) });
            switch (kind)
            {
                case "confirms": V4Confirmed("rules"); break;
                case "applied": V4Applied("rules"); break;
                case "conflict": V4Conflict("rules", $"{topic}: {rule} = {row.Text("value")}: {mapping} ({Cite(row)})"); break;
                default: V4Note("rules", $"{topic}: {rule} = {row.Text("value")}: {mapping}"); break;
            }
        }
    }

    /// <summary>Rule "purified (and refined) gear cannot be repaired by normal means" [medium]: generated gear named Purified /
    /// Refined with durability gets Unrepairable (hand-made props are left alone and listed).</summary>
    private void ApplyV4UnrepairableRule(ResearchV4Tables w)
    {
        ResearchRow? row = w.Rules.FirstOrDefault(r => r.Text("topic") == "purified_items");
        if (row == null) return;
        var marked = new List<string>();
        foreach ((string key, Dictionary<string, object> props) in _itemProps)
        {
            if (!Regex.IsMatch(NameOf(key), @"^(?:Purified|Refined)\b", RegexOptions.IgnoreCase)) continue;
            if (!props.TryGetValue("DFGMax", out object? max) || max is not int m || m <= 0) continue;
            if (props.TryGetValue("Unrepairable", out object? flag) && flag is int f && f != 0) continue;
            props["Unrepairable"] = 1;
            _goodsSources[key] = (_goodsSources.GetValueOrDefault(key) ?? "") + $" | Unrepairable: purified/refined gear cannot be repaired by normal means, v4 {Cite(row)}";
            marked.Add(key);
        }
        V4Note("rules", $"purified/refined gear: {marked.Count} article(s) marked Unrepairable ({string.Join(", ", marked.Take(40))}{(marked.Count > 40 ? ", ..." : "")})");
    }

    // ----------------------------------------------------------------- items

    /// <summary>items_found_v4 (27 jewels and treasures, [low]): where each comes from and what the exchange costs go to the goods
    /// Source with the icon URL as posted (text only: no image is fetched); the exchange cost is compared with the part-2 item
    /// research and the quest; stats exist only as screenshots (not applied).</summary>
    private void ApplyV4Items(ResearchV4Tables w)
    {
        foreach (ResearchRow row in w.Items)
        {
            string key = row.Text("item_key"), name = row.Text("english_name");
            if (!KnownItem(key)) { V4Note("items", $"{key} {name}: not a server item ({Cite(row)})"); continue; }
            if (Norm(NameOf(key)) != Norm(name)) V4Note("items", $"{key}: research name '{name}' vs '{NameOf(key)}'");
            string from = row.Text("obtained_from"), icon = row.Text("icon_description_or_url");
            string screenshot = Regex.Match(row.Text("notes"), @"https?://\S+").Value;
            string text = $"obtained: {from}" + (icon.Length > 0 ? $"; icon as posted: {icon} (URL only, not fetched)" : "")
                + (screenshot.Length > 0 ? $"; stats only as a screenshot: {screenshot}" : "") + $" (v4 {Cite(row)})";
            string source = _goodsSources.GetValueOrDefault(key) ?? "";
            if (HandHasGoods(key) || !_goodsSources.ContainsKey(key)) { V4Note("items", $"{NameOf(key)} ({key}): hand-made goods record, source not rewritten: {text}"); continue; }
            _goodsSources[key] = source + " | " + text;
            Match ours = Regex.Match(source, @"exchange cost (\d+) Evidence of Hunt");
            Match theirs = Regex.Match(from, @"for (\d+) Evidence of Hunt");
            if (ours.Success && theirs.Success && ours.Groups[1].Value != theirs.Groups[1].Value)
                V4Conflict("items", $"{NameOf(key)} ({key}): exchange cost {theirs.Groups[1].Value} Evidence of Hunt (2008 tid 23566) vs {ours.Groups[1].Value} (part-2 item research): text kept, the quest objective is the client's");
            else if (ours.Success && theirs.Success) V4Confirmed("items");
            if (Regex.IsMatch(row.Text("family"), "treasure") && _itemProps.TryGetValue(key, out var props))
            {
                if (props.TryGetValue("NoWear", out object? nw) && nw is int n && n != 0) V4Note("items", $"{NameOf(key)}: treasure jewellery, NoWear already set (part 2): confirmed");
            }
            V4Applied("items");
        }
    }
}
