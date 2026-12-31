using OpenVCO.Formats.Navigation;
using VoyageCentury.Core.Data;
using VoyageCentury.Core.Logging;
using VoyageCentury.Core.Persistence;
using VoyageCentury.Core.Protocol.Packets;

namespace VoyageCentury.Core.Sessions;

/// <summary>An ambush announced to a captain, waiting for his answer to the pirates' demand (bribe or fight).</summary>
public sealed class PendingEncounter
{
    public required ClientSession Session { get; init; }
    public required string Prefix { get; init; }
    public required string Group { get; init; }
    public int Rank { get; init; }
    public string Kind { get; init; } = "Raiding";
    /// <summary>Ship kinds one by one (GM "/encounter armed raiding"); empty = every ship is <see cref="Kind"/>.</summary>
    public IReadOnlyList<string> Kinds { get; init; } = [];
    public int Count { get; init; } = 1;
    public bool Navy { get; init; }
    /// <summary>A ship an open task asks for, sighted at a distance: no demand; she fights only when the captain gives chase, and
    /// no answer lets her go.</summary>
    public bool Quarry { get; init; }
    /// <summary>The rank whose name and look a <see cref="Quarry"/> shows, the one the task asks for; <see cref="Rank"/> is how strong
    /// she is. 0 = the same.</summary>
    public int NamedRank { get; init; }
    public int Bribe { get; init; }
    public long Deadline { get; init; }
    /// <summary>Scene and place where the pirates were sighted (a scene change or a run of EscapeDistance ends the demand).</summary>
    public int Scene { get; init; }
    public float X { get; init; }
    public float Z { get; init; }
    /// <summary>The captain's last-attacked mark when the demand was made: a later attack means battle is joined.</summary>
    public long AttackedMark { get; init; }
}

/// <summary>
/// Random encounters (docs/sea-combat.md). While a captain sails the high seas or an offshore scene, every 100 units roll
/// a chance scaled by the battlefield region's danger and by cargo (2007 task texts: pirates come for trade goods). The
/// pirates' rank follows the average level of the goods aboard (IGG support FAQ), clamped to the region's ranks; without
/// cargo it follows the captain's Sea Battle level; it is never above his ship's level. One raider attacks at a time. A ship
/// an open task asks for that would not attack him is sighted instead and waits for his word (QuestShipFor). Pirates far
/// below the captain turn away (threaten); otherwise they demand a bribe (IGG Newbie FAQ: bribe or fight). A fight on the high seas moves to the offshore scene of the nearest port
/// ("it will turn into the scene in offing"); in an offshore scene the pirates close in where the captain is. Wanted
/// captains meet navy patrol warships instead.
/// </summary>
public sealed partial class SeaWorld
{
    public const string PirateAnswerCommand = "PirateAnswer";
    private const int FirstTransientId = 960_000;
    private const int LastTransientId = 989_999;
    /// <summary>Navy patrols hunting a wanted captain come 1-3 strong from this rank on (the pirates' own number is
    /// EncounterRules.GroupsFromRank).</summary>
    private const int NavyGroupsFromRank = 3;

    private readonly Dictionary<ClientSession, (int Scene, float X, float Z)> _lastSeen = [];
    private readonly Dictionary<ClientSession, double> _travelled = [];
    private readonly Dictionary<ClientSession, long> _encounterQuiet = [];
    private readonly Dictionary<ClientSession, long> _quarryQuiet = [];
    /// <summary>How long a captain has looked for a task's ship in her waters, and when he was last seen under way there.</summary>
    private readonly Dictionary<ClientSession, (long Searched, long At)> _quarrySearch = [];
    private readonly Dictionary<ClientSession, PendingEncounter> _pending = [];
    private int _nextTransientId = FirstTransientId;

    /// <summary>Encounters that happened (diagnostics and tests).</summary>
    public int EncounterCount { get; private set; }

    public PendingEncounter? PendingFor(ClientSession session) => _pending.GetValueOrDefault(session);

    public IEnumerable<SeaNpcState> EncounterShipsOf(ClientSession session)
        => _ships.Values.Where(ship => ship.Owner == session && !ship.Dead && !ship.Gone);

    private bool EncountersOn => _context.Settings.SeaCombat.Encounters && Combat.Encounters.Enabled;

