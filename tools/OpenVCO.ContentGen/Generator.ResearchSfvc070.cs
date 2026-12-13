using System.Globalization;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace OpenVCO.ContentGen;

/// <summary>
/// The Brazilian/Portuguese VCO community forum "Voyage Century Online Brasil" (sfvc.forumbrasil.net, guild Redentors /
/// TemplarKings, server Da Gama / James Cook), read from the Wayback Machine (captures 2009-08 .. 2010-07; posts Apr 2008 -
/// Jun 2010). Most guide posts are English IGG guides copied or translated into Portuguese (merchant-guild, Ares and
/// Master-of-Alliance task lists, the storyline guide, the adventure-quest discovery list, the trade-goods and treasure lists,
/// the city guides). data/game/research-070/sfvc/*.csv keep each value with its post date and author (pages_read.csv lists every
/// page); a row of a post dated 2010 or later is a later-era row and never changes data. Runs after the other research passes and
/// before the quest-board audit and the refit: a guessed value (the server's placeholder pay, "level gate none") is replaced by a
/// 2008-2009 row; a sourced value is compared (confirmed / conflict, kept). Counts: summary.json "0.70 research sfvc ...";
/// details: research070.json Sfvc. docs/content-sources.md.
/// </summary>
public sealed partial class Generator
{
    private readonly SortedDictionary<string, int> _sfApplied = new(StringComparer.Ordinal);
    private readonly SortedDictionary<string, int> _sfConfirmed = new(StringComparer.Ordinal);
    private readonly SortedDictionary<string, List<string>> _sfNotes = new(StringComparer.Ordinal);
    private readonly SortedDictionary<string, List<string>> _sfConflicts = new(StringComparer.Ordinal);
    private readonly SortedDictionary<string, int> _sfTables = new(StringComparer.Ordinal);
    private readonly List<object> _sfRules = new();

    private static readonly string[] SfDomains = { "quests", "discoveries", "trade goods", "tutors", "shops", "gathering", "monsters", "drops", "ships", "treasures", "items", "rules" };

    private void SfApplied(string domain) => _sfApplied[domain] = _sfApplied.GetValueOrDefault(domain) + 1;
    private void SfConfirmed(string domain, int count = 1) => _sfConfirmed[domain] = _sfConfirmed.GetValueOrDefault(domain) + count;

    private void SfNote(string domain, string text)
    {
        if (!_sfNotes.TryGetValue(domain, out List<string>? list)) _sfNotes[domain] = list = new List<string>();
        list.Add(text);
    }

    private void SfConflict(string domain, string text)
    {
        if (!_sfConflicts.TryGetValue(domain, out List<string>? list)) _sfConflicts[domain] = list = new List<string>();
        list.Add(text);
    }

    private object SfvcReport() => new
    {
        Tables = _sfTables,
        Applied = _sfApplied,
        Confirmed = _sfConfirmed,
        Conflicts = _sfConflicts,
        Notes = _sfNotes,
        Rules = _sfRules,
    };

    /// <summary>An sfvc CSV as research rows (table name: file stem + "_sfvc").</summary>
    private List<ResearchRow> SfTable(string folder, string file)
    {
        string path = Path.Combine(folder, file);
        var rows = new List<ResearchRow>();
        if (!File.Exists(path)) return rows;
        List<List<string>> cells = ResearchWorld070Tables.ReadCsv(File.ReadAllText(path, Encoding.UTF8).TrimStart('﻿'));
        if (cells.Count == 0) return rows;
        List<string> header = cells[0].Select(h => h.Trim()).ToList();
        string table = Path.GetFileNameWithoutExtension(file) + "_sfvc";
        for (int i = 1; i < cells.Count; i++)
        {
            if (cells[i].Count < 2) continue;
            var row = new SortedDictionary<string, string>(StringComparer.Ordinal);
            for (int c = 0; c < header.Count; c++) row[header[c]] = c < cells[i].Count ? cells[i][c].Trim() : "";
            rows.Add(new ResearchRow(table, rows.Count, JsonSerializer.SerializeToElement(row)));
        }
        _sfTables[table] = rows.Count;
        return rows;
    }

    /// <summary>Posts dated 2010 or later are a later era (AGENTS.md): listed, never applied.</summary>
    private static bool SfTrusted(ResearchRow row)
    {
        Match year = Regex.Match(row.Text("post_date"), @"^(20\d\d)");
        return !year.Success || int.Parse(year.Groups[1].Value) <= 2009;
    }

    private static string SfCite(ResearchRow row)
        => $"research {row.Table} #{row.Index} ({row.Text("source_url")}, post {row.Text("post_date")}, {row.Text("author")}) [{row.Confidence}]";

