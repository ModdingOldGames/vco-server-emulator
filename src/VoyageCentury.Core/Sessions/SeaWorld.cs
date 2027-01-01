using System.Runtime.CompilerServices;
using OpenVCO.Formats.Navigation;
using OpenVCO.Formats.Scenes;
using VoyageCentury.Core.Data;
using VoyageCentury.Core.Logging;
using VoyageCentury.Core.Protocol;
using VoyageCentury.Core.Protocol.Packets;

namespace VoyageCentury.Core.Sessions;

/// <summary>What a sailing NPC ship is doing (docs/sea-combat.md).</summary>
public enum SeaNpcMode
{
    Station,
    Patrol,
    Chase,
    Flee,
    Return,
}

public sealed class SeaNpcState
{
    public SeaNpcState(SeaNpcDefinition definition)
    {
        Definition = definition;
        Hull = definition.Hull;
        Sail = definition.Sail;
        Sailors = definition.Sailors;
        HomeX = definition.X;
        HomeZ = definition.Z;
        Mover = new Mover(definition.X, definition.Z, 0f, definition.Heading);
        Mode = definition.Sails ? SeaNpcMode.Patrol : SeaNpcMode.Station;
    }

    public SeaNpcDefinition Definition { get; }

    public int Hull { get; set; }

    public int Sail { get; set; }

    public int Sailors { get; set; }

    public bool Dead { get; set; }

    public bool Gone { get; set; }

    public ClientSession? Target
    {
        get => _target;
        set
        {
            if (value != null && value != _target) FightingSince = GameClock.TickCount64;
            _target = value;
        }
    }

    public long AggroUntil { get; set; }

    /// <summary>Captains who attacked this ship by their own hand, and captains she has struck (her first volley at one, or her first
    /// ram or boarding, hit or miss). The auto fire fires at a nation's ship only for these (ClientSession.HoldsFire).</summary>
    public HashSet<ClientSession> ChosenBy { get; } = [];

    public HashSet<ClientSession> Struck { get; } = [];

    /// <summary>A quest battle's ship she is fighting (SeaWorld.QuestBattles: allies against enemies and back).</summary>
    public SeaNpcState? ShipTarget { get; set; }

    /// <summary>Immobile / grounded by a proc ("chance of forcing a boat to become immobile"): no sailing until then.</summary>
    public long HeldUntil { get; set; }

    /// <summary>Keeping clear of another ship until then (SeaWorld.Hulls.cs), and when she next looks out for one.</summary>
    public long GivingWayUntil { get; set; }

    public long NextLookoutAt { get; set; }

    /// <summary>Sea battle accidents on this ship (special ammunition, fire / smoke throwers), by buff key (SeaWorld.Weapons.cs).</summary>
    public Dictionary<string, SeaAccident> Accidents { get; } = new(StringComparer.Ordinal);

    /// <summary>Stacks of an accident still running (0 when none).</summary>
    public int AccidentStacks(string key)
        => Accidents.TryGetValue(key, out SeaAccident? accident) && accident.Until > GameClock.TickCount64 ? accident.Stacks : 0;

    /// <summary>Speed share left by Damage Square Sail (-3 % a stack) and Damage Rudder (-2 % a stack) [server], at least 40 %.</summary>
    public float SpeedFactor => MathF.Max(0.4f, 1f - 0.03f * AccidentStacks(SeaAccident.SquareSail) - 0.02f * AccidentStacks(SeaAccident.Rudder))
        * (Accidents.TryGetValue(SeaAccident.Hooked, out SeaAccident? hook) && hook.Until > GameClock.TickCount64 ? (100 - hook.Amount) / 100f : 1f);

    /// <summary>Cannon hit rating lost to Smoke (-2 a stack, the buff text) and a smoke thrower's cloud (its percent).</summary>
    public int HitPenalty => 2 * AccidentStacks(SeaAccident.Smoke)
        + (Accidents.TryGetValue(SeaAccident.SmokeCloud, out SeaAccident? cloud) && cloud.Until > GameClock.TickCount64 ? cloud.Amount : 0);

    /// <summary>A fleeing raider drops a mine behind it now and then (SeaWorld.Weapons.cs).</summary>
    public long NextMineAt { get; set; }

