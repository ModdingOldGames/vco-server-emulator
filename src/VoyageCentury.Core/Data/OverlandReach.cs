using OpenVCO.Formats.Navigation;
using OpenVCO.Formats.Scenes;

namespace VoyageCentury.Core.Data;

/// <summary>Plays a stop through in every order there is and says who and what nobody would ever meet: a person whose state of the map never comes,
/// a thing one can never use, a wall that never stands, an enemy whom no fight brings, a last fight without a chest.</summary>
public static class OverlandReach
{
    private const int Most = 20000;
    /// <summary>Metres from which one looks at a thing or strikes.</summary>
    public const float Arm = 2.4f;
    /// <summary>How near the ground must come to somebody one talks to: the client opens his page within 2.5 m (NpcFinder.TalkDistance), and a walk up to
    /// him may end up to 0.9 m short. FindNpcTests asks the same of everybody in the world.</summary>
    public const float Talk = 1.6f;

    /// <summary>The squares of the ground that hang together with the way in.</summary>
    public static bool[] Home(NavGrid grid, RoomPlace way)
    {
        var home = new bool[grid.Width * grid.Height];
        var next = new Queue<(int X, int Z)>();
        (int sx, int sz) = grid.Cell(way.X, way.Z);
        Step(sx, sz);
        while (next.Count > 0) { (int x, int z) = next.Dequeue(); Step(x + 1, z); Step(x - 1, z); Step(x, z + 1); Step(x, z - 1); }
        return home;

        void Step(int x, int z)
        {
            if (x < 0 || z < 0 || x >= grid.Width || z >= grid.Height || home[z * grid.Width + x] || !grid.IsOpen(x, z)) return;
            home[z * grid.Width + x] = true;
            next.Enqueue((x, z));
        }
    }

    /// <summary>In every state of the map that the story or the last enemy's tricks bring about: whoever and whatever is there then can be reached from
    /// the way in, each enemy's place in a fight too.</summary>
    public static List<string> Cut(OverlandStop stop, RoomFile room)
    {
        var bad = new List<string>();
        if (room.Place("entrance") is not { } way || room.Place("packmaster") is null) return ["no entrance or no Packmaster"];
        var states = new Dictionary<string, Dictionary<string, string>>();
        void Note(IReadOnlyDictionary<string, string> now) => states.TryAdd(string.Join("&", now.Select(s => s.Key + "=" + s.Value)), now.ToDictionary(s => s.Key, s => s.Value));
        foreach (string _ in Never(stop, room, Note)) { }
        List<string> spots = stop.Fights.Values.SelectMany(f => f.Trick?.Spots ?? []).Where(s => room.State(s) != null).Distinct().ToList();
        foreach (Dictionary<string, string> now in states.Values.Where(s => s.GetValueOrDefault("fight") == "on").ToList())
            foreach (List<string> on in spots.Select(s => new List<string> { s }).Append(spots))
            {
                var struck = new Dictionary<string, string>(now);
                foreach (string s in on) struck[s] = "on";
                Note(struck);
            }
        var grids = new Dictionary<string, (NavGrid Grid, bool[] Home)>();
        foreach ((string name, Dictionary<string, string> now) in states)
        {
            (NavGrid grid, bool[] home) = Grid(now);
            string? State(string s) => now.GetValueOrDefault(s);
            void Reach(string what, float x, float z, float arm = Arm)
            {
                (int cx, int cz) = grid.Cell(x, z);
                int r = (int)MathF.Ceiling(Arm / grid.CellSize);
                float gap = float.MaxValue;
                (float X, float Z) spot = default;
                for (int b = Math.Max(0, cz - r); b <= Math.Min(grid.Height - 1, cz + r); b++)
                    for (int a = Math.Max(0, cx - r); a <= Math.Min(grid.Width - 1, cx + r); a++)
                        if (home[b * grid.Width + a]) { (float px, float pz) = grid.Center(a, b); float d = MathF.Sqrt((px - x) * (px - x) + (pz - z) * (pz - z)); if (d < gap) (gap, spot) = (d, (px, pz)); }
                if (gap > arm) bad.Add($"{what} at {x:0.0} {z:0.0} is out of reach when {name}" + (gap < 99 ? $": {gap:0.0} m from {spot.X:0.0} {spot.Z:0.0}, at most {arm:0.0}" : ""));
            }
            if (!home.Contains(true)) { bad.Add($"the way in is shut when {name}"); continue; }
            Reach("the Packmaster", room.Place("packmaster")!.X, room.Place("packmaster")!.Z, Talk);
            foreach (OverlandPerson p in stop.People.Where(p => RoomWhen.Parse(p.When).Holds(State)))
                if (room.Place(p.Place.Length > 0 ? p.Place : p.Id) is { } at) Reach(p.Id, at.X, at.Z, Talk); else bad.Add($"{p.Id} has no place");
            foreach (RoomTrigger t in room.Triggers.Where(t => stop.Things.ContainsKey(t.Id) && t.When.Holds(State))) Reach("the thing " + t.Id, t.X, t.Z);
            if (State("fight") == "on")
                foreach (string foe in stop.Fights.Values.SelectMany(f => f.Foes.Concat(f.More)).Select(f => f.Place).Distinct())
                    if (room.Place(foe) is { } at) Reach("the enemy's place " + foe, at.X, at.Z); else bad.Add($"the enemy's place {foe} is not on the map");
        }
        return bad;

        (NavGrid Grid, bool[] Home) Grid(Dictionary<string, string> now)
        {
            string key = string.Concat(room.Blocks.Where(b => !b.When.IsAlways).Select(b => b.When.Holds(s => now.GetValueOrDefault(s)) ? '1' : '0'));
            if (grids.TryGetValue(key, out var known)) return known;
            NavGrid grid = room.Grid(s => now.GetValueOrDefault(s));
            return grids[key] = (grid, Home(grid, way));
        }
    }

