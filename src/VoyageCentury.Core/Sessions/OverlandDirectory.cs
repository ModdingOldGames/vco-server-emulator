using System.Numerics;
using System.Runtime.CompilerServices;
using OpenVCO.Formats.Scenes;
using VoyageCentury.Core.Data;
using VoyageCentury.Core.Logging;
using VoyageCentury.Core.Persistence;
using VoyageCentury.Core.Protocol.Packets;

namespace VoyageCentury.Core.Sessions;

/// <summary>
/// The overland expeditions under way (docs/design/expeditions.md). Each stop is a private copy of its map; its enemies are made
/// for that copy when their fight begins. What a run has come to lies in the character's save (OverlandRun), so a copy can be
/// closed and made again at any time. Whoever is no longer in the copy, by whatever way, has gone home.
/// </summary>
public sealed class OverlandDirectory
{
    private static readonly ConditionalWeakTable<ServerContext, OverlandDirectory> Directories = new();

    public sealed class Live
    {
        public required ClientSession Holder { get; init; }
        public required OverlandTrip Trip { get; init; }
        public required OverlandStop Stop { get; init; }
        public required InstanceCopy Copy { get; init; }
        public int Party { get; set; } = 1;
        public string Fight { get; set; } = "";
        /// <summary>What the stop's end gives comes from the Waymaster (OverlandEnd.Handed).</summary>
        public bool Handed { get; set; }
        public List<MonsterDefinition> Foes { get; } = [];
        /// <summary>The copy of the stop before, closed when he has arrived.</summary>
        public InstanceCopy? Before { get; set; }
        /// <summary>Since when nobody of them stands; 0 = somebody does.</summary>
        public long DownSince { get; set; }
        /// <summary>The shares of the last enemy's hit points at which he has played his trick, and the spots it lies on now.</summary>
        public HashSet<int> Tricks { get; } = [];
        public List<Danger> Dangers { get; } = [];
        public MonsterDefinition? Boss { get; set; }
        public OverlandRun Run => Holder.Character.Overland!;
        public int Map => Stop.Map;
    }

    /// <summary>A marked spot: it hurts from From to Until (GameClock.TickCount64).</summary>
    public sealed record Danger(RoomPlace Place, long From, long Until) { public bool Shown { get; set; } }

    private readonly ServerContext _context;
    private readonly List<Live> _live = [];
    private int _nextFoe = OverlandBook.FirstFoe;

    private OverlandDirectory(ServerContext context) => _context = context;

    public static OverlandDirectory Of(ServerContext context) => Directories.GetValue(context, key => new OverlandDirectory(key));

    public OverlandBook Book => OverlandBook.For(_context.Settings);
    private InstanceDirectory Copies => InstanceDirectory.Of(_context);
    private RoomDirectory States => RoomDirectory.Of(_context);

    /// <summary>The run he is on, or whose party he is in, where he stands.</summary>
    public Live? At(ClientSession session) => session.Copy == 0 ? null : _live.Find(l => l.Copy.Id == session.Copy);
    public Live? Of(ClientSession holder) => _live.Find(l => l.Holder == holder);

    /// <summary>Whether somebody of a stop is there for this captain: the people of the encounter he is at, and his own Packmaster.</summary>
    public bool Finds(ClientSession session, int npc)
        => !Book.People.TryGetValue(npc, out var who) || At(session) is { } live && who.Stop == live.Stop.Key && (who.Trip.Length == 0 || who.Trip == live.Trip.Key);

    // ---------------------------------------------------------------- setting out, going on

