using VoyageCentury.Core.Data;
using VoyageCentury.Core.Persistence;
using VoyageCentury.Core.Sessions;

namespace VoyageCentury.Core.Population;

/// <summary>
/// What a bot of each profession learns and spends its land, sea and production points on (docs/bots.md "Weapons and
/// professions") [Reborn's own choice, owner 2026-12-26]. The points and their rules are the players': as many as the
/// profession level has earned (ProfessionRule.Points), only special skills of the profession's own 0.70 tree, each with its
/// highest level and requirements. They are kept in the character's record, so the session of a bot near a player has them too.
/// </summary>
public static class BotPlan
{
    /// <summary>Lessons of the profession beyond the weapon; Sea Battle, Voyage and Eloquence every character has from birth.</summary>
    public static string[] Lessons(int profession, string gathering) => profession switch
    {
        BotProfession.Businessman => ["SKILL_LEECHCRAFT", gathering],
        BotProfession.Pirate => [],
        _ => ["SKILL_LEECHCRAFT"],
    };

    /// <summary>How much more (or less) a persona's own mix of activities leans towards what the profession is good at.</summary>
    public static double Lean(int profession, string behaviour) => (profession, behaviour) switch
    {
        (BotProfession.Officer, "Pirate") => 0.15,
        (BotProfession.Guardian, "Grind") => 0.1,
        (BotProfession.Pirate, "Pirate") => 0.1,
        (BotProfession.Hunter, "Trade") => 0.05,
        (BotProfession.Businessman, "Trade") => 0.05,
        (BotProfession.Businessman, "Gather") => 0.05,
        _ => 0,
    };

    private static readonly Dictionary<string, (string, int)[]> ByWeapon = new()
    {
        ["SKILL_SWORD"] = [("JSJT", 5), ("YHCS", 5), ("XLCS", 1), ("CS", 5), ("SJZW", 1)],
        ["SKILL_FALCHION"] = [("DSJT", 5), ("PJHK", 5), ("KK", 1), ("DHZJ", 1), ("SSLK", 5)],
        ["SKILL_AXE"] = [("FSJT", 5), ("ZSPK", 5), ("QLFS", 1), ("TFZL", 1), ("GD", 5)],
        ["SKILL_SHOT"] = [("QXJT", 5), ("JJ", 5), ("SUSE", 1), ("SESHANG", 5), ("SQZW", 1)],
    };

    private static (string Key, int Level)[] Land(int profession) => profession switch
    {
        BotProfession.Officer => [("XY", 3), ("ZZ", 3), ("DBJ", 3), ("DGSH", 3), ("LD", 1), ("XJ", 1)],
        BotProfession.Guardian => [("XY", 3), ("QD", 5), ("JZ", 5), ("ZZ", 3), ("BJ", 3), ("DBJ", 3)],
        BotProfession.Pirate => [("JZ", 3), ("NUMANG", 5), ("KB", 3), ("XY", 3), ("BJ", 2), ("ZZ", 3)],
        BotProfession.Hunter => [("XY", 3), ("SCZY", 5), ("FJZS", 3), ("ZZ", 3), ("JP", 2), ("WXSJ", 4)],
        _ => [("JIJIU", 5), ("RQ", 5), ("KSZL", 5), ("HL", 1), ("QTZL", 5), ("FH", 1)],
    };

    private static (string Key, int Level)[] Sea(int profession) => profession switch
    {
        BotProfession.Officer => [("HYZS", 5), ("ZTXL", 5), ("PJGL", 3), ("DDYJ", 5), ("QS", 1), ("SS", 1), ("SJJQ", 5), ("JS", 5), ("LS", 5)],
        BotProfession.Guardian => [("EWZJ", 5), ("YLS", 5), ("YJCL", 3), ("SGZS", 5), ("TJ", 3), ("JIANSHOU", 3), ("TB", 5)],
        BotProfession.Pirate => [("ZJZS", 5), ("HB", 5), ("JD", 1), ("PJGL", 3), ("SJJQ", 5), ("GGZY", 5), ("XLH", 5), ("QLTZ", 3)],
        BotProfession.Hunter => [("DDYJ", 5), ("FHF", 5), ("ZJZS", 5), ("HB", 5), ("JD", 1), ("QHQS", 4), ("SMC", 5)],
        _ => [("EWZJ", 5), ("XLDS", 5), ("QX", 3), ("YLS", 5), ("JJDS", 5), ("YJCL", 1), ("SGZS", 2)],
    };

