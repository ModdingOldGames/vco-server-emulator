using System;
using System.Collections.Generic;
using System.Linq;
using OpenVCO.Bots.Knowledge;
using OpenVCO.Bots.Navigation;
using OpenVCO.Client;
using OpenVCO.Client.World;

namespace OpenVCO.Bots.Behaviours
{
    /// <summary>
    /// Fights an accepted duel (server notice "The duel between A and B begins!"): walks up to the opponent and swings until
    /// the server announces the end, with the PvP rotation of special skills and potions (BotCombatSkills). Nobody dies in a
    /// duel (the server keeps the loser at 1 HP).
    /// </summary>
    public sealed class DuelBehaviour : Behaviour
    {
        private double _nextSwing;
        private double _since;

        public override double Score(BotContext c) => c.See.DuelOpponent != null && c.See.OnLand ? 0.97 : 0;

        public override void Start(BotContext c)
        {
            _since = c.Time;
            c.Stats.DuelsFought++;
            c.Log($"duelling {c.See.DuelOpponent}");
        }

        public override BehaviourResult Tick(BotContext c)
        {
            string? name = c.See.DuelOpponent;
            if (name == null || c.Time - _since > 240) return BehaviourResult.Done;
            Entity? opponent = c.See.FindPlayer(name);
            if (opponent == null) return c.Time - _since > 20 ? BehaviourResult.Done : BehaviourResult.Running;
            float distance = c.See.DistanceTo(opponent);
            if (distance > 2.8f)
            {
                (float x, float z) = opponent.PositionAt(GameClient.Now);
                c.Nav.GoTo(x, z, 1.8f);
                c.Nav.Update();
                return BehaviourResult.Running;
            }
            if (c.See.IsMoving) c.Client.Stop();
            BotCombatSkills.Sustain(c, fighting: true, pvp: true);
            if (c.Time >= _nextSwing)
            {
                c.Client.Interact(opponent.Id);
                _nextSwing = c.Time + 0.8;
                return BehaviourResult.Running;
            }
            BotCombatSkills.Fight(c, BotCombatSkills.PvpFight(c, opponent));
            return BehaviourResult.Running;
        }

        public override void Stop(BotContext c) => c.Nav.Stop();
    }

    /// <summary>
    /// Attacked by a player outside a duel ("X attacks you!"): the bot does not fight back (that would need the PK switch and
    /// risk notoriety) but runs for the nearest safe scene (city or dock, where the server forbids PK).
    /// </summary>
    public sealed class EvadeBehaviour : Behaviour
    {
        private int _haven;

        public override double Score(BotContext c)
        {
            if (c.See.PlayerAttacker == null || c.Time - c.See.PlayerAttackedAt > 25 || c.See.DuelOpponent != null || c.See.InArenaMatch) return 0;
            if (Pvp.Picture(c) != null) return 0; // an arena, the Roman Arena or a siege: fighting is the point
            if (c.Persona?.AttacksPlayers == true && c.See.AtSea) return 0;
            SceneKind kind = c.Atlas.KindOf(c.See.SceneId);
            return kind == SceneKind.City || kind == SceneKind.Dock || kind == SceneKind.Interior ? 0 : 0.98;
        }

        public override void Start(BotContext c)
        {
            int scene = c.See.SceneId;
            _haven = c.Atlas.Scenes.Values
                .Where(s => s.Kind == SceneKind.City || s.Kind == SceneKind.Dock)
                .Select(s => (s.Id, route: c.Atlas.Route(scene, s.Id, allowSea: c.See.AtSea)))
                .Where(x => x.route != null).OrderBy(x => x.route!.Count).Select(x => x.Id).FirstOrDefault();
            c.Log($"attacked by {c.See.PlayerAttacker}: running for {(_haven != 0 ? c.Atlas.NameOf(_haven) : "nowhere")}");
            if (c.See.PlayerAttacker != null) c.Whisper(c.See.PlayerAttacker, "Leave me be! I'm no fighter out here.");
        }

        public override BehaviourResult Tick(BotContext c)
        {
            if (_haven == 0) return BehaviourResult.Failed;
            if (c.See.SceneId == _haven)
            {
                c.See.PlayerAttacker = null;
                return BehaviourResult.Done;
            }
            c.Nav.TravelTo(_haven);
            c.Nav.Update();
            return c.Nav.TravelStatus == NavStatus.Failed ? BehaviourResult.Failed : BehaviourResult.Running;
        }

