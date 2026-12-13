using System.Globalization;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace OpenVCO.ContentGen;

/// <summary>
/// The official IGG English forum (forum.vc.igg.com, Discuz! 6, and its phpBB predecessor voyagecenturyonline.com/forum)
/// as archived by the Wayback Machine 2007-2010 (data/game/research-070/igg-forum, pages_read.csv). This is the top-tier
/// source for the English game of 2007-2009 (AGENTS.md tier 1): GM/administrator posts (IGGedwin, MYL05, IGGRain, DIDIAO)
/// are official text; guides by players/moderators are period player data. Every row keeps its thread/post id, post date
/// and author. Runs after the other research passes and before the refit:
/// - quests (Merchant Guild list t11087 Feb 2007, Ares Warrior list t14277 May 2007, rows matched to our ids by city and
///   name/reward): equal -> confirmed; a guessed reward -> replaced; a reputation/amity the earlier Chinese source did not
///   state (ours 0) -> filled; any silver/EXP difference on a sourced quest is a conflict, kept (the official IGG 2009
///   task table of the igg-site step outranks this 2007 fan list, e.g. 74102 stays 80,000,000);
/// - land monsters (t32775, Sep 2008, Lv0-100 attack/defence/accuracy/dodge): same-level spawns compared; stats still
///   [low]/[estimate] are replaced, sourced stats that differ are conflicts;
/// - pirate and escort bosses (t6824 2007, t24399 2008): compared with the hand-made seacombat.json (kept);
/// - rules (skills, clock, guild, weapons, grapples, colonies, events) compared with rules.json where it has a setting,
///   else listed with their era; patch/announcement timeline (GM posts 2006-2009) listed as era labels.
/// Rows dated 2010 or later are a later era and never change data. Provenance: "IGG forum <post date> [medium-high]"
/// (GM posts [high]). Counts: summary.json "0.70 research igg-forum ..."; details: research070.json IggForum.
/// </summary>
public sealed partial class Generator
{
    private readonly SortedDictionary<string, int> _igfApplied = new(StringComparer.Ordinal);
    private readonly SortedDictionary<string, int> _igfConfirmed = new(StringComparer.Ordinal);
    private readonly SortedDictionary<string, List<string>> _igfNotes = new(StringComparer.Ordinal);
    private readonly SortedDictionary<string, List<string>> _igfConflicts = new(StringComparer.Ordinal);
    private readonly SortedDictionary<string, int> _igfTables = new(StringComparer.Ordinal);
    private readonly List<object> _igfRules = new();
    private readonly List<object> _igfPatches = new();

    private static readonly string[] IgfDomains = { "quests", "monsters", "sea bosses", "rules", "drops", "gathering", "items" };

    private void IgfApplied(string domain) => _igfApplied[domain] = _igfApplied.GetValueOrDefault(domain) + 1;
    private void IgfConfirmed(string domain) => _igfConfirmed[domain] = _igfConfirmed.GetValueOrDefault(domain) + 1;

    private void IgfNote(string domain, string text)
    {
        if (!_igfNotes.TryGetValue(domain, out List<string>? list)) _igfNotes[domain] = list = new List<string>();
        list.Add(text);
    }

    private void IgfConflict(string domain, string text)
    {
        if (!_igfConflicts.TryGetValue(domain, out List<string>? list)) _igfConflicts[domain] = list = new List<string>();
        list.Add(text);
    }

    private object IggForumReport() => new
    {
        Tables = _igfTables,
        Applied = _igfApplied,
        Confirmed = _igfConfirmed,
        Conflicts = _igfConflicts,
        Notes = _igfNotes,
        Patches = _igfPatches,
        Rules = _igfRules,
    };

    /// <summary>An igg-forum CSV as research rows (table name: file stem + "_igf").</summary>
    private List<ResearchRow> IgfTable(string folder, string file)
    {
        string path = Path.Combine(folder, file);
        var rows = new List<ResearchRow>();
        if (!File.Exists(path)) return rows;
        List<List<string>> cells = ResearchWorld070Tables.ReadCsv(File.ReadAllText(path, Encoding.UTF8).TrimStart('﻿'));
        if (cells.Count == 0) return rows;
        List<string> header = cells[0].Select(h => h.Trim()).ToList();
        string table = Path.GetFileNameWithoutExtension(file) + "_igf";
        for (int i = 1; i < cells.Count; i++)
        {
            if (cells[i].Count < 2) continue;
            var row = new SortedDictionary<string, string>(StringComparer.Ordinal);
            for (int c = 0; c < header.Count; c++) row[header[c]] = c < cells[i].Count ? cells[i][c].Trim() : "";
            rows.Add(new ResearchRow(table, rows.Count, JsonSerializer.SerializeToElement(row)));
        }
        _igfTables[table] = rows.Count;
        return rows;
    }