    /// <summary>Every place in the talk of a stop from which it can no longer be settled: every check that is left may fail, nobody there has silver or an article to
    /// give, and each person goes on with the page he was left at. Empty = whoever is there can always go on. The Packmaster's way home is always open.</summary>
    public static List<string> Stuck(OverlandStop stop, RoomFile room)
    {
        if (stop.Kind == "camp") return [];
        var pages = stop.Talk.GroupBy(p => p.Id).ToDictionary(g => g.Key, g => g.First());
        HashSet<string> taught = stop.Talk.Select(p => p.Do.Learn).Where(w => w.Length > 0).ToHashSet();
        List<string> brought = stop.Talk.SelectMany(p => p.Answers.Select(a => a.When).Concat(p.Instead.Select(i => i.When))).SelectMany(w => w.Split('&')).Select(w => w.TrimStart('!')).Where(w => w.Length > 0 && !taught.Contains(w)).Distinct().ToList();
        var bad = new List<string>();
        foreach (List<string> with in brought.Count == 0 ? [[]] : new List<List<string>> { new(), brought }) bad.AddRange(StuckWith(stop, room, pages, with));
        return bad.Distinct().ToList();
    }

    private sealed record Moment(SortedDictionary<string, string> States, SortedSet<string> Said, SortedSet<string> Did, SortedSet<string> Rolled, SortedDictionary<string, string> Left, string Open, bool Settled)
    {
        public string Key => string.Join(";", States.Select(s => s.Key + "=" + s.Value)) + "|" + string.Join(";", Said) + "|" + string.Join(";", Did) + "|" + string.Join(";", Rolled) + "|" + string.Join(";", Left.Select(s => s.Key + "=" + s.Value)) + "|" + Open + "|" + Settled;
    }

