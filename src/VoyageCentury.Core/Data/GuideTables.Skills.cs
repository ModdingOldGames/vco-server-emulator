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
        var levels = Enumerable.Range(1, skills.PhaseTwoCap - 1).Where(l => l == 1 || l % step == 0 || l == skills.PhaseTwoCap - 1);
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