        public override void Stop(BotContext c) => c.Nav.Stop();
    }

    /// <summary>The town guards a marked bot knows of: the standing posts from the atlas, and those it has seen in this scene, kept
    /// where they were last (patrols are known only by sight).</summary>
    public sealed class GuardWatch
    {
        /// <summary>The 16 m a guard sees (server PvpRules.GuardSight), and two more.</summary>
        public const float Sight = 18f;

        private int _scene;
        private readonly Dictionary<int, (float X, float Z)> _guards = new Dictionary<int, (float X, float Z)>();

        public void Look(BotContext c)
        {
            if (_scene != c.See.SceneId) _guards.Clear();
            _scene = c.See.SceneId;
            // to an honest captain a guard is somebody to talk to, so he may stand in the client's list of NPCs, not of monsters
            foreach (Entity guard in c.See.World.Entities.Values.Where(e => e.Visible && e.IsCityGuard)) _guards[guard.Id] = guard.PositionAt(GameClient.Now);
        }

        /// <summary>Distance to the next guard seen.</summary>
        public float Seen(float x, float z)
        {
            float nearest = float.MaxValue;
            foreach (var guard in _guards.Values) nearest = Math.Min(nearest, Distance(guard.X, guard.Z, x, z));
            return nearest;
        }

        /// <summary>Distance to the next guard seen or post known.</summary>
        public float Nearest(BotContext c, float x, float z)
        {
            float nearest = Seen(x, z);
            foreach (var post in c.Atlas.GuardPosts(c.See.SceneId)) nearest = Math.Min(nearest, Distance(post.X, post.Z, x, z) - post.Spread);
            return nearest;
        }

        /// <summary>Whether a way from here comes nearer to a guard than that.</summary>
        public bool LeadsPast(BotContext c, IEnumerable<(float X, float Z)> way, float metres)
        {
            var from = c.See.Position;
            foreach (var corner in way)
            {
                int steps = 1 + (int)(Distance(from.X, from.Z, corner.X, corner.Z) / 4);
                for (int s = 1; s <= steps; s++)
                    if (Nearest(c, from.X + (corner.X - from.X) * s / steps, from.Z + (corner.Z - from.Z) * s / steps) < metres) return true;
                from = corner;
            }
            return false;
        }

        public static float Distance(float ax, float az, float bx, float bz) => (float)Math.Sqrt((ax - bx) * (ax - bx) + (az - bz) * (az - bz));
    }

    /// <summary>
    /// A marked captain (pink or red name) standing in a guarded town leaves it for the nearest scene the guards do not keep
    /// (a suburb without guards at its gate, else the sea): the town guards set on him on sight (server CityGuards, docs/research/town-guards.md). Ahead of
    /// Resipiscence, which a guard's shot would only interrupt.
    /// </summary>
    public sealed class LeaveGuardedTownBehaviour : Behaviour
    {
        /// <summary>No way out (no ship, a wreck): long enough to repent in a quiet corner of the town instead (RepentBehaviour).</summary>
        private const double StayHiddenSeconds = 260;

        private int _from;
        private double _nextTry = double.NegativeInfinity;
        /// <summary>The town in which the bot has already waited once because its way out leads past a guard.</summary>
        private int _hidIn;
        private readonly GuardWatch _watch = new GuardWatch();

        private static bool Marked(BotContext c, out bool pirate)
        {
            int notoriety = c.Self.Int("Notoriety");
            pirate = notoriety >= Navigator.MarkedPirateNotoriety;
            return notoriety > 0;
        }

        public override double Score(BotContext c)
        {
            if (c.Time < _nextTry || !c.See.OnLand || c.Self.Int("Dead") != 0 || c.See.HpRatio <= 0) return 0;
            if (!Marked(c, out bool pirate) || !WorldAtlas.GuardedTown(c.See.SceneId, pirate)) return 0;
            return 0.97;
        }