    /// <summary>Scenes where encounters happen: the high seas and (optionally) offshore scenes; never sea instances.</summary>
    public bool EncounterScene(int scene)
    {
        if (Combat.Encounters.OceanScenes.Contains(scene)) return true;
        if (!Combat.Encounters.InOffshoreScenes || scene % 1000 != 3 || scene / 1000 == 1000 || scene / 100000 == 19) return false;
        return !Combat.Instances.Any(instance => instance.Scene == scene) || !_context.Settings.SeaCombat.Instances;
    }

    private void TickEncounters(List<ClientSession> sailors, long now)
    {
        foreach (ClientSession gone in _lastSeen.Keys.Where(session => !sailors.Contains(session)).ToList())
        {
            _lastSeen.Remove(gone);
            _travelled.Remove(gone);
            _quarrySearch.Remove(gone);
        }
        foreach ((ClientSession held, (string line, long due)) in _closeAfterLoad.ToList())
        {
            if (!held.InWorld) _closeAfterLoad.Remove(held);
            else if (now >= due) OnSceneLoaded(held);
        }
        foreach (PendingEncounter pending in _pending.Values.ToList())
        {
            ClientSession captain = pending.Session;
            if (!captain.InWorld) _pending.Remove(captain);
            else if (!captain.AtSea || captain.Scene != pending.Scene || captain.SeaSunk)
                Withdraw(pending, "SceneChange", pending.Quarry ? "You lose sight of the ship you are looking for." : "The pirates lose sight of you.");
            else if (pending.Quarry && (now >= pending.Deadline || captain.AttackedAt != pending.AttackedMark
                || (captain.Mover != null && Distance(pending.X, pending.Z, captain.Mover.Now().X, captain.Mover.Now().Z) > Combat.Encounters.SlipDistance)))
                Withdraw(pending, "Quarry", "The ship you are looking for sails out of sight.");
            else if (captain.AttackedAt != pending.AttackedMark)
            {
                // Shots were exchanged before an answer came: the demand is off and the pirates join the battle.
                captain.SystemMessage("Battle is joined before you answer: the pirates attack!", SystemMessageKind.System);
                captain.SeaEvent(0, "Fight", pending.Rank, pending.Count);
                StartFight(pending, now, "Battle is joined: the pirates attack!");
            }
            else if (captain.Mover != null && Distance(pending.X, pending.Z, captain.Mover.Now().X, captain.Mover.Now().Z) > Combat.Encounters.SlipDistance)
                Withdraw(pending, "Fled", "You slip away before the pirates close in.");
            else if (now >= pending.Deadline)
            {
                captain.SystemMessage("You give no answer: the pirates attack!", SystemMessageKind.System);
                captain.SeaEvent(0, "Fight", pending.Rank, pending.Count);
                StartFight(pending, now, "You gave no answer: the pirates attack!");
            }
        }
        if (!EncountersOn) return;
        EncounterRules rules = Combat.Encounters;
        foreach (ClientSession session in sailors)
        {
            if (session.Mover == null || !EncounterScene(session.Scene))
            {
                _lastSeen.Remove(session);
                continue;
            }
            (float x, float z) = session.Mover.Now();
            if (_lastSeen.TryGetValue(session, out var last) && last.Scene == session.Scene)
            {
                float moved = Distance(last.X, last.Z, x, z);
                // A teleport or a scene change is not sailing.
                if (moved < 120f) _travelled[session] = _travelled.GetValueOrDefault(session) + moved;
            }
            _lastSeen[session] = (session.Scene, x, z);
            while (_travelled.GetValueOrDefault(session) >= 100.0)
            {
                _travelled[session] -= 100.0;
                if (RollEncounter(session, now) || RollQuestShip(session, now)) break;
            }
        }
    }

    /// <summary>Chance (percent per 100 units) of an encounter for this captain where he is now.</summary>
    public double EncounterChance(ClientSession session)
    {
        EncounterRules rules = Combat.Encounters;
        SeaRegion? region = RegionAt(session);
        double danger = (region?.DangerPercent ?? rules.OpenSeaDangerPercent) / 100.0;
        double cargo = CargoLevel(session) > 0 ? 1.0 : Math.Clamp(rules.WithoutCargoPercent, 0, 100) / 100.0;
        return rules.ChancePercentPer100Units * danger * cargo;
    }

    private bool RollEncounter(ClientSession session, long now)
    {
        if (!MayAmbush(session, now)) return false;
        if (Random.NextDouble() * 100.0 >= EncounterChance(session)) return false;
        BeginEncounter(session, now);
        return true;
    }

