using System;
using System.Collections.Generic;
using System.Linq;
using OpenVCO.Bots.Behaviours;
using OpenVCO.Bots.Knowledge;
using OpenVCO.Bots.Navigation;
using OpenVCO.Client;
using OpenVCO.Client.World;
using OpenVCO.Formats.Navigation;
using OpenVCO.Protocol;

namespace OpenVCO.Bots.Autopilot
{
    /// <summary>
    /// Land auto farm: fights the monsters around the spot where it started, one at a time, inside a level window around
    /// the character's fighting level; drinks potions by the supply rules, rests between fights, runs away when badly hurt,
    /// picks up loot. Ends (Failed with a reason) when knocked out, when the character leaves the scene, or at a set
    /// number of kills / minutes (Done).
    /// The 0.70 auto play's Killing Monsters page [RE: UILogic_Main 0.70 dlgAutoPlay 0x10110160, every 1.2 s]: "Active
    /// Attack" keeps hitting the current target and gives it up when its HP has not changed for 60 s, then takes the nearest
    /// selectable monster within 100 m (ActiveAttack, GiveUpSeconds; the radius and level window are OpenVCO's); "Passive
    /// Attack" is the game's counter-attack switch ("Switch Retort", land targets only: FightBack); the "Auto-Attack" tick
    /// under Active Attack is created but never read in 0.70 (AttackLock: OpenVCO keeps to one kind of monster).
    /// </summary>
    public sealed class FarmBehaviour : Behaviour, IResumable
    {
        private enum State { Seek, Fight, Rest, Flee, Return }

        /// <summary>Fighting skills: the character's fighting level is the highest of them.</summary>
        public static readonly string[] FightingSkills = { "SKILL_HAND", "SKILL_SWORD", "SKILL_FALCHION", "SKILL_AXE", "SKILL_SHOT" };

        private readonly FarmSettings _s;
        private readonly Func<IEnumerable<SupplyRule>> _rules;
        private readonly Supplies _supplies;
        private readonly Func<PickUpSettings> _pickUp;
        private readonly Looting _looting = new Looting();
        private int _lockModel;
        private string _lockName = "";
        private int _targetHp = -1;
        private double _hurtAt;
        private State _state;
        private int _target;
        private double _nextSwing, _nextStunt, _stateAt, _nextLoot, _lastAttackSent;
        private int _scene, _kills0, _knockOuts0;
        private readonly HashSet<int> _skipGoods = new HashSet<int>();
        private readonly Dictionary<int, double> _skipMonster = new Dictionary<int, double>();
        private int _fleeFrom;
        private double _startedAt;

        public FarmBehaviour(FarmSettings settings, Func<IEnumerable<SupplyRule>> rules, Supplies supplies, Func<PickUpSettings>? pickUp = null)
        {
            _s = settings;
            _rules = rules;
            _supplies = supplies;
            var fallback = new PickUpSettings();
            _pickUp = pickUp ?? (() => fallback);
        }

        /// <summary>The spoils filter of the farm's loot (taken / left counts).</summary>
        public Looting Looting => _looting;

        /// <summary>The kind of monster the Auto-Attack lock keeps to (model id, 0 = none yet) and its name.</summary>
        public int LockedModel => _lockModel;
        public string LockedName => _lockName;

        /// <summary>Auto-Attack lock: the host passes the monster selected when the farm starts (call before Start; 0 = none,
        /// then the first monster attacked sets the kind).</summary>
        public void LockTo(int model, string name = "")
        {
            _lockModel = model;
            _lockName = name ?? "";
            _lockGiven = true;
        }

        private bool _lockGiven;

        /// <summary>A farm that keeps to one kind says so: with other monsters in reach it looked as if it did not see them.</summary>
        private string WaitingFor => _s.AttackLock && _lockName.Length > 0 ? $"Waiting for more {_lockName} (keeps to one kind of monster)" : "Waiting for monsters";

        /// <summary>Seconds with nothing in reach after which the status names the way out.</summary>
        public const double HintSeconds = 60;

        /// <summary>After a while with nothing in reach the status says what the captain can do about it (not under the lock, which names its own reason).</summary>
        private string Waiting(BotContext c)
            => _idleSince >= 0 && c.Time - _idleSince >= HintSeconds && _lockName.Length == 0 && _s.Radius < 200f
                ? "Waiting for monsters. You can widen the farming radius in the autopilot window." : WaitingFor;

