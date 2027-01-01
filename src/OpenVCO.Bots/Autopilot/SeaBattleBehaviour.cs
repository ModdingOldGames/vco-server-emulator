using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using OpenVCO.Bots.Behaviours;
using OpenVCO.Bots.Navigation;
using OpenVCO.Client;
using OpenVCO.Client.World;

namespace OpenVCO.Bots.Autopilot
{
    /// <summary>
    /// Sea auto battle: the captain picks NPC ships by the settings (level window, priority), manoeuvres by the strategy
    /// (Broadside / Kite / Aggressive / Defensive), fires when a battery bears (a click on a ship fires the side it is on,
    /// in range and inside the arc), rams when the strategy and the Ram stunt allow, uses repair and sailor items, and
    /// breaks off to run when the hull or crew is low or a much stronger ship comes close. As a route escort
    /// (<see cref="Escort"/>) it ends once no hostile ship is about; on its own it hunts within the hunt radius.
    /// </summary>
    public sealed class SeaBattleBehaviour : Behaviour, IResumable
    {
        private const float Danger = 160f, Clear = 260f;
        private readonly SeaBattleSettings _s;
        private readonly SeaWatch _watch;
        private readonly Func<IEnumerable<SupplyRule>> _rules;
        private readonly Supplies _supplies;
        private int _target, _flee;
        private double _nextShot, _nextSteer, _hitAt = double.NegativeInfinity, _targetSince, _inRangeAt, _lastShotAt, _noticeSeen = double.NegativeInfinity, _quietSince;
        private int _lastHull = -1, _circle = 1, _sunk0, _crew0;
        private float _rangeScale = 1f;
        private (float X, float Z) _anchor;
        private readonly Dictionary<int, int> _hitShips = new Dictionary<int, int>();
        private readonly Dictionary<int, double> _skip = new Dictionary<int, double>();

        public SeaBattleBehaviour(SeaBattleSettings settings, SeaWatch watch, Func<IEnumerable<SupplyRule>> rules, Supplies supplies)
        {
            _s = settings;
            _watch = watch;
            _rules = rules;
            _supplies = supplies;
        }

        /// <summary>Route escort: fight only what threatens the ship and end when the sea is clear.</summary>
        public bool Escort { get; set; }
        public string Status { get; private set; } = "";
        public string EndReason { get; private set; } = "";
        public int Sinkings { get; private set; }
        public int Broadsides { get; private set; }
        /// <summary>A strategy for this fight instead of the settings' one (a trade route's own choice); null = the settings.</summary>
        public SeaStrategy? StrategyOverride { get; set; }
        public SeaStrategy Strategy => StrategyOverride ?? _s.Strategy;
        /// <summary>Grappling stunts thrown (Boarding strategy): attempts, whether they held or not.</summary>
        public int HookThrows { get; private set; }
        /// <summary>Throws that held (SeaWatch.Grapples since this battle began): a throw is no boarding until the server says so.</summary>
        public int Boardings => _watch.Grapples - _grapples0;
        private int _grapples0;
        private bool _noHook;
        private int _aimedAt;
        private double _hookAskedAt = double.NegativeInfinity;
        public int Target => _target;
        public bool Fleeing => _flee != 0;
        /// <summary>The escort broke off because the enemy is too strong or the ship too hurt: the route should sail on.</summary>
        public bool Outclassed { get; private set; }

        public static int SeaLevel(BotContext c) => Math.Max(1, c.See.SkillLevel("SKILL_SEABATTLE"));

        public override double Score(BotContext c) => 1;

        public override void Start(BotContext c)
        {
            _target = 0;
            _flee = 0;
            _anchor = c.See.Position;
            _lastHull = -1;
            _sunk0 = _watch.Sunk;
            _grapples0 = _watch.Grapples;
            _crew0 = Math.Max(1, c.Self.Int("NumSailor"));
            _quietSince = c.Time;
            _battleScene = WorldMap(c) ? 0 : c.World.SceneId;
            EndReason = "";
            Outclassed = false;
            c.Log($"sea battle: {Strategy}, own Sea Battle level {SeaLevel(c)}{(Escort ? " (escort)" : "")}");
        }