    /// <summary>A sighting of a ship an open task asks for, rolled beside the ordinary encounters: the same chance with a full
    /// and an empty hold, with a quiet time of its own, so an open task neither adds attacks nor wards them off.</summary>
    private bool RollQuestShip(ClientSession session, long now)
    {
        if (!MaySight(session) || (_quarryQuiet.TryGetValue(session, out long quiet) && now < quiet)) return false;
        EncounterRules rules = Combat.Encounters;
        double chance = rules.QuestShipChancePercentPer100Units * (RegionAt(session)?.DangerPercent ?? 0) / 100.0;
        if (Random.NextDouble() * 100.0 >= chance && !(chance > 0 && SearchedEnough(session, now))) return false;
        return SightQuestShip(session, now) != null;
    }

    /// <summary>Adds the last 100 units to his search; true once it has lasted QuestShipSureSeconds. A rest at anchor counts for two minutes at most.</summary>
    private bool SearchedEnough(ClientSession session, long now)
    {
        int sure = Combat.Encounters.QuestShipSureSeconds;
        if (sure <= 0 || QuestShipFor(session) == null) { _quarrySearch.Remove(session); return false; }
        (long searched, long at) = _quarrySearch.GetValueOrDefault(session, (0, now));
        searched += Math.Clamp(now - at, 0, 120_000);
        _quarrySearch[session] = (searched, now);
        return searched >= sure * 1000L;
    }

    private bool MaySight(ClientSession session)
        => !session.SeaSunk && session.EscortCaptain == null && !_pending.ContainsKey(session) && !EncounterShipsOf(session).Any();

    /// <summary>
    /// The pirate ship an unfinished task of this captain asks for that the waters he is in hold, but that would not attack
    /// him: above his ship's level, of a kind that attacks nobody (smugglers), or too weak to dare. Null when no task asks for
    /// one, or when the ships that do attack him here count for it anyway. Read from the open tasks, so tasks taken before the
    /// rank limit are served too.
    /// </summary>
    public (int Rank, string Kind)? QuestShipFor(ClientSession session)
    {
        if (RegionAt(session) is not { } region) return null;
        List<string> wanted = session.OpenShipTargets().ToList();
        if (wanted.Count == 0) return null;
        EncounterRules rules = Combat.Encounters;
        string Name(int rank, string kind) => $"{region.ShipPrefix} {Combat.RankOf(rank).Name} {kind} Ship";
        if (!(rules.WantedMeetNavy && session.IsPirate))
        {
            int usual = EncounterRank(session, region, false);
            if (!TradeRules.TurnsAway(rules, session.SkillLevel("SKILL_SEABATTLE"), Combat.RankOf(usual).Level))
                // a company's task has no goods along, and raiders seldom trouble an empty hold: its ship is sighted all the same
                wanted.RemoveAll(w => !session.CompanyShip(w) && rules.EncounterKinds.Any(kind => QuestNames.Matches(w, Name(usual, kind))));
        }
        var ships = new List<(int Rank, string Kind)>();
        for (int rank = region.MinRank; rank <= region.MaxRank; rank++)
            foreach (string kind in rules.QuestShipKinds)
                if (wanted.Any(w => QuestNames.Matches(w, Name(rank, kind)))) ships.Add((rank, kind));
        return ships.Count == 0 ? null : ships[Random.Next(ships.Count)];
    }