    /// <summary>Makes the copy of the stop the run is at; the holder's next scene is in it.</summary>
    public Live? Open(ClientSession holder)
    {
        if (holder.Character.Overland is not { } run || Book.Trip(run.Trip) is not { } trip) return null;
        if (trip.Stop(run.Now) is not { } stop || Rooms.Get(stop.Map) is not { } room)
        {
            // a later version no longer has this encounter: another one takes its place, what is paid stays paid
            List<OverlandStop> ways = WaysOf(holder, trip, run, run.Stop);
            if (ways.Count == 0 || Rooms.Get(ways[0].Map) is not { } other) return null;
            run.Been.Remove(run.Now);
            Arrive(run, ways[0]);
            (stop, room) = (ways[0], other);
        }
        Live? old = Of(holder);
        if (old != null) Retire(old);
        InstanceCopy copy = Copies.Open(new InstanceDefinition { Key = "overland", Name = stop.Name, Entry = trip.Waymaster.Scene, Floors = [stop.Map], TeamMax = 5, LifetimeMinutes = 0, Source = "our own" }, holder.Name, managed: true);
        var live = new Live { Holder = holder, Trip = trip, Stop = stop, Copy = copy, Party = PartyOf(holder), Before = old?.Copy };
        _live.Add(live);
        States.Set(null, room, copy.Id, run.States.Select(s => (s.Key, s.Value)));
        Copies.Send(holder, copy);
        Log.Info("Overland", $"{holder.Name}: {trip.Key}, stop {run.Stop} of {run.Length}, {stop.Key} (copy {copy.Id}, party of {live.Party})");
        return live;
    }

    public static int PartyOf(ClientSession holder)
        => Math.Clamp(holder.Team is { } team && team.Leader == holder ? team.Members.Count(m => m == holder || m.IsBot && !m.PartyHold) : 1, 1, TeamDirectory.MaxMembers);

    /// <summary>The run stands at this encounter now, with nothing said or done.</summary>
    public static void Arrive(OverlandRun run, OverlandStop stop)
    {
        run.Now = stop.Key;
        run.Settled = stop.Kind == "camp";
        run.Rested = false;
        run.Fight = "";
        run.Offered = [];
        run.Rolled = [];
        run.Did = [];
        run.Pages = [];
        run.States = [];
        if (stop.Kind is not ("camp" or "last")) run.Been.Add(stop.Key);
    }

    /// <summary>The ways to a stop of the run.</summary>
    public List<OverlandStop> WaysOf(ClientSession holder, OverlandTrip trip, OverlandRun run, int stop)
    {
        if (trip.IsFixed) return stop <= trip.Fixed.Count && trip.Stop(trip.Fixed[stop - 1]) is { } next ? [next] : [];
        OverlandPast? past = holder.Character.OverlandDone.GetValueOrDefault(trip.Key);
        List<string> recent = past?.Last.SelectMany(l => l).ToList() ?? [];
        return OverlandDraw.Ways(trip, run.Length, stop, run.Seed, run.Been, recent, s => s.After.Length == 0 || holder.OverlandKnows(s.After));
    }

    /// <summary>One of his party comes after him into the copy, or out of it. False = this is no matter of an expedition.</summary>
    public bool Follow(ClientSession follower, ClientSession leader)
    {
        if (At(leader) is { } live && live.Holder == leader)
        {
            if (follower.Scene == leader.Scene && follower.Copy == leader.Copy) return true;
            Copies.Send(follower, live.Copy);
            follower.ForceLand = false;
            follower.Travel(live.Map);
            return true;
        }
        if (At(follower) == null || leader.Copy != 0 || leader.AtSea) return false;
        follower.Travel(leader.Scene);
        return true;
    }

    // ---------------------------------------------------------------- fights

