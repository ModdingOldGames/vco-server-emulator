using System.Numerics;
using System.Runtime.CompilerServices;
using VoyageCentury.Core.Data;
using VoyageCentury.Core.Logging;
using VoyageCentury.Core.Protocol;
using VoyageCentury.Core.Protocol.Packets;

namespace VoyageCentury.Core.Sessions;

/// <summary>How a deck fight ended.</summary>
public enum BoardingOutcome
{
    /// <summary>A captain fell on deck: his ship is taken (Board / CaptainDefeated).</summary>
    CaptainDefeated,
    /// <summary>A side's steering wheel (its hull's points) was smashed: that ship lies crippled (hull 1, sails 0).</summary>
    WheelDestroyed,
    /// <summary>The last grappling hook was cut: both ships are free again, nobody is paid.</summary>
    HooksCut,
    /// <summary>The boarding never started (a ship gone, a captain moved during the haul): nobody went to the deck.</summary>
    Aborted,
    /// <summary>The fight was broken off (logout, disconnect, a captain taken off the deck, time): no prize.</summary>
    Interrupted,
}

/// <summary>Where a captain goes back to: the sea scene, its instance copy (0 = shared) and the spot he left.</summary>
public readonly record struct SeaSpot(int Scene, int Copy, float X, float Z, int Heading);

/// <summary>One side of a deck fight: its captain (a player, or an NPC actor for an NPC ship), sailors, wheel and order.</summary>
public sealed class DeckSide
{
    public int Index { get; init; }
    public ClientSession? Player { get; init; }
    public SeaNpcState? Ship { get; init; }
    public required string ShipName { get; init; }
    public required DeckShipLayout Layout { get; init; }
    /// <summary>The NPC captain on deck (null for a player side: the player is his own captain).</summary>
    public MonsterDefinition? Captain { get; set; }
    public List<MonsterDefinition> Sailors { get; } = [];
    /// <summary>Healthy crew each sailor representative stands for (same order as Sailors).</summary>
    public List<int> Shares { get; } = [];
    /// <summary>SailorAi order of this side: 0 enemy sailors, 1 enemy steering wheel (BBO; was the mast), 2 grappling hooks [client: control order].</summary>
    public int Order { get; set; }
    public int WheelHp { get; set; }
    public int WheelMax { get; set; }
    public int CrewAtStart { get; set; }
    public int AttackPercent { get; set; } = 100;
    public SeaSpot Return { get; init; }
    public bool CaptainDown { get; set; }
    public int OrderChanges { get; set; }
    public int TargetSelections { get; set; }
    public int Attacks { get; set; }
    public int WheelBlows { get; set; }
    public int HookBlows { get; set; }
    public int SailorsDown { get; set; }
    public int Repaired { get; set; }
    public bool IsNpc => Player == null;
}

/// <summary>A boarding: two ships hooked together and fighting on one copy of the deck.</summary>
public sealed class DeckEncounter
{
    public int Id { get; init; }
    public required InstanceCopy Deck { get; init; }
    public DeckSide[] Sides { get; } = new DeckSide[2];
    /// <summary>Points left on each grappling hook (0 = cut).</summary>
    public int[] Hooks { get; set; } = [];
    public int HookMax { get; set; }
    public long StartedAt { get; init; }
    public bool Ended { get; set; }
    public long ExitAt { get; set; }
    public BoardingOutcome? Outcome { get; set; }
    /// <summary>The side that won (-1 = nobody).</summary>
    public int Winner { get; set; } = -1;
    /// <summary>Which side lost its ship (-1 = none) and how.</summary>
    public int Loser { get; set; } = -1;
    public bool Finished { get; set; }
    public string LastState { get; set; } = "";
    /// <summary>The crew panel last sent (BoardingDirectory.SendCrew).</summary>
    public string LastCrew { get; set; } = "";
    /// <summary>The side that threw the hooks.</summary>
    public int Attacker { get; init; }
    public DeckSide Side(int i) => Sides[i];
    public DeckSide Other(DeckSide side) => Sides[1 - side.Index];
    public int HooksLeft => Hooks.Count(h => h > 0);
}

/// <summary>
/// The owner of every boarding after the hooks hold (HANDOVER: "send both branches through one encounter owner"). A player's
/// grapple (ClientSession.GrappleStunt) and an NPC raider's (SeaWorld.Board) end here: both captains are moved into a managed
/// copy of the 0.70 deck scene 1016014, a captain and up to five sailor representatives per side fight on foot (the sailors
/// follow their captain's SailorAi order: 0 enemy sailors, 1 enemy steering wheel, 2 the hooks), and each surviving captain goes back
/// to the sea copy and spot he left. The sea encounter is kept meanwhile (SeaWorld.TickOpenSea asks HoldsParent), the NPC ship
/// is held and cannot be hit. Endings: captain defeated, wheel smashed, hooks cut, aborted, interrupted (logout, disconnect,
/// a captain taken off the deck, time). A login saved on the deck comes back in the last port (ClientSession.SnapshotPosition),
/// like any relog at sea. Numbers: BoardingRules.
/// </summary>
public sealed partial class BoardingDirectory
{
    private static readonly ConditionalWeakTable<ServerContext, BoardingDirectory> Directories = new();
    private readonly ServerContext _context;
    private readonly Dictionary<int, DeckEncounter> _encounters = [];
    private readonly Dictionary<int, (DeckEncounter Encounter, DeckSide Side, bool Captain)> _actors = [];
    private readonly List<DeckEncounter> _cleanup = [];
    private readonly Dictionary<int, (int Hp, int Attack, int Defence, int Hit, int Dodge, int KillExp)> _statCache = [];
    private int _next;
    private int _nextActor = FirstActorId;

    /// <summary>Object ids of deck actors: 880000-889999 (city guards 890000+, gathering 900000+).</summary>
    public const int FirstActorId = 880_000, LastActorId = 889_999;
    public const string SailorTag = "deck-sailor:", CaptainTag = "deck-captain:";

    /// <summary>The minimap ribbon name of the deck scene (SceneState Name): BBO names its deck scene (Name "HookInBattle",
    /// SceneSerial CJ000014) "Close Fighting", the 0.70 mapped.ini [HookInBattle] 肉搏 (melee). 0.70 gives scene 1016014 itself
    /// no name, and its files are a Barcelona instance's, so the city fallback read "Barcelona" (before: "Boarding").</summary>
    public const string DeckSceneName = "Close Fighting";

    private BoardingDirectory(ServerContext context) => _context = context;

    public static BoardingDirectory Of(ServerContext context) => Directories.GetValue(context, key => new BoardingDirectory(key));

    public BoardingRules Rules => _context.Data.Rules.Boarding;

    public int DeckScene => Rules.DeckScene;

    /// <summary>Deck fights are on and the deck scene is installed.</summary>
    public bool DeckAvailable => Rules.Enabled && _context.Data.Scenes.Exists(Rules.DeckScene);

    public IReadOnlyCollection<DeckEncounter> Encounters => _encounters.Values;

    private static long Now => GameClock.TickCount64;

    private SeaWorld Sea => SeaWorld.Of(_context);

    /// <summary>Monsters of a deck fight (sailor or captain representatives).</summary>
    public static bool IsDeckActor(MonsterDefinition monster)
        => monster.SummonedBy.StartsWith(SailorTag, StringComparison.Ordinal) || monster.SummonedBy.StartsWith(CaptainTag, StringComparison.Ordinal);

    /// <summary>Sailor representatives: driven by the encounter, not by the land monster AI.</summary>
    public static bool IsDeckSailor(MonsterDefinition monster) => monster.SummonedBy.StartsWith(SailorTag, StringComparison.Ordinal);

    /// <summary>The fight a captain is in (on deck, or still being returned), else null.</summary>
    public DeckEncounter? EncounterOf(ClientSession session)
        => _encounters.Values.FirstOrDefault(e => !e.Finished && e.Sides.Any(s => s.Player == session));

    /// <summary>The player is on the deck of a fight that has not ended.</summary>
    public bool Fighting(ClientSession session) => EncounterOf(session) is { Ended: false } e && session.Scene == DeckScene && session.Copy == e.Deck.Id;

    /// <summary>An NPC ship held by a boarding (not to be steered, fired at or despawned).</summary>
    public bool Holds(SeaNpcState ship) => _encounters.Values.Any(e => !e.Finished && e.Sides.Any(s => s.Ship == ship));