    private void ApplyResearchSfvc070()
    {
        string folder = Path.Combine(_gameFolder, "research-070", "sfvc");
        if (!Directory.Exists(folder)) { _notes.Add("0.70 research sfvc (research-070/sfvc/*.csv) missing: not applied"); return; }
        SfQuests(SfTable(folder, "quests_found.csv"));
        SfDiscoveries(SfTable(folder, "discoveries_found.csv"));
        SfGoods(SfTable(folder, "trade_goods_found.csv"));
        List<ResearchRow> npcs = SfTable(folder, "npcs_found.csv");
        SfTutors(npcs);
        SfShops(npcs);
        SfGathering(SfTable(folder, "gathering_found.csv"));
        SfMonsters(SfTable(folder, "monsters_found.csv"));
        SfDrops(SfTable(folder, "drops_found.csv"));
        SfShips(SfTable(folder, "ships_found.csv"));
        SfTreasures(SfTable(folder, "treasures_found.csv"));
        SfItems(SfTable(folder, "items_found.csv"), SfTable(folder, "recipes_found.csv"));
        SfRules(SfTable(folder, "rules_found.csv"));
        SfTable(folder, "pages_read.csv");
        foreach (string domain in SfDomains)
            _notes.Add($"0.70 research sfvc {domain}: {_sfApplied.GetValueOrDefault(domain)} applied, {_sfConfirmed.GetValueOrDefault(domain)} confirmed, "
                + $"{_sfConflicts.GetValueOrDefault(domain)?.Count ?? 0} conflict(s), {_sfNotes.GetValueOrDefault(domain)?.Count ?? 0} note(s)");
    }

    // ----------------------------------------------------------------- quests

    /// <summary>Forum city spellings -> the city part of task.ini titles ("Oslo#Wool Fabric").</summary>
    private static string SfCity(string city) => city.Trim() switch
    {
        "Alexander" => "Alexandria", "Zhigu" => "Zhi Gu", "Semarag" => "Semarang", _ => city.Trim(),
    };

    private static string? SfTaskCity(QuestOut quest)
    {
        Match m = Regex.Match(quest.Source, @"task\.ini \d+ '([^#']+)#");
        return m.Success ? m.Groups[1].Value.Trim() : null;
    }

    private static SortedDictionary<string, int> SfSkills(string text)
    {
        var skills = new SortedDictionary<string, int>(StringComparer.Ordinal);
        foreach (Match m in Regex.Matches(text, @"(SKILL_[A-Z_]+)\s+(\d+)"))
            skills[m.Groups[1].Value] = int.Parse(m.Groups[2].Value);
        return skills;
    }

    private static SortedDictionary<string, int> SfOurSkills(QuestOut quest)
    {
        var ours = new SortedDictionary<string, int>(quest.SkillRewards ?? new SortedDictionary<string, int>(), StringComparer.Ordinal);
        if (quest.Skill != null && quest.Experience > 0) ours[quest.Skill] = ours.GetValueOrDefault(quest.Skill) + quest.Experience;
        return ours;
    }

    /// <summary>Differences between a forum reward row and a quest (only the columns the row fills).</summary>
    private static List<string> SfRewardDiffs(ResearchRow row, QuestOut quest)
    {
        var diffs = new List<string>();
        if (Whole(row.Text("silver")) is int s && s != quest.Gold) diffs.Add($"silver {s} vs {quest.Gold}");
        if (Whole(row.Text("reputation")) is int r && r != quest.Reputation) diffs.Add($"reputation {r} vs {quest.Reputation}");
        if (int.TryParse(row.Text("amity"), out int a) && a != quest.Amity && quest.Amity != 0) diffs.Add($"amity {a} vs {quest.Amity}");
        SortedDictionary<string, int> want = SfSkills(row.Text("experience")), ours = SfOurSkills(quest);
        foreach (var w in want.Where(w => !w.Key.EndsWith('?') && ours.GetValueOrDefault(w.Key) != w.Value)) diffs.Add($"{w.Key} {w.Value} vs {ours.GetValueOrDefault(w.Key)}");
        return diffs;
    }

    private bool SfGuessedReward(QuestOut quest)
        => (RefitGuessed.IsMatch(quest.Source) || quest.Source.Contains("rewards [low]", StringComparison.Ordinal)) && ExistingRewardTag(quest.Source) == null;

