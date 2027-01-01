using System;
using System.Collections.Generic;
using System.Linq;
using OpenVCO.Bots.Knowledge;
using OpenVCO.Bots.Navigation;
using OpenVCO.Formats.Navigation;
using OpenVCO.Client;
using OpenVCO.Client.World;

namespace OpenVCO.Bots.Behaviours
{
    internal static class Fighting
    {
        public const float Reach = 1.8f;

        /// <summary>Reach of a gun (the server lets a shot land from 12 and walks a player gunner to 10.5 of it: the bot keeps the
        /// same distance, a little inside the reach).</summary>
        public const float ShotReach = 10.5f;

        /// <summary>The bot's own reach: shooting distance with a gun in hand (ActionSet 5 pistol, 6 long gun), else melee.</summary>
        public static float ReachOf(BotContext c) => c.See.Self.Int("ActionSet") is 5 or 6 ? ShotReach : Reach;

        /// <summary>Memory key: id of the monster the grinder is fighting (Defend leaves that fight to it).</summary>
        public const string EngagedKey = "engaged-monster";

        public static int Engaged(BotContext c) => c.Memory.TryGetValue(EngagedKey, out object? id) && id is int value ? value : 0;

        /// <summary>Memory key: the monster the bot last struck or shot at, and when.</summary>
        private const string SwingKey = "last-swing";

        /// <summary>The monster the bot is striking or shooting at now (its last swing under three seconds ago), else 0.</summary>
        public static int Striking(BotContext c)
            => c.Memory.TryGetValue(SwingKey, out object? value) && value is ValueTuple<int, double> swing && c.Time - swing.Item2 < 3 ? swing.Item1 : 0;

        /// <summary>Highest monster level the bot dares to fight: grows with the total skill level; a trained fighter (weapon skill
        /// 30) dares at least what still pays him in full, 8 levels below his weapon (server SkillRules.LevelGap*).</summary>
        public static int MaxMonsterLevel(BotContext c)
        {
            int weapon = WeaponLevel(c);
            return Math.Max(c.See.TotalLevel / 6, weapon >= 30 ? weapon - 8 : 0);
        }

        private static int WeaponLevel(BotContext c)
            => Math.Max(Math.Max(c.See.SkillLevel("SKILL_SWORD"), c.See.SkillLevel("SKILL_FALCHION")), Math.Max(c.See.SkillLevel("SKILL_AXE"), c.See.SkillLevel("SKILL_SHOT")));

        /// <summary>Still pays half of its experience or more: 18 levels below the weapon (server SkillRules.LevelGap*).</summary>
        public static bool Pays(BotContext c, int level)
        {
            int weapon = WeaponLevel(c);
            return weapon < 30 || level >= weapon - 18;
        }

        public static bool Fightable(BotContext c, Entity monster)
            => monster.Visible && monster.Int("Level") <= MaxMonsterLevel(c) && monster.Int("HP", 1) > 0 && !IsCityGuard(monster) && c.Hunts(monster);

        /// <summary>The city guards at the suburb gates (server CityGuards, ids 890000 up): never prey, attacking one turns the
        /// name pink and they arrest.</summary>
        public static bool IsCityGuard(Entity monster) => monster.IsCityGuard;

        /// <summary>Who strikes this bot. A monster's blow counts for everybody hit within 8 m of it, so after its own fight a bot joined its
        /// neighbour's: one another bot goes for is left to that one while the bot is in good health.</summary>
        public static Entity? AttackerOf(BotContext c)
            => c.See.Attacker is { } attacker && !(c.KeepsApart && c.See.HpRatio > 0.5 && Striking(c) != attacker.Id && HuntBoard.Claimed(c.See.Name, c.See.SceneId, attacker.Id))
                ? attacker : null;