    /// <summary>A sea copy a deck fight will return to (kept open meanwhile).</summary>
    public bool HoldsParent(int copy) => copy != 0 && _encounters.Values.Any(e => !e.Finished && e.Sides.Any(s => s.Return.Copy == copy));

    /// <summary>A captain who left this sea copy for a deck fight (counts as inside it: escorts stay).</summary>
    public bool AwayFrom(ClientSession session, int copy) => EncounterOf(session)?.Sides.FirstOrDefault(s => s.Player == session)?.Return.Copy == copy && copy != 0;

    /// <summary>The monster is on this player's own side of his fight (not to be attacked by him).</summary>
    public bool Friendly(ClientSession session, MonsterDefinition monster)
        => AlliedWith(session, monster);

    public (DeckEncounter Encounter, DeckSide Side, bool Captain)? ActorOf(MonsterDefinition monster)
        => _actors.TryGetValue(monster.Id, out var actor) ? actor : null;

    // ------------------------------------------------------------------ start

    /// <summary>Why a deck fight between these two cannot start now, or null.</summary>
    public string? Refusal(ClientSession player, SeaNpcState npc)
    {
        if (!DeckAvailable) return "The boarding deck is not available.";
        if (!player.InWorld || !player.AtSea || player.SeaSunk || player.Mover == null) return "Your ship is not afloat.";
        if (npc.Dead || npc.Gone) return $"The {npc.Definition.Name} is gone.";
        if (npc.Definition.Scene != player.Scene || npc.Definition.Copy != player.Copy) return $"The {npc.Definition.Name} is not in these waters.";
        if (EncounterOf(player) != null) return "Your crew is already fighting a boarding.";
        if (Holds(npc)) return $"The {npc.Definition.Name} is already grappled by another ship.";
        if (npc.Sailors <= 0) return $"Nobody is left aboard the {npc.Definition.Name} to fight.";
        if (npc.Definition.BattleSide == SeaBattleSide.Ally || npc.Definition.Protected) return $"The {npc.Definition.Name} is not your enemy.";
        return null;
    }

    /// <summary>
    /// Starts the deck fight of a player and an NPC ship lying alongside (after the haul): the NPC ship is held, the player is
    /// moved onto his side of a new deck copy. <paramref name="playerAttacks"/>: the player threw the hooks (else the NPC
    /// boarded him). Null (Aborted, with the reason told) when it cannot start.
    /// </summary>
    public DeckEncounter? Start(ClientSession player, SeaNpcState npc, bool playerAttacks)
    {
        if (Refusal(player, npc) is { } refused)
        {
            player.SystemMessage(refused + " The boarding is broken off.", SystemMessageKind.Prompt);
            player.SeaEvent(npc.Definition.Id, "BoardingEnd", nameof(BoardingOutcome.Aborted), 0);
            Log.Info("Boarding", $"{player.Name} / {npc.Definition.Name}: aborted ({refused})");
            return null;
        }
        BoardingRules rules = Rules;
        int id = ++_next;
        var definition = new InstanceDefinition
        {
            Key = "boarding-deck",
            Name = "Boarding",
            Entry = player.Scene,
            Floors = [rules.DeckScene],
            LifetimeMinutes = 0,
            Source = "boarding deck 1016014 (docs/research/boarding.md)",
        };
        InstanceCopy deck = InstanceDirectory.Of(_context).Open(definition, $"boarding:{id}", managed: true);
        (float px, float pz) = player.Mover!.Now();
        int playerSide = playerAttacks == rules.AttackerOnStart ? 0 : 1;
        var encounter = new DeckEncounter { Id = id, Deck = deck, StartedAt = Now, Attacker = playerAttacks ? playerSide : 1 - playerSide };
        var mine = new DeckSide
        {
            Index = playerSide, Player = player, ShipName = player.ShipName, Layout = Layout(playerSide),
            Return = new SeaSpot(player.Scene, player.Copy, px, pz, player.Mover.HeadingNow()),
            WheelHp = Math.Max(1, player.ShipHull), WheelMax = Math.Max(1, player.ShipHullMax), CrewAtStart = Math.Max(0, player.Character.Sailors),
        };
        (float nx, float nz) = npc.Position;
        var theirs = new DeckSide
        {
            Index = 1 - playerSide, Ship = npc, ShipName = npc.Definition.Name, Layout = Layout(1 - playerSide),
            Return = new SeaSpot(npc.Definition.Scene, npc.Definition.Copy, nx, nz, npc.Heading),
            WheelHp = Math.Max(1, npc.Hull), WheelMax = Math.Max(1, npc.Definition.Hull), CrewAtStart = Math.Max(0, npc.Sailors),
        };
        encounter.Sides[mine.Index] = mine;
        encounter.Sides[theirs.Index] = theirs;
        _encounters[id] = encounter;

        // the NPC ship waits alongside, out of the battle, until the fight is over
        npc.HeldUntil = long.MaxValue / 4;
        npc.Chords.Clear();
        npc.Mover.MoveTo(nx, nz);

        SpawnNpcSide(encounter, theirs, npc);
        SpawnPlayerSide(encounter, mine, player);
        // the hooks hold by the thrower's hook: its grade and what is left of its durability (an NPC raider's: its rank, sound)
        (int grade, int durabilityPercent) = playerAttacks ? player.HookGrade() : (Math.Max(1, npc.Definition.Rank), 100);
        encounter.HookMax = HookPoints(grade, durabilityPercent);
        encounter.Hooks = Enumerable.Repeat(encounter.HookMax, Math.Max(1, rules.Hooks.Count)).ToArray();

        // the captain goes over the rail onto his own ship on the deck scene
        DeckPoint start = mine.Layout.Start;
        player.StopAutoAttack();
        InstanceDirectory.Of(_context).Send(player, deck);
        player.ForceLand = false;
        player.Travel(rules.DeckScene, new Vector3(start.X, start.Y, start.Z));
        if (player.Scene != rules.DeckScene || player.Copy != deck.Id)
        {
            Log.Warn("Boarding", $"{player.Name} could not be moved onto deck copy {deck.Id}: aborted");
            End(encounter, BoardingOutcome.Aborted, -1, -1, "The boarding is broken off.");
            Finish(encounter);
            return null;
        }
        player.DrawWeapons();
        player.SeaEvent(npc.Definition.Id, "Boarding", encounter.Id, mine.Index, playerAttacks ? 1 : 0, npc.Definition.Name);
        player.SystemMessage(playerAttacks
            ? $"Your crew swarms over the rail of the {npc.Definition.Name}! Defeat their captain, smash their steering wheel, or cut the hooks to break away."
            : $"Pirates of the {npc.Definition.Name} board your ship and swarm over your rail! Defeat their captain, smash their steering wheel, or cut the hooks to break away.",
            SystemMessageKind.System);
        player.SystemMessage("Order your sailors with the buttons on the deck: attack the sailors, attack the wheel, attack the grappling hooks.", SystemMessageKind.Prompt);
        // a boarding party's captain goes for the defender at once; a defending captain waits for the boarders
        if (!playerAttacks && theirs.Captain is { } captain)
            _context.World.Provoke(captain, player);
        Log.Info("Boarding", $"deck fight {id} (copy {deck.Id}): {player.Name} ({(playerAttacks ? "boards" : "is boarded by")}) {npc.Definition.Name}; "
            + $"sailors {mine.Sailors.Count}/{theirs.Sailors.Count}, wheels {mine.WheelHp}/{theirs.WheelHp}, hooks {encounter.Hooks.Length}x{encounter.HookMax}; "
            + $"sailor L{Stat(mine.Sailors, a => a.Level)} {Stat(mine.Sailors, a => a.Hp)} HP {Stat(mine.Sailors, a => a.Attack)} AT vs "
            + $"L{Stat(theirs.Sailors, a => a.Level)} {Stat(theirs.Sailors, a => a.Hp)} HP {Stat(theirs.Sailors, a => a.Attack)} AT"
            + (theirs.Captain is { } c ? $"; captain {c.Name} L{c.Level} {c.Hp} HP {c.Attack} AT {c.Defence} DF" : ""));
        SendState(encounter, force: true);
        SendCrew(encounter, force: true);
        return encounter;
    }

