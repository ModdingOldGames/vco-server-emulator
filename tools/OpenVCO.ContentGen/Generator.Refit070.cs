using System.Globalization;
using System.Text.RegularExpressions;

namespace OpenVCO.ContentGen;

/// <summary>
/// Re-estimation pass (runs last, after every research import): the values still guessed are refitted on every sourced data
/// point now known, so guesses sit inside the sourced distribution. Sourced values are never touched. docs/content-sources.md
/// "Refit of the remaining estimates (v5)"; numbers in research070.json Refit and summary.json notes "refit ...".
/// 1. Hurricane Island HP: the later/0.70 ratio of the documented anchors that later footage also shows; clear later readings of
///    still-fitted spawns / that ratio [low]; then the Family070 factor of each rank refitted (median of 5+ documented or
///    converted Hurricane lines) and applied to the remaining fitted Hurricane spawns [estimate]; Mayan floors keep theirs.
/// 2. Kill EXP multipliers of fitted bosses/elites checked against the documented 17173 mini-bosses.
/// 3. Quest rewards still "[low]": the median of the sourced neighbours in the same alliance/city list (ids within 3 in the
///    same block), else of 5+ sourced quests of the same category and kind, else category; story steps of chains with no sourced
///    stage take the median per-step reward of the sourced chains (a step of a chain whose stages are sourced keeps its token
///    guess: the stages carry the chain's reward). Where the fit is above the guess only the peers' lower quartile is used,
///    and only on four neighbours of the same list or the story per-step set (a whole category only lowers a guess; AGENTS.md:
///    prefer the slower value). Cost quests (Fee/Requires/Exchange) and quests without peers keep theirs [estimate].
/// 4. Silver, respawn, drop chances, item prices: counted (v5 brings no 0.70-era point for them; their ladders stay).
/// </summary>
public sealed partial class Generator
{
    private object? _refitHp;
    private object? _refitExp;
    private object? _refitQuests;
    private object? _refitOther;

    private void RefitEstimates070()
    {
        RefitMonsterHp070();
        RefitKillExp070();
        RefitQuestRewards070();
        RefitCountOthers070();
    }

    private object RefitReport() => new { MonsterHp = _refitHp, KillExp = _refitExp, Quests = _refitQuests, Others = _refitOther };

    private static double Median(IEnumerable<double> values)
    {
        var list = values.OrderBy(v => v).ToList();
        if (list.Count == 0) return double.NaN;
        return list.Count % 2 == 1 ? list[list.Count / 2] : (list[list.Count / 2 - 1] + list[list.Count / 2]) / 2;
    }

    private static int MedianInt(IEnumerable<int> values) => (int)Math.Round(Median(values.Select(v => (double)v)));

    private static string F(double v, string format = "0.###") => v.ToString(format, CultureInfo.InvariantCulture);

    private static bool IsPopulation070(MonsterOut m) => m.Source.Contains("factor of the documented Hurricane/Mayan lines", StringComparison.Ordinal);

    private static bool InHurricane(MonsterOut m) => m.Scene / 100 == 16010;

    // ----------------------------------------------------------------- 1. HP

    /// <summary>Monsters of the Cliff valley (Hurricane Island, floor 3) that keep our own estimate, the one their neighbours have, although a
    /// later-era video shows more: with the videos' HP a lone captain could not beat them even at level 120 (owner decision 2026-12-30).</summary>
    private static readonly HashSet<string> CliffValleyEstimates =
    [
        "Cliff valley male lion", "Cliff valley female lion", "Grey-winged vulture", "Deinonychus", "Stegosaur", "Barbarian beast trainer", "Barbarian Witch",
    ];