        /// <summary>Walk into reach and swing (the server paces swings by weapon; extra clicks are ignored); in reach the
        /// shared rotation adds special skills and potions (BotCombatSkills).</summary>
        public static void Engage(BotContext c, Entity monster, ref double nextSwing)
        {
            Gear.WearWeapon(c);   // a gathering tool in hand: take the weapon back
            FightPicture picture = BotCombatSkills.Pve(c, monster);
            BotCombatSkills.Sustain(c, fighting: true, pvp: picture.Pvp, tough: picture.Tough);
            float distance = c.See.DistanceTo(monster);
            (float mx, float mz) = monster.PositionAt(GameClient.Now);
            float reach = ReachOf(c);
            if (c.KeepsApart)
            {
                HuntBoard.Claim(c.See.Name, c.See.SceneId, monster.Id);
                if (TakesPlace(c, monster, mx, mz, reach, distance)) return;
            }
            if (distance > reach)
            {
                c.Nav.GoTo(mx, mz, reach * 0.8f);
                c.Nav.Update();
                return;
            }
            if (c.See.IsMoving) c.Client.Stop();
            Swing(c, monster, picture, ref nextSwing);
        }

        private sealed class Place
        {
            public int Target, Steps;
            public float X, Z, AtX, AtZ;
            public bool Chosen, Straight;
            public double StepUntil = double.NegativeInfinity, NextLook, PauseUntil;
            public int Pauses;
        }

        private const string PlaceKey = "fighting-place";

        /// <summary>
        /// Two who fight the same one stand at different sides of it: from six metres on the bot goes for an open place of its own round
        /// the target, and it steps aside (less and less often) when somebody stands in its place. True while it walks there.
        /// </summary>
        private static bool TakesPlace(BotContext c, Entity monster, float mx, float mz, float reach, float distance)
        {
            if (!(c.Memory.TryGetValue(PlaceKey, out object? value) && value is Place place && place.Target == monster.Id))
                c.Memory[PlaceKey] = place = new Place { Target = monster.Id };
            if (c.Time < place.StepUntil)
            {
                if (c.Nav.Update() == NavStatus.Moving && HuntBoard.Metres(mx - place.AtX, mz - place.AtZ) < 1f) return true;
                place.StepUntil = double.NegativeInfinity;
                return false;
            }
            float ring = reach * 0.8f;
            if (distance > reach)
            {
                // on the way with somebody in step: one of the two lets the other go ahead
                if (c.Time < place.PauseUntil) return true;
                if (place.Pauses < 3 && c.Time >= place.NextLook)
                {
                    place.NextLook = c.Time + 0.7;
                    if (c.See.IsMoving && Elbow.Crowded(c, walking: true))
                    {
                        place.Pauses++;
                        place.PauseUntil = c.Time + 0.6;
                        c.Nav.Stop();
                        return true;
                    }
                }
                if (place.Straight || distance > reach + 4.2f) { place.Chosen = false; return false; }
                if (!place.Chosen || HuntBoard.Metres(mx - place.AtX, mz - place.AtZ) > 1.5f)
                {
                    if (Elbow.Side(c, mx, mz, ring) is not { } side) return false;
                    (place.X, place.Z, place.AtX, place.AtZ, place.Chosen) = (side.X, side.Z, mx, mz, true);
                }
                // arrived there and the target has moved off a little: a new place from here
                if (c.See.DistanceTo(place.X, place.Z) < 0.4f) { place.Chosen = false; return false; }
                c.Nav.GoTo(place.X, place.Z, 0.3f);
                c.Nav.Update();
                if (c.Nav.Status == NavStatus.Moving) return true;
                place.Straight = true;   // no way to that side: up to the target as before
                return false;
            }
            if (c.Time < place.NextLook) return false;
            place.NextLook = c.Time + 0.7;
            if (!Elbow.Crowded(c) || Elbow.Side(c, mx, mz, ring) is not { } aside) return false;
            place.Steps++;
            place.NextLook = c.Time + Math.Min(12, 4 * place.Steps);
            place.StepUntil = c.Time + 2;
            (place.AtX, place.AtZ) = (mx, mz);
            c.Nav.GoTo(aside.X, aside.Z, 0.3f);
            c.Nav.Update();
            return true;
        }

        /// <summary>The server's own reach (rules.json Combat: 2.5 and 12 m), a hand's breadth less: from here it strikes without a step.</summary>
        public static float ServerReachOf(BotContext c) => c.See.Self.Int("ActionSet") is 5 or 6 ? 11.8f : 2.4f;

