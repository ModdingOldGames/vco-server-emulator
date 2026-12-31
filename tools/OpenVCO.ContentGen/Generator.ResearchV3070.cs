using System.Globalization;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace OpenVCO.ContentGen;

/// <summary>
/// The third 0.70 research run (data/game/research-070/v3, report_v3.md, prompt RESEARCH_PROMPT_ALL_REMAINING_070.md):
/// IGG "Task Guide.xls" (2007) and the IGG Merchant Guild table for quest rewards, the Snail vc.woniu.com land-monster pages
/// (level, attack, defence, hit, dodge, drop lists without chances), the IGG Monster.php page (look, aggressive, birth place)
/// and the 17173 newbie guide (22 rules). Rows load as <see cref="ResearchRow"/>s of the tables "quests_found_v3",
/// "monsters_found_v3", ... so <see cref="ResearchRow.Cite"/> works as for the other research tables.
/// </summary>
public sealed class ResearchV3Tables
{
    public ResearchV3Tables(string folder)
    {
        Folder = folder;
        Quests = Rows("quests_found_v3");
        Stages = Rows("story_chain_stages_v3");
        Monsters = Rows("monsters_found_v3");
        Drops = Rows("drops_found_v3");
        Items = Rows("items_found_v3");
        Discoveries = Rows("discoveries_found_v3");
        Rules = Rows("rules_found_v3");
        Npcs = Rows("npcs_found_v3");
    }

    public string Folder { get; }
    public bool Present => Quests.Count > 0 || Monsters.Count > 0;
    public List<ResearchRow> Quests { get; }
    public List<ResearchRow> Stages { get; }
    public List<ResearchRow> Monsters { get; }
    public List<ResearchRow> Drops { get; }
    public List<ResearchRow> Items { get; }
    public List<ResearchRow> Discoveries { get; }
    public List<ResearchRow> Rules { get; }
    public List<ResearchRow> Npcs { get; }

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
/// Applies the v3 research (ResearchV3Tables) after the world pass, under the same rules: a value tagged [low]/[estimate]
/// (quest rewards "rewards [low]", guessed loot tables, guessed discovery spots) is replaced; a sourced value ([high]/[medium]
/// research or client) is kept and a differing research value is listed as a conflict; missing parts of a sourced record
/// (no items, no skill experience, no amity) are filled. Every changed record's Source cites the v3 row (url, version)
/// [confidence]. Counts, conflicts and notes go to summary.json notes and research070.json WorldV3. docs/content-sources.md
/// "0.70 research v3".
/// </summary>
public sealed partial class Generator
{
    private ResearchV3Tables? _v3;
    private readonly SortedDictionary<string, int> _v3Applied = new(StringComparer.Ordinal);
    private readonly SortedDictionary<string, int> _v3Confirmed = new(StringComparer.Ordinal);
    private readonly SortedDictionary<string, List<string>> _v3Notes = new(StringComparer.Ordinal);
    private readonly SortedDictionary<string, List<string>> _v3Conflicts = new(StringComparer.Ordinal);
    private readonly List<object> _v3Rules = new();
    private readonly List<object> _v3Chains = new();

    private static readonly string[] V3Domains = { "quests", "chains", "monsters", "drops", "items", "discoveries", "rules" };

    private void V3Applied(string domain, int n = 1) => _v3Applied[domain] = _v3Applied.GetValueOrDefault(domain) + n;
    private void V3Confirmed(string domain, int n = 1) => _v3Confirmed[domain] = _v3Confirmed.GetValueOrDefault(domain) + n;

    private void V3Note(string domain, string text)
    {
        if (!_v3Notes.TryGetValue(domain, out List<string>? list)) _v3Notes[domain] = list = new List<string>();
        list.Add(text);
    }

    private void V3Conflict(string domain, string text)
    {
        if (!_v3Conflicts.TryGetValue(domain, out List<string>? list)) _v3Conflicts[domain] = list = new List<string>();
        list.Add(text);
    }

    private void ApplyResearchV3070()
    {
        _v3 = new ResearchV3Tables(Path.Combine(_gameFolder, "research-070", "v3"));
        if (!_v3.Present) { _notes.Add("0.70 research v3 (research-070/v3/*_v3.csv) missing: not applied"); return; }
        ApplyV3Monsters(_v3);
        ApplyV3Drops(_v3);
        ApplyV3Items(_v3);
        ApplyV3Discoveries(_v3);
        ApplyV3Quests(_v3);
        ApplyV3Chains(_v3);
        ApplyV3Rules(_v3);
        if (_v3.Npcs.Count == 0) V3Note("npcs", "npcs_found_v3.csv has no rows (header only)");
        foreach (string domain in V3Domains)
            _notes.Add($"0.70 research v3 {domain}: {_v3Applied.GetValueOrDefault(domain)} applied, {_v3Confirmed.GetValueOrDefault(domain)} confirmed, "
                + $"{_v3Conflicts.GetValueOrDefault(domain)?.Count ?? 0} conflict(s), {_v3Notes.GetValueOrDefault(domain)?.Count ?? 0} note(s)");
    }

    private object V3Report() => new
    {
        Tables = _v3 == null ? new Dictionary<string, int>() : new Dictionary<string, int>
        {
            ["quests_found_v3"] = _v3.Quests.Count, ["story_chain_stages_v3"] = _v3.Stages.Count, ["monsters_found_v3"] = _v3.Monsters.Count,
            ["drops_found_v3"] = _v3.Drops.Count, ["items_found_v3"] = _v3.Items.Count, ["discoveries_found_v3"] = _v3.Discoveries.Count,
            ["rules_found_v3"] = _v3.Rules.Count, ["npcs_found_v3"] = _v3.Npcs.Count,
        },
        Applied = _v3Applied,
        Confirmed = _v3Confirmed,
        Conflicts = _v3Conflicts,
        Notes = _v3Notes,
        Chains = _v3Chains,
        Rules = _v3Rules,
    };

    // ----------------------------------------------------------------- monsters

    /// <summary>IGG Monster.php spellings of the server's monster names.</summary>
    private static readonly Dictionary<string, string> V3MonsterAliases = new(StringComparer.OrdinalIgnoreCase)
    {
        ["Hares"] = "Hare", ["Bullfrog"] = "Bull Frog", ["Tomb Raider (Axeman)"] = "Tomb Raider Axeman",
        ["Tomb Raider (Swordsman)"] = "Tomb Raider Swordsman", ["Tomb Raider (Musketeer)"] = "Tomb Raider Musketeer",
        ["Bewitch Mummy"] = "Bewitched Mummy", ["Skeletal Axemanr"] = "Skeletal Axeman", ["Goblin Dart Thrower"] = "Dart Goblin",
        ["Goblin Poison Dart Thrower"] = "Poison Dart Goblin", ["Syren"] = "Siren", ["Syren Queen"] = "Siren Queen",
        ["Animated Buddhism Guard"] = "Animated Buddha Guard",
    };

