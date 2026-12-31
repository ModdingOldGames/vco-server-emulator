using VoyageCentury.Core.Data;
using VoyageCentury.Core.Logging;
using VoyageCentury.Core.Protocol.Packets;

namespace VoyageCentury.Core.Sessions;

/// <summary>A quest battle being fought (SeaWorld.QuestBattles).</summary>
public sealed class QuestBattleRun
{
    public required SeaBattleDefinition Definition { get; init; }
    public required ClientSession Captain { get; init; }
    public required OpenSeaBattle Sea { get; init; }
    /// <summary>The wave last sent (0 = the first).</summary>
    public int Wave { get; set; }
    public long StartedAt { get; init; }
    public long WaveAt { get; set; }
    /// <summary>When the announced next wave arrives (0: none announced).</summary>
    public long NextWaveAt { get; set; }
    /// <summary>Ships of a staggered wave still to come (SeaBattleWave.StaggerSeconds): when, and what.</summary>
    public List<(long At, SeaBattleShip Spec, bool Marked)> Coming { get; } = [];
    public bool Won { get; set; }
    public List<SeaNpcState> Ships { get; } = [];
    /// <summary>The ships that must fall for the win, and the waves still to come that hold some.</summary>
    public HashSet<SeaNpcState> MustFall { get; } = [];
    public int Allies => Ships.Count(s => s.Definition.BattleSide == SeaBattleSide.Ally);
}

/// <summary>
/// Quest battles at sea: the Battle steps of the company quests (sea battles with allies) and the named ships of their Board
/// steps (Halcyon, Good Intent, ...), data/game/sea-battles.json. A captain with such a step open who sails near its spot on
/// the world map is asked whether he begins; yes takes him (and his party there) into a private open-sea copy (SeaWorld.OpenSea)
/// where the ships of the battle come in waves. No time limit; sunk, logged out or sailed away, the battle is over without a win,
/// the step stays, and the spot asks again after ReturnSeconds. Allies (Black Pennant ships) fight the enemy by themselves,
/// stay near him, can be sunk and are never needed for the win; he cannot fire on them (SiegeDirectory.MayAttack, Boarding
/// refusal), and a ship they sink is his. [server; owner order 2026-12-26, company quests]
/// </summary>
public sealed partial class SeaWorld
{
    public const string QuestBattleAnswerCommand = "QuestBattleAnswer";
    /// <summary>How far ahead of the captain a wave's fighting ships appear: beyond the reach of the pirate ranks' cannons
    /// (seacombat.json Ranks: range 150), so no wave opens fire as it appears [server].</summary>
    public const float WaveDistance = 240f;
    /// <summary>The share of hull and crew below which no fire takes a ship to be boarded (SeaBattleShip.KeepAfloat) [server].</summary>
    public const int KeepAfloatPercent = 10;

    /// <summary>Caps damage to a ship that must be boarded (KeepAfloatPercent): what is left of hull and crew stays at the floor; the
    /// first time she reaches it she lies still, sails shot away, and her captain is told she can be boarded. Returns the capped
    /// (hull, sailors).</summary>
    public (int Hull, int Sailors) KeepAfloat(SeaNpcState ship, int hull, int sailors, ClientSession? by)
    {
        SeaNpcDefinition definition = ship.Definition;
        if (definition.KeepAfloatPercent <= 0 || ship.Dead) return (hull, sailors);
        int minHull = Math.Max(1, definition.Hull * definition.KeepAfloatPercent / 100);
        int minCrew = Math.Max(1, definition.Sailors * definition.KeepAfloatPercent / 100);
        hull = Math.Min(hull, Math.Max(0, ship.Hull - minHull));
        sailors = Math.Min(sailors, Math.Max(0, ship.Sailors - minCrew));
        if (ship.Hull - hull <= minHull && !ship.Helpless)
        {
            // she lies still, sails shot away, and does not run: held for as long as the battle may last
            bool first = true;
            ship.Helpless = true;
            ship.HeldUntil = GameClock.TickCount64 + 3_600_000L;
            ship.Sail = Math.Min(ship.Sail, Math.Max(0, definition.Sail * definition.KeepAfloatPercent / 100));
            ship.Target = null;
            ship.ShipTarget = null;
            if (first && (ship.Owner ?? by) is { InWorld: true } captain)
                captain.SystemMessage($"The {definition.Name} lies helpless, her sails shot away: she can be boarded now.");
        }
        return (hull, sailors);
    }