    /// <summary>Posts dated 2010 or later are a later era (AGENTS.md): listed, never applied.</summary>
    private static bool IgfTrusted(ResearchRow row)
    {
        MatchCollection years = Regex.Matches(row.Text("post_date"), @"\b(20\d\d)\b");
        return years.Count == 0 || years.All(y => int.Parse(y.Groups[1].Value) <= 2009);
    }

    private static bool IgfOfficial(ResearchRow row) => row.Text("post_kind").StartsWith("GM", StringComparison.Ordinal);

    /// <summary>"research table #n (url, IGG forum date, author) [medium-high]" (GM posts [high]).</summary>
    private static string IgfCite(ResearchRow row)
        => $"research {row.Table} #{row.Index} ({row.Text("source_url")}, IGG forum {row.Text("post_date")}, {row.Text("author")}, t{row.Text("thread_id")} p{row.Text("post_id")}) [{(IgfOfficial(row) ? "high" : row.Confidence)}]";

    private void ApplyResearchIggForum070()
    {
        string folder = Path.Combine(_gameFolder, "research-070", "igg-forum");
        if (!Directory.Exists(folder)) { _notes.Add("0.70 research igg-forum (research-070/igg-forum/*.csv) missing: not applied"); return; }
        IgfQuests(IgfTable(folder, "quests_found.csv"));
        IgfMonsters(IgfTable(folder, "monsters_found.csv"));
        IgfSeaBosses(IgfTable(folder, "sea_bosses_found.csv"));
        IgfRules(IgfTable(folder, "rules_found.csv"));
        IgfPatches(IgfTable(folder, "patches_found.csv"));
        IgfDrops(IgfTable(folder, "drops_found.csv"));
        IgfListed("gathering", IgfTable(folder, "gathering_found.csv"), r => $"{r.Text("resource")} levels {r.Text("levels")}: {r.Text("places")}");
        IgfListed("items", IgfTable(folder, "items_found.csv"), r => $"{r.Text("english_name")}: {r.Text("need")}, +{r.Text("load")} load {r.Text("special_effect")}".Trim());
        IgfTable(folder, "pages_read.csv");
        foreach (string domain in IgfDomains)
            _notes.Add($"0.70 research igg-forum {domain}: {_igfApplied.GetValueOrDefault(domain)} applied, {_igfConfirmed.GetValueOrDefault(domain)} confirmed, "
                + $"{_igfConflicts.GetValueOrDefault(domain)?.Count ?? 0} conflict(s), {_igfNotes.GetValueOrDefault(domain)?.Count ?? 0} note(s)");
    }

    // ----------------------------------------------------------------- quests

    private static string? IgfSkill(string word) => word.Trim().ToLowerInvariant() switch
    {
        "eloquence" => "SKILL_SPEECHCRAFT",
        "sea battle" => "SKILL_SEABATTLE",
        "voyage" => "SKILL_NAVIGATE",
        _ => null,
    };

    /// <summary>The reward text the earlier (Chinese 17173) pass cited, e.g. '经验300000，银币300000'.</summary>
    private static string IgfCitedRewardText(string source)
    {
        Match m = Regex.Match(source, @"rewards '([^']*)'");
        return m.Success ? m.Groups[1].Value : "";
    }