    /// <summary>Sights the task's ship now (the dice already said yes, or a test asked for one) and asks the captain whether he
    /// gives chase.</summary>
    public PendingEncounter? SightQuestShip(ClientSession session, long now = 0)
    {
        if (now == 0) now = Now;
        if (!MaySight(session) || QuestShipFor(session) is not { } ship) return null;
        EncounterRules rules = Combat.Encounters;
        string prefix = RegionAt(session)!.ShipPrefix;
        string name = $"the {prefix} {Combat.RankOf(ship.Rank).Name} {ship.Kind} Ship";
        // the name the task counts, the strength (and with it experience and loot) of a pirate his ship can meet
        int strength = TradeRules.QuestShipRank(rules, ship.Rank, session.ShipTier);
        // a company sends traders and scholars too: she fights as her captain can, whatever flag she flies
        if (session.OpenShipTargets().Any(w => session.CompanyShip(w) && QuestNames.Matches(w, name)))
        {
            int able = (session.SkillLevel("SKILL_SEABATTLE") + session.SkillLevel("SKILL_NAVIGATE")) / 2;
            while (strength > 1 && Combat.RankOf(strength).Level > able) strength--;
        }
        _quarryQuiet[session] = now + rules.CooldownSeconds * 1000L;
        _quarrySearch.Remove(session);
        var pending = new PendingEncounter
        {
            Session = session, Prefix = prefix, Group = name, Rank = strength, NamedRank = ship.Rank, Kind = ship.Kind, Quarry = true,
            Deadline = now + Math.Max(1, rules.AnswerSeconds) * 1000L, Scene = session.Scene,
            X = session.Mover?.Now().X ?? 0f, Z = session.Mover?.Now().Z ?? 0f, AttackedMark = session.AttackedAt,
        };
        _pending[session] = pending;
        Log.Info("Sea", $"quest ship: {session.Name} sights {name} (strength of rank {strength}) in scene {session.Scene}");
        session.SystemMessage($"A sail for your task: {name} is in sight. She keeps her distance.", SystemMessageKind.Prompt);
        session.SeaEvent(0, "Quarry", strength, name);
        session.Send(UiPackets.ShowQuestionBox($"{Capital(name)} is in sight, a ship your task asks for. Give chase and fight?",
            PirateAnswerCommand + " 0", PirateAnswerCommand + " 1"), "(a task's ship is in sight)");
        return pending;
    }

    /// <summary>Whether the dice may roll an encounter for this captain now (none pending or afloat, cooldown over, not a
    /// protected newcomer, no Protecting Flag flying).</summary>
    public bool MayAmbush(ClientSession session, long now = 0)
    {
        if (now == 0) now = Now;
        if (session.SeaSunk || session.EscortCaptain != null || _pending.ContainsKey(session) || EncounterShipsOf(session).Any()) return false;
        if (_encounterQuiet.TryGetValue(session, out long quiet) && now < quiet) return false;
        int protectedBelow = Combat.Encounters.ProtectedBelowTotalLevel;
        if (protectedBelow > 0 && session.TotalSkillLevel < protectedBelow) return false;
        // Protecting Flag (SeaProtect): "will not be robbed by NPC pirates"; the navy still hunts wanted captains.
        if ((session.SeaProtected || session.MermaidGuards) && !(Combat.Encounters.WantedMeetNavy && session.IsPirate)) return false;
        return true;
    }

    /// <summary>
    /// Starts an encounter now (the dice already said yes, or a GM/test asked for one). <paramref name="kinds"/> forces the
    /// ship kinds, one ship per entry (GM "/encounter armed raiding": a rammer and a boarder); forced pirates never turn
    /// away from a strong captain.
    /// </summary>
    public PendingEncounter? BeginEncounter(ClientSession session, long now = 0, IReadOnlyList<string>? kinds = null)
    {
        if (now == 0) now = Now;
        EncounterRules rules = Combat.Encounters;
        SeaRegion? region = RegionAt(session);
        bool navy = rules.WantedMeetNavy && session.IsPirate;
        int rank = EncounterRank(session, region, navy);
        bool forced = kinds is { Count: > 0 };
        string kind = navy ? "Armed" : forced ? kinds![0] : PickKind();
        int count = forced ? kinds!.Count : navy ? (rank >= NavyGroupsFromRank ? 1 + Random.Next(0, 3) : 1) : TradeRules.Attackers(rules, rank, Random);
        string prefix = navy ? "" : region?.ShipPrefix ?? Combat.OpenSeaPrefix;
        PirateRank pirate = Combat.RankOf(rank);
        string single = navy ? Combat.NavyShipName : $"{(prefix.Length > 0 ? prefix + " " : "")}{pirate.Name} {kind} Ship";
        string group = navy
            ? (count == 1 ? $"a {Combat.NavyShipName}" : $"{count} navy ships")
            : count switch { 1 => $"the {single}", 2 => $"the {pirate.Name} Pirate Flotilla", _ => $"the {pirate.Name} Pirate Gang" };
        _encounterQuiet[session] = now + rules.CooldownSeconds * 1000L;
        EncounterCount++;
        Log.Info("Sea", $"encounter: {session.Name} meets {group} (rank {rank}, {count} ship(s)) in scene {session.Scene}{(region != null ? " (" + region.Name + ")" : "")}");

        if (!navy && !forced && TradeRules.TurnsAway(rules, session.SkillLevel("SKILL_SEABATTLE"), pirate.Level))
        {
            session.SystemMessage($"Sails on the horizon: {group} sights your colours and turns away.");
            session.SeaEvent(0, "Threatened", rank, count, group);
            return null;
        }
        var pending = new PendingEncounter
        {
            Session = session,
            Prefix = prefix,
            Group = group,
            Rank = rank,
            Kind = kind,
            Kinds = forced ? kinds!.ToList() : [],
            Count = count,
            Navy = navy,
            Bribe = TradeRules.Bribe(rules, pirate.Level, count, session.UniqueSkillLevel("US_NEGOTIATE")),
            Deadline = now + Math.Max(1, rules.AnswerSeconds) * 1000L,
            Scene = session.Scene,
            X = session.Mover?.Now().X ?? 0f,
            Z = session.Mover?.Now().Z ?? 0f,
            AttackedMark = session.AttackedAt,
        };
        if (navy || !rules.BribeEnabled)
        {
            session.SystemMessage(navy ? $"A navy patrol has found you: {group} closes in to arrest a wanted pirate!" : $"Pirates! {Capital(group)} attacks!",
                SystemMessageKind.System);
            session.SeaEvent(0, "Ambush", rank, count, 0, navy, group);
            StartFight(pending, now);
            return pending;
        }
        _pending[session] = pending;
        session.SystemMessage($"Pirates! {Capital(group)} bears down on you.", SystemMessageKind.System);
        session.SeaEvent(0, "Ambush", rank, count, pending.Bribe, navy, group);
        session.Send(UiPackets.ShowQuestionBox($"Pirates! {Capital(group)} demands {pending.Bribe:N0} silver coins to let you sail on. Pay them?",
            PirateAnswerCommand + " 1", PirateAnswerCommand + " 0"), "(pirates demand a bribe)");
        return pending;
    }