    private readonly Dictionary<ClientSession, QuestBattleRun> _questBattles = [];
    private readonly Dictionary<ClientSession, (SeaBattleDefinition Battle, long Until)> _questBattleOffers = [];
    private readonly Dictionary<(ClientSession, string), long> _questBattleQuiet = [];

    public SeaBattleBook QuestBattleBook => SeaBattleBook.For(_context.Settings);

    public QuestBattleRun? QuestBattleOf(ClientSession session) => _questBattles.GetValueOrDefault(session);

    public IEnumerable<QuestBattleRun> QuestBattles => _questBattles.Values;

    /// <summary>Lets the spots ask this captain again at once (tests, GM).</summary>
    public void ForgetQuestBattleQuiet(ClientSession session)
    {
        foreach (var key in _questBattleQuiet.Keys.Where(k => k.Item1 == session).ToList()) _questBattleQuiet.Remove(key);
    }

    private bool QuestBattleHolds(OpenSeaBattle battle) => _questBattles.Values.Any(run => run.Sea == battle && !run.Won);

    /// <summary>The open Battle and Board steps of this captain that a quest battle of the book answers.</summary>
    public IEnumerable<SeaBattleDefinition> QuestBattlesFor(ClientSession session)
    {
        SeaBattleBook book = QuestBattleBook;
        foreach (string name in session.OpenBattleTargets())
            if (book.Find(name) is { } battle) yield return battle;
    }

    private void TickQuestBattles(List<ClientSession> sailors, long now)
    {
        foreach (QuestBattleRun run in _questBattles.Values.ToList()) TickQuestBattle(run, now);
        foreach (ClientSession gone in _questBattleOffers.Keys.Where(s => !s.InWorld).ToList()) _questBattleOffers.Remove(gone);
        if (_tick % 2 != 0) return;
        foreach (var key in _questBattleQuiet.Where(entry => entry.Value < now || !entry.Key.Item1.InWorld).Select(entry => entry.Key).ToList())
            _questBattleQuiet.Remove(key);
        foreach (ClientSession session in sailors)
        {
            if (!session.OnOcean || session.Copy != 0 || session.SeaSunk || session.Mover == null || session.IsBot) continue;
            if (_questBattles.ContainsKey(session) || _pending.ContainsKey(session)) continue;
            if (_questBattleOffers.TryGetValue(session, out var offer))
            {
                if (offer.Until > now) continue;
                // the question stays on his screen: a late Yes still counts while he lies at the spot (a7c220 2026-12-26)
                (float ox, float oz) = session.Mover.Now();
                if (offer.Battle.Map == session.Scene && Distance(ox, oz, offer.Battle.X, offer.Battle.Z) <= offer.Battle.Radius)
                {
                    _questBattleOffers[session] = (offer.Battle, now + 30_000L);
                    continue;
                }
                _questBattleOffers.Remove(session);
                _questBattleQuiet[(session, offer.Battle.Name)] = now + 30_000L;
            }
            // a party member follows his leader's answer
            if (session.Team is { } team && team.Leader != session && team.Members.Contains(team.Leader)) continue;
            (float x, float z) = session.Mover.Now();
            foreach (SeaBattleDefinition battle in QuestBattlesFor(session))
            {
                if (battle.Map != session.Scene || Distance(x, z, battle.X, battle.Z) > battle.Radius) continue;
                if (_questBattleQuiet.ContainsKey((session, battle.Name))) continue;
                OfferQuestBattle(session, battle, now);
                break;
            }
        }
    }

    private void OfferQuestBattle(ClientSession session, SeaBattleDefinition battle, long now)
    {
        _questBattleOffers[session] = (battle, now + 30_000L);
        session.SeaEvent(0, "QuestBattleOffer", battle.Name);
        session.Send(UiPackets.ShowQuestionBox(battle.Question, QuestBattleAnswerCommand + " 1", QuestBattleAnswerCommand + " 0"),
            "(a quest battle asks)");
        Log.Info("Sea", $"quest battle: {session.Name} is asked about {battle.Name}");
    }

