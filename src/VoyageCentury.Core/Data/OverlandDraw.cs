namespace VoyageCentury.Core.Data;

/// <summary>
/// How a run is drawn (docs/design/expeditions.md 3.3). A run is blocks of four encounters with a camp between them and the last
/// stop at the end. In a block one or two fights, never two in a row, never three encounters in a row without one; the
/// run neither begins with a fight nor has one right before its last stop. All chance comes from the run's own number.
/// </summary>
public static class OverlandDraw
{
    public const int Block = 4;

    public static bool IsCamp(int length, int stop) => stop < length && stop % (Block + 1) == 0;
    /// <summary>Of every stop before the last one: whether it is a camp.</summary>
    public static bool[] Camps(OverlandTrip trip, int length)
        => Enumerable.Range(1, Math.Max(0, length - 1)).Select(stop => trip.IsFixed ? trip.Stop(trip.Fixed[stop - 1])?.Kind == "camp" : IsCamp(length, stop)).ToArray();
    public static int Encounters(int length) => length - length / (Block + 1);
    /// <summary>Which encounter of the run a stop is, from 0.</summary>
    public static int IndexOf(int stop) => stop - 1 - (stop - 1) / (Block + 1);
    public static int SharedMost(int length) => Encounters(length) / 4;

    /// <summary>A die of its own for each question of a run: the same question always has the same answer.</summary>
    public static Random Dice(int seed, string question)
    {
        uint hash = 2166136261;
        foreach (char c in question) hash = (hash ^ c) * 16777619;
        return new Random(unchecked((int)(hash ^ (uint)seed * 2654435761)));
    }

    /// <param name="met">The keys of this run's encounters so far, in order, without camps.</param>
    /// <param name="recent">Those of the last two runs, the later run first.</param>
    /// <param name="open">Whether a stop may be offered to this captain.</param>
    /// <returns>One or two ways; none when the pack is too small.</returns>
    public static List<OverlandStop> Ways(OverlandTrip trip, int length, int stop, int seed, IReadOnlyList<string> met, IReadOnlyList<string> recent, Func<OverlandStop, bool> open)
    {
        Random dice = Dice(seed, "ways " + stop);
        OverlandStop? last = Last(trip, length, seed, recent);
        if (stop >= length) return last == null ? [] : [last];
        if (IsCamp(length, stop))
        {
            List<OverlandStop> camps = trip.Stops.Where(s => s.Kind == "camp").ToList();
            return camps.Count == 0 ? [] : [camps[(stop / (Block + 1) - 1 + dice.Next(camps.Count)) % camps.Count]];
        }
        List<OverlandStop> had = met.Select(key => trip.Stop(key)).OfType<OverlandStop>().ToList();
        List<OverlandStop> pack = trip.Stops.Where(s => s.Kind is not ("camp" or "last") && !met.Contains(s.Key) && open(s)).ToList();
        int index = IndexOf(stop), all = Encounters(length), left = SharedMost(length) - had.Count(s => s.Shared);
        string rhythm = string.Concat(had.Select(s => s.IsFight ? 'F' : '-'));
        List<OverlandStop> block = had.Skip(index / Block * Block).ToList();
        bool Together(OverlandStop s) => had.Any(h => Apart(h, s)) || last != null && Apart(last, s);
        bool Fits(OverlandStop s, bool strict, bool wish)
        {
            if (s.Shared && left <= 0) return false;
            if (strict && s.Kind is "riddle" or "rest" && block.Any(b => b.Kind == s.Kind)) return false;
            if (strict && had.Count > 0 && s.Landform.Length > 0 && had[^1].Landform == s.Landform) return false;
            List<OverlandStop> rest = pack.Where(p => p != s && !(wish && (Together(p) || Apart(p, s)))).ToList();
            return CanEnd(rhythm + (s.IsFight ? 'F' : '-'), all, rest.Count(p => p.IsFight && !p.Shared), rest.Count(p => !p.IsFight && !p.Shared),
                rest.Count(p => p.IsFight && p.Shared), rest.Count(p => !p.IsFight && p.Shared), left - (s.Shared ? 1 : 0), []);
        }
        // what the writers wish for (NotWith, NotNextTo) counts before a second riddle or the same landform again, but gives way before the journey ends early
        bool Wished(OverlandStop s) => !Together(s)
            && (had.Count == 0 || IsCamp(length, stop - 1) || !Quarrel(had[^1], s)) && (last == null || stop + 1 != length || !Quarrel(s, last));
        List<OverlandStop> fit = [];
        foreach ((bool wish, bool strict) in new[] { (true, true), (true, false), (false, true), (false, false) })
        {
            fit = pack.Where(s => (!wish || Wished(s)) && Fits(s, strict, wish)).ToList();
            if (fit.Any(s => s.Need == null)) break;
        }
        // fresh ones first, then those of the last runs; the way without a price comes first
        List<OverlandStop> order = fit.OrderBy(s => recent.Contains(s.Key) ? 1 : 0).ThenBy(s => s.Shared ? dice.Next(3) : 0).ThenBy(_ => dice.Next()).ToList();
        if (order.Find(s => s.Need == null) is not { } first) return [];
        List<OverlandStop> others = order.Where(s => s != first && !(first.Shared && s.Shared)).ToList();
        OverlandStop? second = others.Find(s => s.Kind != first.Kind && !recent.Contains(s.Key)) ?? others.Find(s => !recent.Contains(s.Key)) ?? others.Find(s => s.Kind != first.Kind) ?? others.FirstOrDefault();
        if (second == null) return [first];
        return dice.Next(2) == 0 ? [first, second] : [second, first];
    }