    /// <summary>When the ship took on its current target (boarding waits for the guns, SeaAiRules.BoardAfterSeconds).</summary>
    public long FightingSince { get; set; }

    private ClientSession? _target;

    public long NextShotAt { get; set; }

    public int RatioHull => Math.Clamp(100 * Hull / Math.Max(1, Definition.Hull), 0, 100);

    public int RatioSail => Math.Clamp(100 * Sail / Math.Max(1, Definition.Sail), 0, 100);

    public int RatioSailors => Math.Clamp(100 * Sailors / Math.Max(1, Definition.Sailors), 0, 100);

    // ---- sailing (SeaWorld.Ai)

    /// <summary>Where the ship is and where it sails (the same dead reckoning as players' ships).</summary>
    public Mover Mover { get; private set; }

    public float HomeX { get; set; }

    public float HomeZ { get; set; }

    public SeaNpcMode Mode { get; set; }

    /// <summary>The player an encounter ship came for (it ignores everyone else and leaves when he escapes).</summary>
    public ClientSession? Owner { get; set; }

    public long NextDecisionAt { get; set; }

    public long NextSteerAt { get; set; }

    public long NextRamAt { get; set; }

    public long NextBoardAt { get; set; }

    /// <summary>A ram charge runs until then (SeaWorld.Ram.cs); 0 when none.</summary>
    public long ChargeUntil { get; set; }

    /// <summary>Grappled: the ship is being hauled alongside until then, the crews fight after (SeaWorld.Ram.cs).</summary>
    public long GrappleUntil { get; set; }

    public long HomeSince { get; set; }

    public long SpawnedAt { get; set; } = GameClock.TickCount64;
    /// <summary>A ship to be boarded that reached her floor (SeaWorld.KeepAfloat): she lies still until boarded.</summary>
    public bool Helpless { get; set; }

    /// <summary>Broadsides fired, legs sailed (diagnostics and tests).</summary>
    public int VolleysFired { get; set; }

    public int Legs { get; set; }

    /// <summary>Waypoints left on the way to the current route point (A* on the sea mask).</summary>
    public Queue<(float X, float Z)> Path { get; } = new();

    public int RouteIndex { get; set; }

    public int RouteStep { get; set; } = 1;

    /// <summary>A world-map ship whose battle is being fought offshore (hidden on the map meanwhile).</summary>
    public bool Engaged { get; set; }

    /// <summary>Chords of the manoeuvre being sailed (ShipManeuver), sent one at a time; the serial stops an old chain.</summary>
    public Queue<ManeuverLeg> Chords { get; } = new();

    public int ChordSerial { get; set; }

    /// <summary>Where the current manoeuvre ends (the leg's destination without one).</summary>
    public (float X, float Z) Goal => Chords.Count > 0 ? (Chords.Last().ToX, Chords.Last().ToZ) : (Mover.DestinationX, Mover.DestinationZ);

    public (float X, float Z) Position => Mover.Now();

    public float X => Mover.Now().X;

    public float Z => Mover.Now().Z;

    public int Heading => Mover.HeadingNow();

    public bool Moving
    {
        get
        {
            if (Chords.Count > 0) return true;
            (float x, float z) = Mover.Now();
            return MathF.Abs(x - Mover.DestinationX) > 0.05f || MathF.Abs(z - Mover.DestinationZ) > 0.05f;
        }
    }

    /// <summary>Puts the ship back at a point, at rest (respawn, instance reset).</summary>
    public void PlaceAt(float x, float z, int heading)
    {
        Mover = new Mover(x, z, 0f, heading);
        Chords.Clear();
        ChordSerial++;
        NextDecisionAt = 0;
        NextSteerAt = 0;
    }

    /// <summary>The 0x27 that shows the ship where it is now, sailing on when it moves.</summary>
    public byte[] PlacePacket()
    {
        (float x, float z) = Mover.Now();
        int heading = Mover.HeadingNow();
        return Moving
            ? ScenePackets.PlaceObject(Definition.Id, x, 0f, z, Mover.DestinationX, Mover.DestinationZ, Mover.Speed, 0, heading, Mover.Heading, Mover.Turn)
            : ScenePackets.PlaceObject(Definition.Id, x, 0f, z, orient: heading);
    }
}