    /// <summary>QuestBattleAnswer 1|0: the captain's yes (the battle begins) or no (the spot asks again later).</summary>
    public bool AnswerQuestBattle(ClientSession session, bool yes)
    {
        if (!_questBattleOffers.Remove(session, out var offer))
        {
            if (yes) session.SystemMessage("You have sailed away from the spot: sail back to it to begin.");
            return false;
        }
        if (!yes)
        {
            _questBattleQuiet[(session, offer.Battle.Name)] = Now + 60_000L;
            return true;
        }
        return StartQuestBattle(session, offer.Battle) != null;
    }

    /// <summary>Begins the battle for the captain (and the party members sailing with him): a new open-sea copy, his allies
    /// round him, the first wave ahead. Null when he cannot be moved there.</summary>
    public QuestBattleRun? StartQuestBattle(ClientSession captain, SeaBattleDefinition definition)
    {
        if (!captain.InWorld || !captain.AtSea || captain.SeaSunk || captain.Mover == null || _questBattles.ContainsKey(captain)) return null;
        int fromScene = captain.Scene;
        (float fx, float fz) = captain.Mover.Now();
        var mates = captain.Team?.Members.Where(m => m != captain && m.InWorld && m.AtSea && !m.SeaSunk && m.Scene == fromScene && m.Copy == captain.Copy
            && m.Mover != null && Distance(fx, fz, m.Mover.Now().X, m.Mover.Now().Z) <= 120f).ToList() ?? [];
        OpenSeaBattle sea = captain.Copy != 0 && OpenSeaBattleOf(captain) is { } already ? already : OpenSeaBattleFor(captain);
        if (OpenSeaBattleOf(captain) != sea && !EnterOpenSeaBattle(captain, sea)) return null;
        foreach (ClientSession mate in mates) EnterOpenSeaBattle(mate, sea);
        long now = Now;
        var run = new QuestBattleRun { Definition = definition, Captain = captain, Sea = sea, StartedAt = now, WaveAt = now };
        _questBattles[captain] = run;
        (float x, float z) = captain.Mover!.Now();
        int heading = captain.Mover.HeadingNow();
        // allies on his flanks and astern, the first on his left (port), as the line in the North Sea wants it
        for (int i = 0; i < definition.Allies.Sum(a => Math.Max(1, a.Count)); i++)
        {
            SeaBattleShip spec = ExpandShips(definition.Allies)[i];
            double side = i % 2 == 0 ? -1 : 1;
            float along = -10f * (i / 2);
            float across = 22f + 10f * (i / 2);
            (float ax, float az) = Offset(x, z, heading, (float)side * across, along);
            SpawnQuestShip(run, spec, SeaBattleSide.Ally, ax, az, heading);
        }
        SendWave(run, 0, now);
        captain.SystemMessage(definition.Begin, SystemMessageKind.Prompt);
        captain.SeaEvent(0, "QuestBattle", definition.Name, run.Ships.Count);
        foreach (ClientSession mate in mates.Where(m => m.Copy == sea.Copy.Id)) mate.SystemMessage(definition.Begin, SystemMessageKind.Prompt);
        Log.Info("Sea", $"quest battle: {captain.Name} begins {definition.Name} (copy {sea.Copy.Id}, {run.Ships.Count} ships)");
        return run;
    }

    private static List<SeaBattleShip> ExpandShips(IEnumerable<SeaBattleShip> ships)
        => ships.SelectMany(s => Enumerable.Repeat(s, Math.Max(1, s.Count))).ToList();

    /// <summary>(x, z) moved by across (+ starboard) and along (+ ahead) of a heading in tenths of a degree.</summary>
    private static (float X, float Z) Offset(float x, float z, int heading, float across, float along)
    {
        double h = heading * Math.PI / 1800.0;
        float sx = (float)Math.Sin(h), sz = (float)Math.Cos(h);
        return (x + sx * along + sz * across, z + sz * along - sx * across);
    }