        /// <summary>Strikes from where the captain stands, with the special skills and potions of <see cref="Engage"/> and no step.</summary>
        public static void Strike(BotContext c, Entity monster, ref double nextSwing)
        {
            Gear.WearWeapon(c);
            FightPicture picture = BotCombatSkills.Pve(c, monster);
            BotCombatSkills.Sustain(c, fighting: true, pvp: picture.Pvp, tough: picture.Tough);
            Swing(c, monster, picture, ref nextSwing);
        }

        private static void Swing(BotContext c, Entity monster, FightPicture picture, ref double nextSwing)
        {
            if (c.Time >= nextSwing)
            {
                c.Client.Attack(monster.Id);
                c.Memory[SwingKey] = (monster.Id, c.Time);
                nextSwing = c.Time + 0.9;
                return; // the click selects the target on the server (SkillTarget) before a stunt follows
            }
            BotCombatSkills.Fight(c, picture);
        }
    }

    /// <summary>Hunts level-appropriate monsters in this scene, or travels to a known hunting ground of this port.</summary>
    public sealed class GrindBehaviour : Behaviour
    {
        private int _target;
        private double _nextSwing;
        private double _targetSince;
        private int _killsAtStart;
        private int _ground;
        private int _spotScene;
        private float _spotX, _spotZ;
        private double _spotUntil, _beginAt = -1, _gaveUpAt = double.NegativeInfinity;
        private double _waitUntil;
        private int _gaveUp;

        /// <summary>Kills per session before the brain reconsiders (rest, sell, repair).</summary>
        public int KillsPerSession { get; set; } = 4;

        public override double Score(BotContext c)
        {
            if (!c.See.OnLand || c.See.HpRatio < 0.5) return 0;
            if (c.See.Monsters.Any(m => Fighting.Fightable(c, m))) return 0.65;
            return HuntingGround(c) != 0 ? 0.45 : 0;
        }

        public override void Start(BotContext c)
        {
            _target = 0;
            _killsAtStart = c.See.Kills;
            _ground = 0;
            _waitUntil = 0;
        }

        /// <summary>A land scene of this port (reachable on foot) with fightable monsters, nearest first.</summary>
        private int HuntingGround(BotContext c)
        {
            int max = Fighting.MaxMonsterLevel(c);
            int port = WorldAtlas.PortOf(c.See.SceneId);
            return c.Atlas.Monsters
                .Where(m => m.Level <= max && WorldAtlas.PortOf(m.Scene) == port && m.Scene != c.See.SceneId && !WorldAtlas.IsSeaKind(c.Atlas.KindOf(m.Scene)))
                .GroupBy(m => m.Scene)
                .Select(g => (scene: g.Key, pays: g.Any(m => Fighting.Pays(c, m.Level)), route: c.Atlas.Route(c.See.SceneId, g.Key, allowSea: false)))
                .Where(x => x.route != null)
                .OrderBy(x => x.pays ? 0 : 1).ThenBy(x => x.route!.Count)
                .Select(x => x.scene).FirstOrDefault();
        }