        public override void Start(BotContext c)
        {
            _from = c.See.SceneId;
            Marked(c, out bool pirate);
            int exit = Nearest(c, _from, pirate, allowSea: false) ?? Nearest(c, _from, pirate, allowSea: true) ?? 0;
            if (exit == 0)
            {
                c.Log("marked name in a guarded town, and no way out the guards do not keep");
                return;
            }
            // a pink name can be repented here, out of sight; only when that failed does the bot dare to walk past a guard
            _watch.Look(c);
            if (!pirate && c.Self.Int("Notoriety") == 1 && _hidIn != _from
                && Navigator.MarkedRoute(c.Atlas, _from, exit, pirate) is { Count: > 1 } route && route[0].Link is { } first
                && c.Nav.Grid?.FindPath(c.See.Position.X, c.See.Position.Z, first.X, first.Z, 60000) is { } way && _watch.LeadsPast(c, way, GuardWatch.Sight))
            {
                _hidIn = _from;
                c.Log($"marked name: a guard stands on the way out of {c.Atlas.NameOf(_from)}, staying out of sight");
                return;
            }
            _hidIn = 0;
            c.Log($"marked name: leaving {c.Atlas.NameOf(_from)} for {c.Atlas.NameOf(exit)} before the guards see it");
            c.Nav.TravelTo(exit);
        }

        /// <summary>The nearest scene (fewest links) out of the guarded towns, walking through the town the bot is in.</summary>
        private static int? Nearest(BotContext c, int from, bool pirate, bool allowSea)
        {
            var seen = new HashSet<int> { from };
            var queue = new Queue<int>();
            queue.Enqueue(from);
            while (queue.Count > 0)
            {
                int scene = queue.Dequeue();
                foreach (AtlasLink link in c.Atlas.LinksFrom(scene))
                {
                    int next = link.TargetScene;
                    if (next <= 0 || !seen.Add(next)) continue;
                    if (!allowSea && (link.Sail || WorldAtlas.IsSeaKind(c.Atlas.KindOf(next)))) continue;
                    SceneKind kind = c.Atlas.KindOf(next);
                    if (kind == SceneKind.Interior || kind == SceneKind.Instance) continue;
                    if (c.Atlas.GuardedGate(next)) continue; // the gate guards would have him at once
                    if (!WorldAtlas.GuardedTown(next, pirate)) return next;
                    queue.Enqueue(next);
                }
            }
            return null;
        }

        public override BehaviourResult Tick(BotContext c)
        {
            if (!Marked(c, out bool pirate) || !WorldAtlas.GuardedTown(c.See.SceneId, pirate)) return BehaviourResult.Done;
            if (!c.Nav.Travelling)
            {
                _nextTry = c.Time + StayHiddenSeconds;
                return BehaviourResult.Failed;
            }
            c.Nav.Update();
            if (c.Nav.TravelStatus == NavStatus.Failed)
            {
                _nextTry = c.Time + StayHiddenSeconds;
                return BehaviourResult.Failed;
            }
            return BehaviourResult.Running;
        }

        public override void Stop(BotContext c) => c.Nav.Stop();
    }

    /// <summary>
    /// A pink name (notoriety 1, after attacking an innocent captain or a guard) is a prison term waiting at the next port:
    /// the bot walks to a quiet spot well out of the sight of every guard it sees or knows of and uses the Command window's
    /// Resipiscence there (server ClientSession.StartResipiscence: three minutes still and unattacked turn the name blue, 0.70
    /// Suspend.ini [Resipiscence1]). When a guard comes near meanwhile it breaks off and looks for another spot; one who comes
    /// round a corner may still catch it. Not in a fight, a duel or an arena match; after an interruption it tries again a
    /// minute later. A red name cannot be repented: the bot lives with it (the guards of the next port take it to prison, as
    /// any captain).
    /// </summary>
    public sealed class RepentBehaviour : Behaviour
    {
        /// <summary>How long the bot waits for the blue name before it gives up this try (the server's three minutes and slack).</summary>
        public double GiveUpSeconds { get; set; } = 210;

        /// <summary>Wait after an interrupted try.</summary>
        public double RetrySeconds { get; set; } = 60;

        /// <summary>A spot this far from every guard is quiet: his 16 m of sight and some twenty seconds of a patrol's walk.</summary>
        public const float QuietDistance = 40f;

        /// <summary>A guard this near ends it: ten metres before he can see the bot.</summary>
        public const float AlarmDistance = 26f;