    public void Begin(Live live, string key)
    {
        if (live.Fight.Length > 0 || !live.Stop.Fights.TryGetValue(key, out OverlandFight? fight) || Rooms.Get(live.Map) is not { } room) return;
        live.Party = PartyOf(live.Holder);
        live.Fight = key;
        live.Tricks.Clear();
        live.Boss = null;
        List<OverlandFoe> foes = fight.Foes.Where(f => f.Unless.Length == 0 || !live.Holder.OverlandKnows(f.Unless)).ToList();
        foes.AddRange(fight.More.Take(Book.Rules.MoreFoesFrom.Count(size => live.Party >= size)));
        SetState(live, "fight", "on");
        foreach (OverlandFoe foe in foes)
        {
            MonsterDefinition monster = Foe(_context, Book, live.Trip, live.Run.Length, live.Party, foe, room.Place(foe.Place)!, live.Run.Hard);
            monster.Id = NextFoe();
            monster.Scene = live.Map;
            monster.OnlyCopy = live.Copy.Id;
            _context.Data.Monsters[monster.Id] = monster;
            MonsterState state = _context.World.Monster(monster, live.Copy.Id);
            state.Target = live.Holder.Hp > 0 ? live.Holder : null;
            state.NextAttackAt = GameClock.TickCount64 + 1500;
            live.Foes.Add(monster);
            if (foe.Boss) live.Boss = monster;
            foreach (ClientSession session in _context.World.InScene(live.Map, live.Copy.Id)) session.SendMonster(monster, "(overland enemy)");
        }
        live.Holder.RemindOfGearSkill();
        Log.Info("Overland", $"{live.Holder.Name}: fight {live.Stop.Key}/{key}, {live.Foes.Count} enemies, party of {live.Party}");
    }

    /// <summary>What the worst fight of a road costs on average, in shares of somebody's hit points: the bots choose their roads by it, and the
    /// Waymaster warns by it. All enemies of a fight come at once; who is still up strikes while this one falls.</summary>
    public static double RoadDanger(ServerContext context, OverlandBook book, OverlandTrip trip, int stops, int party, Func<MonsterDefinition, double> lost)
    {
        double worst = 0;
        foreach (OverlandStop stop in trip.Stops.Where(s => s.IsFight || s.Kind == "last")) worst = Math.Max(worst, StopDanger(context, book, trip, stop, stops, party, false, lost));
        return worst;
    }

    /// <summary>The same for one stop, as it is or with the harder last fight.</summary>
    public static double StopDanger(ServerContext context, OverlandBook book, OverlandTrip trip, OverlandStop stop, int stops, int party, bool hard, Func<MonsterDefinition, double> lost)
    {
        if (stop.Fights.Values.FirstOrDefault() is not { } fight) return 0;
        List<OverlandFoe> foes = fight.Foes.FindAll(f => !f.Unless.StartsWith('!'));
        return foes.Select((foe, i) => lost(Foe(context, book, trip, stops, party, foe, new RoomPlace(), hard)) * (foes.Count - i)).Sum();
    }

    /// <summary>The same for a captain as he stands there: his weapon, armour and accuracy, and the lasting potions in his bag when they are enough
    /// to refill him once. Companions share the work and the blows, taken as his equals.</summary>
    public static double RoadDanger(ServerContext context, OverlandBook book, OverlandTrip trip, int stops, ClientSession captain, int party)
        => RoadDanger(context, book, trip, stops, party, Costs(context, captain, party));

    public static Func<MonsterDefinition, double> Costs(ServerContext context, ClientSession captain, int party)
    {
        CombatRuleSet combat = context.Data.Rules.Combat;
        CharacterRules body = context.Data.Rules.Character;
        int maxHp = Math.Max(1, captain.MaxHp), carried = captain.Items.Values.Where(i => !context.Data.InstantOf(i.Name)).Sum(i => context.Data.HealOf(i.Name) * i.Amount);
        double potions = carried >= maxHp ? body.PotionPerSecond + body.PotionPerHealingLevel * captain.UniqueSkillLevel("US_HEAL") : 0;
        double swing = combat.AttackMilliseconds.GetValueOrDefault(captain.FightingSkill(), 1000) / 1000.0;
        double strikes = GearEffects.BlowFactor(combat, captain.GearEffect(GearEffects.Critical), captain.GearEffect(GearEffects.Damage));
        double suffers = GearEffects.TakenFactor(combat, captain.GearEffect(GearEffects.Reduction), captain.GearEffect(GearEffects.Parry));
        return foe =>
        {
            double blow = Math.Max(1, CombatRules.Raw(combat, captain.Properties.Int("AT"), foe.Defence)) * CombatRules.HitPercent(combat, captain.Properties.Int("HitRatio"), CombatRules.MonsterDodge(combat, foe)) / 100.0 * strikes;
            double struck = Math.Max(1, CombatRules.Raw(combat, foe.Attack, captain.Properties.Int("DF"))) * CombatRules.HitPercent(combat, CombatRules.MonsterHit(combat, foe), captain.Properties.Int("DodgeRatio")) / 100.0 * suffers;
            double seconds = foe.Hp / (blow / swing) / party;
            return Math.Max(0, struck * 1000 / CombatRules.MonsterAttackMilliseconds(combat, foe) - potions) * seconds / (maxHp * (double)party);
        };
    }

