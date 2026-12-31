using OpenVCO.Formats.Scenes;

namespace VoyageCentury.Core.Data;

/// <summary>What is missing or wrong in a trip: a city opens only when there is nothing (docs/design/expedition-writing.md lists the same).</summary>
public static class OverlandCheckup
{
    /// <summary>Metres between the last enemy and the person or thing the fight begins at.</summary>
    public const double LastEnemyNear = 5;

    public static List<string> Of(OverlandTrip trip, OverlandRules rules, OverlandEffects effects)
    {
        var bad = new List<string>();
        foreach (IGrouping<string, OverlandStop> twice in trip.Stops.GroupBy(s => s.Key).Where(g => g.Count() > 1)) bad.Add($"{twice.Key}: there are two of them");
        if (trip.IsFixed)
        {
            foreach (string key in trip.Fixed) if (trip.Stop(key) == null) bad.Add($"stop {key} is not there");
        }
        else
        {
            List<OverlandStop> own = trip.Stops.Where(s => !s.Shared).ToList();
            void Count(string what, int have, int want) { if (have < want) bad.Add($"{have} of {want} {what}"); }
            Count("own fights", own.Count(s => s.IsFight), rules.OwnFights);
            Count("other own encounters", own.Count(s => s.Kind is "people" or "find" or "riddle" or "rest"), rules.OwnOthers);
            Count("last stops", own.Count(s => s.Kind == "last"), rules.OwnLasts);
            Count("camps", trip.Stops.Count(s => s.Kind == "camp"), 1);
            Count("pieces", trip.Pieces.Count, rules.PiecesInSet);
            foreach (OverlandStop stop in own.Where(s => s.Kind is not ("camp" or "last") && !s.NoPiece && trip.Pieces.All(p => p.Item != s.Piece))) bad.Add($"{stop.Key}: its piece \"{stop.Piece}\" is not one of the set");
            if (own.Count(s => s.NoPiece) > 2) bad.Add("more than two stops without a piece");
        }
        List<OverlandStop> fighting = trip.Stops.Where(s => s.IsFight || s.Kind == "last").ToList(), guns = fighting.Where(s => s.Fights.Values.Any(f => f.Foes.Concat(f.More).Any(e => e.Shoots))).ToList();
        if (guns.Count * 3 > fighting.Count) bad.Add($"enemies with a gun in {guns.Count} of {fighting.Count} fights, at most a third");
        if (guns.Count(s => s.Kind == "last") > 1) bad.Add("both last stops have an enemy with a gun");
        if (trip.Level <= 0) bad.Add("no level");
        if (trip.Waymaster.Scene == 0 || trip.Waymaster.Name.Length == 0) bad.Add("no Waymaster");
        foreach (OverlandStop stop in trip.Stops)
            foreach (OverlandFeeling feeling in stop.Talk.SelectMany(p => p.Do.Feel))
            {
                if (effects.Find(feeling.Effect) == null) bad.Add($"{stop.Key}: no effect \"{feeling.Effect}\"");
                if (feeling.Why.Length == 0) bad.Add($"{stop.Key}: {feeling.Effect} needs its reason (Why)");
            }
        foreach (OverlandStop stop in trip.Stops)
        {
            if (stop.Mood is not ("" or "merry" or "serious")) bad.Add($"{stop.Key}: mood \"{stop.Mood}\" is neither merry nor serious");
            foreach (string other in stop.NotWith.Concat(stop.NotNextTo.Where(x => x is not ("merry" or "serious"))).Where(x => x == stop.Key || trip.Stop(x) == null)) bad.Add($"{stop.Key}: wishes to stay away from \"{other}\", which is no other stop here");
        }
        foreach (OverlandStop stop in trip.Stops) bad.AddRange(Of(stop).Select(problem => stop.Key + ": " + problem));
        return bad;
    }