        /// <summary>The next prey: one that still pays before one that does not; the nearest, or for a bot that keeps apart a free one near
        /// by, round its own spot of the area (<see cref="HuntBoard.Choose"/>).</summary>
        private Entity? Pick(BotContext c)
        {
            if (_spotScene != c.See.SceneId) _waitUntil = 0;
            if (!c.KeepsApart)
                return c.See.Monsters.Where(m => Fighting.Fightable(c, m)).OrderBy(m => Fighting.Pays(c, m.Int("Level")) ? 0 : 1).ThenBy(c.See.DistanceTo).FirstOrDefault();
            List<Entity> prey = c.See.Monsters.Where(m => Fighting.Fightable(c, m)).ToList();
            if (prey.Any(m => Fighting.Pays(c, m.Int("Level")))) prey.RemoveAll(m => !Fighting.Pays(c, m.Int("Level")));
            // one it could not get at within its time is left alone for a while
            if (c.Time - _gaveUpAt < 60 && prey.Count > 1) prey.RemoveAll(m => m.Id == _gaveUp);
            if (prey.Count == 0) { _waitUntil = 0; return null; }
            HashSet<int> claimed = HuntBoard.ClaimedIn(c.See.Name, c.See.SceneId);
            List<(float X, float Z)> players = c.See.Players.Where(p => !GreetingEtiquette.IsBot(p.Name)).Select(p => p.PositionAt(GameClient.Now)).ToList();
            var seen = prey.Select(m =>
            {
                (float x, float z) = m.PositionAt(GameClient.Now);
                bool taken = claimed.Contains(m.Id) || m.Int("RatioHP", 100) < 100 || m.Int("MaxHP") > 0 && m.Int("HP") < m.Int("MaxHP")
                    || players.Any(p => HuntBoard.Metres(p.X - x, p.Z - z) < 4f);
                return (Monster: m, X: x, Z: z, Distance: c.See.DistanceTo(x, z), Taken: taken);
            }).ToList();
            if (_spotScene != c.See.SceneId || c.Time >= _spotUntil)
            {
                // an own spot inside the area, for two and a half to five minutes: where a free one stands, away from the others' spots
                float near = seen.Min(s => s.Distance);
                var open = seen.Where(s => !s.Taken && s.Distance <= near + 35f).OrderBy(_ => c.Random.Next()).ToList();
                if (open.Count == 0) open = seen;
                var spot = open.FirstOrDefault(s => HuntBoard.SpotDistance(c.See.Name, c.See.SceneId, s.X, s.Z) >= HuntBoard.SpotSpacing);
                if (spot.Monster == null) spot = open.OrderByDescending(s => HuntBoard.SpotDistance(c.See.Name, c.See.SceneId, s.X, s.Z)).First();
                double stay = 150 + c.Random.NextDouble() * 150;
                (_spotScene, _spotX, _spotZ, _spotUntil) = (c.See.SceneId, spot.X, spot.Z, c.Time + stay);
                HuntBoard.TakeSpot(c.See.Name, c.See.SceneId, spot.X, spot.Z, stay);
                return spot.Monster;
            }
            // all near by are taken: it waits some seconds for one to come back before it joins in
            float nearest = seen.Min(s => s.Distance);
            if (!seen.Any(s => !s.Taken && s.Distance <= nearest + HuntBoard.FreeWay))
            {
                if (_waitUntil == 0) _waitUntil = c.Time + 5 + c.Random.NextDouble() * 5;
                if (c.Time < _waitUntil)
                {
                    if (c.Nav.Status == NavStatus.Moving) c.Nav.Stop();
                    return null;
                }
            }
            _waitUntil = 0;
            int i = HuntBoard.Choose(c.Random, seen.Select(s => (s.Distance, HuntBoard.Metres(s.X - _spotX, s.Z - _spotZ), s.Taken)).ToList());
            return i < 0 ? null : seen[i].Monster;
        }

        public override BehaviourResult Tick(BotContext c)
        {
            if (c.See.Kills - _killsAtStart >= KillsPerSession) return LeaveInstance(c);
            if (c.See.HpRatio < 0.35) return LeaveInstance(c);
            Entity? target = _target != 0 ? c.World.Find(_target) : null;
            if (target != null && (!target.Visible || target.Int("Dead") != 0)) target = null;
            if (target == null && _target != 0)
            {
                c.Log($"target {_target} is gone (kills {c.See.Kills})");
                _target = 0;
                if (c.KeepsApart)
                {
                    c.Memory.Remove(Fighting.EngagedKey);
                    HuntBoard.Release(c.See.Name);
                }
            }
            if (target == null)
            {
                Entity? attacker = Fighting.AttackerOf(c);
                if (attacker == null && c.KeepsApart)
                {
                    // just arrived in an area: not all set off at the same moment
                    if (_spotScene != c.See.SceneId && _beginAt < c.See.SceneEnteredAt) _beginAt = Math.Max(c.Time, c.See.SceneEnteredAt) + c.Random.NextDouble() * 4;
                    if (_spotScene != c.See.SceneId && c.Time < _beginAt) return BehaviourResult.Running;
                }
                target = attacker ?? Pick(c);
                if (target == null && _waitUntil > 0) return BehaviourResult.Running;
                if (target == null)
                {
                    if (_ground == 0) _ground = HuntingGround(c);
                    if (_ground == 0) return BehaviourResult.Failed;
                    c.Nav.TravelTo(_ground);
                    c.Nav.Update();
                    if (c.Nav.TravelStatus == NavStatus.Failed) return BehaviourResult.Failed;
                    if (c.Nav.TravelStatus == NavStatus.Arrived) _ground = 0;
                    return BehaviourResult.Running;
                }
                _target = target.Id;
                _targetSince = c.Time;
                c.Memory[Fighting.EngagedKey] = target.Id;
                if (c.KeepsApart) HuntBoard.Claim(c.See.Name, c.See.SceneId, target.Id);
                c.Stats.MonstersEngaged++;
            }
            if (c.Time - _targetSince > 45)
            {
                (_gaveUp, _gaveUpAt) = (_target, c.Time);
                _target = 0;
                return BehaviourResult.Running;
            }
            Fighting.Engage(c, target, ref _nextSwing);
            return BehaviourResult.Running;
        }

