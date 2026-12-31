using VoyageCentury.Core.Configuration;
using VoyageCentury.Core.Data;
using VoyageCentury.Core.Logging;
using VoyageCentury.Core.Persistence;
using VoyageCentury.Core.Protocol;
using VoyageCentury.Core.Protocol.Packets;

namespace VoyageCentury.Core.Sessions;

public sealed class MonsterState
{
    public int Hp { get; set; }
    public bool Dead { get; set; }
    public float X { get; set; }
    public float Z { get; set; }
    public bool Fled { get; set; }
    private ClientSession? _target;
    public ClientSession? Target
    {
        get => _target;
        set
        {
            if (value != null && value != _target) (ReachedAt, TrailAt, Owed) = (GameClock.TickCount64, 0, 0f);
            _target = value;
        }
    }

    /// <summary>When it last was at its target, was struck by him or set on him (World.Follow.cs).</summary>
    public long ReachedAt { get; set; }
    /// <summary>The corners of the way it follows, and when it may look for another one (World.Follow.cs).</summary>
    public List<(float X, float Z)>? Way { get; set; }
    public long NextWayAt { get; set; }
    /// <summary>The point of its target's trail it goes for; older ones it has passed (World.Follow.cs). 0 = none yet.</summary>
    public long TrailAt { get; set; }
    /// <summary>Metres it lost at corners and makes up on its next legs (World.Follow.cs).</summary>
    public float Owed { get; set; }

    /// <summary>The monster fights the pet of <see cref="Target"/> (the pet struck it first, docs/pets.md).</summary>
    public bool TargetsPet { get; set; }

    /// <summary>Where the monster faces (tenths of a degree, 0 = +Z, clockwise; the protocol's orient), -1 = as spawned (0).
    /// Set when it turns to the one it fights (World.FaceTarget) or walks off (flees, returns).</summary>
    public int Heading { get; set; } = -1;
    public long NextAttackAt { get; set; }
    public long WalkingUntil { get; set; }

    private float _legFromX, _legFromZ;
    private long _legStart, _legUntil;

    /// <summary>Sets off on a straight leg: X and Z are its end from now on, SeenAt is where the players see it meanwhile.</summary>
    public void StartLeg(float x, float z, long now, long until)
    {
        (_legFromX, _legFromZ, _legStart, _legUntil) = (X, Z, now, until);
        (X, Z, WalkingUntil) = (x, z, until);
    }

    /// <summary>Where the players see the monster at that time: on its way while it walks a leg (StartLeg), else where it stands.</summary>
    public (float X, float Z) SeenAt(long now)
    {
        if (now >= WalkingUntil || WalkingUntil != _legUntil || _legUntil <= _legStart) return (X, Z);
        float t = Math.Clamp((now - _legStart) / (float)(_legUntil - _legStart), 0f, 1f);
        return (_legFromX + (X - _legFromX) * t, _legFromZ + (Z - _legFromZ) * t);
    }

    public bool Pursuing { get; set; }
    /// <summary>A guard that went past its leash (PvpRules.GuardLeash) walks back to its post and sets on nobody until it is there.</summary>
    public bool Leashed { get; set; }
    /// <summary>Next idle wander decision (World.Wander, GameClock.TickCount64); 0 = not scheduled yet.</summary>
    public long NextWanderAt { get; set; }
    /// <summary>A patrolling guard (World.Patrol): on its loop (PatrolS: metres along it, also where it left it for a chase),
    /// the pause at a stop and the looks to either side in it, whether the stop it stands at was held, waits for another patrol.</summary>
    public bool OnRoute { get; set; }
    public float PatrolS { get; set; }
    public long PatrolPauseUntil { get; set; }
    public long PatrolLookAt { get; set; }
    public long PatrolLookBackAt { get; set; }
    public int PatrolLooks { get; set; }
    public int PatrolSide { get; set; }
    public bool PatrolHeld { get; set; }
    public int PatrolWaits { get; set; }
    /// <summary>The leg a patrol walks now (from where, since when), and until when it stands for a captain who talks to it
    /// (World.HoldPatrolForTalk).</summary>
    public float PatrolLegFromX { get; set; }
    public float PatrolLegFromZ { get; set; }
    public long PatrolLegStart { get; set; }
    public long PatrolTalkUntil { get; set; }
    public Dictionary<string, (int Percent, long Until)> Weakened { get; } = [];

    /// <summary>A stun proc: the monster does not strike until then (GameClock.TickCount64).</summary>
    public long StunnedUntil { get; set; }

    /// <summary>Held by Wounding Shot: the monster cannot move (run off) until then (GameClock.TickCount64).</summary>
    public long HeldUntil { get; set; }

    /// <summary>Boss tick (World.TickBosses): next add wave, next area attack, end of the running one (GameClock.TickCount64).</summary>
    public long NextWaveAt { get; set; }
    public long NextAoeAt { get; set; }
    public long AoeUntil { get; set; }
    /// <summary>The storm being gathered: when it breaks (0 = none) and where it is centred.</summary>
    public long AoeCastAt { get; set; }
    public float AoeX { get; set; }
    public float AoeZ { get; set; }
    /// <summary>Next sleep of the boss's target (half a storm cycle after each storm).</summary>
    public long NextSleepAt { get; set; }

    /// <summary>Yellow-name owner: the player whose hit claimed the monster, until OwnedUntil (GameClock.TickCount64); his
    /// team shares the claim (World.ClaimedByOther).</summary>
    public ClientSession? Owner { get; set; }
    public long OwnedUntil { get; set; }

    /// <summary>Counts deaths: a corpse removal or respawn scheduled for an older death does nothing.</summary>
    public int Deaths { get; set; }

    /// <summary>Kills that came back since the run began (RespawnLimit); Exhausted once the limit is used up.</summary>
    public int Respawns { get; set; }
    public bool Exhausted { get; set; }

    /// <summary>The corpse of the last death is still on the ground (removed before the monster is raised again).</summary>
    public bool CorpseShown { get; set; }

    public int WeakenedBy(string what)
        => Weakened.TryGetValue(what, out (int Percent, long Until) entry) && entry.Until > GameClock.TickCount64 ? entry.Percent : 0;
}

public sealed class ServerContext
{
    public ServerContext(EmulatorSettings settings, GameData data, AccountRepository accounts)
    {
        Settings = settings;
        Data = data;
        Accounts = accounts;
        World = new World(this);
    }

