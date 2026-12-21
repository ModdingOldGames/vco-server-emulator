using System.Text.Json;

namespace OpenVCO.ContentGen;

/// <summary>
/// The tutorial's Profession EXP under the BBO vocation curve. The 0.70 rewards of the tutorial chains (prologue 24100-24101,
/// Novice Task 1000-1006, Newbie Guide Quest 614-617, Profession Quest 740-766) were written against the 0.70 curve: NewTask.idres
/// pays each 740-749 step exactly the next level of 50·(L-1)³ (50, 400, 1,350, 3,200, 6,250, 10,800 ...) [high]. The server now
/// uses the curve the BBO server sends, round(L³ x 389/13) (rules.json Vocation.ExperienceToNext; docs/research/bbo-deep/land.md),
/// which is about 0.6 of the old above level 7, so the same rewards would carry a new captain further (level 14 after 749 and 23
/// after 766 instead of 13 and 21). Owner decision 2026-12-21 (slow journey): the same quests reach the same levels as before.
/// Walking the chains in order, each step's Profession EXP becomes what moves the captain the same fraction of a level on the
/// new curve as it did on the old one; the other skills' quest EXP, which counts for the vocation by Vocation.SkillSharePercent,
/// is taken into account and left as it is. A step is never raised above its 0.70 value (AGENTS.md: prefer the slower value), so
/// the low levels, where the BBO curve is steeper, stay a little slower than before [estimate].
/// </summary>
public sealed partial class Generator
{
    private static readonly (int First, int Last)[] TutorialChains070 = [(24100, 24101), (1000, 1006), (614, 617), (740, 766)];

    /// <summary>The 0.70 curve the tutorial rewards were written against: 50 from level 1, then 50·(L-1)³.</summary>
    private static long OldVocationToNext070(int level) => level <= 1 ? 50 : 50L * (level - 1) * (level - 1) * (level - 1);

    private void RescaleTutorialVocation070()
    {
        JsonElement vocation = ReadJson("rules.json").GetProperty("Vocation");
        List<long> curve = vocation.GetProperty("ExperienceToNext").EnumerateArray().Select(e => e.GetInt64()).ToList();
        int share = vocation.TryGetProperty("SkillSharePercent", out JsonElement s) ? s.GetInt32() : 100;
        long NewToNext(int level) => level - 1 < curve.Count ? curve[level - 1] : curve[^1];
        // fractional level of a total on the old curve, and the new total at a fractional level
        double OldLevel(double total)
        {
            int level = 1;
            while (level < 150 && total >= OldVocationToNext070(level)) { total -= OldVocationToNext070(level); level++; }
            return level + total / OldVocationToNext070(level);
        }
        double NewTotal(double level)
        {
            int whole = (int)Math.Floor(level);
            double total = 0;
            for (int l = 1; l < whole; l++) total += NewToNext(l);
            return total + (level - whole) * NewToNext(whole);
        }
        double oldTotal = 0, newTotal = 0;
        var changed = new List<string>();
        foreach ((int first, int last) in TutorialChains070)
        {
            int guard = 0;
            for (QuestOut? q = Quest(first); q != null && guard++ < 60; q = q.Id == last || q.Next is not > 0 ? null : Quest(q.Next.Value))
            {
                bool direct = q.Skill == "PROFESSION";
                long profession = (direct ? q.Experience : 0) + (q.SkillRewards?.GetValueOrDefault("PROFESSION") ?? 0);
                long skills = (!direct && q.Skill is { Length: > 0 } && q.Skill != "SHIP_MOVE" ? q.Experience : 0)
                    + (q.SkillRewards?.Where(p => p.Key != "PROFESSION" && p.Key != "SHIP_MOVE").Sum(p => (long)p.Value) ?? 0);
                double skillPart = skills * share / 100.0;
                oldTotal += profession + skillPart;
                double target = NewTotal(OldLevel(oldTotal));
                long paid = Math.Clamp((long)Math.Round(target - newTotal - skillPart), 0, profession);
                newTotal += paid + skillPart;
                if (paid == profession || profession == 0) continue;
                if (direct) q.Experience = (int)paid;
                else q.SkillRewards!["PROFESSION"] = (int)paid;
                q.Source += $"; Profession EXP {profession:N0} -> {paid:N0}: the same share of a level on the BBO vocation curve as on the 0.70 curve the reward was written for (owner decision 2026-12-21, slow journey) [estimate]";
                changed.Add($"{q.Id} {profession:N0} -> {paid:N0}");
            }
        }
        _notes.Add("tutorial Profession EXP rescaled to the BBO vocation curve: " + (changed.Count == 0 ? "none" : string.Join("; ", changed)));
    }
}
