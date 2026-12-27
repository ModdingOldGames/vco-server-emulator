using System.Globalization;
using System.Text.RegularExpressions;

namespace VoyageCentury.Core.Data;

/// <summary>
/// One special skill in the tree of one profession (0.70 dlg*SkillRoute, Suspend.ini WORK_USKILL_*1-5): its highest level there,
/// the special skills it stands on and how many points must already be spent on its page. The professions differ: Mind's Eye
/// asks a Treasure Hunter for 5 points, a Royal Military Officer for 10 and a Caribbean Pirate for 15.
/// </summary>
public sealed record WorkStuntNode(int Profession, string Key, int MaxLevel, int Points, IReadOnlyList<(string Key, int Level)> Requires);

/// <summary>
/// The five trees, read from the route windows' own hover texts, and the rule for learning in them (docs/systems-070.md
/// "Skill routes"). "10 points Land Battle skill" means points, not a skill's level: the client's Chinese texts say "land battle
/// skill points" throughout (window_template/suspend) [0.70]. That they must be spent on that page, not merely earned, is how
/// such a tree reads [server reading, coordinator 2026-12-26].
/// </summary>
public static class WorkStuntTree
{
    public const int Professions = 5;
    private const string Prefix = "WORK_USKILL_";

    /// <summary>Two texts of the Armed Businessman's tree ask for the skill itself; the Chinese ones name the one before it.</summary>
    private static readonly Dictionary<string, (string Key, int Level)> Corrected = new()
    {
        ["5 WORK_USKILL_CTQH"] = ("WORK_USKILL_FQH", 5),
        ["5 WORK_USKILL_SSQH"] = ("WORK_USKILL_CTQH", 5),
    };

    /// <summary>Names in the requirements that are no special skill's title.</summary>
    private static readonly Dictionary<string, string> Aliases = new()
    {
        ["frenzy"] = "WORK_USKILL_KB",
        ["strengthendefense"] = "WORK_USKILL_QHJB",
        ["armorpiercingballknowledge"] = "WORK_USKILL_SXSJ",
    };

    private static readonly Regex PointsText = new(@"(?<!level\s*)(?<!\d)(\d+)\s*(?:points?\s*)?(?:Land|Sea)\s*(?:Battle|Fight)(?:\s*skill)?(?:\s*points?)?|(?:Land|Sea)\s*(?:Battle|Fight)\s*skill\s*(\d+)", RegexOptions.IgnoreCase);
    private static readonly Regex LevelFirst = new(@"^Level\s*(\d+)\s*(.+)$", RegexOptions.IgnoreCase);
    private static readonly Regex LevelLast = new(@"^(.+?)\s*level\s*(\d+)$", RegexOptions.IgnoreCase);

    public static Dictionary<(int Profession, string Key), WorkStuntNode> Build(IEnumerable<(string Key, string Title, IReadOnlyList<string> Lines)> tips)
    {
        var nodes = new Dictionary<(int, string), WorkStuntNode>();
        var trees = tips.Where(t => t.Key.StartsWith(Prefix, StringComparison.OrdinalIgnoreCase) && t.Key[^1] is >= '1' and <= '5')
            .GroupBy(t => t.Key[^1] - '0').ToList();
        foreach (var tree in trees)
        {
            var titles = new Dictionary<string, string>();
            foreach (var tip in tree) titles.TryAdd(Plain(tip.Title), tip.Key[..^1].ToUpperInvariant());
            foreach (var tip in tree)
            {
                string key = tip.Key[..^1].ToUpperInvariant();
                int points = 0;
                var requires = new List<(string, int)>();
                string need = tip.Lines.Select(l => Regex.Match(l, @"^\s*Require\w*\s*:(.*)$", RegexOptions.IgnoreCase)).FirstOrDefault(m => m.Success)?.Groups[1].Value ?? "";
                need = PointsText.Replace(need, m =>
                {
                    points = Math.Max(points, Number(m.Groups[1].Success ? m.Groups[1].Value : m.Groups[2].Value));
                    return ",";
                });
                if (Corrected.TryGetValue($"{tree.Key} {key}", out var corrected)) requires.Add(corrected);
                else
                    foreach (string part in Regex.Split(need, @"[,?;]|\band\b", RegexOptions.IgnoreCase).Select(p => p.Trim(' ', '.')))
                    {
                        Match first = LevelFirst.Match(part), last = LevelLast.Match(part);
                        if (!first.Success && !last.Success) continue;
                        (string name, int level) = first.Success ? (first.Groups[2].Value, Number(first.Groups[1].Value)) : (last.Groups[1].Value, Number(last.Groups[2].Value));
                        if ((titles.TryGetValue(Plain(name), out string? other) || Aliases.TryGetValue(Plain(name), out other)) && other != key) requires.Add((other, level));
                    }
                int highest = tip.Lines.Select(l => Regex.Match(l, @"^\s*Highest\s*level\s*:\s*(\d+)", RegexOptions.IgnoreCase)).FirstOrDefault(m => m.Success) is { } max ? Number(max.Groups[1].Value) : 5;
                nodes[(tree.Key, key)] = new WorkStuntNode(tree.Key, key, highest, points, requires);
            }
        }
        return nodes;
    }