    public EmulatorSettings Settings { get; }

    public GameData Data { get; }

    public AccountRepository Accounts { get; }

    public World World { get; }

    /// <summary>What clients that cannot draw our own models are sent instead (ClientSession.Send).</summary>
    public ItemModelFallbacks ItemModels => _itemModels ??= ItemModelFallbacks.Load(Settings.Resolve(Path.Combine("data", "game", ItemModelFallbacks.File)));

    private ItemModelFallbacks? _itemModels;

    /// <summary>The numbers achievements count (docs/design/achievements.md).</summary>
    public AchievementMeasures Achievements => _achievements ??= new AchievementMeasures(Data, Settings);

    private AchievementMeasures? _achievements;
}

public sealed partial class World
{
    private readonly ServerContext _context;
    private readonly List<ClientSession> _sessions = [];
    /// <summary>Monster states by (definition id, instance copy): copy 0 is the shared world, instance copies
    /// (InstanceDirectory) get their own states, so each team fights its own population.</summary>
    private readonly Dictionary<(int Id, int Copy), MonsterState> _monsters = [];
    /// <summary>Players get object ids from here; ids below are content (hand-made NPCs and monsters &lt; 1000, generated
    /// scene links 50000+, NPCs 20000+, monsters 100000+; see tools/OpenVCO.ContentGen).</summary>
    public const int FirstSessionObjectId = 1_000_000;

    private int _nextObjectId = FirstSessionObjectId;
    private long _tick;
    private int _hour = -1;

    public World(ServerContext context) => _context = context;

    public object Sync { get; } = new();

    /// <summary>Who holds <see cref="Sync"/> and for how long (the health line once a minute).</summary>
    public WorldHealth Health { get; } = new();

    /// <summary>Port market pressure (supply and demand) shared by all players.</summary>
    public MarketState Market { get; } = new();

    public IReadOnlyList<ClientSession> Sessions => _sessions;

    public int NextObjectId() => Interlocked.Increment(ref _nextObjectId);

    public void Add(ClientSession session)
    {
        if (!_sessions.Contains(session)) _sessions.Add(session);
    }

    public void Remove(ClientSession session) => _sessions.Remove(session);

    public IEnumerable<ClientSession> InScene(int scene) => _sessions.Where(session => session.Scene == scene && session.InWorld).ToList();

    /// <summary>Players in one copy of a scene (copy 0: the shared world).</summary>
    public IEnumerable<ClientSession> InScene(int scene, int copy)
        => _sessions.Where(session => session.Scene == scene && session.Copy == copy && session.InWorld).ToList();

    /// <summary>Who is told of a monster: everybody in its scene copy, for a private bounty target only those who may see it.</summary>
    public IEnumerable<ClientSession> Witnesses(MonsterDefinition definition, int copy)
        => definition.Bounty == null ? InScene(definition.Scene, copy) : InScene(definition.Scene, copy).Where(definition.Bounty.Sees).ToList();

    public MonsterState Monster(MonsterDefinition definition, int copy = 0)
    {
        if (!_monsters.TryGetValue((definition.Id, copy), out MonsterState? state))
            _monsters[(definition.Id, copy)] = state = new MonsterState { Hp = definition.Hp, X = definition.X, Z = definition.Z, Heading = definition.Facing, Dead = definition.SummonedBy.Length > 0 || (definition.OnlyCopy != 0 && definition.OnlyCopy != copy) ||
                (definition.Scene == InstanceDirectory.Vault && InstanceDirectory.Of(_context).Copy(copy)?.Definition.Key == "hurricane") ||
                (copy != 0 && InstanceDirectory.Of(_context).Absent(definition, copy)) };
        return state;
    }

    /// <summary>Forgets every monster state of an instance copy (the copy is reset or closed).</summary>
    public void ForgetCopy(int copy)
    {
        if (copy == 0) return;
        foreach ((int Id, int Copy) key in _monsters.Keys.Where(key => key.Copy == copy).ToList()) _monsters.Remove(key);
        _rescues.Remove(copy);
        RoomDirectory.Of(_context).Forget(copy);
    }

    /// <summary>Living monsters of one copy of a scene.</summary>
    public int Alive(int scene, int copy)
        => _context.Data.Monsters.InScene(scene).Count(m => m.Bounty == null && !Monster(m, copy).Dead);

    public void Provoke(MonsterDefinition definition, ClientSession attacker)
    {
        MonsterState state = Monster(definition, attacker.Copy);
        if (state.Dead || state.Fled || !attacker.MaySee(definition)) return;
        // the blow counts, not whether it lands: against a player the attack itself turns the name pink too (OnAttackInitiated)
        if (definition.Guard) attacker.OffendGuards(definition);
        long now = GameClock.TickCount64;
        if (state.Target == null)
        {
            state.NextAttackAt = now + _context.Data.Rules.Combat.MonsterAttackMilliseconds / 2;
            state.TargetsPet = false;
        }
        else if (state.Target != attacker && Following.Follows(definition) && now - state.ReachedAt > 1000L * Following.TurnSeconds)
        {
            // it runs after one it does not get at: whoever strikes it meanwhile has it
            state.Target = attacker;
            state.TargetsPet = false;
        }
        state.Target ??= attacker;
        if (state.Target == attacker) state.ReachedAt = now;
        if (now >= state.StunnedUntil) FaceTarget(definition, state, attacker.Copy);
    }

    /// <summary>Tenths of a degree a monster may be off the one it fights before it turns again [server]: small steps of a
    /// player circling it are not sent every second.</summary>
    public const int FaceToleranceTenths = 100;

    /// <summary>Heading from (fromX, fromZ) to (x, z) in tenths of a degree (0 = +Z, clockwise), null on the same spot.</summary>
    public static int? HeadingTo(float fromX, float fromZ, float x, float z)
    {
        float dx = x - fromX, dz = z - fromZ;
        if (dx * dx + dz * dz <= 1e-6f) return null;
        double tenths = Math.Atan2(dx, dz) * 1800.0 / Math.PI;
        return (int)Math.Round(tenths < 0 ? tenths + 3600.0 : tenths) % 3600;
    }

