using System.Globalization;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace OpenVCO.ContentGen;

/// <summary>
/// The Japanese fan wiki voyagecenturywiki.com (PukiWiki 1.4.7, Wayback snapshots of Oct 2008 - Jan 2010; page
/// "Last-modified" dates 2008-10 .. 2009-09: the Snail JP service from its 2008 closed beta, a trusted 2008-09 era).
/// data/game/research-070/vcwiki holds text tables (pages_read, quests_found, items_found, discoveries_found).
/// It is a different wiki from voyagecentury.fandom.com (no shared pages), so nothing here replaces a fandom value.
/// Runs after the other research passes, before the refit. Applied only where ours is still an estimate:
/// the instructor (tutor) quest rewards that were the board-audit guess ("rewards by level N ... [server, board audit]")
/// or the 2011 IGG guide [low]; the attack / skill / hit of crafted weapon quality variants that were copies of the base
/// weapon [low]; the price of the gathering tools ([low]); the grappling-hook range (20+2L [low] -> 10). Everything else is
/// confirmed or listed as a conflict/note (research070.json VcWiki); hand-made data (data/game/*.json) is only compared.
/// Later-era gear the wiki lists (the 35-attack "新兵の銃" starter gun, the dragon battle falchions) is never applied.
/// </summary>
public sealed partial class Generator
{
    private readonly SortedDictionary<string, int> _vwApplied = new(StringComparer.Ordinal);
    private readonly SortedDictionary<string, int> _vwConfirmed = new(StringComparer.Ordinal);
    private readonly SortedDictionary<string, List<string>> _vwNotes = new(StringComparer.Ordinal);
    private readonly SortedDictionary<string, List<string>> _vwConflicts = new(StringComparer.Ordinal);
    private readonly SortedDictionary<string, int> _vwTables = new(StringComparer.Ordinal);

    private static readonly string[] VwDomains = { "quests", "alliance quests", "weapons", "tools", "ship parts", "discoveries" };

    private void VwApplied(string domain) => _vwApplied[domain] = _vwApplied.GetValueOrDefault(domain) + 1;
    private void VwConfirmed(string domain) => _vwConfirmed[domain] = _vwConfirmed.GetValueOrDefault(domain) + 1;

    private void VwNote(string domain, string text)
    {
        if (!_vwNotes.TryGetValue(domain, out List<string>? list)) _vwNotes[domain] = list = new List<string>();
        list.Add(text);
    }

    private void VwConflict(string domain, string text)
    {
        if (!_vwConflicts.TryGetValue(domain, out List<string>? list)) _vwConflicts[domain] = list = new List<string>();
        list.Add(text);
    }

    private object VcWikiReport() => new
    {
        Tables = _vwTables,
        Applied = _vwApplied,
        Confirmed = _vwConfirmed,
        Conflicts = _vwConflicts,
        Notes = _vwNotes,
    };

    /// <summary>A vcwiki CSV as research rows (table name: file stem + "_vw").</summary>
    private List<ResearchRow> VwTable(string folder, string file)
    {
        string path = Path.Combine(folder, file);
        var rows = new List<ResearchRow>();
        if (!File.Exists(path)) return rows;
        List<List<string>> cells = ResearchWorld070Tables.ReadCsv(File.ReadAllText(path, Encoding.UTF8).TrimStart('﻿'));
        if (cells.Count == 0) return rows;
        List<string> header = cells[0].Select(h => h.Trim()).ToList();
        string table = Path.GetFileNameWithoutExtension(file) + "_vw";
        for (int i = 1; i < cells.Count; i++)
        {
            if (cells[i].Count < 2) continue;
            var row = new SortedDictionary<string, string>(StringComparer.Ordinal);
            for (int c = 0; c < header.Count; c++) row[header[c]] = c < cells[i].Count ? cells[i][c].Trim() : "";
            rows.Add(new ResearchRow(table, rows.Count, JsonSerializer.SerializeToElement(row)));
        }
        _vwTables[table] = rows.Count;
        return rows;
    }