        /// <summary>Since when nothing was in reach; -1 = something is.</summary>
        private double _idleSince = -1, _nextFurther;

        public (float X, float Z) Anchor { get; private set; }
        public int Kills { get; private set; }
        public string Status { get; private set; } = "";
        public string EndReason { get; private set; } = "";
        public int Target => _target;

        public static int FightingLevel(BotContext c)
        {
            int best = 0;
            foreach (string key in FightingSkills) best = Math.Max(best, c.See.SkillLevel(key));
            return Math.Max(1, best);
        }

        public (int Min, int Max) LevelWindow(BotContext c)
        {
            int own = FightingLevel(c);
            return (_s.LevelsBelow < 0 ? 0 : Math.Max(0, own - _s.LevelsBelow), own + Math.Max(0, _s.LevelsAbove));
        }

        public override double Score(BotContext c) => 1;

        public override void Start(BotContext c)
        {
            Anchor = c.See.Position;
            _scene = c.See.SceneId;
            _kills0 = c.See.Kills;
            _knockOuts0 = c.See.KnockOuts;
            _startedAt = c.Time;
            _state = State.Seek;
            _target = 0;
            _skipGoods.Clear();
            _skipMonster.Clear();
            _homeward = false;
            _idleSince = -1;
            _nextFurther = 0;
            EndReason = "";
            if (!_s.AttackLock || !_lockGiven) { _lockModel = 0; _lockName = ""; }
            _lockGiven = false;
            _targetHp = -1;
            (int min, int max) = LevelWindow(c);
            c.Log($"farm: anchor ({Anchor.X:F0}, {Anchor.Z:F0}) radius {_s.Radius:F0}, monster levels {min}..{max}");
        }

        /// <summary>Back from a pause: the spot, the lock, the kill count and the time limit (less the pause) stay; a new
        /// target is chosen, and from another scene the farm first travels back to its spot.</summary>
        public void Resume(BotContext c, double pausedSeconds)
        {
            _startedAt += pausedSeconds;
            _target = 0;
            _targetHp = -1;
            _knockOuts0 = c.See.KnockOuts;   // a knock-out while the player had the wheel is not the farm's
            _homeward = c.See.SceneId != _scene || c.See.AtSea;
            _idleSince = -1;
            Set(c, State.Seek, _homeward || c.See.DistanceTo(Anchor.X, Anchor.Z) > Math.Max(6f, _s.Radius * 0.4f) ? "Returning to the farming spot" : WaitingFor);
            c.Log($"farm: resumed, anchor ({Anchor.X:F0}, {Anchor.Z:F0}) in {_scene}{(_homeward ? " (travelling back)" : "")}");
        }

        /// <summary>Resumed away from the farm's scene: travelling back to the spot first.</summary>
        private bool _homeward;

        private BehaviourResult End(BotContext c, string why, bool done)
        {
            EndReason = why;
            Status = why;
            c.Log("farm: " + why);
            StopAttack(c);
            c.Nav.Stop();
            return done ? BehaviourResult.Done : BehaviourResult.Failed;
        }

        private void StopAttack(BotContext c)
        {
            if (_target != 0) c.Client.Command("3DCS");
            _target = 0;
        }

        private void Set(BotContext c, State state, string status)
        {
            if (_state != state) _stateAt = c.Time;
            _state = state;
            Status = status;
        }