    /// <summary>
    /// The monster turns to face the player it fights: when it is provoked, and each tick while it holds him (so it keeps
    /// facing a player who steps round it, and strikes towards him). The 0.70 client turns no one by itself on an attack clip
    /// (GameProj DSceneMan::Network_Message hands 0x11/0x12 to the object, which only plays the clip): the heading comes from
    /// the server, as a standing 0x2a placement, which the client swings to (OpenVCO: at 720 degrees a second). Sends nothing
    /// when it already faces him within FaceToleranceTenths. True when it turned.
    /// </summary>
    public bool FaceTarget(MonsterDefinition definition, MonsterState state, int copy)
    {
        if (state.Dead || GameClock.TickCount64 < state.WalkingUntil || state.Target?.Mover is not { } mover) return false;
        (float x, float z) = mover.Now();
        if (HeadingTo(state.X, state.Z, x, z) is not { } heading) return false;
        if (state.Heading >= 0)
        {
            int off = Math.Abs(heading - state.Heading) % 3600;
            if (Math.Min(off, 3600 - off) < FaceToleranceTenths) return false;
        }
        state.Heading = heading;
        byte[] turn = ScenePackets.PlaceObject(definition.Id, state.X, definition.Y, state.Z, orient: heading);
        foreach (ClientSession session in Witnesses(definition, copy)) session.Send(turn, "(monster turns)");
        return true;
    }

    /// <summary>The heading a monster is shown with: towards the player it fights (a guardian or a boss's add that rises
    /// with a target already faces him), else where it last turned.</summary>
    public int HeadingOf(MonsterState state)
    {
        if (!state.Dead && state.Target?.Mover is { } mover)
        {
            (float x, float z) = mover.Now();
            if (HeadingTo(state.X, state.Z, x, z) is { } heading) state.Heading = heading;
        }
        return Math.Max(0, state.Heading);
    }

    public GameTime Time => GameTime.Now(_context.Data.Rules.Clock);

    /// <summary>Seconds before a killed open-world monster returns: its own generated timer (the gaps3 stopwatch rows, else tier
    /// and level band), else the configured World.RespawnSeconds. The lower end of a range.</summary>
    public int RespawnSeconds(MonsterDefinition definition)
        => definition.RespawnSeconds > 0 ? definition.RespawnSeconds : _context.Settings.World.RespawnSeconds;

    /// <summary>The respawn delay of one death: drawn between RespawnSeconds and RespawnMaxSeconds, then shortened by the players
    /// in the scene (each beyond the first takes RespawnPercentPerExtraPlayer off, never below RespawnMinPercent).</summary>
    public double RespawnDelaySeconds(MonsterDefinition definition, int players, Random? random = null)
    {
        int low = RespawnSeconds(definition);
        double seconds = definition.RespawnMaxSeconds > low ? low + (random ?? Random.Shared).NextDouble() * (definition.RespawnMaxSeconds - low) : low;
        CombatRuleSet rules = _context.Data.Rules.Combat;
        int percent = Math.Max(rules.RespawnMinPercent, 100 - rules.RespawnPercentPerExtraPlayer * Math.Max(0, players - 1));
        return seconds * Math.Min(100, percent) / 100.0;
    }

    /// <summary>Seconds a corpse of this monster stays: its own CorpseSeconds, else the rule.</summary>
    public int CorpseSeconds(MonsterDefinition definition)
        => definition.CorpseSeconds > 0 ? definition.CorpseSeconds : Math.Max(0, _context.Data.Rules.Combat.CorpseSeconds);

    /// <summary>
    /// A monster died: its corpse stays CorpseSeconds (HP 0, Dead, the death clip and the die0 pose held), then it is removed;
    /// an open-world monster returns after its respawn delay (instance copies keep their dead until the copy resets, except the
    /// RespawnInCopies spots until their RespawnUntil monster falls; summoned adds never return; a RespawnLimit spot rests once
    /// the limit is used up, until its scene has been empty for RespawnRunResetMinutes).
    /// </summary>
    public void ScheduleRespawn(MonsterDefinition definition, int copy = 0)
    {
        MonsterState state = Monster(definition, copy);
        int death = ++state.Deaths;
        int players = InScene(definition.Scene, copy).Count();
        bool returns = definition.SummonedBy.Length == 0 && (copy == 0 || definition.RespawnInCopies) && !RespawnStopped(definition, copy);
        if (returns && definition.RespawnLimit > 0 && state.Respawns >= definition.RespawnLimit)
        {
            state.Exhausted = true;
            returns = false;
        }
        double delay = returns ? RespawnDelaySeconds(definition, players) : double.MaxValue;
        int corpse = CorpseSeconds(definition);
        double removeAt = Math.Min(corpse, delay);
        if (removeAt <= 0) RemoveCorpse(definition, copy);
        else
        {
            ShowCorpse(definition, copy);
            _ = Task.Run(async () =>
            {
                await GameClock.Delay(TimeSpan.FromSeconds(removeAt));
                lock (Sync)
                    if (_monsters.TryGetValue((definition.Id, copy), out MonsterState? now) && now.Dead && now.Deaths == death) RemoveCorpse(definition, copy);
            });
        }
        if (!returns) return;
        _ = Task.Run(async () =>
        {
            await GameClock.Delay(TimeSpan.FromSeconds(delay));
            lock (Sync)
            {
                // The copy was reset or closed meanwhile, the spot was raised by something else, or its boss fell.
                if (!_monsters.TryGetValue((definition.Id, copy), out MonsterState? now) || !now.Dead || now.Deaths != death) return;
                if (copy != 0 && RespawnStopped(definition, copy)) return;
                Respawn(definition, now, copy);
            }
            Log.Debug("World", $"{definition.Name} returned");
        });
    }

    /// <summary>True once the monster whose death stops this spot's returns (RespawnUntil: Harold VII) is dead in this copy.</summary>
    private bool RespawnStopped(MonsterDefinition definition, int copy)
        => definition.RespawnUntil.Length > 0 && _context.Data.Monsters.InScene(definition.Scene).Any(m =>
               m.Name.Equals(definition.RespawnUntil, StringComparison.OrdinalIgnoreCase) && Monster(m, copy).Dead);