    /// <summary>"research table #line (voyagecenturywiki.com 'page', last-modified date) [medium]".</summary>
    private static string VwCite(ResearchRow row) =>
        $"research {row.Table} #{row.Index + 2} (voyagecenturywiki.com '{row.Text("page_title")}', last-modified {row.Text("last_modified")}) [medium]";

    private void ApplyResearchVcWiki070()
    {
        string folder = Path.Combine(_gameFolder, "research-070", "vcwiki");
        if (!Directory.Exists(folder)) { _notes.Add("0.70 research vcwiki (research-070/vcwiki/*.csv) missing: not applied"); return; }
        List<ResearchRow> quests = VwTable(folder, "quests_found.csv");
        VwInstructorQuests(quests.Where(r => r.Text("kind") == "instructor").ToList());
        VwAllianceQuests(quests.Where(r => r.Text("kind") == "alliance").ToList());
        List<ResearchRow> items = VwTable(folder, "items_found.csv");
        VwWeapons(items.Where(r => r.Text("category") == "weapon").ToList());
        VwTools(items.Where(r => r.Text("category") == "tool").ToList());
        VwShipParts(items.Where(r => r.Text("category") == "ship part").ToList());
        List<ResearchRow> discoveries = VwTable(folder, "discoveries_found.csv");
        VwNote("discoveries", $"{discoveries.Count} discovery rows (land/sea, level, proof, appraisal silver/reputation, sea coordinates) listed only: Japanese names, no key map");
        VwTable(folder, "pages_read.csv");
        foreach (string domain in VwDomains)
            _notes.Add($"0.70 research vcwiki {domain}: {_vwApplied.GetValueOrDefault(domain)} applied, {_vwConfirmed.GetValueOrDefault(domain)} confirmed, "
                + $"{_vwConflicts.GetValueOrDefault(domain)?.Count ?? 0} conflict(s), {_vwNotes.GetValueOrDefault(domain)?.Count ?? 0} note(s)");
    }

    // ----------------------------------------------------------------- quests

    /// <summary>The board-audit reward guess, or a 2011 IGG guide reward matched by id ([low]).</summary>
    private static readonly Regex VwGuessedReward = new(
        @"rewards by level [^;\[]*\[server, board audit\]|rewards v4 \([^)]*\): research quests_found_v4 #\d+ \([^)]*\([^)]*\)\) \[low\] matched by id",
        RegexOptions.Compiled);

    private static string VwShow(QuestOut q) =>
        $"silver {q.Gold}, EXP {q.Experience} {q.Skill ?? "-"}{(q.SkillRewards is { Count: > 0 } x ? " + " + string.Join(", ", x.Select(k => $"{k.Key} {k.Value}")) : "")}, reputation {q.Reputation}";

    /// <summary>
    /// Instructor quests (the 2008-09 skill pages and the Labour alliance page, mapped by hand to our ids 201-258/401-428).
    /// A guessed reward with a wiki EXP figure takes the wiki's silver and EXP (reputation 0: the tables give none); rows
    /// whose reward is items only (seeds, pets, boxes, drawings) or "-" are listed. A sourced reward is compared.
    /// </summary>
    private void VwInstructorQuests(List<ResearchRow> rows)
    {
        foreach (ResearchRow row in rows)
        {
            if (!int.TryParse(row.Text("quest_id"), out int id) || _quests.FirstOrDefault(q => q.Id == id) is not { } quest)
            {
                VwNote("quests", $"{row.Text("quest_id")} {row.Text("quest_name_jp")}: no server quest ({VwCite(row)})");
                continue;
            }
            int? silver = Whole(row.Text("silver")), exp = Whole(row.Text("experience"));
            string skill = row.Text("experience_skill");
            string extra = row.Text("notes").Length > 0 ? $" ({row.Text("notes")})" : "";
            if (exp is not > 0 || skill.Length == 0)
            {
                VwNote("quests", $"{id} '{quest.Name}': wiki reward '{row.Text("reward_jp")}' (no EXP figure) vs ours {VwShow(quest)}{extra} ({VwCite(row)}): kept");
                continue;
            }
            Match guess = VwGuessedReward.Match(quest.Source);
            if (guess.Success)
            {
                string was = VwShow(quest);
                quest.Gold = silver ?? 0;
                quest.Experience = exp.Value;
                quest.Skill = skill;
                quest.SkillRewards = null;
                quest.Reputation = 0;
                string text = $"rewards (vcwiki 2008-09: {VwShow(quest)}; was {was}): {VwCite(row)}";
                quest.Source = quest.Source.Remove(guess.Index, guess.Length).Insert(guess.Index, text);
                VwApplied("quests");
                if (extra.Length > 0) VwNote("quests", $"{id} '{quest.Name}': applied{extra}");
                continue;
            }
            var diffs = new List<string>();
            if (silver is int s && s != quest.Gold) diffs.Add($"silver {s} vs {quest.Gold}");
            if (quest.Skill != skill || quest.Experience != exp) diffs.Add($"{skill} {exp} vs {quest.Skill} {quest.Experience}");
            if (diffs.Count == 0) VwConfirmed("quests");
            else VwConflict("quests", $"{id} '{quest.Name}': wiki {string.Join("; ", diffs)}{extra} ({VwCite(row)}): kept the sourced values");
        }
    }