    private void IgfQuests(List<ResearchRow> rows)
    {
        foreach (ResearchRow row in rows)
        {
            string name = row.Text("quest_name");
            if (!int.TryParse(row.Text("quest_id"), out int id) || _quests.FirstOrDefault(q => q.Id == id) is not { } quest)
            {
                IgfNote("quests", $"{row.Text("alliance")} {row.Text("city")} '{name}': no server quest matched (silver {row.Text("silver")}, EXP {row.Text("experience")} {row.Text("experience_skill")}, reputation {row.Text("reputation")}) ({IgfCite(row)})");
                continue;
            }
            int? silver = Whole(row.Text("silver")), exp = Whole(row.Text("experience")), rep = Whole(row.Text("reputation")), amity = Whole(row.Text("amity"));
            string? skill = IgfSkill(row.Text("experience_skill"));
            var diffs = new List<string>();
            if (silver is int s && s != quest.Gold) diffs.Add($"silver {s:N0} vs {quest.Gold:N0}");
            if (exp is int e && e != quest.Experience) diffs.Add($"EXP {e:N0} vs {quest.Experience:N0}");
            if (skill != null && exp is > 0 && quest.Skill != null && skill != quest.Skill) diffs.Add($"skill {skill} vs {quest.Skill}");
            if (rep is int r && r != quest.Reputation) diffs.Add($"reputation {r} vs {quest.Reputation}");
            if (amity is int a && a != quest.Amity) diffs.Add($"amity {a} vs {quest.Amity}");
            if (diffs.Count == 0) { IgfConfirmed("quests"); continue; }
            if (!IgfTrusted(row)) { IgfConflict("quests", $"{id} '{quest.Name}': later-era row: {string.Join("; ", diffs)} ({IgfCite(row)}): kept"); continue; }

            bool guessed = RefitGuessed.IsMatch(quest.Source) && ExistingRewardTag(quest.Source) == null;
            string was = $"silver {quest.Gold}, EXP {quest.Experience} {quest.Skill}, reputation {quest.Reputation}, amity {quest.Amity}";
            if (guessed)
            {
                if (silver is int s2) quest.Gold = s2;
                if (exp is int e2) { quest.Experience = e2; quest.Skill = e2 == 0 ? null : skill ?? quest.Skill; }
                if (rep is int r2) quest.Reputation = r2;
                if (amity is int a2) quest.Amity = a2;
                string text = $"rewards igg-forum (silver {quest.Gold}, EXP {quest.Experience} {quest.Skill}, reputation {quest.Reputation}, amity {quest.Amity}; was {was}): {IgfCite(row)}";
                quest.Source = RefitGuessed.Replace(quest.Source, _ => text, 1);
                IgfApplied("quests");
                continue;
            }

            // Sourced quest: fill only what the earlier source did not state; silver/EXP differences stay conflicts.
            string cited = IgfCitedRewardText(quest.Source);
            bool chinese = quest.Source.Contains("17173", StringComparison.Ordinal) && cited.Length > 0;
            var changes = new List<string>();
            var kept = new List<string>();
            if (rep is int r3 && r3 != quest.Reputation)
            {
                if (quest.Reputation == 0 && chinese && !cited.Contains("声望", StringComparison.Ordinal)) { changes.Add($"reputation 0->{r3} (not in the 17173 reward text)"); quest.Reputation = r3; }
                else kept.Add($"reputation {r3} vs {quest.Reputation}");
            }
            if (amity is int a3 && a3 != quest.Amity)
            {
                if (quest.Amity == 0 && chinese && !Regex.IsMatch(cited, "友好|好感")) { changes.Add($"amity 0->{a3} (not in the 17173 reward text)"); quest.Amity = a3; }
                else kept.Add($"amity {a3} vs {quest.Amity}");
            }
            if (silver is int s3 && s3 != quest.Gold) kept.Add($"silver {s3:N0} vs {quest.Gold:N0}");
            if (exp is int e3 && e3 != quest.Experience) kept.Add($"EXP {e3:N0} vs {quest.Experience:N0}");
            if (changes.Count > 0)
            {
                quest.Source += $"; igg-forum ({string.Join(", ", changes)}): {IgfCite(row)}";
                IgfApplied("quests");
            }
            if (kept.Count > 0)
                IgfConflict("quests", $"{id} '{quest.Name}' ('{name}'): forum {string.Join("; ", kept)} ({IgfCite(row)}): kept ({Regex.Match(quest.Source, @"^[^;|]{0,120}").Value})");
        }
    }

    // ----------------------------------------------------------------- land monsters

    private static readonly Regex IgfGuessedStats = new(@"stats (?:formula |of its level )?\[(?:low|estimate)\]", RegexOptions.Compiled);