    private void SendWave(QuestBattleRun run, int index, long now, bool announced = false)
    {
        SeaBattleDefinition definition = run.Definition;
        if (index >= definition.Waves.Count) return;
        SeaBattleWave wave = definition.Waves[index];
        run.Wave = index;
        run.WaveAt = now;
        ClientSession captain = run.Captain;
        if (wave.Protect)
            foreach (SeaNpcState ship in run.Ships.Where(s => s.Definition.BattleSide == SeaBattleSide.Enemy && !s.Definition.Fights && !s.Dead && !s.Gone))
            {
                ship.Definition.Protected = true;
                ship.Target = null;
                ship.ShipTarget = null;
                SendShipState(ship);
            }
        if (wave.AllyOut.Length > 0 && run.Ships.FirstOrDefault(s => s.Definition.BattleSide == SeaBattleSide.Ally && !s.Dead && !s.Gone
                && QuestNames.Matches(wave.AllyOut, s.Definition.Name)) is { } dropped)
        {
            dropped.Definition.Fights = false;
            dropped.Definition.Protected = true;
            dropped.ShipTarget = null;
            dropped.Hull = Math.Min(dropped.Hull, Math.Max(1, dropped.Definition.Hull * 3 / 10));
            SendShipState(dropped);
            if (wave.AllyOutMessage.Length > 0) Tell(run, wave.AllyOutMessage);
        }
        if (captain.Mover != null && wave.Ships.Count > 0)
        {
            (float x, float z) = captain.Mover.Now();
            int heading = captain.Mover.HeadingNow();
            List<SeaBattleShip> ships = ExpandShips(wave.Ships);
            bool anyMarked = definition.Waves.SelectMany(w => w.Ships).Any(s => s.MustFall);
            int late = 0;
            for (int i = 0; i < ships.Count; i++)
            {
                SeaBattleShip spec = ships[i];
                // a staggered wave: its fighting ships come one after another, not all at once
                if (wave.StaggerSeconds > 0 && spec.Fights && late++ > 0)
                {
                    run.Coming.Add((now + (late - 1) * wave.StaggerSeconds * 1000L, spec, spec.MustFall || !anyMarked));
                    continue;
                }
                // ahead of him, in a loose line across his course; the ships that do not fight lie a little farther off
                float across = (i - (ships.Count - 1) / 2f) * 18f;
                // a fighting ship comes into sight beyond cannon range and sails in: the captain sees the wave coming
                float along = spec.Fights ? WaveDistance : 110f;
                (float sx, float sz) = Offset(x, z, heading, across, along);
                int facing = (heading + 1800) % 3600;
                SeaNpcState ship = SpawnQuestShip(run, spec, SeaBattleSide.Enemy, sx, sz, facing);
                if (spec.MustFall || (!anyMarked && spec.Fights)) run.MustFall.Add(ship);
            }
        }
        if (wave.Message.Length > 0 && !announced) Tell(run, wave.Message);
        captain.SeaEvent(0, "QuestBattleWave", definition.Name, index);
    }

    private void Tell(QuestBattleRun run, string text)
    {
        foreach (ClientSession session in Sailors(run.Sea.Scene, run.Sea.Copy.Id))
            session.SystemMessage(text, SystemMessageKind.Prompt);
    }

    private SeaNpcState SpawnQuestShip(QuestBattleRun run, SeaBattleShip spec, SeaBattleSide side, float x, float z, int heading)
    {
        OpenSeaBattle sea = run.Sea;
        (x, z) = Afloat(sea.Scene, x, z);
        SeaNpcDefinition definition = SeaContent.Pirate(Combat, NextTransientId(), sea.Scene, "", spec.Rank, spec.Kind, x, z, spec.Name);
        if (spec.HullPercent != 100) definition.Hull = Math.Max(10, definition.Hull * spec.HullPercent / 100);
        if (spec.CannonsPercent != 100) definition.Cannons = Math.Max(1, definition.Cannons * spec.CannonsPercent / 100);
        if (spec.Sailors > 0) definition.Sailors = spec.Sailors;
        if (spec.Level > 0) definition.Level = spec.Level;
        if (spec.Model > 0) definition.Model = spec.Model;
        definition.Captain = spec.Captain;
        definition.CaptainModel = spec.CaptainModel;
        if (spec.KeepAfloat) definition.KeepAfloatPercent = KeepAfloatPercent;
        bool white = spec.Sails.Length > 0 ? string.Equals(spec.Sails, "White", StringComparison.OrdinalIgnoreCase) : side == SeaBattleSide.Ally || !spec.Fights;
        definition.SailCloth = white ? SeaNpcDefinition.PearlWhiteSailCloth : SeaNpcDefinition.PirateBlackSailCloth;
        definition.Copy = sea.Copy.Id;
        definition.Transient = true;
        definition.RespawnSeconds = 0;
        definition.Ai = "Hunter";
        definition.FleePercent = 0;
        definition.Boards = false;
        definition.Rams = false;
        definition.AggroRadius = Combat.Encounters.EscapeDistance;
        definition.Heading = heading;
        definition.Battle = run.Definition.Name;
        definition.BattleSide = side;
        definition.Fights = spec.Fights;
        if (side == SeaBattleSide.Ally)
        {
            // an ally's sinking pays nobody and teaches nothing
            definition.Gold = 0;
            definition.Reputation = 0;
            definition.ExperiencePercent = 0;
            definition.HitExperiencePercent = 0;
            definition.Loot = "";
            definition.CarriesCargo = false;
        }
        SeaNpcState ship = Spawn(definition);
        ship.HomeX = x;
        ship.HomeZ = z;
        ship.Owner = run.Captain;
        ship.Mode = SeaNpcMode.Chase;
        ship.NextShotAt = Now + 3000;
        run.Ships.Add(ship);
        return ship;
    }

