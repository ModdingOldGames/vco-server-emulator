using System.Text.Json;
using System.Text.RegularExpressions;
using VoyageCentury.Core.Data;
using VoyageCentury.Core.Persistence;
using VoyageCentury.Core.Protocol.Packets;

namespace VoyageCentury.Core.Sessions;

public sealed partial class ClientSession
{
    // Requested only by OpenVCO. Keep the 0.70 tables and guide codes intact.
    private long _logTasksAt, _logRegionAt;
    private string? _lastTasks, _lastRegion;

    public void VoyageLog(string[] words)
    {
        if (!InWorld || words.Length < 2) return;
        long now = GameClock.TickCount64;
        if (words[1] == "tasks" || words[1] == "refresh")
        {
            if (now < _logTasksAt) return;
            _logTasksAt = now + 200;
            var rows = Character.Quests.Select(p => QuestBook.TaskOf(p) is { } q ? JournalTask(q, p) : null)
                .Where(q => q != null).Concat(BountyTasks()).ToArray();
            string json = JsonSerializer.Serialize(new { Tasks = rows });
            // the client counts a wait down by itself: the seconds passing are no news
            string news = Regex.Replace(json, "\"Wait\":[1-9]\\d*", "\"Wait\":1");
            if (words[1] == "refresh" || news != _lastTasks) SendJournal("Tasks", json);
            // a wait that ran out makes a task ready without anything else happening: the mark over the person follows
            if (news != _lastTasks) SendQuestMarks();
            _lastTasks = news;
            return;
        }
        if (words[1] == "companies")
        {
            SendJournal("Companies", JsonSerializer.Serialize(CompaniesPage()));
            return;
        }
        if (words[1] == "stories")
        {
            // the "Finished stories" page: read again what the chat line of the last turn-in showed once
            SendJournal("Stories", JsonSerializer.Serialize(new { Stories = FinishedStories() }));
            return;
        }
        if (words.Length < 3 || !int.TryParse(words[2], out int id)) return;
        if (words[1] == "abandon")
        {
            if (AbandonFromLog(id)) return;
            if (QuestBook.Find(id) is not { } quest || !QuestActive(id)) return;
            if (!CanAbandon(quest)) { SystemMessage("This task must be resolved with its issuer."); return; }
            Character.Quests.RemoveAll(p => p.Id == id);
            if (Properties.Int("SeeRw_ListNum", 0) == id) WatchTask("SeeRw_ListNum", 0);
            Save();
            SendQuestState();
            SystemMessage($"Task abandoned: {QuestTitle(quest)}.");
            return;
        }
        if (words[1] == "course")
        {
            if (!Discoveries.ById.TryGetValue(id, out var d) || !d.AtSea || d.Scene <= 0) return;
            // Resolve lazily. Browsing the journal should not load every offshore
            // walk grid. Inland catalogue points share the sparkle's landing.
            var point = DiscoveryWater(d, MovementGridOf(d.Scene, true));
            SendJournal("Course", JsonSerializer.Serialize(new
            {
                d.Id, d.Name, Scene = point.HasValue ? d.Scene : 0, X = point?.X ?? 0, Z = point?.Z ?? 0
            }));
            return;
        }
        if (words[1] is not ("region" or "claim" or "changes") || id < 0 || id >= Regions.Length) return;
        if (now < _logRegionAt && words[1] != "claim") return;
        _logRegionAt = now + 150;
        var entries = FieldJournal(id);
        int points = entries.Where(x => x.Amount >= x.Goal).Sum(x => x.Points);
        // Older clients may still ask for a remote claim. Never pay out here.
        if (words[1] == "claim") SystemMessage("Collect exploration rewards from a findings authenticator.");
        var rewards = Milestones.Select(m => new { Goal = m.Goal, Label = m.Label,
            Claimed = Character.ExplorationClaims.Contains($"{id}:{m.Goal}") }).ToArray();
        var agents = Context.Data.Npcs.Values.Where(n => ExplorationAgent(n) && Events.Visible(n))
            .Select(n => new { n.Id, n.Name, n.Scene, n.X, n.Z }).ToArray();
        string region = JsonSerializer.Serialize(new { Regions, Index = id, Points = points, Entries = entries, Rewards = rewards, Agents = agents });
        if (words[1] != "changes" || _lastRegion != region) SendJournal("Region", region);
        _lastRegion = region;
    }