        /// <summary>
        /// A grinding session ends on an instance floor (solo runs are allowed, rc10): a bot that is not under attack takes the
        /// instance's Leave button (LeaveGroup) out to the portal instead of walking back through every floor; the server refuses
        /// it in combat and on the shared open-world floors there is nothing to leave, so the walk home stays the fallback.
        /// </summary>
        private static BehaviourResult LeaveInstance(BotContext c)
        {
            if (c.See.OnLand && !c.See.UnderAttack && c.Atlas.KindOf(c.See.SceneId) == SceneKind.Instance
                && (!c.Memory.TryGetValue(LeaveAskedKey, out object? asked) || asked is not double at || c.Time - at >= 30))
            {
                c.Memory[LeaveAskedKey] = c.Time;
                c.Log("grinding done on an instance floor: Leave");
                c.Client.Command("LeaveGroup");
            }
            return BehaviourResult.Done;
        }

        private const string LeaveAskedKey = "instance-leave-asked";

        public override void Stop(BotContext c)
        {
            c.Memory.Remove(Fighting.EngagedKey);
            if (c.KeepsApart) HuntBoard.Release(c.See.Name);
            c.Nav.Stop();
        }
    }

    /// <summary>Reacts to being attacked: fights back, or runs for it when badly hurt.</summary>
    public sealed class DefendBehaviour : Behaviour
    {
        private int _attacker;
        private double _nextSwing;
        private bool _fleeing;
        private double _fleeUntil;

        /// <summary>A monster lets go of a player farther away than this (Combat.MonsterReach 14 m, World.TickMonsters).</summary>
        private const float ShakeOff = 16f;

        public override double Score(BotContext c)
        {
            if (!c.See.OnLand || !c.See.UnderAttack) return 0;
            if (c.See.HpRatio < 0.25) return 1.0;
            Entity? attacker = Fighting.AttackerOf(c);
            return attacker == null || attacker.Id == Fighting.Engaged(c) ? 0 : 0.95;
        }

        public override void Start(BotContext c)
        {
            Entity? attacker = c.See.Attacker;
            _attacker = attacker?.Id ?? 0;
            _fleeing = c.See.HpRatio < 0.25;
            if (attacker != null) c.Log($"attacked by {attacker.Name}: {(_fleeing ? "fleeing" : "fighting back")}");
            // in a dungeon it lets go only after 30 s without catching up (FollowRules): run a little longer than that
            _fleeUntil = c.Time + 40;
            if (_fleeing && attacker != null) RunFrom(c, attacker);
        }

        private static void RunFrom(BotContext c, Entity attacker)
        {
            (float x, float z) = c.See.Position;
            (float ax, float az) = attacker.PositionAt(GameClient.Now);
            float dx = x - ax, dz = z - az;
            float length = Math.Max(0.1f, (float)Math.Sqrt(dx * dx + dz * dz));
            c.Nav.GoTo(x + dx / length * 18f, z + dz / length * 18f, 1.5f);
        }