    /// <summary>
    /// quests_found_sfvc: the merchant-guild (165), Ares Warrior Alliance (76) and Master of Alliance / Labour (167) task lists
    /// of Apr 2008 are matched to our alliance quests by city and title (else by order inside the city when both lists have the
    /// same length) and compared; a guessed reward takes the row. Quest-id rows: the 1.10 "Epochal Battleship of Renovation"
    /// steps (post Apr 2009): the skill gate (Voyage, Sea battle and Eloquence 105) replaces "level gate none", the item reward
    /// replaces the placeholder pay when the item is in our catalogue; the four level 90-120 "advanced quests" (IGG news, May
    /// 2009) are compared with the client's NewTask rewards. Storyline rows are whole-chain rewards: compared, never applied.
    /// </summary>
    private void SfQuests(List<ResearchRow> rows)
    {
        var groups = rows.Where(r => r.Text("category") is "Merchant" or "Ares" or "Labour" && r.Text("city").Length > 0)
            .GroupBy(r => (Cat: r.Text("category"), City: SfCity(r.Text("city"))));
        int unmatched = 0;
        var unmatchedNames = new List<string>();
        foreach (var group in groups)
        {
            List<QuestOut> ours = _quests.Where(q => q.Category == group.Key.Cat && string.Equals(SfTaskCity(q), group.Key.City, StringComparison.OrdinalIgnoreCase))
                .OrderBy(q => q.Id).ToList();
            List<ResearchRow> list = group.ToList();
            for (int i = 0; i < list.Count; i++)
            {
                ResearchRow row = list[i];
                QuestOut? quest = ours.FirstOrDefault(q => Norm(q.Name) == Norm(row.Text("quest_name")));
                string how = "title";
                if (quest == null && ours.Count == list.Count) { quest = ours[i]; how = "order in the city"; }
                if (quest == null) { unmatched++; if (unmatchedNames.Count < 60) unmatchedNames.Add($"{group.Key.Cat} {group.Key.City} '{row.Text("quest_name")}'"); continue; }
                SfCompareQuest(row, quest, how);
            }
        }
        if (unmatched > 0) SfNote("quests", $"{unmatched} alliance task rows have no quest of that title in that city and the lists differ in length (Master of Alliance numbers its steps 1/a/b): {string.Join("; ", unmatchedNames)}");

        foreach (ResearchRow row in rows.Where(r => r.Text("quest_id").Length > 0))
        {
            if (!int.TryParse(row.Text("quest_id"), out int id) || _quests.FirstOrDefault(q => q.Id == id) is not { } quest)
            {
                SfNote("quests", $"quest {row.Text("quest_id")} '{row.Text("quest_name")}': no server quest");
                continue;
            }
            if (row.Text("category") == "new") { SfAdvancedQuest(row, quest); continue; }
            SfEpochalQuest(row, quest);
        }

        foreach (ResearchRow row in rows.Where(r => r.Text("category") == "Story")) SfStoryQuest(row);

        foreach (ResearchRow row in rows.Where(r => r.Text("category") is "Costume Festival" or "1.9 Stunt Task"))
        {
            string name = Regex.Replace(row.Text("quest_name"), @"\s*\(.*?\)\s*$", "");
            var found = _quests.Where(q => Norm(q.Name).StartsWith(Norm(name.Split('-')[0]), StringComparison.Ordinal) || Norm(q.Name) == Norm(name)).Select(q => $"{q.Id} '{q.Name}'").Take(4).ToList();
            SfNote("quests", $"'{row.Text("quest_name")}' ({row.Text("city")}): {row.Text("objective")} -> {row.Text("reward_text")} ({SfCite(row)}); "
                + (found.Count > 0 ? "server quests " + string.Join(", ", found) + ": objective/rewards not changed (the post's amounts are unclear)" : "no server quest of that name"));
        }
    }

    private void SfCompareQuest(ResearchRow row, QuestOut quest, string how)
    {
        List<string> diffs = SfRewardDiffs(row, quest);
        if (diffs.Count == 0) { SfConfirmed("quests"); return; }
        if (SfTrusted(row) && SfGuessedReward(quest) && Whole(row.Text("silver")) is int silver)
        {
            string was = EnShow(quest);
            SortedDictionary<string, int> skills = SfSkills(row.Text("experience"));
            skills.Remove("SKILL_SHIPARMOR?");
            quest.Gold = silver;
            quest.Reputation = Whole(row.Text("reputation")) ?? 0;
            if (skills.Count > 0)
            {
                var first = skills.First();
                quest.Skill = first.Key;
                quest.Experience = first.Value;
                skills.Remove(first.Key);
                quest.SkillRewards = skills.Count == 0 ? null : skills;
            }
            string text = $"rewards sfvc ({EnShow(quest)}; was {was}): {SfCite(row)}";
            quest.Source = RefitGuessed.IsMatch(quest.Source) ? RefitGuessed.Replace(quest.Source, _ => text, 1) : quest.Source.Replace("rewards [low]", text);
            SfApplied("quests");
            return;
        }
        SfConflict("quests", $"{quest.Id} '{quest.Name}' ({how}): forum {string.Join("; ", diffs)} ({SfCite(row)}): kept ({Regex.Match(quest.Source, @"rewards[^:;]*").Value})");
    }