public sealed partial class SeaWorld
{
    private static readonly ConditionalWeakTable<ServerContext, SeaWorld> Worlds = new();
    private static readonly object CannonGate = new();

    private readonly ServerContext _context;
    private readonly Dictionary<int, SeaNpcState> _ships = [];
    private bool _ticking;

    private SeaWorld(ServerContext context)
    {
        _context = context;
        Data = SeaNpcs.Load(context.Settings);
        Combat = SeaContent.Load(context.Settings);
        Random = Combat.Encounters.Seed != 0 ? new Random(Combat.Encounters.Seed) : new Random();
        AddBossCannons();
        foreach (SeaNpcDefinition definition in Data.Ships)
        {
            KeepAfloat(context, definition);
            _ships[definition.Id] = new SeaNpcState(definition);
        }
        if (context.Settings.SeaCombat.Instances) BuildInstances();
    }

    /// <summary>NPC ships start on water: a station or home placed on land, past the scene's water or in a pocket cut off from
    /// the sea is moved to the nearest main water of the scene's sea mask (sailing ships then stay on it, see SeaWorld.Ai).</summary>
    private static void KeepAfloat(ServerContext context, SeaNpcDefinition definition)
    {
        if (!context.Settings.World.Collision) return;
        NavGrid? grid = SceneNavigation.ForMovement(context.Settings.ResourcePath, definition.Scene, atSea: true);
        if (grid == null || !grid.IsWaterLevel || ClientSession.InMainWater(grid, definition.X, definition.Z)) return;
        (float X, float Z)? water = ClientSession.Afloat(grid, definition.X, definition.Z);
        if (water == null) return;
        Log.Debug("Sea", $"{definition.Name} ({definition.Id}) placed on land in scene {definition.Scene}: moved to ({water.Value.X:F1}, {water.Value.Z:F1})");
        (definition.X, definition.Z) = water.Value;
    }

    public SeaData Data { get; }

    /// <summary>seacombat.json: AI rules, encounters, pirate ranks, regions, sea instances, loot.</summary>
    public SeaCombatData Combat { get; }

    /// <summary>Encounter and AI dice (seeded by seacombat.json Encounters.Seed; tests replace it).</summary>
    public Random Random { get; set; }

    public static SeaWorld Of(ServerContext context) => Worlds.GetValue(context, key => new SeaWorld(key));

    public static long Now => GameClock.TickCount64;

    public IEnumerable<SeaNpcState> InScene(int scene, int copy = 0) => _ships.Values.Where(ship => ship.Definition.Scene == scene && ship.Definition.Copy == copy);

    public IEnumerable<SeaNpcState> All => _ships.Values;

    public SeaNpcState? Find(int objectId, int scene, int copy = 0)
        => _ships.TryGetValue(objectId, out SeaNpcState? ship) && ship.Definition.Scene == scene && ship.Definition.Copy == copy ? ship : null;

    public CannonDefinition CannonOf(SeaNpcDefinition definition) => Data.FindCannon(definition.Cannon) ?? Data.DefaultCannon;

    /// <summary>How far a cannon reaches: its designed Range, or with an Elevation the ballistic range of BallSpeed at that
    /// elevation from the gun-port height (Ballistics).</summary>
    public float CannonReach(CannonDefinition cannon) =>
        cannon.Elevation > 0f ? Ballistics.Range(MathF.Max(1f, cannon.BallSpeed), cannon.Elevation * MathF.PI / 180f, Data.Rules.CannonHeight) : cannon.Range;

    /// <summary>
    /// Whether a ball of this cannon can fly from (fx, fz) to (tx, tz) in the scene without meeting land: the flat-aim arc
    /// (Ballistics.Arc) traced through the scene's collision trees (SceneCollision, the GM collision blocks decoded in
    /// OpenVCO.Formats; at sea the islands' hidden "small" hulls). Always true with World.CannonLineOfSight off or when the
    /// scene has no trees.
    /// </summary>
    public bool CannonPathClear(int scene, float fx, float fz, float tx, float tz, CannonDefinition cannon)
    {
        if (!_context.Settings.World.CannonLineOfSight) return true;
        // never load scene geometry under the world lock: the first shots in a scene fly unchecked while it loads
        SceneCollision? collision = SceneCollisionCache.GetIfReady(_context.Settings.ResourcePath, scene);
        if (collision == null || collision.IsEmpty) return true;
        float height = Data.Rules.CannonHeight;
        List<System.Numerics.Vector3> arc = Ballistics.Arc(fx, fz, tx, tz, MathF.Max(1f, cannon.BallSpeed), height)
            ?? [new System.Numerics.Vector3(fx, height, fz), new System.Numerics.Vector3(tx, height, tz)];
        return collision.PathClear(arc);
    }