    /// <summary>
    /// The captain's answer to the pirates' demand: pay (when he can) or fight. <paramref name="fromBox"/>: the answer came
    /// from the bribe box itself (its yes/no command PirateAnswer), which the client has already closed; any other path
    /// (the /bribe chat command) leaves the box open on the client, so the server resolves it (<see cref="CloseBribeBox"/>).
    /// </summary>
    public void AnswerEncounter(ClientSession session, bool pay, bool fromBox = true)
    {
        if (!_pending.TryGetValue(session, out PendingEncounter? pending))
        {
            if (!fromBox) session.SystemMessage("No pirates are demanding anything from you.");
            return;
        }
        if (pending.Quarry)
        {
            if (pay)
            {
                Withdraw(pending, "Quarry", "You let her sail on.", box: !fromBox);
                return;
            }
            session.SystemMessage("You give chase: she turns to fight!", SystemMessageKind.System);
            session.SeaEvent(0, "Fight", pending.Rank, pending.Count);
            StartFight(pending, Now, fromBox ? null : "You give chase: she turns to fight!");
            return;
        }
        if (pay && session.Money >= pending.Bribe)
        {
            _pending.Remove(session);
            session.SetMoney(session.Money - pending.Bribe);
            session.SystemMessage($"You pay {pending.Bribe:N0} silver coins. The pirates take the money and sail off.");
            session.SeaEvent(0, "Bribed", pending.Bribe);
            if (!fromBox) CloseBribeBox(session, "Paid", $"You paid {pending.Bribe:N0} silver coins. The pirates sail off.");
            Log.Info("Sea", $"{session.Name} bribes {pending.Group} with {pending.Bribe}");
            return;
        }
        session.SystemMessage(pay ? "You cannot pay that much: the pirates attack!" : "You refuse to pay: the pirates attack!", SystemMessageKind.System);
        session.SeaEvent(0, "Fight", pending.Rank, pending.Count);
        StartFight(pending, Now, fromBox ? null : pay ? "You cannot pay that much: the pirates attack!" : "You refused to pay: the pirates attack!");
    }

    /// <summary>The captain opened fire (or was fired on) while the pirates waited for an answer: battle is joined.</summary>
    public void OnCaptainEngages(ClientSession session)
    {
        if (!_pending.TryGetValue(session, out PendingEncounter? pending) || pending.Quarry) return;
        session.SystemMessage("You open fire: the pirates attack!", SystemMessageKind.System);
        session.SeaEvent(0, "Fight", pending.Rank, pending.Count);
        StartFight(pending, Now, "You opened fire: the pirates attack!");
    }