    private static bool Fallen(SeaNpcState ship) => ship.Dead || ship.Gone;

    /// <summary>A named ship to board: no step of her captain waits for her any more.</summary>
    private static bool Taken(QuestBattleRun run) => !run.Captain.OpenBattleTargets().Any(name => QuestNames.Matches(name, run.Definition.Name));

    private void TickQuestBattle(QuestBattleRun run, long now)
    {
        ClientSession captain = run.Captain;
        bool away = BoardingDirectory.Of(_context).AwayFrom(captain, run.Sea.Copy.Id);
        bool present = captain.InWorld && !captain.SeaSunk && (away || (captain.Copy == run.Sea.Copy.Id && captain.Scene == run.Sea.Scene));
        if (!present)
        {
            // taken on her deck and off home before she went down, or with her wheel smashed: the task has its credit, nobody got away
            run.Won = run.Definition.Board && Taken(run);
            EndQuestBattle(run, run.Won);
            return;
        }
        if (away) return;
        SeaBattleDefinition definition = run.Definition;
        // a named ship to board: taken (the Board step counted) or sunk, either way her battle is over
        // the late ships of a staggered wave come into sight
        for (int i = run.Coming.Count - 1; i >= 0; i--)
        {
            if (now < run.Coming[i].At || captain.Mover == null) continue;
            (long _, SeaBattleShip spec, bool marked) = run.Coming[i];
            run.Coming.RemoveAt(i);
            (float x, float z) = captain.Mover.Now();
            int heading = captain.Mover.HeadingNow();
            float across = (float)(Random.NextDouble() - 0.5) * 120f;
            (float sx, float sz) = Offset(x, z, heading, across, WaveDistance);
            SeaNpcState ship = SpawnQuestShip(run, spec, SeaBattleSide.Enemy, sx, sz, (heading + 1800) % 3600);
            if (marked) run.MustFall.Add(ship);
            if (spec.Name.Length > 0) Tell(run, $"Another sail comes into sight: the {spec.Name}.");
        }
        if (definition.Board)
        {
            if (run.MustFall.Count > 0 && run.MustFall.All(Fallen))
            {
                bool taken = Taken(run);
                if (!taken && definition.Sunk.Length > 0) Tell(run, definition.Sunk);
                run.Won = taken;
                EndQuestBattle(run, won: taken);
            }
            return;
        }
        // the next wave: when the fighting ships of this one are gone, or on its own trigger
        int next = run.Wave + 1;
        if (next < definition.Waves.Count)
        {
            SeaBattleWave wave = definition.Waves[next];
            List<SeaNpcState> fighters = run.Ships.Where(s => s.Definition.BattleSide == SeaBattleSide.Enemy && s.Definition.Fights).ToList();
            bool beaten = fighters.Count > 0 && fighters.All(Fallen) && run.Coming.Count == 0;
            bool timed = wave.AfterSeconds > 0 && now - run.WaveAt >= wave.AfterSeconds * 1000L;
            bool hit = wave.OnFirstHit && run.Ships.Any(s => s.Definition.BattleSide == SeaBattleSide.Enemy && (s.Hull < s.Definition.Hull || Fallen(s)));
            if (timed || hit) SendWave(run, next, now);
            // a beaten wave: the next is announced at once and comes after a short breath
            else if (beaten && run.NextWaveAt == 0)
            {
                run.NextWaveAt = now + Math.Max(0, definition.BreathSeconds) * 1000L;
                if (wave.Message.Length > 0) Tell(run, wave.Message);
            }
            else if (run.NextWaveAt > 0 && now >= run.NextWaveAt)
            {
                run.NextWaveAt = 0;
                SendWave(run, next, now, announced: true);
            }
        }
        bool more = definition.Waves.Skip(run.Wave + 1).SelectMany(w => w.Ships).Any(s => s.MustFall || s.Fights);
        if (!more && run.Coming.Count == 0 && run.MustFall.Count > 0 && run.MustFall.All(Fallen))
        {
            run.Won = true;
            EndQuestBattle(run, won: true);
        }
        // protected ships (fishing boats once the page came, an ally out of the fight) sail off and leave after a while
        foreach (SeaNpcState ship in run.Ships.Where(s => s.Definition.Protected && !Fallen(s) && now - run.WaveAt > 25_000L).ToList())
            Despawn(ship.Definition.Id);
    }

