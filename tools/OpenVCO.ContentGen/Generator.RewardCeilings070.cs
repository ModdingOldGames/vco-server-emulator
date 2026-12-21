using System.Globalization;
using System.Text.RegularExpressions;

namespace OpenVCO.ContentGen;

/// <summary>
/// Reward ceilings (2026-12-19 tester report "quests in general give way too much Gold and XP"; AGENTS.md: a slow 2007 start).
/// Runs after every reward pass. A quest keeps its rewards when a source names them: the 0.70 client (NewTask.idres "-B" lines,
/// ebooktask.ini), the period research tables (17173 mission DB, IGG, StrategyWiki, vcwiki, sfvc, the Almanac, the forums).
/// Every other reward is ours and now pays at most the quest reward model of its level band, the one the 0.70 quest board audit
/// uses (AuditQuestBoard070): 25 kills' EXP of a monster of that level and 1,000 + 400 silver a level [estimate]:
/// <list type="bullet">
/// <item>the journal placeholder (500 silver and 20,000 Profession EXP a hinted level: 10,000 silver and 400,000 EXP for the
/// festival, Tortue City, Draw-the-reward and guild tasks; 400,000 EXP alone is vocation level 13 from a new captain) is
/// replaced by the model;</item>
/// <item>the other guesses ("rewards [low]", "rewards refit", BBO 1.9 values "rewards bbo-1.9") are capped to it (silver and
/// EXP each; several EXP kinds shrink in proportion). A delivery of articles may pay up to 1.5x their value in silver (the trade
/// margin of the title rule), so it never costs more than it pays.</item>
/// </list>
/// From level 50 a guess may also pay what the largest sourced quest of its category at or below its level pays (the kill model
/// is far below the 0.70 instance rewards there).
/// The level is the quest's own gate, else the gate of an earlier step of its chain, else what it asks for (the weakest
/// monster to kill less 2, a profession level), else 1. Items are kept. Numbers per quest: summary.json note "reward ceilings".
/// </summary>
public sealed partial class Generator
{
    /// <summary>A reward a source names (see the class summary); such rewards are never capped.</summary>
    internal static readonly Regex SourcedReward = new(
        @"rewards confirmed|rewards v\d|rewards \(|rewards IGG|rewards sfvc|rewards ru |rewards forums-en|rewards from the wiki|rewards and title"
        + @"|NewTask\.idres \[\d+-\d+\] requirement, turn-in NPC and rewards \[high\]|ebooktask\.ini \[EB\d+\] \([^)]*experience"
        + @"|alliance_quests_2005_2007[^;|]*rewards '|Labourer table|rewards = the 0\.70|payment row|Almanac 1\.09",
        RegexOptions.Compiled);

    private static readonly Regex GuessedReward = new(@"rewards \[low\]|rewards refit|rewards bbo-1\.9", RegexOptions.Compiled);

    /// <summary>
    /// The kill EXP of "a monster of that level" the quest reward model uses: the median kill EXP of the spawns within 3 levels,
    /// else 300 + 2 L². The spawns the BBO live survey added (ApplyBboSpawns070: more copies per region, species new to us) do
    /// not count: they are density, not 0.70 evidence of what a level pays, and quest rewards must not move with them.
    /// </summary>
    private Func<int, int> KillExpModel()
    {
        var killExp = _monsters.Where(m => m.KillExp is > 0 && !_bboSpawnCopies.Contains(m.Id)).Select(m => (m.Level, Exp: m.KillExp!.Value)).ToList();
        return level =>
        {
            var near = killExp.Where(k => Math.Abs(k.Level - level) <= 3).Select(k => k.Exp).OrderBy(e => e).ToList();
            return near.Count > 0 ? near[near.Count / 2] : 300 + 2 * level * level;
        };
    }