    /// <summary>The demand lapses without a fight (scene change, the captain got away).</summary>
    private void Withdraw(PendingEncounter pending, string reason, string line, bool afterLoad = false, bool box = true)
    {
        _pending.Remove(pending.Session);
        pending.Session.SystemMessage(line);
        if (box) CloseBribeBox(pending.Session, reason, line, afterLoad);
        Log.Info("Sea", $"{pending.Session.Name}: {pending.Group} demand ends ({reason})");
    }

    private readonly Dictionary<ClientSession, (string Line, long Due)> _closeAfterLoad = [];

    /// <summary>
    /// Resolves the bribe box on the client when the demand ended any other way than through its own buttons. The 0.70
    /// client has no command that hides its message box, but its one dlgMessageBox window takes MBox, QBox and ShowQBox
    /// alike and every new box resets it (UILogic_Main: the three verbs registered on one window, each show path starting
    /// from the same reset) [RE]; so an MBox with the outcome replaces the Yes/No question and leaves an OK box. SeaEvent
    /// BribeClosed &lt;reason&gt; names the outcome for clients that read the sea events (Unity closes its question at once).
    /// After a scene change the box waits for 0x0f SceneLoaded (the client drops everything but EnterScene until then).
    /// </summary>
    public void CloseBribeBox(ClientSession session, string reason, string line, bool afterLoad = false)
    {
        session.SeaEvent(0, "BribeClosed", reason);
        // the 0.70 client reports the load with 0x0f; Unity and the headless client do not after a scene change, so the box
        // also goes out two seconds later at the latest
        if (afterLoad) _closeAfterLoad[session] = (line, Now + 2000);
        else session.Send(UiPackets.MessageBox(line), "(bribe box resolved)");
    }

    /// <summary>The captain is about to enter another scene: a pending demand lapses; its box is resolved once the new scene
    /// has loaded.</summary>
    public void OnSceneChange(ClientSession session, int scene)
    {
        if (_pending.TryGetValue(session, out PendingEncounter? pending) && scene != pending.Scene)
            Withdraw(pending, "SceneChange", pending.Quarry ? "You lose sight of the ship you are looking for." : "The pirates lose sight of you.", afterLoad: true);
    }

    /// <summary>0x0f SceneLoaded: a bribe box resolution held back over a scene change is shown now.</summary>
    public void OnSceneLoaded(ClientSession session)
    {
        if (_closeAfterLoad.Remove(session, out var held)) session.Send(UiPackets.MessageBox(held.Line), "(bribe box resolved)");
        ResendBattlefieldLeave(session);
        session.OnStormLoaded();
    }

    private void StartFight(PendingEncounter pending, long now, string? closeLine = null)
    {
        _pending.Remove(pending.Session);
        if (closeLine != null) CloseBribeBox(pending.Session, "Fight", closeLine);
        ClientSession session = pending.Session;
        if (!session.InWorld || !session.AtSea || session.SeaSunk || session.Mover == null) return;
        if (session.OnOcean && Combat.Encounters.PullIntoOffshore && session.EnterSeaBattle() is { } place)
        {
            string moved = ClientSession.BattleMovedText(place);
            session.SystemMessage($"{char.ToUpperInvariant(moved[0])}{moved[1..]}.", SystemMessageKind.System);
            session.SeaEvent(0, "BattleMoved", session.Scene, place);
        }
        SpawnEncounter(session, pending, now);
    }

    /// <summary>Where a fight's first ship appears, seen from the captain: ahead of him or abeam (within 100 degrees of his
    /// course), never behind his back (Soldier96 2026-12-26).</summary>
    private double StartBearing(ClientSession session)
    {
        double heading = (session.Mover?.HeadingNow() ?? 0) * Math.PI / 1800.0;
        return heading + (Random.NextDouble() * 2 - 1) * (100.0 * Math.PI / 180.0);
    }

    /// <summary>The i-th ship of a group: the first at the start distance, the others fanned out behind it, alternately left and
    /// right, 30 further and about 25 aside each.</summary>
    private (double Angle, float Distance) GroupPlace(double baseAngle, int i)
    {
        float distance = Combat.Encounters.SpawnDistance + i * 30f;
        int side = i % 2 == 1 ? 1 : -1;
        double angle = baseAngle + side * ((i + 1) / 2) * (25.0 / Math.Max(1f, distance));
        return (angle, distance);
    }