    private static List<string> StuckWith(OverlandStop stop, RoomFile room, Dictionary<string, OverlandPage> pages, List<string> brought)
    {
        var start = new Moment(new(room.States.ToDictionary(s => s.Name, s => s.Values[0])), new(brought), [], [], [], "", false);
        // each way on: all the moments it may lead to; it counts only when every one of them can still be settled
        var ways = new Dictionary<string, List<string[]>>();
        var known = new Dictionary<string, Moment> { [start.Key] = start };
        var open = new Queue<Moment>([start]);
        while (open.Count > 0)
        {
            if (known.Count > 4 * Most) return ["too many ways through this stop to look at them all"];
            Moment now = open.Dequeue();
            var on = new List<string[]>();
            ways[now.Key] = on;
            if (now.Settled) continue;
            void Way(params Moment[] to)
            {
                foreach (Moment m in to) if (known.TryAdd(m.Key, m)) open.Enqueue(m);
                on.Add([.. to.Select(m => m.Key)]);
            }
            string? State(string s) => now.States.GetValueOrDefault(s);
            if (now.Open.Length > 0)
            {
                Way(now with { Open = "" });
                OverlandPage page = pages[now.Open];
                for (int i = 0; i < page.Answers.Count; i++)
                {
                    OverlandAnswer answer = page.Answers[i];
                    string key = page.Id + "/" + i;
                    if (now.Rolled.Contains(key) || !Knows(answer.When, now.Said) || answer.Silver > 0 || answer.Item.Length > 0) continue;
                    Moment then = answer.Check == null ? now : now with { Rolled = new(now.Rolled) { key } };
                    if (answer.Check == null) Way(To(answer.To, then)); else Way(To(answer.To, then), To(answer.Else, then));
                }
                continue;
            }
            bool Said(string when) => Knows(when, now.Said);
            if (stop.Unanswered(now.Left, Said, now.Rolled.Contains) is { Length: > 0 } told) Way(To(told, now));
            else if (pages.ContainsKey("pack")) Way(now with { Open = "pack" });
            foreach (OverlandPerson person in stop.People.Where(p => RoomWhen.Parse(p.When).Holds(State))) Way(To(stop.PageNow(person.Id, person.Page, now.Left, Said, now.Rolled.Contains), now));
            foreach (RoomTrigger thing in room.Triggers.Where(t => t.When.Holds(State)))
            {
                if (stop.Things.TryGetValue(thing.Id, out string? page)) Way(To(page, now));
                if (thing.Set.Count > 0) Way(now with { States = Set(now.States, thing.Set) });
            }
        }
        var good = known.Values.Where(m => m.Settled).Select(m => m.Key).ToHashSet();
        for (bool more = true; more;)
        {
            more = false;
            foreach ((string key, List<string[]> on) in ways) if (!good.Contains(key) && on.Any(to => to.All(good.Contains))) more |= good.Add(key);
        }
        return known.Values.Where(m => m.Open.Length == 0 && !good.Contains(m.Key)).OrderBy(m => m.Did.Count).Take(1)
            .Select(m => $"cannot be settled any more after {(m.Did.Count == 0 ? "nothing" : string.Join(", ", m.Did))}{(m.Rolled.Count > 0 ? " (tried: " + string.Join(", ", m.Rolled) + ")" : "")}").ToList();

        static bool Knows(string when, SortedSet<string> said) => when.Length == 0 || when.Split('&').All(w => w.StartsWith('!') ? !said.Contains(w[1..]) : said.Contains(w));

        SortedDictionary<string, string> Set(SortedDictionary<string, string> states, IEnumerable<(string State, string Value)> set)
        {
            var changed = new SortedDictionary<string, string>(states);
            foreach ((string name, string value) in set)
                if (room.State(name) is { } state) changed[name] = value == "+1" ? state.Values[Math.Min(Array.IndexOf(state.Values, changed[name]) + 1, state.Values.Length - 1)] : value;
            return changed;
        }

        // as ClientSession.OverlandPageOf: the page is remembered, its deed done once, and answered only while its speaker is there
        Moment To(string id, Moment now)
        {
            if (id == "leave" || !pages.TryGetValue(id, out OverlandPage? page)) return now with { Open = "" };
            if (page.Who.Length > 0 && page.Who != "pack") now = now with { Left = new(now.Left) { [page.Who] = id } };
            else if (stop.Fights.Values.Any(f => f.Won == id)) now = now with { Left = new(now.Left) { [""] = id } };
            if (!now.Did.Contains(id))
            {
                now = now with { Did = new(now.Did) { id }, States = Set(now.States, page.Do.Set.Select(s => (s.Key, s.Value))), Settled = now.Settled || page.Do.End.Length > 0 };
                if (page.Do.Learn.Length > 0) now = now with { Said = new(now.Said) { page.Do.Learn } };
                if (page.Do.Fight.Length > 0 && stop.Fights.TryGetValue(page.Do.Fight, out OverlandFight? fight)) return To(fight.Won, now with { States = Set(now.States, [("fight", "won")]), Open = "" });
            }
            bool there = page.Who.Length == 0 ? page.Answers.Count > 0 : page.Who == "pack" || stop.People.Any(p => p.Id == page.Who && RoomWhen.Parse(p.When).Holds(s => now.States.GetValueOrDefault(s)));
            return now with { Open = there ? id : "" };
        }
    }

