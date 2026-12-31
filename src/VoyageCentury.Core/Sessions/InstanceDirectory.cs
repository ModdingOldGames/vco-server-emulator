using System.Runtime.CompilerServices;
using VoyageCentury.Core.Data;
using VoyageCentury.Core.Logging;
using VoyageCentury.Core.Protocol;

namespace VoyageCentury.Core.Sessions;

/// <summary>One running copy of an instance (or of an arena / colony scene set): its own monster states (World keys them by
/// copy), its own players (Others() and InScene filter by copy).</summary>
public sealed class InstanceCopy
{
    public int Id { get; init; }
    public InstanceDefinition Definition { get; init; } = new();
    /// <summary>Team leader (or solo player) the copy belongs to; arenas and colonies use their own owner keys.</summary>
    public string Owner { get; init; } = "";
    /// <summary>The quest it was opened free for (<see cref="InstanceDefinition.FreeFor"/>), else 0: one captain's own copy, not his team's,
    /// of the first floor alone, where only the quest's own monsters live.</summary>
    public int Quest { get; init; }
    public bool Visit => Quest != 0;
    public long OpenedAt { get; set; }
    public long EmptySince { get; set; }
    public bool Warned { get; set; }
    /// <summary>Copies the directory does not time out (colonies, arena matches: their own directories close them).</summary>
    public bool Managed { get; init; }
    public HashSet<int> OpenedChests { get; } = [];
    /// <summary>Seconds each captain and companion has spent in the copy, by name (InstanceDirectory.Tick).</summary>
    public Dictionary<string, int> Present { get; } = new(StringComparer.Ordinal);
}

/// <summary>
/// Land instances (data/game/instances.json): per-team copies, entry requirements (level, map item, team size, daily
/// entries), floor keys, lifetime and reset. Copy ids also isolate arena matches and colonies (ArenaDirectory,
/// ColonyDirectory). Rules and sources: docs/instances-colonies-arenas.md.
/// </summary>
public sealed class InstanceDirectory
{
    private static readonly ConditionalWeakTable<ServerContext, InstanceDirectory> Directories = new();
    private readonly ServerContext _context;
    private readonly Dictionary<int, InstanceCopy> _copies = [];
    /// <summary>Copy chosen for a player by an admitted link (consumed by the next scene entry).</summary>
    private readonly Dictionary<ClientSession, int> _pending = [];
    private int _next;

    private InstanceDirectory(ServerContext context) => _context = context;

    public static InstanceDirectory Of(ServerContext context) => Directories.GetValue(context, key => new InstanceDirectory(key));

    public InstanceData Data => InstanceData.Load(_context.Settings, _context.Data.Scenes);

    public IReadOnlyCollection<InstanceCopy> Copies => _copies.Values;

    public InstanceCopy? Copy(int id) => _copies.GetValueOrDefault(id);

    private static long Now => GameClock.TickCount64;

    /// <summary>Opens a copy (instances, arena matches, colonies).</summary>
    public InstanceCopy Open(InstanceDefinition definition, string owner, bool managed = false)
    {
        var copy = new InstanceCopy { Id = ++_next, Definition = definition, Owner = owner, OpenedAt = Now, EmptySince = Now, Managed = managed };
        _copies[copy.Id] = copy;
        Log.Info("Instance", $"copy {copy.Id} of {definition.Name} opened for {owner}");
        return copy;
    }

    /// <summary>Closes a copy: players inside go to the definition's entry, its monsters are forgotten.</summary>
    public void Close(InstanceCopy copy, string message)
    {
        if (!_copies.Remove(copy.Id)) return;
        foreach (ClientSession session in _context.World.Sessions.Where(s => s.Copy == copy.Id && s.InWorld).ToList())
        {
            session.SystemMessage(message, SystemMessageKind.System);
            session.ForceLand = false;
            session.Travel(copy.Definition.Entry);
        }
        _context.World.ForgetCopy(copy.Id);
        Log.Info("Instance", $"copy {copy.Id} of {copy.Definition.Name} closed");
    }

    /// <summary>
    /// A player who leaves the team, is removed from it or is left alone when it breaks up, while inside a team copy, is put
    /// out at the instance's way in: in 0.70 leaving the team was the quickest way out of a cleared instance (Soldier96
    /// 2026-12-18 INST-03, from memory [medium]). Arena matches and colonies (managed copies) keep their own rules.
    /// </summary>
    public void LeftTeam(ClientSession session)
    {
        if (!session.InWorld || Copy(session.Copy) is not { Managed: false, Visit: false } copy) return;
        string name = copy.Definition.Name;
        session.SystemMessage(HasArticle(name) ? $"You are no longer in a team: you leave {name}." : $"You are no longer in a team: you leave the {name}.", SystemMessageKind.System);
        PutOut(session, copy.Definition);
    }