    private void EndQuestBattle(QuestBattleRun run, bool won)
    {
        _questBattles.Remove(run.Captain);
        SeaBattleDefinition definition = run.Definition;
        ClientSession captain = run.Captain;
        if (won)
        {
            if (!definition.Board) captain.OnBattleWon(definition.Name);
            if (definition.Won.Length > 0) Tell(run, definition.Won);
        }
        else
        {
            _questBattleQuiet[(captain, definition.Name)] = Now + Math.Max(5, definition.ReturnSeconds) * 1000L;
            // in the chat, where a sunk captain still finds it after the sinking lines (the prompt line fades in seconds; client
            // check 2026-12-26); a named ship that got away is the same: the task stands
            if (captain.InWorld)
            {
                string again = definition.Board
                    ? $"The {definition.Name} got away. Your task stands: sail back to the spot to find her again."
                    : "The battle is over without a victory. Your task stands: sail back to the spot to fight it again.";
                captain.SystemMessage(again);
                captain.SystemMessage(again, SystemMessageKind.Prompt);
            }
        }
        // whatever is left of the battle sails away: enemies strike or run, allies and the boats go their way
        foreach (SeaNpcState ship in run.Ships.Where(s => !Fallen(s)).ToList()) Despawn(ship.Definition.Id);
        captain.SeaEvent(0, "QuestBattleEnd", definition.Name, won ? 1 : 0);
        Log.Info("Sea", $"quest battle: {captain.Name} {(won ? "wins" : "leaves")} {definition.Name}");
    }

    // ---------------------------------------------------------------- the ships of a quest battle at sea

