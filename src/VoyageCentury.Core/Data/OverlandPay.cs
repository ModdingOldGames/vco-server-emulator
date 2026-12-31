using VoyageCentury.Core.Sessions;

namespace VoyageCentury.Core.Data;

/// <summary>How the experience of a road is divided (docs/design/expeditions.md 6.1): every step pays, a later one more than an earlier one, and
/// the finished road pays one big sum. All shares are of what ordinary hunting would teach in the road's planned minutes.</summary>
public static class OverlandPay
{
    /// <summary>What one step pays. camps: of every stop before the last one, whether it is a camp; step: from 1.</summary>
    public static double Step(OverlandRules rules, int stepsPercent, IReadOnlyList<bool> camps, int step)
    {
        double Weight(int i)
        {
            double along = camps.Count > 1 ? i / (double)(camps.Count - 1) : 0.5;
            return (rules.StepFirstPercent + (rules.StepLastPercent - rules.StepFirstPercent) * along) / 100 * (camps[i] ? rules.CampStepPercent / 100.0 : 1);
        }
        if (step < 1 || step > camps.Count) return 0;
        double all = 0;
        for (int i = 0; i < camps.Count; i++) all += Weight(i);
        return all <= 0 ? 0 : stepsPercent / 100.0 * Weight(step - 1) / all;
    }

    /// <summary>What the finished road pays: less by every step that was walked past.</summary>
    public static double End(int endPercent, int steps, int past) => endPercent / 100.0 * (steps <= 0 ? 1 : Math.Clamp(steps - past, 0, steps) / (double)steps);

    /// <summary>The last steps before the end that carry what the cap of one level takes from the end.</summary>
    public const int CarryingSteps = 3;

    /// <summary>What a step of a road (from 1; the road's length = the finished road) teaches somebody whose best fighting skill is
    /// <paramref name="own"/>. hunting: experience an hour of ordinary hunting pays at a level. carried: what the steps before have already paid
    /// of the end (<see cref="Carry"/>).</summary>
    public static long Lesson(OverlandRules rules, SkillRules skills, OverlandTrip trip, int stops, Func<int, double> hunting, int own, int step, int past = 0, double share = 1, double carried = 0)
    {
        double rate = Rate(rules, trip, stops, hunting, own + rules.LearnLevelsAbove);
        double pays = step >= stops ? Math.Max(0, rate * EndShare(rules, trip, stops, past) - carried)
            : rate * StepShare(rules, trip, stops, step) + Carry(rules, skills, trip, stops, hunting, own, step, past, carried);
        return Math.Min(Most(skills, own), BountyDirectory.Round(pays * share));
    }

    /// <summary>The end is worth more than one level to a captain at the foot of the ladder, and one payment never gives more than that. What is
    /// cut off is paid by the last three steps before it, each again at most one level. Only for a captain of the country's own level or above, whom the road is made for: below it, and on a
    /// free trip, a beginner is not to be hurried.</summary>
    public static double Carry(OverlandRules rules, SkillRules skills, OverlandTrip trip, int stops, Func<int, double> hunting, int own, int step, int past = 0, double carried = 0)
    {
        if (trip.Free || trip.IsFixed || own < trip.Level || step >= stops || step < Math.Max(1, stops - CarryingSteps)) return 0;
        double cut = Rate(rules, trip, stops, hunting, own) * EndShare(rules, trip, stops, past) - carried - Most(skills, own);
        double room = Most(skills, own) - Rate(rules, trip, stops, hunting, own + rules.LearnLevelsAbove) * StepShare(rules, trip, stops, step);
        return Math.Max(0, Math.Min(cut / (stops - step), room));
    }

    /// <summary>What the steps from <paramref name="from"/> to the end would pay, one after the other, settled in full.</summary>
    public static List<long> Road(OverlandRules rules, SkillRules skills, OverlandTrip trip, int stops, Func<int, double> hunting, int own, int from = 1, int past = 0, double carried = 0)
    {
        var pays = new List<long>();
        for (int step = from; step <= stops; step++)
        {
            pays.Add(Lesson(rules, skills, trip, stops, hunting, own, step, past, 1, carried));
            carried += Carry(rules, skills, trip, stops, hunting, own, step, past, carried);
        }
        return pays;
    }

    private static double Rate(OverlandRules rules, OverlandTrip trip, int stops, Func<int, double> hunting, int level)
        => hunting(Math.Max(1, Math.Min(trip.Level, level))) * (trip.IsFixed ? trip.Minutes : rules.Lengths.Find(l => l.Stops == stops)?.Minutes ?? 0) / 60.0;

    private static double StepShare(OverlandRules rules, OverlandTrip trip, int stops, int step)
        => Step(rules, trip.IsFixed ? trip.StepsPercent : rules.Lengths.Find(l => l.Stops == stops)?.StepsPercent ?? 0, OverlandDraw.Camps(trip, stops), step);

    private static double EndShare(OverlandRules rules, OverlandTrip trip, int stops, int past)
        => End(trip.IsFixed ? trip.EndPercent : rules.Lengths.Find(l => l.Stops == stops)?.EndPercent ?? 0, stops - 1, past);

    /// <summary>One payment never lifts anybody by more than one level: at most what his next level needs.</summary>
    public static long Most(SkillRules skills, int level) => skills.ExperienceToNext(Math.Max(1, level));
}