    private void Respawn(MonsterDefinition definition, MonsterState state, int copy)
    {
        state.Hp = definition.Hp;
        state.Dead = false;
        state.Fled = false;
        state.Pursuing = false;
        state.WalkingUntil = 0;
        state.Target = null;
        state.Owner = null;
        state.OwnedUntil = 0;
        state.X = definition.X;
        state.Z = definition.Z;
        state.Heading = definition.Facing;
        state.OnRoute = false;
        state.PatrolHeld = false;
        state.PatrolPauseUntil = 0;
        state.Weakened.Clear();
        state.Respawns++;
        ClearCorpse(definition, copy);
        foreach (ClientSession session in Witnesses(definition, copy))
            session.SendMonster(definition, "(monster returns)");
    }

    /// <summary>Removes a corpse still on the ground before the monster is raised again (respawn, boss wave, event).</summary>
    public void ClearCorpse(MonsterDefinition definition, int copy)
    {
        if (_monsters.TryGetValue((definition.Id, copy), out MonsterState? state) && state.CorpseShown) RemoveCorpse(definition, copy);
    }

    private void ShowCorpse(MonsterDefinition definition, int copy)
    {
        MonsterState state = Monster(definition, copy);
        state.CorpseShown = true;
        byte[] dead = ScenePackets.ObjectProperties(definition.Id, new PropertyBag { ["HP"] = 0, ["RatioHP"] = 0, ["Dead"] = 1 });
        int deathClip = _context.Data.Actions.IndexOf("403"); // die0: the fall (0.70 .ani: crab 105-209)
        foreach (ClientSession session in Witnesses(definition, copy))
        {
            session.Send(dead, "(corpse)");
            if (deathClip >= 0) session.Send(ScenePackets.PlayAction(definition.Id, deathClip), "(death clip)");
        }
        // A 0x11 action plays once and the client returns to idle: the lying pose (death0, ActGroup code 101, the one-frame
        // pose at the fall's last frame) is held through the action field of 0x2a PlaceObject once the clip is over, like the
        // seated loop (ClientSession.HoldSitting).
        int lying = _context.Data.Actions.IndexOf("101");
        if (lying < 0) return;
        int death = state.Deaths;
        _ = Task.Run(async () =>
        {
            await GameClock.Delay(CorpsePoseMilliseconds);
            lock (Sync)
            {
                if (!_monsters.TryGetValue((definition.Id, copy), out MonsterState? now) || !now.Dead || now.Deaths != death) return;
                byte[] pose = ScenePackets.PlaceObject(definition.Id, now.X, definition.Y, now.Z, action: lying, orient: Math.Max(0, now.Heading));
                foreach (ClientSession session in Witnesses(definition, copy)) session.Send(pose, "(corpse pose)");
            }
        });
    }

    /// <summary>Length of the death clip before the lying pose is held [server].</summary>
    public const int CorpsePoseMilliseconds = 1500;

    private void RemoveCorpse(MonsterDefinition definition, int copy)
    {
        if (_monsters.TryGetValue((definition.Id, copy), out MonsterState? state)) state.CorpseShown = false;
        foreach (ClientSession session in Witnesses(definition, copy))
        {
            session.Send(ScenePackets.RemoveObject(definition.Id), "(monster dies)");
            session.ExpireSpoils(definition.Id, copy); // the spoils window's items of this corpse go with it
        }
    }

    /// <summary>Spots whose RespawnLimit is used up return when their scene has had no players for RespawnRunResetMinutes.</summary>
    private void TickExhausted()
    {
        long now = GameClock.TickCount64;
        var occupied = _sessions.Where(s => s.InWorld).Select(s => (s.Scene, s.Copy)).ToHashSet();
        foreach ((int Scene, int Copy) key in occupied) _sceneSeen[key] = now;
        long reset = _context.Data.Rules.Combat.RespawnRunResetMinutes * 60_000L;
        foreach (((int id, int copy), MonsterState state) in _monsters)
        {
            if (!state.Exhausted || !_context.Data.Monsters.TryGetValue(id, out MonsterDefinition? definition)) continue;
            if (now - _sceneSeen.GetValueOrDefault((definition.Scene, copy), 0) < reset) continue;
            state.Exhausted = false;
            if (state.Dead) Respawn(definition, state, copy);
            state.Respawns = 0;
        }
    }

    private readonly Dictionary<(int Scene, int Copy), long> _sceneSeen = [];

    /// <summary>True when another player (not of the attacker's team) holds the yellow-name claim on this monster.</summary>
    public bool ClaimedByOther(MonsterState state, ClientSession attacker)
    {
        ClientSession? owner = state.Owner;
        if (owner == null || owner == attacker || GameClock.TickCount64 >= state.OwnedUntil) return false;
        if (!owner.InWorld || owner.Scene != attacker.Scene || owner.Copy != attacker.Copy) return false;
        return attacker.Team == null || owner.Team != attacker.Team;
    }

    /// <summary>A hit by the claim holder (or a free hit) renews the claim for OwnershipSeconds.</summary>
    public void Claim(MonsterState state, ClientSession attacker)
    {
        if (ClaimedByOther(state, attacker)) return;
        state.Owner = attacker;
        state.OwnedUntil = GameClock.TickCount64 + _context.Data.Rules.Combat.OwnershipSeconds * 1000L;
    }

    public ClientSession? FindPlayer(string name)
        => _sessions.FirstOrDefault(session => session.Name.Equals(name, StringComparison.OrdinalIgnoreCase));

    public void StartTicking(CancellationToken cancellationToken)
    {
        _ = Task.Run(async () =>
        {
            using var timer = new PeriodicTimer(TimeSpan.FromSeconds(1), VoyageCentury.Core.Hosting.GameTimeProvider.Instance);
            try
            {
                while (await timer.WaitForNextTickAsync(cancellationToken))
                {
                    lock (Sync)
                    {
                        using WorldHealth.Hold hold = Health.Enter("world tick");
                        Tick();
                    }
                }
            }
            catch (OperationCanceledException)
            {
            }
        }, cancellationToken);
        _ = Task.Run(async () =>
        {
            using var timer = new PeriodicTimer(TimeSpan.FromMilliseconds(CombatTickMilliseconds), VoyageCentury.Core.Hosting.GameTimeProvider.Instance);
            try
            {
                while (await timer.WaitForNextTickAsync(cancellationToken))
                {
                    lock (Sync)
                    {
                        using WorldHealth.Hold hold = Health.Enter("combat tick");
                        TickCombat();
                    }
                }
            }
            catch (OperationCanceledException)
            {
            }
        }, cancellationToken);
    }