        /// <summary>Back from a pause: the hunting ground and the count of ships sunk stay; the target is chosen again.</summary>
        public void Resume(BotContext c, double pausedSeconds)
        {
            _target = 0;
            _flee = 0;
            _lastHull = -1;
            _quietSince = c.Time;
            EndReason = "";
            c.Log("sea battle: resumed");
        }

        private int _battleScene;

        /// <summary>The world maps (1000xxx): their ships are traffic, merchants among them; the auto battle hunts there only
        /// ships the server marks as his enemies (Notoriety 1), and each fight moves to an open-sea battle of its own.</summary>
        private static bool WorldMap(BotContext c) => c.World.SceneId / 1000 == 1000;

        private static bool Afloat(Entity? e) => e != null && e.Visible && e.Int("Dead") == 0 && HullOf(e) > 0;

        private static int HullOf(Entity e) => e.Properties.ContainsKey("RatioHP") ? e.Int("RatioHP", 100) : e.Int("RatioShipHP", 100);

        /// <summary>SelectState of an ally or a protected ship of a quest battle (server SeaWorld.SelectStateOf): the friendly arrow.</summary>
        public const int FriendlySelectState = 28;

        /// <summary>Ships the auto battle may fight or run from: not allies, and on a world map only the server's enemies of this
        /// captain (Notoriety 1: pirates, his bounty targets, traffic hostile to him), never peaceful traffic.</summary>
        private IEnumerable<Entity> Hostiles(BotContext c)
        {
            bool map = WorldMap(c);
            return c.See.SeaNpcs.Where(e => Afloat(e) && e.Int("SelectState", 3) != FriendlySelectState && (!map || e.Int("Notoriety", 1) > 0));
        }

        /// <summary>Ships the auto battle may open fire on: not a nation's ship that has not struck him (the server's GunsHold), which he
        /// only runs from.</summary>
        private IEnumerable<Entity> Prey(BotContext c) => Hostiles(c).Where(e => e.Int("GunsHold") == 0);

        private BehaviourResult End(BotContext c, string why, bool done)
        {
            EndReason = why;
            Status = why;
            c.Nav.Stop();
            c.Log("sea battle: " + why);
            return done ? BehaviourResult.Done : BehaviourResult.Failed;
        }