    /// <summary>"the Crete Peg Leg Armed Ship", or a player's "Anna's ship" as it is.</summary>
    private static string The(DeckSide side) => side.Player != null ? side.ShipName : "the " + side.ShipName;

    private static string Cap(string text) => text.Length > 0 ? char.ToUpperInvariant(text[0]) + text[1..] : text;

    private static int Stat(List<MonsterDefinition> actors, Func<MonsterDefinition, int> of) => actors.Count > 0 ? of(actors[0]) : 0;

    /// <summary>Points of each grappling line: HookBasePoints + HookPointsPerGrade a grade of the hook, times its durability
    /// (at least HookMinDurabilityPercent) [estimate].</summary>
    public int HookPoints(int grade, int durabilityPercent)
    {
        BoardingRules rules = Rules;
        int sound = Math.Clamp(durabilityPercent, Math.Clamp(rules.HookMinDurabilityPercent, 1, 100), 100);
        return Math.Max(1, (rules.HookBasePoints + rules.HookPointsPerGrade * Math.Max(1, grade)) * sound / 100);
    }

    private DeckShipLayout Layout(int index)
        => Rules.Layouts.Count > index ? Rules.Layouts[index] : new DeckShipLayout { Start = new DeckPoint(index == 0 ? 24.51f : 0.35f, 2.78f, index == 0 ? -25.09f : -14.6f) };

    /// <summary>The player's deck sailors fight at his Sea Battle level, or at PlayerSailorCaptainLevelPercent of his own land
    /// level when that is higher (a crew follows its captain's lead) [Reborn estimate].</summary>
    private int SailorLevel(ClientSession player)
        => Math.Clamp(Math.Max(player.SkillLevel("SKILL_SEABATTLE"), player.CaptainLandLevel * Math.Max(0, Rules.PlayerSailorCaptainLevelPercent) / 100),
            Math.Max(1, Rules.PlayerSailorMinLevel), Math.Max(1, Rules.PlayerSailorMaxLevel));

    /// <summary>
    /// Median stats of the 0.70 land monsters within StatLevelBand of a level (no bosses, guards, summoned adds; widened until
    /// some are found): the sailors' stats [estimate: 0.70 gives none for deck actors].
    /// </summary>
    public (int Hp, int Attack, int Defence, int Hit, int Dodge, int KillExp) LandStats(int level)
    {
        level = Math.Max(1, level);
        if (_statCache.TryGetValue(level, out var cached)) return cached;
        List<MonsterDefinition> pool = [];
        // not the floors of the team instances (Hurricane Island, the Mayan Ruins): their monsters carry a party's HP (a level-91
        // bug 41,512 HP against 4,805 for the open-world Fox Spirit), which made every deck captain from level 100 on a raid boss
        var teamFloors = InstanceDirectory.Of(_context).Data.Instances.Where(i => !i.SharedFloors).SelectMany(i => i.Floors).ToHashSet();
        List<MonsterDefinition> land = _context.Data.Monsters.Values.Where(m => m.Hp > 0 && m.KillExp > 0 && m.Boss.Length == 0 && !m.Guard && !m.Further
            && m.SummonedBy.Length == 0 && !_context.Data.Scenes.IsSea(m.Scene) && !teamFloors.Contains(m.Scene)).ToList();
        double scale = 1;
        // above the highest open-world monsters (about level 100) the ships of rank Terror and Nightmare (110, 120) take the top
        // band and grow with their level, instead of widening the band down to the Mausoleum's lone Guardian Beast
        int top = land.Count == 0 ? 0 : land.Max(m => m.Level);
        if (top > 0 && level > top + Math.Max(0, Rules.StatLevelBand))
        {
            pool = land.Where(m => m.Level >= top - 6).ToList();
            scale = (double)level / Math.Max(1, (int)pool.Select(m => m.Level).Order().ElementAt(pool.Count / 2));
        }
        for (int band = Math.Max(0, Rules.StatLevelBand); band <= 40 && pool.Count == 0; band += 2)
            pool = land.Where(m => m.Level >= level - band && m.Level <= level + band).ToList();
        int Median(Func<MonsterDefinition, int> pick, int fallback)
        {
            if (pool.Count == 0) return fallback;
            List<int> values = pool.Select(pick).Order().ToList();
            return values[values.Count / 2];
        }
        int Scaled(int value) => (int)Math.Round(value * scale);
        var stats = (Scaled(Median(m => m.Hp, 6 * level + 10)), Scaled(Median(m => m.Attack, level + 2)), Scaled(Median(m => m.Defence, level / 4)), Median(m => m.Hit, 0),
            Median(m => m.Dodge, 0), Median(m => m.KillExp, 70 * level));
        _statCache[level] = stats;
        return stats;
    }

    private int NextActorId()
    {
        for (int tries = 0; tries <= LastActorId - FirstActorId; tries++)
        {
            int id = _nextActor++;
            if (_nextActor > LastActorId) _nextActor = FirstActorId;
            if (!_context.Data.Monsters.ContainsKey(id)) return id;
        }
        return _nextActor;
    }

    /// <summary>The healthy crew split over the representatives: SailorsPerSide at most, one per healthy sailor.</summary>
    private static List<int> SplitCrew(int crew, int reps)
    {
        int n = Math.Min(Math.Max(0, reps), Math.Max(0, crew));
        return Enumerable.Range(0, n).Select(i => crew / n + (i < crew % n ? 1 : 0)).ToList();
    }

    private MonsterDefinition Actor(DeckEncounter encounter, DeckSide side, bool captain, string name, int model, int level,
        (int Hp, int Attack, int Defence, int Hit, int Dodge, int KillExp) stats, DeckPoint at)
    {
        var monster = new MonsterDefinition
        {
            Id = NextActorId(),
            Scene = Rules.DeckScene,
            Model = model,
            Name = name,
            Level = Math.Max(1, level),
            Hp = Math.Max(1, stats.Hp),
            Attack = Math.Max(1, stats.Attack),
            Defence = Math.Max(0, stats.Defence),
            Hit = Math.Max(0, stats.Hit),
            Dodge = Math.Max(0, stats.Dodge),
            KillExp = Math.Max(0, stats.KillExp),
            Aggressive = captain && side.IsNpc,
            Gold = 0,
            Loot = "",
            CorpseSeconds = 20,
            SummonedBy = (captain ? CaptainTag : SailorTag) + encounter.Id,
            X = at.X,
            Y = at.Y,
            Z = at.Z,
        };
        _context.Data.Monsters[monster.Id] = monster;
        _actors[monster.Id] = (encounter, side, captain);
        MonsterState state = _context.World.Monster(monster, encounter.Deck.Id);
        state.Hp = monster.Hp;
        state.Dead = false;
        state.X = at.X;
        state.Z = at.Z;
        state.Target = null;
        state.NextAttackAt = Now + _context.Data.Rules.Combat.MonsterAttackMilliseconds;
        return monster;
    }

    private void SpawnNpcSide(DeckEncounter encounter, DeckSide side, SeaNpcState npc)
    {
        BoardingRules rules = Rules;
        SeaNpcDefinition ship = npc.Definition;
        int level = Math.Max(1, ship.Level);
        var stats = LandStats(level);
        var captainStats = (stats.Hp * rules.CaptainHpPercent / 100, stats.Attack * rules.CaptainAttackPercent / 100,
            stats.Defence * rules.CaptainDefencePercent / 100, stats.Hit, stats.Dodge, stats.KillExp * rules.CaptainKillExpPercent / 100);
        int captainModel = ship.CaptainModel > 0 ? ship.CaptainModel : rules.NpcCaptainModelByRank.TryGetValue(ship.Rank, out int byRank) ? byRank : rules.NpcCaptainModel;
        side.Captain = Actor(encounter, side, true, CaptainName(ship), captainModel, level, captainStats, side.Layout.Start);
        Arm(side.Captain, rules.CaptainWeapon);
        side.Shares.AddRange(SplitCrew(npc.Sailors, rules.SailorsPerSide));
        side.AttackPercent = side.Shares.Count > 0 ? (int)side.Shares.Average(SharePercent) : 100;
        for (int i = 0; i < side.Shares.Count; i++)
        {
            int share = SharePercent(side.Shares[i]);
            // BBO: every sailor has 3 HP a healthy sailor of the ship, half his captain's attack and his defence, hit and dodge
            var sailor = rules.CrewFromCaptain
                ? (SoldierHp(npc.Sailors), SoldierAttack(side.Captain.Attack), side.Captain.Defence, side.Captain.Hit, side.Captain.Dodge, stats.KillExp)
                : (stats.Hp * share / 100, Math.Max(1, stats.Attack * share / 100), stats.Defence, stats.Hit, stats.Dodge, stats.KillExp);
            DeckPoint at = side.Layout.Crew.Count > 0 ? side.Layout.Crew[i % side.Layout.Crew.Count] : side.Layout.Start;
            int model = rules.NpcSailorModels.Count > 0 ? rules.NpcSailorModels[i % rules.NpcSailorModels.Count] : captainModel;
            MonsterDefinition actor = Actor(encounter, side, false, SailorLabel, model, level, sailor, at);
            Arm(actor, Weapon(encounter, i));
            side.Sailors.Add(actor);
        }
    }

