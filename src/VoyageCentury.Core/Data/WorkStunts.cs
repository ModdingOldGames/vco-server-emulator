using System.Text.Json;
using System.Text.RegularExpressions;
using VoyageCentury.Core.Configuration;

namespace VoyageCentury.Core.Data;

/// <summary>A 0.70 "work" stunt of the skill-development routes (WORK_USKILL_*: Suspend.ini hover texts) [client text, parsed].</summary>
public sealed class WorkStunt
{
    public string Key { get; set; } = "";
    public string Title { get; set; } = "";
    public string Text { get; set; } = "";
    public int MaxLevel { get; set; } = 5;
    public bool Active { get; set; }
    public bool Sea { get; set; }
    /// <summary>A WORK_MAKE_* key (the route window's third page: crafting/gathering knowledge, MakePoints).</summary>
    public bool Make { get; set; }
    /// <summary>Point pool of the route window page the key belongs to: "Sea", "Land" or "Make" (docs/systems-070.md).</summary>
    public string Pool => Make ? "Make" : Sea ? "Sea" : "Land";
    public int SpCost { get; set; }
    public int CooldownSeconds { get; set; }
    public int DurationSeconds { get; set; }
    /// <summary>Other work stunts (key, level) and skills (key, level) the tree asks for first.</summary>
    public List<(string Key, int Level)> Requires { get; } = [];
    /// <summary>Buff of the same title (Buffs.ini) the active stunt casts, if the client has one.</summary>
    public string Buff { get; set; } = "";
    /// <summary>A passive stunt (tree text "Skill type: Positive/Passive skills"): its effect holds while it is learned.</summary>
    public bool Passive { get; set; }
    /// <summary>The number each level's line of the tree text names ("Level 3:15% reduction" -> 15), index 0 = level 1.</summary>
    public List<double> LevelValues { get; } = [];

    /// <summary>The level's number (the last line's for higher levels; 0 when the tree text has none).</summary>
    public double ValueAt(int level) => level <= 0 || LevelValues.Count == 0 ? 0 : LevelValues[Math.Min(level, LevelValues.Count) - 1];
}

/// <summary>
/// The work stunt tree (0.70 skill development routes, dialog "SelectWork 1-5" + WORK_USKILL_* icons): read from the
/// generated hover-text catalogue (catalog-tooltips.json "Other"): the WORK_USKILL_X text gives cost/cooldown/effect,
/// WORK_USKILL_X1 the route data ("Requirement: Level 5 Powder Knowledge", "Highest level:5", "Skill type:active skill",
/// "effect duration:30 seconds"). docs/systems-070.md.
/// </summary>
public static class WorkStuntCatalog
{
    private static readonly object Gate = new();
    public static IReadOnlyDictionary<string, WorkStunt> Stunts { get; private set; } = new Dictionary<string, WorkStunt>();

    public static WorkStunt? Find(string key) => Stunts.TryGetValue(key, out WorkStunt? stunt) ? stunt
        : key.StartsWith("WORK_USKILL_", StringComparison.OrdinalIgnoreCase) && key.Length > 0 && char.IsDigit(key[^1])
            && Stunts.TryGetValue(key.TrimEnd('0', '1', '2', '3', '4', '5', '6', '7', '8', '9'), out stunt) ? stunt : null;

    private sealed class TipFile
    {
        public List<Tip> Other { get; set; } = [];
    }

    private sealed class Tip
    {
        public string Key { get; set; } = "";
        public string Title { get; set; } = "";
        public List<string> Lines { get; set; } = [];
        public int? SpCost { get; set; }
    }