    /// <summary>Period of the land auto-attack clock (approach and swings at the weapon's pace).</summary>
    public const int CombatTickMilliseconds = 250;

    private void TickCombat()
    {
        try
        {
            ArenaDirectory.Of(_context).TickCountDowns();
        }
        catch (Exception exception)
        {
            Log.Error("Arena", exception);
        }
        foreach (ClientSession session in _sessions.ToList())
        {
            if (session.AutoAttackTarget == 0 && !session.Gathering && !session.LootPending && !session.SpoilsNeedRoom && !session.GroundPickPending && session.SeaAutoFireTarget == 0 && session.SeaAutoFirePlayer == null && !session.AutoBattery && !session.FishingNetOut && !session.OceanPursuing) continue;
            try
            {
                session.TickAutoAttack();
                session.TickAutoGather();
                session.TickLootWalk();
                session.TickSpoilsRoom();
                session.TickGroundPick();
                session.TickSeaAutoFire();
                session.TickAutoBatteries();
                session.TickOceanPursuit();
                session.TickFishingNet();
            }
            catch (Exception exception)
            {
                Log.Error(session.Tag, exception);
            }
        }
    }

    private void Tick()
    {
        _tick++;
        foreach (ClientSession session in _sessions.ToList())
        {
            try
            {
                session.TickSecond(_tick);
            }
            catch (Exception exception)
            {
                Log.Error(session.Tag, exception);
            }
        }
        TickClock();
        TickWind();
        try
        {
            CityWeather.Of(_context).Tick(this);
        }
        catch (Exception exception)
        {
            Log.Error("Weather", exception);
        }
        using (Health.Enter("world tick: monsters"))
            TickMonsters();
        RememberLooks();
        if (_tick % 5 == 0) TickExhausted();
        try
        {
            TickBosses();
            TickMayanRescue();
        }
        catch (Exception exception)
        {
            Log.Error("Boss", exception);
        }
        try
        {
            SiegeDirectory.Of(_context).Tick();
        }
        catch (Exception exception)
        {
            Log.Error("Siege", exception);
        }
        try
        {
            BoardingDirectory.Of(_context).Tick();
        }
        catch (Exception exception)
        {
            Log.Error("Boarding", exception);
        }
        try
        {
            BountyDirectory.Of(_context).Tick();
            InstanceDirectory.Of(_context).Tick();
            RoomDirectory.Of(_context).Tick();
            OverlandDirectory.Of(_context).Tick();
            ArenaDirectory.Of(_context).Tick();
            ColonyDirectory.Of(_context).Tick();
            BoatRaceDirectory.Of(_context).Tick();
            FarmDirectory.Of(_context).Tick();
            GroundDirectory.Of(_context).Tick();
            SaveWarning.Of(_context).Tick();
            FleetBattleDirectory.Of(_context).Tick();
            EventDirectory.Of(_context).Tick();
            if (_tick % 60 == 0) Systems070Directory.Of(_context).TickFleets();
        }
        catch (Exception exception)
        {
            Log.Error("Instance", exception);
        }
        if (_tick % Math.Max(1, _context.Data.Rules.Character.RegenerationSeconds) != 0) return;
        foreach (((int id, int copy), MonsterState state) in _monsters)
        {
            // a deck actor whose fight is over is gone from the definitions; deck actors do not heal mid-fight
            if (!_context.Data.Monsters.TryGetValue(id, out MonsterDefinition? definition) || BoardingDirectory.IsDeckActor(definition)) continue;
            if (state.Target is { } target && (!target.InWorld || target.Scene != definition.Scene)) state.Target = null;
            if (state.Dead || state.Target != null || state.Hp >= definition.Hp) continue;
            // a dungeon monster that gave up a chase does not recover before it is home (BBO never showed one recover)
            if (state.Pursuing && Following.Follows(definition)) continue;
            state.Hp = Math.Min(definition.Hp, state.Hp + Math.Max(1, definition.Hp / 10));
            byte[] update = ScenePackets.ObjectProperties(id, new PropertyBag
            {
                ["HP"] = state.Hp,
                ["RatioHP"] = 100 * state.Hp / Math.Max(1, definition.Hp),
            });
            foreach (ClientSession session in Witnesses(definition, copy)) session.Send(update, "(monster recovers)");
            if (state.Fled && state.Hp >= definition.Hp) Walk(definition, state, definition.X, definition.Z, fled: false, copy);
        }
    }

    /// <summary>The high seas' wind drifts (SeaWind): whoever sails there sees the new wind, and a ship under way goes on at
    /// her new speed.</summary>
    private void TickWind()
    {
        List<int> changed = SeaWind.Of(_context).Tick();
        if (changed.Count == 0) return;
        foreach (ClientSession session in _sessions.ToList())
        {
            if (!session.InWorld || !session.AtSea || !changed.Contains(session.Scene)) continue;
            try
            {
                session.OnWindChanged(Time);
            }
            catch (Exception exception)
            {
                Log.Error(session.Tag, exception);
            }
        }
    }

    private void TickClock()
    {
        GameTime time = Time;
        if (time.Hour == _hour) return;
        bool first = _hour < 0;
        _hour = time.Hour;
        if (first) return;
        foreach (ClientSession session in _sessions.ToList()) session.SendSceneState(time);
    }