    private void SpawnPlayerSide(DeckEncounter encounter, DeckSide side, ClientSession player)
    {
        BoardingRules rules = Rules;
        int level = SailorLevel(player);
        var stats = LandStats(level);
        int crew = Math.Max(0, player.Character.Sailors);
        side.Shares.AddRange(SplitCrew(crew, rules.SailorsPerSide));
        // Raid (WORK_USKILL_TJ): +N % attack and accuracy; Tough Defense (WORK_USKILL_JIANSHOU): +N % defence and dodge
        // (0.70 tree texts 7065 / 7105), on the captain's own sailors, once (the old aggregate rounds are not applied as well)
        int raid = player.BoardingAttackPercent, tough = 100 + Math.Max(0, 100 - player.BoardingTakenPercent);
        // without CrewFromCaptain the captain's own fighting level drills them: +CrewAttackPercentPerCaptainLevel a level [estimate]
        int drill = rules.CrewFromCaptain ? 100 : 100 + Math.Max(0, rules.CrewAttackPercentPerCaptainLevel) * Math.Max(0, player.CaptainLandLevel);
        (int captainAttack, int captainDefence, int captainHit, int captainDodge) = player.DeckFightStats;
        for (int i = 0; i < side.Shares.Count; i++)
        {
            int share = SharePercent(side.Shares[i]);
            // BBO: 3 HP a healthy sailor aboard, half the captain's attack, his defence, hit and dodge (7 boardings, 6 stat sets)
            var sailor = rules.CrewFromCaptain
                ? (SoldierHp(crew), Math.Max(1, (int)((long)SoldierAttack(captainAttack) * raid / 100)), captainDefence * tough / 100,
                    captainHit * raid / 100, captainDodge * tough / 100, 0)
                : (stats.Hp * share / 100, Math.Max(1, (int)((long)stats.Attack * share / 100 * raid / 100 * drill / 100)), stats.Defence * tough / 100,
                    stats.Hit * raid / 100 * drill / 100, stats.Dodge * tough / 100, 0);
            DeckPoint at = side.Layout.Crew.Count > 0 ? side.Layout.Crew[i % side.Layout.Crew.Count] : side.Layout.Start;
            int model = rules.PlayerSailorModels.Count > 0 ? rules.PlayerSailorModels[(encounter.Id * rules.SailorsPerSide + i) % rules.PlayerSailorModels.Count] : 3201053;
            MonsterDefinition actor = Actor(encounter, side, false, SailorLabel, model, level, sailor, at);
            Arm(actor, Weapon(encounter, i + 1));
            side.Sailors.Add(actor);
        }
        side.AttackPercent = side.Shares.Count > 0 ? (int)side.Shares.Average(SharePercent) : 100;
    }

    /// <summary>A deck sailor's HP: SoldierHpPerSailor a healthy sailor aboard his ship (BBO: 3).</summary>
    public int SoldierHp(int healthySailors) => Math.Max(1, Math.Max(1, Rules.SoldierHpPerSailor) * Math.Max(1, healthySailors));

    /// <summary>A deck sailor's attack: SoldierAttackPercent of his captain's (BBO: half, rounded down).</summary>
    public int SoldierAttack(int captainAttack) => Math.Max(1, captainAttack * Math.Max(0, Rules.SoldierAttackPercent) / 100);

    /// <summary>The i-th sailor's weapon of the BBO deck kit (falchion, sword, gun, axe), turned by the encounter.</summary>
    private DeckWeapon Weapon(DeckEncounter encounter, int i)
        => Rules.SailorWeapons.Count > 0 ? Rules.SailorWeapons[(encounter.Id + i) % Rules.SailorWeapons.Count] : Rules.CaptainWeapon;

    private void Arm(MonsterDefinition actor, DeckWeapon weapon)
        => _looks[actor.Id] = new PropertyBag { ["RightHand"] = weapon.Model, ["LeftHand"] = 0, ["ActionSet"] = weapon.ActionSet };

    /// <summary>A representative's strength (HP and attack) in percent of one land monster: the healthy sailors he stands
    /// for against ReferenceSailorsPerRep, between ShareFloorPercent and ShareCapPercent [estimate]. With CrewFromCaptain it
    /// only scales his blows on the wheel and the hooks.</summary>
    public int SharePercent(int share)
        => Math.Clamp(share * 100 / Math.Max(1, Rules.ReferenceSailorsPerRep), Math.Max(1, Rules.ShareFloorPercent), Math.Max(Rules.ShareFloorPercent, Rules.ShareCapPercent));

    private readonly Dictionary<int, PropertyBag> _looks = [];

    private int RepShare(DeckSide side, MonsterDefinition rep)
    {
        int i = side.Sailors.IndexOf(rep);
        return i >= 0 && i < side.Shares.Count ? SharePercent(side.Shares[i]) : 100;
    }

    /// <summary>The appearance of a deck actor beyond its model: the weapon BBO hands its deck crews and captains
    /// (BoardingRules.SailorWeapons / CaptainWeapon); null for other monsters.</summary>
    public PropertyBag? LookOf(MonsterDefinition monster)
        => _looks.TryGetValue(monster.Id, out PropertyBag? look) ? look : null;

    /// <summary>"Deck Sailors" (the 0.70 crew label lfnpc_player_sailor).</summary>
    private string SailorLabel => _context.Data.NameOf("lfnpc_player_sailor") is { Length: > 0 } label && label != "lfnpc_player_sailor" ? label : "Deck Sailors";

    /// <summary>
    /// The captain of an NPC ship as the journal names him: the faction prefix of the ship's name and the rank's captain name
    /// (seacombat.json Ranks NameKey, 0.70 IDName00005019-5031 "Peg Leg Ship Captain"): "Crete Peg Leg Ship Captain".
    /// Ships without a rank captain: "Captain of the X".
    /// </summary>
    public string CaptainName(SeaNpcDefinition ship)
    {
        if (ship.Captain.Length > 0) return ship.Captain;
        PirateRank? rank = ship.Rank > 0 ? Sea.Combat.Ranks.FirstOrDefault(r => r.Rank == ship.Rank) : null;
        if (rank == null || rank.Name.Length == 0) return $"Captain of the {ship.Name}";
        string label = rank.NameKey.Length > 0 && _context.Data.NameOf(rank.NameKey) is { Length: > 0 } named && named != rank.NameKey ? named : $"{rank.Name} Ship Captain";
        int at = ship.Name.IndexOf(rank.Name, StringComparison.OrdinalIgnoreCase);
        string prefix = at > 0 ? ship.Name[..at].Trim() : "";
        return prefix.Length > 0 ? $"{prefix} {label}" : label;
    }

    // ------------------------------------------------------------------ orders

    /// <summary>SailorAi n from a captain: his own sailors attack the enemy sailors (0), the enemy steering wheel (1) or the hooks (2).
    /// Ignored outside a running fight and for other numbers.</summary>
    public bool Order(ClientSession session, int order)
    {
        if (order is < 0 or > 2 || EncounterOf(session) is not { Ended: false } encounter || !Fighting(session)) return false;
        DeckSide side = encounter.Sides.First(s => s.Player == session);
        if (side.CaptainDown) return false;
        SetOrder(encounter, side, order);
        session.SystemMessage(order switch
        {
            0 => "Your sailors attack the enemy sailors.",
            1 => "Your sailors attack the enemy steering wheel.",
            _ => "Your sailors attack the grappling hooks.",
        });
        return true;
    }