        public override BehaviourResult Tick(BotContext c)
        {
            Kills = c.See.Kills - _kills0;
            if (c.See.KnockOuts > _knockOuts0)
            {
                if (_s.StopOnKnockOut) return End(c, "Knocked out: auto farm stopped.", false);
                _knockOuts0 = c.See.KnockOuts;
            }
            if (_homeward)
            {
                if (c.See.SceneId == _scene && !c.See.AtSea) _homeward = false;
                else
                {
                    c.Nav.TravelTo(_scene, Anchor.X, Anchor.Z);
                    c.Nav.Update();
                    if (c.Nav.TravelStatus == NavStatus.Failed) return End(c, "Cannot find the way back to the farming spot.", false);
                    Status = "Returning to the farming spot";
                    return BehaviourResult.Running;
                }
            }
            if (c.See.AtSea) return End(c, "Auto farm works on land only.", false);
            if (c.See.SceneId != _scene) return End(c, "You left the farming area: auto farm stopped.", false);
            if (_s.StopAfterKills > 0 && Kills >= _s.StopAfterKills) return End(c, $"{Kills} monsters defeated: auto farm done.", true);
            if (_s.StopAfterMinutes > 0 && c.Time - _startedAt >= _s.StopAfterMinutes * 60.0) return End(c, $"{_s.StopAfterMinutes} minutes up: auto farm done.", true);

            if (_s.UsePotions) _supplies.Tick(c, _rules(), Supplies.Personal);
            int hp = Supplies.Percent(c, SupplyKind.Hp);
            Entity? attacker = c.See.Attacker;

            // run for it
            if (_state == State.Flee) return Flee(c, hp);
            if (_s.Flee && hp < _s.FleeBelow && (attacker != null || _target != 0)
                && (_s.FleeWithPotions || !_s.UsePotions || !Supplies.Have(c, _rules(), SupplyKind.Hp)))
            {
                _fleeFrom = attacker?.Id ?? _target;
                StopAttack(c);
                Set(c, State.Flee, $"HP {hp} %: running away");
                c.Log($"farm: fleeing at {hp} % HP");
                return Flee(c, hp);
            }

            // a monster swings at us: answer it
            if (attacker != null && _s.FightBack && _target != attacker.Id && !(_target != 0 && Alive(c.World.Find(_target)) && c.See.DistanceTo(c.World.Find(_target)!) < 3f))
            {
                Engage(c, attacker);
                Set(c, State.Fight, $"Fighting back: {attacker.Name}");
            }

            if (_target != 0)
            {
                Entity? t = c.World.Find(_target);
                if (!Alive(t))
                {
                    _target = 0;
                    Set(c, State.Seek, "");
                }
                else
                {
                    // the last kill's spoils can show a moment after the next target is chosen, and the way there can outlast the corpse
                    if (_s.Loot) _looting.Tick(c, _pickUp());
                    return Fight(c, t!);
                }
            }

            // between fights
            if (_state == State.Rest)
            {
                if (attacker != null || hp >= _s.RestUntil || c.Time - _stateAt > 120) Set(c, State.Seek, "");
                else { Status = $"Resting ({hp} % HP)"; return BehaviourResult.Running; }
            }
            if (_s.Rest && hp < _s.RestBelow && attacker == null)
            {
                c.Nav.Stop();
                Set(c, State.Rest, $"Resting ({hp} % HP)");
                return BehaviourResult.Running;
            }
            if (_s.Loot && Loot(c)) return BehaviourResult.Running;

            Entity? next = _s.ActiveAttack ? Pick(c) ?? Further(c) : null;
            if (next != null)
            {
                Engage(c, next);
                if (_s.AttackLock && _lockModel == 0)
                {
                    _lockModel = next.Model;
                    _lockName = next.Name;
                    c.Log($"farm: Auto-Attack keeps to {next.Name} (model {next.Model})");
                }
                Set(c, State.Fight, $"Attacking {next.Name} (level {next.Int("Level")})");
                return Fight(c, next);
            }
            if (!_s.ActiveAttack)
            {
                // Passive Attack only: stand at the spot and answer what attacks
                c.Nav.Update();
                Set(c, State.Seek, "Passive Attack: waiting for attackers");
                return BehaviourResult.Running;
            }
            // nothing to fight: back to the anchor and wait for respawns
            if (_idleSince < 0) _idleSince = c.Time;
            if (c.See.DistanceTo(Anchor.X, Anchor.Z) > Math.Max(6f, _s.Radius * 0.4f))
            {
                if (c.Nav.Update() != NavStatus.Moving) c.Nav.GoTo(Anchor.X, Anchor.Z, 3f);
                Set(c, State.Return, "Returning to the farming spot");
            }
            else
            {
                c.Nav.Update();
                Set(c, State.Seek, Waiting(c));
            }
            return BehaviourResult.Running;
        }

        private static bool Alive(Entity? e) => e != null && e.Visible && e.Int("Dead") == 0 && (e.Int("MaxHP") <= 0 || e.Int("HP", 1) > 0);

        /// <summary>The target's health as the client sees it (HP, else the RatioHP percentage 0.70 auto play watches).</summary>
        private static int Health(Entity t) => t.Properties.ContainsKey("HP") ? t.Int("HP") : t.Int("RatioHP", 100);