    /// <summary>The land instance copy a player stands in (a floor of an instance copy; not arena matches, colonies or sea
    /// battlefields, which are managed copies), else null.</summary>
    public InstanceCopy? LandCopyOf(ClientSession session)
        => session.InWorld && !session.AtSea && Copy(session.Copy) is { Managed: false } copy && copy.Definition.Has(session.Scene) ? copy : null;

    /// <summary>
    /// The Leave button in a land instance (rc10 owner request, like the sea battlefield's): back outside at the instance's
    /// portal from any floor, which leaves the copy (the team's copy stays open for the others). False outside a copy.
    /// </summary>
    public bool Leave(ClientSession session)
    {
        if (LandCopyOf(session) is not { } copy) return false;
        Log.Info("Instance", $"{session.Name} leaves copy {copy.Id} of {copy.Definition.Name} (Leave button)");
        string name = copy.Definition.Name;
        session.SystemMessage(HasArticle(name) ? $"You leave {name}." : $"You leave the {name}.", SystemMessageKind.System);
        PutOut(session, copy.Definition);
        return true;
    }

    private void PutOut(ClientSession session, InstanceDefinition definition)
    {
        session.ForceLand = false;
        if (ExitOf(definition) is { } at) session.Travel(definition.Entry, at);
        else session.Travel(definition.Entry);
    }

    /// <summary>Where a player put out of an instance stands: beside its portal in the entry scene, else where the first
    /// floor's way out arrives; null = the entry scene's spawn.</summary>
    private System.Numerics.Vector3? ExitOf(InstanceDefinition definition)
    {
        SceneLinkData links = SceneLinks.Load(_context.Settings);
        SceneLink? portal = links.Links.FirstOrDefault(l => l.Scene == definition.Entry && l.Instance.Equals(definition.Key, StringComparison.OrdinalIgnoreCase));
        if (portal != null) return new System.Numerics.Vector3(portal.X, portal.Y, portal.Z);
        SceneLink? back = definition.Floors.Count == 0 ? null
            : links.Links.FirstOrDefault(l => l.Scene == definition.Floors[0] && l.TargetScene == definition.Entry);
        return back == null ? null : new System.Numerics.Vector3(back.TargetX, back.TargetY, back.TargetZ);
    }

    /// <summary>
    /// The members of a player's team who share the dungeon with him: on his floor of the copy, and there for at least half as long as
    /// the longest of them. Whoever is fetched for the last blow is no companion.
    /// </summary>
    public List<ClientSession> Companions(ClientSession session, InstanceCopy copy)
    {
        List<ClientSession> here = (session.Team?.Members ?? [session]).Where(m => m.InWorld && m.Copy == copy.Id && m.Scene == session.Scene).ToList();
        int longest = here.Count == 0 ? 0 : here.Max(m => copy.Present.GetValueOrDefault(m.Name));
        return here.Where(m => copy.Present.GetValueOrDefault(m.Name) * 2 >= longest).ToList();
    }

    public int Inside(InstanceCopy copy) => _context.World.Sessions.Count(s => s.Copy == copy.Id && s.InWorld);

    private static string OwnerOf(ClientSession session) => session.Team?.Leader.Name ?? session.Name;

    public const int Vault = 1601025;
    // 0.70 names the Pirate's Base Camp (CJ602004) but has no corresponding playable scene.
    // Reuse the cave geometry in an independent instance with its own lifetime, entry and enemies.
    private readonly InstanceDefinition _lair = new()
    {
        Key = "pirate-lair", Name = "Pirate Lair", Skill = "SKILL_HAND", MinLevel = 98,
        TeamMax = 5, Entry = 1601002, Floors = [Vault]
    };

    public bool IsLair(int copy) => Copy(copy)?.Definition == _lair;

    public bool AdmitLair(ClientSession session)
        => session.Scene == _lair.Entry && Data.Of(Vault)?.Key == "hurricane" && Admit(session, Vault, _lair);

    /// <summary>
    /// Checks a link into an instance floor. Coming from outside: level, map item (consumed), team size and daily entries,
    /// then the team's live copy or a new one. Moving between floors of the own copy: the floor key. Returns false (with the
    /// reason told to the player) when refused.
    /// </summary>
    public bool Admit(ClientSession session, int target, string portal = "")
    {
        var definition = target == Vault && session.IsBot && session.Team?.Leader is { } captain
            && captain.Scene == Vault && IsLair(captain.Copy) ? _lair : Data.Of(target);
        if (definition is { SharedFloors: true } && !InCopyOf(session, definition, portal)) return true;
        return Admit(session, target, definition);
    }