    /// <summary>1.10 Epochal Battleship of Renovation II-VI (and I).</summary>
    private void SfEpochalQuest(ResearchRow row, QuestOut quest)
    {
        if (!SfTrusted(row)) { SfNote("quests", $"{quest.Id} '{quest.Name}': later-era row, not applied ({SfCite(row)})"); return; }
        Match gate = Regex.Match(row.Text("requirement"), @"Voyage, Sea battle and Eloquence skills >= (\d+)");
        if (gate.Success && (quest.MinSkills == null || quest.MinSkills.Count == 0) && quest.Source.Contains("level gate none", StringComparison.Ordinal))
        {
            int level = int.Parse(gate.Groups[1].Value);
            quest.MinSkills = new SortedDictionary<string, int>(StringComparer.Ordinal) { ["SKILL_NAVIGATE"] = level, ["SKILL_SEABATTLE"] = level, ["SKILL_SPEECHCRAFT"] = level };
            quest.Source = quest.Source.Replace("; level gate none from what it asks for [server, board audit]", "")
                + $"; skill gate Voyage, Sea battle and Eloquence {level} (was none [server]): sfvc {SfCite(row)}";
            SfApplied("quests");
        }
        else if (gate.Success && quest.MinSkills is { Count: > 0 })
        {
            if (quest.MinSkills.Values.All(v => v == int.Parse(gate.Groups[1].Value))) SfConfirmed("quests");
            else SfConflict("quests", $"{quest.Id} '{quest.Name}': forum gate {gate.Groups[1].Value} on Voyage/Sea battle/Eloquence vs ours {string.Join(", ", quest.MinSkills.Select(k => k.Key + " " + k.Value))}: kept");
        }
        else if (gate.Success)
        {
            int level = int.Parse(gate.Groups[1].Value);
            quest.MinSkills = new SortedDictionary<string, int>(StringComparer.Ordinal) { ["SKILL_NAVIGATE"] = level, ["SKILL_SEABATTLE"] = level, ["SKILL_SPEECHCRAFT"] = level };
            quest.Source += $"; skill gate Voyage, Sea battle and Eloquence {level}: sfvc {SfCite(row)}";
            SfApplied("quests");
        }

        Match reward = Regex.Match(row.Text("reward_items"), @"^(.*?) \(([A-Za-z0-9_]+)(?:, a ship)?\)");
        if (!reward.Success) return;
        string key = reward.Groups[2].Value;
        if (row.Text("reward_items").Contains(", a ship", StringComparison.Ordinal))
        {
            SfNote("quests", $"{quest.Id} '{quest.Name}': the forum's reward is the ship {reward.Groups[1].Value} ({key}); quest rewards cannot hand out a ship, our pay kept ({EnShow(quest)})");
            return;
        }
        if (quest.RewardItems?.Any(i => i.Name == key) == true) { SfConfirmed("quests"); return; }
        bool guessed = quest.Source.Contains("rewards [low]", StringComparison.Ordinal) || quest.Source.Contains("[server, board audit]", StringComparison.Ordinal) && quest.Source.Contains("rewards by level", StringComparison.Ordinal);
        bool catalogued = KnownItem(key) || _itemProps.ContainsKey(key);
        if (guessed && catalogued)
        {
            string was = EnShow(quest);
            quest.RewardItems = new List<QuestItemOut> { new() { Name = key, Amount = 1 } };
            quest.Gold = 0;
            quest.Experience = 0;
            quest.Skill = null;
            quest.SkillRewards = null;
            string text = $"rewards sfvc ({reward.Groups[1].Value} only; was {was}): {SfCite(row)}";
            quest.Source = Regex.Replace(quest.Source, @"rewards \[low\]|rewards by level \d+: 25 kills' EXP, 1,000 \+ 400 silver a level \[server, board audit\]", _ => text);
            SfApplied("quests");
        }
        else
            SfNote("quests", $"{quest.Id} '{quest.Name}': the forum's reward is {reward.Groups[1].Value} ({key}); "
                + (catalogued ? "our pay is sourced" : "that item is not in our item catalogue") + $", kept ({EnShow(quest)}) ({SfCite(row)})");
        string target = Regex.Match(row.Text("objective"), @"submit to (.+)$").Groups[1].Value.Trim();
        if (target.Length > 0) SfNote("quests", $"{quest.Id} '{quest.Name}': forum objective '{row.Text("objective")}' at {row.Text("city")}; ours '{Regex.Match(quest.Source, @"objective '[^']*'").Value}' ({Regex.Match(quest.Source, @"giver [^;(]*").Value.Trim()}): givers and objectives kept (0.70 client data)");
    }

    private void SfAdvancedQuest(ResearchRow row, QuestOut quest)
    {
        int forumItems = Regex.Matches(row.Text("reward_text"), @"\+").Count + 1;
        bool client = quest.Source.Contains("NewTask.idres", StringComparison.Ordinal) && (quest.RewardItems?.Count ?? 0) > 0;
        if (client) SfConfirmed("quests");
        else SfConflict("quests", $"{quest.Id} '{quest.Name}': IGG May 2009 reward '{row.Text("reward_text")}' ({forumItems} parts) vs ours {EnShow(quest)} items {quest.RewardItems?.Count ?? 0}: kept");
        SfNote("quests", $"{quest.Id} '{quest.Name}': announced reward '{row.Text("reward_text")}', requirement '{row.Text("requirement")}' ({SfCite(row)}); ours from the client's NewTask ({quest.RewardItems?.Count ?? 0} reward items{(quest.RewardChoice == true ? ", choice" : "")})");
    }