    private static int Number(string text) => int.Parse(text, CultureInfo.InvariantCulture);

    private static string Plain(string title) => Regex.Replace(title.ToLowerInvariant(), "[^a-z]", "");

    /// <summary>What keeps a special skill from its next level: <see cref="Reason"/> "tree" (not in this profession's tree), "max"
    /// (Want = its highest level), "points" (Want points on its page, Have spent) or "skill" (Other at level Want, Have).</summary>
    public sealed record Lack(string Key, string Reason, int Want = 0, int Have = 0, string Other = "");

    /// <summary>
    /// Raises special skills one level at a time in whatever order the tree allows, so the order they were clicked or sent in
    /// does not matter: points spent in the same go open the skills above them. Null when all of it can be learned; else what
    /// the first one that is stuck still lacks. <paramref name="levels"/> holds the character's levels and is raised in place.
    /// </summary>
    public static Lack? Raise(int profession, Dictionary<string, int> levels, IEnumerable<KeyValuePair<string, int>> wanted)
    {
        var open = wanted.Where(w => w.Value > 0).ToDictionary(w => w.Key, w => w.Value, StringComparer.OrdinalIgnoreCase);
        while (open.Count > 0)
        {
            Lack? stuck = null;
            string? next = null;
            foreach (string key in open.Keys)
                if (Next(profession, levels, key) is { } lack) stuck ??= lack;
                else { next = key; break; }
            if (next == null) return stuck;
            levels[next] = levels.GetValueOrDefault(next) + 1;
            if (--open[next] == 0) open.Remove(next);
        }
        return null;
    }

    /// <summary>
    /// The levels a plan buys by the trees' rules (bots): always the first entry of the plan that is open and not yet at its
    /// level, a level at a time, until the pages' free points are spent. While everything left in the plan is locked, points go
    /// to skills of the page that ask for nothing, as a player has to do.
    /// </summary>
    public static Dictionary<string, int> Plan(int profession, IReadOnlyDictionary<string, int> levels, IEnumerable<(string Key, int Level)> plan, Func<string, int> freePoints)
    {
        var now = new Dictionary<string, int>(levels, StringComparer.OrdinalIgnoreCase);
        var bought = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        foreach (var page in plan.Where(p => WorkStuntCatalog.Node(profession, p.Key) != null).GroupBy(p => WorkStuntCatalog.Find(p.Key)!.Pool))
        {
            var wanted = page.Select(p => (p.Key, Level: Math.Min(p.Level, WorkStuntCatalog.Node(profession, p.Key)!.MaxLevel))).ToList();
            string[] open = WorkStuntCatalog.Nodes.Values.Where(n => n.Profession == profession && n.Points == 0 && n.Requires.Count == 0
                && WorkStuntCatalog.Find(n.Key)!.Pool == page.Key).Select(n => n.Key).Order(StringComparer.Ordinal).ToArray();
            for (int free = freePoints(page.Key); free > 0; free--)
            {
                var missing = wanted.Where(p => now.GetValueOrDefault(p.Key) < p.Level).ToList();
                if (missing.Count == 0) break;
                string? next = missing.Select(p => p.Key).Concat(open).FirstOrDefault(key => Next(profession, now, key) == null);
                if (next == null) break;
                now[next] = now.GetValueOrDefault(next) + 1;
                bought[next] = bought.GetValueOrDefault(next) + 1;
            }
        }
        return bought;
    }

    /// <summary>What a special skill lacks for its next level at these levels (free points are not looked at), null when nothing.</summary>
    public static Lack? Next(int profession, IReadOnlyDictionary<string, int> levels, string key)
    {
        if (WorkStuntCatalog.Find(key) is not { } stunt || WorkStuntCatalog.Node(profession, stunt.Key) is not { } node) return new(key, "tree");
        if (levels.GetValueOrDefault(stunt.Key) >= node.MaxLevel) return new(key, "max", node.MaxLevel);
        foreach ((string other, int level) in node.Requires)
            if (levels.GetValueOrDefault(other) < level) return new(key, "skill", level, levels.GetValueOrDefault(other), other);
        int spent = levels.Where(l => WorkStuntCatalog.Find(l.Key)?.Pool == stunt.Pool).Sum(l => l.Value);
        return spent < node.Points ? new(key, "points", node.Points, spent) : null;
    }
}