    /// <summary>A way into a floor that is also an open-world scene leads into the team copy only through the instance's
    /// portal, from inside the copy (floor to floor) or after the team leader (a playerbot following him in).</summary>
    private bool InCopyOf(ClientSession session, InstanceDefinition definition, string portal)
    {
        if (portal.Equals(definition.Key, StringComparison.OrdinalIgnoreCase)) return true;
        if (Copy(session.Copy)?.Definition == definition) return true;
        return session.Team?.Leader is { } leader && leader != session && Copy(leader.Copy)?.Definition == definition
            && Copy(leader.Copy)!.Owner == OwnerOf(session);
    }

    private bool Admit(ClientSession session, int target, InstanceDefinition? definition)
    {
        if (definition == null) return true;
        InstanceCopy? current = Copy(session.Copy);
        string owner = OwnerOf(session);
        InstanceCopy? party = current is { Visit: false } && current.Definition == definition ? current
            : _copies.Values.FirstOrDefault(c => c.Definition == definition && !c.Managed && !c.Visit && c.Owner == owner);
        int floor = definition.Floors.IndexOf(target);
        int level = definition.Skill.Length > 0 ? session.SkillLevel(definition.Skill) : session.ProfessionLevel;
        // A quest on the first floor lets its captain into a copy of his own with nothing but the quest's monsters in it. Who could pay the
        // usual way in goes by the usual rule.
        bool low = level < definition.MinLevel;
        int quest = floor == 0 ? definition.FreeFor.Find(session.QuestActive) : 0;
        if (quest != 0 && (party == null || (party != current && low))
            && (low || (definition.EntryItem.Length > 0 && session.OwnedAnywhereOf(definition.EntryItem) <= 0)))
        {
            InstanceCopy? visit = _copies.Values.FirstOrDefault(c => c.Definition == definition && c.Quest == quest && c.Owner == session.Name);
            if (visit == null)
            {
                visit = new InstanceCopy { Id = ++_next, Definition = definition, Owner = session.Name, OpenedAt = Now, EmptySince = Now, Quest = quest };
                _copies[visit.Id] = visit;
                Log.Info("Instance", $"copy {visit.Id} of {definition.Name} opened for {session.Name}, quest {quest}");
            }
            _pending[session] = visit.Id;
            if (visit == current) return true;
            Welcome(session, visit);
            session.SystemMessage(VisitText, SystemMessageKind.System);
            return true;
        }
        if (party == null || party != current)
        {
            // Coming in from outside: the instance's own entry rules.
            string what = definition.Skill.Length > 0 ? SkillLabel(definition.Skill) : "profession";
            if (definition.MinLevel > 0 && level < definition.MinLevel)
                return Refuse(session, $"The {definition.Name} needs {what} level {definition.MinLevel} (you have {level}).");
            if (definition.MaxLevel > 0 && level > definition.MaxLevel)
                return Refuse(session, $"The {definition.Name} is for {what} levels up to {definition.MaxLevel}.");
            if (definition.TeamRequired && (session.Team is not { } party1 || party1.Members.Count < 2))
                return Refuse(session, $"The {definition.Name} can only be entered by a team. Make a team first.");
            if (definition.TeamMax > 0 && session.Team is { } team && team.Members.Count > definition.TeamMax)
                return Refuse(session, $"At most {definition.TeamMax} players may enter the {definition.Name} together.");
        }
        // Retreat within this copy must still work after a boss reset
        // or loss of the forward key. Entry from outside and advances stay gated.
        if (current?.Definition == definition && definition.Floors.IndexOf(session.Scene) > floor)
        {
            _pending[session] = current.Id;
            return true;
        }
        if (floor > 0)
        {
            // Deeper floors: the party's copy must be open and the floor before must have lost its boss.
            if (party == null) return Refuse(session, $"You can only enter the {definition.Name} on its first floor.");
            int before = definition.Floors[floor - 1];
            // The Giant Ship has two bosses. Killing only the higher-HP one cannot open the vault.
            if (target == Vault && definition.Key == "hurricane")
                foreach (var guard in _context.Data.Monsters.InScene(before).Where(m =>
                    m.Boss is "hurricane-5f" or "hurricane-5f-catalina"))
                    if (!_context.World.Monster(guard, party.Id).Dead)
                        return Refuse(session, $"The way on is barred: defeat {guard.Name} first.");
            MonsterDefinition? boss = BossOf(before);
            // The Mayan King waits in his tomb (dormant) until the 3F prisoner rescue is over: the way stays barred until then.
            bool waiting = boss != null && boss.SummonedBy == World.RescueSummonKey && _context.World.Rescue(party.Id) is not { Done: true };
            if (boss != null && (waiting || !_context.World.Monster(boss, party.Id).Dead))
                return Refuse(session, $"The way on is barred: defeat the {boss.Name} first.");
            if (definition.FloorKeys.TryGetValue(target, out string? key) && session.OwnedAnywhereOf(key) <= 0 &&
                !(session.IsBot && session.Team?.Leader is { IsBot: false } captain && captain.Copy == party.Id
                    && captain.Scene == target && captain.OwnedAnywhereOf(key) > 0))
                return Refuse(session, $"The way is locked: you need the {_context.Data.NameOf(key)}.");
            _pending[session] = party.Id;
            if (party != current) Welcome(session, party);
            return true;
        }
        if (party == null)
        {
            if (definition.DailyEntries > 0 && session.InstanceEntriesToday(definition.Key) >= definition.DailyEntries)
                return Refuse(session, $"You have opened the {definition.Name} {definition.DailyEntries} time(s) today. Come back tomorrow.");
            if (definition.EntryItem.Length > 0 && session.OwnedAnywhereOf(definition.EntryItem) <= 0)
                return Refuse(session, $"You need the {_context.Data.NameOf(definition.EntryItem)} to enter the {definition.Name}.");
            party = Open(definition, owner);
            if (definition.EntryItem.Length > 0 && definition.ConsumeEntryItem)
            {
                session.TakeOwnedAnywhere(definition.EntryItem, 1);
                session.SystemMessage($"The {_context.Data.NameOf(definition.EntryItem)} is used up.");
            }
            session.CountInstanceEntry(definition.Key);
        }
        _pending[session] = party.Id;
        if (party != current) Welcome(session, party);
        return true;
    }

