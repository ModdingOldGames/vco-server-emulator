using System.Globalization;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace OpenVCO.ContentGen;

/// <summary>
/// The official Chinese site of the game, vc.woniu.com (航海世纪, Snail), read through Wayback snapshots of 2007-2009
/// (data/game/research-070/woniu, pages_read.csv: every page with its snapshot date). The 2j developer guide (©2007/2008:
/// equipment and item tables, crafting, ship classes and ship gear, discoveries by grade, skills and stunts), the 2008 feature
/// sections and the event pages; the 2026 live site only for its version list (later era). Chinese 2005-2009 rows are medium
/// trust (AGENTS.md: usually the same numbers as 0.70); rows of a later snapshot or a later version (era "later") never change
/// data. Runs after the v6 pass, before the BBO pass and the refit:
/// - items: a generated article whose stats are still an estimate takes the Snail stats; a sourced one and the hand-made
///   0.70 client values (data/game/itemprops.json) are only compared; a weapon of level 20 or less with attack 25+ is rejected;
/// - ship gear: the same rule (cannons, rams, grappling hooks);
/// - recipes, ship classes (data/game/ships.json) and the client's makingitem.ini recipes: compared only;
/// - discoveries: a guessed spot moves to the Snail coordinates (the v5 identity check first), a placed one is compared;
/// - monsters: a fitted HP or an unsourced stat of the same level takes the Snail value (then the refit sees the point);
/// - quests, NPCs, rules, version dates: compared or listed (research070.json Woniu).
/// Counts: summary.json "0.70 research woniu ..."; details: research070.json Woniu. docs/content-sources.md.
/// </summary>
public sealed partial class Generator
{
    private readonly SortedDictionary<string, int> _wnApplied = new(StringComparer.Ordinal);
    private readonly SortedDictionary<string, int> _wnConfirmed = new(StringComparer.Ordinal);
    private readonly SortedDictionary<string, List<string>> _wnNotes = new(StringComparer.Ordinal);
    private readonly SortedDictionary<string, List<string>> _wnConflicts = new(StringComparer.Ordinal);
    private readonly SortedDictionary<string, int> _wnTables = new(StringComparer.Ordinal);
    private readonly List<object> _wnRules = new();
    private readonly List<object> _wnPatches = new();
    private readonly List<object> _wnItems = new();

    private static readonly string[] WnDomains = { "items", "ship gear", "recipes", "discoveries", "ships", "monsters", "quests", "npcs", "rules", "patches" };

    private void WnApplied(string domain, int n = 1) => _wnApplied[domain] = _wnApplied.GetValueOrDefault(domain) + n;
    private void WnConfirmed(string domain, int n = 1) => _wnConfirmed[domain] = _wnConfirmed.GetValueOrDefault(domain) + n;

    private void WnNote(string domain, string text)
    {
        if (!_wnNotes.TryGetValue(domain, out List<string>? list)) _wnNotes[domain] = list = new List<string>();
        list.Add(text);
    }

    private void WnConflict(string domain, string text)
    {
        if (!_wnConflicts.TryGetValue(domain, out List<string>? list)) _wnConflicts[domain] = list = new List<string>();
        list.Add(text);
    }

    private object WoniuReport() => new
    {
        Tables = _wnTables,
        Applied = _wnApplied,
        Confirmed = _wnConfirmed,
        Conflicts = _wnConflicts,
        Notes = _wnNotes,
        Items = _wnItems,
        Rules = _wnRules,
        Versions = _wnPatches,
    };

    /// <summary>A woniu CSV as research rows (table name: file stem + "_woniu").</summary>
    private List<ResearchRow> WnTable(string folder, string file)
    {
        string path = Path.Combine(folder, file);
        var rows = new List<ResearchRow>();
        if (!File.Exists(path)) return rows;
        List<List<string>> cells = ResearchWorld070Tables.ReadCsv(File.ReadAllText(path, Encoding.UTF8).TrimStart('﻿'));
        if (cells.Count == 0) return rows;
        List<string> header = cells[0].Select(h => h.Trim()).ToList();
        string table = Path.GetFileNameWithoutExtension(file) + "_woniu";
        for (int i = 1; i < cells.Count; i++)
        {
            if (cells[i].Count < 2) continue;
            var row = new SortedDictionary<string, string>(StringComparer.Ordinal);
            for (int c = 0; c < header.Count; c++) row[header[c]] = c < cells[i].Count ? cells[i][c].Trim() : "";
            rows.Add(new ResearchRow(table, rows.Count, JsonSerializer.SerializeToElement(row)));
        }
        _wnTables[table] = rows.Count;
        return rows;
    }