    /// <param name="visit">Told every state of the map that comes about, some more than once.</param>
    public static IEnumerable<string> Never(OverlandStop stop, RoomFile room, Action<IReadOnlyDictionary<string, string>>? visit = null)
    {
        var pages = stop.Talk.GroupBy(p => p.Id).ToDictionary(g => g.Key, g => g.First());
        // a word that this stop cannot teach may have been brought along, or not
        HashSet<string> taught = stop.Talk.Select(p => p.Do.Learn).Where(w => w.Length > 0).ToHashSet();
        var people = new HashSet<string>();
        var things = new HashSet<string>();
        var foes = new HashSet<(string Fight, int At)>();
        var blocks = new HashSet<int>();
        bool settled = false;
        var seen = new HashSet<string>();
        var open = new Queue<(SortedDictionary<string, string> States, SortedSet<string> Words)>();
        Add(new SortedDictionary<string, string>(room.States.ToDictionary(s => s.Name, s => s.Values[0])), []);
        while (open.Count > 0 && seen.Count < Most)
        {
            (SortedDictionary<string, string> states, SortedSet<string> words) = open.Dequeue();
            string? State(string name) => states.GetValueOrDefault(name);
            visit?.Invoke(states);
            for (int i = 0; i < room.Blocks.Count; i++) if (room.Blocks[i].When.Holds(State)) blocks.Add(i);
            if (states.GetValueOrDefault("fight") == "on") continue; // nobody talks now; what is seen is noted
            var next = new List<string>();
            if (pages.ContainsKey("pack")) next.Add("pack");
            foreach (OverlandPerson person in stop.People.Where(p => RoomWhen.Parse(p.When).Holds(State))) { people.Add(person.Id); next.Add(person.Page); }
            foreach (RoomTrigger thing in room.Triggers.Where(t => t.When.Holds(State)))
            {
                if (stop.Things.TryGetValue(thing.Id, out string? page)) { things.Add(thing.Id); next.Add(page); }
                if (thing.Set.Count > 0) Add(With(states, thing.Set), words);
            }
            foreach (string page in next) Follow(page, states, words);
        }
        if (seen.Count >= Most) yield return "too many ways through this stop to look at them all";
        foreach (OverlandPerson person in stop.People.Where(p => !people.Contains(p.Id))) yield return $"{person.Id} is never seen (When \"{person.When}\")";
        foreach (string thing in stop.Things.Keys.Where(t => !things.Contains(t))) yield return room.Triggers.Any(t => t.Id == thing) ? $"the thing \"{thing}\" can never be used" : $"the map has no thing \"{thing}\"";
        foreach ((string key, OverlandFight fight) in stop.Fights)
        {
            List<OverlandFoe> all = [.. fight.Foes, .. fight.More];
            for (int i = 0; i < all.Count; i++) if (!foes.Contains((key, i))) yield return $"fight {key}: {all[i].Name} never appears (Unless \"{all[i].Unless}\")";
        }
        for (int i = 0; i < room.Blocks.Count; i++) if (!blocks.Contains(i)) yield return $"the wall \"{room.Blocks[i].Piece}\" never stands ({room.Blocks[i].When})";
        if (stop.Kind == "last" && !settled) yield return "nobody ever reaches the last chest";

        bool Holds(string when, SortedSet<string> words)
            => when.Split('&').All(w => w.StartsWith('!') ? !words.Contains(w[1..]) : words.Contains(w) || !taught.Contains(w));

        // an answer's page begins with its own deed done: the page is read again there, without teaching twice
        bool Add(SortedDictionary<string, string> states, SortedSet<string> words, string from = "")
        {
            if (!seen.Add(string.Join(";", states.Select(s => s.Key + "=" + s.Value)) + "|" + string.Join(";", words) + "|" + from)) return false;
            open.Enqueue((states, words));
            if (from.Length > 0) Follow(from, states, words);
            return true;
        }

        void Follow(string id, SortedDictionary<string, string> states, SortedSet<string> words)
        {
            var next = new List<string> { id };
            var read = new HashSet<string>();
            for (int at = 0; at < next.Count; at++)
            {
                if (!read.Add(next[at]) || !pages.TryGetValue(next[at], out OverlandPage? page)) continue;
                settled |= page.Do.End.Length > 0;
                var more = new SortedSet<string>(words);
                if (page.Do.Learn.Length > 0) more.Add(page.Do.Learn);
                SortedDictionary<string, string> changed = With(states, page.Do.Set.Select(s => (s.Key, s.Value)));
                if (!Same(changed, states) || !more.SetEquals(words)) { Add(changed, more, page.Id); continue; }
                if (page.Do.Fight.Length > 0 && stop.Fights.TryGetValue(page.Do.Fight, out OverlandFight? fight))
                {
                    List<OverlandFoe> all = [.. fight.Foes, .. fight.More];
                    for (int i = 0; i < all.Count; i++) if (all[i].Unless.Length == 0 || !Holds(all[i].Unless, words)) foes.Add((page.Do.Fight, i));
                    Add(With(states, [("fight", "on")]), words);
                    Add(With(states, [("fight", "won")]), words, fight.Won);
                    continue;
                }
                foreach (OverlandAnswer answer in page.Answers.Where(a => a.When.Length == 0 || Holds(a.When, words))) { next.Add(answer.To); if (answer.Else.Length > 0) next.Add(answer.Else); }
            }
        }

        SortedDictionary<string, string> With(SortedDictionary<string, string> states, IEnumerable<(string State, string Value)> set)
        {
            var changed = new SortedDictionary<string, string>(states);
            foreach ((string name, string value) in set)
            {
                if (room.State(name) is not { } state) continue;
                changed[name] = value == "+1" ? state.Values[Math.Min(Array.IndexOf(state.Values, changed[name]) + 1, state.Values.Length - 1)] : value;
            }
            return changed;
        }

        static bool Same(SortedDictionary<string, string> a, SortedDictionary<string, string> b) => a.SequenceEqual(b);
    }
}