    private void SetOrder(DeckEncounter encounter, DeckSide side, int order)
    {
        if (side.Order == order) return;
        side.Order = order;
        side.OrderChanges++;
        // a new order: the men form up again before they go for the enemy sailors (unless one is already close)
        foreach (MonsterDefinition sailor in side.Sailors) _mustered.Remove(sailor.Id);
        Log.Debug("Boarding", $"deck fight {encounter.Id}: {side.ShipName} orders {order}");
        SendState(encounter, force: true);
    }

    // ------------------------------------------------------------------ the fight

    public void Tick()
    {
        foreach (DeckEncounter done in _cleanup.ToList()) Cleanup(done);
        _cleanup.Clear();
        long now = Now;
        foreach (DeckEncounter encounter in _encounters.Values.ToList())
        {
            try
            {
                if (encounter.Finished) continue;
                if (encounter.Ended)
                {
                    if (now >= encounter.ExitAt) Finish(encounter);
                    continue;
                }
                if (CheckInterrupted(encounter, now)) continue;
                TickSupport(now);
                foreach (DeckSide side in encounter.Sides) if (side.IsNpc) NpcOrders(encounter, side);
                foreach (DeckSide side in encounter.Sides)
                {
                    if (encounter.Ended) break;
                    SailorsAct(encounter, side, now);
                }
                if (!encounter.Ended)
                    foreach (DeckSide side in encounter.Sides) if (side.Player is { IsBot: true } bot) BotCaptain(encounter, side, bot);
                if (!encounter.Ended)
                {
                    SendState(encounter);
                    SendCrew(encounter);
                }
            }
            catch (Exception exception)
            {
                Log.Error("Boarding", exception);
            }
        }
    }

    private bool CheckInterrupted(DeckEncounter encounter, long now)
    {
        foreach (DeckSide side in encounter.Sides)
        {
            if (side.Player is { } p && (!p.InWorld || p.Scene != DeckScene || p.Copy != encounter.Deck.Id))
            {
                End(encounter, BoardingOutcome.Interrupted, -1, -1, $"{p.Name} has left the deck: the boarding is broken off.");
                return true;
            }
            if (side.Ship is { } ship && (ship.Dead || ship.Gone))
            {
                End(encounter, BoardingOutcome.Interrupted, -1, -1, $"{Cap(The(side))} is gone: the boarding is broken off.");
                return true;
            }
        }
        if (now - encounter.StartedAt > Math.Max(30, Rules.MaxFightSeconds) * 1000L)
        {
            End(encounter, BoardingOutcome.Interrupted, -1, -1, "The ships drift apart: the boarding is broken off.");
            return true;
        }
        return false;
    }

    /// <summary>An NPC's orders: its sailors go for the enemy sailors (then the captain); a defender that is losing its crew
    /// cuts the hooks to escape [Reborn AI].</summary>
    private void NpcOrders(DeckEncounter encounter, DeckSide side)
    {
        DeckSide enemy = encounter.Other(side);
        int mine = Alive(encounter, side.Sailors), theirs = Alive(encounter, enemy.Sailors);
        bool defending = encounter.Attacker != side.Index;
        int order = defending && theirs > 0 && mine * 100 < theirs * Math.Max(1, Rules.NpcCutHooksPercent) ? 2 : 0;
        SetOrder(encounter, side, order);
    }

    private int Alive(DeckEncounter encounter, IEnumerable<MonsterDefinition> actors) => actors.Count(a => !_context.World.Monster(a, encounter.Deck.Id).Dead);

    private void SailorsAct(DeckEncounter encounter, DeckSide side, long now)
    {
        DeckSide enemy = encounter.Other(side);
        int copy = encounter.Deck.Id;
        CombatRuleSet combat = _context.Data.Rules.Combat;
        float reach = combat.MeleeReach;
        int count = side.Sailors.Count;
        for (int index = 0; index < count; index++)
        {
            MonsterDefinition sailor = side.Sailors[index];
            if (encounter.Ended) return;
            MonsterState state = _context.World.Monster(sailor, copy);
            if (state.Dead || now < state.WalkingUntil || now < state.StunnedUntil) continue;
            // the target of the order; with no enemy sailor left, order 0 turns on their captain
            (float X, float Z)? goal;
            MonsterDefinition? foe = null;
            ClientSession? captain = null;
            int hook = -1;
            bool mustering = false;
            (float X, float Z)? foeAhead = null;
            switch (side.Order)
            {
                case 1:
                    // round the enemy wheel, each man on his own side of it (not all on one spot)
                    goal = Slot(enemy.Layout.Wheel, index, count, Rules.TargetRingMetres);
                    break;
                case 2:
                    hook = NearestHook(encounter, state.X, state.Z);
                    goal = hook >= 0 ? Slot(Rules.Hooks[hook % Rules.Hooks.Count], index, count, Rules.TargetRingMetres) : null;
                    break;
                default:
                    foe = enemy.Sailors.Where(a => !_context.World.Monster(a, copy).Dead)
                        .OrderBy(a => Apart(state, _context.World.Monster(a, copy).X, _context.World.Monster(a, copy).Z)).FirstOrDefault();
                    if (foe == null && enemy.Captain is { } npcCaptain && !_context.World.Monster(npcCaptain, copy).Dead) foe = npcCaptain;
                    if (foe == null && enemy.Player is { Hp: > 0, Mover: not null } player && !enemy.CaptainDown) captain = player;
                    // first the men form up on their side's front between the two captains (a readable melee in front of
                    // the boarding captain, not spread over the far ends of both decks), unless a foe is already close
                    if (!_mustered.Contains(sailor.Id) && foe != null)
                    {
                        MonsterState fs = _context.World.Monster(foe, copy);
                        if (Apart(state, fs.X, fs.Z) > Math.Max(reach, Rules.EngageMetres))
                        {
                            mustering = true;
                            foeAhead = (fs.X, fs.Z);
                            foe = null;
                        }
                        else _mustered.Add(sailor.Id);
                    }
                    if (mustering) goal = FrontSlot(encounter, side, index, count);
                    else if (foe != null) { MonsterState fs = _context.World.Monster(foe, copy); goal = (fs.X, fs.Z); }
                    else if (captain != null) goal = captain.Mover!.Now();
                    else goal = null;
                    break;
            }
            if (goal is not { } at) continue;
            // a new target chosen (recorded apart from the blows and the order changes)
            string chosen = mustering ? "front" : foe != null ? "a" + foe.Id : captain != null ? "p" + captain.ObjectId : side.Order == 1 ? "wheel" : "hook" + hook;
            if (_goals.GetValueOrDefault(sailor.Id) != chosen)
            {
                _goals[sailor.Id] = chosen;
                if (!mustering) side.TargetSelections++;
            }
            // the blow is struck facing what it hits: the foe, the wheel or the hook (from a place beside it)
            (float X, float Z) aim = side.Order == 1 && foe == null && captain == null && !mustering ? (enemy.Layout.Wheel.X, enemy.Layout.Wheel.Z)
                : hook >= 0 ? (Rules.Hooks[hook % Rules.Hooks.Count].X, Rules.Hooks[hook % Rules.Hooks.Count].Z) : at;
            // the lines hold until the enemy has formed up too (or MusterSeconds have passed): the crews close in front of
            // the captain, not wherever the first men happen to meet
            if (foe != null && IsDeckSailor(foe) && !_mustered.Contains(foe.Id) && now - encounter.StartedAt < Math.Max(0, Rules.MusterSeconds) * 1000L
                && Apart(state, _context.World.Monster(foe, copy).X, _context.World.Monster(foe, copy).Z) > reach * 1.6f)
            {
                _context.World.FaceDeckActor(sailor, state, aim.X, aim.Z, copy);
                continue;
            }
            // a place of his own (the line, a place round the wheel or a hook) is walked onto; a foe is closed to melee reach
            bool place = mustering || foe == null && captain == null;
            float distance = Apart(state, at.X, at.Z);
            bool arrived = place
                ? distance <= SlotArriveMetres || !mustering && Apart(state, aim.X, aim.Z) <= reach * 0.8f && distance <= reach
                : distance <= reach;
            if (!arrived)
            {
                if (place) _context.World.StepDeckActorTo(sailor, state, at.X, at.Z, copy);
                else _context.World.StepDeckActor(sailor, state, at.X, at.Z, copy);
                continue;
            }
            if (mustering)
            {
                // in line: the next tick goes for the nearest foe
                _mustered.Add(sailor.Id);
                if (foeAhead is { } ahead) _context.World.FaceDeckActor(sailor, state, ahead.X, ahead.Z, copy);
                continue;
            }
            _context.World.FaceDeckActor(sailor, state, aim.X, aim.Z, copy);
            if (now < state.NextAttackAt) continue;
            state.NextAttackAt = CombatRules.NextBlowAt(state.NextAttackAt, now, CombatRules.MonsterBlowPace(combat, Math.Max(500, combat.MonsterAttackMilliseconds)));
            side.Attacks++;
            if (captain != null)
            {
                captain.TakeMonsterHit(sailor, state);
                continue;
            }
            Swing(encounter, sailor);
            if (foe != null) HitActor(encounter, side, sailor, foe);
            else if (side.Order == 1) HitWheel(encounter, side, enemy, sailor);
            else if (hook >= 0) HitHook(encounter, side, sailor, hook);
        }
    }