        public override BehaviourResult Tick(BotContext c)
        {
            // on the boarding deck the captain fights on foot (the server runs the crews; BoardingDirectory): wait for the return
            if (_watch.OnDeck)
            {
                Status = "Fighting on the boarding deck";
                c.Nav.Stop();
                _quietSince = c.Time;
                return BehaviourResult.Running;
            }
            if (!c.See.AtSea)
            {
                if (Escort) return End(c, "Ashore", true);
                return End(c, c.Self.Int("Dead") != 0 || c.See.ShipWrecked ? "The ship sank: sea battle stopped." : "Sea battle works at sea only.", false);
            }
            if (c.Self.Int("Dead") != 0) return End(c, "The ship sank: sea battle stopped.", false);
            // a battle off the world map is over once the captain is back on it: the auto battle stops there instead of turning
            // on the traffic (a7c220 / coordinator 2026-12-27: it sailed on and attacked a peaceful merchant, reputation lost)
            if (!WorldMap(c)) _battleScene = c.World.SceneId;
            else if (_battleScene != 0 && !Escort) return End(c, "The battle is over: sea battle stopped.", true);
            if (!Escort && (_watch.BribeDemand > 0 || _watch.BribeBoxOpen))
            {
                if (!_watch.AnswerBribe(c, _s.Bribe, _s.MaxBribe, true, out bool paid))
                {
                    c.Nav.Stop();
                    Status = $"Pirates demand {_watch.BribeDemand} silver: answer the box";
                    return BehaviourResult.Running;
                }
                Status = paid ? "Paying the pirates" : "Refusing the pirates: battle stations";
            }
            int hull = Supplies.Percent(c, SupplyKind.Hull);
            // the crew is measured against what the ship carried when the battle began (a starter ship sails with a few
            // sailors of a big crew: that is no reason to run)
            int crew = (int)(Math.Max(0, c.Self.Int("NumSailor")) * 100L / Math.Max(1, _crew0));
            int rawHull = c.Self.Properties.ContainsKey("S/HP") ? c.Self.Int("S/HP") : c.Self.Int("RatioShipHP", 100);
            if (_lastHull >= 0 && rawHull < _lastHull) _hitAt = c.Time;
            _lastHull = rawHull;
            if (_s.UseRepairItems) _supplies.Tick(c, _rules(), k => k == SupplyKind.Hull || k == SupplyKind.Sailors);
            Sinkings = Math.Max(Sinkings, _watch.Sunk - _sunk0);
            if (!Escort && _s.StopAfterSinkings > 0 && Sinkings >= _s.StopAfterSinkings) return End(c, $"{Sinkings} ships sunk: sea battle done.", true);
            if (c.See.LastSeaNoticeAt > _noticeSeen)
            {
                _noticeSeen = c.See.LastSeaNoticeAt;
                if (c.See.LastSeaNotice.Contains("out of range")) _rangeScale = Math.Max(0.5f, _rangeScale * 0.85f);
                if (c.See.LastSeaNotice.Contains("firing arc")) _nextSteer = 0;
                if (c.See.LastSeaNotice.Contains("out of cannonballs") || c.See.LastSeaNotice.Contains("no cannons"))
                    return End(c, "Out of cannonballs: sea battle stopped.", false);
            }
            int own = SeaLevel(c);

            // run when hurt or outclassed
            bool hurt = hull < _s.RetreatHull || (crew < _s.RetreatSailors && _crew0 > 1);
            Entity? strong = _s.AvoidStronger ? Hostiles(c).Where(s => s.Int("Level") > own + _s.AvoidAbove && c.See.DistanceTo(s) < Danger).OrderBy(c.See.DistanceTo).FirstOrDefault() : null;
            if (Escort && (hurt || strong != null) && _flee == 0)
            {
                // a route's escort does not run on its own: the voyage itself is the escape
                Outclassed = true;
                return End(c, strong != null ? $"{strong.Name} (level {strong.Int("Level")}) is too strong: sailing on" : $"hull {hull} %, crew {crew} %: sailing on", true);
            }
            if (_flee == 0 && (hurt || strong != null))
            {
                Entity? from = strong ?? Hostiles(c).OrderBy(c.See.DistanceTo).FirstOrDefault();
                if (from != null && c.See.DistanceTo(from) < Clear)
                {
                    _flee = from.Id;
                    _target = 0;
                    _nextSteer = 0;
                    c.Log(hurt ? $"sea battle: hull {hull} %, crew {crew} %: breaking off" : $"sea battle: {from.Name} (level {from.Int("Level")}) is too strong: sailing away");
                }
            }
            if (_flee != 0) return Flee(c, hull);

            Entity? t = _target != 0 ? c.World.Find(_target) : null;
            if (!Afloat(t))
            {
                if (t != null && _hitShips.ContainsKey(t.Id)) c.Log($"sea battle: {t.Name} is out of the fight");
                t = Pick(c, own);
                _target = t?.Id ?? 0;
                _targetSince = c.Time;
                _lastShotAt = _inRangeAt = c.Time;
                if (t != null) c.Log($"sea battle: target {t.Name} (level {t.Int("Level")}, {Distance(c, t):F0} m)");
            }
            if (t == null)
            {
                if (Escort)
                {
                    if (c.Time - _quietSince > 4 && !_watch.RecentBattle(4)) return End(c, "The sea is clear", true);
                }
                else Cruise(c);
                Status = Escort ? "Watching for attackers" : "Searching for ships";
                return BehaviourResult.Running;
            }
            _quietSince = c.Time;
            if (c.Time - Math.Max(_lastShotAt, _inRangeAt) > 60)
            {
                // a minute out of range: that ship cannot be caught
                _skip[t.Id] = c.Time + 180;
                _target = 0;
                return BehaviourResult.Running;
            }
            return Engage(c, t, hull);
        }