    /// <summary>How many of a hundred last fights the captain and his companions win as they stand there, by the simulation the real fights were held
    /// against. Whoever stands beside the last enemy counts with his hit points, for they are struck down one after the other.</summary>
    public static double LastFightWon(ServerContext context, OverlandBook book, OverlandTrip trip, OverlandStop stop, int stops, ClientSession captain, bool hard)
    {
        if (stop.Fights.Values.FirstOrDefault() is not { } fight) return 100;
        List<ClientSession> party = captain.Team is { } team && team.Leader == captain ? [captain, .. team.Members.Where(m => m != captain && m.IsBot && !m.PartyHold)] : [captain];
        List<MonsterDefinition> foes = [.. fight.Foes.Where(f => !f.Unless.StartsWith('!')).OrderByDescending(f => f.Boss).Select(f => Foe(context, book, trip, stops, party.Count, f, new RoomPlace(), hard))];
        if (foes.Count == 0) return 100;
        foes[0].Hp = foes.Sum(f => f.Hp);
        return new OverlandFightSim(context.Data.Rules.Combat).Run([.. party.Select(p => OverlandFightSim.Of(context, p))], foes[0], fights: 100).Won;
    }

    /// <summary>The same in plain words: no number, because the reckoning is only a reckoning.</summary>
    public static string LastFightWords(double won, int party) => (won switch { <= 10 => 0, <= 40 => 1, < 65 => 2, _ => 3 }, party > 1) switch
    {
        (0, false) => "alone and with what you wear you nearly always lose it",
        (1, false) => "alone and with what you wear you lose it more often than you win it",
        (2, false) => "alone and with what you wear it can go either way",
        (_, false) => "alone and with what you wear you win it more often than you lose it",
        (0, true) => "your party as it is now nearly always loses it",
        (1, true) => "your party as it is now loses it more often than it wins it",
        (2, true) => "with your party as it is now it can go either way",
        _ => "your party as it is now wins it more often than it loses it",
    };

    /// <summary>An enemy as strong as the country and the party make him.</summary>
    public static MonsterDefinition Foe(ServerContext context, OverlandBook book, OverlandTrip trip, int length, int party, OverlandFoe foe, RoomPlace at, bool hard = false)
    {
        OverlandRules rules = book.Rules;
        BountyDirectory bounties = BountyDirectory.Of(context);
        int level = Math.Max(1, trip.Level + foe.Level + (foe.Boss && !trip.IsFixed ? rules.BossLevelMore : 0));
        BountyDirectory.WildStats wild = bounties.WildAt(level);
        int index = foe.Boss ? rules.Lengths.FindIndex(l => l.Stops == length) : -1;
        double hp = foe.Hp / 100.0, attack = foe.Attack / 100.0 * wild.Attack;
        if (!trip.IsFixed)
        {
            hp = hp * (foe.Boss && index >= 0 ? rules.Lengths[index].BossHpPercent : rules.FoeHpPercent) / 100;
            attack = foe.Attack / 100.0 * (rules.Attack(trip.Level, index) ?? wild.Attack);
        }
        if (hard && index >= 0 && rules.Lengths[index].HardAttackPercent is > 0 and int more) attack = attack * more / 100;
        hp *= 1 + (party - 1) * rules.PartyHpPercent / 100.0;
        attack *= 1 + (party - 1) * rules.PartyAttackPercent / 100.0;
        return new MonsterDefinition
        {
            Name = foe.Name, OwnEffects = true, Kin = foe.Kin, Model = foe.Model, Level = level, Hp = Math.Max(1, (int)(wild.Hp * hp)), Attack = Math.Max(1, (int)Math.Round(attack)),
            Defence = (int)wild.Defence, Hit = (int)(wild.Hit * foe.Hit / 100), Dodge = (int)wild.Dodge, Aggressive = true, WanderRadius = -1, X = at.X, Y = at.Y, Z = at.Z,
            ShotPercent = foe.Shoots ? rules.Shot(trip.Level) : 0, BlowEveryMs = rules.EnemyBlowMs,
            Facing = (int)(((at.Facing % 360) + 360) % 360 * 10),
        };
    }