    private void RefitMonsterHp070()
    {
        // a. Era ratio: later readings of spawns whose 0.70 HP is documented (Hurricane Island only: the open-world readings of
        //    low-level animals are exactly 2x, the BBO-era doubling, and are not used).
        var anchors = _v5LaterHp.Where(r => r.Clear && r.Spawns.All(InHurricane) && !V5HpEstimated(r.Spawns[0]))
            .GroupBy(r => r.Spawns[0].Name).Select(g => (Name: g.Key, Ours: g.First().Spawns[0].Hp, Later: Median(g.Select(r => (double)r.Hp)), Cite: Cite(g.First().Row)))
            .ToList();
        var open = _v5LaterHp.Where(r => r.Clear && !r.Spawns.Any(InHurricane) && !V5HpEstimated(r.Spawns[0]))
            .GroupBy(r => r.Spawns[0].Name).Select(g => new { Monster = g.Key, g.First().Spawns[0].Level, Ours = g.First().Spawns[0].Hp, Later = g.Max(r => r.Hp), Ratio = Math.Round(g.Max(r => r.Hp) / (double)g.First().Spawns[0].Hp, 3) })
            .OrderBy(a => a.Level).ToList();
        double ratio = anchors.Count == 0 ? double.NaN : Math.Exp(anchors.Average(a => Math.Log(a.Later / a.Ours)));
        bool stable = anchors.Count >= 3 && anchors.All(a => Math.Abs(Math.Log(a.Later / a.Ours / ratio)) <= Math.Log(1.15));

        // b. Clear later readings of still-fitted Hurricane spawns, over the era ratio.
        var converted = new List<object>();
        var convertedSpawns = new HashSet<MonsterOut>();
        var rejected = new List<string>();
        if (stable)
        {
            foreach (var g in _v5LaterHp.Where(r => r.Spawns.All(InHurricane)).GroupBy(r => r.Spawns[0].Name))
            {
                var targets = g.SelectMany(r => r.Spawns).Distinct().Where(V5HpEstimated).ToList();
                if (targets.Count == 0) continue;
                var clear = g.Where(r => r.Clear).ToList();
                if (clear.Count == 0) { rejected.Add($"{g.Key}: only unclear readings ({string.Join(", ", g.Select(r => r.Hp))})"); continue; }
                double reading = Median(clear.Select(r => (double)r.Hp));
                int hp = (int)Math.Round(reading / ratio);
                int old = targets[0].Hp;
                if (targets.All(s => s.Scene == 1601022) && CliffValleyEstimates.Contains(g.Key))
                {
                    foreach (MonsterOut s in targets)
                        s.Source += $"; HP {old} kept [estimate]: a later-era reading {reading:0} / {F(ratio)} would be {hp} {Cite(clear[0].Row)} [low], too much for a lone captain (owner 2026-12-30)";
                    rejected.Add($"{g.Key}: reading {reading:0} not used in the Cliff valley (owner 2026-12-30), kept our {old}");
                    continue;
                }
                if (hp > old * 8 || hp * 4 < old) { rejected.Add($"{g.Key}: reading {reading:0} is {reading / old:0.0}x our {old} (another monster or a misread)"); continue; }
                foreach (MonsterOut s in targets)
                {
                    s.Source += $"; HP {hp} (was {s.Hp} [estimate]): later-era reading {reading:0} / {F(ratio)} (later/0.70 ratio of {anchors.Count} documented Hurricane anchors) {Cite(clear[0].Row)} [low]";
                    s.Hp = hp;
                    convertedSpawns.Add(s);
                }
                converted.Add(new { Monster = g.Key, Level = targets[0].Level, Rank = targets[0].Tier, Was = old, Reading = reading, Hp = hp, Spawns = targets.Count });
            }
        }

        // c. Family070 factors refitted on the documented and converted population lines.
        var points = _monsters.Where(m => IsPopulation070(m) && InHurricane(m) && !V5HpEstimated(m) && m.SummonedBy == null)
            .GroupBy(m => (m.Name, m.Hp)).Select(g => g.First())
            .Select(m => (m.Name, m.Tier, m.Hp, Ln: Math.Log(m.Hp / LandHpFit.Family070Base(m.Attack, m.Defence)), Converted: convertedSpawns.Contains(m))).ToList();
        var factors = new List<object>();
        var newFactor = new Dictionary<int, double>();
        for (int rank = 0; rank <= 2; rank++)
        {
            double before = LandHpFit.Family070Factor(rank);
            var mine = points.Where(p => p.Tier == rank).ToList();
            // Only documented 0.70 lines move the factor: the converted later-era readings are kept for their own monsters, but
            // fitted on them the normal factor doubles (x8.6 -> x18.5), and the 81 remaining spawns then break the researched
            // Lv 100-120 kill speed (gaps3 Q3, 12-25 s a normal) and the 180-minute copy lifetime (InstanceBalanceTests).
            var documented = mine.Where(p => !p.Converted).ToList();
            double withConverted = mine.Count >= 5 ? Math.Exp(Median(mine.Select(p => p.Ln))) : before;
            double after = documented.Count >= 5 ? Math.Exp(Median(documented.Select(p => p.Ln))) : before;
            double rmseBefore = mine.Count == 0 ? 0 : Math.Sqrt(mine.Average(p => Math.Pow(p.Ln - Math.Log(before), 2)));
            double rmseAfter = mine.Count == 0 ? 0 : Math.Sqrt(mine.Average(p => Math.Pow(p.Ln - Math.Log(after), 2)));
            newFactor[rank] = after;
            factors.Add(new
            {
                Rank = rank switch { 2 => "boss", 1 => "elite", _ => "normal" }, Points = mine.Count, Converted = mine.Count(p => p.Converted),
                Documented = documented.Count, Before = Math.Round(before, 2), After = Math.Round(after, 2), WithConverted = Math.Round(withConverted, 2), RmseLnBefore = Math.Round(rmseBefore, 3), RmseLnAfter = Math.Round(rmseAfter, 3),
                Lines = mine.Select(p => $"{p.Name} {p.Hp} (x{F(Math.Exp(p.Ln), "0.0")}){(p.Converted ? " converted" : "")}").ToList(),
                Kept = documented.Count < 5 ? $"fewer than 5 documented 0.70 lines: factor kept (with the converted later-era lines it would be x{F(withConverted, "0.0")})" : null,
            });
        }
        int refitted = 0;
        var changes = new List<double>();
        foreach (MonsterOut m in _monsters.Where(m => IsPopulation070(m) && InHurricane(m) && V5HpEstimated(m) && !convertedSpawns.Contains(m)))
        {
            double f = newFactor[Math.Clamp(m.Tier, 0, 2)];
            if (Math.Abs(f - LandHpFit.Family070Factor(m.Tier)) < 0.005) continue;
            int hp = Math.Max(1, (int)Math.Round(LandHpFit.Family070Base(m.Attack, m.Defence) * f));
            if (hp == m.Hp) continue;
            changes.Add((double)hp / m.Hp);
            string rankName = m.Tier switch { 2 => "boss", 1 => "elite", _ => "normal" };
            m.Source = Regex.Replace(m.Source, @"HP fit x[\d.]+ \(0\.70 (\w+) factor of the documented Hurricane/Mayan lines\) \[estimate\]",
                _ => $"HP refit x{F(f, "0.0")} (0.70 {rankName} factor refitted on the documented and converted Hurricane lines (median), was x{F(LandHpFit.Family070Factor(m.Tier), "0.0")}; factor of the documented Hurricane/Mayan lines) [estimate]");
            m.Hp = hp;
            refitted++;
        }
        _refitHp = new
        {
            EraRatio = new
            {
                Ratio = double.IsNaN(ratio) ? (double?)null : Math.Round(ratio, 3), Stable = stable,
                Anchors = anchors.Select(a => new { a.Name, a.Ours, a.Later, Ratio = Math.Round(a.Later / a.Ours, 3), Source = a.Cite }).ToList(),
                OpenWorld = open,
            },
            Converted = converted,
            Rejected = rejected,
            Family070 = factors,
            Refitted = refitted,
            MedianChange = changes.Count == 0 ? 1 : Math.Round(Median(changes), 3),
        };
        _notes.Add($"refit HP: Hurricane later/0.70 ratio {(double.IsNaN(ratio) ? "-" : F(ratio))} on {anchors.Count} anchors ({(stable ? "stable" : "not stable: no conversion")}), {converted.Count} monsters from later readings, Family070 factors "
            + string.Join(" / ", newFactor.Select(kv => $"{(kv.Key == 0 ? "normal" : kv.Key == 1 ? "elite" : "boss")} x{F(LandHpFit.Family070Factor(kv.Key), "0.0")}->x{F(kv.Value, "0.0")}"))
            + $", {refitted} fitted spawns re-estimated");
    }