    /// <summary>
    /// The four alliance pages (Adventurer 9xxyy, Merchant 7xxyy, Labour 8xxyy, Ares 6xxyy; 491 rows by city). The wiki's
    /// row order is not ours, so a row is matched by alliance, city ("'City#" in the task.ini title of our source) and equal
    /// silver and EXP: a match confirms our quest (and tags a [low] reward as confirmed); the rest are listed by city.
    /// </summary>
    private void VwAllianceQuests(List<ResearchRow> rows)
    {
        var unmatched = new SortedDictionary<string, int>(StringComparer.Ordinal);
        var used = new HashSet<int>();
        foreach (ResearchRow row in rows)
        {
            int? silver = Whole(row.Text("silver")), exp = Whole(row.Text("experience"));
            int prefix = row.Text("alliance") switch { "Ares" => 6, "Merchant" => 7, "Labour" => 8, "Adventurer" => 9, _ => 0 };
            string city = row.Text("city_en");
            string label = $"{row.Text("alliance")} {city}";
            if (silver == null || exp == null || prefix == 0)
            {
                unmatched[label] = unmatched.GetValueOrDefault(label) + 1;
                continue;
            }
            QuestOut? match = _quests.FirstOrDefault(q => q.Id / 10000 == prefix && !used.Contains(q.Id)
                && q.Source.Contains($"'{city}#", StringComparison.Ordinal) && q.Gold == silver && q.Experience == exp);
            if (match == null) { unmatched[label] = unmatched.GetValueOrDefault(label) + 1; continue; }
            used.Add(match.Id);
            VwConfirmed("alliance quests");
            if (Regex.IsMatch(match.Source, @"rewards[^;]*\[low\]") && !match.Source.Contains("rewards confirmed by research vcwiki", StringComparison.Ordinal))
            {
                match.Source += $"; rewards confirmed by research vcwiki (silver {silver}, EXP {exp}): {VwCite(row)}";
                VwNote("alliance quests", $"{match.Id} '{match.Name}': [low] reward confirmed by the 2008-09 wiki ({VwCite(row)})");
            }
        }
        foreach (var (label, count) in unmatched)
            VwNote("alliance quests", $"{label}: {count} wiki row(s) without a quest of the same city, silver and EXP (listed in quests_found.csv)");
    }

    // ----------------------------------------------------------------- items

    private int? VwInt(Dictionary<string, object> props, string field) =>
        props.TryGetValue(field, out object? v) && v != null
            ? v is JsonElement e ? (e.ValueKind == JsonValueKind.Number ? e.GetInt32() : null) : Convert.ToInt32(v, CultureInfo.InvariantCulture)
            : null;