        public override BehaviourResult Tick(BotContext c)
        {
            if (_fleeing)
            {
                NavStatus status = c.Nav.Update();
                if (status == NavStatus.Moving) return BehaviourResult.Running;
                // a monster chases at 3.5 m/s against the bot's 4 and lets go only past its reach (14 m): one 18 m dash left it
                // a few metres behind, still striking, and the rest after it was broken at once (BotProfessionChainTests, the
                // Bellwethers of 615/744). Keep running until it is shaken off, for up to 30 s.
                Entity? chaser = _attacker != 0 ? c.World.Find(_attacker) : null;
                if (chaser != null && chaser.Visible && chaser.Int("Dead") == 0 && c.See.DistanceTo(chaser) < ShakeOff && c.Time < _fleeUntil)
                {
                    RunFrom(c, chaser);
                    return BehaviourResult.Running;
                }
                return BehaviourResult.Done;
            }
            Entity? attacker = _attacker != 0 ? c.World.Find(_attacker) : null;
            if (attacker == null || !attacker.Visible || attacker.Int("Dead") != 0) return BehaviourResult.Done;
            if (c.See.HpRatio < 0.2) return BehaviourResult.Done;
            Fighting.Engage(c, attacker, ref _nextSwing);
            return BehaviourResult.Running;
        }

        public override void Stop(BotContext c) => c.Nav.Stop();
    }

    /// <summary>
    /// Holds its post and attacks the players named in the blackboard set <see cref="FoesKey"/> (the host fills it: colony
    /// siege defenders against the besieging guild's members) once one comes within <see cref="Reach"/>; gives up the chase
    /// at twice the reach. Weight "Guard" (0 for every built-in persona).
    /// </summary>
    public sealed class GuardBehaviour : Behaviour
    {
        public const string FoesKey = "guard.foes";

        private int _foe;
        private double _nextSwing;

        public float Reach { get; set; } = 15f;

        private Entity? Foe(BotContext c)
        {
            if (!c.Memory.TryGetValue(FoesKey, out object? value) || !(value is ICollection<string> foes) || foes.Count == 0) return null;
            return c.See.Players.Where(p => p.Visible && foes.Contains(p.Name) && c.See.DistanceTo(p) < Reach).OrderBy(c.See.DistanceTo).FirstOrDefault();
        }

        public override double Score(BotContext c)
        {
            if (!c.See.OnLand || c.See.HpRatio < 0.25) return 0;
            return _foe != 0 || Foe(c) != null ? 0.9 : 0;
        }

        public override void Start(BotContext c)
        {
            Entity? foe = Foe(c);
            _foe = foe?.Id ?? 0;
            if (foe != null) c.Log($"guards against {foe.Name}");
        }

        public override BehaviourResult Tick(BotContext c)
        {
            Entity? foe = _foe != 0 ? c.World.Find(_foe) : null;
            if (foe == null || !foe.Visible || c.See.DistanceTo(foe) > Reach * 2 || c.See.HpRatio < 0.2)
            {
                _foe = 0;
                return BehaviourResult.Done;
            }
            Fighting.Engage(c, foe, ref _nextSwing);
            return BehaviourResult.Running;
        }

        public override void Stop(BotContext c)
        {
            _foe = 0;
            c.Nav.Stop();
        }
    }

    /// <summary>
    /// Stands still to recover HP when hurt and safe (the server regenerates over time). A monster nearby is left behind first:
    /// the bot walks off to &lt;see cref="SafeDistance"/&gt; from every live monster within it (past the aggro radius and the chase),
    /// so an aggressive one does not break the rest (owner decision 2026-12-21).
    /// </summary>
    public sealed class RestBehaviour : Behaviour
    {
        private bool _resting;
        private bool _retreating;
        private double _since;

        /// <summary>Metres a resting bot keeps from live monsters (the server's aggro radius is 10 m).</summary>
        public float SafeDistance { get; set; } = 28f;

        public double StartBelow { get; set; } = 0.5;
        public double StopAbove { get; set; } = 0.95;

        /// <summary>Blackboard flag a behaviour sets to have the bot rest to full before a hard fight (QuestBehaviour: a boss).</summary>
        public const string BeforeFightKey = "rest.beforeFight";