    private void CapGuessedQuestRewards070()
    {
        Func<int, int> KillExpAt = KillExpModel();
        var byId = _quests.GroupBy(q => q.Id).ToDictionary(g => g.Key, g => g.First());
        var parent = new Dictionary<int, int>();
        foreach (QuestOut q in _quests)
            if (q.Next is int n && !parent.ContainsKey(n)) parent[n] = q.Id;
        int ChainGate(QuestOut q)
        {
            int gate = q.MinLevel ?? 0;
            var seen = new HashSet<int> { q.Id };
            QuestOut at = q;
            for (int i = 0; i < 60; i++)
            {
                int up = at.Prerequisites is { Count: > 0 } pre ? pre[0] : parent.GetValueOrDefault(at.Id);
                if (up == 0 || !seen.Add(up) || !byId.TryGetValue(up, out QuestOut? before)) break;
                gate = Math.Max(gate, before.MinLevel ?? 0);
                at = before;
            }
            return gate;
        }
        int? FoeLevel(string name)
        {
            var levels = _monsters.Where(m => VoyageCentury.Core.Data.QuestNames.Matches(name, m.Name)).Select(m => m.Level).ToList();
            return levels.Count > 0 ? levels.Min() : null;
        }
        int LevelOf(QuestOut q, out string why)
        {
            int gate = ChainGate(q);
            if (gate > 0) { why = q.MinLevel is > 0 ? "its gate" : "the gate of its chain"; return gate; }
            if (q.Kind == "Kill")
            {
                var names = q.Targets is { Count: > 0 } t ? t.Select(x => x.Name) : new[] { q.TargetName ?? "" };
                var levels = names.Select(FoeLevel).Where(l => l != null).Select(l => l!.Value).ToList();
                if (levels.Count > 0) { why = "the monsters it asks for"; return Math.Max(1, levels.Min() - 2); }
            }
            if (q.Kind == "Level" && q.Count > 0)
            {
                // a total skill level of N is some N/10 profession levels in a new captain's spread [estimate]
                why = q.Skill == "TOTAL" ? "the total skill level it asks for / 10" : "the level it asks for";
                return Math.Clamp(q.Skill == "TOTAL" ? q.Count / 10 : q.Count, 1, 120);
            }
            why = "no gate";
            return 1;
        }

        // From level 50 the kill model is far below every sourced instance and alliance reward (0.70 ebooktask: the level 50-120
        // instance dailies pay 12-30 million Profession EXP): there a guess may pay what the largest sourced quest of its category
        // (or, for a kill, any sourced kill) gated at or below its level pays [estimate].
        var sourcedPeers = _quests.Where(q => SourcedReward.IsMatch(q.Source) && !GuessedReward.IsMatch(q.Source) && q.MinLevel is > 0)
            .Select(q => (q.Category, q.Kind, Level: q.MinLevel!.Value, q.Gold, Exp: q.Experience + (q.SkillRewards?.Values.Sum(v => (long)v) ?? 0))).ToList();
        (int Gold, long Exp) PeerCeiling(QuestOut q, int level)
        {
            if (level < 50) return (0, 0);
            var peers = sourcedPeers.Where(p => (p.Category == q.Category || q.Kind == "Kill" && p.Kind == "Kill") && p.Level <= level).ToList();
            return peers.Count == 0 ? (0, 0) : (peers.Max(p => p.Gold), peers.Max(p => p.Exp));
        }
        int replaced = 0, capped = 0;
        var changed = new List<string>();
        foreach (QuestOut q in _quests)
        {
            if (!GuessedReward.IsMatch(q.Source) || SourcedReward.IsMatch(q.Source)) continue;
            long exp = q.Experience + (q.SkillRewards?.Values.Sum(v => (long)v) ?? 0);
            if (q.Gold <= 0 && exp <= 0) continue;
            int level = LevelOf(q, out string why);
            int modelGold = 1000 + 400 * level, modelExp = 25 * KillExpAt(level);
            // a delivery of bought or gathered articles keeps the trade's margin (the title rule pays 1.5x their value)
            var articles = q.Kind is "Bring" or "Deliver" ? (q.Requires is { Count: > 0 } r ? r : q.Item is { Length: > 0 } one ? new List<QuestItemOut> { new() { Name = one, Amount = q.Count } } : new List<QuestItemOut>()) : new List<QuestItemOut>();
            long value = articles.Sum(a => (long)Math.Max(1, a.Amount) * PriceOfItem(a.Name));
            modelGold = (int)Math.Min(int.MaxValue, Math.Max(modelGold, value * 3 / 2));
            int baseGold = modelGold, baseExp = modelExp;
            (int peerGold, long peerExp) = PeerCeiling(q, level);
            modelGold = Math.Max(modelGold, peerGold);
            modelExp = (int)Math.Min(int.MaxValue, Math.Max(modelExp, peerExp));
            string before = $"{q.Gold:N0} silver / {exp:N0} EXP";
            bool placeholder = q.Source.Contains("rewards [low]", StringComparison.Ordinal) && q.Gold > 0 && q.Gold % 500 == 0 && exp == 40L * q.Gold;
            if (placeholder)
            {
                // the model itself, never a peer's pay, and never more than the placeholder
                q.Gold = Math.Min(q.Gold, baseGold);
                int pay = (int)Math.Min(exp, baseExp);
                if (q.SkillRewards is { Count: > 0 } && q.Experience == 0) q.SkillRewards = new SortedDictionary<string, int>(StringComparer.Ordinal) { [q.SkillRewards.Keys.First()] = pay };
                else { q.Experience = pay; q.SkillRewards = null; }
                q.Source += $"; rewards = the quest reward model at level {level} ({why}): 25 kills' EXP, 1,000 + 400 silver a level [estimate]; was the journal placeholder {before}";
                replaced++;
            }
            else if (q.Gold > modelGold || exp > modelExp)
            {
                q.Gold = Math.Min(q.Gold, modelGold);
                if (exp > modelExp)
                {
                    double f = (double)modelExp / exp;
                    q.Experience = (int)Math.Floor(q.Experience * f);
                    if (q.SkillRewards != null)
                        foreach (string skill in q.SkillRewards.Keys.ToList()) q.SkillRewards[skill] = (int)Math.Floor(q.SkillRewards[skill] * f);
                }
                long after = q.Experience + (q.SkillRewards?.Values.Sum(v => (long)v) ?? 0);
                q.Source += $"; rewards capped to the quest reward model at level {level} ({why}): {modelExp:N0} EXP, {modelGold:N0} silver [estimate]; was {before}";
                capped++;
            }
            else continue;
            long now = q.Experience + (q.SkillRewards?.Values.Sum(v => (long)v) ?? 0);
            changed.Add($"{q.Id} L{level} {before} -> {q.Gold:N0} / {now:N0}");
        }
        _notes.Add($"reward ceilings: {replaced} journal placeholders paid as the reward model, {capped} guessed rewards capped to it: " + string.Join("; ", changed));
    }
    /// <summary>
    /// Sourced rewards whose objective the server shortened. The story chains of task.ini pay what the 2007 IGG Task Guide and
    /// storyline guide list (Treasure of Genghis Khan 17.4 million EXP, Revival of Mongolia 10 million silver, ...), earned in 2007
    /// by voyages to Asia, sea battles and kills; here most steps are a talk to the next NPC ("talk-only objective [deviation]")
    /// with no level gate, so a new captain walked the chains for vocation level 50 and millions of silver (rc8 tester report).
    /// The rewards stay as sourced; the step is gated instead at the vocation level where it pays no more than that level's own
    /// EXP (50 (L-1)^3, rules.json), silver counted the same, and every later step of the chain at least as high [estimate].
    /// The Maltese wars (NewTask-61-778..780: sink Admiral Hasan's or Basha's ship, here a report) take the level 60 of the
    /// Maltese Coast instance (docs/sea-combat.md, woniu [fan high]). The 1.15 trade deliveries and the Silk Route guild task
    /// (TradeDeliveriesGated) get the same gate for one turn-in (owner decision, rc10).
    /// </summary>
    /// <summary>The 1.15 trade quests 229, 247, 248, 253, 402, 416 and the guild task 774, gated like the story steps.</summary>
    internal static readonly HashSet<int> TradeDeliveriesGated = [229, 247, 248, 253, 402, 416, 774];