    /// <summary>
    /// Weapons (装備/武器, last-modified 2009): attack, skill level, hit. Crafted quality variants that were copies of the base
    /// weapon ("quality variant of ... [low]") take the wiki's attack / skill / hit where no research pass set that field;
    /// durability is listed only (the wiki's 750-2520 is another scale than our DFG 100). Hand-made props are compared.
    /// </summary>
    private void VwWeapons(List<ResearchRow> rows)
    {
        foreach (ResearchRow row in rows)
        {
            string key = row.Text("item_key"), name = row.Text("name_en"), jp = row.Text("name_jp");
            if (row.Text("notes").Contains("later-era", StringComparison.Ordinal)) { VwNote("weapons", $"{jp}: {row.Text("notes")} ({VwCite(row)})"); continue; }
            if (key.Length == 0 || !KnownItem(key)) { VwNote("weapons", $"{jp}: attack {row.Text("attack")}, skill {row.Text("need_skill_level")}, from '{row.Text("obtained_from")}': no server item ({VwCite(row)})"); continue; }
            var want = new List<(string Field, string Label, int Value)>();
            if (Whole(row.Text("attack")) is int at) want.Add(("AddAT", "attack", at));
            if (Whole(row.Text("need_skill_level")) is int sk) want.Add(("NeedSkillLevel", "skill", sk));
            if (Whole(row.Text("hit")) is int hit) want.Add(("AddHitRatio", "hit", hit));
            if (want.Count == 0) { VwNote("weapons", $"{name} ({key}): no figures in the wiki row"); continue; }
            Func<string, int?> ours;
            if (HandHasProps(key))
            {
                JsonElement hand = _handProps.GetProperty(key);
                ours = f => hand.TryGetProperty(f, out JsonElement v) ? v.GetInt32() : null;
            }
            else if (_itemProps.TryGetValue(key, out Dictionary<string, object>? props))
                ours = f => VwInt(props, f);
            else { VwNote("weapons", $"{name} ({key}): no props"); continue; }
            string source = _goodsSources.GetValueOrDefault(key) ?? "";
            bool copied = !HandHasProps(key) && Regex.IsMatch(source, @"quality variant of [^|;]*\[low\]");
            var applied = new List<string>();
            var diffs = new List<string>();
            foreach (var (field, label, value) in want)
            {
                int? have = ours(field);
                if (have == value) continue;
                bool researched = Regex.IsMatch(source, $@"\b{label} [^;|]*->");
                if (copied && !researched)
                {
                    _itemProps[key][field] = value;
                    applied.Add($"{label} {(have?.ToString(CultureInfo.InvariantCulture) ?? "-")}->{value}");
                }
                else diffs.Add($"{label} {value} vs {(have?.ToString(CultureInfo.InvariantCulture) ?? "-")}");
            }
            if (applied.Count > 0)
            {
                _goodsSources[key] = source + (source.Length > 0 ? " | " : "") + $"vcwiki stats {string.Join(", ", applied)} (were the copied estimate): {VwCite(row)}";
                VwApplied("weapons");
            }
            if (diffs.Count > 0) VwConflict("weapons", $"{name} ({key}): wiki {string.Join("; ", diffs)} ({VwCite(row)}): kept");
            else if (applied.Count == 0) VwConfirmed("weapons");
            if (Whole(row.Text("price")) is int price && _goods.TryGetValue(key, out GoodsOut? g) && !HandHasGoods(key) && g.Price != price)
                VwNote("weapons", $"{name} ({key}): wiki shop price {price:N0} vs ours {g.Price:N0}");
        }
    }