    // ----------------------------------------------------------------- 2. kill EXP

    /// <summary>Documented kill EXP over the 17173 normal curve of the level, by the table's type (小B = mini-boss), against the
    /// x5 / x sqrt 5 / x7.5 multipliers of the fitted spawns. A multiplier moves only when 5+ documented lines put it more than
    /// 15 % away.</summary>
    private void RefitKillExp070()
    {
        var documented = _monsters.Where(m => m.KillExp is int e && e > 0 && Regex.IsMatch(m.Source, @"kill EXP \d+ documented"))
            .GroupBy(m => m.Name).Select(g => g.First()).ToList();
        double Ratio(MonsterOut m) => m.KillExp!.Value / (double)Math.Max(1, LandHpFit.KillExp(m.Level, 0));
        var normal = documented.Where(m => !Regex.IsMatch(m.Source, @"type \d+(?:小B|大B)")).Select(Ratio).ToList();
        var mini = documented.Where(m => Regex.IsMatch(m.Source, @"type \d+小B")).Select(Ratio).ToList();
        var area = documented.Where(m => Regex.IsMatch(m.Source, @"type \d+大B")).Select(Ratio).ToList();
        int fitted = _monsters.Count(m => m.Source.Contains("kill EXP: 17173 2005 normal kill EXP of the level", StringComparison.Ordinal));
        double miniMedian = Median(mini);
        bool move = mini.Count >= 5 && Math.Abs(miniMedian / 5 - 1) > 0.15;
        int moved = 0;
        if (move)
            foreach (MonsterOut m in _monsters.Where(m => m.Source.Contains("kill EXP: 17173 2005 normal kill EXP of the level x5 (mini-boss rule)", StringComparison.Ordinal)))
            {
                int exp = (int)Math.Round(m.KillExp!.Value * miniMedian / 5);
                m.Source += $"; kill EXP refit {m.KillExp}->{exp} (documented mini-boss median x{F(miniMedian, "0.00")} instead of x5) [estimate]";
                m.KillExp = exp;
                moved++;
            }
        _refitExp = new
        {
            Documented = documented.Count, Fitted = fitted,
            NormalMedian = normal.Count == 0 ? (double?)null : Math.Round(Median(normal), 3), NormalCount = normal.Count,
            MiniBossMedian = mini.Count == 0 ? (double?)null : Math.Round(miniMedian, 3), MiniBossCount = mini.Count,
            AreaBossMedian = area.Count == 0 ? (double?)null : Math.Round(Median(area), 3), AreaBossCount = area.Count,
            Verdict = move ? $"mini-boss multiplier x5 -> x{F(miniMedian, "0.00")} on {moved} fitted bosses" : "multipliers x5 / x sqrt 5 / x7.5 kept (documented lines within 15 % or too few)",
        };
        _notes.Add($"refit kill EXP: {fitted} fitted spawns; documented normal x{(normal.Count == 0 ? "-" : F(Median(normal), "0.00"))} ({normal.Count}), mini-boss x{(mini.Count == 0 ? "-" : F(miniMedian, "0.00"))} ({mini.Count}) of the level curve: {(move ? "moved" : "kept")}");
    }

