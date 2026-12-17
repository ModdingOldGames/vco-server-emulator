using System.Globalization;
using System.Text.RegularExpressions;

namespace OpenVCO.ContentGen;

/// <summary>
/// Story chains (task.ini 503-546) where one step got a BBO 1.9 reward while its siblings kept our guesses: "Comprehensive war
/// of Europe" (544) paid 2,500,000 Voyage EXP on step 3 and 1,500 on the others. A lone later-client value in a guessed chain
/// is dropped and the whole chain's EXP set from the sourced story rewards instead [estimate]:
/// <list type="bullet">
/// <item>every step pays Voyage EXP and the same Sea Battle EXP (the later client's texts pair them for this chain);</item>
/// <item>a middle step pays the median of the sourced middle steps of the multi-step storylines, the last step the median of
/// their sourced closing steps (17173 / IGG period sources, the research tables of docs/content-sources.md), rounded to
/// 5,000;</item>
/// <item>silver and reputation stay as they are (step 5 of 544: the 17173 mission database);</item>
/// <item>a chain without a level gate gets one on its first step: the lowest level whose 25 kills' EXP (the quest board's
/// reward model, AuditQuestBoard070) reaches the middle-step EXP.</item>
/// </list>
/// Runs after ApplyBbo070 and RefitEstimates070 (user decision, docs/research/bbo-wiki-crossref-quests.md).
/// </summary>
public sealed partial class Generator
{
    private static readonly Regex StoryKey = new(@"^task\.ini (\d+) ");
    private static readonly Regex BboRewardSegment = new(@"rewards bbo-1\.9 \([^)]*\): [^;]*?\[bbo-1\.9 (?:client|scaled), (?:low|medium)\](?: \([^)]*\))?");

    private void CalibrateLoneBboStoryChains070()
    {
        static bool Guessed(QuestOut q) => q.Source.Contains("rewards [low]", StringComparison.Ordinal);
        static bool Bbo(QuestOut q) => q.Source.Contains("rewards bbo-1.9", StringComparison.Ordinal);
        static int Top(QuestOut q) => Math.Max(q.Experience, q.SkillRewards?.Values.DefaultIfEmpty(0).Max() ?? 0);
        static int Round5k(double v) => Math.Max(5000, (int)Math.Round(v / 5000) * 5000);

        var chains = _quests.Where(q => q.Category == "Story" && StoryKey.IsMatch(q.Source))
            .GroupBy(q => int.Parse(StoryKey.Match(q.Source).Groups[1].Value, CultureInfo.InvariantCulture))
            .Where(g => g.Count() > 1)
            .ToDictionary(g => g.Key, g => Ordered(g.ToList()));

        var middle = new List<int>();
        var closing = new List<int>();
        foreach (List<QuestOut> chain in chains.Values)
            for (int i = 0; i < chain.Count; i++)
                if (!Guessed(chain[i]) && !Bbo(chain[i]) && Top(chain[i]) > 0)
                    (i == chain.Count - 1 ? closing : middle).Add(Top(chain[i]));
        if (middle.Count < 5 || closing.Count < 5) { _notes.Add("story chains: too few sourced story rewards to calibrate lone BBO steps"); return; }
        int mid = Round5k(Median(middle.Select(v => (double)v))), last = Round5k(Median(closing.Select(v => (double)v)));

        var killExp = _monsters.Where(m => m.KillExp is > 0).Select(m => (m.Level, Exp: m.KillExp!.Value)).ToList();
        int KillExpAt(int level)
        {
            var near = killExp.Where(k => Math.Abs(k.Level - level) <= 3).Select(k => k.Exp).OrderBy(e => e).ToList();
            return near.Count > 0 ? near[near.Count / 2] : 300 + 2 * level * level;
        }
        int gate = Enumerable.Range(1, 120).FirstOrDefault(l => 25 * KillExpAt(l) >= mid, 120);

        var changed = new List<string>();
        foreach ((int story, List<QuestOut> chain) in chains)
        {
            // Lone: one BBO step, and no other step with a sourced EXP reward.
            if (chain.Count(Bbo) != 1 || chain.Any(q => !Bbo(q) && !Guessed(q) && Top(q) > 0)) continue;
            string before = string.Join(" / ", chain.Select(q => Top(q).ToString("N0", CultureInfo.InvariantCulture)));
            for (int i = 0; i < chain.Count; i++)
            {
                QuestOut q = chain[i];
                bool final = i == chain.Count - 1;
                int exp = final ? last : mid;
                string dropped = Bbo(q) ? $"; the later client's {Top(q):N0} was a lone outlier in a guessed chain and is dropped" : "";
                if (Bbo(q)) q.Source = BboRewardSegment.Replace(q.Source, "rewards [low]");
                q.Experience = exp;
                q.Skill = "SKILL_NAVIGATE";
                q.SkillRewards = new SortedDictionary<string, int>(StringComparer.Ordinal) { ["SKILL_SEABATTLE"] = exp };
                q.Source += $"; EXP estimate: {exp:N0} Voyage + {exp:N0} Sea Battle EXP, the median of the {(final ? closing.Count : middle.Count)} sourced "
                    + $"{(final ? "closing" : "middle")} steps of the multi-step storylines (17173 / IGG period tables){dropped} [estimate]";
                if (i == 0 && chain.All(c => c.MinLevel is null or 0))
                {
                    q.MinLevel = gate;
                    q.Source += $"; level gate {gate}: the lowest level whose 25 kills' EXP (the quest board's reward model) reaches the {mid:N0} step EXP [estimate]";
                }
            }
            string after = string.Join(" / ", chain.Select(q => Top(q).ToString("N0", CultureInfo.InvariantCulture)));
            changed.Add($"{story} {before} -> {after} (+ equal Sea Battle EXP, level {gate})");
        }
        _notes.Add($"story chains with a lone BBO reward recalibrated (middle {mid:N0}, closing {last:N0} from {middle.Count}/{closing.Count} sourced steps): {(changed.Count == 0 ? "none" : string.Join("; ", changed))}");

        List<QuestOut> Ordered(List<QuestOut> steps)
        {
            var ids = steps.Select(s => s.Id).ToHashSet();
            QuestOut? head = steps.FirstOrDefault(s => !steps.Any(o => o.Next == s.Id));
            var order = new List<QuestOut>();
            for (QuestOut? at = head; at != null && !order.Contains(at); at = at.Next is int n && ids.Contains(n) ? steps.First(s => s.Id == n) : null) order.Add(at);
            return order.Count == steps.Count ? order : steps.OrderBy(s => s.Id).ToList();
        }
    }
}
