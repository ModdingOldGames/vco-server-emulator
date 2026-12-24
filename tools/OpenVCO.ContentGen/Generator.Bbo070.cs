using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;

namespace OpenVCO.ContentGen;

/// <summary>
/// Facts from the Bounty Bay Online 1.9 English client (Snail Games USA, the game's later continuation), derived into
/// data/game/research-070/bbo/*.csv (see the README there; no BBO file is in the repository). BBO rebalanced many values
/// against 0.70, so this pass runs last and only replaces our own guesses:
/// <list type="bullet">
/// <item>Quest rewards (bbo_quest_rewards.csv, NewTask.idres "-B" texts): a value is applied only where the quest's rewards are
/// still guessed (no research or client tag) and the quest's category is calibrated: the quests of the same category whose
/// rewards are sourced (0.70 client or research) and that have a BBO text give, per reward type (silver, reputation, amity, each
/// skill's EXP), the BBO/0.70 ratio distribution. At least 8 pairs with 80 % within 5 % of 1 = "match" (BBO value as is,
/// [bbo-1.9 client, low]); 80 % within 10 % of one median factor other than 1 = "scaled" (BBO value / median,
/// [bbo-1.9 scaled, low]); else the value is skipped (noisy / insufficient). A calibrated value above the category's largest
/// sourced 0.70 value and above 3x our guess is rejected. Retitled quests whose BBO title names another task are skipped.</item>
/// <item>Discoveries (bbo_discovery_locations.csv, EBookInfo.ini level1-10): world coordinates for spots that are still the
/// "near port by grade band [low]" placement, after checking the frame against the [medium]+ research spots.</item>
/// <item>Icons (bbo_item_icons.csv): BBO and 0.70 share the icon set (3,403 of 3,404 icons byte-identical), so the BBO
/// key-to-photo rows replace estimated photos (item_catalog_070.csv photo_confidence "bbo").</item>
/// <item>Item texts (bbo_item_texts.csv): BBO tooltip/use/origin sentences for keys without 0.70 text; sentences with numbers
/// were dropped when the CSV was made.</item>
/// <item>Instance drops (bbo_instance_drops.csv, CopyInfos.ini): candidate drops (0.70 items only) for the monsters of 0.70
/// instances whose loot table is still guessed (model keyword or level tier); chances are our estimate [low].</item>
/// </list>
/// Counts, the calibration table and notes: summary.json notes "BBO 1.9 ..." and research070.json Bbo.
/// </summary>
public sealed partial class Generator
{
    private const string BboTag = "[bbo-1.9 client, low]";
    private const string BboScaledTag = "[bbo-1.9 scaled, low]";
    private const string BboMediumTag = "[bbo-1.9 client, medium]";
    private static readonly string[] BboDomains = { "quests", "discoveries", "icons", "texts", "drops" };

    private readonly SortedDictionary<string, int> _bboApplied = new(StringComparer.Ordinal);
    private readonly SortedDictionary<string, int> _bboSkipped = new(StringComparer.Ordinal);
    private readonly SortedDictionary<string, int> _bboRejected = new(StringComparer.Ordinal);
    private readonly SortedDictionary<string, List<string>> _bboNotes = new(StringComparer.Ordinal);
    private readonly List<BboCalibration> _bboCalibration = new();
    private readonly SortedDictionary<string, int> _bboTables = new(StringComparer.Ordinal);
    private object? _bboFrame;
    private object? _bboRewardCheck;

    private void BboCount(SortedDictionary<string, int> counts, string domain, int n = 1) => counts[domain] = counts.GetValueOrDefault(domain) + n;

    private void BboNote(string domain, string text)
    {
        if (!_bboNotes.TryGetValue(domain, out List<string>? list)) _bboNotes[domain] = list = new List<string>();
        list.Add(text);
    }

    private sealed class BboCalibration
    {
        public string Category { get; set; } = "";
        public string Type { get; set; } = "";
        public int N { get; set; }
        public double Median { get; set; }
        public double Q1 { get; set; }
        public double Q3 { get; set; }
        public double MatchShare { get; set; }
        /// <summary>match, scaled, noisy or insufficient.</summary>
        public string Decision { get; set; } = "";
        [System.Text.Json.Serialization.JsonIgnore] public int OursMedian { get; set; }
        public int OursMax { get; set; }
    }

    private static List<SortedDictionary<string, string>> BboRows(string folder, string table)
    {
        string path = Path.Combine(folder, table);
        var rows = new List<SortedDictionary<string, string>>();
        if (!File.Exists(path)) return rows;
        List<List<string>> cells = ResearchWorld070Tables.ReadCsv(File.ReadAllText(path, Encoding.UTF8).TrimStart('﻿'));
        if (cells.Count == 0) return rows;
        List<string> header = cells[0].Select(h => h.Trim()).ToList();
        for (int i = 1; i < cells.Count; i++)
        {
            if (cells[i].Count < 2) continue;
            var row = new SortedDictionary<string, string>(StringComparer.Ordinal);
            for (int c = 0; c < header.Count; c++) row[header[c]] = c < cells[i].Count ? cells[i][c].Trim() : "";
            rows.Add(row);
        }
        return rows;
    }