    /// <summary>
    /// The story chains (task.ini 401-546, Category Story) whose last step the character has turned in, newest first: the title,
    /// the 0.70 journal line of every step in order, and the &lt;story&gt;9000 ending (empty for the 4xx stories, which have none).
    /// </summary>
    public object[] FinishedStories()
    {
        var done = Character.CompletedQuests.GroupBy(p => p.Id).ToDictionary(g => g.Key, g => g.Max(p => p.At));
        var rows = new List<(long At, object Row)>();
        foreach (QuestDefinition last in QuestBook.Quests.Where(q => q.Category == "Story" && q.Next == 0 && q.JournalKey.Length > 0 && done.ContainsKey(q.Id)))
        {
            var chain = new List<QuestDefinition> { last };
            for (QuestDefinition at = last; QuestBook.Predecessors[at.Id].FirstOrDefault() is int before and not 0
                 && QuestBook.Find(before) is { } previous && !chain.Contains(previous); at = previous)
                chain.Insert(0, previous);
            string title = Regex.Replace(QuestTitle(chain[0]), @"\s*\(\d+/\d+\)$", "");
            string ending = last.EndingKey.Length > 0 || last.Ending.Length > 0 ? Personal(QuestText(last.EndingKey, last.Ending), QuestNpcs(last)) : "";
            rows.Add((done[last.Id], new
            {
                last.Id, Title = title,
                Steps = chain.Select(q => QuestJournal(q)).Where(line => line.Length > 0).ToArray(),
                Ending = JournalMarkup.Plain(ending),
            }));
        }
        return rows.OrderByDescending(r => r.At).Select(r => r.Row).ToArray();
    }

    private void SendJournal(string kind, string json) => SendJson("VoyageLog", kind, json);

    /// <summary>JSON for the OpenVCO client over the script channel: "&lt;channel&gt; &lt;kind&gt; &lt;offset&gt; &lt;length&gt; &lt;base64 piece&gt;".</summary>
    private void SendJson(string channel, string kind, string json)
    {
        // The script channel uses a legacy codepage. Keep each frame short, including for large catalogues.
        json = Localization.LocalizedText.Json(json, Text);
        string payload = Convert.ToBase64String(System.Text.Encoding.UTF8.GetBytes(json));
        const int size = 3000;
        for (int i = 0; i < payload.Length; i += size)
        {
            int length = Math.Min(size, payload.Length - i);
            Send(UiPackets.Custom($"{channel} {kind} {i} {payload.Length} {payload.Substring(i, length)}"), $"({channel})");
        }
    }

    // Avoid reissuing free items, orphaning a story-only follow-up or bypassing alliance cancellation.
    private static bool CanAbandon(QuestDefinition q) => q.Giver != 0 && q.GiveItems.Count == 0 &&
        q.MoveRequired == 0 && q.TravelTo == 0;

    // Cache homes, not live positions or the player's choice of route. A respawning
    // creature still has a destination and moving changes which home is nearest.
    private sealed record JournalSpot(int Scene, float X, float Z, int MinSeaBattle = 0, bool Encounter = false);
    private sealed record JournalHunt(string Name, int Amount, int Goal, JournalSpot[] Spots, bool Plant = false);
    private readonly Dictionary<(int Target, string Name), JournalSpot[]> _journalHomes = [];
    private readonly Dictionary<string, JournalSpot[]> _journalWaters = [];

    private JournalHunt[] JournalHunts(QuestDefinition q, QuestProgress p)
    {
        // a Dig step: one link, to its cross (the tracker line names the place, the auto-path walks there)
        if (q.Kind == QuestKind.Dig)
            return Treasures.Spots.TryGetValue(q.Spot, out TreasureSpot? cross)
                ? [new(DigSiteName(q), p.Count, Math.Max(1, q.Count), [new(cross.Scene, cross.X, cross.Z)])]
                : [];
        // a company task's find at sea: one link, to where it is seen
        if (q.Kind == QuestKind.Discovery && q.Company.Length > 0)
            return Discoveries.ById.TryGetValue(q.DiscoveryId, out var find) && find.Route == "sea"
                ? [new(q.TargetName, p.Count, Math.Max(1, q.Count), [new(find.Scene, find.X, find.Z, Encounter: true)])]
                : [];
        if (q.Kind == QuestKind.Bring) return JournalPlants(q);
        // a quest battle or a named ship (data/game/sea-battles.json): one link, to the spot where the captain is asked
        if (q.Kind is QuestKind.Battle or QuestKind.Board && SeaWorld.Of(Context).QuestBattleBook.Find(q.TargetName) is { } battle)
            return [new(q.TargetName, p.Count, Math.Max(1, q.Count), [new(battle.Map, battle.X, battle.Z, Encounter: true)])];
        if (q.Kind is not (QuestKind.Kill or QuestKind.Board)) return [];
        JournalHunt Hunt(string name, int count, int goal)
        {
            var key = (q.Targets.Count == 0 ? q.Target : -q.Id, name); // a target's creatures depend on the quest's other targets
            if (!_journalHomes.TryGetValue(key, out var spots))
            {
                spots = JournalSpawns(q, name).Distinct().ToArray();
                _journalHomes[key] = spots;
            }
            if (Context.Settings.SeaCombat.EnforceInstanceLevels && spots.Any(s => s.MinSeaBattle > 0))
            {
                int level = SkillLevel("SKILL_SEABATTLE");
                spots = spots.Where(s => s.MinSeaBattle <= level).ToArray();
            }
            // A fixed instance can be level-locked even when encounters are available.
            if (spots.Length == 0 && !_journalWaters.TryGetValue(name, out spots))
                _journalWaters[name] = spots = EncounterWaters(name).Distinct().ToArray();
            return new(name, count, Math.Max(1, goal), spots);
        }
        if (q.Targets.Count == 0) return [Hunt(q.TargetName, p.Count, q.Count)];
        return q.Targets.Select(t => Hunt(t.Name, p.Counts?.GetValueOrDefault(t.Name) ?? 0, t.Amount)).ToArray();
    }