    /// <summary>Snapshots of 2010 or later, and rows of a later version (era "later"), are listed, never applied (AGENTS.md).</summary>
    private static bool WnTrusted(ResearchRow row)
    {
        if (row.Text("era").StartsWith("later", StringComparison.OrdinalIgnoreCase)) return false;
        Match year = Regex.Match(row.Text("snapshot"), @"^(20\d\d)");
        return !year.Success || int.Parse(year.Groups[1].Value, CultureInfo.InvariantCulture) <= 2009;
    }

    private static string WnCite(ResearchRow row) => Cite(row) + $" (snapshot {row.Text("snapshot")})";

    /// <summary>"40+5" -> 40 (the base value; "+N" is the gain per rank/refine step, not modelled).</summary>
    private static int? WnBase(string text) => Regex.Match(text, @"^\s*(\d+)") is { Success: true } m ? int.Parse(m.Groups[1].Value, CultureInfo.InvariantCulture) : null;

    /// <summary>An article key for a row: the key cell (first known of "a/b"), else the Chinese name (mapped.ini).</summary>
    private string? WnItemKey(ResearchRow row, string keyColumn = "item_key", string cnColumn = "chinese_name")
    {
        foreach (string k in row.Text(keyColumn).Split('/', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
            if (KnownItem(k)) return k;
        string cn = Regex.Replace(row.Text(cnColumn), @"\s+", "");
        return cn.Length > 0 && KeyOfChinese(cn) is { } key && KnownItem(key) ? key : null;
    }

    private void ApplyResearchWoniu070()
    {
        string folder = Path.Combine(_gameFolder, "research-070", "woniu");
        if (!Directory.Exists(folder)) { _notes.Add("0.70 research woniu (research-070/woniu/*.csv) missing: not applied"); return; }
        WnItems(WnTable(folder, "items_found.csv"));
        WnShipGear(WnTable(folder, "ship_gear_found.csv"));
        WnRecipes(WnTable(folder, "recipes_found.csv"));
        WnDiscoveries(WnTable(folder, "discoveries_found.csv"));
        WnShips(WnTable(folder, "ships_found.csv"));
        WnMonsters(WnTable(folder, "monsters_found.csv"));
        WnQuests(WnTable(folder, "quests_found.csv"));
        WnNpcs(WnTable(folder, "npcs_found.csv"));
        WnRulesAndVersions(WnTable(folder, "rules_found.csv"), WnTable(folder, "patches_found.csv"));
        WnTable(folder, "pages_read.csv");
        foreach (string domain in WnDomains)
            _notes.Add($"0.70 research woniu {domain}: {_wnApplied.GetValueOrDefault(domain)} applied, {_wnConfirmed.GetValueOrDefault(domain)} confirmed, "
                + $"{_wnConflicts.GetValueOrDefault(domain)?.Count ?? 0} conflict(s), {_wnNotes.GetValueOrDefault(domain)?.Count ?? 0} note(s)");
    }

    // ----------------------------------------------------------------- items

    private static readonly (string Column, string Prop, string Label)[] WnItemStats =
    {
        ("attack", "AddAT", "attack"), ("defence", "AddDF", "defence"), ("hit", "AddHitRatio", "hit"), ("dodge", "AddDodgeRatio", "dodge"),
        ("hp", "AddMaxHP", "HP"), ("sp", "AddMaxSP", "SP"), ("load", "AddMaxLoad", "load"), ("need_skill_level", "NeedSkillLevel", "skill level"),
    };

    /// <summary>Stats still guessed: the v6 rule plus the part-2 ladder interpolations ("interpolated / extrapolated / re-derived ... [estimate]").</summary>
    private static readonly Regex WnEstimatedStats = new(@"stats estimate|stats: [^|;]*\[estimate\]|quality variant of [^|;]*\[low\]|catalogue guess \[estimate\]|(?:interpolated|extrapolated|re-derived)[^|;]*\[estimate\]", RegexOptions.Compiled);

    private int? WnOurs(string key, string prop)
    {
        if (HandHasProps(key))
            return _handProps.GetProperty(key).TryGetProperty(prop, out JsonElement v) && v.ValueKind == JsonValueKind.Number ? (int)Math.Round(v.GetDouble()) : null;
        return _itemProps.TryGetValue(key, out Dictionary<string, object>? props) && props.TryGetValue(prop, out object? o)
            ? (int)Math.Round(Convert.ToDouble(o is JsonElement je ? je.GetDouble() : o, CultureInfo.InvariantCulture)) : null;
    }

    /// <summary>
    /// items_found_woniu (2j guide "装备道具", snapshots 2007-11 - 2008-06: clothes, hats, jewellery, weapons by series, tools,
    /// drawings). Resolved by key or Chinese name. Hand-made articles (0.70 client values) and sourced stats are compared;
    /// estimated stats of a generated article take the Snail value (requirement levels are compared only: the 0.70 client is the
    /// IGG English one). Rank gear "+N" gains and special effects are listed.
    /// </summary>
    private void WnItems(List<ResearchRow> rows)
    {
        var unresolved = new List<string>();
        int later = 0;
        foreach (ResearchRow row in rows)
        {
            string label = row.Text("chinese_name") + (row.Text("english_name").Length > 0 ? $" ({row.Text("english_name")})" : "");
            if (!WnTrusted(row)) { later++; continue; }
            string? key = WnItemKey(row);
            if (key == null) { unresolved.Add(label); continue; }
            int? attack = WnBase(row.Text("attack"));
            int? need = WnBase(row.Text("need_skill_level"));
            if (attack is >= 25 && need is <= 20 && row.Text("need_skill").StartsWith("SKILL_", StringComparison.Ordinal) && !row.Text("need_rank").Any(char.IsDigit))
            {
                WnNote("items", $"{label} {key}: attack {attack} at skill level {need}: a strong early weapon, rejected (AGENTS.md) ({WnCite(row)})");
                _wnItems.Add(new { Item = label, Key = key, Result = "rejected: strong early weapon", Source = WnCite(row) });
                continue;
            }
            bool hand = HandHasProps(key);
            Dictionary<string, object>? props = hand ? null : _itemProps.GetValueOrDefault(key);
            if (!hand && props == null) { unresolved.Add($"{label} ({key}: no props)"); continue; }
            string source = _goodsSources.GetValueOrDefault(key) ?? "";
            bool estimated = !hand && WnEstimatedStats.IsMatch(source) && !source.Contains("stats researched", StringComparison.Ordinal)
                && !source.Contains("v6 stats", StringComparison.Ordinal);
            var applied = new List<string>();
            var diffs = new List<string>();
            int same = 0;
            foreach ((string column, string prop, string name) in WnItemStats)
            {
                int? theirs = WnBase(row.Text(column));
                if (theirs == null) continue;
                int? ours = WnOurs(key, prop);
                if (ours == theirs || (ours == null && theirs == 0)) { same++; continue; }
                if (estimated && prop != "NeedSkillLevel" && (props!.ContainsKey("AddAT") || props.ContainsKey("AddDF") || props.ContainsKey("NeedSkill")))
                {
                    if (applied.Count == 0) _itemProps[key] = props = new Dictionary<string, object>(props);
                    props[prop] = theirs.Value;
                    applied.Add($"{name} {(ours?.ToString(CultureInfo.InvariantCulture) ?? "-")}->{theirs}");
                    continue;
                }
                diffs.Add($"{name} {theirs} vs ours {(ours?.ToString(CultureInfo.InvariantCulture) ?? "-")}" + (prop == "NeedSkillLevel" ? " (requirement: compared only)" : ""));
            }
            string extra = row.Text("other_stats");
            if (applied.Count > 0)
            {
                _goodsSources[key] = source + (source.Length > 0 ? " | " : "") + $"woniu stats {string.Join(", ", applied)} (were the estimate): {WnCite(row)}";
                WnApplied("items");
            }
            if (diffs.Count > 0)
                WnConflict("items", $"{label} {key}: {string.Join(", ", diffs)} ({(hand ? "hand-made 0.70 client values" : "sourced stats")} kept; {WnCite(row)})");
            else if (applied.Count == 0) WnConfirmed("items");
            _wnItems.Add(new
            {
                Item = label, Key = key, Result = applied.Count > 0 ? "applied: " + string.Join(", ", applied) : diffs.Count > 0 ? "conflict (kept)" : $"confirmed ({same} value(s))",
                Extra = extra.Length > 0 ? extra : null, Source = WnCite(row),
            });
        }
        if (unresolved.Count > 0)
            WnNote("items", $"{unresolved.Count} Snail article(s) with no 0.70 server article (later or Chinese-only items, rank gear the 0.70 namelist names differently): {string.Join(", ", unresolved)}");
        if (later > 0) WnNote("items", $"{later} later-era row(s): listed only");
    }

    // ----------------------------------------------------------------- ship gear

    private static readonly (string Column, string Prop, string Label)[] WnGearStats =
    {
        ("attack", "AT", "attack"), ("range", "Flight", "range"), ("fire_angle", "FireAngle", "fire angle"), ("reload_ms", "ShotTime", "reload ms"),
        ("ram_power", "S/BumpPower", "ramming force"), ("hook_range", "GrappleRange", "grappling range"),
    };

    /// <summary>A guessed ship-gear value: the "range 20+2L" hook rule [low] and other "[low]" ladders of the gear builder.</summary>
    private static readonly Regex WnGearGuess = new(@"range 20\+2L|level by GameFAQs shipyard order \[low\]", RegexOptions.Compiled);

    /// <summary>
    /// ship_gear_found_woniu (2j "船只装备": cannons, rams, hooks, ship armour, figureheads, mines, shot). Cannons and rams are
    /// compared with the 0.70 client / sourced values; the grappling range of the hooks (all 10 in the guide) replaces the
    /// guessed "20+2L" ladder [low] (the session keeps its own minimum reach, Pvp.GrappleReach). Armour, figurehead and mine
    /// values the server has no field for are listed.
    /// </summary>
    private void WnShipGear(List<ResearchRow> rows)
    {
        int listed = 0;
        var unresolved = new List<string>();
        foreach (ResearchRow row in rows)
        {
            string label = row.Text("chinese_name") + (row.Text("english_name").Length > 0 ? $" ({row.Text("english_name")})" : "");
            if (!WnTrusted(row)) { listed++; continue; }
            string? key = WnItemKey(row);
            if (key == null) { unresolved.Add(label); continue; }
            bool hand = HandHasProps(key);
            Dictionary<string, object>? props = hand ? null : _itemProps.GetValueOrDefault(key);
            if (!hand && props == null) { unresolved.Add($"{label} ({key}: no props)"); continue; }
            string source = _goodsSources.GetValueOrDefault(key) ?? "";
            var applied = new List<string>();
            var diffs = new List<string>();
            bool any = false;
            foreach ((string column, string prop, string name) in WnGearStats)
            {
                int? theirs = WnBase(row.Text(column));
                if (theirs == null) continue;
                int? ours = WnOurs(key, prop);
                if (ours == null && !(prop == "GrappleRange" && props != null && props.ContainsKey("ShipArmType"))) continue;
                any = true;
                if (ours == theirs) continue;
                if (!hand && prop == "GrappleRange" && WnGearGuess.IsMatch(source))
                {
                    if (applied.Count == 0) _itemProps[key] = props = new Dictionary<string, object>(props!);
                    props![prop] = theirs.Value;
                    applied.Add($"{name} {(ours?.ToString(CultureInfo.InvariantCulture) ?? "-")}->{theirs}");
                    continue;
                }
                diffs.Add($"{name} {theirs} vs ours {ours}");
            }
            if (applied.Count > 0)
            {
                _goodsSources[key] = source + (source.Length > 0 ? " | " : "") + $"woniu {string.Join(", ", applied)} (was the guessed ladder): {WnCite(row)}";
                WnApplied("ship gear");
            }
            if (diffs.Count > 0) WnConflict("ship gear", $"{label} {key}: {string.Join(", ", diffs)} ({(hand ? "0.70 client values" : "sourced")} kept; {WnCite(row)})");
            else if (applied.Count == 0 && any) WnConfirmed("ship gear");
            else if (!any) listed++;
        }
        if (listed > 0) WnNote("ship gear", $"{listed} row(s) with values the server has no field for (armour damage reduction, figurehead bonuses, mine blast, shot kinds): listed in ship_gear_found.csv");
        if (unresolved.Count > 0) WnNote("ship gear", $"{unresolved.Count} Snail article(s) with no server article: {string.Join(", ", unresolved)}");
    }

    // ----------------------------------------------------------------- recipes

    /// <summary>
    /// recipes_found_woniu (2j "采集合成", 2008-03: ship armour, figureheads, cannons, hats, weapons, potions, clothes, materials):
    /// compared with the client's makingitem.ini recipes (skill level, ingredients by Chinese name). Never changes a recipe.
    /// </summary>
    private void WnRecipes(List<ResearchRow> rows)
    {
        var unresolved = new List<string>();
        foreach (ResearchRow row in rows)
        {
            string product = row.Text("product_cn");
            string? key = WnItemKey(row, "product_key", "product_cn");
            List<RecipeOut> recipes = key == null ? new() : _recipes.Where(r => r.Name == key).ToList();
            if (recipes.Count == 0) { unresolved.Add(product + (key != null ? $" ({key})" : "")); continue; }
            RecipeOut recipe = recipes[0];
            var diffs = new List<string>();
            if (Whole(row.Text("skill_level")) is int level && level != recipe.SkillLevel) diffs.Add($"skill level {level} vs ours {recipe.SkillLevel}");
            var theirs = new SortedDictionary<string, int>(StringComparer.Ordinal);
            var unknown = new List<string>();
            foreach (string part in row.Text("materials_cn").Split(new[] { '，', ',', '、', ';' }, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
            {
                Match m = Regex.Match(part, @"^(.+?)\s*[x×]?\s*(\d+)\s*个?$");
                string name = m.Success ? m.Groups[1].Value.Trim() : part;
                int amount = m.Success ? int.Parse(m.Groups[2].Value, CultureInfo.InvariantCulture) : 1;
                if (KeyOfChinese(name) is { } mk && KnownItem(mk)) theirs[mk] = theirs.GetValueOrDefault(mk) + amount;
                else unknown.Add(name);
            }
            var ours = recipe.Ingredients.GroupBy(i => i.Name).ToDictionary(g => g.Key, g => g.Sum(i => i.Amount), StringComparer.Ordinal);
            foreach ((string mk, int amount) in theirs)
                if (ours.GetValueOrDefault(mk) != amount) diffs.Add($"{NameOf(mk) ?? mk} x{amount} vs ours x{ours.GetValueOrDefault(mk)}");
            foreach ((string mk, int amount) in ours)
                if (!theirs.ContainsKey(mk) && unknown.Count == 0) diffs.Add($"ours also {NameOf(mk) ?? mk} x{amount}");
            if (unknown.Count > 0) WnNote("recipes", $"{product} ({NameOf(key!) ?? key}): material(s) with no server article: {string.Join(", ", unknown)} ({WnCite(row)})");
            if (diffs.Count > 0) WnConflict("recipes", $"{product} ({NameOf(key!) ?? key}): {string.Join("; ", diffs)} (makingitem.ini kept; {WnCite(row)})");
            else WnConfirmed("recipes");
        }
        if (unresolved.Count > 0) WnNote("recipes", $"{unresolved.Count} product(s) with no recipe of the server: {string.Join(", ", unresolved)}");
    }

    // ----------------------------------------------------------------- discoveries

    /// <summary>
    /// discoveries_found_woniu (2j "发现物" grade pages, 2008-01: grade 6 and grade 9 with world-map coordinates). Matched by the
    /// Chinese name (mapped.ini) to our discovery, the v5 rule: the coordinate system is checked first against spots already
    /// placed (identity if most pairs lie within 20); a guessed spot moves, a placed one more than 30 away is a conflict.
    /// </summary>
    private void WnDiscoveries(List<ResearchRow> rows)
    {
        var ports = _ports.Where(p => p.Map > 0 && _scenes.ContainsKey(p.Map)).ToList();
        var matched = new List<(ResearchRow Row, List<DiscoveryOut> Hits, float X, float Z)>();
        var unknown = new List<string>();
        foreach (ResearchRow row in rows)
        {
            if (!WnTrusted(row)) continue;
            string cn = row.Text("chinese_name");
            string? key = ChineseNames().GetValueOrDefault(cn);
            string? english = key != null ? NameOf(key) : null;
            var hits = _discoveries.Where(d => (key != null && d.Key == key) || (english != null && Norm(d.Name) == Norm(english))).ToList();
            if (hits.Count == 0) { unknown.Add(cn + (english != null ? $" ({english})" : "")); continue; }
            if (row.Text("x") is not { Length: > 0 } xs || row.Text("y") is not { Length: > 0 } ys
                || !float.TryParse(xs, NumberStyles.Float, CultureInfo.InvariantCulture, out float x) || !float.TryParse(ys, NumberStyles.Float, CultureInfo.InvariantCulture, out float z))
            {
                WnConfirmed("discoveries");
                continue;
            }
            if (Whole(row.Text("grade")) is int grade && hits.All(d => d.Grade != grade))
                WnConflict("discoveries", $"{hits[0].Name}: grade {grade} on the Snail page vs ours {hits[0].Grade} (kept; {WnCite(row)})");
            matched.Add((row, hits, x, z));
        }
        var pairs = matched.SelectMany(m => m.Hits.Where(d => !GuessedSpot.IsMatch(d.Source)).Select(d => MathF.Sqrt((d.X - m.X) * (d.X - m.X) + (d.Z - m.Z) * (d.Z - m.Z)))).ToList();
        int within = pairs.Count(p => p <= 20f);
        bool identity = pairs.Count > 0 && within * 2 >= pairs.Count;
        WnNote("discoveries", $"coordinate check: {within} of {pairs.Count} named pairs within 20 of a spot already placed: {(identity ? "identity (Snail x, y = our world-map X, Z)" : "not the identity: nothing placed")}");
        if (unknown.Count > 0) WnNote("discoveries", $"{unknown.Count} Snail discovery name(s) with no discovery of ours: {string.Join(", ", unknown)}");
        if (!identity) return;
        var done = new HashSet<int>();
        foreach ((ResearchRow row, List<DiscoveryOut> hits, float x, float z) in matched)
        {
            PortOut? near = ports.OrderBy(p => (p.X - x) * (p.X - x) + (p.Z - z) * (p.Z - z)).ThenBy(p => p.Place, StringComparer.Ordinal).FirstOrDefault();
            float distance = near == null ? float.MaxValue : MathF.Sqrt((near.X - x) * (near.X - x) + (near.Z - z) * (near.Z - z));
            foreach (DiscoveryOut d in hits)
            {
                if (!done.Add(d.Id)) continue;
                Match guessed = GuessedSpot.Match(d.Source);
                if (!guessed.Success)
                {
                    float apart = MathF.Sqrt((d.X - x) * (d.X - x) + (d.Z - z) * (d.Z - z));
                    if (apart > 30f) WnConflict("discoveries", $"{d.Name}: Snail spot ({x}, {z}) is {apart:0} from ours ({d.X}, {d.Z}): kept ({WnCite(row)})");
                    else WnConfirmed("discoveries");
                    continue;
                }
                if (near == null || distance > 600f) { WnNote("discoveries", $"{d.Name}: ({x}, {z}) is {distance:0} from the nearest port: not placed"); continue; }
                d.Scene = near.Map;
                (d.X, d.Z) = (R2(x), R2(z));
                d.Source = d.Source.Replace(guessed.Value, $"spot ({x}, {z}) on the world map near {near.Place}: woniu {WnCite(row)} (identity)");
                WnApplied("discoveries");
            }
        }
    }

    // ----------------------------------------------------------------- ships

    private static readonly Dictionary<string, int> WnShipKinds = new(StringComparer.Ordinal) { ["warship"] = 0, ["merchant"] = 1, ["assault"] = 2 };

    /// <summary>
    /// ships_found_woniu (2j "船只类型", 2008-05: the three rebuild lines with pilot and rebuild requirements, ports, materials,
    /// sail power, load, sailors, turning, hull, sail and cannon slots): compared with the hand-made classes of data/game/ships.json
    /// (Kind 0 war, 1 merchant, 2 assault; tier = line position). Never changes them. The guide's 横帆 is our "Triangular" and
    /// its 纵帆 our "Square" (the field names of ships.json follow the client's ini, the values line up).
    /// </summary>
    private void WnShips(List<ResearchRow> rows)
    {
        string path = Path.Combine(_gameFolder, "ships.json");
        if (!File.Exists(path)) return;
        using JsonDocument doc = JsonDocument.Parse(File.ReadAllText(path), new JsonDocumentOptions { CommentHandling = JsonCommentHandling.Skip, AllowTrailingCommas = true });
        var classes = doc.RootElement.GetProperty("Classes").EnumerateArray()
            .ToDictionary(c => (c.GetProperty("Kind").GetInt32(), c.GetProperty("Tier").GetInt32()), c => c.Clone());
        (string Column, string Field)[] fields = { ("square_sail", "Triangular"), ("fore_aft_sail", "Square"), ("load", "Load"), ("sailors", "Sailors"), ("turning", "Turning"), ("hull", "Hull"), ("sail", "Sail"), ("cannons", "Cannons") };
        foreach (ResearchRow row in rows)
        {
            if (!WnTrusted(row)) continue;
            if (!WnShipKinds.TryGetValue(row.Text("kind"), out int kind) || Whole(row.Text("tier")) is not int tier) continue;
            string label = row.Text("chinese_name") + (row.Text("english_name").Length > 0 ? $" ({row.Text("english_name")})" : "");
            if (!classes.TryGetValue((kind, tier), out JsonElement c)) { WnNote("ships", $"{label}: {row.Text("kind")} tier {tier} has no class in ships.json ({WnCite(row)})"); continue; }
            var diffs = new List<string>();
            foreach ((string column, string field) in fields)
                if (Whole(row.Text(column)) is int theirs && c.TryGetProperty(field, out JsonElement v) && v.GetInt32() != theirs)
                    diffs.Add($"{field} {theirs} vs ours {v.GetInt32()}");
            if (diffs.Count > 0) WnConflict("ships", $"{label} ({row.Text("kind")} tier {tier}): {string.Join(", ", diffs)} (ships.json kept; {WnCite(row)})");
            else WnConfirmed("ships");
        }
    }

    // ----------------------------------------------------------------- monsters

    /// <summary>
    /// monsters_found_woniu. Sea captains (2j "船长NPC": smuggler, raider, armed-ship, trader and navy captains with their
    /// boarding-fight HP/attack/defence/hit/dodge and blueprint drops, 2008-06): the land data has no spawn for them; each line is
    /// checked against the 2007 captain HP fit (LandHpFit.Family070Base: HP / fit at the same attack and defence) and listed as a
    /// candidate fit point (the fit itself is offline, tools/analysis). Land monsters: a fitted HP (V5HpEstimated) or an
    /// unsourced stat of the same level takes the Snail value [medium]; other differences are conflicts.
    /// </summary>
    private void WnMonsters(List<ResearchRow> rows)
    {
        var captains = new List<string>();
        var ratios = new List<double>();
        var unknown = new SortedSet<string>(StringComparer.Ordinal);
        foreach (ResearchRow row in rows)
        {
            string cn = row.Text("chinese_name"), en = row.Text("english_name");
            string label = cn + (en.Length > 0 ? $" ({en})" : "");
            int? hp = Whole(row.Text("hp")), attack = Whole(row.Text("attack")), defence = Whole(row.Text("defence"));
            if (row.Text("kind").Contains("captain", StringComparison.Ordinal))
            {
                if (hp is int h && attack is int a && defence is int d && a > 0)
                {
                    double ratio = h / LandHpFit.Family070Base(a, d);
                    ratios.Add(ratio);
                    captains.Add($"{label} grade {row.Text("level")}: HP {h}, Atk {a}, Def {d} = {ratio.ToString("0.00", CultureInfo.InvariantCulture)} x the captain fit");
                }
                continue;
            }
            if (!WnTrusted(row)) { WnNote("monsters", $"{label}: later-era row, listed ({WnCite(row)})"); continue; }
            List<MonsterOut> spawns = en.Length > 0 ? SpawnsNamed(en) : new();
            if (spawns.Count == 0 && MonsterOfChinese(cn) is { } byCn) spawns = SpawnsNamed(byCn);
            if (spawns.Count == 0) { unknown.Add(label); continue; }
            MonsterOut m = spawns[0];
            int? level = Whole(row.Text("level"));
            bool sameLevel = level == null || level == m.Level;
            bool statsSourced = Regex.IsMatch(m.Source, @"level, attack, defence, accuracy, dodge[^;]*|\[(?:high|medium)\][^;]*(?:attack|defence)|Atk/Def/Acc/Dod match", RegexOptions.IgnoreCase);
            var applied = new List<string>();
            var diffs = new List<string>();
            if (level is int lv && lv != m.Level) diffs.Add($"level {m.Level} vs {lv}");
            if (hp is int theirsHp && theirsHp != m.Hp)
            {
                if (sameLevel && V5HpEstimated(m))
                {
                    foreach (MonsterOut s in spawns) s.Hp = theirsHp;
                    applied.Add($"HP {m.Hp}->{theirsHp}");
                }
                else diffs.Add($"HP {m.Hp} vs {theirsHp}");
            }
            void Stat(string label2, string column, int ours, Action<MonsterOut, int> set)
            {
                if (Whole(row.Text(column)) is not int v || v == ours) return;
                if (statsSourced || !sameLevel) diffs.Add($"{label2} {ours} vs {v}");
                else { foreach (MonsterOut s in spawns) set(s, v); applied.Add($"{label2} {ours}->{v}"); }
            }
            Stat("attack", "attack", m.Attack, (s, v) => s.Attack = v);
            Stat("defence", "defence", m.Defence, (s, v) => s.Defence = v);
            Stat("hit", "hit", m.Hit, (s, v) => s.Hit = v);
            Stat("dodge", "dodge", m.Dodge, (s, v) => s.Dodge = v);
            if (Whole(row.Text("kill_exp")) is int exp && exp != m.KillExp) diffs.Add($"kill EXP {m.KillExp} vs {exp}");
            if (applied.Count > 0)
            {
                string hpText = applied.FirstOrDefault(a => a.StartsWith("HP ", StringComparison.Ordinal)) is { } hpApplied ? $"HP {hp} [medium]: " : "";
                foreach (MonsterOut s in spawns) s.Source += $"; woniu {hpText}{string.Join(", ", applied)}: {WnCite(row)}";
                WnApplied("monsters");
            }
            if (diffs.Count > 0) WnConflict("monsters", $"{label}: Snail {string.Join(", ", diffs)} ({WnCite(row)}): kept ours");
            else if (applied.Count == 0) WnConfirmed("monsters");
        }
        if (captains.Count > 0)
            WnNote("monsters", $"{captains.Count} sea-captain line(s) (boarding fights; no land spawn), HP over the 2007 captain fit: median "
                + $"{Median(ratios).ToString("0.00", CultureInfo.InvariantCulture)} (min {ratios.Min().ToString("0.00", CultureInfo.InvariantCulture)}, max {ratios.Max().ToString("0.00", CultureInfo.InvariantCulture)}); "
                + "candidate points for tools/analysis/land_monster_hp_fit.py, not refitted here: " + string.Join("; ", captains));
        if (unknown.Count > 0) WnNote("monsters", $"no monster of that name: {string.Join(", ", unknown)}");
    }

    // ----------------------------------------------------------------- quests, NPCs

    /// <summary>quests_found_woniu: Snail task pages (2j "任务大全" not yet read by v3-v6). A row naming a quest id is compared with
    /// our rewards (never applied: Chinese reward texts are the 2007 build's, our quest board follows the 0.70 task.ini); others listed.</summary>
    private void WnQuests(List<ResearchRow> rows)
    {
        foreach (ResearchRow row in rows)
        {
            string label = row.Text("chinese_name") + (row.Text("english_name").Length > 0 ? $" ({row.Text("english_name")})" : "");
            QuestOut? quest = Whole(row.Text("quest_id")) is int id ? _quests.FirstOrDefault(q => q.Id == id) : null;
            if (quest == null) { WnNote("quests", $"{label}: {row.Text("rewards_en")} [{row.Text("giver")}] ({WnCite(row)})"); continue; }
            var diffs = new List<string>();
            if (Whole(row.Text("silver")) is int silver && silver != quest.Gold) diffs.Add($"silver {silver} vs ours {quest.Gold}");
            if (Whole(row.Text("experience")) is int exp && exp != quest.Experience) diffs.Add($"EXP {exp} vs ours {quest.Experience}");
            if (diffs.Count > 0) WnConflict("quests", $"{quest.Id} {label}: {string.Join(", ", diffs)} (kept; {WnCite(row)})");
            else WnConfirmed("quests");
        }
    }

    /// <summary>npcs_found_woniu: identifiers (鉴定师), tutors and function NPCs by city from the 2j guide: matched to our NPCs by
    /// English name and place (confirmed) or listed.</summary>
    private void WnNpcs(List<ResearchRow> rows)
    {
        var missing = new List<string>();
        foreach (ResearchRow row in rows)
        {
            string en = row.Text("english_name"), place = row.Text("city_en");
            bool found = en.Length > 0 && _npcs.Any(n => Norm(n.Name) == Norm(en) && (place.Length == 0 || PlaceOfScene(n.Scene) == place));
            if (found) WnConfirmed("npcs");
            else missing.Add($"{row.Text("chinese_name")} ({(en.Length > 0 ? en : "?")}, {row.Text("role")}, {(place.Length > 0 ? place : row.Text("city_cn"))})");
        }
        if (missing.Count > 0) WnNote("npcs", $"{missing.Count} NPC(s) not matched to a server NPC of that name and place: {string.Join("; ", missing)}");
    }

    // ----------------------------------------------------------------- rules, versions

    /// <summary>rules_found_woniu (guide texts: gathering, smelting, planting, stunts, guilds, prison, storms, profession start)
    /// and patches_found_woniu (dated version pages 2007-2009; the 2026 site's version list, later era): listed in
    /// research070.json Woniu.Rules / Woniu.Versions, never applied (the server's rules are checked against them by hand).</summary>
    private void WnRulesAndVersions(List<ResearchRow> rules, List<ResearchRow> versions)
    {
        foreach (ResearchRow row in rules)
        {
            _wnRules.Add(new { Topic = row.Text("topic"), Rule = row.Text("rule_en"), Value = row.Text("value"), Era = WnTrusted(row) ? "cn 2005-2009" : "later", Source = WnCite(row) });
        }
        foreach (ResearchRow row in versions)
            _wnPatches.Add(new { Date = row.Text("date"), Version = row.Text("version_cn"), English = row.Text("version_en"), Era = WnTrusted(row) ? "cn 2005-2009" : "later", Content = row.Text("content_en"), Source = WnCite(row) });
        if (rules.Count > 0) WnNote("rules", $"{rules.Count} rule row(s) listed (research070.json Woniu.Rules)");
        if (versions.Count > 0) WnNote("patches", $"{versions.Count} dated version row(s) listed (research070.json Woniu.Versions)");
    }
}