    /// <summary>The special skills a pool's points go to, in order: on land the weapon's own first (a gun-bearing Guardian has
    /// none in his tree and starts with the general ones), then the gun's for one who holds a pistol beside a blade; for production those of the trades the character knows.</summary>
    public static IEnumerable<(string Key, int Level)> Points(int profession, string pool, string weapon, Func<string, int> skill, bool pistol = false)
    {
        IEnumerable<(string Key, int Level)> plan = pool switch
        {
            "Land" => Weapon(weapon).Concat(pistol ? Weapon("SKILL_SHOT") : []).Concat(Land(profession)),
            "Sea" => Sea(profession),
            _ => ClientSession.KnowledgeStunts.OrderByDescending(pair => skill(pair.Key)).Where(pair => skill(pair.Key) > 0).SelectMany(pair => pair.Value.Select(key => (key, 1))),
        };
        IEnumerable<(string, int)> Weapon(string held) => HasWeapon(profession, held) ? ByWeapon.GetValueOrDefault(held) ?? [] : [];
        return plan.Select(p => (p.Key.StartsWith("WORK_", StringComparison.Ordinal) ? p.Key : "WORK_USKILL_" + p.Key, p.Level));
    }

    /// <summary>The weapons whose special skills are in the profession's tree (0.70 dlg*SkillRoute).</summary>
    public static bool HasWeapon(int profession, string weapon) => profession switch
    {
        BotProfession.Officer => weapon == "SKILL_SWORD",
        BotProfession.Guardian => weapon is "SKILL_SWORD" or "SKILL_FALCHION" or "SKILL_AXE",
        BotProfession.Pirate => weapon is "SKILL_FALCHION" or "SKILL_AXE",
        _ => weapon == "SKILL_SHOT",
    };

    /// <summary>Spends the points a character has free by ClientSession.RaiseWorkStunts' rules; the special skills raised.</summary>
    public static List<string> Spend(CharacterRecord record, ProfessionRule? rule, int level, string weapon, Func<string, int> skill, bool pistol = false)
    {
        var raised = new List<string>();
        if (record.WorkRoute == 0 || rule == null) return raised;
        var levels = record.UniqueSkills.Where(e => WorkStuntCatalog.Find(e.Key) != null).GroupBy(e => WorkStuntCatalog.Find(e.Key)!.Key, StringComparer.OrdinalIgnoreCase)
            .ToDictionary(g => g.Key, g => g.Max(e => e.Level), StringComparer.OrdinalIgnoreCase);
        int Free(string pool) => rule.Points(pool, level) - levels.Where(l => WorkStuntCatalog.Find(l.Key)!.Pool == pool).Sum(l => l.Value);
        // on a busy server most bots have nothing to spend most of the time
        string[] pools = ClientSession.WorkPools.Where(pool => Free(pool) > 0).ToArray();
        if (pools.Length == 0) return raised;
        foreach ((string key, int more) in WorkStuntTree.Plan(record.WorkRoute, levels, pools.SelectMany(pool => Points(record.WorkRoute, pool, weapon, skill, pistol)), Free))
        {
            if (record.UniqueSkills.FirstOrDefault(e => e.Key.Equals(key, StringComparison.OrdinalIgnoreCase)) is { } entry) entry.Level += more;
            else record.UniqueSkills.Add(new UniqueSkillEntry { Key = key, Level = more });
            raised.Add(WorkStuntCatalog.Find(key)!.Title);
        }
        return raised;
    }
}