        private void Engage(BotContext c, Entity t)
        {
            _idleSince = -1;
            _target = t.Id;
            _lastAttackSent = 0;
            _targetHp = Health(t);
            _hurtAt = c.Time;
        }

        private BehaviourResult Fight(BotContext c, Entity t)
        {
            int health = Health(t);
            if (health != _targetHp)
            {
                _targetHp = health;
                _hurtAt = c.Time;
            }
            // 0.70: a target whose HP has not changed for 60 s is given up (out of reach, stuck behind a wall, ...)
            if (_s.GiveUpSeconds > 0 && c.Time - _hurtAt > _s.GiveUpSeconds && t.Id != (c.See.Attacker?.Id ?? 0))
            {
                c.Log($"farm: {t.Name} not hurt for {_s.GiveUpSeconds} s: given up");
                _skipMonster[t.Id] = c.Time + 120;
                StopAttack(c);
                Set(c, State.Seek, "");
                return BehaviourResult.Running;
            }
            if (Distance(t.PositionAt(GameClient.Now), Anchor) > _s.Radius * ChaseBy && t.Id != (c.See.Attacker?.Id ?? 0))
            {
                // chased too far from the spot
                _skipMonster[t.Id] = c.Time + 60;
                StopAttack(c);
                Set(c, State.Return, "Returning to the farming spot");
                c.Nav.GoTo(Anchor.X, Anchor.Z, 3f);
                return BehaviourResult.Running;
            }
            // one click starts the server's auto-attack: it walks into reach and keeps swinging. Only one of the two may steer: a step
            // of ours breaks its attack off, and captain and monster then keep stepping about in front of each other (UI-15). We walk
            // where it cannot: round a wall or a rock.
            bool near = c.See.DistanceTo(t) <= Fighting.ServerReachOf(c);
            if (near || Open(c, t))
            {
                if (c.Nav.Status == NavStatus.Moving) { c.Nav.Stop(); _lastAttackSent = 0; }
                if (c.Time - _lastAttackSent > 4)
                {
                    Gear.WearWeapon(c);
                    c.Client.Attack(t.Id);
                    _lastAttackSent = c.Time;
                }
                if (near) Fighting.Strike(c, t, ref _nextSwing);
            }
            else Fighting.Engage(c, t, ref _nextSwing);
            if (_s.UseStunts && c.Time >= _nextStunt && c.See.DistanceTo(t) < 4f)
            {
                _nextStunt = c.Time + 2;
                if (!CombatStunts.Heal(c)) CombatStunts.Strike(c);
            }
            Status = $"Fighting {t.Name} ({Supplies.Percent(c, SupplyKind.Hp)} % HP)";
            return BehaviourResult.Running;
        }

        /// <summary>Open ground between the captain and the monster: the server walks up to it in a straight line.</summary>
        private static bool Open(BotContext c, Entity t)
        {
            NavGrid? grid = c.Nav.Grid;
            if (grid == null) return true;
            (float x, float z) = c.See.Position;
            (float mx, float mz) = t.PositionAt(GameClient.Now);
            return grid.LineOfSight(x, z, mx, mz);
        }

        private BehaviourResult Flee(BotContext c, int hp)
        {
            Entity? from = _fleeFrom != 0 ? c.World.Find(_fleeFrom) : c.See.Attacker;
            bool safe = (from == null || !Alive(from) || c.See.DistanceTo(from) > 18f) && c.See.Attacker == null;
            if (safe && c.Time - _stateAt > 3)
            {
                c.Nav.Stop();
                Set(c, _s.Rest ? State.Rest : State.Seek, _s.Rest ? $"Resting ({hp} % HP)" : "");
                return BehaviourResult.Running;
            }
            if (c.Time - _stateAt > 25 && c.See.Attacker != null)
            {
                // cannot shake it off: fight on rather than be cut down from behind
                _target = c.See.Attacker.Id;
                _lastAttackSent = 0;
                Set(c, State.Fight, "Cornered: fighting on");
                return BehaviourResult.Running;
            }
            if (c.Nav.Update() != NavStatus.Moving)
            {
                (float x, float z) = c.See.Position;
                float ax = Anchor.X, az = Anchor.Z;
                if (from != null)
                {
                    (float fx, float fz) = from.PositionAt(GameClient.Now);
                    float dx = x - fx, dz = z - fz;
                    float len = Math.Max(0.1f, (float)Math.Sqrt(dx * dx + dz * dz));
                    ax = x + dx / len * 20f;
                    az = z + dz / len * 20f;
                }
                c.Nav.GoTo(ax, az, 2f);
            }
            Status = $"HP {hp} %: running away";
            return BehaviourResult.Running;
        }