    private void IgfMonsters(List<ResearchRow> rows)
    {
        foreach (ResearchRow row in rows)
        {
            string name = row.Text("our_name") is { Length: > 0 } ours ? ours : row.Text("monster_name");
            List<MonsterOut> spawns = SpawnsNamed(name);
            int? level = Whole(row.Text("level"));
            if (spawns.Count == 0) { IgfNote("monsters", $"{row.Text("monster_name")} (Lv {level}): no spawn of that name on the server ({IgfCite(row)})"); continue; }
            List<MonsterOut> same = spawns.Where(m => m.Level == level).ToList();
            if (same.Count == 0)
            {
                IgfNote("monsters", $"{row.Text("monster_name")}: forum level {level}, ours {string.Join("/", spawns.Select(m => m.Level).Distinct())}: not compared ({IgfCite(row)})");
                continue;
            }
            int? attack = Whole(row.Text("attack")), defence = Whole(row.Text("defence")), hit = Whole(row.Text("hit")), dodge = Whole(row.Text("dodge"));
            bool anyApplied = false, anyConfirmed = false;
            var conflicts = new SortedSet<string>(StringComparer.Ordinal);
            foreach (MonsterOut m in same)
            {
                var d = new List<string>();
                if (attack is int a && a != m.Attack) d.Add($"attack {a} vs {m.Attack}");
                if (defence is int df && df != m.Defence) d.Add($"defence {df} vs {m.Defence}");
                if (hit is int h && h != m.Hit) d.Add($"hit {h} vs {m.Hit}");
                if (dodge is int dg && dg != m.Dodge) d.Add($"dodge {dg} vs {m.Dodge}");
                if (d.Count == 0) { anyConfirmed = true; continue; }
                if (IgfTrusted(row) && IgfGuessedStats.IsMatch(m.Source))
                {
                    if (attack is int a2) m.Attack = a2;
                    if (defence is int df2) m.Defence = df2;
                    if (hit is int h2) m.Hit = h2;
                    if (dodge is int dg2) m.Dodge = dg2;
                    m.Source += $"; stats igg-forum ({string.Join(", ", d)} -> forum): {IgfCite(row)}";
                    anyApplied = true;
                }
                else conflicts.Add(string.Join(", ", d));
            }
            if (anyApplied) IgfApplied("monsters");
            if (anyConfirmed) IgfConfirmed("monsters");
            foreach (string c in conflicts)
                IgfConflict("monsters", $"{row.Text("monster_name")} Lv {level}: forum {c} ({IgfCite(row)}): sourced stats kept");
        }
    }

    // ----------------------------------------------------------------- sea bosses

    private List<JsonElement> IgfSeaNpcs()
    {
        var list = new List<JsonElement>();
        if (!File.Exists(Path.Combine(_gameFolder, "seacombat.json"))) return list;
        JsonElement sea = ReadJson("seacombat.json");
        foreach (JsonProperty p in sea.EnumerateObject())
            if (p.Value.ValueKind == JsonValueKind.Array)
                list.AddRange(p.Value.EnumerateArray().Where(e => e.ValueKind == JsonValueKind.Object && e.TryGetProperty("Name", out _)));
        return list;
    }

    /// <summary>seacombat.json is hand-made: the forum's ship numbers and respawn minutes are compared (kept on a conflict);
    /// captain stats (HP, attack, defence, hit, dodge, grapple) have no field there and are listed.</summary>
    private void IgfSeaBosses(List<ResearchRow> rows)
    {
        List<JsonElement> npcs = IgfSeaNpcs();
        int Field(JsonElement e, string f) => e.TryGetProperty(f, out JsonElement v) && v.ValueKind == JsonValueKind.Number ? v.GetInt32() : 0;
        foreach (ResearchRow row in rows)
        {
            string name = row.Text("our_name") is { Length: > 0 } o ? o : row.Text("boss_name");
            JsonElement? hit = npcs.Cast<JsonElement?>().FirstOrDefault(n => Norm(n!.Value.GetProperty("Name").GetString() ?? "") == Norm(name));
            if (hit is not JsonElement npc) { IgfNote("sea bosses", $"{row.Text("boss_name")}: no sea NPC of that name in seacombat.json ({IgfCite(row)})"); continue; }
            var diffs = new List<string>();
            var same = new List<string>();
            void Cmp(string label, string column, string field)
            {
                if (Whole(row.Text(column)) is not int v) return;
                int ours = Field(npc, field);
                if (ours == v) same.Add(label); else diffs.Add($"{label} {v} vs {ours}");
            }
            Cmp("hull", "hull", "Hull"); Cmp("sail", "sail", "Sail"); Cmp("sailors", "sailors", "Sailors");
            if (Whole(row.Text("respawn_minutes")) is int minutes)
            {
                int ours = Field(npc, "RespawnSeconds");
                if (Math.Abs(ours - minutes * 60) <= 90) same.Add("respawn"); else diffs.Add($"respawn {minutes} min vs {ours / 60.0:0.#} min");
            }
            if (diffs.Count == 0 && same.Count > 0) IgfConfirmed("sea bosses");
            if (diffs.Count > 0) IgfConflict("sea bosses", $"{name}: {string.Join(", ", diffs)} ({IgfCite(row)}): seacombat.json is hand-made, kept");
            if (row.Text("captain_hp").Length > 0)
                IgfNote("sea bosses", $"{name}: captain HP {row.Text("captain_hp")}, attack {row.Text("captain_attack")}, defence {row.Text("captain_defence")}, hit {row.Text("captain_hit")}, dodge {row.Text("captain_dodge")}, grapple {row.Text("captain_grapple")}; drops {row.Text("drops")} (boarding stats are not in seacombat.json) ({IgfCite(row)})");
        }
    }

