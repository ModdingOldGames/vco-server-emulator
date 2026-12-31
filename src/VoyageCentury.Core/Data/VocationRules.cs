namespace VoyageCentury.Core.Data;

/// <summary>
/// The vocation (0.70 "profession", BBO "Vocation", client WorkLevel / WorkExp / WorkExpMax) level and its experience,
/// separate from the 17 skills (docs/research-vocation-070.md, docs/systems-070.md "Vocation level").
/// <list type="bullet">
/// <item>Curve: <see cref="ExperienceToNext"/> in rules.json [BBO live]: round(L³ · 389 / 13) (29.923 L³) to go from L to
/// L+1, the WorkExpMax the BBO server sent at 20 levels from 4 to 29 (docs/research/bbo-deep/land.md); it also reproduces the
/// user's BBO chat log (levels 4 -> 14) and the IGG 2010 video (1,500 EXP -> level 4). Was 50·(L-1)³ [estimate].</item>
/// <item>Skill experience a skill takes also counts as vocation experience at <see cref="SkillSharePercent"/> (74: the old pace,
/// owner decision 2026-12-21; the BBO log fit is 100-150 %).</item>
/// <item>Cap <see cref="MaxLevel"/> 120 (0.70; the Chinese Atlantis 2009-05 raised it to 150 later) [research].</item>
/// </list>
/// </summary>
public sealed class VocationRules
{
    public int MaxLevel { get; set; } = 120;

    /// <summary>Experience to go from level L to L+1, index L-1 (level 1 first). Beyond the list: 50·(L-1)³.</summary>
    public List<long> ExperienceToNext { get; set; } = [];

    /// <summary>Share of the skill experience a skill takes that also counts as vocation experience (percent).</summary>
    public int SkillSharePercent { get; set; } = 74;

    /// <summary>
    /// Extra share for the skills a profession "is good at" (ebooktask EB040901-905: "... which will grant higher leveling
    /// speed"): 50 [BBO live: Armed Businessman with a gun 56-62 % of KillExp a fight, other weapons 20-42 %].
    /// </summary>
    public int FavouredSkillBonusPercent { get; set; } = 50;

    /// <summary>The skills each profession (WorkType 1-5) is good at (ebooktask EB040901-905 [client]).</summary>
    public Dictionary<int, List<string>> FavouredSkills { get; set; } = [];

    /// <summary>
    /// Vocation experience of a monster kill, percent of the monster's KillExp (rounded down), paid to the killer with the
    /// "You have gained N Vocation experience." line [BBO live 2026-12-13: Caribbean Pirate with a gun, Pheasant 132/330,
    /// Hedgehog 77/196, 40 %]. Reborn pays 30 % (Pheasant 99): with the BBO curve, about 0.74 of the old 50·(L-1)³ to level 20,
    /// 30 % keeps the kills needed for levels 1-20 what they were at the old 40 % (owner decision 2026-12-21, slow journey).
    /// The kill's skill experience does not count again.
    /// </summary>
    public int KillPercent { get; set; } = 30;

    /// <summary>Vocation experience per right quiz answer at the sailor bar (amount unknown [server estimate]).</summary>
    public int QuizExperience { get; set; } = 200;

    public long ToNext(int level)
    {
        if (level >= MaxLevel || level < 1) return 0;
        if (level - 1 < ExperienceToNext.Count) return Math.Max(1, ExperienceToNext[level - 1]);
        long n = Math.Max(1, level - 1);
        return 50L * n * n * n;
    }

    /// <summary>Total experience at the start of a level (level 1 = 0).</summary>
    public long TotalAt(int level)
    {
        long total = 0;
        for (int l = 1; l < Math.Min(level, MaxLevel); l++) total += ToNext(l);
        return total;
    }

    public int LevelOf(long total)
    {
        int level = 1;
        while (level < MaxLevel && total >= ToNext(level))
        {
            total -= ToNext(level);
            level++;
        }
        return level;
    }

    /// <summary>Level, experience into it and the experience the next level needs (0 at the cap) for a total.</summary>
    public (int Level, long Into, long Next) Progress(long total)
    {
        int level = 1;
        total = Math.Max(0, total);
        while (level < MaxLevel && total >= ToNext(level))
        {
            total -= ToNext(level);
            level++;
        }
        return (level, level >= MaxLevel ? 0 : total, ToNext(level));
    }

    /// <summary>Share of a skill's experience that counts toward the vocation, by the character's profession.</summary>
    public long SkillShare(string skill, int workRoute, long amount)
    {
        if (amount <= 0) return 0;
        int percent = SkillSharePercent;
        if (FavouredSkillBonusPercent != 0 && FavouredSkills.TryGetValue(workRoute, out List<string>? good) && good.Contains(skill))
            percent += FavouredSkillBonusPercent;
        return amount * Math.Max(0, percent) / 100;
    }

    /// <summary>
    /// Vocation experience of a kill: KillExp x KillPercent, raised by FavouredSkillBonusPercent when the killing weapon's
    /// skill is one the profession is good at (the BBO gun kills of a Pirate were the base rate; the favoured rate is not
    /// measured yet).
    /// </summary>
    public long KillShare(int killExp, string weaponSkill, int workRoute) => KillShare(killExp, weaponSkill, workRoute, 100);

    /// <summary>The same for a monster of the world: one that lives in a dungeon pays more (<see cref="DungeonVocation"/>).</summary>
    public long KillShare(MonsterDefinition monster, string weaponSkill, int workRoute) => KillShare(monster.KillExp, weaponSkill, workRoute, monster.VocationPercent);

    private long KillShare(int killExp, string weaponSkill, int workRoute, int percent)
    {
        if (killExp <= 0) return 0;
        int bonus = FavouredSkillBonusPercent != 0 && FavouredSkills.TryGetValue(workRoute, out List<string>? good) && good.Contains(weaponSkill)
            ? FavouredSkillBonusPercent : 0;
        return (long)killExp * Math.Max(0, KillPercent) * (100 + bonus) * Math.Max(0, percent) / 1000000;
    }

    /// <summary>What the monsters of the dungeons pay of the vocation experience of a kill.</summary>
    public DungeonVocation Dungeons { get; set; } = new();

    /// <summary>
    /// The vocation experience of a character that had none yet (records from before the vocation system): all the skill
    /// experience its skills hold (the curve to their levels plus the experience into them) at <see cref="SkillSharePercent"/>,
    /// and never less than the start of the old profession level (its highest skill), so nobody loses access to content
    /// the old rule opened [server rule, docs/systems-070.md].
    /// </summary>
    public long Migrated(IEnumerable<(int Level, long Experience)> skills, SkillRules skillRules)
    {
        long sum = 0;
        int highest = 1;
        foreach ((int level, long experience) in skills)
        {
            if (level <= 0) continue;
            highest = Math.Max(highest, level);
            long total = Math.Max(0, experience);
            for (int l = 1; l < level; l++) total += skillRules.ExperienceToNext(l);
            sum += total;
        }
        long shared = sum * Math.Max(0, SkillSharePercent) / 100;
        return Math.Max(shared, TotalAt(Math.Min(highest, MaxLevel)));
    }
}