        /// <summary>The spoils window of a kill (dlgCollect, item view 25): a player's kills wait there until taken.</summary>
        public const int SpoilsView = 25;

        /// <summary>An article a captain put on the ground (docs/ground-items.md): it may be meant for somebody, or be the
        /// player's own, so the autopilot leaves it to a click. The server names its owner, "" once anyone may take it.</summary>
        public static bool PutDownByCaptain(Entity e) => e.Properties.ContainsKey("StallPlayerName");

        private bool Loot(BotContext c)
        {
            if (c.Time < _nextLoot) return false;
            // the spoils of the last kills (non-bot accounts; playerbots get them straight into the bag), by the Pick Up filters
            if (_looting.Tick(c, _pickUp()))
            {
                _nextLoot = c.Time + 1.5;
                Status = "Taking the spoils";
                return true;
            }
            Entity? best = null;
            float bestD = float.MaxValue;
            foreach (Entity e in c.World.Entities.Values)
            {
                if (e.Kind != ObjectKind.Goods || !e.Visible || PutDownByCaptain(e) || _skipGoods.Contains(e.Id)) continue;
                (float x, float z) = e.PositionAt(GameClient.Now);
                // what a monster further out left lies beside the captain
                if (Distance((x, z), Anchor) > _s.Radius && !(_s.RadiusLeft && c.See.DistanceTo(x, z) < 8f)) continue;
                float d = c.See.DistanceTo(x, z);
                if (d < bestD) { bestD = d; best = e; }
            }
            if (best == null) return false;
            c.Client.Interact(best);
            _skipGoods.Add(best.Id);
            _nextLoot = c.Time + 1.5;
            Status = "Picking up loot";
            return true;
        }

        /// <summary>The next monster by the settings, null when none qualifies.</summary>
        public Entity? Pick(BotContext c) => Candidates(c, 0, _s.Radius).FirstOrDefault();

        /// <summary>How much further than its circle a farm with the radius left at the default looks once the circle is empty: less than the
        /// 1.6 times it chases a monster anyway.</summary>
        public const float FurtherBy = 1.5f;
        /// <summary>How much further than its circle it follows a monster before it lets go.</summary>
        public const float ChaseBy = 1.6f;
        /// <summary>Clearly too strong: this many times the health of the others of its level, or of the captain when there are none.</summary>
        public const float StrongerThanOthers = 2.5f, StrongerThanCaptain = 3f;

        /// <summary>
        /// The circle is empty: a monster just outside it, for a captain who left the radius at the default (the monsters of the dungeons
        /// stand singly, and an autopilot with nothing within 40 m stood idle beside them). Only where the whole way stays inside the
        /// chase limit and clear of every exit, and never one that is clearly too strong for him.
        /// </summary>
        private Entity? Further(BotContext c)
        {
            if (!_s.RadiusLeft || c.Time < _nextFurther) return null;
            _nextFurther = c.Time + 2;
            NavGrid? grid = c.Nav.Grid;
            if (grid == null) return null;
            (float x, float z) = c.See.Position;
            List<AtlasLink> exits = c.See.Atlas.LinksFrom(_scene).Where(l => l.Radius > 0f).ToList();
            List<Entity> seen = c.See.Monsters.Where(Alive).ToList();
            foreach (Entity m in Candidates(c, _s.Radius, _s.Radius * FurtherBy).Take(4))
            {
                if (TooStrong(m.Int("MaxHP"), seen.Where(o => o.Id != m.Id && o.Int("Level") == m.Int("Level")).Select(o => o.Int("MaxHP")), c.See.MaxHp)) continue;
                (float X, float Z) at = m.PositionAt(GameClient.Now);
                List<(float X, float Z)>? way = grid.FindPath(x, z, at.X, at.Z, 60000);
                if (way == null) continue;
                way.Insert(0, (x, z));
                way.Add(at);
                // the server walks up in a straight line where the ground is open, else we walk the way
                if (StaysNear(way, Anchor, _s.Radius * ChaseBy) && !exits.Any(l => Passes(way, l.X, l.Z, l.Radius + 1f) || Passes(new[] { (x, z), at }, l.X, l.Z, l.Radius + 1f))) return m;
            }
            return null;
        }