    /// <summary>Seconds a ball of this cannon flies to a target at the distance: the flatter ballistic aim from the gun-port
    /// height, d / (v0 cos a); beyond the reach (a target that moved away) the time to the farthest point at that speed.</summary>
    public double FlightSeconds(CannonDefinition cannon, float distance)
    {
        float speed = MathF.Max(1f, cannon.BallSpeed);
        float height = Data.Rules.CannonHeight;
        float? time = Ballistics.FlightTime(speed, distance, height);
        if (time != null) return time.Value;
        float max = Ballistics.MaxRange(speed, height);
        return Ballistics.FlightTime(speed, max * 0.999f, height) ?? distance / speed;
    }

    public bool IsSeaNpc(int objectId) => _ships.ContainsKey(objectId);

    /// <summary>Players at sea in a scene and copy (sea battlefields run in copies of their host scene; 0 = the scene itself).</summary>
    public IEnumerable<ClientSession> Sailors(int scene, int copy)
        => _context.World.Sessions.Where(session => session.Scene == scene && session.Copy == copy && session.InWorld && session.AtSea).ToList();

    public IEnumerable<ClientSession> Sailors(SeaNpcDefinition ship) => Sailors(ship.Scene, ship.Copy).Where(session => MaySee(session, ship)).ToList();

    /// <summary>Players at sea in a scene outside its copies.</summary>
    public IEnumerable<ClientSession> Sailors(int scene) => Sailors(scene, 0);

    /// <summary>The boss cannons of seacombat.json join seanpcs.json's list once (the list is shared by every server).</summary>
    private void AddBossCannons()
    {
        lock (CannonGate)
        {
            foreach (CannonDefinition cannon in Combat.Cannons)
            {
                if (Data.FindCannon(cannon.Name) == null) Data.Cannons.Add(cannon);
            }
        }
    }

    public void Later(double seconds, Action action)
    {
        _ = Task.Run(async () =>
        {
            await GameClock.Delay(TimeSpan.FromSeconds(Math.Max(0.05, seconds)));
            lock (_context.World.Sync)
            {
                try
                {
                    action();
                }
                catch (Exception exception)
                {
                    Log.Info("Sea", $"delayed sea action failed: {exception.Message}");
                }
            }
        });
    }

    public void EnsureTicking()
    {
        if (_ticking) return;
        _ticking = true;
        int period = Math.Clamp(Combat.Ai.TickMilliseconds, 100, 2000);
        _ = Task.Run(async () =>
        {
            using var timer = new PeriodicTimer(TimeSpan.FromMilliseconds(period), VoyageCentury.Core.Hosting.GameTimeProvider.Instance);
            while (await timer.WaitForNextTickAsync())
            {
                lock (_context.World.Sync)
                {
                    using WorldHealth.Hold hold = _context.World.Health.Enter("sea tick");
                    try
                    {
                        Tick();
                    }
                    catch (Exception exception)
                    {
                        Log.Info("Sea", $"sea tick failed: {exception.Message}");
                    }
                }
            }
        });
    }

    public void Provoke(SeaNpcState ship, ClientSession attacker)
    {
        if (IsDrifter(ship.Definition)) return;
        attacker.ChooseByHand(ship); // whoever struck first counts (ClientSession.SelfDefence)
        long now = Now;
        if (ship.Target == null || ship.AggroUntil < now) ship.NextShotAt = now + 1500;
        ship.Target = attacker;
        ship.AggroUntil = now + Data.Rules.AggroSeconds * 1000L;
        if (ship.Definition.Sails && ship.Mode != SeaNpcMode.Flee) ship.Mode = SeaNpcMode.Chase;
    }

    public void Forget(ClientSession session)
    {
        foreach (SeaNpcState ship in _ships.Values)
        {
            if (ship.Target == session) ship.Target = null;
        }
    }