    /// <summary>Runs after every research pass (last before the files are written).</summary>
    private void ApplyBbo070()
    {
        string folder = Path.Combine(_gameFolder, "research-070", "bbo");
        if (!Directory.Exists(folder)) { _notes.Add("BBO 1.9 client facts (research-070/bbo) missing: not applied"); return; }
        foreach (string table in new[] { "bbo_quest_rewards.csv", "bbo_discovery_locations.csv", "bbo_item_icons.csv", "bbo_item_texts.csv", "bbo_instance_drops.csv" })
            _bboTables[table] = BboRows(folder, table).Count;
        ApplyBboQuests(BboRows(folder, "bbo_quest_rewards.csv"));
        ApplyBboDiscoveries(BboRows(folder, "bbo_discovery_locations.csv"));
        ApplyBboIcons(BboRows(folder, "bbo_item_icons.csv"));
        ApplyBboTexts(BboRows(folder, "bbo_item_texts.csv"));
        ApplyBboInstanceDrops(BboRows(folder, "bbo_instance_drops.csv"));
        foreach (string domain in BboDomains)
            _notes.Add($"BBO 1.9 {domain}: {_bboApplied.GetValueOrDefault(domain)} applied, {_bboSkipped.GetValueOrDefault(domain)} skipped, "
                + $"{_bboRejected.GetValueOrDefault(domain)} rejected, {_bboNotes.GetValueOrDefault(domain)?.Count ?? 0} note(s)");
    }

    private object BboReport() => new
    {
        Source = "Bounty Bay Online 1.9 English client (Snail Games USA), derived facts in data/game/research-070/bbo (values rebalanced vs 0.70: only our guesses are replaced)",
        Tables = _bboTables,
        Calibration = _bboCalibration,
        RewardCheck = _bboRewardCheck,
        DiscoveryFrame = _bboFrame,
        Applied = _bboApplied,
        Skipped = _bboSkipped,
        Rejected = _bboRejected,
        Notes = _bboNotes,
    };

    // ----------------------------------------------------------------- quests

    private sealed class BboReward
    {
        public int Group { get; init; }
        public string Title { get; init; } = "";
        /// <summary>The hashed word stems of the title (<see cref="BboStemKey"/>).</summary>
        public HashSet<string> Stems { get; init; } = [];
        public int? Silver { get; init; }
        public int? Reputation { get; init; }
        public int? Amity { get; init; }
        /// <summary>Skill key (PROFESSION, SKILL_*, WEAPONS4, ?word) to EXP, in the order of the text.</summary>
        public List<(string Skill, int Value)> Experience { get; init; } = new();
        public List<(string Key, int Count)> ItemKeys { get; init; } = new();
        public List<(string Name, int Count)> NamedItems { get; init; } = new();
        public bool Choose { get; init; }
        public bool Ambiguous { get; init; }

        public int? Value(string type) => type switch
        {
            "silver" => Silver,
            "reputation" => Reputation,
            "amity" => Amity,
            _ when type.StartsWith("exp:", StringComparison.Ordinal) => Experience.Where(e => e.Skill == type[4..]).Select(e => (int?)e.Value).FirstOrDefault(),
            _ => null,
        };
    }

    private static BboReward BboParse(SortedDictionary<string, string> row)
    {
        static int? Int(string s) => int.TryParse(s, NumberStyles.Integer, CultureInfo.InvariantCulture, out int v) ? v : null;
        static List<(string, int)> Pairs(string s, char sep) => s.Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Select(p => { int i = p.LastIndexOf(sep); return i > 0 && int.TryParse(p[(i + 1)..], out int v) ? (p[..i].Trim(), v) : (p, 1); }).ToList();
        return new BboReward
        {
            Group = Int(row.GetValueOrDefault("bbo_group") ?? "") ?? 0,
            Title = row.GetValueOrDefault("bbo_title") ?? "",
            Stems = row.TryGetValue("title_stems", out string? stems) ? stems.Split(' ', StringSplitOptions.RemoveEmptyEntries).ToHashSet()
                : BboStems(row.GetValueOrDefault("bbo_title") ?? "").Select(BboStemKey).ToHashSet(),
            Silver = Int(row.GetValueOrDefault("silver") ?? ""),
            Reputation = Int(row.GetValueOrDefault("reputation") ?? ""),
            Amity = Int(row.GetValueOrDefault("amity") ?? ""),
            Experience = Pairs(row.GetValueOrDefault("experience") ?? "", '='),
            ItemKeys = Pairs(row.GetValueOrDefault("item_keys") ?? "", '*'),
            NamedItems = Pairs(row.GetValueOrDefault("named_items") ?? "", '*'),
            Choose = row.GetValueOrDefault("choose_or_random") == "1",
            Ambiguous = row.GetValueOrDefault("ambiguous") == "1",
        };
    }