    /// <summary>A copy opened free for a quest holds the quest's monsters and no others: else an open quest would be a free run of the first
    /// floor again and again, and deadly for a captain of its level.</summary>
    public bool Absent(MonsterDefinition monster, int copy)
        => Copy(copy) is { Visit: true } visit && !(QuestBook.For(_context.Settings).Find(visit.Quest) is { } quest && QuestNames.Matches(quest.TargetName, monster.Name));

    /// <summary>Said to a captain who is let in for his quest alone.</summary>
    public const string VisitText = "This part of the forest is quiet. The way deeper is closed.";

    /// <summary>Rooms of our own bring their article along ("The Two Sisters"): no second one before it.</summary>
    public static bool HasArticle(string name) => name.StartsWith("The ", StringComparison.Ordinal);

    public static string EnterText(string name) => HasArticle(name) ? $"You enter {name}." : $"You enter the {name}.";

    private void Welcome(ClientSession session, InstanceCopy copy)
    {
        if (copy.Definition.LifetimeMinutes <= 0)
        {
            session.SystemMessage(EnterText(copy.Definition.Name), SystemMessageKind.Prompt);
            return;
        }
        long left = copy.Definition.LifetimeMinutes * 60000L - (Now - copy.OpenedAt);
        session.SystemMessage($"You enter the {copy.Definition.Name} (copy {copy.Id} of {copy.Owner}'s party; it closes in {Math.Max(1, left / 60000)} minutes).", SystemMessageKind.Prompt);
    }

    /// <summary>The boss of a floor: its strongest monster (most hit points) [server].</summary>
    public MonsterDefinition? BossOf(int scene) => BossOf(_context.Data, scene);

    /// <summary>The leader of the last floor that has one (Hurricane Island ends in an empty room).</summary>
    public MonsterDefinition? LastLeader(InstanceDefinition definition) => definition.Floors.AsEnumerable().Reverse().Select(BossOf).FirstOrDefault(boss => boss != null);

    public static MonsterDefinition? BossOf(GameData data, int scene)
        => scene == Vault ? null : data.Monsters.InScene(scene).Where(m => m.Bounty == null && m.Boss != World.ExecutionerMarker
                && (m.SummonedBy.Length == 0 || m.SummonedBy == World.RescueSummonKey))
            .OrderByDescending(m => m.Boss.Length > 0).ThenByDescending(m => m.Hp).ThenBy(m => m.Id).FirstOrDefault();

    private static string SkillLabel(string skill) => skill switch
    {
        "SKILL_HAND" => "Bare-handed Fighting",
        _ => skill.Replace("SKILL_", "").ToLowerInvariant(),
    };

    private static bool Refuse(ClientSession session, string text)
    {
        session.SystemMessage(text, SystemMessageKind.Prompt);
        return false;
    }