        /// <summary>Clearly too strong: more health than the captain and at least two and a half times that of the ordinary monsters of its level
        /// in sight (a boss or a leader); without any other of its level in sight, three times the captain's health.</summary>
        public static bool TooStrong(int health, IEnumerable<int> othersOfItsLevel, int ownMaxHp)
        {
            if (health <= ownMaxHp) return false;
            List<int> others = othersOfItsLevel.Where(h => h > 0).OrderBy(h => h).ToList();
            return others.Count == 0 ? health > StrongerThanCaptain * ownMaxHp : health >= StrongerThanOthers * others[(others.Count - 1) / 2];
        }

        /// <summary>Every point of the way within reach of the spot.</summary>
        public static bool StaysNear(IEnumerable<(float X, float Z)> way, (float X, float Z) spot, float reach) => way.All(p => Distance(p, spot) <= reach);

        /// <summary>The way comes within a distance of a point.</summary>
        public static bool Passes(IReadOnlyList<(float X, float Z)> way, float x, float z, float within)
        {
            for (int i = 0; i + 1 < way.Count; i++)
            {
                float dx = way[i + 1].X - way[i].X, dz = way[i + 1].Z - way[i].Z, length = dx * dx + dz * dz;
                float part = length <= 0f ? 0f : Math.Max(0f, Math.Min(1f, ((x - way[i].X) * dx + (z - way[i].Z) * dz) / length));
                if (Distance((way[i].X + part * dx, way[i].Z + part * dz), (x, z)) < within) return true;
            }
            return false;
        }

        /// <summary>The monsters that qualify by the settings between two distances from the spot, the first choice first.</summary>
        private IEnumerable<Entity> Candidates(BotContext c, float from, float to)
        {
            (int min, int max) = LevelWindow(c);
            var players = c.See.Players.Where(p => p.Id != c.Self.Id).Select(p => p.PositionAt(GameClient.Now)).ToList();
            var monsters = c.See.Monsters.Where(m => Alive(m) && (!m.IsCityGuard || m.Category == EntityCategory.Monster)).ToList(); // the people of a room's story are the player's own business
            var candidates = new List<Entity>();
            foreach (Entity m in monsters)
            {
                if (_skipMonster.TryGetValue(m.Id, out double until) && c.Time < until) continue;
                if (_s.AttackLock && _lockModel != 0 && m.Model != _lockModel) continue;
                int level = m.Int("Level");
                if (level > max || level < min) continue;
                (float mx, float mz) = m.PositionAt(GameClient.Now);
                float off = Distance((mx, mz), Anchor);
                if (off > to || from > 0 && off <= from) continue;
                if (_s.SkipTaken && players.Any(p => Distance(p, (mx, mz)) < 2.5f)) continue;
                if (_s.AvoidGroups && monsters.Count(o => o.Id != m.Id && Distance(o.PositionAt(GameClient.Now), (mx, mz)) < _s.GroupRadius) >= Math.Max(1, _s.GroupSize - 1)) continue;
                candidates.Add(m);
            }
            switch (_s.Priority)
            {
                case TargetPriority.LowestLevel: return candidates.OrderBy(m => m.Int("Level")).ThenBy(c.See.DistanceTo);
                case TargetPriority.HighestLevel: return candidates.OrderByDescending(m => m.Int("Level")).ThenBy(c.See.DistanceTo);
                case TargetPriority.Weakest: return candidates.OrderBy(m => m.Int("MaxHP") > 0 ? m.Int("HP") * 1.0 / m.Int("MaxHP") : 1.0).ThenBy(c.See.DistanceTo);
                default: return candidates.OrderBy(c.See.DistanceTo);
            }
        }

        private static float Distance((float X, float Z) a, (float X, float Z) b)
            => (float)Math.Sqrt((a.X - b.X) * (a.X - b.X) + (a.Z - b.Z) * (a.Z - b.Z));

        public override void Stop(BotContext c)
        {
            StopAttack(c);
            c.Nav.Stop();
        }
    }
}