    public static void Load(EmulatorSettings settings, BuffCatalog buffs)
    {
        var stunts = new Dictionary<string, WorkStunt>(StringComparer.OrdinalIgnoreCase);
        string path = Path.Combine(GeneratedContent.Folder(settings), "catalog-tooltips.json");
        if (File.Exists(path))
        {
            try
            {
                var file = JsonSerializer.Deserialize<TipFile>(File.ReadAllText(path), new JsonSerializerOptions { PropertyNameCaseInsensitive = true });
                List<Tip> tips = file?.Other.Where(t => t.Key.StartsWith("WORK_USKILL_", StringComparison.OrdinalIgnoreCase)).ToList() ?? [];
                // The route windows name the tooltip variants (suspend="WORK_USKILL_PJGL3"); the key itself has no digit.
                foreach (Tip tip in tips.Where(t => !char.IsDigit(t.Key[^1])))
                    stunts[tip.Key] = Parse(tip, tips.FirstOrDefault(t => t.Key.Equals(tip.Key + "1", StringComparison.OrdinalIgnoreCase))
                        ?? tips.FirstOrDefault(t => char.IsDigit(t.Key[^1]) && t.Key.TrimEnd('0', '1', '2', '3', '4', '5', '6', '7', '8', '9').Equals(tip.Key, StringComparison.OrdinalIgnoreCase)));
                // WORK_MAKE_* (crafting and gathering knowledge): the tooltip holds the tree data itself ("Highest Level:1").
                foreach (Tip make in file?.Other.Where(t => t.Key.StartsWith("WORK_MAKE_", StringComparison.OrdinalIgnoreCase)) ?? [])
                {
                    WorkStunt stunt = Parse(make, make);
                    stunt.Make = true;
                    stunt.Sea = false;
                    stunt.Active = false;
                    stunts[stunt.Key] = stunt;
                }
                // Tree-only entries (passives that have no own tooltip): "WORK_USKILL_HYZS1" -> WORK_USKILL_HYZS.
                foreach (Tip tree in tips.Where(t => char.IsDigit(t.Key[^1])))
                {
                    string key = tree.Key.TrimEnd('0', '1', '2', '3', '4', '5', '6', '7', '8', '9');
                    if (!stunts.ContainsKey(key)) stunts[key] = Parse(new Tip { Key = key, Title = tree.Title }, tree);
                }
                var byTitle = stunts.Values.GroupBy(s => TitleKey(s.Title)).ToDictionary(g => g.Key, g => g.First().Key);
                foreach ((string alias, string key) in RequirementAliases)
                    if (stunts.ContainsKey(key)) byTitle.TryAdd(alias, key);
                foreach (WorkStunt stunt in stunts.Values)
                {
                    List<(string Key, int Level)> wanted = stunt.Requires.ToList();
                    stunt.Requires.Clear();
                    foreach ((string name, int level) in wanted)
                        if (name.StartsWith("SKILL_", StringComparison.Ordinal)) stunt.Requires.Add((name, level));
                        else if (byTitle.TryGetValue(TitleKey(name), out string? key) && key != stunt.Key) stunt.Requires.Add((key, level));
                    stunt.Buff = StuntBuffs.TryGetValue(stunt.Key, out string? fixedBuff) && buffs.ByKey.ContainsKey(fixedBuff) ? fixedBuff
                        : buffs.ByKey.Values.FirstOrDefault(b => !b.Debuff && TitleKey(b.Title.TrimEnd('.')) == TitleKey(stunt.Title))?.Key ?? "";
                    if (PeriodDurations.TryGetValue(stunt.Key, out int seconds)) stunt.DurationSeconds = seconds;
                    if (LevelValueFixes.TryGetValue(stunt.Key, out double[]? values)) { stunt.LevelValues.Clear(); stunt.LevelValues.AddRange(values); }
                }
            }
            catch (Exception exception) when (exception is IOException or JsonException) { }
        }
        lock (Gate) Stunts = stunts;
    }

    /// <summary>
    /// Cooldowns a period source settles where the 0.70 client contradicts itself. Tornado Slash: hover text "3 minutes",
    /// route tree "Cooldown:3 sec" (also CN woniu and BBO); the English 0.70-era IGG e-book (EB040432, 2009-02, research-070
    /// igg-site/route_skills_found.csv [medium-high]) gives 30 s, which its Reform passive (-5 s a level) presupposes.
    /// 3 s made a 70-90 % area attack the strongest land attack by far (docs/research/bbo-wiki-crossref-skills.md).
    /// </summary>
    private static readonly Dictionary<string, int> PeriodCooldowns = new(StringComparer.OrdinalIgnoreCase) { ["WORK_USKILL_XFZ"] = 30 };