    /// <summary>The last stop of a run, settled from its first step: the one longest not met; the one of the last run only when there is no other.</summary>
    private static OverlandStop? Last(OverlandTrip trip, int length, int seed, IReadOnlyList<string> recent)
    {
        int Ago(OverlandStop s) { for (int i = 0; i < recent.Count; i++) if (recent[i] == s.Key) return i; return int.MaxValue; }
        List<OverlandStop> lasts = trip.Stops.Where(s => s.Kind == "last").GroupBy(Ago).MaxBy(g => g.Key)?.ToList() ?? [];
        return lasts.Count == 0 ? null : lasts[Dice(seed, "ways " + length).Next(lasts.Count)];
    }

    /// <summary>Two stops that should not come in one journey, whichever of them says so.</summary>
    public static bool Apart(OverlandStop a, OverlandStop b) => a.NotWith.Contains(b.Key) || b.NotWith.Contains(a.Key);

    /// <summary>Two stops that should not follow each other, whichever of them says so.</summary>
    public static bool Quarrel(OverlandStop a, OverlandStop b)
    {
        static bool Minds(OverlandStop one, OverlandStop other) => one.NotNextTo.Any(x => x == other.Key || x == other.Mood);
        return Minds(a, b) || Minds(b, a);
    }

    /// <summary>Whether the rhythm so far is allowed.</summary>
    public static bool Allowed(string rhythm, int all)
    {
        for (int start = 0; start < rhythm.Length; start += Block)
        {
            string block = rhythm.Substring(start, Math.Min(Block, rhythm.Length - start));
            if (block.Contains("FF") || block.Contains("---") || block.Count(c => c == 'F') > 2) return false;
        }
        return rhythm.Length == 0 || rhythm[0] != 'F' && (rhythm.Length < all || rhythm[^1] != 'F');
    }

    private static bool CanEnd(string rhythm, int all, int fights, int others, int sharedFights, int sharedOthers, int shared, Dictionary<(string, int, int, int), bool> known)
    {
        if (!Allowed(rhythm, all)) return false;
        if (rhythm.Length == all) return true;
        // the shape of the block that runs, how many are done and what is left decide the rest
        var key = (rhythm[(rhythm.Length / Block * Block)..] + "/" + rhythm.Length, fights * 100 + others, sharedFights * 100 + sharedOthers, shared);
        if (known.TryGetValue(key, out bool answer)) return answer;
        answer = fights > 0 && CanEnd(rhythm + 'F', all, fights - 1, others, sharedFights, sharedOthers, shared, known)
            || others > 0 && CanEnd(rhythm + '-', all, fights, others - 1, sharedFights, sharedOthers, shared, known)
            || shared > 0 && sharedFights > 0 && CanEnd(rhythm + 'F', all, fights, others, sharedFights - 1, sharedOthers, shared - 1, known)
            || shared > 0 && sharedOthers > 0 && CanEnd(rhythm + '-', all, fights, others, sharedFights, sharedOthers - 1, shared - 1, known);
        return known[key] = answer;
    }
}

/// <summary>The chance of a check: what the answer shows is what is rolled.</summary>
public static class OverlandChance
{
    public static bool IsFighting(string skill) => OpenVCO.Formats.Misc.FightingSkills.Has(skill);

    public static int Needed(OverlandRules rules, OverlandCheck check, string skill, int level)
    {
        if (check.Needed > 0) return check.Needed;
        int normal = IsFighting(skill) ? level : Math.Min(rules.NeedMost, (int)(1 + rules.NeedPerLevel * level));
        return check.Hard switch { "easy" => Math.Max(1, normal - rules.EasyLess), "hard" => normal + rules.HardMore, _ => normal };
    }

    public static int Percent(OverlandRules rules, OverlandCheck check, string skill, int have, int level, int help)
        => Math.Clamp(rules.CheckBase + (IsFighting(skill) ? rules.CheckStepFighting : rules.CheckStep) * (have - Needed(rules, check, skill, level)) + help, rules.CheckLeast, rules.CheckMost);
}