    private void SpawnEncounter(ClientSession session, PendingEncounter pending, long now)
    {
        (float x, float z) = session.Mover!.Now();
        double baseAngle = StartBearing(session);
        for (int i = 0; i < Math.Max(1, pending.Count); i++)
        {
            (double angle, float distance) = GroupPlace(baseAngle, i);
            float sx = x + (float)Math.Sin(angle) * distance, sz = z + (float)Math.Cos(angle) * distance;
            (sx, sz) = Afloat(session.Scene, sx, sz);
            SeaNpcDefinition definition = EncounterShip(pending.Navy, pending.Prefix, pending.Rank,
                pending.Kinds.Count > 0 ? pending.Kinds[i % pending.Kinds.Count] : pending.Kind, NextTransientId(), session.Scene, sx, sz,
                pending.Scene, pending.X, pending.Z, pending.NamedRank);
            definition.Ai = "Hunter";
            definition.Transient = true;
            definition.Copy = session.Copy;
            definition.RespawnSeconds = 0;
            definition.AggroRadius = Combat.Encounters.EscapeDistance;
            definition.Heading = (int)(Math.Atan2(x - sx, z - sz) * 1800.0 / Math.PI + 3600) % 3600;
            SeaNpcState ship = Spawn(definition);
            ship.HomeX = sx;
            ship.HomeZ = sz;
            ship.Owner = session;
            ship.Target = session;
            ship.Mode = SeaNpcMode.Chase;
            ship.AggroUntil = now + Data.Rules.AggroSeconds * 1000L;
            ship.NextShotAt = now + 2500;
            session.TellToBoard(definition);
        }
        session.MarkAttacked();
    }

    /// <summary>A ship of an encounter: a pirate of the rank and kind (a navy ship: Armed, white sails) at (x, z), dressed for the
    /// waters where the encounter began (SpawnEncounter, and the handbook's roster SeaWorld.Roster).</summary>
    private SeaNpcDefinition EncounterShip(bool navy, string prefix, int rank, string kind, int id, int scene, float x, float z,
        int metScene, float metX, float metZ, int namedRank = 0)
    {
        SeaNpcDefinition definition = navy
            ? SeaContent.Pirate(Combat, id, scene, "", rank, "Armed", x, z, Combat.NavyShipName)
            : SeaContent.Pirate(Combat, id, scene, prefix, rank, kind, x, z);
        // a quest's pirate sized to the captain keeps the name and looks of the rank the quest names
        int looksLike = namedRank > 0 ? namedRank : definition.Rank;
        if (looksLike != definition.Rank)
        {
            PirateRank named = Combat.RankOf(looksLike);
            definition.Name = $"{(prefix.Length > 0 ? prefix + " " : "")}{named.Name} {definition.Kind} Ship";
            definition.Model = named.Model;
        }
        definition.Navy = navy;
        if (definition.Navy) definition.SailCloth = SeaNpcDefinition.PearlWhiteSailCloth;
        // the looks go by rank: dressed as the rank her name says
        int strength = definition.Rank;
        definition.Rank = looksLike;
        Dress(definition, navy ? SeaShipLooks.Navy : SeaShipLooks.Pirate, prefix, metScene, metX, metZ);
        definition.Rank = strength;
        return definition;
    }

    private int NextTransientId()
    {
        for (int tries = 0; tries <= LastTransientId - FirstTransientId; tries++)
        {
            int id = _nextTransientId++;
            if (_nextTransientId > LastTransientId) _nextTransientId = FirstTransientId;
            if (!_ships.ContainsKey(id)) return id;
        }
        return _nextTransientId;
    }

    /// <summary>An encounter ship is done when its quarry left, sank, outran it, or it waited too long.</summary>
    private bool EncounterShipDone(SeaNpcState ship, long now)
    {
        ClientSession? owner = ship.Owner;
        SeaNpcDefinition definition = ship.Definition;
        if (owner == null || !owner.InWorld || !owner.AtSea || owner.Scene != definition.Scene || owner.SeaSunk)
        {
            Despawn(definition.Id);
            return true;
        }
        (float x, float z) = ship.Position;
        (float ox, float oz) = owner.Mover!.Now();
        if (Distance(x, z, ox, oz) > Combat.Encounters.EscapeDistance)
        {
            // Who got away from whom: a ship that turned tail and ran escaped; otherwise the captain outran it.
            if (ship.Mode == SeaNpcMode.Flee)
            {
                owner.SystemMessage($"The {definition.Name} escapes.");
                owner.SeaEvent(definition.Id, "Escaped");
            }
            else
            {
                owner.SystemMessage($"You have outrun the {definition.Name}.");
                owner.SeaEvent(definition.Id, "Outran");
            }
            Despawn(definition.Id);
            return true;
        }
        if (now - ship.SpawnedAt > Combat.Encounters.DespawnSeconds * 1000L && ship.Hull >= definition.Hull)
        {
            owner.SystemMessage($"The {definition.Name} loses interest and sails off.");
            owner.SeaEvent(definition.Id, "Left");
            Despawn(definition.Id);
            return true;
        }
        return false;
    }

