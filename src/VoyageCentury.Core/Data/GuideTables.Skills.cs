namespace VoyageCentury.Core.Data;

// Guide tables about skill and profession levels (docs/guides/skills.md, professions.md).
public static partial class GuideTables
{
    /// <summary>Skill EXP needed from each level to the next, every <c>args</c> levels (default 5) and the last.</summary>
    [GuideTable("skill-exp")]
    private static string SkillExp(Context context, string args)
    {
        var skills = context.Rules.Skills;
        int step = int.TryParse(args, out int s) && s > 0 ? s : 5;
        // The 0.70 cap of a promoted skill (ClientSession.SkillCap: Research070 Patches.SkillCap 120), as the basics table shows.
        int cap = BasicsSkillCap(context);
        var levels = Enumerable.Range(1, cap - 1).Where(l => l == 1 || l % step == 0 || l == cap - 1);
        return Table(["Level", "EXP to the next level"], levels.Select(l => new object?[] { l, skills.ExperienceToNext(l) }));
    }

    /// <summary>Profession (vocation) EXP needed from each level to the next.</summary>
    [GuideTable("profession-exp")]
    private static string ProfessionExp(Context context, string args)
    {
        var vocation = context.Rules.Vocation;
        return Table(["Level", "EXP to the next level"], Enumerable.Range(1, vocation.MaxLevel - 1).Select(l => new object?[] { l, vocation.ToNext(l) }));
    }
}