    /// <summary>A sailor walking to a place of his own (his line, a place round the wheel or a hook) is there within this
    /// many metres.</summary>
    private const float SlotArriveMetres = 0.7f;

    /// <summary>Sailors that have formed up on their front (or met a foe on the way) and now fight man to man.</summary>
    private readonly HashSet<int> _mustered = [];

    /// <summary>Sailor i of n's place in his side's line: the fight is fought round the Front of the player captain's ship
    /// (in his camera's view from his start), each side in a line across the deck FrontLineMetres to its own ship's side of
    /// it (side 0's ship lies at the larger x), the men MusterSpacingMetres apart; a place off the walk ground falls back to
    /// the line's middle.</summary>
    private (float X, float Z) FrontSlot(DeckEncounter encounter, DeckSide side, int index, int count)
    {
        DeckSide host = encounter.Sides.FirstOrDefault(s => s.Player != null) ?? side;
        DeckPoint front = host.Layout.Front ?? host.Layout.Start;
        float x = front.X + (side.Index == 0 ? 1 : -1) * Math.Max(0f, Rules.FrontLineMetres);
        float z = front.Z + (index - (count - 1) / 2f) * Math.Max(0.5f, Rules.MusterSpacingMetres);
        return _context.World.DeckWalkable(Rules.DeckScene, x, z) ? (x, z) : (x, front.Z);
    }

    /// <summary>Sailor i of n's place round a target (the wheel, a hook): a ring of the given radius, the men spread over it; a
    /// place off the walk ground falls back to the target point.</summary>
    private (float X, float Z) Slot(DeckPoint target, int index, int count, float radius)
    {
        if (radius <= 0f || count <= 0) return (target.X, target.Z);
        // his own angle first, then the others, a little further out each round (the wheel and the rails are not walk ground)
        for (int ring = 0; ring < 3; ring++)
            for (int tries = 0; tries < count; tries++)
            {
                double angle = 2 * Math.PI * ((index + tries) % count) / count + ring * Math.PI / (2 * count);
                float r = radius + 0.5f * ring;
                float x = target.X + r * (float)Math.Cos(angle), z = target.Z + r * (float)Math.Sin(angle);
                if (_context.World.DeckWalkable(Rules.DeckScene, x, z)) return (x, z);
            }
        return (target.X, target.Z);
    }

    private static int? HeadingTo(MonsterState state, (float X, float Z) at) => World.HeadingTo(state.X, state.Z, at.X, at.Z);

    private static float Apart(MonsterState state, float x, float z) => MathF.Sqrt((state.X - x) * (state.X - x) + (state.Z - z) * (state.Z - z));

    private int NearestHook(DeckEncounter encounter, float x, float z)
    {
        int best = -1;
        float bestDistance = float.MaxValue;
        for (int i = 0; i < encounter.Hooks.Length; i++)
        {
            if (encounter.Hooks[i] <= 0 || Rules.Hooks.Count == 0) continue;
            DeckPoint p = Rules.Hooks[i % Rules.Hooks.Count];
            float d = (p.X - x) * (p.X - x) + (p.Z - z) * (p.Z - z);
            if (d < bestDistance) (best, bestDistance) = (i, d);
        }
        return best;
    }

    private void ToDeck(DeckEncounter encounter, byte[] packet, string note)
    {
        foreach (ClientSession session in _context.World.InScene(DeckScene, encounter.Deck.Id)) session.Send(packet, note);
    }

    private void Swing(DeckEncounter encounter, MonsterDefinition sailor)
        => ToDeck(encounter, ScenePackets.PlayAction(sailor.Id, _context.Data.Actions.Attack, attack: true), "(deck sailor swings)");

    /// <summary>A sailor's blow on an enemy sailor or captain representative (land hit and damage rules).</summary>
    private void HitActor(DeckEncounter encounter, DeckSide side, MonsterDefinition attacker, MonsterDefinition target)
    {
        CombatRuleSet combat = _context.Data.Rules.Combat;
        MonsterState state = _context.World.Monster(target, encounter.Deck.Id);
        if (state.Dead) return;
        if (!CombatRules.Hits(combat, CombatRules.MonsterHit(combat, attacker), CombatRules.MonsterDodge(combat, target)))
        {
            ToDeck(encounter, ChatPackets.FloatingText(target.Id, "Miss", 0xffffff), "(deck miss)");
            return;
        }
        int dealt = BuffedDamage(encounter, attacker, target);
        state.Hp -= dealt;
        ToDeck(encounter, ChatPackets.Effect(target.Id, "wound", state.X, target.Y, state.Z), "(deck wound)");
        if (state.Hp > 0)
        {
            ToDeck(encounter, ScenePackets.ObjectProperties(target.Id, new PropertyBag { ["HP"] = state.Hp, ["RatioHP"] = 100 * state.Hp / Math.Max(1, target.Hp) }), "(deck hp)");
            return;
        }
        state.Hp = 0;
        state.Dead = true;
        state.Target = null;
        _context.World.ScheduleRespawn(target, encounter.Deck.Id);
        ActorDown(target, encounter.Deck.Id, null);
    }

    private void HitWheel(DeckEncounter encounter, DeckSide side, DeckSide enemy, MonsterDefinition attacker)
    {
        int blow = Math.Max(1, (int)Math.Round(enemy.WheelMax * Math.Max(1, Rules.WheelHitPermille) / 1000.0 * RepShare(side, attacker) / 100.0));
        enemy.WheelHp = Math.Max(0, enemy.WheelHp - blow);
        side.WheelBlows++;
        DeckPoint wheel = enemy.Layout.Wheel;
        ToDeck(encounter, ChatPackets.Effect(attacker.Id, "wound", wheel.X, wheel.Y, wheel.Z), "(wheel hit)");
        if (enemy.WheelHp > 0) return;
        End(encounter, BoardingOutcome.WheelDestroyed, side.Index, enemy.Index,
            $"The steering wheel of {The(enemy)} is smashed: she drifts helpless and cannot get away!");
    }

    private void HitHook(DeckEncounter encounter, DeckSide side, MonsterDefinition attacker, int hook)
    {
        if (encounter.Hooks[hook] <= 0) return;
        // the lines are hacked through by rope and plank work, not by the blade's damage: so many points a blow, times the
        // representative's share of the crew [estimate]
        int blow = Math.Max(1, Rules.HookBlowPoints * RepShare(side, attacker) / 100);
        encounter.Hooks[hook] = Math.Max(0, encounter.Hooks[hook] - blow);
        side.HookBlows++;
        if (encounter.Hooks[hook] > 0) return;
        foreach (ClientSession session in _context.World.InScene(DeckScene, encounter.Deck.Id))
            session.SystemMessage($"A grappling line is cut: {encounter.HooksLeft} of {encounter.Hooks.Length} still hold.", SystemMessageKind.System);
        if (encounter.HooksLeft > 0) return;
        End(encounter, BoardingOutcome.HooksCut, -1, -1, "The last grappling line is cut: the ships drift apart.");
    }