    /// <summary>The rules against sameness (docs/design/expedition-writing.md 1). They do not close a city; the writer's check and a test ask for them.</summary>
    public static IEnumerable<string> Writing(OverlandTrip trip)
    {
        if (trip.IsFixed) yield break;
        List<OverlandStop> own = trip.Stops.Where(s => !s.Shared && s.Kind != "camp").ToList();
        List<OverlandStop> plain = own.Where(s => (s.IsFight || s.Kind == "last") && s.Twist.Length == 0).ToList();
        if (plain.Count > 3) yield return $"{plain.Count} plain fights (no Twist), at most 3: {string.Join(", ", plain.Select(s => s.Key))}";
        int calm = own.Count(s => s.Fights.Count == 0);
        if (calm < 4) yield return $"{calm} stops without any fight, at least 4";
        if (own.All(s => s.OnlyHere.Length == 0)) yield return "no stop that only this city's history or trade could give (OnlyHere)";
        if (own.Count(s => s.Unknown) > 2) yield return "more than two ways marked unknown";
        List<OverlandCheck> checks = own.SelectMany(s => s.Talk).SelectMany(p => p.Answers).Select(a => a.Check).OfType<OverlandCheck>().ToList();
        if (checks.SelectMany(c => c.Skills).Distinct().Count() < 3) yield return "checks on fewer than three skills";
        if (checks.Count(c => c.Skills.Contains("SKILL_SPEECHCRAFT")) is > 4 and var talk) yield return $"{talk} checks on Eloquence, at most 4";
        int moved = own.Count(s => s.Talk.Any(p => p.Do.Feel.Count > 0));
        if (moved > 6) yield return $"{moved} encounters leave an effect, at most 6";
        if (trip.Key == "athens" && own.Any(s => s.Fights.Values.Any(f => f.Foes.Concat(f.More).Any(e => e.Shoots)))) yield return "no enemy with a gun in Athens";
    }

    /// <summary>What a story's file says in a place the server never reads: 69 effects stood beside "Do" instead of in it, and nobody ever got them.
    /// The key "Note" is for writers.</summary>
    public static IEnumerable<string> Unread(System.Text.Json.JsonElement data, Type type, string path = "")
    {
        type = Nullable.GetUnderlyingType(type) ?? type;
        if (data.ValueKind == System.Text.Json.JsonValueKind.Array)
        {
            Type item = type.IsArray ? type.GetElementType()! : type.IsGenericType ? type.GetGenericArguments()[0] : typeof(object);
            int i = 0;
            foreach (System.Text.Json.JsonElement one in data.EnumerateArray())
            {
                string name = one.ValueKind == System.Text.Json.JsonValueKind.Object && (one.TryGetProperty("Key", out var key) || one.TryGetProperty("Id", out key)) ? key.ToString() : i.ToString();
                foreach (string bad in Unread(one, item, $"{path}[{name}]")) yield return bad;
                i++;
            }
        }
        else if (data.ValueKind == System.Text.Json.JsonValueKind.Object)
        {
            bool map = type.IsGenericType && type.GetGenericTypeDefinition() == typeof(Dictionary<,>);
            foreach (System.Text.Json.JsonProperty field in data.EnumerateObject())
            {
                Type? into = map ? type.GetGenericArguments()[1] : type.GetProperty(field.Name) is { CanWrite: true } p && !p.IsDefined(typeof(System.Text.Json.Serialization.JsonIgnoreAttribute), false) ? p.PropertyType : null;
                if (into == null) { if (field.Name != "Note") yield return $"{path}.{field.Name}"; continue; }
                foreach (string bad in Unread(field.Value, into, $"{path}.{field.Name}")) yield return bad;
            }
        }
    }

    const int Bull = 4998196, Buffalo = 4998197;

    /// <summary>A person comes and goes by a state of the map ("dues=read"), not by a word that was learned.</summary>
    static string? WrongWhen(string when, RoomFile room)
    {
        RoomWhen terms;
        try { terms = RoomWhen.Parse(when); }
        catch (FormatException) { return $"When \"{when}\" must be a state of the map, like fight=off"; }
        foreach ((string state, string[] values) in terms.Terms)
            if (values.Any(v => room.State(state)?.Values.Contains(v) != true)) return $"the map has no state {state}={string.Join("|", values)}";
        return null;
    }