    // ---------------------------------------------------------------- where and how strong

    /// <summary>The battlefield region the captain sails in: on the high seas the region of the nearest anchor port within the
    /// region's radius; in an offshore scene the region of the scene's port (or the nearest within reach).</summary>
    public SeaRegion? RegionAt(ClientSession session)
    {
        if (session.Mover == null) return null;
        List<MarketPort> ports = GameplayData.For(_context.Settings).Ports;
        float x, z;
        int map;
        if (session.OnOcean)
        {
            (x, z) = session.Mover.Now();
            map = session.Scene;
        }
        else
        {
            int group = session.Scene / 1000;
            if (Combat.Regions.FirstOrDefault(r => r.Groups.Contains(group)) is { } island) return island;
            MarketPort? port = GameplayData.For(_context.Settings).PortOf(session.Scene);
            if (port == null) return null;
            SeaRegion? own = Combat.Regions.FirstOrDefault(r => r.Ports.Contains(port.Place, StringComparer.OrdinalIgnoreCase));
            if (own != null) return own;
            (x, z, map) = (port.X, port.Z, port.Map);
        }
        SeaRegion? best = null;
        float bestDistance = float.MaxValue;
        foreach (SeaRegion region in Combat.Regions)
        {
            foreach (MarketPort port in ports.Where(p => p.Map == map && region.Ports.Contains(p.Place, StringComparer.OrdinalIgnoreCase)))
            {
                float distance = Distance(x, z, port.X, port.Z);
                if (distance <= region.Radius && distance < bestDistance) (best, bestDistance) = (region, distance);
            }
        }
        return best;
    }

    /// <summary>Average level of the trade goods aboard (0: no cargo).</summary>
    public static double CargoLevel(ClientSession session)
    {
        long amount = 0, weighted = 0;
        foreach (ItemStack stack in session.Cargo.Values)
        {
            if (!session.TradeGoods(stack.Name)) continue;
            amount += stack.Amount;
            weighted += (long)stack.Amount * Math.Max(1, ItemCatalog.Number(stack.Name, "Level", 1));
        }
        return amount == 0 ? 0 : (double)weighted / amount;
    }

    /// <summary>The rank an encounter would have for this captain where he is now (diagnostics and tests).</summary>
    public int EncounterRankFor(ClientSession session) => EncounterRank(session, RegionAt(session), session.IsPirate && Combat.Encounters.WantedMeetNavy);

    private int EncounterRank(ClientSession session, SeaRegion? region, bool navy)
    {
        if (navy) return Math.Clamp(2 + session.Notoriety, 2, Math.Max(2, Combat.Ranks.Count));
        int min = region?.MinRank ?? 1, max = region?.MaxRank ?? 4;
        double cargo = CargoLevel(session);
        if (cargo > 0) return TradeRules.CapByShip(Combat.Encounters, TradeRules.LadenRank(cargo, min, max), session.ShipTier);
        // No goods aboard: opportunists sized to the captain (his Sea Battle level and his ship), never above the region's top.
        int wanted = Math.Min(1 + session.SkillLevel("SKILL_SEABATTLE") / 12, session.ShipTier + Math.Max(0, Combat.Encounters.NoCargoRankAboveShipTier));
        return TradeRules.CapByShip(Combat.Encounters, Math.Clamp(wanted, 1, Math.Max(1, max)), session.ShipTier);
    }

    private string PickKind()
    {
        List<PirateKind> kinds = Combat.Kinds.Where(k => k.Weight > 0
            && (Combat.Encounters.EncounterKinds.Count == 0 || Combat.Encounters.EncounterKinds.Contains(k.Name, StringComparer.OrdinalIgnoreCase))).ToList();
        if (kinds.Count == 0) return "Raiding";
        int roll = Random.Next(kinds.Sum(k => k.Weight));
        foreach (PirateKind kind in kinds)
        {
            if (roll < kind.Weight) return kind.Name;
            roll -= kind.Weight;
        }
        return kinds[^1].Name;
    }

    private static string Capital(string text) => text.Length == 0 ? text : char.ToUpperInvariant(text[0]) + text[1..];
}