    private List<MonsterOut> V3Spawns(string name) => SpawnsNamed(V3MonsterAliases.GetValueOrDefault(name.Trim(), name.Trim()));

    /// <summary>Snail rows give level/attack/defence/hit/dodge, IGG rows aggressive and look. A stat is replaced only where the
    /// server's came from no source ([low]/[estimate]); the 17173/StrategyWiki stats [medium] stay and differences are
    /// conflicts (most are swapped variant pairs: the Chinese page names three variants alike).</summary>
    private void ApplyV3Monsters(ResearchV3Tables w)
    {
        foreach (ResearchRow row in w.Monsters)
        {
            string name = row.Text("monster_name");
            bool variantGuess = row.Text("notes").Contains("is a guess", StringComparison.Ordinal);
            string tag = variantGuess ? "[low: variant guess]" : Tag(row);
            List<MonsterOut> spawns = V3Spawns(name);
            if (spawns.Count == 0) { V3Note("monsters", $"{name} ({row.Text("area")}): no monster of that name ({Cite(row)})"); continue; }
            MonsterOut m = spawns[0];
            bool statsSourced = Regex.IsMatch(m.Source, @"level, attack, defence, accuracy, dodge[^;]*|\[(?:high|medium)\][^;]*(?:attack|defence)", RegexOptions.IgnoreCase);
            var diffs = new List<string>();
            var applied = new List<string>();
            void Stat(string label, string column, int ours, Action<MonsterOut, int> set)
            {
                if (Whole(row.Text(column)) is not int v || v == ours) return;
                if (statsSourced || variantGuess) diffs.Add($"{label} {ours} vs {v}");
                else { foreach (MonsterOut s in spawns) set(s, v); applied.Add($"{label} {ours}->{v}"); }
            }
            Stat("level", "level", m.Level, (s, v) => s.Level = v);
            Stat("attack", "attack", m.Attack, (s, v) => s.Attack = v);
            Stat("defence", "defence", m.Defence, (s, v) => s.Defence = v);
            Stat("hit", "hit", m.Hit, (s, v) => s.Hit = v);
            Stat("dodge", "dodge", m.Dodge, (s, v) => s.Dodge = v);
            string aggressive = row.Text("aggressive").ToLowerInvariant();
            if (aggressive is "yes" or "no" && spawns.Any(s => s.Aggressive != (aggressive == "yes")))
                diffs.Add($"aggressive {m.Aggressive} vs {aggressive}");
            if (applied.Count > 0)
            {
                foreach (MonsterOut s in spawns) s.Source += $"; v3 {string.Join(", ", applied)}: {Cite(row)}";
                V3Applied("monsters");
            }
            if (diffs.Count > 0) V3Conflict("monsters", $"{name}: research {string.Join(", ", diffs)} {tag} ({Cite(row)}): kept the server's sourced values");
            else if (applied.Count == 0) V3Confirmed("monsters");
            string look = Regex.Match(row.Text("notes"), "IGG description: \"([^\"]*)\"").Groups[1].Value;
            if (look.Length > 0) V3Note("monsters", $"{m.Name} look: \"{look}\" (IGG; note only, the client model is kept)");
        }
    }

    // ----------------------------------------------------------------- drops

    /// <summary>A v3 item cell ("Level1 Leather / 一级皮革", "高级武士刀", "battle axe (战斧) x1") as an item key.</summary>
    private string? V3ItemKey(string raw)
    {
        string text = Regex.Replace(raw.Trim(), @"\s+", " ");
        string? chinese = null;
        Match slash = Regex.Match(text, @"^(.*?)\s*/\s*(\S.*)$");
        if (slash.Success) { text = slash.Groups[1].Value.Trim(); chinese = slash.Groups[2].Value.Trim(); }
        Match paren = Regex.Match(text, @"^(.*?)\s*[(（]([^)）]*\p{IsCJKUnifiedIdeographs}[^)）]*)[)）]\s*$");
        if (paren.Success) { text = paren.Groups[1].Value.Trim(); chinese = paren.Groups[2].Value.Trim(); }
        if (text.Any(c => c > 0x7e)) { chinese ??= text; text = ""; }
        if (text.Length > 0)
        {
            string alias = V3ItemAliases.GetValueOrDefault(text, text);
            if (ResearchItemKey(alias) is { } key && KnownItem(key)) return key;
        }
        if (chinese != null && KeyOfChinese(chinese) is { } byChinese) return byChinese;
        return text.Length > 0 ? ResearchItemKey(V3ItemAliases.GetValueOrDefault(text, text)) : null;
    }

    /// <summary>Task Guide spellings of namelist items (choice sets and drawings).</summary>
    private static readonly Dictionary<string, string> V3ItemAliases = new(StringComparer.OrdinalIgnoreCase)
    {
        ["Pedlar Hat Drawing"] = "Peddler Hat Drawing", ["First Mate Dress Drawing"] = "First Mate Uniform Drawing",
        ["First Mate Uniform drawing"] = "First Mate Uniform Drawing", ["recipe of secondary healing potion"] = "Secondary Healing Potion Recipe",
        ["passport to Goree Island Dungeon"] = "Goree Island Dungeon Passport", ["passport to Congo forest"] = "Congo Jungle Passport",
        ["Key to the pyramid"] = "Key of the Pyramid", ["Rabbit hair"] = "Rabbit hair", ["Turtle shell"] = "Turtle Shell",
        ["Hedgehog spine"] = "Spine", ["Crab pincer"] = "Crab Pincer", ["Bat tooth"] = "Bat Tooth", ["Pilose antler"] = "Pilose Antler",
    };

    private static readonly Regex NotAnItem = new(@"^(?:silver coins?|discovery)\b|钱币|金钱|发现物", RegexOptions.IgnoreCase);