    // Random sea encounters have no permanent ship. Use the same port anchors
    // and rank bands as SeaWorld.RegionAt, and identify these as search areas.
    private IEnumerable<JournalSpot> EncounterWaters(string wanted)
    {
        var sea = SeaWorld.Of(Context);
        var rules = sea.Combat.Encounters;
        if (!Context.Settings.SeaCombat.Encounters || !rules.Enabled) yield break;
        foreach (var region in sea.Combat.Regions)
        {
            bool Possible(PirateKind kind) => kind.Weight > 0 &&
                (rules.EncounterKinds.Count == 0 || rules.EncounterKinds.Concat(rules.QuestShipKinds).Contains(kind.Name, StringComparer.OrdinalIgnoreCase)) &&
                sea.Combat.Ranks.Any(r => r.Rank >= region.MinRank && r.Rank <= region.MaxRank &&
                    NameMatches(wanted, $"{region.ShipPrefix} {r.Name} {kind.Name} Ship"));
            if (!sea.Combat.Kinds.Any(Possible)) continue;
            foreach (var port in GameplayData.For(Context.Settings).Ports)
                if (rules.OceanScenes.Contains(port.Map) && region.Ports.Contains(port.Place, StringComparer.OrdinalIgnoreCase))
                    yield return new(port.Map, port.X, port.Z, Encounter: true);
        }
    }

    private IEnumerable<JournalSpot> JournalSpawns(QuestDefinition q, string wanted)
    {
        // CountKill uses a different match for individual parts of a multi-target task.
        // Match each distinct spelling once, not once per monster in a herd.
        var matches = new Dictionary<string, bool>();
        bool Match(string name)
        {
            if (!matches.TryGetValue(name, out bool ok))
                matches[name] = ok = q.Targets.Count == 0 ? QuestHunts(q, 0, name) : QuestNames.CountsFor(q, wanted, name);
            return ok;
        }
        bool land = false;
        foreach (var m in Context.Data.Monsters.Values)
            if (m.Scene > 0 && m.Bounty == null && m.Boss != World.ExecutionerMarker &&
                ((q.Targets.Count == 0 && q.Target == m.Id) || Match(m.Name)))
            {
                land = true;
                yield return new(m.Scene, m.X, m.Z);
            }
        // "Jackal" can also match "Jackal Smuggling Ship" by substring.
        if (land) yield break;

        var sea = SeaWorld.Of(Context);
        foreach (var ship in sea.Data.Ships)
            if (ship.Scene > 0 && ship.Copy == 0 && Match(ship.Name))
                yield return new(ship.Scene, ship.X, ship.Z);

        foreach (var instance in sea.Instances)
            foreach (int id in instance.Ships)
                if (sea.Find(id, instance.Definition.Scene) is { } state && Match(state.Definition.Name))
                {
                    var ship = state.Definition;
                    yield return new(ship.Scene, ship.X, ship.Z, instance.Definition.MinSeaBattleLevel);
                }

        // Night traffic sails from a base to a random neighbouring port. Use
        // the base even in daylight, when the ships themselves have despawned.
        if (sea.TrafficEnabled)
            foreach (var type in sea.Combat.Traffic.Classes.Where(c => c.Role == SeaWorld.RoleSmuggler && c.CountDay + c.CountNight > 0))
                foreach (var home in type.Bases)
                    for (int rank = Math.Max(1, home.MinRank); rank <= home.MaxRank; rank++)
                        if (Match($"{home.Prefix} {sea.Combat.RankOf(rank).Name} Smuggling Ship".Trim()))
                        {
                            yield return new(home.Map, home.X, home.Z);
                            break;
                        }

        // A battlefield copy is not a public scene. Guide the player to the
        // correct entrance and leave entry to them, including the flagship ring.
        if (!sea.BattlefieldsOn) yield break;
        foreach (var field in sea.Combat.Battlefields)
        {
            var hardest = field.Entrances.MaxBy(e => e.Rank);
            bool Pirate(int rank) => Match(SeaContent.Pirate(sea.Combat, 0, 0, field.Prefix, rank, field.Kind, 0, 0).Name);
            for (int i = 0; i < field.Entrances.Count; i++)
            {
                var e = field.Entrances[i];
                if (!(e == hardest && field.Flagship is { } flag && Match(flag.Name)) &&
                    !Pirate(e.Rank) && !Pirate(Math.Max(1, e.Rank - 1))) continue;
                var (x, z) = sea.EntranceAt(field, i);
                yield return new(field.Map, x, z);
            }
        }
    }