    /// <summary>A title compared case- and space-blind ("Chain Canister Ball  Knowledge" in the tree has two spaces).</summary>
    private static string TitleKey(string title) => Regex.Replace(title.Trim(), @"\s+", " ").ToLowerInvariant();

    /// <summary>
    /// Buffs a stunt casts where the title match picks the wrong one: Fusillade (SS) has the client buff BF2003 "Reduces time
    /// for set the cannonball by 10%", but the article buff BF0030 "Fusillade" (+15 cannon hit) comes first in Buffs.ini
    /// (sea stunts audit 2026-12-17).
    /// </summary>
    private static readonly Dictionary<string, string> StuntBuffs = new(StringComparer.OrdinalIgnoreCase) { ["WORK_USKILL_SS"] = "BF2003" };

    /// <summary>
    /// Durations where the 0.70 texts disagree. Iron Wall (TB): hover text "in 15 minutes", route tree "Duration:15sec", with a
    /// 10-minute cooldown and 300 SP; 15 minutes made it permanent (every sea battle under +15 dodge), so the tree's 15 s
    /// [0.70 tree; sea stunts audit 2026-12-17].
    /// </summary>
    private static readonly Dictionary<string, int> PeriodDurations = new(StringComparer.OrdinalIgnoreCase) { ["WORK_USKILL_TB"] = 15 };

    /// <summary>
    /// Level lines the 0.70 tree text gets wrong: Chain Canister Ball Knowledge's "Level 2" line repeats level 1 (10 %), its
    /// siblings (Canister / Armour Piercing Ball Knowledge) go 10, 20, 30, 40, 50 [0.70 pattern; estimate for level 2].
    /// </summary>
    private static readonly Dictionary<string, double[]> LevelValueFixes = new(StringComparer.OrdinalIgnoreCase) { ["WORK_USKILL_WGSJ"] = [10, 20, 30, 40, 50] };

    /// <summary>
    /// Requirement names in the 0.70 trees that are not a stunt's title: "Sailor Enhancement" = Strengthen Sailor (SSQH, Strengthen
    /// All needs it at 5), "Strengthen Defense" = Strengthens Defense (QHJB, Aim), "Armor Piercing Ball Knowledge" = Armour
    /// Piercing Ball Knowledge (SXSJ, Reserving Cannon Hit). Self-references ("Ship's Hull Enhancement" in its own tree) drop.
    /// </summary>
    private static readonly (string Alias, string Key)[] RequirementAliases =
    [
        ("sailor enhancement", "WORK_USKILL_SSQH"),
        ("ship's hull enhancement", "WORK_USKILL_CTQH"),
        ("strengthen defense", "WORK_USKILL_QHJB"),
        ("armor piercing ball knowledge", "WORK_USKILL_SXSJ"),
    ];

    private static int Seconds(Match m) => m.Success ? int.Parse(m.Groups[1].Value) * (m.Groups[2].Value.StartsWith("min", StringComparison.OrdinalIgnoreCase) ? 60 : 1) : 0;