    /// <summary>A bot captain fights the enemy captain on the server's auto attack (a headless bot has no deck behaviour).</summary>
    private void BotCaptain(DeckEncounter encounter, DeckSide side, ClientSession bot)
    {
        if (bot.Hp <= 0) return;
        if (BotSupport(encounter, side, bot) || bot.AutoAttackTarget != 0) return;
        DeckSide enemy = encounter.Other(side);
        MonsterDefinition? foe = enemy.Captain is { } c && !_context.World.Monster(c, encounter.Deck.Id).Dead ? c
            : enemy.Sailors.FirstOrDefault(s => !_context.World.Monster(s, encounter.Deck.Id).Dead);
        if (foe != null) bot.StartAutoAttack(foe);
    }

    /// <summary>A deck actor fell (to a player's blow or a sailor's): a sailor's share of the crew is down, a captain's fall
    /// ends the fight. True when the monster belongs to a deck fight (the caller pays no land spoils).</summary>
    public bool ActorDown(MonsterDefinition monster, int copy, ClientSession? killer)
    {
        if (!_actors.TryGetValue(monster.Id, out var actor) || actor.Encounter.Deck.Id != copy) return false;
        DeckEncounter encounter = actor.Encounter;
        if (killer != null && monster.KillExp > 0) killer.DeckKillExperience(monster);
        if (encounter.Ended) return true;
        DeckSide side = actor.Side;
        if (actor.Captain)
        {
            side.CaptainDown = true;
            DeckSide winner = encounter.Other(side);
            End(encounter, BoardingOutcome.CaptainDefeated, winner.Index, side.Index, $"{monster.Name} falls: {The(side)} is taken!");
            return true;
        }
        side.SailorsDown++;
        foreach (ClientSession session in _context.World.InScene(DeckScene, copy))
            session.SystemMessage(side.Player == session ? "One of your deck sailors falls." : "One of the enemy's deck sailors falls.");
        SendState(encounter, force: true);
        return true;
    }

    /// <summary>A player captain is beaten on deck (by a sailor or the enemy captain): his side loses the boarding, which counts
    /// as his ship sunk (Finish, LoseShipOnDeck). He keeps 1 HP: no land death on top of the sea loss. True when he is in a
    /// deck fight.</summary>
    public bool CaptainFalls(ClientSession player, string by)
    {
        if (EncounterOf(player) is not { } encounter || !Fighting(player) && !encounter.Ended) return false;
        player.SetHp(1);
        player.StopAutoAttack();
        if (encounter.Ended) return true;
        DeckSide side = encounter.Sides.First(s => s.Player == player);
        side.CaptainDown = true;
        DeckSide winner = encounter.Other(side);
        End(encounter, BoardingOutcome.CaptainDefeated, winner.Index, side.Index, $"{player.Name} is beaten down by {by}: the boarding is lost and {The(side)} goes down!");
        return true;
    }

    /// <summary>The player logs out or drops on deck: the fight is broken off (no prize), what happened so far stands.</summary>
    public void Disconnecting(ClientSession player)
    {
        if (EncounterOf(player) is not { } encounter) return;
        _leaving.Add(player);
        if (!encounter.Ended) End(encounter, BoardingOutcome.Interrupted, -1, -1, $"{player.Name} has left: the boarding is broken off.");
        Settle(encounter, player);
        // a fight that had already ended waits for its exit: this captain is not taken anywhere (he leaves from port)
        Finish(encounter);
        _leaving.Remove(player);
    }

    private readonly HashSet<ClientSession> _leaving = [];

    // ------------------------------------------------------------------ the end

    /// <summary>The fight is decided: sailors and captains stop, the result is told; both captains go back to sea after
    /// ExitSeconds (Finish). Called once (later calls are ignored).</summary>
    public void End(DeckEncounter encounter, BoardingOutcome outcome, int winner, int loser, string text)
    {
        if (encounter.Ended) return;
        encounter.Ended = true;
        encounter.Outcome = outcome;
        encounter.Winner = winner;
        encounter.Loser = loser;
        bool quick = outcome is BoardingOutcome.Aborted or BoardingOutcome.Interrupted;
        encounter.ExitAt = Now + (quick ? 0 : Math.Max(0, Rules.ExitSeconds) * 1000L);
        int copy = encounter.Deck.Id;
        // nobody fights on: the actors stand where they are
        foreach (DeckSide side in encounter.Sides)
            foreach (MonsterDefinition actor in side.Sailors.Concat(side.Captain is { } c ? [c] : []))
            {
                MonsterState state = _context.World.Monster(actor, copy);
                state.Target = null;
                state.HeldUntil = long.MaxValue / 4;
                state.StunnedUntil = long.MaxValue / 4;
            }
        foreach (DeckSide side in encounter.Sides)
        {
            if (side.Player is not { } p) continue;
            p.StopAutoAttack();
            if (!p.InWorld) continue;
            bool won = winner == side.Index, lost = loser == side.Index;
            p.SystemMessage(text, SystemMessageKind.System);
            if (won && !quick) p.Deed("boarding");
            if (!quick) p.SystemMessage(won ? "Victory! You go back aboard in a few seconds."
                : lost && outcome == BoardingOutcome.CaptainDefeated ? "Defeat. Your ship is sunk: you are taken back to port in a few seconds."
                : lost ? "Defeat. You are taken back to sea in a few seconds." : "You go back aboard in a few seconds.",
                SystemMessageKind.Prompt);
            p.SeaEvent(encounter.Other(side).Ship?.Definition.Id ?? 0, "BoardingEnd", outcome.ToString(), won ? 1 : lost ? -1 : 0, encounter.Id);
        }
        // the captain's prize that does not wait for the return: the journal credit for beating the enemy captain on deck
        if (outcome == BoardingOutcome.CaptainDefeated && winner >= 0 && encounter.Side(winner).Player is { } victor
            && encounter.Side(loser).Ship is { } beaten)
            victor.OnShipCaptainDefeated(CaptainName(beaten.Definition));
        // Board quests: the NPC ship taken, by her captain beaten or her wheel smashed (not the hooks cut, not a break-off)
        if (outcome is BoardingOutcome.CaptainDefeated or BoardingOutcome.WheelDestroyed && winner >= 0 && loser >= 0
            && encounter.Side(winner).Player is { } boarder && encounter.Side(loser).Ship is { } taken)
            boarder.OnBoardingWon(taken.Definition.Name);
        EndSupport(encounter);
        foreach (DeckSide side in encounter.Sides) if (side.Player is { } p) Settle(encounter, p);
        Log.Info("Boarding", $"deck fight {encounter.Id}: {outcome} (winner {winner}, loser {loser}) after {(Now - encounter.StartedAt) / 1000} s; "
            + string.Join("; ", encounter.Sides.Select(s => $"{s.ShipName}: order {s.Order}, attacks {s.Attacks}, wheel {s.WheelHp}/{s.WheelMax}, sailors down {s.SailorsDown}")));
        SendState(encounter, force: true);
        SendCrew(encounter, force: true);
        if (quick) Finish(encounter);
    }

    /// <summary>The player's ship takes the fight's result once (hull = what is left of the wheel, fallen sailors wounded).</summary>
    private void Settle(DeckEncounter encounter, ClientSession player)
    {
        DeckSide side = encounter.Sides.First(s => s.Player == player);
        if (side.Shares.Count < 0) return;
        if (_settled.Contains((encounter.Id, side.Index))) return;
        _settled.Add((encounter.Id, side.Index));
        // the fallen representatives' crew (KilledPercent of them dead, the rest wounded) and the standing ones' missing HP
        // as wounded [estimate]: a sailor healed on deck brings his men home whole (Casualties)
        (int down, int killed) = Casualties(encounter, side);
        if (down > 0)
        {
            player.SetSailors(Math.Max(0, player.Character.Sailors - down), player.Character.SailorsWounded + down - killed);
            // fresh wounds: their recovery starts now, and only once the ship is out of the fight (CrewRecoveryCalmSeconds)
            player.Character.CrewRestAt = GameClock.UnixSeconds;
            player.MarkAttacked();
        }
        // the wheel is the hull (BBO): what is left of it is the ship's hull; smashed, she keeps 1 and her sails are gone
        int hull = Math.Max(1, side.WheelHp);
        if (hull != player.ShipHull) player.SetShipHull(hull);
        if (side.WheelHp <= 0 && player.ShipSail > 0) player.SetShipSail(0);
        player.Save();
    }