    private void TickMonsters()
    {
        CombatRuleSet rules = _context.Data.Rules.Combat;
        long now = GameClock.TickCount64;
        TickTrails();
        foreach (IGrouping<(int Scene, int Copy), ClientSession> scene in _sessions.Where(session => session.InWorld && !session.AtSea).GroupBy(session => (session.Scene, session.Copy)).ToList())
        {
            List<ClientSession> everybody = scene.Where(session => session.Hp > 0).ToList();
            int copy = scene.Key.Copy;
            foreach (MonsterDefinition definition in _context.Data.Monsters.InScene(scene.Key.Scene))
            {
                // a deck fight's sailors follow their captain's order (BoardingDirectory), not the land monster AI
                if (BoardingDirectory.IsDeckSailor(definition)) continue;
                List<ClientSession> players = definition.Bounty is { } bounty ? everybody.Where(bounty.Sees).ToList() : everybody;
                bool hostile = definition.RoomEnemy == null ? definition.Aggressive : RoomDirectory.Of(_context).Hostile(definition, copy);
                if (!hostile && !definition.Guard && !_monsters.ContainsKey((definition.Id, copy)) && !Wanders(definition)) continue;
                MonsterState state = Monster(definition, copy);
                if (state.Dead || now < state.WalkingUntil) continue;
                bool follows = rules.Follow.Follows(definition);
                if (state.Target is { } held && (!players.Contains(held) || (follows ? GivesUp(definition, state, held, now)
                    : Apart(state, held) > (definition.Guard ? _context.Data.Rules.Pvp.GuardPursuit : rules.MonsterReach) || !Reaches(definition, state, held))))
                {
                    state.Target = null;
                    state.Way = null;
                }
                // a guard lets go of a captain who is no longer marked (repented, confessed, arrested) and of one it chased past
                // its leash: it walks back to its post and sets on nobody on the way (docs/research/town-guards.md)
                if (definition.Guard)
                {
                    if (state.Target is { } chased && !chased.WantedByGuards(definition)) state.Target = null;
                    if (state.Target != null && Leash(definition, state) > _context.Data.Rules.Pvp.GuardLeash)
                    {
                        state.Target = null;
                        state.Leashed = true;
                    }
                    if (state.Leashed && (!state.Pursuing || Leash(definition, state) < 1f)) state.Leashed = false;
                    if (state.Leashed) state.Pursuing = true;
                }
                // a city guard sets on a notorious captain or an enemy of its nation in sight (CityGuards)
                if (state.Target == null && definition.Guard && !state.Leashed)
                {
                    float sight = _context.Data.Rules.Pvp.GuardSight;
                    state.Target = players.Where(player => player.WantedByGuards(definition) && Apart(state, player) <= sight && Reaches(definition, state, player))
                        .MinBy(player => Apart(state, player));
                    if (state.Target != null)
                    {
                        state.NextAttackAt = now + rules.MonsterAttackMilliseconds / 2;
                        state.Target.GuardsSetOn(definition);
                        state.Target.SwiftStrideFightBegins();
                    }
                }
                else if (state.Target == null && hostile && !state.Fled)
                {
                    // the look takes the stretch run since the last one (World.SwiftStride.cs): a fast runner is seen too
                    // one on its way home from a chase leaves a captain alone who has just come in or stood up again
                    List<ClientSession> near = players.Where(player => !(follows && state.Pursuing && now < player.CalmUntil)).Where(player => definition.RoomEnemy is { Sight: not null } watch ? Sees(watch, definition, state, player)
                        : NoticesPassing(definition, state, player, rules.AggroRadius)).ToList();
                    state.Target = definition.TargetLowestHp ? near.MinBy(player => player.Hp) : near.MinBy(player => Apart(state, player) * player.ThreatDistance);
                    if (state.Target != null)
                    {
                        state.NextAttackAt = now + rules.MonsterAttackMilliseconds / 2;
                        state.Target.SwiftStrideFightBegins();
                    }
                }
                // AI target priority 血少 (2005 17173 table): in a fight the monster turns on the lowest-HP player in reach.
                else if (state.Target != null && definition.TargetLowestHp && !state.Fled
                         && players.Where(player => Apart(state, player) <= rules.AggroRadius && Reaches(definition, state, player)).MinBy(player => player.Hp) is { } weakest
                         && weakest.Hp < state.Target.Hp)
                    state.Target = weakest;
                if (state.Target == null)
                {
                    state.TargetsPet = false;
                    if (state.Pursuing && !state.Fled && now >= state.StunnedUntil && now >= state.HeldUntil)
                    {
                        if (follows) StepHome(definition, state, copy, now);
                        else
                        {
                            (float homeX, float homeZ) = Home(definition, state);
                            StepTowards(definition, state, homeX, homeZ, copy, returning: true);
                        }
                    }
                    else if (definition.Patrol != null) Patrol(definition, state, copy, now);
                    else if (Wanders(definition)) Wander(definition, state, copy, now);
                    continue;
                }
                if (definition.Flees && !state.Fled && now >= state.HeldUntil && 100 * state.Hp < definition.Hp * rules.FleeHpPercent)
                {
                    (float x, float z) = state.Target.Mover!.Now();
                    float dx = state.X - x;
                    float dz = state.Z - z;
                    float length = MathF.Max(0.1f, MathF.Sqrt(dx * dx + dz * dz));
                    state.Target = null;
                    float fx = state.X + dx / length * rules.FleeDistance, fz = state.Z + dz / length * rules.FleeDistance;
                    // never flee into a rock or a wall: stop at the last open ground on the way (the monsters' walk grid, which
                    // also bounds the sea-level island scenes players walk unchecked)
                    if (GroundOf(definition.Scene, copy)?.Grid is { } grid && grid.IsWalkable(state.X, state.Z))
                        (fx, fz) = grid.ClipToOpen(state.X, state.Z, fx, fz);
                    Walk(definition, state, fx, fz, fled: true, copy);
                    continue;
                }
                // Aggro and pursuit distances are not melee reach. Close the gap before
                // swinging and wait for the movement packet to finish on the client.
                if (!CanStrike(definition, state, state.Target) && !(now >= state.NextAttackAt && CanShoot(definition, state, state.Target)))
                {
                    if (now >= state.StunnedUntil && now >= state.HeldUntil)
                    {
                        if (follows)
                        {
                            StepAfter(definition, state, state.Target, copy, now);
                            if (now >= state.WalkingUntil) FaceTarget(definition, state, copy);
                            continue;
                        }
                        var target = TargetPosition(state, state.Target);
                        StepTowards(definition, state, target.X, target.Z, copy, returning: false);
                    }
                    continue;
                }
                // it keeps facing the one it fights (a stunned monster does not turn)
                if (now >= state.StunnedUntil) FaceTarget(definition, state, copy);
                if (now < state.NextAttackAt)
                {
                    MakeRoom(definition, state, state.Target, copy, now);
                    continue;
                }
                state.NextAttackAt = CombatRules.NextBlowAt(state.NextAttackAt, now, CombatRules.MonsterAttackMilliseconds(rules, definition));
                try
                {
                    state.Target.TakeMonsterHit(definition, state);
                }
                catch (Exception exception)
                {
                    Log.Error(state.Target?.Tag ?? "World", exception);
                }
            }
        }
    }