        private double _since;
        private double _nextTry = double.NegativeInfinity;
        private bool _walking;
        private int _moves;
        private float _alarm;
        private readonly GuardWatch _watch = new GuardWatch();

        public override double Score(BotContext c)
        {
            if (c.Self.Int("Notoriety") != 1 || c.Time < _nextTry) return 0;
            if (c.See.UnderAttack || c.See.DuelOpponent != null || c.See.InArenaMatch || c.Time - c.See.PlayerAttackedAt < 30) return 0;
            if (c.Self.Int("Dead") != 0 || c.See.HpRatio <= 0) return 0;
            return 0.95;
        }

        public override void Start(BotContext c)
        {
            _moves = 0;
            c.Nav.Stop();
            c.Client.Stop();
            Settle(c);
        }

        /// <summary>Repents here when it is quiet, else walks to where it is; false when there is no such place.</summary>
        private bool Settle(BotContext c)
        {
            _since = c.Time;
            _watch.Look(c);
            var here = c.See.Position;
            if (!c.See.OnLand || _watch.Nearest(c, here.X, here.Z) >= QuietDistance)
            {
                Repent(c);
                return true;
            }
            _walking = true;
            if (++_moves > 6 || QuietSpot(c) is not { } spot)
            {
                c.Log($"pink name, and no quiet spot out of the guards' sight: at {here.X:0},{here.Z:0}, {_watch.Nearest(c, here.X, here.Z):0} m from the next guard, try {_moves}");
                _since = double.NegativeInfinity; // Tick gives up
                return false;
            }
            c.Log($"pink name: to a quiet spot at {spot.X:0},{spot.Z:0}, {_watch.Nearest(c, spot.X, spot.Z):0} m from the next guard");
            c.Nav.GoTo(spot.X, spot.Z, 1.5f);
            return true;
        }

        private void Repent(BotContext c)
        {
            _walking = false;
            _since = c.Time;
            _alarm = Math.Min(AlarmDistance, _watch.Nearest(c, c.See.Position.X, c.See.Position.Z) - 4); // where no spot is really quiet it does not run in circles
            c.Nav.Stop();
            c.Client.Stop();
            c.Client.Command("Resipiscence");
            c.Log("pink name: Resipiscence");
        }

        private static float Distance(float ax, float az, float bx, float bz) => GuardWatch.Distance(ax, az, bx, bz);

        /// <summary>The nearest reachable open ground away from guards, beasts and exits, on a way that does not lead past a guard.</summary>
        private (float X, float Z)? QuietSpot(BotContext c)
        {
            if (c.Nav.Grid is not { } grid) return null;
            var here = c.See.Position;
            float now = _watch.Nearest(c, here.X, here.Z);
            var beasts = c.See.Monsters.Where(m => !m.IsCityGuard).Select(m => m.PositionAt(GameClient.Now)).ToList();
            var exits = c.Atlas.LinksFrom(c.See.SceneId);
            var spots = new List<(float X, float Z, float Far)>();
            for (float ring = 12; ring <= 180; ring += 12)
                for (int i = 0; i < 16; i++)
                {
                    double angle = (i + c.Random.NextDouble()) * Math.PI / 8;
                    float x = here.X + ring * (float)Math.Cos(angle), z = here.Z + ring * (float)Math.Sin(angle);
                    if (!grid.IsWalkable(x, z)) continue;
                    if (beasts.Any(b => Distance(b.Item1, b.Item2, x, z) < 18) || exits.Any(e => Distance(e.X, e.Z, x, z) < e.Radius + 8)) continue;
                    spots.Add((x, z, _watch.Nearest(c, x, z)));
                }
            // quiet ones by the way, then the farthest from the guards that is still out of their sight, then any that is farther off
            foreach (var spot in spots.Where(s => s.Far >= QuietDistance).Take(14)
                         .Concat(spots.Where(s => s.Far >= AlarmDistance + 4 && s.Far < QuietDistance).OrderByDescending(s => s.Far).Take(6))
                         .Concat(spots.Where(s => s.Far >= now + 8 && s.Far < AlarmDistance + 4).OrderByDescending(s => s.Far).Take(6)))
            {
                var path = grid.FindPath(here.X, here.Z, spot.X, spot.Z, 60000);
                if (path == null || path.Count == 0) continue;
                if (!_watch.LeadsPast(c, path, Math.Min(now, 20f) - 1)) return (spot.X, spot.Z);
            }
            return null;
        }