        private Entity? Pick(BotContext c, int own)
        {
            bool attacked = c.Time - _hitAt < 15 || _watch.RecentBattle(20);
            float within = Escort || Strategy == SeaStrategy.Defensive || _s.HuntRadius <= 0 ? (attacked ? Clear : 0) : _s.HuntRadius;
            if (within <= 0) return null;
            // on a world map Hostiles holds only his enemies anyway; peaceful traffic and nations at peace never (coordinator 2026-12-27)
            var list = Prey(c).Where(s => c.See.DistanceTo(s) <= within && !(_skip.TryGetValue(s.Id, out double until) && c.Time < until));
            // what attacks us is fought whatever its level (unless the avoid rule runs from it); prey must be in the window
            if (!attacked) list = list.Where(s => s.Int("Level") <= own + _s.LevelsAbove);
            var candidates = list.ToList();
            switch (_s.Priority)
            {
                case TargetPriority.LowestLevel: return candidates.OrderBy(s => s.Int("Level")).ThenBy(c.See.DistanceTo).FirstOrDefault();
                case TargetPriority.HighestLevel: return candidates.OrderByDescending(s => s.Int("Level")).ThenBy(c.See.DistanceTo).FirstOrDefault();
                case TargetPriority.Weakest: return candidates.OrderBy(HullOf).ThenBy(c.See.DistanceTo).FirstOrDefault();
                default: return candidates.OrderBy(c.See.DistanceTo).FirstOrDefault();
            }
        }

        /// <summary>How far ahead a course in battle is laid: with the target ahead or abeam far enough to keep her way on; with the
        /// target on the quarter or astern so near that she slows and swings almost on the spot. Circling at speed, a pirate who
        /// follows stays on her quarter for minutes, where no gun bears.</summary>
        private const float Lead = 90f, SwingLead = 12f;