    /// <summary>Our reward of one type (0 when the quest has none).</summary>
    private static int BboOurs(QuestOut q, string type) => type switch
    {
        "silver" => q.Gold,
        "reputation" => q.Reputation,
        "amity" => q.Amity,
        _ when type.StartsWith("exp:", StringComparison.Ordinal) => type[4..] == q.Skill ? q.Experience : q.SkillRewards?.GetValueOrDefault(type[4..]) ?? 0,
        _ => 0,
    };

    private static IEnumerable<string> BboTypes(QuestOut q, BboReward r)
    {
        var types = new List<string> { "silver", "reputation", "amity" };
        if (q.Skill != null && q.Experience > 0) types.Add("exp:" + q.Skill);
        if (q.SkillRewards != null) types.AddRange(q.SkillRewards.Keys.Select(k => "exp:" + k));
        types.AddRange(r.Experience.Select(e => "exp:" + e.Skill));
        return types.Distinct();
    }

    /// <summary>BBO titles that are rewordings of ours although no word stem is shared (reviewed by hand).</summary>
    private static readonly HashSet<int> BboSameTask = new() { 92401, 92403, 92604, 93804, 93805, 71102, 71603, 63501 };

    /// <summary>BBO titles naming another task than ours (reviewed by hand): no BBO value.</summary>
    private static readonly Dictionary<int, string> BboOtherTask = new()
    {
        [213] = "BBO 'Plant Linen' asks for another crop than 'Plant the Rosemary'",
        [214] = "BBO 'Experience Auto-planting' is another task than 'The little rabbit'",
        [127] = "BBO 'Fashion show task- Adventure and treasury' is a later version of 'Costume Day'",
    };

    /// <summary>A stem as the published table has it: a short hash.</summary>
    internal static string BboStemKey(string stem) => OpenVCO.Formats.I18n.HiddenKey.Of(stem)[3..15];

    internal static HashSet<string> BboStems(string text)
    {
        var stop = new HashSet<string>(StringComparer.Ordinal) { "the", "of", "and", "for", "to", "in", "on", "with", "from", "about", "at", "by" };
        string clean = Regex.Replace(Regex.Replace(text.ToLowerInvariant(), @"\(\d+/\d+\)", " "), "[^a-z ]", " ");
        return clean.Split(' ', StringSplitOptions.RemoveEmptyEntries).Where(w => w.Length >= 3 && !stop.Contains(w))
            .Select(w => Regex.Replace(w, "(ies|es|s|ing|ed)$", "")).Select(w => w.Length > 5 ? w[..5] : w).ToHashSet(StringComparer.Ordinal);
    }