        public override double Score(BotContext c)
        {
            if (c.See.AtSea || c.See.UnderAttack) return 0;
            if (_resting) return c.See.HpRatio < StopAbove ? 0.9 : 0;
            if (c.Memory.TryGetValue(BeforeFightKey, out object? flag) && flag is true)
            {
                if (c.See.HpRatio < 0.9) return 0.9;
                c.Memory.Remove(BeforeFightKey);
            }
            return c.See.HpRatio < StartBelow ? 0.9 : 0;
        }

        public override void Start(BotContext c)
        {
            _resting = true;
            _since = c.Time;
            c.Nav.Stop();
            _retreating = Retreat(c);
            c.Stats.Rests++;
            c.Log(_retreating ? $"leaving the monsters behind to rest at {c.See.Hp}/{c.See.MaxHp} HP" : $"resting at {c.See.Hp}/{c.See.MaxHp} HP");
        }

        /// <summary>Walks away from the live monsters within SafeDistance (their centre), on open ground; false when none is near.</summary>
        private bool Retreat(BotContext c)
        {
            if (!c.See.OnLand) return false;
            (float x, float z) = c.See.Position;
            var near = c.See.Monsters.Select(m => m.PositionAt(GameClient.Now))
                .Where(p => Math.Sqrt((p.Item1 - x) * (p.Item1 - x) + (p.Item2 - z) * (p.Item2 - z)) < SafeDistance).ToList();
            if (near.Count == 0) return false;
            float mx = near.Average(p => p.Item1), mz = near.Average(p => p.Item2);
            float dx = x - mx, dz = z - mz;
            float length = (float)Math.Sqrt(dx * dx + dz * dz);
            if (length < 0.1f) (dx, dz, length) = (1f, 0f, 1f);
            if (c.KeepsApart)
            {
                // not all to the same place: up to 30 degrees to either side
                double turn = (c.Random.NextDouble() - 0.5) * Math.PI / 3;
                (dx, dz) = ((float)(dx * Math.Cos(turn) - dz * Math.Sin(turn)), (float)(dx * Math.Sin(turn) + dz * Math.Cos(turn)));
            }
            float step = SafeDistance + 4f;
            float tx = mx + dx / length * step, tz = mz + dz / length * step;
            (float X, float Z)? open = c.Nav.Grid?.NearestWalkable(tx, tz, 8);
            if (open != null) (tx, tz) = (open.Value.X, open.Value.Z);
            c.Nav.GoTo(tx, tz, 1.5f);
            return true;
        }

        public override BehaviourResult Tick(BotContext c)
        {
            if (_retreating)
            {
                NavStatus status = c.Nav.Update();
                if (status == NavStatus.Moving && c.Time - _since < 30) return BehaviourResult.Running;
                _retreating = false;
                c.Nav.Stop();
                c.Log($"resting at {c.See.Hp}/{c.See.MaxHp} HP");
            }
            if (c.See.HpRatio >= StopAbove || c.Time - _since > 180) return BehaviourResult.Done;
            return BehaviourResult.Running;
        }

        public override void Stop(BotContext c)
        {
            _resting = false;
            _retreating = false;
        }
    }

    /// <summary>Strolls around near where it is (the fallback when nothing else is worth doing).</summary>
    public sealed class WanderBehaviour : Behaviour
    {
        private int _legs;

        public float Radius { get; set; } = 10f;
        public double Desire { get; set; } = 0.08;

        public override double Score(BotContext c) => c.See.OnLand ? Desire : 0;

        public override void Start(BotContext c)
        {
            _legs = 0;
            Next(c);
        }

        private void Next(BotContext c)
        {
            (float x, float z) = c.See.Position;
            double angle = c.Random.NextDouble() * Math.PI * 2;
            double distance = Radius * (0.3 + 0.7 * c.Random.NextDouble());
            float tx = x + (float)(Math.Cos(angle) * distance), tz = z + (float)(Math.Sin(angle) * distance);
            NavGrid? grid = c.Nav.Grid;
            (float X, float Z)? open = grid?.NearestWalkable(tx, tz, 6);
            if (open != null) (tx, tz) = (open.Value.X, open.Value.Z);
            c.Nav.GoTo(tx, tz, 1f);
            _legs++;
        }