    /// <summary>Snail drop lists (no chances): a monster on a guessed table (model keyword or level tier) gets its own table from
    /// the list, chances [low] as the world pass; a sourced table gets the listed items it lacks ([low] chances) and its unlisted
    /// items are reported. Silver-only lists empty a guessed table. Viking/Barbarian variant rows (a guess) only add notes.</summary>
    private void ApplyV3Drops(ResearchV3Tables w)
    {
        foreach (var group in w.Drops.GroupBy(r => r.Text("monster_name")))
        {
            string monster = group.Key;
            ResearchRow first = group.First();
            List<MonsterOut> spawns = V3Spawns(monster);
            if (spawns.Count == 0) { V3Note("drops", $"{monster}: no such monster ({Cite(first)})"); continue; }
            bool variantGuess = w.Monsters.Any(m => m.Text("monster_name") == monster && m.Text("notes").Contains("is a guess", StringComparison.Ordinal));
            bool boss = spawns.Any(s => s.Tier == 2 || s.Boss != null);
            var listed = new List<(string Key, ResearchRow Row)>();
            foreach (ResearchRow row in group)
            {
                string item = row.Text("item_name_or_key");
                if (NotAnItem.IsMatch(item)) continue;
                string? key = V3ItemKey(item);
                if (key == null) { V3Note("drops", $"{monster}: '{item}' has no namelist item"); continue; }
                bool equipment = EquipmentWords.IsMatch(NameOf(key)) && !Regex.IsMatch(NameOf(key), "(fang|tooth|teeth|claw|horn|tusk)$", RegexOptions.IgnoreCase);
                if (!KnownItem(key) && equipment) { V3Note("drops", $"{monster}: '{item}' ({key}) is equipment the server does not know"); continue; }
                if (!KnownItem(key)) EnsureItem(key, 190101, 15 + 12 * Math.Max(0, spawns[0].Level / 10), "Material", 11, Math.Max(1, spawns[0].Level / 20 + 1),
                    $"monster drop ({Cite(row)}); photo of Hide [low]; price 15+12*L [low]");
                if (!listed.Any(l => l.Key == key)) listed.Add((key, row));
            }
            if (variantGuess)
            {
                V3Note("drops", $"{monster}: list {(listed.Count == 0 ? "silver only" : string.Join(", ", listed.Select(l => NameOf(l.Key))))} is for a variant matched by guess [low]: not applied");
                continue;
            }
            string? TableOf(MonsterOut s) => s.Loot ?? (_lootByModel.TryGetValue(s.Model, out string? t) ? t : null);
            var tables = spawns.Select(TableOf).Distinct().ToList();
            bool Guessed(string? table) => table == null || table.StartsWith("model", StringComparison.Ordinal);
            if (listed.Count == 0)
            {
                if (tables.All(Guessed))
                {
                    string own = "research:" + spawns[0].Name;
                    _lootTables[own] = new List<LootOut>();
                    foreach (MonsterOut s in spawns) { s.Loot = own; s.Source += $"; drops: silver only (v3 {Cite(first)}), the guessed {(tables.FirstOrDefault() ?? "level tier")} table no longer applies"; }
                    V3Applied("drops");
                }
                else V3Confirmed("drops");
                continue;
            }
            foreach (string? table in tables)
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
                        s.Source += $"; drops {string.Join(", ", listed.Select(l => NameOf(l.Key)))}: v3 {Cite(first)} (chances [low]); was {(table ?? "the level tier table")} [low]";
                    }
                    V3Applied("drops");
                    continue;
                }
                if (!_lootTables.TryGetValue(table!, out List<LootOut>? list)) _lootTables[table!] = list = new List<LootOut>();
                var added = new List<string>();
                foreach ((string key, ResearchRow row) in listed)
                {
                    if (list.Any(d => d.Item == key)) continue;
                    int chance = Whole(row.Text("chance_percent")) ?? WorldChance(key, list.Count, boss);
                    list.Add(new LootOut { Item = key, ChancePercent = chance });
                    added.Add($"{NameOf(key)} {chance}%{(row.Text("chance_percent").Length == 0 ? " [low]" : "")}");
                }
                var unlisted = list.Where(d => listed.All(l => l.Key != d.Item)).Select(d => NameOf(d.Item)).ToList();
                if (unlisted.Count > 0) V3Conflict("drops", $"{monster} ({table}): {string.Join(", ", unlisted)} not in the Snail list ({Cite(first)}): kept (other source)");
                if (added.Count == 0) { V3Confirmed("drops"); continue; }
                foreach (MonsterOut s in spawns.Where(s => TableOf(s) == table))
                    s.Source += $"; drops added {string.Join(", ", added)}: v3 {Cite(first)}";
                V3Applied("drops");
            }
        }
    }

    // ----------------------------------------------------------------- items

    /// <summary>items_found_v3: where 18 materials come from (monster drops). The goods Source gets the line; every named monster
    /// is checked to drop the item (after the drop pass). Rows of [low] confidence (Palladium = guardian beast) are notes only.</summary>
    private void ApplyV3Items(ResearchV3Tables w)
    {
        foreach (ResearchRow row in w.Items)
        {
            string key = row.Text("item_key"), from = row.Text("obtained_from");
            if (!KnownItem(key)) { V3Note("items", $"{key} {row.Text("english_name")}: not a server item ({Cite(row)})"); continue; }
            var monsters = Regex.Replace(from, @"^monster drop:\s*", "").Split(',').Select(m => m.Trim()).Where(m => m.Length > 0).ToList();
            var missing = new List<string>();
            foreach (string monster in monsters)
            {
                List<MonsterOut> spawns = V3Spawns(monster);
                if (spawns.Count == 0) { missing.Add($"{monster} (no such monster)"); continue; }
                bool drops = spawns.Any(s => (s.Loot ?? _lootByModel.GetValueOrDefault(s.Model)) is { } t && _lootTables.TryGetValue(t, out var list) && list.Any(d => d.Item == key));
                if (!drops) missing.Add(monster);
            }
            if (row.Confidence == "low")
            {
                V3Note("items", $"{NameOf(key)} ({key}): '{from}' is a name guess [low] ({row.Text("notes")}): not applied"
                    + (missing.Count < monsters.Count ? "" : "; none of those monsters drops it"));
                continue;
            }
            if (!HandHasGoods(key) && _goodsSources.ContainsKey(key)) _goodsSources[key] += $" | obtained: {from} (v3 {Cite(row)})";
            else V3Note("items", $"{NameOf(key)} ({key}): obtained {from} ({Cite(row)}); hand-made goods record, source not rewritten");
            if (missing.Count == 0) V3Confirmed("items");
            else V3Conflict("items", $"{NameOf(key)} ({key}): research says '{from}' but the loot of {string.Join(", ", missing)} lacks it");
            V3Applied("items");
        }
    }

    // ----------------------------------------------------------------- discoveries

    /// <summary>Dungeon and island birth places (IGG) as the nearest port of the world map [low].</summary>
    private static readonly Dictionary<string, string> V3RegionPorts = new(StringComparer.OrdinalIgnoreCase)
    {
        ["Pyramid"] = "Alexander", ["Mallorca"] = "Barcelona", ["Mallorca Caves"] = "Barcelona", ["Crete Island"] = "Athens",
        ["Double Axe Labyrinth"] = "Athens", ["Goree Island Dungeon"] = "Dakar", ["Madagascar"] = "Mozambique", ["Taj Mahal"] = "Bombay",
        ["Borobudur Temple Compounds"] = "Semarang", ["Shogun's Residence"] = "Edo",
    };

    /// <summary>discoveries_found_v3: IGG grade and birth place of 117 monster discoveries, no coordinates. The client grade
    /// (finding_*.ini [high]) stays; a spot the generator still guesses ("spot near X ... [low]") moves near the birth-place port
    /// with the same deterministic rule (BuildDiscoveries), still [low] (region only).</summary>
    private void ApplyV3Discoveries(ResearchV3Tables w)
    {
        var ports = _ports.Where(p => p.Map > 0 && _scenes.ContainsKey(p.Map)).ToList();
        foreach (ResearchRow row in w.Discoveries)
        {
            string name = row.Text("name").Trim();
            string region = Regex.Replace(row.Text("location_description"), @"^birth place:\s*", "").Trim();
            string alias = V3MonsterAliases.GetValueOrDefault(name, name);
            var hits = _discoveries.Where(d => Norm(d.Name) == Norm(alias) || Norm(d.Name) == Norm(name)
                || (name.EndsWith("s", StringComparison.Ordinal) && Norm(d.Name) == Norm(name[..^1]))).ToList();
            if (hits.Count == 0) { V3Note("discoveries", $"{name} ({region}): no discovery of that name"); continue; }
            int? grade = Whole(row.Text("grade"));
            foreach (DiscoveryOut d in hits.Where(d => grade is int g && g != d.Grade))
                V3Conflict("discoveries", $"{d.Name}: IGG grade {grade} vs client finding_{d.Category}.ini grade {d.Grade}: client kept");
            string? place = FindPlace(region) is { } found && ports.Any(p => p.Place == found) ? found
                : V3RegionPorts.TryGetValue(region, out string? mapped) && FindPlace(mapped) is { } port ? port : null;
            if (place == null) { V3Note("discoveries", $"{name}: birth place '{region}' is no port of the world map: spot kept"); continue; }
            PortOut target = ports.First(p => p.Place == place);
            bool viaMap = V3RegionPorts.ContainsKey(region) && FindPlace(region) == null;
            foreach (DiscoveryOut d in hits)
            {
                Match guessed = Regex.Match(d.Source, @"spot near ([^(;]+?) \(region band \d+ for grade \d+\) \[low\]");
                if (!guessed.Success) { V3Note("discoveries", $"{d.Name}: spot already from research ({region} kept as note)"); continue; }
                if (guessed.Groups[1].Value.Trim() == place) { V3Confirmed("discoveries"); d.Source += $"; birth place {region}: v3 {Cite(row)}"; continue; }
                var rng = new Random(d.Id);
                SceneInfo? offshore = d.Category == "conch" ? OffshoreOf(target.Place) : null;
                double angle = rng.NextDouble() * Math.PI * 2;
                float x, z;
                int scene = target.Map;
                if (offshore != null)
                {
                    scene = offshore.Id;
                    float dist = 40f + (float)rng.NextDouble() * 80f;
                    x = offshore.SpawnX + dist * (float)Math.Sin(angle);
                    z = offshore.SpawnZ + dist * (float)Math.Cos(angle);
                }
                else
                {
                    float dist = 60f + (float)rng.NextDouble() * 160f;
                    x = target.X + dist * (float)Math.Sin(angle);
                    z = target.Z + dist * (float)Math.Cos(angle);
                }
                (d.Scene, d.X, d.Z) = (scene, R2(x), R2(z));
                d.Source = d.Source.Replace(guessed.Value,
                    $"spot near {place} (IGG birth place '{region}'{(viaMap ? ", nearest port" : "")}: v3 {Cite(row)}; no coordinates) [low]");
                V3Applied("discoveries");
            }
        }
    }

    // ----------------------------------------------------------------- quests

    private static readonly Regex SourcedRewards = new(@"\[(?:high|medium)\][^|]*?rewards '|rewards \([^)]*\): research|rewards confirmed by research|rewards v3 ", RegexOptions.Compiled);
    private static readonly Regex GuessedRewardsV3 = new(@"(?:rewards|counts and rewards)(?: from the wiki capped to 2x the goods' value)? \[(?:low|estimate)\]", RegexOptions.Compiled);

    /// <summary>Rows the v3 report itself calls ambiguous: notes only.</summary>
    private static readonly HashSet<int> V3AmbiguousQuests = new() { 85101, 63207 };

    /// <summary>Silver at or above this in one quest is read as a typo of the sheet (74102 "80,000,000"): kept as a note.</summary>
    private const int V3SilverTypo = 50_000_000;

    private sealed record V3Reward(int? Silver, int? Experience, string? Skill, SortedDictionary<string, int> Extra, int? Reputation, int? Amity,
        List<QuestItemOut> Items, bool Choice, List<string> Notes);

    private static string? V3Skill(string text)
    {
        Match m = Regex.Match(text, @"\bSKILL_[A-Z_]+");
        if (m.Success) return ResearchSkills.GetValueOrDefault(m.Value, m.Value);
        if (Regex.IsMatch(text, "eloquence", RegexOptions.IgnoreCase)) return "SKILL_SPEECHCRAFT";
        if (Regex.IsMatch(text, "maneuver|voyage", RegexOptions.IgnoreCase)) return "SKILL_NAVIGATE";
        if (Regex.IsMatch(text, "sea ?battle", RegexOptions.IgnoreCase)) return "SKILL_SEABATTLE";
        return null;
    }

    /// <summary>"Battle Hat Drawing x1; Telescope x1", "10 baskets of Dates", "Drawing of level 1 (a, b, c)" (choose one),
    /// "title X" (not modelled), "with Norway-5" (amity with another nation: not modelled).</summary>
    private (List<QuestItemOut> Items, bool Choice, List<string> Notes) V3Items(string cell)
    {
        var items = new List<QuestItemOut>();
        var notes = new List<string>();
        bool choice = false;
        foreach (string raw in cell.Split(';'))
        {
            string part = raw.Trim();
            if (part.Length == 0) continue;
            if (Regex.IsMatch(part, @"^title\b", RegexOptions.IgnoreCase)) { notes.Add($"'{part}' (titles are not modelled)"); continue; }
            if (Regex.IsMatch(part, @"^with \w+\s*[-+]\d+$", RegexOptions.IgnoreCase)) { notes.Add($"amity '{part}' (another nation: not modelled)"); continue; }
            Match set = Regex.Match(part, @"^Drawing of level \d+ \((.+)\)$", RegexOptions.IgnoreCase);
            if (set.Success)
            {
                var options = set.Groups[1].Value.Split(',').Select(o => o.Trim()).ToList();
                var keys = options.Select(o => (Name: o, Key: V3ItemKey(o))).ToList();
                if (keys.All(k => k.Key != null && KnownItem(k.Key)) && keys.Count > 1)
                {
                    foreach (var k in keys) items.Add(new QuestItemOut { Name = k.Key!, Amount = 1, Choice = true });
                    choice = true;
                }
                else notes.Add($"choice '{part}': {string.Join(", ", keys.Where(k => k.Key == null || !KnownItem(k.Key)).Select(k => k.Name))} not a server item");
                continue;
            }
            Match baskets = Regex.Match(part, @"^(\d+)\s+(?:baskets?|boxes|crates?|bottles?)\s+of\s+(.+)$", RegexOptions.IgnoreCase);
            Match counted = Regex.Match(part, @"^(.*?)(?:\s*x\s*(\d+))?$");
            string name = baskets.Success ? baskets.Groups[2].Value.Trim() : counted.Groups[1].Value.Trim();
            int amount = baskets.Success ? int.Parse(baskets.Groups[1].Value) : counted.Groups[2].Success ? int.Parse(counted.Groups[2].Value) : 1;
            string? key = V3ItemKey(name);
            if (key == null || !KnownItem(key)) { notes.Add($"'{part}' not a server item"); continue; }
            items.Add(new QuestItemOut { Name = key, Amount = amount });
        }
        // A choice set alone: the Choice marks are not needed (every reward is in the set).
        if (choice && items.All(i => i.Choice == true)) foreach (QuestItemOut i in items) i.Choice = null;
        return (items, choice, notes);
    }

    private V3Reward V3QuestReward(ResearchRow row)
    {
        var notes = new List<string>();
        string skillText = row.Text("experience_skill");
        int? exp = Whole(row.Text("experience"));
        var extra = new SortedDictionary<string, int>(StringComparer.Ordinal);
        string? skill = V3Skill(skillText);
        if (Regex.IsMatch(skillText, @"\beach\b", RegexOptions.IgnoreCase) && exp is int each)
        {
            // "sea battle/eloquence/voyage +5000 each": the first is Experience, the others SkillRewards.
            var skills = skillText.Split('/').Select(V3Skill).Where(s => s != null).Select(s => s!).Distinct().ToList();
            skill = skills.FirstOrDefault();
            foreach (string s in skills.Skip(1)) extra[s] = each;
        }
        string notesText = row.Text("notes");
        int? amity = null;
        if (Regex.IsMatch(notesText, @"\bno amity\b", RegexOptions.IgnoreCase)) amity = 0;
        else if (Regex.Match(notesText, @"\b(?:AM(?:\s+[A-Za-z]+)?\s*\+|amity \+)(\d+)") is { Success: true } am) amity = int.Parse(am.Groups[1].Value);
        (List<QuestItemOut> items, bool choice, List<string> itemNotes) = V3Items(row.Text("items"));
        notes.AddRange(itemNotes);
        // A row that lists experience or items but no silver pays no silver (72401 "3500 eloquence and 10 baskets of Dates").
        int? silver = Whole(row.Text("silver")) ?? (exp != null || row.Text("items").Length > 0 ? 0 : null);
        return new V3Reward(silver, exp, skill, extra, Whole(row.Text("reputation")), amity, items, choice, notes);
    }

    /// <summary>quests_found_v3: rewards by quest id (the rows were matched to the sheets by city block and order). A quest whose
    /// rewards are still [low]/[estimate] takes the sheet values; a quest with sourced rewards keeps them (differences are
    /// conflicts) and only gets what it lacks (items, skill experience, amity).</summary>
    private void ApplyV3Quests(ResearchV3Tables w)
    {
        foreach (ResearchRow row in w.Quests)
        {
            string idText = row.Text("quest_id");
            if (idText.Contains(';') || row.Text("quest_name").EndsWith("(chain)", StringComparison.Ordinal)) continue; // ApplyV3Chains
            if (!int.TryParse(idText, out int id) || _quests.FirstOrDefault(q => q.Id == id) is not { } quest)
            {
                V3Note("quests", $"{idText} '{row.Text("quest_name")}': no quest with that id");
                continue;
            }
            if (row.Text("silver").Length == 0 && row.Text("experience").Length == 0 && row.Text("reputation").Length == 0 && row.Text("items").Length == 0)
            {
                V3Note("quests", $"{id} '{quest.Name}': not found in the sheets ({Regex.Replace(row.Text("notes"), @"\s+", " ")})");
                continue;
            }
            if (V3AmbiguousQuests.Contains(id))
            {
                V3Note("quests", $"{id} '{quest.Name}': ambiguous sheet row (S {row.Text("silver")}, R {row.Text("reputation")}, items '{row.Text("items")}'; {row.Text("notes")}): not applied");
                continue;
            }
            if (Norm(quest.Name) != Norm(row.Text("quest_name"))) V3Note("quests", $"{id}: research name '{row.Text("quest_name")}' vs '{quest.Name}' (matched by id)");
            V3Reward r = V3QuestReward(row);
            foreach (string n in r.Notes) V3Note("quests", $"{id} '{quest.Name}': reward {n}");
            ApplyV3Reward(quest, r, Cite(row), "quests", $"matched by id ({row.Text("notes").Split(';')[0].Trim()})");
        }
    }

    /// <summary>Puts one research reward on a quest under the override rules; returns a short change list for reports.</summary>
    private string ApplyV3Reward(QuestOut quest, V3Reward r, string cite, string domain, string how)
    {
        bool guessed = !SourcedRewards.IsMatch(quest.Source);
        var changes = new List<string>();
        var diffs = new List<string>();
        int? silver = r.Silver, rep = r.Reputation;
        if (silver is >= V3SilverTypo)
        {
            V3Note(domain, $"{quest.Id} '{quest.Name}': research silver {silver:N0} read as a typo of the sheet (guard {V3SilverTypo:N0}): kept {quest.Gold:N0}");
            silver = null;
        }
        if (rep is < 0)
        {
            V3Note(domain, $"{quest.Id} '{quest.Name}': research reputation {rep} (a loss) is not modelled for quest rewards: kept {quest.Reputation}");
            rep = null;
        }
        void Field(string label, int? research, int ours, Action<int> set)
        {
            if (research is not int v || v == ours) return;
            if (guessed || ours == 0) { set(v); changes.Add($"{label} {ours}->{v}"); }
            else diffs.Add($"{label} {v} vs {ours}");
        }
        Field("silver", silver, quest.Gold, v => quest.Gold = v);
        bool expFilled = false;
        if (r.Experience is int exp && exp > 0 && (exp != quest.Experience || (r.Skill != null && r.Skill != quest.Skill)))
        {
            if (guessed || quest.Experience == 0)
            {
                changes.Add($"EXP {quest.Experience} {quest.Skill}->{exp} {r.Skill ?? quest.Skill}");
                quest.Experience = exp;
                if (r.Skill != null) quest.Skill = r.Skill;
                expFilled = true;
            }
            else diffs.Add($"EXP {exp} {r.Skill} vs {quest.Experience} {quest.Skill}");
        }
        if (r.Extra.Count > 0 && (guessed || expFilled))
        {
            quest.SkillRewards ??= new SortedDictionary<string, int>(StringComparer.Ordinal);
            foreach ((string s, int v) in r.Extra) if (s != quest.Skill) { quest.SkillRewards[s] = v; changes.Add($"{s} +{v}"); }
        }
        Field("reputation", rep, quest.Reputation, v => quest.Reputation = v);
        if (r.Amity is int amity && amity != quest.Amity)
        {
            if (guessed || quest.Amity == 0) { changes.Add($"amity {quest.Amity}->{amity}"); quest.Amity = amity; }
            else diffs.Add($"amity {amity} vs {quest.Amity}");
        }
        if (r.Items.Count > 0)
        {
            var old = quest.RewardItems ?? new List<QuestItemOut>();
            bool same = old.Count == r.Items.Count && old.All(o => r.Items.Any(n => n.Name == o.Name && n.Amount == o.Amount));
            if (old.Count == 0)
            {
                quest.RewardItems = r.Items;
                if (r.Choice) quest.RewardChoice = true;
                changes.Add((r.Choice ? "choose one of " : "items ") + string.Join(", ", r.Items.Select(i => $"{NameOf(i.Name)} x{i.Amount}")));
            }
            else if (!same) diffs.Add($"items {string.Join(", ", r.Items.Select(i => $"{NameOf(i.Name)} x{i.Amount}"))} vs {string.Join(", ", old.Select(i => $"{NameOf(i.Name)} x{i.Amount}"))}");
        }
        if (diffs.Count > 0) V3Conflict(domain, $"{quest.Id} '{quest.Name}': research {string.Join("; ", diffs)} ({cite}): kept the sourced values");
        if (changes.Count == 0)
        {
            if (diffs.Count == 0) V3Confirmed(domain);
            if (guessed) quest.Source = GuessedRewardsV3.Replace(quest.Source, $"rewards confirmed by {cite}", 1);
            return "";
        }
        string text = $"rewards v3 ({string.Join(", ", changes)}): {cite} {how}";
        if (guessed && GuessedRewardsV3.IsMatch(quest.Source)) quest.Source = GuessedRewardsV3.Replace(quest.Source, text, 1);
        else quest.Source += (guessed ? "; " : "; filled by ") + text;
        V3Applied(domain);
        return string.Join(", ", changes);
    }

    // ----------------------------------------------------------------- story chains

    /// <summary>
    /// Story chains whose sheet stages (story_chain_stages_v3) differ in number from our quest ids (one id per journal step).
    /// Stages map in order and proportionally: stage i of k goes to id ceil(i*n/k) of n, so the last stage pays on the last id
    /// and stages that land on one id add up. A choose-one stage between currency bundles cannot be expressed (RewardChoice
    /// chooses items only) and is skipped. Chains with alternative branches or a name that does not match stay notes.
    /// </summary>
    private static readonly (int First, string[] Stages, string? NotesOnly)[] V3Chains =
    {
        (504, new[] { "Great Footprints - Mystic Girl from Barcelona", "Great Footprints - Real or Fake Logbook", "Great Footprints - The treasure of Pirates", "Great Footprints - The family's proof", "Great Footprints - The greatest navigator" }, null),
        (513, new[] { "Helpless Love - Lovers' Letter", "Helpless Love - Attend the Ball in Nicola Family", "Helpless Love - Unfortunate Injured", "Helpless Love - The ultimate result" }, null),
        (515, new[] { "Fall in love with a stranger - Search for lover", "Fall in love with a stranger - Political marriage", "Fall in love with a stranger - Love will find a way" }, null),
        (510, new[] { "The alliance with Britain - Convincing the minion of Queen", "The alliance with Britain - Queen's regret" }, null),
        (521, new[] { "The reason for inferior wine - Investigate the truth", "The reason for inferior wine - Buy grapes at high price", "The reason for inferior wine - The revenge of Abel" }, null),
        (522, new[] { "Expansion of hunting witch action - I am really not a witch", "Expansion of hunting witch action - The cost of false accusation" }, null),
        (523, new[] { "Bordeaux grapes - A girl's longing", "Bordeaux grapes - Villain's trick", "Bordeaux grapes - A girl's longing (2)" }, null),
        (533, new[] { "Evil transaction - Murderer", "Evil transaction - Rescue" }, null),
        (532, new[] { "The Worries of Martini Family - Death of Brother", "The Worries of Martini Family - Rampant Pirates" }, null),
        (545, new[] { "The Treasure of Genghis Khan - Clue", "The Treasure of Genghis Khan - Search" }, null),
        (520, new[] { "Opening new sea route - The wish of Dagama" }, null),
        (528, new[] { "The secret of the pyramid - Search for Book of Death" }, null),
        (527, new[] { "Seek for rare treasure" }, null),
        (526, new[] { "Change of fate" }, null),
        (518, new[] { "Valuable Artwork" }, null),
        (503, new[] { "Get medicine to treat wounds for the warriors" }, "one stage, a choice between two currency bundles (A or B); 503 already has the 17173 [high] reward"),
        (530, new[] { "Ambition to Venice - Choice", "Ambition to Venice - Raising military funds", "Ambition to Venice - Request for reinforcement" }, "'Raising military funds' and 'Request for reinforcement' are alternative endings (opposite amity, different titles), not consecutive stages"),
        (544, new[] { "Comprehensive war of Europe - Mediation", "Comprehensive war of Europe - Alliance", "Comprehensive war of Europe - Treasure (Britain)", "Comprehensive war of Europe - Prepare for war", "Comprehensive war of Europe - Treasure (Spain)" }, "'Treasure (Britain)' and 'Treasure (Spain)' are alternative branches and 3 of the 5 stages are currency choices"),
        (546, new[] { "Revival of Mongolia - The invasion of Shogun", "Revival of Mongolia - Defend Seoul" }, "both stages are currency choices (C pays 50,000,000 silver)"),
        (512, new[] { "Strengthen the tax of the affiliated nations - Combat violence against violence" }, "one stage, a choice between three currency bundles"),
        (529, new[] { "The legend of Crete Island - The proof of hero" }, "one stage, a choice between three currency bundles"),
        (535, new[] { "Tears of the bullfighter" }, "one stage, a choice between two currency bundles"),
        (516, new[] { "The story of Caroline" }, "the sheet's 516 is 'The story of Caroline' (ours 'The story of Jarolim') and lists two rewards, the second only 'when other scenario tasks are done'"),
    };

    private void ApplyV3Chains(ResearchV3Tables w)
    {
        var stages = w.Stages.GroupBy(s => s.Text("stage_name")).ToDictionary(g => g.Key, g => g.First(), StringComparer.Ordinal);
        var used = new HashSet<string>(StringComparer.Ordinal);
        foreach (ResearchRow chainRow in w.Quests.Where(r => r.Text("quest_id").Contains(';') || r.Text("quest_name").EndsWith("(chain)", StringComparison.Ordinal)))
        {
            var ids = chainRow.Text("quest_id").Split(';').Select(s => int.TryParse(s.Trim(), out int v) ? v : 0).Where(v => v > 0).ToList();
            int first = ids[0] >= 1_000_000 ? ids[0] / 10000 : ids[0];
            if (first == 503 && !ids.Contains(503)) ids.Insert(0, 503);
            var quests = ids.Select(i => _quests.FirstOrDefault(q => q.Id == i)).ToList();
            string chainName = chainRow.Text("quest_name");
            var def = V3Chains.FirstOrDefault(c => c.First == first);
            if (def.Stages == null) { V3Note("chains", $"{chainName} ({ids.Count} ids): no stage mapping defined"); continue; }
            foreach (string s in def.Stages) used.Add(s);
            var missingStages = def.Stages.Where(s => !stages.ContainsKey(s)).ToList();
            if (missingStages.Count > 0) { V3Note("chains", $"{chainName}: stage(s) {string.Join(", ", missingStages)} not in story_chain_stages_v3.csv"); continue; }
            if (quests.Any(q => q == null)) { V3Note("chains", $"{chainName}: quest id(s) {string.Join(", ", ids.Where((_, i) => quests[i] == null))} not found"); continue; }
            int n = ids.Count, k = def.Stages.Length;
            if (def.NotesOnly != null)
            {
                V3Note("chains", $"{chainName} ({k} stage(s), {n} ids): not mapped: {def.NotesOnly}");
                _v3Chains.Add(new { Chain = chainName, Ids = ids, Stages = def.Stages, Mapping = "notes only: " + def.NotesOnly });
                continue;
            }
            // stage i (0-based) -> id index ceil((i+1)*n/k)-1
            var byQuest = new SortedDictionary<int, List<ResearchRow>>();
            foreach ((string stage, int i) in def.Stages.Select((s, i) => (s, i)))
            {
                int at = (int)Math.Ceiling((i + 1) * (double)n / k) - 1;
                if (!byQuest.TryGetValue(at, out var list)) byQuest[at] = list = new List<ResearchRow>();
                list.Add(stages[def.Stages[i]]);
            }
            var mapping = new List<string>();
            foreach ((int at, List<ResearchRow> rows) in byQuest)
            {
                QuestOut quest = quests[at]!;
                var parts = rows.Select(r => (Row: r, Reward: V3StageReward(r))).ToList();
                foreach (var p in parts.Where(p => p.Reward == null))
                    V3Note("chains", $"{chainName}: stage '{p.Row.Text("stage_name")}' is a choice between currency bundles ({p.Row.Text("rewards_as_in_sheet")}): not expressible, skipped");
                var paying = parts.Where(p => p.Reward != null).ToList();
                if (paying.Count == 0) { mapping.Add($"{quest.Id}: (choice stage skipped)"); continue; }
                V3Reward sum = V3SumRewards(paying.Select(p => p.Reward!).ToList());
                foreach (string note in sum.Notes) V3Note("chains", $"{quest.Id} '{quest.Name}': {note}");
                string cite = string.Join(" + ", paying.Select(p => Cite(p.Row)));
                string stageNames = string.Join(" + ", paying.Select(p => $"'{p.Row.Text("stage_name")}'"));
                string changed = ApplyV3Reward(quest, sum, cite, "chains", $"stage {stageNames} -> id {at + 1}/{n} (stages {k}, mapped in order, proportionally)");
                mapping.Add($"{quest.Id}: {stageNames}{(changed.Length > 0 ? " (" + changed + ")" : " (kept)")}");
            }
            _v3Chains.Add(new { Chain = chainName, Ids = ids, Stages = def.Stages, Mapping = string.Join("; ", mapping) });
        }
        foreach (ResearchRow stage in w.Stages.Where(s => !used.Contains(s.Text("stage_name"))))
            V3Note("chains", $"stage '{stage.Text("stage_name")}' (sheet id {stage.Text("sheet_id")}): no chain of ours listed for it ({stage.Text("rewards_as_in_sheet")})");
    }

    /// <summary>A sheet stage reward "SB+80000 E+80000 V+100000 S+78000 R+150 AM Greece+5, Accurate Gun, title X"; null for a
    /// choice between bundles ("A: ... / B: ...").</summary>
    private V3Reward? V3StageReward(ResearchRow row)
    {
        string text = row.Text("rewards_as_in_sheet").Trim();
        if (text.StartsWith("A/B:", StringComparison.Ordinal)) text = text[4..].Trim();
        if (Regex.IsMatch(text, @"(?:^|[\s;/])[A-E]:")) return null;
        if (text is "(blank)" or "") return null;
        var notes = new List<string>();
        int silver = 0, rep = 0;
        var skills = new SortedDictionary<string, int>(StringComparer.Ordinal);
        foreach (Match m in Regex.Matches(text, @"(?<![A-Za-z])(SB|E|V|S|R)\+(\d+)"))
        {
            int v = int.Parse(m.Groups[2].Value);
            switch (m.Groups[1].Value)
            {
                case "S": silver += v; break;
                case "R": rep += v; break;
                case "E": skills["SKILL_SPEECHCRAFT"] = skills.GetValueOrDefault("SKILL_SPEECHCRAFT") + v; break;
                case "V": skills["SKILL_NAVIGATE"] = skills.GetValueOrDefault("SKILL_NAVIGATE") + v; break;
                case "SB": skills["SKILL_SEABATTLE"] = skills.GetValueOrDefault("SKILL_SEABATTLE") + v; break;
            }
        }
        int? amity = null;
        foreach (Match m in Regex.Matches(text, @"AM\s+([A-Za-z ]+?)\s*([+-])(\d+)"))
        {
            int v = int.Parse(m.Groups[3].Value) * (m.Groups[2].Value == "-" ? -1 : 1);
            if (v > 0 && amity == null && v <= 50) amity = v;
            else notes.Add($"amity {m.Groups[1].Value.Trim()} {m.Groups[2].Value}{m.Groups[3].Value} not modelled (one amity per quest, gains up to 50)");
        }
        var items = new List<QuestItemOut>();
        foreach (string raw in text.Split(','))
        {
            string part = Regex.Replace(raw, @"(?<![A-Za-z])(SB|E|V|S|R)\+\d+|AM\s+[A-Za-z ]+?\s*[+-]\d+(\(sic\))?", "").Trim();
            part = Regex.Replace(part, @"^(?:item|a)\s+", "", RegexOptions.IgnoreCase).Trim();
            if (part.Length == 0) continue;
            if (Regex.IsMatch(part, @"^title\b", RegexOptions.IgnoreCase)) { notes.Add($"'{part}' (titles are not modelled)"); continue; }
            if (V3ItemKey(part) is { } key && KnownItem(key)) items.Add(new QuestItemOut { Name = key, Amount = 1 });
            else notes.Add($"reward '{part}' not a server item");
        }
        // The largest skill bundle is the Experience; the others SkillRewards.
        string? main = skills.OrderByDescending(s => s.Value).ThenBy(s => s.Key, StringComparer.Ordinal).Select(s => s.Key).FirstOrDefault();
        var extra = new SortedDictionary<string, int>(skills.Where(s => s.Key != main).ToDictionary(s => s.Key, s => s.Value), StringComparer.Ordinal);
        // The stage lists the whole reward: no "S+" means no silver.
        return new V3Reward(silver, main == null ? null : skills[main], main, extra, rep > 0 ? rep : null, amity, items, false, notes);
    }

    private static V3Reward V3SumRewards(List<V3Reward> parts)
    {
        if (parts.Count == 1) return parts[0];
        var skills = new SortedDictionary<string, int>(StringComparer.Ordinal);
        foreach (V3Reward p in parts)
        {
            if (p.Skill != null && p.Experience is int e) skills[p.Skill] = skills.GetValueOrDefault(p.Skill) + e;
            foreach ((string s, int v) in p.Extra) skills[s] = skills.GetValueOrDefault(s) + v;
        }
        string? main = skills.OrderByDescending(s => s.Value).ThenBy(s => s.Key, StringComparer.Ordinal).Select(s => s.Key).FirstOrDefault();
        int? Sum(Func<V3Reward, int?> f) => parts.Any(p => f(p) != null) ? parts.Sum(p => f(p) ?? 0) : null;
        return new V3Reward(Sum(p => p.Silver), main == null ? null : skills[main], main,
            new SortedDictionary<string, int>(skills.Where(s => s.Key != main).ToDictionary(s => s.Key, s => s.Value), StringComparer.Ordinal),
            Sum(p => p.Reputation), parts.Select(p => p.Amity).FirstOrDefault(a => a != null), parts.SelectMany(p => p.Items).ToList(), false,
            parts.SelectMany(p => p.Notes).ToList());
    }

    // ----------------------------------------------------------------- rules

    /// <summary>The 22 rules of the 17173 newbie guide against data/game/rules.json, generated data and server code.</summary>
    private void ApplyV3Rules(ResearchV3Tables w)
    {
        var lumber = _recipes.Where(r => r.Category == "SKILL_LUMBER" && r.Ingredients.Count == 1 && Regex.IsMatch(NameOf(r.Ingredients[0].Name), @"\blog$", RegexOptions.IgnoreCase)).ToList();
        foreach (ResearchRow row in w.Rules)
        {
            string topic = row.Text("topic"), rule = row.Text("rule");
            (string kind, string mapping) = (topic, rule) switch
            {
                ("warehouse", var r) when r.StartsWith("base capacity") => ("confirms", "rules.json Economy.WarehouseLoad 500 / WarehouseSlots 18"),
                ("warehouse", var r) when r.StartsWith("expansion price") => ("confirms", "rules.json Economy.WarehouseLoadPrice 500 silver per load (sold in lots, WarehouseLoadLots); there the slots do not grow, rows of slots are ours"),
                ("warehouse", var r) when r.StartsWith("extra warehouses") => ("none", "the server keeps one warehouse per character (no per-city warehouses)"),
                ("bank", var r) when r.StartsWith("safe-deposit") => ("conflict", "rules.json Economy.SharedStorageSlots 240 without a load limit (account storage [server]) vs 120 slots / 50,000 weight: kept"),
                ("bank", var r) when r.StartsWith("interest") => ("confirms", "the server pays no interest (no setting)"),
                ("tools", _) => ("confirms", "ClientSession.Repair WearFloor: a gathering tool stops at 1 DFG (vc.woniu cjwt [medium])"),
                ("smelting", _) => ("confirms", "generated recipes.json: smelting takes 3 ores (makingitem.ini [high]) and never fails (SuccessPercent 0); stamina per smelt: no server setting"),
                ("lumber processing", _) => ("applied", $"generated recipes.json: {lumber.Count} log->timber recipes take 3 logs (makingitem.ini [high]) and now never fail (SuccessPercent 0, as smelting); stamina: no server setting"),
                ("sewing", _) => ("confirms", "generated recipes.json: Level 1 Cloth <- 5 Linen, Level 2 Cloth <- 5 Rabbit hair (makingitem.ini [high])"),
                ("planting", _) => ("none", "no crop growth timer in the server (fields are gathered like other nodes)"),
                ("stamina", _) => ("confirms", "rules.json Character.PotionPerSecond 5 / PotionPerHealingLevel 1"),
                ("skills", var r) when r.StartsWith("total skills") => ("confirms", "skills.json (17 skills), rules.json Skills.PhaseOneCap 31 / PhaseTwoCap 100"),
                ("skills", var r) when r.StartsWith("special-skill") => ("confirms", "rules.json Skills.LevelsPerStuntPoint 4"),
                ("skills", var r) when r.StartsWith("special skills learnable") => ("confirms", "the newbie-city tutors' stunt cap 3 (skills.json Tutors)"),
                ("ships", _) => ("confirms", "seanpcs.json OverloadPercent 70"),
                ("sea battle", var r) when r.StartsWith("boarding retry") => ("none", "no grapple retry cooldown in the server"),
                ("sea battle", var r) when r.StartsWith("auto-exit") => ("none", "no melee auto-exit delay setting"),
                ("peerage", _) => ("confirms", "rules.json Nobility.Titles: 12 titles above the untitled rank = 13 ranks"),
                ("prison", _) => ("none", "PvpRules prison time only; release does not lower the noble rank"),
                ("trade", _) => ("confirms", "rules.json Skills.EloquenceExperiencePerProfit (eloquence EXP from the trade profit)"),
                ("figurehead", _) => ("none", "no figurehead upgrade at the shipyard"),
                ("death", _) => ("confirms", "rules.json Character.DeathReputationLossPercent 3 (17173 zt2-1 [high])"),
                _ => ("none", "no server setting"),
            };
            if (kind == "applied")
                foreach (var recipe in lumber.Where(r => r.SuccessPercent != 0))
                {
                    recipe.SuccessPercent = 0;
                    recipe.Source += $"; log processing never fails: v3 {Cite(row)}";
                }
            _v3Rules.Add(new { Topic = topic, Rule = rule, Value = row.Text("value"), Result = kind, Mapping = mapping, Source = Cite(row) });
            switch (kind)
            {
                case "confirms": V3Confirmed("rules"); break;
                case "applied": V3Applied("rules"); break;
                case "conflict": V3Conflict("rules", $"{topic}: {rule} = {row.Text("value")}: {mapping} ({Cite(row)})"); break;
                default: V3Note("rules", $"{topic}: {rule} = {row.Text("value")}: {mapping}"); break;
            }
        }
    }
}