    private void ApplyBboQuests(List<SortedDictionary<string, string>> rows)
    {
        var byId = new Dictionary<int, BboReward>();
        foreach (var row in rows)
            if (int.TryParse(row.GetValueOrDefault("quest_id"), out int id)) byId[id] = BboParse(row);

        // 1) calibration: quests whose rewards are sourced (client or research) and that have a BBO text
        var pairs = new Dictionary<(string Category, string Type), List<(double Ratio, int Ours)>>();
        foreach (QuestOut q in _quests)
        {
            if (!byId.TryGetValue(q.Id, out BboReward? r) || ExistingRewardTag(q.Source) == null) continue;
            foreach (string type in BboTypes(q, r))
            {
                int ours = BboOurs(q, type);
                if (ours <= 0 || r.Value(type) is not int theirs || theirs <= 0) continue;
                if (!pairs.TryGetValue((q.Category, type), out var list)) pairs[(q.Category, type)] = list = new();
                list.Add(((double)theirs / ours, ours));
            }
        }
        var calibration = new Dictionary<(string, string), BboCalibration>();
        foreach (var ((category, type), list) in pairs.OrderBy(p => p.Key.Category, StringComparer.Ordinal).ThenBy(p => p.Key.Type, StringComparer.Ordinal))
        {
            var ratios = list.Select(p => p.Ratio).OrderBy(x => x).ToList();
            var ours = list.Select(p => p.Ours).OrderBy(x => x).ToList();
            double median = ratios[(ratios.Count - 1) / 2], q1 = ratios[ratios.Count / 4], q3 = ratios[ratios.Count * 3 / 4];
            double share = ratios.Count(x => Math.Abs(x - 1) <= 0.05) / (double)ratios.Count;
            // "scaled": one factor other than 1 explains the pairs (80 % within 10 % of the median).
            double nearMedian = ratios.Count(x => Math.Abs(x / median - 1) <= 0.10) / (double)ratios.Count;
            string decision = ratios.Count < 8 ? "insufficient" : share >= 0.8 ? "match" : Math.Abs(median - 1) > 0.05 && nearMedian >= 0.8 ? "scaled" : "noisy";
            var c = new BboCalibration
            {
                Category = category, Type = type, N = ratios.Count, Median = Math.Round(median, 3), Q1 = Math.Round(q1, 3), Q3 = Math.Round(q3, 3),
                MatchShare = Math.Round(share, 3), Decision = decision, OursMedian = ours[(ours.Count - 1) / 2], OursMax = ours[^1],
            };
            calibration[(category, type)] = c;
            _bboCalibration.Add(c);
        }

        // 2) apply to quests whose rewards are still guessed
        var before = _quests.Where(q => byId.ContainsKey(q.Id) && ExistingRewardTag(q.Source) == null)
            .ToDictionary(q => q.Id, q => (q.Gold, q.Experience, q.Reputation));
        // Counts of reward items in sourced quests: the plausible amount of an item.
        var sourcedAmounts = _quests.Where(q => ExistingRewardTag(q.Source) != null && q.RewardItems != null).SelectMany(q => q.RewardItems!)
            .GroupBy(i => i.Name).ToDictionary(g => g.Key, g => g.Max(i => i.Amount), StringComparer.Ordinal);
        foreach (QuestOut q in _quests.OrderBy(q => q.Id))
        {
            if (!byId.TryGetValue(q.Id, out BboReward? r)) continue;
            if (ExistingRewardTag(q.Source) is { } tag) continue; // sourced rewards (0.70 client or research): never replaced
            ApplyBboReward(q, r, calibration, sourcedAmounts);
        }

        // 3) inflation check: reward distribution of the touched quests, per category, before and after
        var check = new SortedDictionary<string, object>(StringComparer.Ordinal);
        foreach (var group in _quests.Where(q => before.ContainsKey(q.Id)).GroupBy(q => q.Category).OrderBy(g => g.Key, StringComparer.Ordinal))
        {
            static int Med(IEnumerable<int> v) { var s = v.OrderBy(x => x).ToList(); return s.Count == 0 ? 0 : s[(s.Count - 1) / 2]; }
            var sourced = _quests.Where(q => q.Category == group.Key && ExistingRewardTag(q.Source) != null).ToList();
            check[group.Key] = new
            {
                Quests = group.Count(),
                SilverMedianBefore = Med(group.Select(q => before[q.Id].Gold)), SilverMedianAfter = Med(group.Select(q => q.Gold)),
                SilverMaxAfter = group.Max(q => q.Gold), SourcedSilverMax = sourced.Select(q => q.Gold).DefaultIfEmpty(0).Max(),
                ExpMedianBefore = Med(group.Select(q => before[q.Id].Experience)), ExpMedianAfter = Med(group.Select(q => q.Experience)),
                ExpMaxAfter = group.Max(q => q.Experience), SourcedExpMax = sourced.Select(q => q.Experience).DefaultIfEmpty(0).Max(),
                ReputationMedianBefore = Med(group.Select(q => before[q.Id].Reputation)), ReputationMedianAfter = Med(group.Select(q => q.Reputation)),
            };
        }
        _bboRewardCheck = check;
    }