    /// <summary>The copy a player is in after entering a scene: the admitted one, the current one for another floor of the same
    /// instance, a personal copy for other ways in (GM /go), 0 outside instances.</summary>
    public int CopyFor(ClientSession session, int scene)
    {
        if (_pending.Remove(session, out int pending) && _copies.TryGetValue(pending, out InstanceCopy? admitted)
            && (admitted.Definition.Has(scene) || admitted.Managed)) return Touch(admitted);
        if (Copy(session.Copy) is { } current && (current.Definition.Has(scene) || (current.Managed && current.Definition.Floors.Contains(scene))))
            return Touch(current);
        InstanceDefinition? definition = Data.Of(scene);
        if (definition == null || definition.SharedFloors) return 0;
        string owner = OwnerOf(session);
        InstanceCopy copy = _copies.Values.FirstOrDefault(c => c.Definition == definition && !c.Managed && !c.Visit && c.Owner == owner) ?? Open(definition, owner);
        return Touch(copy);
    }

    /// <summary>Puts a player into a managed copy (arena match, colony) with the next scene entry.</summary>
    public void Send(ClientSession session, InstanceCopy copy) => _pending[session] = copy.Id;

    private static int Touch(InstanceCopy copy)
    {
        copy.EmptySince = 0;
        return copy.Id;
    }

    /// <summary>Where a character saved inside an instance floor comes back into the world: at the instance's portal, as by the
    /// Leave button (null place: the entry scene's own arrival).</summary>
    public (int Scene, System.Numerics.Vector3? At)? LoginPlace(int scene)
        => Data.Of(scene) is { SharedFloors: false } definition ? (definition.Entry, ExitOf(definition)) : null;

    public void Tick()
    {
        long now = Now;
        foreach (InstanceCopy copy in _copies.Values.Where(c => !c.Managed).ToList())
        {
            InstanceDefinition definition = copy.Definition;
            int inside = Inside(copy);
            // a copy a deck fight will come back to stays open (BoardingDirectory.HoldsParent)
            if (inside == 0 && BoardingDirectory.Of(_context).HoldsParent(copy.Id))
            {
                copy.EmptySince = 0;
                continue;
            }
            if (inside == 0)
            {
                if (copy.EmptySince == 0) copy.EmptySince = now;
                if (now - copy.EmptySince >= definition.EmptyMinutes * 60000L) Close(copy, "");
                continue;
            }
            copy.EmptySince = 0;
            foreach (ClientSession session in _context.World.Sessions.Where(s => s.Copy == copy.Id && s.InWorld))
                copy.Present[session.Name] = copy.Present.GetValueOrDefault(session.Name) + 1;
            long lifetime = definition.LifetimeMinutes * 60000L;
            if (lifetime <= 0) continue;
            if (!copy.Warned && now - copy.OpenedAt >= lifetime - 5 * 60000L)
            {
                copy.Warned = true;
                foreach (ClientSession session in _context.World.Sessions.Where(s => s.Copy == copy.Id && s.InWorld))
                    session.SystemMessage($"The {definition.Name} closes in 5 minutes.", SystemMessageKind.System);
            }
            if (now - copy.OpenedAt >= lifetime) Close(copy, $"Time is up: you leave the {definition.Name}.");
        }
        foreach (ClientSession gone in _pending.Keys.Where(s => !s.InWorld).ToList()) _pending.Remove(gone);
        // once a second: the Leave button of every player in a land instance copy (shown, greyed in combat, hidden outside)
        foreach (ClientSession session in _context.World.Sessions.ToList()) session.RefreshInstanceLeave();
    }

    /// <summary>Test/GM helper: ages a copy (minutes since it opened).</summary>
    public void Age(InstanceCopy copy, int minutes)
    {
        copy.OpenedAt -= minutes * 60000L;
        if (copy.EmptySince != 0) copy.EmptySince -= minutes * 60000L;
    }

    /// <summary>Resets the copy of the player's party when nobody is inside (text command "Instance reset").</summary>
    public string Reset(ClientSession session)
    {
        string owner = OwnerOf(session);
        List<InstanceCopy> own = _copies.Values.Where(c => !c.Managed && c.Owner == owner).ToList();
        if (own.Count == 0) return "Your party has no open instance.";
        foreach (InstanceCopy copy in own)
        {
            string name = copy.Definition.Name;
            if (Inside(copy) > 0) return HasArticle(name) ? $"Someone is still inside {name}: it cannot be reset now." : $"Someone is still inside the {name}: it cannot be reset now.";
            Close(copy, "");
        }
        return "Your party's instances are reset.";
    }
}