    /// <summary>Storyline Quest Guide rows: whole-chain rewards (one at the end, or a choice A/B/C), compared with the chain.</summary>
    private void SfStoryQuest(ResearchRow row)
    {
        string name = row.Text("quest_name");
        string head = Norm(Regex.Replace(name, @"\s*\((?:Britain|Spain)\)\s*$", ""));
        string headTopic = name.Contains(':') ? Norm(name.Split(':')[0]) : "";
        bool Same(QuestOut q)
        {
            string ours = Norm(Regex.Replace(q.Name, @"\s*\(\d+/\d+\)\s*$", ""));
            if (ours == head) return true;
            if (ours.Length > 12 && head.StartsWith(ours, StringComparison.Ordinal)) return true;   // "Comprehensive war of Europe (1/5)"
            return headTopic.Length > 12 && q.Name.Contains(':') && Norm(q.Name.Split(':')[0]) == headTopic;   // "Opening new sea route: Dagama's wish"
        }
        List<QuestOut> chain = _quests.Where(q => q.Category == "Story" && Same(q)).OrderBy(q => q.Id).ToList();
        if (chain.Count == 0) { SfNote("quests", $"story '{name}': no server chain of that title (reward {row.Text("reward_text")})"); return; }
        int? silver = Whole(row.Text("silver"));
        if (silver is int s && chain.Any(q => q.Gold == s)) { SfConfirmed("quests"); return; }
        List<int> choices = Regex.Matches(row.Text("reward_text"), @"Silver Coins \+(\d+)", RegexOptions.IgnoreCase).Select(m => int.Parse(m.Groups[1].Value)).ToList();
        if (silver == null && choices.Count > 0 && chain.Any(q => choices.Contains(q.Gold))) { SfConfirmed("quests"); return; }
        SfNote("quests", $"story '{name}' ({chain.Count} steps {chain[0].Id}..{chain[^1].Id}): guide reward '{row.Text("reward_text")}'; no step pays that silver "
            + $"(ours {string.Join(", ", chain.Select(q => $"{q.Id}: {q.Gold}"))}) ({SfCite(row)}): kept (whole-chain reward, the step split is ours)");
    }

    // ----------------------------------------------------------------- discoveries

    /// <summary>
    /// discoveries_found_sfvc ("Localização das Adventure Quest DISCOVERY", Gezor 2008-04-22: the English IGG discovery list,
    /// level 1-10, world coordinates in the 17173 / IGG system, which is ours): an exact-name match within 25 units is confirmed;
    /// a spot we placed without coordinates ([low]) takes the forum's coordinates; a sourced spot more than 25 units away is a conflict
    /// (kept; e.g. Olympia, whose 17173 z has the opposite sign).
    /// Names given as "A = B" try both; unmatched names (Latin binomials spelled differently, typos) are counted.
    /// </summary>
    private void SfDiscoveries(List<ResearchRow> rows)
    {
        var byName = new Dictionary<string, List<DiscoveryOut>>(StringComparer.Ordinal);
        foreach (DiscoveryOut d in _discoveries)
        {
            string n = Norm(Regex.Replace(d.Name, @"^The\s+", "", RegexOptions.IgnoreCase));
            if (!byName.TryGetValue(n, out List<DiscoveryOut>? list)) byName[n] = list = new List<DiscoveryOut>();
            list.Add(d);
        }
        int unmatched = 0;
        var unmatchedNames = new List<string>();
        foreach (ResearchRow row in rows)
        {
            if (!float.TryParse(row.Text("x"), NumberStyles.Float, CultureInfo.InvariantCulture, out float x) || !float.TryParse(row.Text("z"), NumberStyles.Float, CultureInfo.InvariantCulture, out float z)) continue;
            int level = (int)Math.Floor(double.Parse(row.Text("level"), CultureInfo.InvariantCulture));
            List<DiscoveryOut>? found = null;
            foreach (string part in row.Text("name").Split(new[] { '=', '(' }, StringSplitOptions.RemoveEmptyEntries))
            {
                string n = Norm(Regex.Replace(part.Trim().TrimEnd(')'), @"^The\s+", "", RegexOptions.IgnoreCase));
                if (n.Length > 2 && byName.TryGetValue(n, out found)) break;
            }
            if (found == null) { unmatched++; if (unmatchedNames.Count < 80) unmatchedNames.Add(row.Text("name")); continue; }
            DiscoveryOut d = found.OrderBy(o => Math.Abs(o.Grade - level)).ThenBy(o => Math.Abs(o.X - x) + Math.Abs(o.Z - z)).First();
            double dist = Math.Sqrt((d.X - x) * (d.X - x) + (d.Z - z) * (d.Z - z));
            if (dist <= 25) { SfConfirmed("discoveries"); continue; }   // the same glittering area (spots are a few units wide)
            bool placed = d.Source.Contains("no coordinates", StringComparison.Ordinal);
            if (placed && SfTrusted(row) && d.Grade == level)
            {
                d.Source += $"; spot ({d.X:0.#}, {d.Z:0.#}) -> ({x:0.#}, {z:0.#}): sfvc {SfCite(row)}";
                d.X = x;
                d.Z = z;
                SfApplied("discoveries");
                continue;
            }
            SfConflict("discoveries", $"{d.Name} (grade {d.Grade}): forum level {row.Text("level")} at ({x:0.#}, {z:0.#}) vs ours ({d.X:0.#}, {d.Z:0.#}), {dist:0} apart: kept ({Regex.Match(d.Source, @"\[(?:high|medium|low)\]").Value})");
        }
        if (unmatched > 0) SfNote("discoveries", $"{unmatched} forum names match no discovery by exact name (spelling, Latin names): {string.Join("; ", unmatchedNames)}");
    }

    // ----------------------------------------------------------------- trade goods