    // ----------------------------------------------------------------- rules

    private void IgfRules(List<ResearchRow> rows)
    {
        JsonElement rules = ReadJson("rules.json");
        JsonElement skills = rules.GetProperty("Skills");
        int Int(JsonElement e, string name) => e.TryGetProperty(name, out JsonElement v) && v.ValueKind == JsonValueKind.Number ? v.GetInt32() : -1;
        string notesText = rules.TryGetProperty("$notes", out JsonElement n) ? n.GetRawText() : rules.GetRawText();
        List<string> questSources = _quests.Select(q => q.Source).ToList();
        foreach (ResearchRow row in rows)
        {
            string topic = row.Text("topic"), rule = row.Text("rule");
            string verdict = "listed";
            if (topic == "skills" && rule.StartsWith("experience to reach level", StringComparison.Ordinal))
                verdict = Int(skills, "ExperienceFactor") == 50 ? "confirmed: rules.json Skills.ExperienceFactor 50 (50*(L+1)^3)" : $"conflict: ExperienceFactor {Int(skills, "ExperienceFactor")}";
            else if (topic == "skills" && rule == "stunt points")
                verdict = Int(skills, "LevelsPerStuntPoint") == 4 ? "confirmed: Skills.LevelsPerStuntPoint 4" : "conflict: LevelsPerStuntPoint differs";
            else if (topic == "skills" && rule.StartsWith("stunt (ability) level", StringComparison.Ordinal))
                verdict = Int(skills, "StuntLevelStep") == 6 && Int(skills, "StuntLevelOffset") == 5 && Int(skills, "StuntLevelMax") == 10 ? "confirmed: StuntLevelStep 6, StuntLevelOffset 5, StuntLevelMax 10" : "conflict: stunt level rules differ";
            else if (topic == "skills" && rule.StartsWith("stunt 11 at skill level 101", StringComparison.Ordinal))
                verdict = Int(skills, "StuntLevelMax") >= 12 ? "confirmed" : $"conflict: Skills.StuntLevelMax {Int(skills, "StuntLevelMax")} (the 2007 cap; the 2008 guide trains ore/lumber study 11-12 at skill 101/111 after the 120 cap): kept";
            else if (topic == "skills" && rule.StartsWith("phase 1 cap 31", StringComparison.Ordinal))
                verdict = Int(skills, "PhaseOneCap") == 31 ? "confirmed: Skills.PhaseOneCap 31" : $"conflict: PhaseOneCap {Int(skills, "PhaseOneCap")}";
            else if (topic == "skills" && rule == "any Skill Tutor trains any stunt level")
                verdict = "conflict: the server's tutors keep the 2007 per-port caps (VKen85 Feb 2007 + Tristan [high]); the moderator's 2009-04 edit says any tutor trains any level (New Era of Conquest): kept, check";
            else if (topic.StartsWith("stunts", StringComparison.Ordinal) && rule.StartsWith("Spirit stunts", StringComparison.Ordinal))
                verdict = rules.EnumerateObject().Where(p => p.Value.ValueKind == JsonValueKind.Object).Select(p => Int(p.Value, "SpPerSpiritStuntLevel")).FirstOrDefault(v => v >= 0, -1) is var sp && sp == 5 ? "confirmed: rules.json SpPerSpiritStuntLevel 5" : $"conflict: rules.json SpPerSpiritStuntLevel {sp}";
            else if (topic == "clock")
                verdict = Int(rules.GetProperty("Clock"), "HourSeconds") == 60 ? "confirmed: Clock.HourSeconds 60 (30 days x 24 min = 720 min a month)" : "conflict: Clock.HourSeconds differs";
            else if (topic == "guilds" && rule.StartsWith("creating a guild", StringComparison.Ordinal))
                verdict = notesText.Contains("Any skill Lv 11 + 100,000 silver", StringComparison.Ordinal) ? "confirmed: rules.json Guild (any skill 11 + 100,000 silver + 5 people)" : "listed";
            else if (topic == "weapons" && rule.StartsWith("defence when wielding", StringComparison.Ordinal))
                verdict = "confirmed: the 0.70 client skill texts (Falchion +20 %, Axe -20 %, Gun -70 %)";
            else if (topic == "instances" && rule.StartsWith("Swamp Map price", StringComparison.Ordinal))
                verdict = questSources.Any(s => s.Contains("12,500,000", StringComparison.Ordinal)) ? "confirmed: quest source 'swamp map for 12,500,000 silver coins' (Tasks.ini)" : "listed";
            else if (topic.StartsWith("event", StringComparison.Ordinal))
                verdict = "temporary GM event: base rates are not changed (AGENTS.md: no rates above 2007-2009 base values)";
            if (!IgfTrusted(row)) verdict = "later era: " + verdict;
            if (verdict.StartsWith("confirmed", StringComparison.Ordinal)) IgfConfirmed("rules");
            else if (verdict.StartsWith("conflict", StringComparison.Ordinal)) IgfConflict("rules", $"{topic}: {rule}: {verdict} ({IgfCite(row)})");
            _igfRules.Add(new { Topic = topic, Rule = rule, Value = row.Text("value"), Unit = row.Text("unit"), Era = row.Text("era"), Verdict = verdict, Posted = row.Text("post_date"), Author = row.Text("author"), Kind = row.Text("post_kind"), Source = IgfCite(row) });
        }
    }