    /// <summary>Adds a ship that is not in seanpcs.json (siege barbettes and defenders, encounters, instance fleets) and shows
    /// it to the sailors there.</summary>
    public SeaNpcState Spawn(SeaNpcDefinition definition)
    {
        KeepAfloat(_context, definition);
        PlaceClear(definition);
        var ship = new SeaNpcState(definition);
        _ships[definition.Id] = ship;
        foreach (ClientSession session in Sailors(definition)) session.SendSeaNpc(ship);
        EnsureTicking();
        return ship;
    }

    /// <summary>Removes a spawned ship (end of a siege, an encounter that is over).</summary>
    public void Despawn(int id)
    {
        if (!_ships.Remove(id, out SeaNpcState? ship)) return;
        ship.Gone = true;
        ship.Target = null;
        foreach (ClientSession session in Sailors(ship.Definition))
            session.Send(ScenePackets.RemoveObject(id), $"({ship.Definition.Name} leaves)");
        if (ship.Definition.OriginId != 0) ReleaseOrigin(ship.Definition, sunk: false);
    }

    /// <summary>A ship's hull, sails and crew to everybody sailing with her (after a deck fight).</summary>
    /// <summary>The cursor of a ship at sea: the friendly arrow for an ally or a protected ship of a quest battle, else the gun.</summary>
    public static int SelectStateOf(SeaNpcDefinition definition) =>
        definition.BattleSide == SeaBattleSide.Ally || definition.Protected ? BoardingDirectory.FriendlySelectState : ClientSession.SeaHostileSelectState;

    public void SendShipState(SeaNpcState ship)
    {
        SeaNpcDefinition definition = ship.Definition;
        byte[] state = ScenePackets.ObjectProperties(definition.Id, SeaPackets.Known(new PropertyBag
        {
            ["SelectState"] = IsDrifter(definition) ? ClientSession.PickUpSelectState : SelectStateOf(definition),
            ["RatioShipHP"] = ship.RatioHull,
            ["RatioHP"] = ship.RatioHull,
            ["RatioSailorHP"] = ship.RatioSailors,
            ["S/HP"] = Math.Max(0, ship.Hull),
            ["S/MaxHP"] = definition.Hull,
            ["NumSailor"] = Math.Max(0, ship.Sailors),
            ["NumSailorMax"] = definition.Sailors,
        }));
        foreach (ClientSession session in Sailors(definition)) session.Send(state, $"({definition.Name} after the boarding)");
    }

    public void Sink(SeaNpcState ship)
    {
        if (ship.Dead) return;
        ship.Dead = true;
        ship.Hull = 0;
        ship.Target = null;
        SeaNpcDefinition definition = ship.Definition;
        (float x, float z) = ship.Position;
        ship.PlaceAt(x, z, ship.Heading);
        byte[] stop = ship.PlacePacket();
        byte[] sinking = ScenePackets.ObjectProperties(definition.Id, SeaPackets.Known(new PropertyBag
        {
            ["Dead"] = 1,
            ["RatioShipHP"] = 0,
            ["RatioHP"] = 0,
        }));
        foreach (ClientSession session in Sailors(definition))
        {
            session.Send(stop, $"({definition.Name} stops)");
            session.Send(sinking, $"({definition.Name} sinks)");
        }

        Later(Data.Rules.SinkSeconds, () =>
        {
            if (!ship.Dead) return; // restored meanwhile (instance reset)
            ship.Gone = true;
            foreach (ClientSession session in Sailors(definition))
                session.Send(ScenePackets.RemoveObject(definition.Id), $"({definition.Name} gone)");
            if (definition.Transient && _ships.TryGetValue(definition.Id, out SeaNpcState? current) && current == ship) _ships.Remove(definition.Id);
        });
        if (definition.OriginId != 0) ReleaseOrigin(definition, sunk: true);
        if (definition.Bounty is { } bounty) BountyDirectory.Of(_context).TargetDown(bounty);
        if (definition.RespawnSeconds <= 0 || definition.Transient) return;
        // drawn between RespawnSeconds and RespawnMaxSeconds when a range is given (battlefield pirates)
        int respawn = definition.RespawnMaxSeconds > definition.RespawnSeconds ? Random.Next(definition.RespawnSeconds, definition.RespawnMaxSeconds + 1) : definition.RespawnSeconds;
        Later(Math.Max(Data.Rules.SinkSeconds + 2, respawn), () =>
        {
            // A spawned ship removed meanwhile (siege over) does not come back.
            if (!_ships.TryGetValue(definition.Id, out SeaNpcState? current) || current != ship) return;
            Restore(ship);
            foreach (ClientSession session in Sailors(definition)) session.SendSeaNpc(ship);
            Log.Debug("Sea", $"{definition.Name} returned");
        });
    }

