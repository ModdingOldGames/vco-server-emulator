namespace VoyageCentury.Core.Data;

/// <summary>What an achievement pays (rules.json "Achievements"; every number is Reborn's own, docs/design/achievements.md section 4).</summary>
public sealed class AchievementRules
{
    /// <summary>Vocation experience of a normal step in percent of what the vocation level at the step's level costs.</summary>
    public double ExperiencePercent { get; set; } = 1;
    /// <summary>The same for steps up to <see cref="LowLevel"/>, where a level costs next to nothing.</summary>
    public double LowExperiencePercent { get; set; } = 0.5;
    public int LowLevel { get; set; } = 10;
    /// <summary>A big step pays this many times as much, experience and silver.</summary>
    public double BigFactor { get; set; } = 2.5;
    /// <summary>One step never pays more than this share of the captain's own next level.</summary>
    public int MostPercentOfNextLevel { get; set; } = 10;
    /// <summary>What an old save proves is credited once, with experience up to this share of the captain's own next level.</summary>
    public int OldDeedsPercentOfNextLevel { get; set; } = 50;
    /// <summary>Silver of a normal step by its level (the entry at or below it counts).</summary>
    public SortedDictionary<int, int> Silver { get; set; } = [];

    public long Experience(VocationRules vocation, int level, bool big)
    {
        double share = level <= LowLevel ? LowExperiencePercent : ExperiencePercent;
        double amount = vocation.ToNext(Math.Clamp(level, 1, vocation.MaxLevel - 1)) * share / 100 * (big ? BigFactor : 1);
        return TwoDigits(amount);
    }

    public long SilverOf(int level, bool big)
    {
        int silver = 0;
        foreach ((int from, int amount) in Silver) if (from <= level) silver = amount;
        return (long)Math.Round(silver * (big ? BigFactor : 1));
    }

    /// <summary>What a captain of this vocation level gets of a step's experience: nothing at the top, else no more than his share.</summary>
    public long Braked(VocationRules vocation, long experience, int ownLevel)
        => ownLevel >= vocation.MaxLevel ? 0 : Math.Min(experience, Math.Max(1, vocation.ToNext(ownLevel) * MostPercentOfNextLevel / 100));

    /// <summary>Rounded to two leading digits: 2,394 is 2,400.</summary>
    private static long TwoDigits(double amount)
    {
        if (amount < 100) return (long)Math.Round(amount, MidpointRounding.AwayFromZero);
        double unit = Math.Pow(10, Math.Floor(Math.Log10(amount)) - 1);
        return (long)(Math.Round(amount / unit, MidpointRounding.AwayFromZero) * unit);
    }
}