    /// <summary>trade_goods_found_sfvc ("Trader Goods", 2008-04-24, the English goods list): weight and level compared with our
    /// props; the same list was applied by the forums-en step, so differences are only reported.</summary>
    private void SfGoods(List<ResearchRow> rows)
    {
        foreach (ResearchRow row in rows)
        {
            string name = row.Text("good_name");
            string? key = EnGoodKey(name);
            if (key == null) { SfNote("trade goods", $"{name}: no trade good of that name"); continue; }
            int? weight = Whole(row.Text("weight")), level = Whole(row.Text("goods_level"));
            int ourWeight, ourLevel;
            if (HandHasProps(key))
            {
                JsonElement hand = _handProps.GetProperty(key);
                ourWeight = hand.TryGetProperty("Weight", out JsonElement hw) ? hw.GetInt32() : 0;
                ourLevel = hand.TryGetProperty("Level", out JsonElement hl) ? hl.GetInt32() : 0;
            }
            else if (_itemProps.TryGetValue(key, out Dictionary<string, object>? props))
            {
                ourWeight = Convert.ToInt32(props.GetValueOrDefault("Weight") ?? 0, CultureInfo.InvariantCulture);
                ourLevel = Convert.ToInt32(props.GetValueOrDefault("Level") ?? 0, CultureInfo.InvariantCulture);
            }
            else { SfNote("trade goods", $"{name} ({key}): no props"); continue; }
            if ((weight == null || weight == ourWeight) && (level == null || level == ourLevel)) SfConfirmed("trade goods");
            else SfConflict("trade goods", $"{name}: forum weight {weight} level {level} vs ours {ourWeight} / {ourLevel} ({SfCite(row)}): kept");
        }
    }

    // ----------------------------------------------------------------- tutors, shops

    /// <summary>npcs_found_sfvc Skill Tutor rows ("Cidades LVLS Cordenadas", 2008-04-24: "Skill Master: trains to lvl N"):
    /// the curated 2007 caps are kept (a different cap is a conflict); a port with only the 10 default takes the forum cap.</summary>
    private void SfTutors(List<ResearchRow> rows)
    {
        foreach (ResearchRow row in rows.Where(r => r.Text("role") == "Skill Tutor"))
        {
            Match capText = Regex.Match(row.Text("notes"), @"stunt_cap=(\d+)");
            if (!capText.Success) continue;
            int cap = int.Parse(capText.Groups[1].Value);
            string? place = EnPlace(row.Text("port"));
            var tutors = place == null ? new List<NpcOut>() : _npcs.Where(n => n.Role == "Skill Tutor" && PlaceOfScene(n.Scene) == place).ToList();
            if (tutors.Count == 0) { SfNote("tutors", $"{row.Text("port")}: no skill tutor of the server there (forum cap {cap})"); continue; }
            foreach (NpcOut tutor in tutors)
            {
                if (tutor.StuntCap == cap) { SfConfirmed("tutors"); continue; }
                bool sourced = EnCuratedTutorPlaces.Contains(place!) || tutor.ShopSources?.ContainsKey("StuntCap") == true;
                if (sourced || !SfTrusted(row))
                {
                    SfConflict("tutors", $"{place}: forum tutor cap {cap} vs ours {tutor.StuntCap} ({(tutor.ShopSources?.GetValueOrDefault("StuntCap") ?? "VKen85 Feb 2007 + Tristan [high]")}) ({SfCite(row)}): kept");
                    continue;
                }
                tutor.ShopSources ??= new Dictionary<string, string>();
                tutor.ShopSources["StuntCap"] = $"stunt cap {tutor.StuntCap}->{cap}: sfvc {SfCite(row)} (was the 10 default [low])";
                tutor.StuntCap = cap;
                SfApplied("tutors");
            }
        }
    }

    private static readonly HashSet<string> SfShopRoles = new(StringComparer.OrdinalIgnoreCase) { "Shipyard Boss", "WeaponSmith", "Weaponsmith", "Blacksmith", "Alchemist", "Tailor", "Item Shop" };

    /// <summary>npcs_found_sfvc shop rows ("Item Das Cidades", 2008-04-24): each named article is looked up in the stock of
    /// every NPC of that port; articles sold there are confirmed, the rest are listed (stock kept: 0.70 shop lists).</summary>
    private void SfShops(List<ResearchRow> rows)
    {
        // Stock by port as normalised item names (several keys share one English name).
        var stockByPlace = new Dictionary<string, HashSet<string>>(StringComparer.Ordinal);
        void Stock(int scene, IEnumerable<string> keys)
        {
            string place = PlaceOfScene(scene);
            if (!stockByPlace.TryGetValue(place, out HashSet<string>? set)) stockByPlace[place] = set = new HashSet<string>(StringComparer.Ordinal);
            foreach (string key in keys) set.Add(Norm(NameOf(key)));
        }
        foreach (var npc in AllNpcs()) Stock(npc.Scene, npc.Goods ?? new List<string>());
        foreach (NpcOut npc in _npcs.Where(n => n.Shop != null)) Stock(npc.Scene, npc.Shop!.Values.SelectMany(v => v));
        foreach (var npc in HandNpcs().Where(n => n.Shop != null)) Stock(npc.Scene, npc.Shop!.Values.SelectMany(v => v));
        int ok = 0, unknown = 0;
        var missing = new List<string>();
        foreach (ResearchRow row in rows.Where(r => SfShopRoles.Contains(r.Text("role"))))
        {
            string? place = EnPlace(row.Text("port"));
            if (place == null || !stockByPlace.TryGetValue(place, out HashSet<string>? stock)) { SfNote("shops", $"{row.Text("port")} {row.Text("role")}: no port of ours"); continue; }
            foreach (string raw in row.Text("shop_items").Split(';'))
            {
                string name = Regex.Replace(raw, @"\(.*?\)|,", "").Trim();
                if (name.Length < 3 || Regex.IsMatch(name, @"^(Tools|Ammunition|Mine'?s?|YES|NO)$", RegexOptions.IgnoreCase)) continue;
                if (stock.Contains(Norm(name))) { ok++; continue; }
                if (KeyOf(name) == null) { unknown++; continue; }
                missing.Add($"{name} @ {place}");
            }
        }
        SfConfirmed("shops", ok);
        if (missing.Count > 0) SfConflict("shops", $"{missing.Count} article@port pairs of the 2008 city shop lists are not in that port's stock (0.70 lists kept): {string.Join("; ", missing)}");
        if (unknown > 0) SfNote("shops", $"{unknown} shop-list names match no item name of the 0.70 client");
    }