    // ----------------------------------------------------------------- patch / announcement timeline

    private void IgfPatches(List<ResearchRow> rows)
    {
        foreach (ResearchRow row in rows)
            _igfPatches.Add(new { Date = row.Text("date"), Version = row.Text("version"), Title = row.Text("title"), Summary = row.Text("summary"), Era = row.Text("era"), Source = IgfCite(row) });
        IgfNote("rules", "patch timeline (IGG GM posts): the IGG English 0.42 patch of 2008-06-24 is Colony Age (instancing, 33 colony cities); the five professions, Merchant Alliances and fleets came with New Era of Conquest (trial 2009-01-16, live ~March 2009), and March to Glory (test server 2009-07-08, live by 2009-08-05) is the content of the Sep 2009 0.70 client; research secA_patches dates the profession revamp to 0.42 (CN chapter 4): for IGG English that is later");
    }

    // ----------------------------------------------------------------- drops and listed tables

    private void IgfDrops(List<ResearchRow> rows)
    {
        foreach (ResearchRow row in rows)
        {
            var names = row.Text("monster_name").Split(',').Select(s => Regex.Replace(s.Trim(), @"\s*\(.*?\)|\?", "")).Where(s => s.Length > 0).ToList();
            var found = names.Where(nm => SpawnsNamed(nm).Count > 0 || SpawnsNamed(Regex.Replace(nm, "s$", "")).Count > 0).ToList();
            IgfNote("drops", $"{row.Text("monster_name")} -> {row.Text("item_name_or_key")}{(row.Text("area").Length > 0 ? " (" + row.Text("area") + ")" : "")}: {found.Count}/{names.Count} monster names on the server, no chance given: listed ({IgfCite(row)})");
        }
    }

    private void IgfListed(string domain, List<ResearchRow> rows, Func<ResearchRow, string> describe)
    {
        foreach (ResearchRow row in rows) IgfNote(domain, $"{describe(row)} ({IgfCite(row)})");
    }
}