    /// <summary>One is down; with the last one the fight is won, and whoever lay on the ground stands up again.</summary>
    public void Down(MonsterDefinition monster)
    {
        if (_live.Find(l => l.Copy.Id == monster.OnlyCopy) is not { } live || live.Foes.Any(f => !_context.World.Monster(f, live.Copy.Id).Dead)) return;
        string key = live.Fight;
        live.Fight = "";
        live.Run.Fight = "";
        ClearDangers(live);
        SetState(live, "fight", "won");
        foreach (ClientSession session in _context.World.InScene(live.Map, live.Copy.Id).Where(s => s.Fallen)) session.PickedUp(Book.Rules.PickedUpPercent);
        live.Holder.OverlandWon(live, live.Stop.Fights[key]);
    }

    /// <summary>The last enemy's trick: marks a spot, hurts who stays on it, takes it away again. Companions step out by themselves.</summary>
    private void Tricks(Live live, List<ClientSession> there)
    {
        if (live.Fight.Length == 0 || live.Stop.Fights[live.Fight].Trick is not { } trick || live.Boss is not { } boss || Rooms.Get(live.Map) is not { } room) return;
        long now = GameClock.TickCount64;
        MonsterState state = _context.World.Monster(boss, live.Copy.Id);
        // one at a time: a heavy blow that passes two marks sets it off once, and nothing new begins before the last one is over
        List<int> due = live.Dangers.Count > 0 || state.Dead ? [] : trick.At.Where(a => !live.Tricks.Contains(a) && state.Hp * 100L <= (long)a * boss.Hp).ToList();
        if (due.Count > 0)
        {
            live.Tricks.UnionWith(due);
            (float x, float z) = (live.Holder.Hp > 0 ? live.Holder : there.Find(s => s.Hp > 0) ?? live.Holder).Mover?.Now() ?? (boss.X, boss.Z);
            foreach (RoomPlace spot in trick.Spots.Select(room.Place).OfType<RoomPlace>().Where(p => live.Dangers.All(d => d.Place != p)).OrderBy(p => Vector2.Distance(new(p.X, p.Z), new(x, z))).Take(trick.Count))
            {
                live.Dangers.Add(new(spot, now + trick.Warn * 1000L, now + (trick.Warn + trick.Lasts) * 1000L));
                SetState(live, spot.Name, "warn", keep: false);
            }
            foreach (ClientSession session in there.Where(s => !s.IsBot))
            {
                if (trick.Says.Length > 0) session.SystemMessage(session.RoadText(trick.Says));
                if (trick.Cry.Length > 0) session.SystemMessage(session.RoadSaid(live.Trip.Packmaster.Name, trick.Cry), SystemMessageKind.Prompt);
            }
        }
        foreach (Danger danger in live.Dangers.ToList())
        {
            if (now >= danger.Until) { live.Dangers.Remove(danger); SetState(live, danger.Place.Name, "off", keep: false); continue; }
            bool on = now >= danger.From;
            if (on && !danger.Shown) { danger.Shown = true; SetState(live, danger.Place.Name, "on", keep: false); }
            foreach (ClientSession session in there.Where(s => s.Hp > 0 && s.Mover != null))
            {
                (float x, float z) = session.Mover!.Now();
                Vector2 off = new(x - danger.Place.X, z - danger.Place.Z);
                if (off.Length() > trick.Radius) continue;
                if (on) session.TakeBossDamage(boss, Math.Max(1, session.MaxHp * trick.Hurt / 100));
                if (!session.IsBot || session.Hp <= 0) continue;
                Vector2 way = off.Length() < 0.1f ? new(0, -1) : Vector2.Normalize(off);
                session.MoveTo(danger.Place.X + way.X * (trick.Radius + 1), danger.Place.Z + way.Y * (trick.Radius + 1));
            }
        }
    }