    private void ApplyBboReward(QuestOut q, BboReward r, Dictionary<(string, string), BboCalibration> calibration, Dictionary<string, int> sourcedAmounts)
    {
        string id = $"{q.Id} '{q.Name}'";
        if (BboOtherTask.TryGetValue(q.Id, out string? other)) { BboCount(_bboSkipped, "quests"); BboNote("quests", $"{id}: {other}: skipped"); return; }
        if (!BboSameTask.Contains(q.Id) && (r.Title.Length > 0 || r.Stems.Count > 0) && !BboStems(q.Name).Select(BboStemKey).Any(r.Stems.Contains))
        {
            BboCount(_bboSkipped, "quests");
            BboNote("quests", $"{id}: BBO title '{r.Title}' shares no word with ours: skipped");
            return;
        }
        if (r.Ambiguous) { BboCount(_bboSkipped, "quests"); BboNote("quests", $"{id}: BBO text lists a reward type twice (options A/B or a later rewrite): skipped"); return; }
        // Experience (and items) of the 0.70 client's ebooktask.ini are client values even when the quest's rewards are tagged [low].
        bool clientExp = q.Source.Contains("ebooktask.ini", StringComparison.Ordinal);

        var changes = new List<string>();
        var calibrations = new List<string>();
        var skipped = new List<string>();
        var rejected = new List<string>();
        bool scaledAny = false;
        int? Calibrated(string type, int theirs, int ours)
        {
            if (!calibration.TryGetValue((q.Category, type), out BboCalibration? c)) { skipped.Add($"{type} {theirs:N0} (no sourced {q.Category} quest to calibrate)"); return null; }
            if (c.Decision is not ("match" or "scaled")) { skipped.Add($"{type} {theirs:N0} ({c.Decision}: n {c.N}, median x{c.Median:0.##})"); return null; }
            int value = c.Decision == "match" ? theirs : (int)Math.Round(theirs / c.Median);
            // Sanity guard: far above our guess and above every sourced value of the category = not a 0.70 value.
            if (value > 3 * Math.Max(ours, c.OursMedian) && value > c.OursMax)
            {
                rejected.Add($"{type} {value:N0} (> 3x ours {ours:N0} / median {c.OursMedian:N0} and > sourced max {c.OursMax:N0})");
                return null;
            }
            calibrations.Add($"{type} {c.Decision}{(c.Decision == "scaled" ? $" /{c.Median:0.##}" : "")} n {c.N}");
            if (c.Decision == "scaled") scaledAny = true;
            return value;
        }

        void Field(string type, int? theirs, int ours, Action<int> set)
        {
            if (theirs is not int t) return;
            if (Calibrated(type, t, ours) is not int v || v == ours) return;
            set(v);
            changes.Add($"{type} {ours:N0}->{v:N0}");
        }
        Field("silver", r.Silver, q.Gold, v => q.Gold = v);
        Field("reputation", r.Reputation, q.Reputation, v => q.Reputation = v);
        Field("amity", r.Amity, q.Amity, v => q.Amity = v);

        if (clientExp && r.Experience.Count > 0) skipped.Add("EXP (the 0.70 client's ebooktask.ini value is kept)");
        else
        {
            var exp = new List<(string Skill, int Value)>();
            foreach ((string skill, int theirs) in r.Experience)
            {
                if (!skill.StartsWith("SKILL_", StringComparison.Ordinal) && skill != "PROFESSION") { skipped.Add($"EXP {theirs:N0} '{skill}' (no server skill)"); continue; }
                if (Calibrated("exp:" + skill, theirs, BboOurs(q, "exp:" + skill)) is int v) exp.Add((skill, v));
            }
            if (exp.Count > 0)
            {
                (string mainSkill, int mainValue) = exp.FirstOrDefault(e => e.Skill == q.Skill) is { Skill: not null } same ? same : exp[0];
                if (mainSkill != q.Skill || mainValue != q.Experience)
                {
                    changes.Add($"EXP {q.Experience:N0} {q.Skill}->{mainValue:N0} {mainSkill}");
                    q.Skill = mainSkill;
                    q.Experience = mainValue;
                }
                foreach ((string s, int v) in exp.Where(e => e.Skill != mainSkill))
                {
                    int old = q.SkillRewards?.GetValueOrDefault(s) ?? 0;
                    if (old == v) continue;
                    q.SkillRewards ??= new SortedDictionary<string, int>(StringComparer.Ordinal);
                    q.SkillRewards[s] = v;
                    changes.Add($"{s} {old:N0}->{v:N0}");
                }
            }
        }

        // Items: 0.70 items only, amounts no larger than the item's amount in sourced quests (1 when no sourced quest pays it),
        // and only in a category whose rewards proved unchanged.
        bool calibratedCategory = calibration.Values.Any(c => c.Category == q.Category && c.Decision == "match");
        var items = new List<QuestItemOut>();
        var unknown = new List<string>();
        foreach ((string key, int count) in r.ItemKeys) (KnownItem(key) ? items : null)?.Add(new QuestItemOut { Name = key, Amount = count });
        unknown.AddRange(r.ItemKeys.Where(k => !KnownItem(k.Key)).Select(k => $"{k.Key} x{k.Count}"));
        foreach ((string name, int count) in r.NamedItems)
        {
            if (V4ItemKey(name) is { } key && KnownItem(key)) items.Add(new QuestItemOut { Name = key, Amount = count });
            else unknown.Add($"'{name}' x{count}");
        }
        if (unknown.Count > 0) skipped.Add("items " + string.Join(", ", unknown) + " (no 0.70 item)");
        if (items.Count > 0)
        {
            var implausible = items.Where(i => i.Amount > Math.Max(1, sourcedAmounts.GetValueOrDefault(i.Name))).ToList();
            if (clientExp) skipped.Add("items (the 0.70 client's ebooktask.ini list is kept)");
            else if (!calibratedCategory) skipped.Add($"items {string.Join(", ", items.Select(i => $"{NameOf(i.Name)} x{i.Amount}"))} (category {q.Category} not calibrated)");
            else if (r.Choose && unknown.Count > 0) skipped.Add("items (a choice list with items that are not 0.70 items)");
            else if (implausible.Count > 0) rejected.Add($"items {string.Join(", ", implausible.Select(i => $"{NameOf(i.Name)} x{i.Amount}"))} (more than any sourced quest pays)");
            else
            {
                var old = q.RewardItems ?? new List<QuestItemOut>();
                bool same = old.Count == items.Count && old.All(o => items.Any(n => n.Name == o.Name && n.Amount == o.Amount));
                if (!same)
                {
                    changes.Add((r.Choose ? "choose one of " : "items ") + string.Join(", ", items.Select(i => $"{NameOf(i.Name)} x{i.Amount}"))
                        + (old.Count > 0 ? " (was " + string.Join(", ", old.Select(i => $"{NameOf(i.Name)} x{i.Amount}")) + ")" : ""));
                    q.RewardItems = items;
                    q.RewardChoice = r.Choose ? true : null;
                }
            }
        }

        if (skipped.Count > 0) BboNote("quests", $"{id} [{q.Category}]: skipped " + string.Join("; ", skipped));
        if (rejected.Count > 0) { BboCount(_bboRejected, "quests"); BboNote("quests", $"{id} [{q.Category}]: rejected " + string.Join("; ", rejected)); }
        if (changes.Count == 0)
        {
            if (rejected.Count == 0) BboCount(_bboSkipped, "quests");
            return;
        }
        string text = $"rewards bbo-1.9 ({string.Join(", ", changes)}): BBO 1.9 English client NewTask.idres [NewTask-{r.Group}-{q.Id}-B] "
            + $"{(scaledAny ? BboScaledTag : BboTag)} (calibrated on the sourced {q.Category} quests: {string.Join(", ", calibrations.Distinct())})";
        q.Source = GuessedRewardsV3.IsMatch(q.Source) ? GuessedRewardsV3.Replace(q.Source, _ => text, 1) : q.Source + "; " + text;
        BboCount(_bboApplied, "quests");
    }

    // ----------------------------------------------------------------- discoveries

    private static readonly Regex BboSpotTag = new(@"spot[^;]*?\[(high|medium|low|estimate)\b[^\]]*\]", RegexOptions.Compiled);

    private void ApplyBboDiscoveries(List<SortedDictionary<string, string>> rows)
    {
        static float? F(string s) => float.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out float v) ? v : null;
        var byId = _discoveries.ToLookup(d => d.Id);
        var spots = new List<(DiscoveryOut D, SortedDictionary<string, string> Row, int Scene, float X, float Z)>();
        foreach (var row in rows)
        {
            if (!int.TryParse(row.GetValueOrDefault("id"), out int id) || (byId[id].FirstOrDefault(x => x.Key == row.GetValueOrDefault("key")) ?? byId[id].FirstOrDefault()) is not { } d)
            { BboNote("discoveries", $"{row.GetValueOrDefault("id")} {row.GetValueOrDefault("name")}: no discovery with that id"); continue; }
            if (d.Key != row.GetValueOrDefault("key")) { BboNote("discoveries", $"{id} {d.Name}: BBO row is for {row.GetValueOrDefault("key")}, ours is {d.Key}: skipped"); continue; }
            if (!int.TryParse(row.GetValueOrDefault("bbo_scene"), out int scene) || scene is not (1000001 or 1000003) || F(row["bbo_x"]) is not float x || F(row["bbo_z"]) is not float z)
            { BboNote("discoveries", $"{id} {d.Name}: BBO spot '{row.GetValueOrDefault("bbo_scene")} {row.GetValueOrDefault("bbo_x")},{row.GetValueOrDefault("bbo_z")}' is not on the world map"); continue; }
            spots.Add((d, row, scene, x, z));
        }
        // Frame check against the sourced ([medium]+) spots: same world scene and the same coordinates.
        var sourced = spots.Where(s => BboSpotTag.Match(s.D.Source) is { Success: true } m && m.Groups[1].Value is "high" or "medium").ToList();
        var distances = sourced.Where(s => s.D.Scene == s.Scene).Select(s => Math.Sqrt((s.D.X - s.X) * (s.D.X - s.X) + (s.D.Z - s.Z) * (s.D.Z - s.Z))).OrderBy(x => x).ToList();
        double median = distances.Count == 0 ? double.MaxValue : distances[(distances.Count - 1) / 2];
        _bboFrame = new
        {
            SourcedSpots = sourced.Count, SameScene = distances.Count, MedianDistance = Math.Round(median, 2),
            Within5 = distances.Count(x => x <= 5), Within30 = distances.Count(x => x <= 30),
        };
        if (distances.Count < 20 || median > 10)
        {
            BboNote("discoveries", $"frame check failed ({distances.Count} sourced spots, median {median:0.#}): no BBO coordinate applied");
            BboCount(_bboSkipped, "discoveries", spots.Count);
            return;
        }
        foreach (var s in sourced.Where(s => s.D.Scene != s.Scene || Math.Sqrt((s.D.X - s.X) * (s.D.X - s.X) + (s.D.Z - s.Z) * (s.D.Z - s.Z)) > 30))
            BboNote("discoveries", $"{s.D.Id} {s.D.Name}: sourced spot {s.D.Scene} ({s.D.X:0.#}, {s.D.Z:0.#}) vs BBO {s.Scene} ({s.X:0.#}, {s.Z:0.#}): kept ours");
        // A coordinate the BBO e-book gives to three or more discoveries is a placeholder, not a spot.
        var shared = spots.GroupBy(s => (s.Scene, s.X, s.Z)).Where(g => g.Count() >= 3).Select(g => g.Key).ToHashSet();
        foreach (var s in spots)
        {
            Match tag = BboSpotTag.Match(s.D.Source);
            string level = tag.Success ? tag.Groups[1].Value : "";
            if (level is "high" or "medium") { BboCount(_bboSkipped, "discoveries"); continue; }
            if (!tag.Success) { BboCount(_bboSkipped, "discoveries"); BboNote("discoveries", $"{s.D.Id} {s.D.Name}: no spot tag in the source: kept"); continue; }
            if (shared.Contains((s.Scene, s.X, s.Z))) { BboCount(_bboRejected, "discoveries"); BboNote("discoveries", $"{s.D.Id} {s.D.Name}: BBO spot ({s.X}, {s.Z}) is shared by 3+ discoveries: rejected"); continue; }
            string port = s.Row.GetValueOrDefault("bbo_near_port") ?? "";
            string text = $"spot ({s.X.ToString("0.#", CultureInfo.InvariantCulture)}, {s.Z.ToString("0.#", CultureInfo.InvariantCulture)}) on the world map near {port}: "
                + $"BBO 1.9 English client EBookInfo.ini discovery list ({s.Row.GetValueOrDefault("bbo_sf_id")}) {BboMediumTag} (was {tag.Value})";
            s.D.Source = s.D.Source.Remove(tag.Index, tag.Length).Insert(tag.Index, text);
            s.D.Scene = s.Scene;
            s.D.X = s.X;
            s.D.Z = s.Z;
            BboCount(_bboApplied, "discoveries");
        }
    }

    // ----------------------------------------------------------------- icons and texts

    private void ApplyBboIcons(List<SortedDictionary<string, string>> rows)
    {
        foreach (var row in rows)
        {
            string key = row.GetValueOrDefault("key") ?? "";
            if (!int.TryParse(row.GetValueOrDefault("bbo_photo"), out int photo) || !_goods.TryGetValue(key, out GoodsOut? goods))
            { BboCount(_bboSkipped, "icons"); BboNote("icons", $"{key}: not a server article"); continue; }
            string source = _goodsSources.GetValueOrDefault(key) ?? "";
            if (Regex.IsMatch(source, @"photo \d+ \(client stuff\.ini\) \[high\]")) { BboCount(_bboSkipped, "icons"); BboNote("icons", $"{key}: 0.70 client photo kept ({goods.Photo})"); continue; }
            string file = row.GetValueOrDefault("bbo_file") ?? "";
            if (goods.Photo != photo)
            {
                BboNote("icons", $"{key} {NameOf(key)}: photo {goods.Photo} -> {photo}");
                goods.Photo = photo;
            }
            if (!source.Contains("BBO 1.9 client " + file, StringComparison.Ordinal))
                _goodsSources[key] = (source.Length > 0 ? source + " | " : "") + $"photo {photo}: BBO 1.9 client {file} (icon ids identical to 0.70) {BboMediumTag}";
            BboCount(_bboApplied, "icons");
        }
    }

    private void ApplyBboTexts(List<SortedDictionary<string, string>> rows)
    {
        foreach (var row in rows)
        {
            string key = row.GetValueOrDefault("key") ?? "", text = row.GetValueOrDefault("text") ?? "";
            if (!_goodsSources.ContainsKey(key) || HandHasGoods(key)) { BboCount(_bboSkipped, "texts"); BboNote("texts", $"{key}: not a generated server article"); continue; }
            if (Regex.IsMatch(text, @"\d")) { BboCount(_bboRejected, "texts"); BboNote("texts", $"{key}: text has a number"); continue; }
            _goodsSources[key] += $" | what it is: \"{text}\" (BBO 1.9 client {row.GetValueOrDefault("bbo_file")}) {BboMediumTag}";
            BboCount(_bboApplied, "texts");
        }
    }

    // ----------------------------------------------------------------- instance drops

    /// <summary>A BBO instance-list candidate on an ordinary monster: 1 % a kill [estimate, slow journey]. It was 20 % shared
    /// among the candidates (5 % each), which gave a Hurricane run several Flawless diamonds.</summary>
    private const int BboCandidateChance = 1;

    /// <summary>Price from which a candidate counts as a prize and is not put on ordinary monsters.</summary>
    private const int BboCandidatePrizePrice = 100_000;

    private void ApplyBboInstanceDrops(List<SortedDictionary<string, string>> rows)
    {
        var byName = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var (key, name) in _client.Names.OrderBy(p => p.Key, StringComparer.Ordinal))
        {
            string n = Regex.Replace(name.ToLowerInvariant(), "[^a-z0-9]", "");
            if (n.Length > 0 && KnownItem(key)) byName.TryAdd(n, key);
        }
        foreach (var instance in rows.GroupBy(r => r.GetValueOrDefault("instance_key") ?? "").OrderBy(g => g.Key, StringComparer.Ordinal))
        {
            var scenes = (instance.First().GetValueOrDefault("our_scenes") ?? "").Split(';', StringSplitOptions.RemoveEmptyEntries)
                .Select(s => int.TryParse(s, out int v) ? v : 0).Where(v => v > 0).ToHashSet();
            if (scenes.Count == 0) continue; // a BBO-only instance
            // The 0.70 e-book gives the old copies' loot (EB040701-EB040705: instances.json FloorBossLoot); BBO's list is not used there.
            if (instance.Key.StartsWith("oldcopy", StringComparison.Ordinal)) { BboCount(_bboSkipped, "drops"); BboNote("drops", $"{instance.Key}: 0.70 e-book loot wins (instances.json FloorBossLoot)"); continue; }
            var candidates = new List<string>();
            var unknown = new List<string>();
            foreach (var row in instance.OrderBy(r => int.TryParse(r.GetValueOrDefault("slot"), out int s) ? s : 0))
            {
                string name = row.GetValueOrDefault("item_name") ?? "";
                if (byName.TryGetValue(Regex.Replace(name.ToLowerInvariant(), "[^a-z0-9]", ""), out string? key)) { if (!candidates.Contains(key)) candidates.Add(key); }
                else unknown.Add(name);
            }
            // Items a sourced table of the same instance already drops (boss prizes, Rare Gold) stay where the research put them.
            var placed = _monsters.Where(m => scenes.Contains(m.Scene) && m.Loot != null && !m.Loot.StartsWith("tier", StringComparison.Ordinal) && !m.Loot.StartsWith("model", StringComparison.Ordinal))
                .SelectMany(m => _lootTables.GetValueOrDefault(m.Loot!) ?? new List<LootOut>()).Select(d => d.Item).ToHashSet(StringComparer.Ordinal);
            var already = candidates.Where(placed.Contains).ToList();
            candidates.RemoveAll(placed.Contains);
            // Prizes (a Flawless diamond is worth 1,000,000) stay with the bosses, quests and chests that the research gives them:
            // BBO's list would put them on every ordinary monster (slow journey, AGENTS.md).
            var prizes = candidates.Where(k => _goods.TryGetValue(k, out GoodsOut? g) && g.Price >= BboCandidatePrizePrice).ToList();
            candidates.RemoveAll(prizes.Contains);
            if (prizes.Count > 0) BboNote("drops", $"{instance.Key}: prizes kept off ordinary monsters ({string.Join(", ", prizes.Select(NameOf))})");
            BboNote("drops", $"{instance.Key}: {candidates.Count} 0.70 item(s) as candidates ({string.Join(", ", candidates.Select(NameOf))}); "
                + $"{already.Count} already dropped by a sourced table of the instance ({string.Join(", ", already.Select(NameOf))}); {unknown.Count} not 0.70 items");
            if (candidates.Count == 0) { BboCount(_bboSkipped, "drops"); continue; }
            int chance = BboCandidateChance;
            int touched = 0, sourcedSpawns = 0;
            foreach (MonsterOut m in _monsters.Where(m => scenes.Contains(m.Scene)).OrderBy(m => m.Id))
            {
                string? table = m.Loot;
                if (table == null && _lootByModel.TryGetValue(m.Model, out string? byModel)) table = byModel;
                if (table == null) for (int tier = Math.Max(0, m.Level); tier >= 0 && table == null; tier--) if (_lootTables.ContainsKey("tier" + tier)) table = "tier" + tier;
                if (table == null || !(table.StartsWith("tier", StringComparison.Ordinal) || table.StartsWith("model", StringComparison.Ordinal))) { sourcedSpawns++; continue; }
                string own = $"bbo:{instance.Key}:{table}";
                if (!_lootTables.ContainsKey(own))
                {
                    var list = (_lootTables.GetValueOrDefault(table) ?? new List<LootOut>()).Select(d => new LootOut { Item = d.Item, Amount = d.Amount, AmountMax = d.AmountMax, ChancePercent = d.ChancePercent }).ToList();
                    foreach (string key in candidates.Where(k => list.All(d => d.Item != k))) list.Add(new LootOut { Item = key, ChancePercent = chance });
                    _lootTables[own] = list;
                }
                m.Loot = own;
                m.Source += $"; drops: guessed table {table} + candidates of the BBO 1.9 client CopyInfos.ini list [{instance.Key}] ({candidates.Count} 0.70 items, {chance}% each [estimate]; no prize of 100,000+ silver) {BboTag}";
                touched++;
            }
            if (touched > 0) BboCount(_bboApplied, "drops");
            else BboCount(_bboSkipped, "drops");
            BboNote("drops", $"{instance.Key}: {touched} monster(s) with a guessed table got the candidates, {sourcedSpawns} with a sourced table kept theirs");
        }
    }
}