        private BehaviourResult Engage(BotContext c, Entity t, int hull)
        {
            int their = HullOf(t);
            if (!_hitShips.TryGetValue(t.Id, out int seen) || their < seen) _hitShips[t.Id] = their;
            float range = Math.Max(20f, _watch.FireRange * _rangeScale);
            float d = Distance(c, t);
            (float x0, float z0) = c.See.Position;
            (float tx, float tz) = t.PositionAt(GameClient.Now);
            float dx = tx - x0, dz = tz - z0;
            float len = Math.Max(0.1f, (float)Math.Sqrt(dx * dx + dz * dz));
            if (d <= range) _inRangeAt = c.Time;
            if (c.Time >= _nextSteer)
            {
                _nextSteer = c.Time + 2.5;
                float stand, closeAt;
                // a boarder is kept at arm's length (Kite) unless the captain chose to close in
                bool boarder = _s.AvoidBoarding && Strategy != SeaStrategy.Aggressive && Strategy != SeaStrategy.Boarding
                    && (t.Name.IndexOf("Raiding", StringComparison.OrdinalIgnoreCase) >= 0 || c.Time - _watch.BoardedAt < 90);
                SeaStrategy strategy = boarder ? SeaStrategy.Kite : Strategy;
                switch (strategy)
                {
                    case SeaStrategy.Kite: stand = range * 0.85f; closeAt = range * 0.95f; break;
                    case SeaStrategy.Aggressive: stand = range * 0.3f; closeAt = range * 0.45f; break;
                    case SeaStrategy.Boarding: stand = Math.Min(range * 0.3f, _s.BoardReach * 0.5f); closeAt = Math.Min(range * 0.45f, _s.BoardReach * 0.9f); break;
                    default: stand = range * 0.55f; closeAt = range * 0.95f; break;
                }
                if (strategy == SeaStrategy.Kite && d < range * 0.55f)
                {
                    // too close for the kite: open the distance first
                    c.Nav.GoTo(x0 - dx / len * 60f, z0 - dz / len * 60f, 4f);
                }
                else if (d > (strategy == SeaStrategy.Aggressive || strategy == SeaStrategy.Boarding ? closeAt : range * 1.6f))
                {
                    c.Nav.GoTo(tx - dx / len * stand, tz - dz / len * stand, 4f);
                }
                else
                {
                    // across the line of sight: the target comes abeam, on the side she is on already (a ship turns 5 to 10
                    // degrees a second: the other side would cost her half a minute without a shot). Beyond the distance wanted
                    // the course leans towards the target, inside it away from it, as far as the guns still bear.
                    double off = OffTheBow(c.Self, dx, dz);
                    if (Math.Abs(off) > 15 && Math.Abs(off) < 165) _circle = off > 0 ? 1 : -1;
                    double half = Math.Max(10, _watch.FireArc * 0.5);
                    double lean = Math.Max(-1.0, Math.Min(1.0, (d - stand) / Math.Max(1f, closeAt - stand))) * half * 0.6;
                    // just out of range she closes on a slant instead of turning bow on and back again
                    if (d > closeAt) lean = Math.Min(80, half * 0.6 + (d - closeAt) / Math.Max(1f, range * 0.3f) * (80 - half * 0.6));
                    double course = Math.Atan2(dx, dz) - _circle * (90 - lean) * Math.PI / 180;
                    float lead = Math.Abs(off) > 90 + half * 0.8 && d < range * 1.2f ? SwingLead : Lead;
                    c.Nav.GoTo(x0 + (float)Math.Sin(course) * lead, z0 + (float)Math.Cos(course) * lead, Math.Min(4f, lead * 0.25f));
                }
            }
            c.Nav.Update();
            if (Strategy == SeaStrategy.Aggressive && _s.Ram && d < 25f) UseStunt(c, "US_BUMP");
            // without a grappling hook fitted the server refuses: stop trying for this battle (the ship fights at close range)
            if (c.See.LastSeaNotice.Contains("no grappling hook") && c.See.LastSeaNoticeAt > _hookAskedAt) _noHook = true;
            if (Strategy == SeaStrategy.Boarding && !_noHook && d <= _s.BoardReach
                && c.Self.Int("NumSailor") * 100L >= (long)_s.BoardMinCrew * Math.Max(1, _crew0))
            {
                // the server grapples its sea target: attack the ship first (a broadside order sets it even out of the arc)
                if (_aimedAt != t.Id) { c.Client.Interact(t); _aimedAt = t.Id; }
                else if (UseStunt(c, "US_HOOK"))
                {
                    HookThrows++;
                    _hookAskedAt = c.See.LastSeaNoticeAt;
                }
            }
            if (d <= range && c.Time >= _nextShot && Bears(c, dx, dz))
            {
                c.Client.Interact(t);
                _aimedAt = t.Id;
                Broadsides++;
                _lastShotAt = c.Time;
                _nextShot = c.Time + 1.2;
            }
            // Combat repairing below half hull (the shared stunt logic; ramming and boarding stay the captain's strategy above)
            if (hull < 50) BotCombatSkills.Sea(c, new SeaPicture { Target = t, Range = range, Ammunition = false, Mines = false });
            Status = $"Fighting {t.Name} ({their} % hull) - own hull {hull} %";
            return BehaviourResult.Running;
        }