        public override BehaviourResult Tick(BotContext c)
        {
            NavStatus status = c.Nav.Update();
            if (status == NavStatus.Moving) return BehaviourResult.Running;
            if (_legs >= 3) return BehaviourResult.Done;
            Next(c);
            return BehaviourResult.Running;
        }

        public override void Stop(BotContext c) => c.Nav.Stop();
    }

    /// <summary>Follows a player who asked for it (whisper "follow"), until told to stop or the player is lost.</summary>
    public sealed class FollowBehaviour : Behaviour
    {
        private double _lastSeen;
        private float _lastX, _lastZ;
        private int _lastScene;
        private AtlasLink? _chase;

        public override double Score(BotContext c) => c.Orders.Follow != null ? 1.0 : 0;

        public override void Start(BotContext c)
        {
            _lastSeen = c.Time;
            _chase = null;
        }

        /// <summary>The exit the leader most likely took: the scene link nearest to where he was last seen (within reach).</summary>
        private AtlasLink? ExitTaken(BotContext c)
            => c.Atlas.LinksFrom(_lastScene).Where(l => !l.Sail)
                .Select(l => (l, d: (float)Math.Sqrt((l.X - _lastX) * (l.X - _lastX) + (l.Z - _lastZ) * (l.Z - _lastZ))))
                .Where(x => x.d <= Math.Max(8f, x.l.Radius + 6f)).OrderBy(x => x.d).Select(x => x.l).FirstOrDefault();

        public override BehaviourResult Tick(BotContext c)
        {
            if (_chase != null && c.See.SceneId == _chase.TargetScene)
            {
                c.Stats.ScenesFollowed++;
                _chase = null;
                _lastSeen = c.Time;
                _lastScene = c.See.SceneId;
            }
            string? name = c.Orders.Follow;
            if (name == null) return BehaviourResult.Done;
            Entity? leader = c.See.FindPlayer(name);
            if (leader == null && _chase == null && _lastScene == c.See.SceneId && c.Time - _lastSeen < 10)
            {
                _chase = ExitTaken(c);
                if (_chase != null) c.Log($"{name} left through '{_chase.Name}': following to {c.Atlas.NameOf(_chase.TargetScene)}");
            }
            if (leader == null && _chase != null)
            {
                if (c.See.SceneId == _chase.TargetScene)
                {
                    c.Stats.ScenesFollowed++;
                    _chase = null;
                    _lastSeen = c.Time;
                    _lastScene = c.See.SceneId;
                    return BehaviourResult.Running;
                }
                c.Nav.TravelTo(_chase.TargetScene);
                c.Nav.Update();
                if (c.Nav.TravelStatus == NavStatus.Failed) _chase = null;
                return BehaviourResult.Running;
            }
            if (leader != null)
            {
                _chase = null;
                (_lastX, _lastZ) = leader.PositionAt(GameClient.Now);
                _lastScene = c.See.SceneId;
            }
            if (leader == null)
            {
                if (c.Time - _lastSeen > 15)
                {
                    c.Whisper(name, "I lost sight of you, so I stopped following.");
                    c.Orders.Follow = null;
                    return BehaviourResult.Done;
                }
                return BehaviourResult.Running;
            }
            _lastSeen = c.Time;
            if (c.See.DistanceTo(leader) > 3.5f)
            {
                (float lx, float lz) = leader.PositionAt(GameClient.Now);
                (float x, float z) = c.See.Position;
                float dx = x - lx, dz = z - lz;
                float length = Math.Max(0.1f, (float)Math.Sqrt(dx * dx + dz * dz));
                c.Nav.GoTo(lx + dx / length * 2f, lz + dz / length * 2f, 1f);
            }
            c.Nav.Update();
            Entity? attacker = c.See.Attacker;
            if (attacker != null && c.See.HpRatio > 0.3)
            {
                Gear.WearWeapon(c);
                c.Client.Attack(attacker.Id);
            }
            return BehaviourResult.Running;
        }

        public override void Stop(BotContext c) => c.Nav.Stop();
    }
}