    private static WorkStunt Parse(Tip tip, Tip? tree)
    {
        string text = string.Join(" ", tip.Lines);
        string treeText = tree == null ? "" : string.Join(" / ", tree.Lines);
        string all = text + " " + treeText;
        var stunt = new WorkStunt { Key = tip.Key.ToUpperInvariant(), Title = tip.Title.Trim(), Text = text };
        if (Regex.Match(treeText, @"Highest\s*level\s*:\s*(\d+)", RegexOptions.IgnoreCase) is { Success: true } max) stunt.MaxLevel = int.Parse(max.Groups[1].Value);
        stunt.Active = Regex.IsMatch(treeText, @"type\s*:\s*active", RegexOptions.IgnoreCase) || (tree == null && Regex.IsMatch(text, @"cool\s*down", RegexOptions.IgnoreCase));
        stunt.Passive = Regex.IsMatch(treeText, @"type\s*:\s*(?:positive|passive)", RegexOptions.IgnoreCase);
        // "Level 1:5% reduction / Level 2:10% reduction" (or "1 point: Reduces cooldown by 2 sec").
        foreach (Match level in Regex.Matches(treeText, @"(?:Level\s*(\d+)\s*:|(\d+)\s*points?\s*:)\s*([^/]*)", RegexOptions.IgnoreCase))
        {
            Match number = Regex.Match(level.Groups[3].Value, @"(\d+(?:\.\d+)?)");
            if (number.Success) stunt.LevelValues.Add(double.Parse(number.Groups[1].Value, System.Globalization.CultureInfo.InvariantCulture));
        }
        if (Regex.Match(all, @"(?:SP\s*cost\s*:?\s*(\d+))|(?:costs?\s*(\d+)\s*SP)|(?:uses up\s*(\d+)\s*SP)|(?:(\d+)\s*SP\s*cost)", RegexOptions.IgnoreCase) is { Success: true } sp)
            stunt.SpCost = int.Parse(sp.Groups.Cast<Group>().Skip(1).First(g => g.Success).Value);
        stunt.CooldownSeconds = Seconds(Regex.Match(all, @"cool\s*-?\s*down\s*(?:time)?\s*(?:of|:)?\s*(\d+)\s*(min|sec)", RegexOptions.IgnoreCase));
        if (PeriodCooldowns.TryGetValue(stunt.Key, out int period)) stunt.CooldownSeconds = period;
        stunt.DurationSeconds = Seconds(Regex.Match(all, @"(?:duration\s*:?\s*|for\s*|over\s*|in\s*)(\d+)\s*(min|sec)", RegexOptions.IgnoreCase));
        // Union of SeaWnd in the five 0.70 dlg*SkillRoute.xml files. The server
        // can run without the UI files. Tooltip wording misses e.g. Rapid Firing.
        const string prefix = "WORK_USKILL_";
        stunt.Sea = stunt.Key.StartsWith(prefix, StringComparison.Ordinal) && stunt.Key[prefix.Length..] is
            "CJB" or "CTQH" or "DDYJ" or "DMSJ" or "EWZJ" or "FHF" or "FHW" or "FQH" or "GGZY" or "HB" or
            "HYZS" or "JD" or "JIANSHOU" or "JJDS" or "JS" or "KSBL" or "LS" or "MZJ" or "PHJX" or "PJGL" or
            "PS" or "QHJB" or "QHQS" or "QHSL" or "QHZJ" or "QLTZ" or "QMQH" or "QS" or "QX" or "SGZS" or
            "SJJQ" or "SLYS" or "SMC" or "SS" or "SSQH" or "SXSJ" or "SXZJ" or "TB" or "TJ" or "WGSJ" or
            "XLDS" or "XLH" or "XLPJ" or "XS" or "YJCL" or "YLS" or "ZHG" or "ZJZS" or "ZTXL" or "ZY";
        if (Regex.Match(treeText, @"Requirement\s*:(.*?)(?:/|$)", RegexOptions.IgnoreCase) is { Success: true } requirement)
        {
            string need = requirement.Groups[1].Value;
            foreach (Match m in Regex.Matches(need, @"(\d+)\s*(?:points\s*)?Sea\s*(?:fight|battle)\s*skill|Sea\s*(?:fight|battle)\s*skill\s*(\d+)", RegexOptions.IgnoreCase))
                stunt.Requires.Add(("SKILL_SEABATTLE", int.Parse(m.Groups[1].Success && m.Groups[1].Value.Length > 0 ? m.Groups[1].Value : m.Groups[2].Value)));
            foreach (Match m in Regex.Matches(need, @"Level\s*(\d+)\s+([A-Za-z' ]+?)(?=,|\?|\band\b|\d|\.|$)", RegexOptions.IgnoreCase))
                stunt.Requires.Add((m.Groups[2].Value.Trim(), int.Parse(m.Groups[1].Value)));
            foreach (Match m in Regex.Matches(need, @"([A-Za-z' ]+?)\s+level\s*(\d+)", RegexOptions.IgnoreCase))
                if (!m.Groups[1].Value.Trim().Equals("null", StringComparison.OrdinalIgnoreCase)) stunt.Requires.Add((m.Groups[1].Value.Trim(), int.Parse(m.Groups[2].Value)));
        }
        return stunt;
    }
}