        private BehaviourResult Flee(BotContext c, int hull)
        {
            Entity? from = c.World.Find(_flee);
            Entity? nearest = Hostiles(c).OrderBy(c.See.DistanceTo).FirstOrDefault();
            bool clear = (from == null || !Afloat(from) || Distance(c, from) > Clear) && (nearest == null || Distance(c, nearest) > Clear * 0.8f);
            bool recovered = hull >= Math.Min(95, _s.RetreatHull + 25) && c.Self.Int("NumSailor") * 100L >= (long)_s.RetreatSailors * _crew0;
            if (clear)
            {
                _flee = 0;
                c.Nav.Stop();
                if (!recovered && !Escort) return End(c, $"Broke off with the hull at {hull} %: sea battle stopped. Repair the ship.", false);
                return Escort ? End(c, "Escaped", true) : BehaviourResult.Running;
            }
            if (c.Time >= _nextSteer)
            {
                _nextSteer = c.Time + 2;
                Entity threat = from != null && Afloat(from) ? from : nearest!;
                (float x, float z) = c.See.Position;
                (float tx, float tz) = threat.PositionAt(GameClient.Now);
                float dx = x - tx, dz = z - tz;
                float len = Math.Max(0.1f, (float)Math.Sqrt(dx * dx + dz * dz));
                c.Nav.GoTo(x + dx / len * 90f, z + dz / len * 90f, 5f);
            }
            c.Nav.Update();
            BotCombatSkills.Sea(c, new SeaPicture { Retreating = true });
            Status = $"Running from {(from?.Name ?? "the enemy")} (hull {hull} %)";
            return BehaviourResult.Running;
        }

        private void Cruise(BotContext c)
        {
            if (c.Nav.Update() == NavStatus.Moving) return;
            (float x, float z) = _anchor;
            double angle = c.Random.NextDouble() * Math.PI * 2;
            float r = Math.Min(120f, Math.Max(40f, _s.HuntRadius * 0.4f));
            c.Nav.GoTo(x + (float)Math.Cos(angle) * r, z + (float)Math.Sin(angle) * r, 6f);
        }

        /// <summary>True when the target lies inside the guns' arc on either beam, judging the heading from the course.</summary>
        private bool Bears(BotContext c, float dx, float dz)
        {
            Entity self = c.Self;
            float hx = self.DestX - self.X, hz = self.DestZ - self.Z;
            if (hx * hx + hz * hz < 0.01f) return true;
            double half = Math.Max(10, _watch.FireArc * 0.5);
            return Math.Abs(Math.Abs(OffTheBow(self, dx, dz)) - 90) <= half;
        }

        /// <summary>Degrees the target lies off the bow (+ to starboard), the bow being on the leg she sails.</summary>
        private static double OffTheBow(Entity self, float dx, float dz)
        {
            float hx = self.DestX - self.X, hz = self.DestZ - self.Z;
            double heading = hx * hx + hz * hz < 0.01f ? self.Heading / 10.0 : Math.Atan2(hx, hz) * 180 / Math.PI;
            double bearing = Math.Atan2(dx, dz) * 180 / Math.PI;
            return ((bearing - heading) % 360 + 540) % 360 - 180;
        }

        private readonly Dictionary<string, double> _stuntReady = new Dictionary<string, double>();

        private bool UseStunt(BotContext c, string key)
        {
            if (_stuntReady.TryGetValue(key, out double at) && c.Time < at) return false;
            ClientTable? table = c.World.Table("UniqueSkill");
            if (table == null) return false;
            for (int row = 0; row < table.Rows.Count; row++)
            {
                string k = Convert.ToString(table.Rows[row].Length > 0 ? table.Rows[row][0] : "", CultureInfo.InvariantCulture) ?? "";
                if (k != key) continue;
                _stuntReady[key] = c.Time + 15;
                c.Client.UseSkill(row);
                return true;
            }
            _stuntReady[key] = c.Time + 60;
            return false;
        }

        private static float Distance(BotContext c, Entity e) => c.See.DistanceTo(e);

        public override void Stop(BotContext c)
        {
            _target = 0;
            _flee = 0;
            c.Nav.Stop();
        }
    }
}