    public static IEnumerable<string> Of(OverlandStop stop)
    {
        if (!OverlandBook.Kinds.Contains(stop.Kind)) yield return $"kind \"{stop.Kind}\"";
        if (stop.Kind != "last" && stop.Hearsay.Length == 0) yield return "no hearsay";
        RoomFile? room = Rooms.Get(stop.Map);
        if (room == null) yield return $"map {stop.Map} is not there";
        else
        {
            if (room.Kind != "trail") yield return $"map {stop.Map} is no trail";
            if (room.Place("packmaster") == null) yield return "the map has no place for the Packmaster";
            foreach (OverlandPerson person in stop.People) if (room.Place(person.Place.Length > 0 ? person.Place : person.Id) == null) yield return $"{person.Id} has no place on the map";
            foreach (OverlandFoe foe in stop.Fights.Values.SelectMany(f => f.Foes.Concat(f.More))) if (room.Place(foe.Place) == null) yield return $"{foe.Name} has no place \"{foe.Place}\" on the map";
            // the fight begins while one talks: a last enemy farther off strikes at another moment, and above level 100 that decides (5.3)
            if (stop.Kind == "last")
                foreach (OverlandFoe foe in stop.Fights.Values.SelectMany(f => f.Foes).Where(f => f.Boss))
                {
                    if (room.Place(foe.Place) is not { } at) continue;
                    double near = stop.People.Select(p => room.Place(p.Place.Length > 0 ? p.Place : p.Id)).OfType<RoomPlace>().Select(p => Math.Sqrt((p.X - at.X) * (p.X - at.X) + (p.Z - at.Z) * (p.Z - at.Z)))
                        .Concat(room.Triggers.Where(t => stop.Things.ContainsKey(t.Id)).Select(t => Math.Sqrt((t.X - at.X) * (t.X - at.X) + (t.Z - at.Z) * (t.Z - at.Z)))).DefaultIfEmpty(99).Min();
                    if (near > LastEnemyNear) yield return $"{foe.Name} stands {near:0.0} m from whom or what one talks to, at most {LastEnemyNear} m";
                }
            foreach (OverlandTrick trick in stop.Fights.Values.Select(f => f.Trick).OfType<OverlandTrick>())
            {
                if (trick.Spots.Count == 0) yield return "a trick needs a spot";
                foreach (string spot in trick.Spots) if (room.Place(spot) == null || room.State(spot) is not { } marks || !new[] { "off", "warn", "on" }.All(marks.Values.Contains)) yield return $"the map has no danger \"{spot}\"";
            }
            foreach (OverlandPerson person in stop.People) if (WrongWhen(person.When, room) is { } wrong) yield return $"{person.Id}: {wrong}";
            foreach ((string state, string value) in stop.Talk.SelectMany(t => t.Do.Set)) if (room.State(state)?.Values.Contains(value) != true) yield return $"the map has no state {state}={value}";
            foreach (string thing in stop.Things.Keys) if (room.Triggers.All(t => t.Id != thing)) yield return $"the map has no \"{thing}\"";
        }
        foreach (OverlandPerson person in stop.People.Where(p => p.Pose is not ("" or "sit"))) yield return $"{person.Id}: pose \"{person.Pose}\"";
        foreach (OverlandPerson person in stop.People) if (OwnAnimals.Wrong(person.Model, person.PackLoad) is { Length: > 0 } load) yield return $"{person.Id}: {load}";
        if (stop.Kind == "camp") yield break;
        if (stop.Ends.Count == 0) yield return "no ending";
        var ids = stop.Talk.Select(p => p.Id).ToHashSet();
        if (ids.Count != stop.Talk.Count) yield return "two pages with one name";
        foreach (OverlandPerson person in stop.People) if (!ids.Contains(person.Page)) yield return $"{person.Id}: no page \"{person.Page}\"";
        foreach ((string thing, string page) in stop.Things) if (!ids.Contains(page)) yield return $"{thing}: no page \"{page}\"";
        foreach ((string key, OverlandFight fight) in stop.Fights)
        {
            if (fight.Foes.Count == 0) yield return $"fight {key}: nobody to fight";
            List<OverlandFoe> guns = fight.Foes.Concat(fight.More).Where(f => f.Shoots).ToList();
            if (guns.Count(f => !f.Unless.StartsWith('!')) > 1) yield return $"fight {key}: more than one enemy with a gun";
            foreach (OverlandFoe foe in guns) if (MonsterArms.Of(foe.Kin.Length > 0 ? foe.Kin : foe.Name) is not { ActionSet: 5 or 6 }) yield return $"fight {key}: {foe.Name} shoots, but his kind carries no gun";
            // ox, camel, donkey, mule, horse and the long-tailed macaque have no attack; two bulls or buffaloes stand inside each other
            foreach (OverlandFoe foe in fight.Foes.Concat(fight.More).Where(f => OwnAnimals.CannotFight(f.Model))) yield return $"fight {key}: {foe.Name} is an animal that cannot fight";
            if (fight.Foes.Concat(fight.More).Count(f => f.Model is Bull or Buffalo && !f.Unless.StartsWith('!')) > 1) yield return $"fight {key}: more than one bull or buffalo";
            if (fight.Trick != null && fight.Foes.All(f => !f.Boss)) yield return $"fight {key}: a trick needs a last enemy (Boss)";
            if (!ids.Contains(fight.Won)) yield return $"fight {key}: no page \"{fight.Won}\"";
        }
        foreach (OverlandPage page in stop.Talk)
        {
            if (page.Who.Length > 0 && page.Who != "pack" && stop.People.All(p => p.Id != page.Who)) yield return $"{page.Id}: nobody is called \"{page.Who}\"";
            if (page.Do.End.Length > 0 && !stop.Ends.ContainsKey(page.Do.End)) yield return $"{page.Id}: no ending \"{page.Do.End}\"";
            if (page.Do.Fight.Length > 0 && !stop.Fights.ContainsKey(page.Do.Fight)) yield return $"{page.Id}: no fight \"{page.Do.Fight}\"";
            foreach (OverlandAnswer answer in page.Answers)
            {
                if (answer.To != "leave" && !ids.Contains(answer.To)) yield return $"{page.Id}: \"{answer.Text}\" leads to \"{answer.To}\", which is not there";
                if (answer.Check != null && (answer.Check.Skills.Count == 0 || !ids.Contains(answer.Else))) yield return $"{page.Id}: \"{answer.Text}\": a check needs a skill and a page for its failure";
            }
        }
        // every page can be read, every ending reached, and one ending at least without any check, price or knowledge; "not known yet" is no hindrance
        foreach (bool free in new[] { false, true })
        {
            var reached = new HashSet<string>(stop.People.Select(p => p.Page).Concat(stop.Things.Values));
            if (ids.Contains("pack")) reached.Add("pack"); // the Packmaster's own page of this stop
            for (int before = -1; before != reached.Count;)
            {
                before = reached.Count;
                foreach (OverlandPage page in stop.Talk.Where(p => reached.Contains(p.Id)).ToList())
                {
                    foreach (OverlandAnswer answer in page.Answers.Where(a => !free || a.Check == null && a.Silver == 0 && a.Item.Length == 0 && (a.When.Length == 0 || a.When.Split('&').All(w => w.StartsWith('!')))))
                    {
                        reached.Add(answer.To);
                        if (answer.Else.Length > 0) reached.Add(answer.Else);
                    }
                    if (page.Do.Fight.Length > 0 && stop.Fights.TryGetValue(page.Do.Fight, out OverlandFight? fight)) reached.Add(fight.Won);
                }
            }
            HashSet<string> ends = stop.Talk.Where(p => reached.Contains(p.Id) && p.Do.End.Length > 0).Select(p => p.Do.End).ToHashSet();
            if (free) { if (ends.Count == 0) yield return "no ending without a check or a price"; continue; }
            foreach (OverlandPage page in stop.Talk.Where(p => !reached.Contains(p.Id))) yield return $"page \"{page.Id}\" is never read";
            foreach (string end in stop.Ends.Keys.Where(e => !ends.Contains(e))) yield return $"ending \"{end}\" is never reached";
        }
        if (room != null && stop.People.All(p => WrongWhen(p.When, room) == null)) foreach (string never in OverlandReach.Never(stop, room)) yield return never;
    }
}