    // ----------------------------------------------------------------- 3. quest rewards

    private static readonly Regex RefitGuessed = new(@"(?:rewards|counts and rewards)(?: from the wiki capped to 2x the goods' value)? \[(?:low|estimate)\]", RegexOptions.Compiled);

    private bool QuestSourced(QuestOut q) => ExistingRewardTag(q.Source) != null && q.Fee == null && !q.Name.StartsWith("Exchange", StringComparison.OrdinalIgnoreCase);

    private static double Quantile(IEnumerable<double> values, double q)
    {
        var list = values.OrderBy(v => v).ToList();
        if (list.Count == 0) return double.NaN;
        double at = q * (list.Count - 1);
        int lo = (int)Math.Floor(at), hi = (int)Math.Ceiling(at);
        return list[lo] + (list[hi] - list[lo]) * (at - lo);
    }

    /// <summary>The fitted value: the median; where that is above the guess, the lower quartile (never below the guess), and only
    /// when the peers are close enough to stand for this quest (raise false: the guess is kept).</summary>
    private static int Slow(IReadOnlyCollection<double> peers, int guess, bool raise = true)
    {
        int median = (int)Math.Round(Median(peers));
        if (median <= guess) return median;
        return raise ? Math.Max(guess, (int)Math.Round(Quantile(peers, 0.25))) : guess;
    }