    /// <summary>Gathering tools (装備/生産道具 and the Athens blacksmith list): inferior 600, normal 17,000 (skill 31),
    /// high-level 70,000 (skill 61). A [low] price takes the wiki's; durability (250/5000/15000) is listed.</summary>
    private void VwTools(List<ResearchRow> rows)
    {
        foreach (ResearchRow row in rows)
        {
            string key = row.Text("item_key"), name = row.Text("name_en");
            int? price = Whole(row.Text("price"));
            if (price == null) continue;
            if (HandHasGoods(key))
            {
                int hand = _handGoods.GetProperty(key).TryGetProperty("Price", out JsonElement hp) ? hp.GetInt32() : 0;
                if (hand == price) VwConfirmed("tools"); else VwConflict("tools", $"{name} ({key}): wiki price {price:N0} vs hand-made {hand:N0} ({VwCite(row)}): kept");
                continue;
            }
            if (!_goods.TryGetValue(key, out GoodsOut? g)) { VwNote("tools", $"{name} ({key}): no server goods entry (wiki price {price:N0})"); continue; }
            string source = _goodsSources.GetValueOrDefault(key) ?? "";
            if (g.Price == price) VwConfirmed("tools");
            else if (Regex.IsMatch(source, @"price \[low\]"))
            {
                int was = g.Price;
                g.Price = price.Value;
                _goodsSources[key] = Regex.Replace(source, @"price \[low\]", $"price {price} vcwiki (was {was} [low]): {VwCite(row)}");
                VwApplied("tools");
            }
            else VwConflict("tools", $"{name} ({key}): wiki price {price:N0} vs ours {g.Price:N0} ({VwCite(row)}): kept");
            VwNote("tools", $"{name} ({key}): wiki durability {row.Text("durability")} (ours {(_itemProps.TryGetValue(key, out var p) ? VwInt(p, "DFG")?.ToString(CultureInfo.InvariantCulture) : HandHasProps(key) && _handProps.GetProperty(key).TryGetProperty("DFG", out JsonElement d) ? d.GetInt32().ToString(CultureInfo.InvariantCulture) : "-")}), skill {row.Text("need_skill_level")}: listed");
        }
    }

    /// <summary>Rams and grappling hooks (船/部品/ラム, 船/部品/白兵戦, last-modified 2009): ram force, durability and price are
    /// compared; the grappling-hook range was the 20+2L guess [low] and takes the wiki's 10 (levels 1-8). The towing, fire,
    /// tracer and smoke throwers have no server item and are listed.</summary>
    private void VwShipParts(List<ResearchRow> rows)
    {
        foreach (ResearchRow row in rows)
        {
            string key = row.Text("item_key"), jp = row.Text("name_jp"), sub = row.Text("sub");
            if (key.Length == 0 || !_itemProps.TryGetValue(key, out Dictionary<string, object>? props))
            {
                VwNote("ship parts", $"{sub} L{row.Text("level")} {jp}: {row.Text("effects")}, sell {row.Text("sell")} ({VwCite(row)}): no server item");
                continue;
            }
            string name = row.Text("name_en");
            var diffs = new List<string>();
            int confirmed = 0;
            void Check(string label, int? wiki, int? ours)
            {
                if (wiki == null) return;
                if (wiki == ours) confirmed++; else diffs.Add($"{label} {wiki} vs {(ours?.ToString(CultureInfo.InvariantCulture) ?? "-")}");
            }
            Check("durability", Whole(row.Text("durability")), VwInt(props, "DFGMax"));
            Check("price", Whole(row.Text("price")), _goods.TryGetValue(key, out GoodsOut? g) ? g.Price : null);
            if (sub == "Ram") Check("ram force", Whole(row.Text("attack")), VwInt(props, "S/BumpPower"));
            string source = _goodsSources.GetValueOrDefault(key) ?? "";
            if (sub == "Grappling hook" && Whole(row.Text("range")) is int range && VwInt(props, "GrappleRange") is int have && have != range)
            {
                if (source.Contains("range 20+2L", StringComparison.Ordinal))
                {
                    props["GrappleRange"] = range;
                    _goodsSources[key] = source + $"; range {have}->{range} vcwiki (was 20+2L [low]): {VwCite(row)}";
                    VwApplied("ship parts");
                }
                else diffs.Add($"range {range} vs {have}");
            }
            if (diffs.Count > 0) VwConflict("ship parts", $"{name} ({key}): wiki {string.Join("; ", diffs)} ({VwCite(row)}): kept");
            if (confirmed > 0) VwConfirmed("ship parts");
        }
    }
}