    private void GateShortenedSourcedQuests070()
    {
        static int VocationLevelFor(long amount)
        {
            int level = 1;
            while (level < 120 && 50L * (level - 1) * (level - 1) * (level - 1) < amount) level++;
            return level;
        }
        var byId = _quests.GroupBy(q => q.Id).ToDictionary(g => g.Key, g => g.First());
        var hasParent = new HashSet<int>(_quests.Where(q => q.Next is int).Select(q => q.Next!.Value));
        var changed = new List<string>();
        void Raise(QuestOut q, int level, string why)
        {
            if ((q.MinLevel ?? 0) >= level) return;
            changed.Add($"{q.Id} L{q.MinLevel ?? 0}->{level}");
            q.MinLevel = level;
            q.Source += $"; level gate {level}: {why} [estimate]";
        }
        // NewTask "-N" "<step>Complete" (NewTask-16-819-N "Pirates'BuddiesComplete"): the step is offered once that step of the
        // line is done. The journal kept it as a talk with no gate, so "Catch the Lord First" paid its 1,000,000 silver bounty
        // at vocation level 20, before the level-34 "Pirates' Buddies" it follows [high: NewTask; the bounty's kill itself
        // stays a report], and daily [high: NewTask]
        static string Squash(string s) => new string(s.Where(char.IsLetterOrDigit).Select(char.ToLowerInvariant).ToArray());
        foreach ((int id, NewTaskEntry entry) in _newTasks070.OrderBy(pair => pair.Key))
        {
            // "<step>Complete", "Complete the <step> quest", "Finished <step> quest"
            Match done = Regex.Match(entry.N, @"^(?:Complete\s*the\s*|Finished\s*)(?<name>.+?)\s*quest\.?$|^(?<name>.+?)\s*Complete\.?$", RegexOptions.IgnoreCase);
            if (!done.Success || !byId.TryGetValue(id, out QuestOut? step)) continue;
            string wanted = Squash(done.Groups["name"].Value);
            QuestOut? before = _quests.FirstOrDefault(o => o.Id != id && _newTasks070.ContainsKey(o.Id) && Squash(o.Name) == wanted);
            if (before == null) continue;
            if (!(step.Prerequisites?.Contains(before.Id) ?? false))
            {
                (step.Prerequisites ??= new List<int>()).Add(before.Id);
                step.Source += $"; follows {before.Id} '{before.Name}' (NewTask-{entry.Category}-{id}-N '{entry.N}') [high]";
                // a step of a line is done once, like the chain steps (the daily cooldown came from the category name)
                if (step.CooldownHours == 24 && step.Source.Contains("(daily category)", StringComparison.Ordinal))
                {
                    step.CooldownHours = null;
                    step.Source += "; once, as a step of its line [high]";
                }
            }
            if ((before.MinLevel ?? 0) > 1) Raise(step, before.MinLevel!.Value, $"not below {before.Id} '{before.Name}', the step it follows");
        }
        foreach (QuestOut q in _quests.Where(q => q.Source.Contains("haizhan2008", StringComparison.Ordinal) && q.Source.Contains("NewTask.idres [61-", StringComparison.Ordinal)))
            Raise(q, 60, "the Maltese Coast instance is level 60 (docs/sea-combat.md, woniu [fan high]); the server has the battle as a report");
        // the 1.15 trade deliveries (vcwiki 2008-09) and the Silk Route guild task (IGG forum 2010): real deliveries, but one
        // turn-in paid 1.5 to 8 million skill EXP with no gate, vocation 35+ from a handful of them (owner decision 2026-12-19)
        foreach (QuestOut q in _quests.Where(q => TradeDeliveriesGated.Contains(q.Id) && SourcedReward.IsMatch(q.Source)))
        {
            long exp = q.Experience + (q.SkillRewards?.Values.Sum(v => (long)v) ?? 0);
            int own = Math.Max(VocationLevelFor(exp), VocationLevelFor(q.Gold));
            if (own > 1) Raise(q, own, "one turn-in of its sourced pay fits one vocation level there (owner decision rc10)");
        }
        // walk each chain from its first step: a step's gate covers its own pay and is never below an earlier step's
        foreach (QuestOut first in _quests.Where(q => !hasParent.Contains(q.Id)))
        {
            int carried = 0;
            var seen = new HashSet<int>();
            for (QuestOut? at = first; at != null && seen.Add(at.Id); at = at.Next is int n && byId.TryGetValue(n, out QuestOut? next) ? next : null)
            {
                if ((at.Source.Contains("talk-only objective [deviation]", StringComparison.Ordinal) || at.Source.Contains(StoryJournalMark, StringComparison.Ordinal))
                    && SourcedReward.IsMatch(at.Source))
                {
                    long exp = at.Experience + (at.SkillRewards?.Values.Sum(v => (long)v) ?? 0);
                    int own = Math.Max(VocationLevelFor(exp), VocationLevelFor(at.Gold));
                    if (own > 1 && own > Math.Max(carried, at.MinLevel ?? 0))
                        Raise(at, own, "its sourced pay fits one vocation level there (a story step whose 2007 objective was a talk)");
                }
                if (carried > (at.MinLevel ?? 0)) Raise(at, carried, "an earlier step of its chain");
                carried = Math.Max(carried, at.MinLevel ?? 0);
            }
        }
        _notes.Add($"shortened sourced quests gated: {changed.Count} steps: " + string.Join("; ", changed));
    }
}