        public override BehaviourResult Tick(BotContext c)
        {
            if (c.Self.Int("Notoriety") == 0)
            {
                c.Log("name is blue again");
                return BehaviourResult.Done;
            }
            if (c.Self.Int("Notoriety") != 1 || c.See.UnderAttack || c.Time - _since > GiveUpSeconds)
            {
                // with a guard in the way soon again, he walks on; after an interruption a minute later
                _nextTry = c.Time + (double.IsNegativeInfinity(_since) ? 10 : RetrySeconds);
                return BehaviourResult.Failed;
            }
            _watch.Look(c);
            if (_walking)
            {
                c.Nav.Update();
                if (c.Nav.Status == NavStatus.Arrived || c.Nav.Status == NavStatus.Failed) Settle(c);
                return BehaviourResult.Running;
            }
            var here = c.See.Position;
            if (c.See.OnLand && _watch.Seen(here.X, here.Z) < _alarm)
            {
                c.Log("a guard comes near: away from here");
                Settle(c);
            }
            return BehaviourResult.Running;
        }

        public override void Stop(BotContext c)
        {
            c.Nav.Stop();
            if (c.Self.Int("Notoriety") != 0 && _nextTry <= c.Time) _nextTry = c.Time + RetrySeconds;
        }
    }

    /// <summary>
    /// Now and then steps into an interior of the scene (tavern, church, yard) through its exit, looks around, and comes
    /// back out. Interiors are the "xx004/006/007" scenes the atlas knows.
    /// </summary>
    public sealed class VisitInteriorBehaviour : Behaviour
    {
        private int _from;
        private int _inside;
        private double _enteredAt;
        private double _lastVisit = double.NegativeInfinity;

        public double Interval { get; set; } = 240;

        // not the rooms of our own: a company's house or a step of its story is no place to drop in
        private static bool IsShop(BotContext c, AtlasLink link)
            => c.Atlas.KindOf(link.TargetScene) == SceneKind.Interior && !OpenVCO.Formats.Scenes.RoomFile.IsRoom(link.TargetScene);

        public override double Score(BotContext c)
        {
            if (_inside != 0) return 0.6;
            if (!c.See.OnLand || c.Time - _lastVisit < Interval) return 0;
            return c.Atlas.LinksFrom(c.See.SceneId).Any(l => IsShop(c, l)) ? 0.2 : 0;
        }

        public override void Start(BotContext c)
        {
            if (_inside != 0) return;
            AtlasLink? door = c.Atlas.LinksFrom(c.See.SceneId).Where(l => IsShop(c, l))
                .OrderBy(l => c.See.DistanceTo(l.X, l.Z)).FirstOrDefault();
            _from = c.See.SceneId;
            _inside = door?.TargetScene ?? 0;
            _enteredAt = 0;
            _lastVisit = c.Time;
        }

        public override BehaviourResult Tick(BotContext c)
        {
            if (_inside == 0) return BehaviourResult.Failed;
            if (_enteredAt <= 0)
            {
                if (c.See.SceneId == _inside)
                {
                    _enteredAt = c.Time;
                    c.Stats.InteriorsVisited++;
                    c.Log($"inside {c.Atlas.NameOf(_inside)}");
                    return BehaviourResult.Running;
                }
                c.Nav.TravelTo(_inside);
                c.Nav.Update();
                return c.Nav.TravelStatus == NavStatus.Failed ? End(BehaviourResult.Failed) : BehaviourResult.Running;
            }
            if (c.Time - _enteredAt < 20) return BehaviourResult.Running;
            if (c.See.SceneId == _from) return End(BehaviourResult.Done);
            c.Nav.TravelTo(_from);
            c.Nav.Update();
            return c.Nav.TravelStatus == NavStatus.Failed ? End(BehaviourResult.Failed) : BehaviourResult.Running;
        }

        private BehaviourResult End(BehaviourResult result)
        {
            _inside = 0;
            return result;
        }

        public override void Stop(BotContext c) => c.Nav.Stop();
    }
}