    private void RefitQuestRewards070()
    {
        var sourced = _quests.Where(QuestSourced).ToList();
        var guessed = _quests.Where(q => RefitGuessed.IsMatch(q.Source) && ExistingRewardTag(q.Source) == null).ToList();
        var chainSize = _quests.Where(q => q.Category == "Story").GroupBy(q => V4Chain(q.Id)).ToDictionary(g => g.Key, g => g.Count());

        // Story: the sourced reward of each chain spread over its steps.
        var storySourced = sourced.Where(p => p.Category == "Story").ToList();
        string? storySkill = storySourced.Where(p => p.Experience > 0 && p.Skill != null).GroupBy(p => p.Skill!).OrderByDescending(g => g.Count()).ThenBy(g => g.Key, StringComparer.Ordinal).Select(g => g.Key).FirstOrDefault();
        var perStep = storySourced.GroupBy(p => V4Chain(p.Id)).Select(g => (
            Gold: g.Sum(p => (double)p.Gold) / chainSize.GetValueOrDefault(g.Key, g.Count()),
            Exp: g.Sum(p => p.Skill == storySkill ? (double)p.Experience : 0) / chainSize.GetValueOrDefault(g.Key, g.Count()),
            Rep: g.Sum(p => (double)p.Reputation) / chainSize.GetValueOrDefault(g.Key, g.Count()))).ToList();

        var groups = new SortedDictionary<string, (int N, int Peers, List<int> GoldBefore, List<int> GoldAfter, List<int> ExpBefore, List<int> ExpAfter)>(StringComparer.Ordinal);
        int changed = 0, costs = 0, noPeers = 0, chainKept = 0;
        long goldBefore = 0, goldAfter = 0, expBefore = 0, expAfter = 0;
        var deviation = new List<double>();
        foreach (QuestOut q in guessed.OrderBy(q => q.Id))
        {
            if (q.Fee != null || q.Requires != null || q.Name.StartsWith("Exchange", StringComparison.OrdinalIgnoreCase)) { costs++; continue; }
            int gold, exp, rep, amity = q.Amity;
            string? skill;
            string basis, key;
            int peerCount;
            if (q.Category == "Story")
            {
                if (storySourced.Any(p => V4Chain(p.Id) == V4Chain(q.Id))) { chainKept++; continue; }
                if (perStep.Count < 5) { noPeers++; continue; }
                gold = Slow(perStep.Select(p => p.Gold).ToList(), q.Gold);
                skill = storySkill;
                exp = skill == null ? 0 : Slow(perStep.Select(p => p.Exp).ToList(), q.Skill == skill ? q.Experience : 0);
                rep = Slow(perStep.Select(p => p.Rep).ToList(), q.Reputation);
                basis = $"per-step reward of {perStep.Count} sourced story chains";
                key = "Story (chains without a sourced stage)";
                peerCount = perStep.Count;
            }
            else
            {
                var neighbours = sourced.Where(p => p.Category == q.Category && p.Id / 100 == q.Id / 100 && Math.Abs(p.Id - q.Id) <= 3)
                    .OrderBy(p => Math.Abs(p.Id - q.Id)).ThenBy(p => p.Id).Take(4).ToList();
                var kind = sourced.Where(p => p.Category == q.Category && p.Kind == q.Kind).ToList();
                var category = sourced.Where(p => p.Category == q.Category).ToList();
                List<QuestOut> peers;
                if (neighbours.Count >= 2) { peers = neighbours; basis = $"neighbouring '{q.Category}' ids {string.Join("/", neighbours.Select(p => p.Id))}"; key = $"{q.Category} (neighbouring ids)"; }
                else if (kind.Count >= 5) { peers = kind; basis = $"'{q.Category}' {q.Kind} quests"; key = $"{q.Category} / {q.Kind}"; }
                else if (category.Count >= 5) { peers = category; basis = $"'{q.Category}' quests"; key = $"{q.Category}"; }
                else { noPeers++; continue; }
                // Raise only on four neighbours of the same list (same level band); a whole category only lowers a guess.
                bool raise = neighbours.Count >= 4 && peers == neighbours;
                gold = Slow(peers.Select(p => (double)p.Gold).ToList(), q.Gold, raise);
                skill = peers.Where(p => p.Experience > 0 && p.Skill != null).GroupBy(p => p.Skill!).OrderByDescending(g => g.Count()).ThenBy(g => g.Key, StringComparer.Ordinal).Select(g => g.Key).FirstOrDefault();
                if (raise) exp = skill == null ? 0 : Slow(peers.Select(p => p.Skill == skill ? (double)p.Experience : 0).ToList(), q.Skill == skill ? q.Experience : 0, raise);
                else
                {
                    // A lowered guess keeps its skill; its EXP follows the peers paying that skill (5+), else it stays.
                    skill = q.Skill;
                    var same = peers.Where(p => p.Skill == skill && p.Experience > 0).Select(p => (double)p.Experience).ToList();
                    exp = skill != null && same.Count >= 5 ? Slow(same, q.Experience, false) : q.Experience;
                }
                rep = Slow(peers.Select(p => (double)p.Reputation).ToList(), q.Reputation, raise);
                amity = Slow(peers.Select(p => (double)p.Amity).ToList(), q.Amity, raise);
                peerCount = peers.Count;
            }
            if (exp == 0) skill = null;
            if (!groups.TryGetValue(key, out var stats)) stats = (0, peerCount, new(), new(), new(), new());
            stats.N++;
            stats.GoldBefore.Add(q.Gold); stats.ExpBefore.Add(q.Experience); stats.GoldAfter.Add(gold); stats.ExpAfter.Add(exp);
            groups[key] = stats;
            goldBefore += q.Gold; expBefore += q.Experience; goldAfter += gold; expAfter += exp;
            deviation.Add(Math.Abs(Math.Log((q.Gold + 1.0) / (gold + 1.0))));
            if (gold == q.Gold && exp == q.Experience && skill == q.Skill && rep == q.Reputation && amity == q.Amity) continue;
            string was = $"was {q.Gold} silver, {q.Experience} {q.Skill ?? "EXP"}, {q.Reputation} reputation";
            q.Gold = gold; q.Experience = exp; q.Skill = skill; q.Reputation = rep; q.Amity = amity;
            q.Source = RefitGuessed.Replace(q.Source, _ => $"rewards refit: {basis} (median, lower quartile where above the guess; {was}) [estimate]", 1);
            changed++;
        }
        _refitQuests = new
        {
            Guessed = guessed.Count, Sourced = sourced.Count, Changed = changed, CostQuestsKept = costs, ChainStepsKept = chainKept, NoPeersKept = noPeers,
            SilverBefore = goldBefore, SilverAfter = goldAfter, ExpBefore = expBefore, ExpAfter = expAfter,
            MeanAbsLnSilverChange = deviation.Count == 0 ? 0 : Math.Round(deviation.Average(), 3),
            StoryPerStep = perStep.Count == 0 ? null : new { Chains = perStep.Count, Skill = storySkill, SilverMedian = Math.Round(Median(perStep.Select(p => p.Gold))), SilverQ1 = Math.Round(Quantile(perStep.Select(p => p.Gold), 0.25)), ExpMedian = Math.Round(Median(perStep.Select(p => p.Exp))), ExpQ1 = Math.Round(Quantile(perStep.Select(p => p.Exp), 0.25)) },
            Groups = groups.Select(g => new
            {
                Group = g.Key, Quests = g.Value.N, Peers = g.Value.Peers,
                SilverMedianBefore = MedianInt(g.Value.GoldBefore), SilverMedianAfter = MedianInt(g.Value.GoldAfter),
                ExpMedianBefore = MedianInt(g.Value.ExpBefore), ExpMedianAfter = MedianInt(g.Value.ExpAfter),
            }).ToList(),
        };
        _notes.Add($"refit quests: {guessed.Count} guessed rewards, {changed} refitted on their sourced peers ({sourced.Count} sourced quests), {costs} cost quests, {chainKept} steps of sourced chains and {noPeers} without peers kept; silver {goldBefore:N0}->{goldAfter:N0}, EXP {expBefore:N0}->{expAfter:N0}");
    }