    /// <summary>The AI of a quest battle's ship: an enemy goes for the nearest of the captains and allies, an ally for the
    /// nearest enemy near her captain (else she keeps station by him), a ship that does not fight lies by.</summary>
    private void QuestShipTick(SeaNpcState ship, List<ClientSession> here, long now)
    {
        SeaNpcDefinition definition = ship.Definition;
        if (ship.Owner is not { } captain || !_questBattles.TryGetValue(captain, out QuestBattleRun? run) || !run.Ships.Contains(ship))
        {
            Despawn(definition.Id);
            return;
        }
        (float x, float z) = ship.Position;
        float speed = SpeedOf(definition);
        if (!definition.Fights || definition.Protected)
        {
            ship.Target = null;
            ship.ShipTarget = null;
            // away from the fight, slowly
            if (definition.Protected && captain.Mover != null)
            {
                (float cx, float cz) = captain.Mover.Now();
                float dx = x - cx, dz = z - cz, length = MathF.Max(1f, MathF.Sqrt(dx * dx + dz * dz));
                Steer(ship, x + dx / length * 60f, z + dz / length * 60f, speed * 0.6f, now);
            }
            else if (definition.BattleSide == SeaBattleSide.Ally && captain.Mover != null) KeepStation(ship, captain, run, x, z, now, astern: true);
            return;
        }
        CannonDefinition cannon = CannonOf(definition);
        float reach = CannonReach(cannon);
        if (definition.BattleSide == SeaBattleSide.Enemy)
        {
            // the nearest of the captains in the copy and the allies afloat
            ClientSession? player = null;
            float best = float.MaxValue;
            foreach (ClientSession session in here)
            {
                if (!Fightable(session, definition)) continue;
                (float sx, float sz) = session.Mover!.Now();
                float d = Distance(x, z, sx, sz);
                if (d < best) (best, player) = (d, session);
            }
            SeaNpcState? ally = null;
            foreach (SeaNpcState other in run.Ships)
            {
                if (other.Definition.BattleSide != SeaBattleSide.Ally || Fallen(other) || other.Definition.Protected) continue;
                (float ox, float oz) = other.Position;
                float d = Distance(x, z, ox, oz);
                if (d < best) (best, ally, player) = (d, other, null);
            }
            if (player != null)
            {
                ship.ShipTarget = null;
                ship.Target = player;
                ship.AggroUntil = now + Data.Rules.AggroSeconds * 1000L;
                Fight(ship, player, x, z, now);
                return;
            }
            ship.Target = null;
            if (ally != null) FightShip(ship, ally, run, x, z, now);
            return;
        }
        // an ally: the nearest enemy within reach of her captain's fight, else back to his side
        if (captain.Mover == null) return;
        (float px, float pz) = captain.Mover.Now();
        SeaNpcState? enemy = null;
        float nearest = float.MaxValue;
        foreach (SeaNpcState other in run.Ships)
        {
            if (other.Definition.BattleSide != SeaBattleSide.Enemy || !other.Definition.Fights || other.Definition.Protected || Fallen(other)) continue;
            (float ox, float oz) = other.Position;
            if (Distance(px, pz, ox, oz) > reach * 2.2f) continue;
            float d = Distance(x, z, ox, oz);
            if (d < nearest) (nearest, enemy) = (d, other);
        }
        ship.Target = null;
        if (enemy != null && Distance(x, z, px, pz) < reach * 2.5f) FightShip(ship, enemy, run, x, z, now);
        else KeepStation(ship, captain, run, x, z, now, astern: false);
    }

    /// <summary>An ally by her captain's side: her place in the line (left, right, astern by her number).</summary>
    private void KeepStation(SeaNpcState ship, ClientSession captain, QuestBattleRun run, float x, float z, long now, bool astern)
    {
        ship.ShipTarget = null;
        (float cx, float cz) = captain.Mover!.Now();
        int index = run.Ships.Where(s => s.Definition.BattleSide == SeaBattleSide.Ally).ToList().IndexOf(ship);
        float side = index % 2 == 0 ? -1f : 1f;
        (float gx, float gz) = astern ? Offset(cx, cz, captain.Mover.HeadingNow(), side * 12f, -30f - 8f * (index / 2))
            : Offset(cx, cz, captain.Mover.HeadingNow(), side * (22f + 10f * (index / 2)), -10f * (index / 2));
        if (Distance(x, z, gx, gz) > 8f) Steer(ship, gx, gz, SpeedOf(ship.Definition), now);
    }