    private static (float X, float Z) TargetPosition(MonsterState state, ClientSession player)
        => state.TargetsPet && player.ActivePet != null ? player.PetPosition : player.Mover!.Now();

    internal bool CanStrike(MonsterDefinition definition, MonsterState state, ClientSession player)
        => InReach(definition, state, player, definition.Reach > 0 ? definition.Reach : _context.Data.Rules.Combat.MeleeReach);

    /// <summary>Whether a monster with a gun can shoot at him: it stands, he is within its range and nothing is between them.</summary>
    internal bool CanShoot(MonsterDefinition definition, MonsterState state, ClientSession player)
        => definition.ShotPercent > 0 && InReach(definition, state, player, MonsterDefinition.ShotReach);

    private bool InReach(MonsterDefinition definition, MonsterState state, ClientSession player, float reach)
    {
        if (player.Mover == null || state.Dead || GameClock.TickCount64 < state.WalkingUntil) return false;
        var (x, z) = TargetPosition(state, player);
        float dx = x - state.X, dz = z - state.Z;
        if (dx * dx + dz * dz > reach * reach) return false;
        var grid = GroundOf(definition.Scene, player.Copy)?.Grid;
        return grid == null || !grid.IsWalkable(state.X, state.Z) || !grid.IsWalkable(x, z)
            || grid.LineOfSight(state.X, state.Z, x, z);
    }

    /// <summary>How near a monster comes to the one it fights. A creature of ours with a long head halts farther off (OwnAnimals.Halt), always
    /// well inside its reach, so it strikes from there as from the usual place.</summary>
    public static float HaltGap(MonsterDefinition definition, CombatRuleSet rules)
    {
        float reach = definition.Reach > 0 ? definition.Reach : rules.MeleeReach;
        return Math.Max(definition.Reach > 0 ? reach * 0.8f : reach * 0.6f, Math.Min(OwnAnimals.Halt(definition.Model), reach * 0.9f));
    }

    // One unobstructed leg per monster tick. Stop short of the target instead of
    // stacking on top of it. Follow the walk patch around obstacles on the way home too.
    private void StepTowards(MonsterDefinition definition, MonsterState state, float x, float z, int copy, bool returning)
    {
        var rules = _context.Data.Rules.Combat;
        float gap = returning ? 0f : HaltGap(definition, rules);
        var grid = GroundOf(definition.Scene, copy)?.Grid;
        if (grid != null && grid.IsWalkable(state.X, state.Z) && grid.IsWalkable(x, z) && !grid.LineOfSight(state.X, state.Z, x, z))
        {
            var path = grid.FindPath(state.X, state.Z, x, z, maxExpanded: 2048);
            if (path == null || path.Count == 0) return;
            (x, z) = path[0];
            gap = 0;
        }
        float dx = x - state.X, dz = z - state.Z;
        float distance = MathF.Sqrt(dx * dx + dz * dz);
        float speed = Math.Max(0.1f, rules.MonsterChaseSpeed);
        float step = Math.Min(distance - gap, speed * 0.95f);
        if (step <= 0.01f) { if (returning) state.Pursuing = false; return; }
        float tx = state.X + dx * step / distance, tz = state.Z + dz * step / distance;
        if (!returning && gap > 0 && !BoardingDirectory.IsDeckSailor(definition))
        {
            (float ox, float oz) = OwnGround(definition, state, (tx, tz), (x, z), copy, grid);
            if (ox != tx || oz != tz) (tx, tz, step) = (ox, oz, MathF.Sqrt((ox - state.X) * (ox - state.X) + (oz - state.Z) * (oz - state.Z)));
        }
        if (grid != null && grid.IsWalkable(state.X, state.Z) && !grid.LineOfSight(state.X, state.Z, tx, tz)) return;
        int heading = HeadingTo(state.X, state.Z, tx, tz) ?? 0;
        var move = ScenePackets.PlaceObject(definition.Id, state.X, definition.Y, state.Z, tx, tz, speed,
            ProtocolConstants.RunAction, heading);
        foreach (var session in Witnesses(definition, copy))
            session.Send(move, returning ? "(monster returns)" : "(monster pursues)");
        state.Heading = heading;
        long now = GameClock.TickCount64;
        state.StartLeg(tx, tz, now, now + (long)Math.Ceiling(1000 * step / speed));
        (float homeX, float homeZ) = Home(definition, state);
        state.Pursuing = !returning || Math.Abs(tx - homeX) + Math.Abs(tz - homeZ) > 0.01f;
    }