    // ----------------------------------------------------------------- 4. the rest

    private void RefitCountOthers070()
    {
        int silver = _monsters.Count(m => m.Source.Contains("silver interpolated between", StringComparison.Ordinal));
        int respawn = _monsters.Count(m => Regex.IsMatch(m.Source, @"respawn[^;]*\[estimate\]|est\. \d+-\d+ s"));
        int chances = _monsters.Count(m => Regex.IsMatch(m.Source, @"chances \[low\]|\d+% each \[estimate\]"));
        int prices = _goodsSources.Count(kv => Regex.IsMatch(kv.Value, @"price[^;|]*\[estimate\]"));
        _refitOther = new
        {
            SilverInterpolatedSpawns = silver, RespawnEstimatedSpawns = respawn, GuessedChanceSpawns = chances, EstimatedPriceArticles = prices,
            Verdict = "silver: the interpolation runs over the Sina 2005 levels plus the RU forum 2007 level anchors (research070.json RuForum.SilverFit); respawn, drop chances, prices unchanged: v5 and the RU forum bring no 0.70-era point for them (v5 silver rows are 2010 footage equal to ours, its items 2017 tooltips); the gaps3 respawn bands, the BuildResearchLoot chances and the item price ladders already rest on every sourced point",
        };
    }
}
