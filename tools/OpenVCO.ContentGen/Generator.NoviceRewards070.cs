namespace OpenVCO.ContentGen;

/// <summary>
/// The four "Newbie Guide Quest" steps of Tasks.ini (614-617, Verne in Athens) have no NewTask.idres reward line, so the journal
/// pass gave 614-616 its placeholder pay (500 silver and 20,000 Profession EXP per level of a level-20 guess: 10,000 silver and
/// 400,000 Profession EXP each, 1.2 million for the three). That alone lifted a new captain past vocation level 20, the
/// "insta level 14" of the 2026-12-18 report. 617 is sourced (StrategyWiki "Level 1 Warrior Quests": 10,000 silver, 9,600 EXP).
/// Each guessed step now pays what the 0.70 "Profession Quest" step (NewTask-1, 740-766) that asks the same thing pays, but no more
/// EXP than the chain's own sourced step 617 (9,600; AGENTS.md: prefer the slower value) [estimate]:
/// <list type="bullet">
/// <item>614 "Learning ordinary skills" (learn a common ability from the Skill Tutor) = 741 "Skill Master": 400 EXP, 1,000 silver;</item>
/// <item>615 "Hunting Bellwether" (kill Bellwethers in the Athens suburb) = 745 "Short of Wool" (Goat and Bellwether): 10,800 EXP,
/// capped to 9,600, 1,000 silver;</item>
/// <item>616 "Business" (buy 5 Seafood from the Athens Trader) = 750 "Businessman's First Try" (5 Seafood), its Profession EXP only:
/// 50,000 EXP, capped to 9,600, 2,000 silver.</item>
/// </list>
/// Only steps still marked "rewards [low]" change; a sourced value is never touched. Runs after the refit (which keeps a chain's
/// token guesses when one of its stages is sourced).
/// </summary>
public sealed partial class Generator
{
    private static readonly (int Guide, int Twin, string Why)[] NoviceGuideTwins070 =
    [
        (614, 741, "learn a common ability from the Skill Tutor"),
        (615, 745, "hunt the Bellwethers of the Athens suburb"),
        (616, 750, "buy 5 Seafood from the Athens Trader"),
    ];

    private void CalibrateNoviceGuide070()
    {
        // the sourced step of the same chain (617, StrategyWiki) caps the estimate
        int cap = Quest(617) is { } sourced && !sourced.Source.Contains("rewards [low]", StringComparison.Ordinal) && sourced.Experience > 0
            ? sourced.Experience : int.MaxValue;
        var changed = new List<string>();
        foreach ((int guide, int twin, string why) in NoviceGuideTwins070)
        {
            if (Quest(guide) is not { } q || Quest(twin) is not { } t) continue;
            if (!q.Source.Contains("rewards [low]", StringComparison.Ordinal)) continue;
            int exp = t.Skill == "PROFESSION" ? t.Experience : t.SkillRewards?.GetValueOrDefault("PROFESSION") ?? 0;
            if (exp <= 0) continue;
            int paid = Math.Min(exp, cap);
            string before = $"{q.Gold:N0} silver / {q.Experience:N0} {q.Skill}";
            q.Gold = t.Gold;
            q.Experience = paid;
            q.Skill = "PROFESSION";
            q.SkillRewards = null;
            q.Source = q.Source.Replace("rewards [low]", $"rewards = the 0.70 Profession Quest step {t.Id} '{t.Name}' that asks the same ({why}): "
                + $"{t.Gold:N0} silver, {exp:N0} Profession EXP (NewTask.idres [1-{t.Id}]){(paid < exp ? $", capped to the {paid:N0} EXP of the chain's sourced step 617" : "")} [estimate]; "
                + $"was the journal placeholder {before}");
            changed.Add($"{guide} {before} -> {q.Gold:N0} / {paid:N0}");
        }
        _notes.Add("newbie guide quests (614-616) paid as their 0.70 Profession Quest twins: " + (changed.Count == 0 ? "none" : string.Join("; ", changed)));
    }
}