    private void ClearDangers(Live live)
    {
        foreach (Danger danger in live.Dangers) SetState(live, danger.Place.Name, "off", keep: false);
        live.Dangers.Clear();
    }

    private int NextFoe()
    {
        for (int tries = OverlandBook.FirstFoe; tries <= OverlandBook.LastFoe; tries++)
        {
            int id = _nextFoe++;
            if (_nextFoe > OverlandBook.LastFoe) _nextFoe = OverlandBook.FirstFoe;
            if (!_context.Data.Monsters.ContainsKey(id)) return id;
        }
        throw new InvalidOperationException("no overland enemy id is free");
    }

    /// <summary>A state of the map; kept with the run, except the fight's own.</summary>
    public void SetState(Live live, string name, string value, bool keep = true)
    {
        if (Rooms.Get(live.Map) is not { } room || room.State(name) == null) return;
        if (keep && (name != "fight" || value == "won")) live.Run.States[name] = value;
        States.Set(live.Holder, room, live.Copy.Id, [(name, value)]);
    }

    // ---------------------------------------------------------------- the end of a copy

    /// <summary>He is at the new stop: the last one goes, and whoever stayed there goes home.</summary>
    public void Arrived(Live live)
    {
        if (live.Before is not { } before) return;
        live.Before = null;
        Copies.Close(before, "");
    }

    public void Close(Live live)
    {
        if (!Retire(live)) return;
        Arrived(live);
        Copies.Close(live.Copy, "");
    }

    private bool Retire(Live live)
    {
        if (!_live.Remove(live)) return false;
        foreach (MonsterDefinition foe in live.Foes)
        {
            _context.World.ForgetMonster(foe.Id);
            _context.Data.Monsters.Remove(foe.Id);
        }
        foreach (ClientSession session in _context.World.Sessions.Where(s => s.InWorld && s.Copy == live.Copy.Id && s.Fallen && s.IsBot).ToList()) session.PickedUp(100);
        return true;
    }

    /// <summary>Once a second.</summary>
    public void Tick()
    {
        foreach (Live live in _live.ToList())
        {
            ClientSession holder = live.Holder;
            // away from the world: the run waits in his save
            if (!holder.InWorld || !_context.World.Sessions.Contains(holder) || holder.Character.Overland == null) { Close(live); continue; }
            if (holder.Copy != live.Copy.Id) { holder.OverlandEnds("early", travel: false); continue; }
            List<ClientSession> there = _context.World.InScene(live.Map, live.Copy.Id).ToList();
            if (live.Fight.Length == 0) foreach (ClientSession session in there.Where(s => s.Fallen && there.Any(o => o.Hp > 0))) session.PickedUp(Book.Rules.PickedUpPercent);
            Tricks(live, there);
            // everybody lies on the ground: a moment to see it, then it is over
            if (there.Any(s => s.Hp > 0)) live.DownSince = 0;
            else if (live.DownSince == 0) live.DownSince = GameClock.TickCount64;
            else if (GameClock.TickCount64 - live.DownSince > 4000) holder.OverlandLost(live);
        }
    }
}