    /// <summary>Afloat again at home with full hull, sails and crew.</summary>
    private static void Restore(SeaNpcState ship)
    {
        SeaNpcDefinition definition = ship.Definition;
        ship.Hull = definition.Hull;
        ship.Sail = definition.Sail;
        ship.Sailors = definition.Sailors;
        ship.Dead = false;
        ship.Gone = false;
        ship.Target = null;
        ship.Accidents.Clear();
        ship.Mode = definition.Sails ? SeaNpcMode.Patrol : SeaNpcMode.Station;
        ship.PlaceAt(ship.HomeX, ship.HomeZ, definition.Heading);
    }

    private long _tick;

    private void Tick()
    {
        long now = Now;
        _tick++;
        var sailors = _context.World.Sessions.Where(session => session.InWorld && session.AtSea).ToList();
        var byScene = sailors.Where(session => session.Copy == 0).GroupBy(session => session.Scene).ToDictionary(group => group.Key, group => group.ToList());
        // AI targets: by scene and copy (a battlefield copy sees only its own captains)
        var bySea = sailors.GroupBy(session => (session.Scene, session.Copy)).ToDictionary(group => group.Key, group => group.ToList());
        // Instance entry first: "You enter X" must come before any shot of its ships (it used to run every 5 s after the AI,
        // so the entry line could follow the sinking).
        TickInstances(byScene, now);
        TickBattlefields(sailors, now);
        TickOpenSea(sailors, now);
        TickQuestBattles(sailors, now);
        TickStorms(byScene, now);
        TickTraffic(byScene, now);
        BoardingDirectory decks = BoardingDirectory.Of(_context);
        if (_tick % 10 == 0)
        {
            foreach (ClientSession session in _context.World.Sessions.Where(s => s.InWorld).ToList()) session.SeaUpkeep();
        }
        foreach (SeaNpcState ship in _ships.Values.ToList())
        {
            if (ship.Dead || ship.Gone) continue;
            // a ship whose crew is fighting on the boarding deck lies still alongside (BoardingDirectory)
            if (decks.Holds(ship)) continue;
            // drifters float where they are and never fight (SeaWorld.Drifters)
            if (IsDrifter(ship.Definition)) continue;
            if (!ship.Definition.Sails)
            {
                StationTick(ship, now);
                continue;
            }
            if (!_context.Settings.SeaCombat.Ai) continue;
            bySea.TryGetValue((ship.Definition.Scene, ship.Definition.Copy), out List<ClientSession>? here);
            // Nobody to see or fight it: a ship waits where it is (a transient one still times out).
            if (here == null && !ship.Definition.Transient) continue;
            if (ship.Definition.Instance.Length > 0) EnsureAfloat(ship.Definition.Scene);
            if (ship.Engaged) continue;
            AiTick(ship, here ?? [], now);
        }
        // random encounters only outside copies (a battlefield copy has its own endless pirates)
        TickEncounters(sailors.Where(session => session.Copy == 0).ToList(), now);
        TickWeapons(byScene, now);
    }

    /// <summary>A ship that holds its station fires back at whoever attacked it while it bears (the 2007 rule before the AI).</summary>
    private void StationTick(SeaNpcState ship, long now)
    {
        if (ship.Target == null) return;
        ClientSession target = ship.Target;
        if (now > ship.AggroUntil || !target.InWorld || !target.AtSea || target.Scene != ship.Definition.Scene || target.Copy != ship.Definition.Copy || target.SeaSunk)
        {
            ship.Target = null;
            return;
        }
        if (now < ship.NextShotAt) return;
        ship.NextShotAt = now + (long)(Math.Max(1f, CannonOf(ship.Definition).ReloadSeconds) * 1000);
        ship.VolleysFired++;
        target.TakeSeaVolley(ship);
    }
}