    private readonly HashSet<(int Encounter, int Side)> _settled = [];
    private readonly Dictionary<int, string> _goals = [];

    /// <summary>The captains go back to the sea copy and spot they left; then the sea side of the result: the beaten NPC ship
    /// sinks (or is taken) and pays its prize once, a released NPC ship sails again. A beaten player captain does not go back
    /// to sea: his ship counts as sunk and he goes to port as after a sinking (ClientSession.LoseShipOnDeck).</summary>
    public void Finish(DeckEncounter encounter)
    {
        if (encounter.Finished) return;
        if (!encounter.Ended) End(encounter, BoardingOutcome.Interrupted, -1, -1, "The boarding is broken off.");
        if (encounter.Finished) return;
        encounter.Finished = true;
        BoardingOutcome outcome = encounter.Outcome ?? BoardingOutcome.Interrupted;
        foreach (DeckSide side in encounter.Sides)
            if (side.Player is { InWorld: true } p && !_leaving.Contains(p) && p.Scene == DeckScene && p.Copy == encounter.Deck.Id
                && !(encounter.Loser == side.Index && outcome == BoardingOutcome.CaptainDefeated))
                ReturnToSea(p, side.Return);
        foreach (DeckSide side in encounter.Sides)
        {
            if (side.Ship is not { } ship) continue;
            DeckSide enemy = encounter.Other(side);
            ship.Sailors = Math.Max(0, ship.Sailors - Casualties(encounter, side).Lost);
            if (!ship.Dead && !ship.Gone)
            {
                ship.Hull = Math.Clamp(side.WheelHp, 1, ship.Definition.Hull);
                if (side.WheelHp <= 0) ship.Sail = 0;
            }
            ship.HeldUntil = 0;
            ship.NextBoardAt = Now + Sea.Combat.Ai.BoardSeconds * 1000L;
            // taken only with her captain: a ship whose wheel was smashed lies crippled (no sails, cannot flee) for the guns
            bool beaten = encounter.Loser == side.Index && outcome == BoardingOutcome.CaptainDefeated;
            if (encounter.Loser == side.Index && outcome == BoardingOutcome.WheelDestroyed && !ship.Dead && !ship.Gone)
                enemy.Player?.SystemMessage($"The {ship.Definition.Name} drifts with her wheel smashed: she cannot get away from your guns.", SystemMessageKind.System);
            if (beaten && !ship.Dead && !ship.Gone && enemy.Player is { InWorld: true, AtSea: true } victor)
            {
                // "You take the X and salvage N silver coins." (ApplySeaNpcDamage, finishing): one line, not "You sank" after it.
                // One settlement: the prize of a beaten ship is the sinking's (silver, Sea Battle experience, spoils, ship-kill
                // credit), never paid a second time; the captain's own credit was given on deck
                victor.SinkSeaNpcBy(ship, finishing: true);
            }
            else if (beaten && !ship.Dead && !ship.Gone) Sea.Sink(ship);
            else if (!ship.Dead && !ship.Gone) Sea.SendShipState(ship);
        }
        foreach (DeckSide side in encounter.Sides)
        {
            if (side.Player is not { } p) continue;
            bool beaten = encounter.Loser == side.Index && outcome == BoardingOutcome.CaptainDefeated;
            string by = encounter.Other(side).ShipName;
            // a lost boarding is a sinking: the sinking's settlement and its return to port, straight from the deck
            if (beaten) p.LoseShipOnDeck(by, encounter.Other(side).Ship?.Definition.Id ?? 0, side.Return.Scene, toPort: !_leaving.Contains(p));
            else if (encounter.Loser == side.Index && outcome == BoardingOutcome.WheelDestroyed && p.InWorld)
                p.SystemMessage("Your steering wheel is smashed: your hull is all but gone and your sails are in shreds until a shipyard or a carpenter mends them.", SystemMessageKind.System);
            else if (p.InWorld && p.AtSea) p.MarkAttacked();
        }
        _cleanup.Add(encounter);
    }

    private void ReturnToSea(ClientSession player, SeaSpot spot)
    {
        InstanceDirectory instances = InstanceDirectory.Of(_context);
        player.StopAutoAttack();
        if (player.Hp <= 0) player.SetHp(1);
        player.ForceLand = false;
        bool parent = spot.Copy == 0 || instances.Copy(spot.Copy) != null;
        if (parent && _context.Data.Scenes.Exists(spot.Scene))
        {
            if (instances.Copy(spot.Copy) is { } copy) instances.Send(player, copy);
            player.Travel(spot.Scene, new Vector3(spot.X, 0f, spot.Z));
            if (player.Scene == spot.Scene && player.Copy == spot.Copy)
            {
                player.TurnShip(spot.Heading);
                Log.Info("Boarding", $"{player.Name} back at sea: scene {spot.Scene} copy {spot.Copy} at {spot.X:0.0},{spot.Z:0.0}");
                return;
            }
        }
        // the sea copy he came from is gone: back where an open-sea battle began on the High Seas, else his last port
        if (Sea.OpenSeaExitOf(player) is { } exit && _context.Data.Scenes.Exists(exit.Map))
        {
            player.Character.SeaBattleReturn = null;
            player.Travel(exit.Map, new Vector3(exit.X, 0f, exit.Z));
        }
        else player.ReturnToLastPort();
        player.SystemMessage("The waters you fought in are gone: you sail on from there.", SystemMessageKind.System);
        Log.Info("Boarding", $"{player.Name}: parent copy {spot.Copy} of scene {spot.Scene} gone, sent to scene {player.Scene}");
    }

    private void Cleanup(DeckEncounter encounter)
    {
        InstanceDirectory instances = InstanceDirectory.Of(_context);
        foreach (ClientSession stray in _context.World.InScene(DeckScene, encounter.Deck.Id).ToList())
        {
            // nobody stays on an empty deck: anybody still there (a GM, a late arrival) goes to the last port
            stray.ReturnToLastPort();
        }
        if (instances.Copy(encounter.Deck.Id) != null) instances.Close(encounter.Deck, "");
        foreach (DeckSide side in encounter.Sides)
            foreach (MonsterDefinition actor in side.Sailors.Concat(side.Captain is { } c ? [c] : []))
            {
                _actors.Remove(actor.Id);
                _goals.Remove(actor.Id);
                _mustered.Remove(actor.Id);
                _looks.Remove(actor.Id);
                _sailorBuffs.Remove(actor.Id);
                _context.World.ForgetMonster(actor.Id);
                _context.Data.Monsters.Remove(actor.Id);
            }
        _encounters.Remove(encounter.Id);
        _settled.RemoveWhere(s => s.Encounter == encounter.Id);
    }

    /// <summary>Test helper: runs the pending cleanup now.</summary>
    public void FlushCleanup()
    {
        foreach (DeckEncounter done in _cleanup.ToList()) Cleanup(done);
        _cleanup.Clear();
    }

    // ------------------------------------------------------------------ the deck panel

    /// <summary>"Boarding id side order myWheel myWheelMax theirWheel theirWheelMax hooks hooksMax mySailors theirSailors ended"
    /// (SeaEvent BoardingState) to each player on deck: the 0.70 sailor panel shows while it runs.</summary>
    private void SendState(DeckEncounter encounter, bool force = false)
    {
        string key = string.Join(",", encounter.Sides.Select(s => $"{s.Order}/{s.WheelHp}/{Alive(encounter, s.Sailors)}")) + "/" + string.Join(",", encounter.Hooks) + (encounter.Ended ? "e" : "");
        if (!force && key == encounter.LastState) return;
        encounter.LastState = key;
        foreach (DeckSide side in encounter.Sides)
        {
            if (side.Player is not { InWorld: true } p || p.Scene != DeckScene) continue;
            DeckSide enemy = encounter.Other(side);
            p.SeaEvent(enemy.Ship?.Definition.Id ?? 0, "BoardingState", encounter.Id, side.Index, side.Order, side.WheelHp, side.WheelMax, enemy.WheelHp, enemy.WheelMax,
                encounter.HooksLeft, encounter.Hooks.Length, Alive(encounter, side.Sailors), Alive(encounter, enemy.Sailors), encounter.Ended ? 1 : 0);
        }
    }
}