    // ----------------------------------------------------------------- gathering, monsters, drops

    /// <summary>gathering_found_sfvc ("Plantações", 2008-04-22): seed level per crop/textile compared with the level of that
    /// yield on our planting nodes; the places where the seed is found are compared with the ports that have the yield.</summary>
    private void SfGathering(List<ResearchRow> rows)
    {
        foreach (ResearchRow row in rows.Where(r => r.Text("kind") is "crop" or "textile"))
        {
            string name = Regex.Replace(row.Text("name"), @"\s*\(.*\)\s*$", "");
            string? key = KeyOf(name) ?? KeyOf(name + " Seed");
            int? level = Whole(row.Text("level"));
            List<NodeOut> nodes = key == null ? new() : _nodes.Where(n => n.Skill == "SKILL_PLANTING" && n.Yields.Any(y => y.Item == key)).ToList();
            if (nodes.Count == 0) { SfNote("gathering", $"{row.Text("name")} (level {level}): {(key == null ? "no item of that name" : "no planting node yields it")} (forum: {row.Text("where")})"); continue; }
            var levels = nodes.SelectMany(n => n.Yields.Where(y => y.Item == key).Select(y => y.Level)).Distinct().OrderBy(l => l).ToList();
            if (level != null && levels.Contains(level.Value)) SfConfirmed("gathering");
            else SfConflict("gathering", $"{row.Text("name")}: forum seed level {level} vs our planting yield level {string.Join("/", levels)} ({SfCite(row)}): kept (our yield level is the planting tier of the 2007 video / 17173 lists)");
            var places = nodes.Select(n => PlaceOfScene(n.Scene)).Where(p => p.Length > 0).Distinct().ToList();
            var forumPlaces = row.Text("where").Split(',').Select(p => EnPlace(Regex.Replace(p.Trim(), @"\s+Island$", "")) ?? p.Trim()).ToList();
            var absent = forumPlaces.Where(p => !places.Contains(p)).ToList();
            if (absent.Count > 0) SfNote("gathering", $"{row.Text("name")}: forum also finds it at {string.Join(", ", absent)} (ours: {string.Join(", ", places)})");
        }
        foreach (ResearchRow row in rows.Where(r => r.Text("kind") == "tool"))
            _sfRules.Add(new { Topic = "planting tool", Rule = $"{row.Text("name")} for seeds {row.Text("level")}", Value = row.Text("where"), Source = SfCite(row) });
    }

    private Dictionary<string, List<CreatureOut>>? _sfCreatureNames;

    private List<CreatureOut> SfCreatures(string name)
    {
        _sfCreatureNames ??= _creatures.Values.GroupBy(c => Norm(c.Name)).ToDictionary(g => g.Key, g => g.ToList(), StringComparer.Ordinal);
        string n = Norm(name);
        if (_sfCreatureNames.TryGetValue(n, out List<CreatureOut>? list)) return list;
        if (n.EndsWith('s') && _sfCreatureNames.TryGetValue(n[..^1], out list)) return list;
        return new List<CreatureOut>();
    }

    /// <summary>monsters_found_sfvc (city guide "Animals" lines and the pirate-island lists of 2008): every named creature is
    /// looked up in our creature catalogue; names we lack are listed.</summary>
    private void SfMonsters(List<ResearchRow> rows)
    {
        int known = 0;
        var absent = new SortedSet<string>(StringComparer.Ordinal);
        foreach (ResearchRow row in rows)
            foreach (string raw in Regex.Split(row.Text("monsters"), @"[,;{}]|--"))
            {
                string name = Regex.Replace(raw, @"\(.*?\)|\[.*?\]", "").Trim().Trim('.');
                if (name.Length < 3 || Regex.IsMatch(name, @"^(none|Pyramid|Taij Maihal|Emporers Musoleum)$", RegexOptions.IgnoreCase)) continue;
                if (SfCreatures(name).Count > 0) known++;
                else absent.Add(name);
            }
        SfConfirmed("monsters", known);
        if (absent.Count > 0) SfNote("monsters", $"{absent.Count} creature names of the 2008 city/island lists are not in our catalogue by that spelling: {string.Join(", ", absent)}");
    }