    private Data.Codex.Guide? JournalGuide(int quest)
        => Data.Codex.CodexQuestLinks.GuideOf(quest) is { } id ? Data.Codex.GuideBook.For(Context.Settings).ById.GetValueOrDefault(id) : null;

    private object JournalTask(QuestDefinition q, QuestProgress p)
    {
        int group = GuideGroupOf(q.Id);
        string category = group > 0 ? ClientText.GuideGroupName(group) : q.Category;
        if (string.IsNullOrWhiteSpace(category)) category = "Other tasks";
        int kind = group > 0 ? GuideKind(group) : category.Contains("Daily", StringComparison.OrdinalIgnoreCase) || q.CooldownHours == 24
            ? GuideDaily : category is "Story" or "Main Quests" ? GuideMain : GuideBranch;
        string description = QuestJournalText(q), optional = "";
        if (description == $"Task {q.Id}" || description == "Will you help me?") description = "";
        // the profession is optional: the 0.70 text says "first", the journal says it need not be done
        if (q.Id == ProfessionQuestId && Character.WorkRoute == 0)
            optional = " A profession is optional: you can also play without one, and abandon this task.";
        bool ready = QuestSatisfied(q, p);
        int amount = q.Kind switch
        {
            QuestKind.Bring when CarryingQuest(q) => Math.Min(q.Count, p.Delivered + Owned(q.Item)),
            QuestKind.Talk or QuestKind.Deliver => ready ? q.Count : 0,
            QuestKind.Kill or QuestKind.Visit or QuestKind.Board or QuestKind.Battle or QuestKind.Dig or QuestKind.Sell => p.Count,
            _ => StandingProgress(q, p)
        };
        if (q.Kind is QuestKind.Bring or QuestKind.Earn or QuestKind.Deposit) ready &= amount >= q.Count;
        var contacts = new List<NpcDefinition>();
        foreach (int id in new[] { q.ReturnTo, q.Kind == QuestKind.Sell ? q.Target : 0, q.Giver }.Distinct())
            if (Context.Data.Npcs.TryGetValue(id, out var n)) contacts.Add(n);
        // in pieces, each said in the player's language (QuestObjective)
        List<ObjectivePart> objective = QuestObjectiveParts(q);
        string whole = string.Concat(objective.Select(part => part.English));
        var destination = contacts.FirstOrDefault(n => n.Id == q.ReturnTo);
        if (destination != null)
        {
            if (q.Id == ProfessionQuestId && !ready) objective = [Objective("Optional: when you're ready, choose a profession (Ctrl+S), then speak with {0}", Person(destination.Id))];
            else if (whole == "report back") objective = [Objective("speak with {0}", Person(destination.Id))];
            else if (!whole.Contains(destination.Name, StringComparison.OrdinalIgnoreCase) && !whole.Contains(destination.Shown, StringComparison.OrdinalIgnoreCase))
                objective.Add(Objective(", then speak with {0}", Person(destination.Id)));
        }
        string Sentence(IEnumerable<string> parts)
        {
            string line = string.Concat(parts).TrimEnd('.', '。');
            line = English ? NpcNames.Personalize(line, QuestNpcs(q)) : NpcNames.PersonalizeLocal(line, QuestNpcs(q), Text);
            return char.ToUpperInvariant(line[0]) + line[1..] + (Language == "zh" ? "。" : ".");
        }
        List<string> said = objective.Select(part => English ? part.English : part.Own).ToList();
        // Additional roles named in the prose (e.g. the Skill Tutor in 741).
        // Prefer a literal target, then a role in the quest's own port, never a random namesake.
        int port = destination?.Scene ?? contacts.FirstOrDefault()?.Scene ?? Scene;
        if (description.Length > 0)
            foreach (var matches in Context.Data.Npcs.Values.Where(n => n.Name.Length >= 4 &&
                description.Contains(n.Name, StringComparison.Ordinal) &&
                Regex.IsMatch(description, @"(?<!\w)" + Regex.Escape(n.Name) + @"(?!\w)")).GroupBy(n => n.Name, StringComparer.OrdinalIgnoreCase))
            {
                if (contacts.Any(n => n.Name == matches.Key)) continue;
                var match = matches.FirstOrDefault(n => Gameplay.SamePort(n.Scene, port)) ?? (matches.Count() == 1 ? matches.First() : null);
                if (match != null) contacts.Add(match);
            }
        // who the prose names, for the tracker's own line about him
        var named = contacts.Where(n => description.Contains(n.Name, StringComparison.OrdinalIgnoreCase) || description.Contains(n.Called, StringComparison.OrdinalIgnoreCase)).Select(n => n.Id).ToHashSet();
        // the roles the prose names, as players see them (docs/npc-names.md): matched above by their 0.70 names
        description = Personal(description, contacts.Concat(QuestNpcs(q))) + Tr(optional);
        // a chain step starts by itself, so its tip is read here or nowhere
        if (q.Tip.Length > 0) description += English ? $" Tip: {q.Tip}" : Tr(" Tip: {0}").Replace("{0}", Tr(q.Tip));
        // what is with the giver already counts too (745 "Warm Cloth" handed in by parts, a player's report of 2026-12-24)
        var articles = q.Requires.Select(i => (Key: i.Name, Name: Tr(TaskArticleName(q, i.Name)), Goal: Math.Max(1, i.Amount), Amount: Math.Min(ArticlesHeld(q, p, i), Math.Max(1, i.Amount)))).ToArray();
        // the silver an order takes besides its goods (75303 "Expanding Navy Base": 3,000,000)
        if (q.Kind == QuestKind.Bring && q.Requires.Count > 0 && q.Fee > 0)
            articles = [.. articles, (Key: "", Name: Tr("Silver coins"), Goal: q.Fee, Amount: Math.Min(Money, q.Fee))];
        var steps = q.Targets.Select(t => $"{DialogueText(t.Name)}  {p.Counts?.GetValueOrDefault(t.Name) ?? 0}/{Math.Max(1, t.Amount)}")
            .Concat(articles.Select(a => $"{a.Name}  {a.Amount}/{a.Goal}")).ToArray();
        return new
        {
            q.Id, Title = QuestTitle(q), Category = DialogueText(category), Tab = kind == GuideMain ? 0 : kind == GuideDaily ? 2 : 1,
            Description = description, Objective = Sentence(said), Short = Sentence(said.Take(1)), Reward = QuestReward(q, own: true), q.MinLevel, p.Date, Steps = steps,
            Amount = amount, Goal = Math.Max(1, q.Count), Ready = ready, Abandon = CanAbandon(q),
            // real seconds until the step can be handed in (QuestDefinition.WaitDays); 0 = no wait, or over
            Wait = QuestWaitLeft(p),
            Hunts = JournalHunts(q, p), ReturnTo = q.ReturnTo,
            // the tracker lists the hunts instead of the steps, so it needs a hunting task's articles by themselves (the plants
            // of a beginner's task are hunts already: JournalPlants)
            Articles = articles.Where(a => q.Kind != QuestKind.Bring || OpenVCO.Bots.Knowledge.Crops070.ByCrop(a.Key) == null).Select(a => new { a.Name, a.Amount, a.Goal }).ToArray(),
            // the Codex guide of a low-level quest (CodexQuestLinks): an extra "Codex: <guide>" line under the 0.70 text
            Codex = JournalGuide(q.Id)?.Id ?? "", CodexTitle = JournalGuide(q.Id)?.Title ?? "",
            Contacts = contacts.Select(n => new { n.Id, n.Name, n.Scene, n.X, n.Z, n.PersonalName, n.Title, n.Label,
                // as the objective says him ("Verne (Berufsmentor)"): the words the client makes a link of
                Said = Person(n.Id).Own, Named = named.Contains(n.Id) }).ToArray()
        };
    }
}