    /// <summary>
    /// Where this leg of a monster in the open country, a boss or an expedition's enemy ends so that it does not stand in another (the dungeons'
    /// followers: PlaceRound): where it would end anyway, or beside the
    /// others on the same circle round the one they fight, a little wider at most. Only open ground he reaches in a straight line within
    /// the second a leg may take, and never out of his reach, so that he strikes no later than before. No such place: as before.
    /// </summary>
    private (float X, float Z) OwnGround(MonsterDefinition definition, MonsterState state, (float X, float Z) end, (float X, float Z) target, int copy, OpenVCO.Formats.Navigation.NavGrid? grid)
    {
        // where the others stand or are on their way to
        List<(float X, float Z, float Space)>? others = null;
        CombatRuleSet rules = _context.Data.Rules.Combat;
        float rx = end.X - target.X, rz = end.Z - target.Z, radius = MathF.Sqrt(rx * rx + rz * rz), reach = (definition.Reach > 0 ? definition.Reach : rules.MeleeReach) * 0.9f;
        // whoever is farther from him than this stands in the way of no place looked at here
        float within = radius + 0.6f + CreatureSpace.MostSpace * CreatureSpace.Shares[0];
        foreach (MonsterDefinition other in _context.Data.Monsters.InScene(definition.Scene))
            if (other.OnlyCopy == definition.OnlyCopy && other.Id != definition.Id && _monsters.TryGetValue((other.Id, copy), out MonsterState? foe) && !foe.Dead && Far(foe, target) <= within)
                (others ??= []).Add((foe.X, foe.Z, (OwnAnimals.Space(definition.Model) + OwnAnimals.Space(other.Model)) / 2));
        if (others == null) return end;
        List<(float X, float Z, float Space)>? large = Large(definition, copy, target, within);
        bool Free(float x, float z, float share)
        {
            foreach ((float ox, float oz, float space) in others)
                if ((ox - x) * (ox - x) + (oz - z) * (oz - z) < space * space * share * share) return false;
            return true;
        }
        if (Free(end.X, end.Z, 1) && (large == null || Elbow(large, end.X, end.Z) >= 1f)) return end;
        float leg = Math.Max(0.1f, rules.MonsterChaseSpeed) * 0.95f + 0.01f;
        if (radius < 0.1f) return end;
        bool ground = grid != null && grid.IsWalkable(state.X, state.Z);
        // round a large one by its size, else with elbow room first; closer together when that is not to be had
        foreach ((float share, bool bySize) in large == null ? PeopleShares : AllShares)
        {
            for (int wider = 0; wider < 3; wider++)
            {
                float far = radius + wider * 0.3f;
                if (radius <= reach && far > reach) break;
                // steps of a quarter of a metre along the circle, both ways, the nearest first
                for (int i = 0; i <= 16 && i * 0.25f <= far * MathF.PI; i++)
                    foreach (float turn in (ReadOnlySpan<float>)[i * 0.25f / far, -i * 0.25f / far])
                    {
                        float cos = MathF.Cos(turn), sin = MathF.Sin(turn);
                        float x = target.X + (rx * cos - rz * sin) * far / radius, z = target.Z + (rx * sin + rz * cos) * far / radius;
                        if ((x - state.X) * (x - state.X) + (z - state.Z) * (z - state.Z) > leg * leg) continue;
                        if (bySize ? Elbow(large!, x, z) < share || !PassesBy(state, target, x, z, rules.MonsterTooNear) : !Free(x, z, share)) continue;
                        if (ground && (!grid!.IsWalkable(x, z) || !grid.LineOfSight(state.X, state.Z, x, z) || (grid.IsWalkable(target.X, target.Z) && !grid.LineOfSight(x, z, target.X, target.Z)))) continue;
                        return (x, z);
                    }
            }
        }
        return end;
    }

    private void Walk(MonsterDefinition definition, MonsterState state, float x, float z, bool fled, int copy)
    {
        if (HeadingTo(state.X, state.Z, x, z) is { } heading) state.Heading = heading;
        int facing = Math.Max(0, state.Heading);
        byte[] move = ScenePackets.PlaceObject(definition.Id, state.X, definition.Y, state.Z, x, z, _context.Data.Rules.Combat.FleeSpeed, orient: facing);
        foreach (ClientSession session in Witnesses(definition, copy)) session.Send(move, fled ? "(monster flees)" : "(monster returns)");
        state.X = x;
        state.Z = z;
        state.Fled = fled;
    }

    /// <summary>The monsters' walk ground of a land scene (MonsterGround), null with collision off or without a walk patch.</summary>
    private OpenVCO.Formats.Navigation.SpawnGround? GroundOf(int scene, int copy = 0)
        => !_context.Settings.World.Collision ? null
            : OpenVCO.Formats.Scenes.RoomFile.IsRoom(scene) ? RoomDirectory.Of(_context).Ground(scene, copy) : MonsterGround.Of(_context.Settings, scene);

    /// <summary>Metres of detour round a small obstacle (a rock, a post) a monster still counts as reaching across.</summary>
    public const float ReachDetour = 6f;

    /// <summary>
    /// Whether the monster can get at the player over the walk grid: a straight line on open ground, or a walk at most
    /// <see cref="ReachDetour"/> longer round a rock. A player behind a wall, on a ledge or across a cliff is neither noticed
    /// nor struck (monsters struck through walls and cliffs: placement audit, Dec 2026). True without ground data.
    /// </summary>
    public bool Reaches(MonsterDefinition definition, MonsterState state, ClientSession player)
    {
        if (player.Mover == null || GroundOf(definition.Scene, player.Copy) is not { } ground) return true;
        (float x, float z) = player.Mover.Now();
        return Reaches(ground, state.X, state.Z, x, z);
    }

    /// <summary><see cref="Reaches(MonsterDefinition, MonsterState, ClientSession)"/> between two points of a scene's ground.</summary>
    public static bool Reaches(OpenVCO.Formats.Navigation.SpawnGround ground, float fromX, float fromZ, float toX, float toZ)
    {
        OpenVCO.Formats.Navigation.NavGrid grid = ground.Grid;
        // a point off the grid (a GM teleport, a spot the grid does not know): no judgement
        if (!grid.IsWalkable(fromX, fromZ) || !grid.IsWalkable(toX, toZ)) return true;
        if (grid.LineOfSight(fromX, fromZ, toX, toZ)) return true;
        float straight = MathF.Sqrt((fromX - toX) * (fromX - toX) + (fromZ - toZ) * (fromZ - toZ));
        return ground.WalkDistance(fromX, fromZ, toX, toZ, straight + ReachDetour) is float walk && walk <= straight + ReachDetour;
    }

    /// <summary>How far a monster stands from its spawn point (a guard: from its post; a patrol: from where it left its loop).</summary>
    private static float Leash(MonsterDefinition definition, MonsterState state)
    {
        (float x, float z) = Home(definition, state);
        return MathF.Sqrt((state.X - x) * (state.X - x) + (state.Z - z) * (state.Z - z));
    }

    /// <summary>A watchman of a room of ours with a sight of his own: distance, the way he faces, and what stands between.</summary>
    private bool Sees(OpenVCO.Formats.Scenes.RoomEnemy watch, MonsterDefinition definition, MonsterState state, ClientSession player)
    {
        if (player.Mover == null) return false;
        (float x, float z) = player.Mover.Now();
        return watch.Sees(state.X, state.Z, HeadingOf(state) / 10f, x, z, GroundOf(definition.Scene, player.Copy)?.Grid);
    }

    private static float Apart(MonsterState state, ClientSession session)
    {
        if (session.Mover == null) return float.MaxValue;
        (float x, float z) = session.Mover.Now();
        return MathF.Sqrt((state.X - x) * (state.X - x) + (state.Z - z) * (state.Z - z));
    }

    public void Broadcast(byte[] body, string note)
    {
        lock (Sync)
        {
            foreach (ClientSession session in _sessions.ToList())
                session.Send(body, note);
        }
    }
}