    /// <summary>drops_found_sfvc: "where to find" of the starting jewel sets and the non-plant textiles, compared with the
    /// loot tables of the named creatures (loot kept).</summary>
    private void SfDrops(List<ResearchRow> rows)
    {
        foreach (ResearchRow row in rows)
        {
            List<CreatureOut> creatures = SfCreatures(row.Text("monster"));
            if (creatures.Count == 0) { SfNote("drops", $"{row.Text("monster")}: no creature of that name ({row.Text("item")})"); continue; }
            var loot = creatures.Select(c => _lootByModel.GetValueOrDefault(c.Model)).Where(t => t != null && _lootTables.ContainsKey(t))
                .SelectMany(t => _lootTables[t!]).Select(l => l.Item).ToHashSet(StringComparer.Ordinal);
            foreach (string item in row.Text("item").Split(';').Select(i => Regex.Replace(i, @"\s*\(.*?\)|\s*x\d+$", "").Trim()).Where(i => i.Length > 0))
            {
                string? key = KeyOf(item);
                if (key != null && loot.Contains(key)) SfConfirmed("drops");
                else SfNote("drops", $"{row.Text("monster")} -> {item}{(key == null ? " (no item of that name)" : "")}: not in its loot table ({SfCite(row)}): loot kept");
            }
        }
    }

    // ----------------------------------------------------------------- ships, treasures, items, rules

    /// <summary>ships_found_sfvc ("Guia Batleship", Gezor 2008-04-24, translated from IGG forum tid=6142): rebuild level,
    /// towns, ME level and fee compared with the hand-made ships.json Rebuilds (kept).</summary>
    private void SfShips(List<ResearchRow> rows)
    {
        JsonElement ships = ReadJson("ships.json");
        foreach (ResearchRow row in rows)
        {
            int tier = Whole(row.Text("tier")) ?? 0;
            if (!row.Text("ship").Contains("(rebuild)", StringComparison.Ordinal) || Whole(row.Text("military_equipment")) is not int me)
            {
                SfNote("ships", $"{row.Text("ship")} level {tier}: {row.Text("materials")} ({row.Text("notes")})");
                continue;
            }
            JsonElement? step = ships.TryGetProperty("Rebuilds", out JsonElement list) ? list.EnumerateArray().Cast<JsonElement?>().FirstOrDefault(s => s!.Value.GetProperty("Tier").GetInt32() == tier) : null;
            if (step == null) { SfNote("ships", $"rebuild level {tier}: not in ships.json"); continue; }
            var diffs = new List<string>();
            int ourMe = step.Value.GetProperty("AttributeLevel").GetInt32(), silver = step.Value.GetProperty("Silver").GetInt32();
            if (me != ourMe) diffs.Add($"ME {me} vs {ourMe}");
            if (Whole(row.Text("silver")) is int s && s != silver && tier < 10) diffs.Add($"fee {s} vs {silver}");
            var ourTowns = step.Value.GetProperty("Cities").EnumerateArray().Select(x => x.GetString() ?? "").ToList();
            string town = EnPlace(row.Text("towns").Replace("Algier", "Algiers").Replace("Algierss", "Algiers")) ?? row.Text("towns");
            if (!ourTowns.Contains(town, StringComparer.OrdinalIgnoreCase)) SfNote("ships", $"rebuild level {tier}: the 2008 guide names {row.Text("towns")} (ours {string.Join(", ", ourTowns)})");
            if (diffs.Count == 0) SfConfirmed("ships");
            else SfConflict("ships", $"rebuild level {tier} ({row.Text("towns")}): {string.Join("; ", diffs)} ({SfCite(row)}): hand-made ships.json kept");
        }
    }

    /// <summary>treasures_found_sfvc ("Tesouros E Reputação", 2008-04-28): the same text as the treasure guide of 2008-02-17
    /// that ApplyTreasureGuide2008 reads (later in the run); recorded, compared offline (docs/content-sources.md).</summary>
    private void SfTreasures(List<ResearchRow> rows)
    {
        if (rows.Count > 0) SfNote("treasures", $"{rows.Count} treasure rows: the same Rep / Money / place text as the treasure guide 2008-02-17 (treasure-guide-2008); not re-applied");
    }

    private void SfItems(List<ResearchRow> items, List<ResearchRow> recipes)
    {
        foreach (ResearchRow row in items)
        {
            string name = row.Text("item_name");
            string? key = KeyOf(name);
            SfNote("items", $"{name} [{row.Text("kind")}]{(key == null ? "" : $" ({key})")}: {row.Text("stats")} {row.Text("level_or_requirement")}; from {row.Text("obtained_from")} ({SfCite(row)})".Replace("  ", " "));
        }
        foreach (ResearchRow row in recipes)
        {
            bool have = _recipes.Any(r => Norm(NameOf(r.Name)) == Norm(row.Text("product")));
            SfNote("items", $"recipe {row.Text("product")} ({row.Text("skill_requirement")}): {row.Text("materials")}; {(have ? "a recipe of ours makes it (materials not compared)" : "no recipe of ours makes it")} ({SfCite(row)})");
        }
    }

    private void SfRules(List<ResearchRow> rows)
    {
        foreach (ResearchRow row in rows)
            _sfRules.Add(new { Topic = row.Text("topic"), Rule = row.Text("rule"), Value = row.Text("value"), Era = row.Text("era"), Source = SfCite(row) });
        SfConfirmed("rules", 0);
    }
}