    /// <summary>A broadside duel with another NPC ship (Fight's stand-off for a ship target).</summary>
    private void FightShip(SeaNpcState ship, SeaNpcState target, QuestBattleRun run, float x, float z, long now)
    {
        SeaNpcDefinition definition = ship.Definition;
        SeaAiRules rules = Combat.Ai;
        ship.ShipTarget = target;
        CannonDefinition cannon = CannonOf(definition);
        float reach = CannonReach(cannon);
        (float tx, float tz) = target.Position;
        float distance = Distance(x, z, tx, tz);
        float speed = SpeedOf(definition);
        float standOff = reach * Math.Clamp(rules.StandOffPercent, 20, 95) / 100f;
        if (distance > reach * 0.85f)
        {
            float k = standOff / Math.Max(1f, distance);
            Steer(ship, tx - (tx - x) * k, tz - (tz - z) * k, speed, now);
        }
        else
        {
            double bearing = Math.Atan2(tx - x, tz - z);
            double relative = RelativeBearing(ship.Heading, tx - x, tz - z);
            double course = bearing + (relative >= 0 ? -Math.PI / 2 : Math.PI / 2);
            if (distance < standOff * 0.5f) course += relative >= 0 ? -0.5 : 0.5;
            Steer(ship, x + (float)Math.Sin(course) * 45f, z + (float)Math.Cos(course) * 45f, speed * 0.85f, now);
        }
        if (now < ship.NextShotAt || distance > reach) return;
        double off = RelativeBearing(ship.Heading, tx - x, tz - z);
        int side = off >= 0 ? 1 : 0;
        if (!CombatRules.InFiringArc(off, side, cannon.FireAngle, rules.FireArcSlackDegrees)) return;
        if (!CannonPathClear(definition.Scene, x, z, tx, tz, cannon)) { ship.NextShotAt = now + 1000; return; }
        ship.NextShotAt = now + (long)(Math.Max(1f, cannon.ReloadSeconds) * 1000);
        ship.VolleysFired++;
        ShipVolley(ship, target, run, side, distance);
    }

    /// <summary>One NPC ship's broadside at another, seen by everybody in the copy; the hits land after the balls' flight.</summary>
    private void ShipVolley(SeaNpcState ship, SeaNpcState target, QuestBattleRun run, int side, float distance)
    {
        SeaNpcDefinition definition = ship.Definition;
        CannonDefinition cannon = CannonOf(definition);
        AmmunitionDefinition ammunition = Data.FindAmmunition(definition.Ammunition) ?? Data.DefaultAmmunition;
        int balls = Math.Max(1, definition.Cannons);
        int hits = CombatRules.SeaHits(balls, Math.Clamp(definition.HitPercent - ship.HitPenalty, 0, 100));
        int percent = definition.BattleSide == SeaBattleSide.Ally ? Math.Clamp(run.Definition.AllyDamagePercent, 0, 100) : 100;
        VolleyDamage damage = CombatRules.Volley(hits, cannon.Attack, ammunition, target.Definition.ArmourHull, target.Definition.ArmourSail, percent);
        (float x, float z) = ship.Position;
        (float tx, float tz) = target.Position;
        int seed = Random.Next(1, 30000);
        byte[] fire = SeaPackets.Broadside(definition.Id, target.Definition.Id, side, ammunition.ShellType, balls, tx, tz, Data.Rules.BroadsideScatter,
            cannon.BallSpeed, seed);
        foreach (ClientSession session in Sailors(definition)) session.Send(fire, $"({definition.Name} fires at {target.Definition.Name})");
        Later(FlightSeconds(cannon, distance), () =>
        {
            if (Fallen(target)) return;
            byte[] lands = SeaPackets.Volley(target.Definition.Id, ammunition.ShellType, balls, SeaPackets.HitChance(hits, balls), x, z);
            foreach (ClientSession session in Sailors(target.Definition)) session.Send(lands, $"(volley lands on {target.Definition.Name})");
            if (hits > 0) HarmQuestShip(target, damage, run);
        });
    }

    /// <summary>Damage from another NPC ship: an enemy an ally sinks is the captain's (his sinking, his spoils), an ally or a
    /// boat that goes down is gone.</summary>
    private void HarmQuestShip(SeaNpcState target, VolleyDamage damage, QuestBattleRun run)
    {
        if (BoardingDirectory.Of(_context).Holds(target)) return;
        (int keptHull, int keptCrew) = KeepAfloat(target, damage.Hull, damage.Sailors, run.Captain);
        damage = damage with { Hull = keptHull, Sailors = keptCrew };
        bool lethal = target.Hull - damage.Hull <= 0 || target.Sailors - damage.Sailors <= 0;
        if (target.Definition.BattleSide == SeaBattleSide.Enemy && lethal && run.Captain.InWorld)
        {
            run.Captain.SinkSeaNpcBy(target);
            return;
        }
        target.Hull -= damage.Hull;
        target.Sail = Math.Max(0, target.Sail - damage.Sail);
        target.Sailors = Math.Max(0, target.Sailors - damage.Sailors);
        if (!lethal)
        {
            SendShipState(target);
            return;
        }
        Sink(target);
        Tell(run, $"The {target.Definition.Name} goes down.");
    }
}
