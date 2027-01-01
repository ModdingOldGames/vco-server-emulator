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
        LogAsked();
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
        if (AchievementsWords(words)) return;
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
            if (VerneLine(quest) > 0) Character.DroppedStories.Add(id);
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
        foreach (QuestDefinition last in QuestBook.Quests.Where(q => q.Category == "Story" && q.Next == 0 && (q.JournalKey.Length > 0 || q.Journal.Length > 0) && done.ContainsKey(q.Id)))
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
    private sealed record JournalSpot(int Scene, float X, float Z, int MinSeaBattle = 0, bool Encounter = false, int Level = 0, [property: System.Text.Json.Serialization.JsonIgnore] int Beside = 0,
        [property: System.Text.Json.Serialization.JsonIgnore] bool Rare = false, [property: System.Text.Json.Serialization.JsonIgnore] long Might = 0);
    /// <summary>Board: the ship is to be boarded; Line is the tracker's line for her ("Board: ..."), Key her English name. Errand: something to get first, not a creature.</summary>
    private sealed record JournalHunt(string Name, int Amount, int Goal, JournalSpot[] Spots, bool Plant = false, bool Board = false, string Line = "", string Key = "", bool Errand = false);
    private readonly Dictionary<(int Quest, string Name), JournalSpot[]> _journalHomes = [];
    private readonly Dictionary<string, JournalSpot[]> _journalWaters = [];

    private JournalHunt[] JournalHunts(QuestDefinition q, QuestProgress p)
    {
        if (q.Kind != QuestKind.Board) return [.. PlainHunts(q, p), .. ArticleHunts(q, p)];
        ObjectivePart line = Objective("Board: {0}", Named(q.TargetName));
        var ships = PlainHunts(q, p).Select(hunt => hunt with { Board = true, Line = English ? line.English : line.Own, Key = q.TargetName });
        return p.Count < Math.Max(1, q.Count) ? [.. BoardErrands(), .. ships] : [.. ships];
    }

    private JournalHunt[] PlainHunts(QuestDefinition q, QuestProgress p)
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
            var key = (q.Id, name); // a target's creatures depend on the quest's other targets, and some count for one quest alone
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
            spots = WithinReach(q, spots, goal);
            // A fixed instance can be level-locked even when encounters are available.
            if (spots.Length == 0 && !_journalWaters.TryGetValue(name, out spots))
                _journalWaters[name] = spots = EncounterWaters(name).Distinct().ToArray();
            return new(name, count, Math.Max(1, goal), spots);
        }
        if (q.Targets.Count == 0) return [Hunt(q.TargetName, p.Count, q.Count)];
        return q.Targets.Select(t => Hunt(t.Name, p.Counts?.GetValueOrDefault(t.Name) ?? 0, t.Amount)).ToArray();
    }

    /// <summary>Of the places where a quarry stands, those that suit this captain.</summary>
    private JournalSpot[] WithinReach(QuestDefinition q, JournalSpot[] spots, int goal)
    {
        // The same name stands in several places and at several levels (Tomb Raiders of Cairo and of Lisbon): the link leads to
        // those he can meet, not past them to stronger ones. All of them count.
        int able = QuestRewards.WeaponSkills.Max(SkillLevel) + 5;
        if (spots.Any(s => s.Level > able) && spots.Any(s => s.Level > 0 && s.Level <= able))
            spots = spots.Where(s => s.Level <= able).ToArray();
        // all of them are above him: to the weakest
        else if (spots.Length > 0 && spots.All(s => s.Level > able))
            spots = spots.Where(s => s.Level == spots.Min(o => o.Level)).ToArray();
        // not to a strong one of the name that is back after an hour where common ones stand
        if (spots.Any(s => s.Rare) && spots.Any(s => s.Level > 0 && !s.Rare)) spots = spots.Where(s => !s.Rare).ToArray();
        // near his own level a group beats him, and so does a strong one of the name: to where one or two of the common ones attack
        if (spots.Length > 0 && spots.All(s => s.Level > able - 15))
        {
            spots = spots.Where(s => s.Might <= 2 * spots.Min(o => o.Might)).ToArray();
            int fewest = spots.Min(o => o.Beside);
            // a quest that is hard for its level (838, 840): to where the fewest others see him, if enough of them stand so (coordinator 2026-12-30)
            JournalSpot[] few = spots.Where(s => s.Beside <= Math.Max(1, fewest)).ToArray(), fewer = few.Where(s => s.Beside == fewest).ToArray();
            // but not past a nearer scene to another one
            bool alone = QuestAdvice.For(Context.Settings).TryGetValue(q.Id, out QuestAdvice? hard) && hard.Foe.Length > 0 && fewer.Length >= Math.Max(1, goal) && few.All(s => fewer.Any(o => o.Scene == s.Scene));
            spots = alone ? fewer : few;
        }
        return spots;
    }

    /// <summary>The articles a Kill step wants to see besides its kills, each with the creatures that carry it (742: Crab Pincers and the
    /// crabs). One that no creature on land carries has no link and stays among the task's articles.</summary>
    private IEnumerable<JournalHunt> ArticleHunts(QuestDefinition q, QuestProgress p)
    {
        if (q.Kind != QuestKind.Kill) yield break;
        foreach (QuestItem item in q.Requires)
        {
            int goal = Math.Max(1, item.Amount), held = Math.Min(goal, ArticlesHeld(q, p, item));
            JournalSpot[] spots = WithinReach(q, CarrierSpots(q, item.Name), goal);
            if (spots.Length == 0) continue;
            string name = Tr(TaskArticleName(q, item.Name));
            yield return new(name, held, goal, spots, Line: $"{held}/{goal}  {name}", Key: item.Name, Errand: true);
        }
    }

    /// <summary>Where the creatures stand that carry the article: the task's own trophy, else those that have it most often.</summary>
    private JournalSpot[] CarrierSpots(QuestDefinition q, string item)
    {
        var key = (q.Id, item);
        if (_journalHomes.TryGetValue(key, out JournalSpot[]? known)) return known;
        var carriers = new List<(MonsterDefinition Monster, double Chance)>();
        foreach (MonsterDefinition m in Context.Data.Monsters.Values)
        {
            if (m.Scene <= 0 || m.Bounty != null || m.Boss == World.ExecutionerMarker || m.SummonedBy.Length > 0) continue;
            double chance = q.Drops.Where(d => d.Item == item && (d.Scenes.Count == 0 || d.Scenes.Contains(m.Scene)) && DroppedBy(d, m)).Select(d => (double)d.ChancePercent)
                .Concat(Gameplay.LootFor(m).Where(d => d.Item == item).Select(d => (double)d.ChancePercent)).DefaultIfEmpty(0).Max();
            if (chance > 0) carriers.Add((m, chance));
        }
        double best = carriers.Select(c => c.Chance).DefaultIfEmpty(0).Max();
        return _journalHomes[key] = carriers.Where(c => c.Chance * 2 >= best)
            .Select(c => new JournalSpot(c.Monster.Scene, c.Monster.X, c.Monster.Z, Level: c.Monster.Level, Beside: Beside(c.Monster),
                Rare: c.Monster.RespawnSeconds >= 600, Might: (long)c.Monster.Hp * c.Monster.Attack)).Distinct().ToArray();
    }

    /// <summary>How many others see him who walks up to this one; one five levels above it counts double.</summary>
    private int Beside(MonsterDefinition m)
    {
        float sight = Context.Data.Rules.Combat.AggroRadius + 0.5f; // one exactly at the edge sees him with the next step
        return Context.Data.Monsters.InScene(m.Scene).Where(o => o.Id != m.Id && o.Aggressive && o.SummonedBy.Length == 0 && o.Hp > 0 && (o.X - m.X) * (o.X - m.X) + (o.Z - m.Z) * (o.Z - m.Z) < sight * sight)
            .Sum(o => o.Level >= m.Level + 5 ? 2 : 1);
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
                {
                    // a ship sails faster off the port than on the world map: the same search is over in two thirds of the time
                    SceneLink? off = Links.Links.FirstOrDefault(l => sea.EncounterScene(l.TargetScene) && !rules.OceanScenes.Contains(l.TargetScene)
                        && (port.Scenes.Count > 0 ? port.Scenes.Contains(l.TargetScene) : port.Groups.Contains(l.TargetScene / 1000)));
                    yield return off != null ? new(off.TargetScene, off.TargetX, off.TargetZ, Encounter: true) : new(port.Map, port.X, port.Z, Encounter: true);
                }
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
        var land = Context.Data.Monsters.Values.Where(m => m.Scene > 0 && m.Bounty == null && m.Boss != World.ExecutionerMarker && m.CountsFor(q.Id)
            && (q.Targets.Count == 0 && q.Target == m.Id || Match(m.Name))).ToList();
        // not to one who only comes out when a treasure is dug up or a leader calls, where others of the name stand about
        if (land.Exists(m => m.SummonedBy.Length == 0)) land.RemoveAll(m => m.SummonedBy.Length > 0);
        foreach (MonsterDefinition m in land)
            yield return new(m.Scene, m.X, m.Z, Level: m.Level, Beside: Beside(m), Rare: m.RespawnSeconds >= 600, Might: (long)m.Hp * m.Attack);
        // "Jackal" can also match "Jackal Smuggling Ship" by substring.
        if (land.Count > 0) yield break;

        var sea = SeaWorld.Of(Context);
        // a ship's captain is beaten on her deck (quest 760): the tracker leads to the ships that have him
        bool captain = wanted.EndsWith(" Ship Captain", StringComparison.OrdinalIgnoreCase);
        string NameOf(SeaNpcDefinition ship) => captain ? BoardingDirectory.Of(Context).CaptainName(ship) : ship.Name;
        foreach (var ship in sea.WorldShips())
            if (Match(NameOf(ship))) yield return new(ship.Scene, ship.X, ship.Z);

        foreach (var ship in sea.Data.Ships)
            if (ship.Scene > 0 && ship.Copy == 0 && Match(NameOf(ship)))
                yield return new(ship.Scene, ship.X, ship.Z);

        foreach (var instance in sea.Instances)
            foreach (int id in instance.Ships)
                if (sea.Find(id, instance.Definition.Scene) is { } state && Match(NameOf(state.Definition)))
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
            bool Pirate(int rank) => Match(NameOf(SeaContent.Pirate(sea.Combat, 0, 0, field.Prefix, rank, field.Kind, 0, 0)));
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

    /// <summary>The best weapon skill found among grown bots of the world is 80: a foe that asks for more is said to need stronger companions than most.</summary>
    private const int CompanionsReach = 80;

    /// <summary>What the quest demands and does not say, as long as this captain has not got it: a strong foe, a better ship.</summary>
    private List<ObjectivePart> AdviceFor(QuestDefinition quest)
    {
        List<ObjectivePart> lines = FindsFor(quest).ToList();
        if (!QuestAdvice.For(Context.Settings).TryGetValue(quest.Id, out QuestAdvice? advice)) return lines;
        if (advice.Foe.Length > 0 && (advice.Alone == 0 || QuestRewards.WeaponSkills.Max(SkillLevel) < advice.Alone))
        {
            ObjectivePart foe = Named(advice.Foe), level = Named(advice.FoeLevel.ToString());
            // four companions as they come help only from Party on; before that it takes one who holds the foe and one who heals (coordinator 2026-12-30/31)
            int skill = QuestRewards.WeaponSkills.Max(SkillLevel);
            lines.Add(skill < advice.Party && skill < advice.Mixed ? Objective("{0} (level {1}) is far too strong for you now, even with four companions. Come back with a weapon skill of about {2}, four companions, some of whom can take blows and heal, and good potions.", foe, level, Named(advice.Mixed.ToString()))
                : skill < advice.Party ? Objective("{0} (level {1}) is too strong for you, even with four companions, unless some of them can take blows and heal. Take good potions too.", foe, level)
                : advice.Alone == 0 ? Objective("{0} (level {1}) is too strong for one captain: bring companions.", foe, level)
                : Objective("{0} is level {1}: alone you need a weapon skill of about {2}, before that bring companions.", foe, level, Named(advice.Alone.ToString())));
            // these levels are counted with companions of the captain's own level; bots from the world lost to the Guardian Beast 10 of 10 (docs/hard-quests-1231.md)
            if (skill < advice.Party && (advice.Mixed > 0 ? advice.Mixed : advice.Party) > CompanionsReach)
                lines.Add(Objective("Your companions must be about as strong as you are for this; most of those you meet in the ports are not."));
        }
        if (advice.Article.Length > 0 && SkillLevel(advice.Skill) < advice.SkillLevel)
            lines.Add(Objective("To gather or make {0} yourself you need {1} Level {2}.", Named(ItemName(advice.Article)), Named(QuestSkillName(advice.Skill)), Named(advice.SkillLevel.ToString())));
        if (advice.Silver > 0) lines.Add(Objective("You will need about {0} silver for it.", Named(Silver(advice.Silver))));
        if (advice.Ship < 0) lines.Add(Objective("These ships are too strong for a single ship: sail with a fleet."));
        else if (advice.Ship > ShipTier) lines.Add(Objective("These ships call for a warship of level {0} or better.", Named(advice.Ship.ToString())));
        return lines;
    }

    public string AdviceText(QuestDefinition quest) => string.Join(" ", AdviceFor(quest).Select(line => English ? line.English : line.Own));

    private Data.Codex.Guide? JournalGuide(int quest)
        => Data.Codex.CodexQuestLinks.GuideOf(quest) is { } id ? Data.Codex.GuideBook.For(Context.Settings).ById.GetValueOrDefault(id) : null;

    /// <summary>A group's name as the log heads it, in the player's language: the names of the 0.70 guide's groups lie in a table only the
    /// server has ("Bounty Hunter's Experience" was half English in a Turkish log). The Category beside it stays the key.</summary>
    internal string TaskHeading(string category) => English ? Regex.Replace(category, "(?<=[a-z])(?=I+$)", " ") : Tr(category);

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
        // who is still to be heard, or keeps the book to sign, before the one who takes the report
        foreach (int id in q.Hear.Where(who => !Remembered(who.Word)).Select(who => who.Npc).Concat([q.Kind == QuestKind.Join ? q.Target : 0, q.ReturnTo, q.Kind == QuestKind.Sell ? q.Target : 0, q.Giver]).Distinct())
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
            foreach (var matches in Context.Data.Npcs.Values.Where(n => ProseNames.Searchable(n) && ProseNames.Names(description, n)).GroupBy(n => n.Name, StringComparer.OrdinalIgnoreCase))
            {
                if (contacts.Any(n => n.Name == matches.Key)) continue;
                var match = matches.FirstOrDefault(n => Gameplay.SamePort(n.Scene, port)) ?? (matches.Count() == 1 ? matches.First() : null);
                if (match != null) contacts.Add(match);
            }
        // who the prose names, for the tracker's own line about him
        var named = contacts.Where(n => description.Contains(n.Name, StringComparison.OrdinalIgnoreCase) || description.Contains(n.Called, StringComparison.OrdinalIgnoreCase)
            || q.Hear.Any(who => who.Npc == n.Id) || q.Kind == QuestKind.Join && q.Target == n.Id).Select(n => n.Id).ToHashSet();
        // the roles the prose names, as players see them (docs/npc-names.md): matched above by their 0.70 names
        description = Renumbered(q, Personal(description, contacts.Concat(QuestNpcs(q)))) + Tr(optional);
        // a chain step starts by itself, so its tip is read here or nowhere
        if (q.Tip.Length > 0) description += English ? $" Tip: {q.Tip}" : Tr(" Tip: {0}").Replace("{0}", Tr(q.Tip));
        if (AdviceText(q) is { Length: > 0 } advice) description += " " + advice;
        // what is with the giver already counts too (745 "Warm Cloth" handed in by parts, a player's report of 2026-12-24)
        var articles = q.Requires.Select(i => (Key: i.Name, Name: Tr(TaskArticleName(q, i.Name)), Goal: Math.Max(1, i.Amount), Amount: Math.Min(ArticlesHeld(q, p, i), Math.Max(1, i.Amount)))).ToArray();
        // the silver an order takes besides its goods (75303 "Expanding Navy Base": 3,000,000)
        if (q.Kind == QuestKind.Bring && q.Requires.Count > 0 && q.Fee > 0)
            articles = [.. articles, (Key: "", Name: Tr("Silver coins"), Goal: q.Fee, Amount: Math.Min(Money, q.Fee))];
        var steps = q.Targets.Select(t => $"{DialogueText(t.Name)}  {p.Counts?.GetValueOrDefault(t.Name) ?? 0}/{Math.Max(1, t.Amount)}")
            .Concat(articles.Select(a => $"{a.Name}  {a.Amount}/{a.Goal}"))
            .Concat(q.Hear.Select(who => $"{Person(who.Npc).Own}  {(Remembered(who.Word) ? 1 : 0)}/1"))
            .Concat(p.Count < Math.Max(1, q.Count) ? BoardLines(q) : []).ToArray();
        JournalHunt[] hunts = JournalHunts(q, p);
        return new
        {
            q.Id, Title = QuestTitle(q), Category = DialogueText(category), Heading = TaskHeading(category), Tab = kind == GuideMain ? 0 : kind == GuideDaily ? 2 : 1,
            Description = description, Objective = Sentence(said), Short = Sentence(said.Take(1)), Reward = WholeReward(q), q.MinLevel, p.Date, Steps = steps,
            Amount = amount, Goal = Math.Max(1, q.Count), Ready = ready, Abandon = CanAbandon(q),
            // real seconds until the step can be handed in (QuestDefinition.WaitDays); 0 = no wait, or over
            Wait = QuestWaitLeft(p),
            Hunts = hunts, ReturnTo = q.ReturnTo,
            // the tracker lists the hunts instead of the steps, so it needs a hunting task's articles by themselves (the plants
            // of a beginner's task are hunts already: JournalPlants)
            Articles = articles.Where(a => q.Kind != QuestKind.Bring || OpenVCO.Bots.Knowledge.Crops070.ByCrop(a.Key) == null).Where(a => a.Key.Length == 0 || !hunts.Any(h => h.Key == a.Key)).Select(a => new { a.Name, a.Amount, a.Goal }).ToArray(),
            // the Codex guide of a low-level quest (CodexQuestLinks): an extra "Codex: <guide>" line under the 0.70 text
            Codex = JournalGuide(q.Id)?.Id ?? "", CodexTitle = JournalGuide(q.Id)?.Title ?? "",
            Contacts = contacts.Select(n => new { n.Id, n.Name, n.Scene, n.X, n.Z, n.PersonalName, n.Title, n.Label,
                // as the objective says him ("Verne (Berufsmentor)"): the words the client makes a link of
                Said = Person(n.Id).Own, Named = named.Contains(n.Id) }).ToArray()
        };
    }
}
