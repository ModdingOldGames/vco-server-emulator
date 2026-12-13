using System;
using System.Collections.Generic;
using System.Linq;
using OpenVCO.Bots.Navigation;
using OpenVCO.Client;
using OpenVCO.Client.World;

namespace OpenVCO.Bots.Behaviours
{
    /// <summary>
    /// Shared PvP tactics of the arena and battleground behaviours (docs/bots.md "Arena and battleground bots"): which foe
    /// to hit (focus fire, peel, healers and captains first, weakened targets, no scrums), when to drink a potion, when to
    /// fall back and where to (towards the own side, away from the foes), and the gunner's spacing.
    /// </summary>
    public static class PvpTactics
    {
        /// <summary>Drink below this share of HP (a potion heals over a few seconds; the server cools each kind down).</summary>
        public const double PotionBelow = 0.55;
        /// <summary>Fall back below this share of HP when nothing heals right now.</summary>
        public const double RetreatBelow = 0.25;
        /// <summary>A gunner steps back when a foe comes this close (m).</summary>
        public const float KiteDistance = 3.5f;
        /// <summary>Roman Arena: two attackers or more and below this share of HP: get out of the scrum.</summary>
        public const double GangedBelow = 0.6;
        /// <summary>Score of the PvP behaviours: above party following (1.05) by more than the brain's hysteresis (0.15), so a
        /// bot in a party with its team mates fights the match instead of trailing its leader.</summary>
        public const double PvpScore = 1.3;

        private const string PotionAtKey = "pvp.potion-at";

        /// <summary>The RatioHP (0-100) another player shows everybody.</summary>
        public static int Ratio(Entity e) => e.Int("RatioHP", 100);

        /// <summary>Visible foes of the picture (land players, or ships at sea), alive.</summary>
        public static List<Entity> VisibleFoes(BotContext c, PvpPicture p)
        {
            IEnumerable<Entity> pool = p.Sea ? c.See.PlayerShips : c.See.Players;
            return pool.Where(e => e.Id != c.Self.Id && e.Int("Dead") == 0 && p.IsFoe(e.Name) && (p.Sea ? e.Int("RatioShipHP", 100) : Ratio(e)) > 0).ToList();
        }

        public static List<Entity> VisibleAllies(BotContext c, PvpPicture p)
        {
            IEnumerable<Entity> pool = p.Sea ? c.See.PlayerShips : c.See.Players;
            return pool.Where(e => e.Id != c.Self.Id && p.IsAlly(e.Name)).ToList();
        }

        /// <summary>
        /// Target value (lower = better): the foe's HP share, its distance, the side's focus and the threats to the own
        /// leader/healer first, enemy healers and captain next, whoever hits the bot; in the Roman Arena a foe in a scrum is
        /// worth less (going in there gets one ganged). The current target keeps a bonus so the bot does not flip-flop.
        /// </summary>
        public static double Value(BotContext c, PvpPicture p, Entity foe, int current)
        {
            double hp = (p.Sea ? foe.Int("RatioShipHP", 100) : Ratio(foe)) / 100.0;
            double value = hp + c.See.DistanceTo(foe) / (p.Mode == PvpMode.Roman ? 15.0 : p.Sea ? 120.0 : 30.0);
            bool Named(IEnumerable<string> names) => names.Any(n => string.Equals(n, foe.Name, StringComparison.OrdinalIgnoreCase));
            if (p.Focus != null && string.Equals(p.Focus, foe.Name, StringComparison.OrdinalIgnoreCase)) value -= 0.45;
            if (Named(p.Threats)) value -= 0.35;
            if (Named(p.FoeHealers)) value -= 0.25;
            if (p.FoeLeader != null && string.Equals(p.FoeLeader, foe.Name, StringComparison.OrdinalIgnoreCase)) value -= 0.15;
            if (Named(p.Attackers)) value -= 0.15;
            if (p.Mode == PvpMode.Roman)
            {
                (float fx, float fz) = foe.PositionAt(GameClient.Now);
                int crowd = c.See.Players.Count(o => o.Id != foe.Id && o.Id != c.Self.Id && Distance(o, fx, fz) < 5f);
                value += 0.2 * crowd;
            }
            if (foe.Id == current) value -= 0.2;
            return value;
        }

        public static Entity? Choose(BotContext c, PvpPicture p, int current)
            => VisibleFoes(c, p).OrderBy(f => Value(c, p, f, current)).FirstOrDefault();

        public static float Distance(Entity e, float x, float z)
        {
            (float ex, float ez) = e.PositionAt(GameClient.Now);
            return (float)Math.Sqrt((ex - x) * (ex - x) + (ez - z) * (ez - z));
        }

        /// <summary>Drinks the best potion the bag holds (host's list of HP items), at most every 4 s; true when one was used.</summary>
        public static bool DrinkPotion(BotContext c, double below = PotionBelow)
        {
            if (c.See.HpRatio >= below) return false;
            if (c.Memory.TryGetValue(PotionAtKey, out object? at) && at is double last && c.Time - last < 4) return false;
            IReadOnlyList<string> heals = Pvp.Intel(c)?.HealItems ?? Array.Empty<string>();
            foreach (string key in heals)
            {
                var slot = c.See.Bag.FirstOrDefault(s => string.Equals(s.Name, key, StringComparison.OrdinalIgnoreCase) && s.Amount > 0);
                if (slot == null) continue;
                c.Client.UseItem(slot.View, slot.Index);
                c.Memory[PotionAtKey] = c.Time;
                c.Stats.PotionsUsed++;
                c.Log($"pvp: potion {slot.Name} at {c.See.HpRatio:P0}");
                return true;
            }
            c.Memory[PotionAtKey] = c.Time; // nothing to drink: look again in a while
            return false;
        }

        /// <summary>Uses a repair item on the hull below <paramref name="below"/> (host's list), at most every 5 s.</summary>
        public static bool Repair(BotContext c, double below)
        {
            if (c.See.ShipHullRatio >= below) return false;
            if (c.Memory.TryGetValue(PotionAtKey, out object? at) && at is double last && c.Time - last < 5) return false;
            c.Memory[PotionAtKey] = c.Time;
            IReadOnlyList<string> kits = Pvp.Intel(c)?.RepairItems ?? Array.Empty<string>();
            foreach (string key in kits)
            {
                var slot = c.See.Bag.FirstOrDefault(s => string.Equals(s.Name, key, StringComparison.OrdinalIgnoreCase) && s.Amount > 0);
                if (slot == null) continue;
                c.Client.UseItem(slot.View, slot.Index);
                c.Stats.PotionsUsed++;
                c.Log($"pvp: hull repair {slot.Name} at {c.See.ShipHullRatio:P0}");
                return true;
            }
            return false;
        }

        /// <summary>Where to fall back to: towards the own side when it has fighters near, else straight away from the foes.</summary>
        public static (float X, float Z) FallBack(BotContext c, PvpPicture p, float distance)
        {
            (float x, float z) = c.See.Position;
            List<Entity> foes = VisibleFoes(c, p).Where(f => c.See.DistanceTo(f) < 20f).ToList();
            List<Entity> allies = VisibleAllies(c, p).Where(a => c.See.DistanceTo(a) < 40f).ToList();
            float ax = 0, az = 0;
            if (foes.Count > 0)
            {
                (float fx, float fz) = Centroid(foes);
                ax = x - fx;
                az = z - fz;
            }
            if (allies.Count > 0)
            {
                (float tx, float tz) = Centroid(allies);
                ax += (tx - x) * 0.7f;
                az += (tz - z) * 0.7f;
            }
            if (ax * ax + az * az < 0.01f)
            {
                double angle = c.Random.NextDouble() * Math.PI * 2;
                ax = (float)Math.Cos(angle);
                az = (float)Math.Sin(angle);
            }
            float length = (float)Math.Sqrt(ax * ax + az * az);
            return (x + ax / length * distance, z + az / length * distance);
        }

        public static (float X, float Z) Centroid(IReadOnlyCollection<Entity> entities)
        {
            float sx = 0, sz = 0;
            foreach (Entity e in entities)
            {
                (float ex, float ez) = e.PositionAt(GameClient.Now);
                sx += ex;
                sz += ez;
            }
            return (sx / Math.Max(1, entities.Count), sz / Math.Max(1, entities.Count));
        }
    }

    /// <summary>
    /// The preparation of an arena round (Honor Arena: 60 s in which nobody can hurt anybody) and the wait before a siege
    /// begins: stand still, top up HP with a potion, face the other side. Beats party following so team bots stay put.
    /// </summary>
    public sealed class ArenaPrepBehaviour : Behaviour
    {
        private const double PvpScore = PvpTactics.PvpScore;

        public override double Score(BotContext c)
        {
            PvpPicture? p = Pvp.Picture(c);
            if (p == null || p.Fighting || p.Mode == PvpMode.None) return 0;
            return p.Sea ? (c.See.AtSea ? PvpScore : 0) : (c.See.OnLand ? PvpScore : 0);
        }

        public override void Start(BotContext c)
        {
            c.Nav.Stop();
            if (c.See.IsMoving && !c.See.AtSea) c.Client.Stop();
            c.Log($"pvp: preparing ({Pvp.Picture(c)})");
        }

        public override BehaviourResult Tick(BotContext c)
        {
            PvpPicture? p = Pvp.Picture(c);
            if (p == null || p.Fighting) return BehaviourResult.Done;
            if (!p.Sea) PvpTactics.DrinkPotion(c, 0.9);
            else PvpTactics.Repair(c, 0.9);
            // A siege bot that has not reached the colony's heart yet walks there during the wait.
            if (p.Siege && p.HasObjective && c.See.DistanceTo(p.ObjectiveX, p.ObjectiveZ) > p.ObjectiveRadius)
            {
                c.Nav.GoTo(p.ObjectiveX, p.ObjectiveZ, p.ObjectiveRadius * 0.6f);
                c.Nav.Update();
            }
            return BehaviourResult.Running;
        }

        public override void Stop(BotContext c) => c.Nav.Stop();
    }

    /// <summary>
    /// Fights a land PvP activity by its objective (docs/bots.md "Arena and battleground bots"):
    /// 1v1 - stays on the one opponent, drinks below half HP, falls back to drink when low, a gunner keeps its distance;
    /// team match - focus fire on the side's shared target (the side's real player's target, else the weakest foe), peels foes
    /// off the own leader and healer, goes for enemy healers and the captain, regroups with the side when cut off;
    /// Roman Arena - picks weakened foes near it for the knock-out, avoids scrums and gets out when two or more hit it;
    /// colony siege - besiegers march to the colony's heart and take on the defenders there, defenders hold the heart and do
    /// not chase far from it. Strike stunts and potions whenever they are ready.
    /// Without host intel (console playerbots) the picture comes from the match notices (old 1v1 / team behaviour).
    /// </summary>
    public sealed class ArenaFightBehaviour : Behaviour
    {
        public const int LandArena = 1602401;

        private int _target;
        private double _nextClick;
        private double _retreatUntil;
        private double _nextRetreat;
        private double _kiteUntil;
        private double _since;
        private string _phase = "";

        public override double Score(BotContext c)
        {
            if (!c.See.OnLand) return 0;
            PvpPicture? p = Pvp.Picture(c);
            if (p == null || !p.Land || !p.Fighting) return 0;
            // a siege or the Roman Arena is fought whether a foe is in sight or not (march to the heart / look for prey)
            if (p.Siege || p.Mode == PvpMode.Roman) return PvpTactics.PvpScore;
            return PvpTactics.VisibleFoes(c, p).Count > 0 ? PvpTactics.PvpScore : 0;
        }

        public override void Start(BotContext c)
        {
            _since = c.Time;
            _nextClick = 0;
            _target = 0;
            _phase = "";
            PvpPicture? p = Pvp.Picture(c);
            c.Log($"pvp: {p}");
        }

        private void Phase(BotContext c, string phase)
        {
            if (_phase == phase) return;
            _phase = phase;
            c.Stats.Behaviour = "ArenaFight:" + phase;
        }

        public override BehaviourResult Tick(BotContext c)
        {
            PvpPicture? p = Pvp.Picture(c);
            if (p == null || !p.Land || !p.Fighting || !c.See.OnLand || c.Time - _since > 1800) return BehaviourResult.Done;

            // 1. survive: a potion first, then fall back for a few seconds while it works (not a defender off its post).
            PvpTactics.DrinkPotion(c);
            BotCombatSkills.Sustain(c, fighting: true, pvp: true, hpPotions: false); // SP potions (HP: DrinkPotion above)
            bool ganged = p.Mode == PvpMode.Roman && p.Attackers.Count >= 2 && c.See.HpRatio < PvpTactics.GangedBelow;
            bool low = c.See.HpRatio < PvpTactics.RetreatBelow;
            if ((low || ganged) && c.Time >= _nextRetreat && p.Mode != PvpMode.Solo)
            {
                Entity? finishing = _target != 0 ? c.World.Find(_target) : null;
                if (!(finishing != null && PvpTactics.Ratio(finishing) < 15 && c.See.DistanceTo(finishing) < 4f))
                {
                    _retreatUntil = c.Time + (ganged ? 4 : 6);
                    _nextRetreat = c.Time + 20;
                    (float rx, float rz) = PvpTactics.FallBack(c, p, ganged ? 14f : 10f);
                    c.Nav.GoTo(rx, rz, 1.5f);
                    c.Stats.Retreats++;
                    c.Log($"pvp: falling back ({(ganged ? $"{p.Attackers.Count} on me" : "low HP")}, {c.See.HpRatio:P0})");
                }
            }
            if (c.Time < _retreatUntil)
            {
                Phase(c, "retreat");
                c.Nav.Update();
                return BehaviourResult.Running;
            }
            // 1v1 at low HP: no potion left to buy time with - a gunner opens the range, a melee fighter keeps hitting.

            // 2. the target
            Entity? current = _target != 0 ? c.World.Find(_target) : null;
            Entity? best = PvpTactics.Choose(c, p, _target);
            if (best != null && (current == null || best.Id != current.Id))
            {
                _target = best.Id;
                _nextClick = 0;
                c.Log($"pvp: target {best.Name} ({PvpTactics.Ratio(best)} % HP{(best.Name == p.Focus ? ", side focus" : "")})");
            }
            Entity? target = best;

            // 3. objectives without a target in sight
            if (target == null)
            {
                if (p.Siege && p.HasObjective)
                {
                    Phase(c, p.Mode == PvpMode.SiegeAttack ? "march" : "hold");
                    if (c.See.DistanceTo(p.ObjectiveX, p.ObjectiveZ) > p.ObjectiveRadius * 0.5f)
                    {
                        c.Nav.GoTo(p.ObjectiveX, p.ObjectiveZ, p.ObjectiveRadius * 0.4f);
                        c.Nav.Update();
                    }
                    return BehaviourResult.Running;
                }
                if (p.Mode == PvpMode.Roman)
                {
                    // look for prey: walk towards the other fighters' middle
                    Phase(c, "prowl");
                    List<Entity> others = c.See.Players.Where(o => o.Id != c.Self.Id).ToList();
                    if (others.Count > 0 && c.Nav.Update() != NavStatus.Moving)
                    {
                        (float ox, float oz) = PvpTactics.Centroid(others);
                        c.Nav.GoTo(ox, oz, 4f);
                    }
                    return BehaviourResult.Running;
                }
                return BehaviourResult.Done;
            }

            // 4. a defender does not chase far from the heart; a team bot cut off from its side regroups first
            if (p.Mode == PvpMode.SiegeDefend && p.HasObjective)
            {
                (float tx, float tz) = target.PositionAt(GameClient.Now);
                float fromHeart = (float)Math.Sqrt((tx - p.ObjectiveX) * (tx - p.ObjectiveX) + (tz - p.ObjectiveZ) * (tz - p.ObjectiveZ));
                if (fromHeart > p.ObjectiveRadius + 12f)
                {
                    Phase(c, "hold");
                    if (c.See.DistanceTo(p.ObjectiveX, p.ObjectiveZ) > p.ObjectiveRadius * 0.5f)
                    {
                        c.Nav.GoTo(p.ObjectiveX, p.ObjectiveZ, p.ObjectiveRadius * 0.4f);
                        c.Nav.Update();
                    }
                    return BehaviourResult.Running;
                }
            }

            // 5. engage: one click starts the server's auto-attack (it walks up and swings at the weapon's pace)
            float distance = c.See.DistanceTo(target);
            bool gun = Fighting.ReachOf(c) > Fighting.Reach;
            Gear.WearWeapon(c);
            if (gun && distance < PvpTactics.KiteDistance && c.Time >= _kiteUntil + 3)
            {
                // a gunner caught in melee steps back to its shooting distance
                (float x, float z) = c.See.Position;
                (float tx, float tz) = target.PositionAt(GameClient.Now);
                float dx = x - tx, dz = z - tz, length = Math.Max(0.1f, (float)Math.Sqrt(dx * dx + dz * dz));
                c.Nav.GoTo(x + dx / length * 6f, z + dz / length * 6f, 1f);
                _kiteUntil = c.Time + 1.5;
                _nextClick = _kiteUntil;
                c.Stats.Kites++;
                Phase(c, "kite");
            }
            if (c.Time < _kiteUntil)
            {
                c.Nav.Update();
                return BehaviourResult.Running;
            }
            Phase(c, p.Mode == PvpMode.Roman ? "hunt" : p.Siege ? (p.Mode == PvpMode.SiegeAttack ? "assault" : "defend") : "fight");
            if (c.Time >= _nextClick)
            {
                c.Client.Interact(target.Id);
                _nextClick = c.Time + 2.0;
                c.Stats.PvpSwings++;
            }
            // the shared PvP rotation (BotCombatSkills): burst on a low foe, Hammer on a healer, stances, the termination
            if (distance <= Fighting.ReachOf(c) + 1.5f)
                CombatStunts.Strike(c, target, pvp: true, heals: p.FoeHealers.Any(h => string.Equals(h, target.Name, StringComparison.OrdinalIgnoreCase)),
                    kiting: c.Time < _kiteUntil);
            return BehaviourResult.Running;
        }

        public override void Stop(BotContext c) => c.Nav.Stop();
    }

    /// <summary>
    /// Sea Battle Arena (1v1 and team): picks the side's focus ship, else the most damaged foe; keeps its guns' range (it learns
    /// the range from "out of range" notices), sails across the foe's bow to bring a battery abeam and fires; rams with the
    /// Ramming stunt when its hull is the stronger and the foe is close, boards with Grappling when the foe is crippled;
    /// repairs below half hull and opens the range when the hull is low and the foe's is not.
    /// </summary>
    public sealed class ArenaSeaBehaviour : Behaviour
    {
        private int _target;
        private double _nextShot;
        private double _nextSteer;
        private int _aimedAt;
        private double _openUntil;
        private double _noticeSeen;
        private float _range = 45f;
        private int _circle = 1;

        public override double Score(BotContext c)
        {
            if (!c.See.AtSea) return 0;
            PvpPicture? p = Pvp.Picture(c);
            return p != null && p.Sea && p.Fighting && PvpTactics.VisibleFoes(c, p).Count > 0 ? PvpTactics.PvpScore : 0;
        }

        public override void Start(BotContext c)
        {
            _target = 0;
            c.Log($"pvp at sea: {Pvp.Picture(c)}");
        }

        private static int StuntRow(BotContext c, string key)
        {
            ClientTable? table = c.World.Table("UniqueSkill");
            if (table == null) return -1;
            for (int row = 0; row < table.Rows.Count; row++)
                if (table.Rows[row].Length > 0 && string.Equals(Convert.ToString(table.Rows[row][0], System.Globalization.CultureInfo.InvariantCulture), key, StringComparison.Ordinal)) return row;
            return -1;
        }

        public override BehaviourResult Tick(BotContext c)
        {
            PvpPicture? p = Pvp.Picture(c);
            if (p == null || !p.Sea || !p.Fighting || !c.See.AtSea) return BehaviourResult.Done;
            Entity? target = PvpTactics.Choose(c, p, _target);
            if (target == null) return BehaviourResult.Done;
            if (target.Id != _target)
            {
                _target = target.Id;
                c.Log($"pvp at sea: target {target.Name} (hull {target.Int("RatioShipHP", 100)} %)");
            }
            if (c.See.LastSeaNoticeAt > _noticeSeen)
            {
                _noticeSeen = c.See.LastSeaNoticeAt;
                if (c.See.LastSeaNotice.Contains("out of range")) _range = Math.Max(12f, _range * 0.8f);
                if (c.See.LastSeaNotice.Contains("firing arc")) _nextSteer = 0;
            }
            PvpTactics.Repair(c, 0.5);
            double own = c.See.ShipHullRatio, theirs = target.Int("RatioShipHP", 100) / 100.0;
            float distance = c.See.DistanceTo(target);
            (float x0, float z0) = c.See.Position;
            (float tx, float tz) = target.PositionAt(GameClient.Now);
            float dx = tx - x0, dz = tz - z0, length = Math.Max(0.1f, (float)Math.Sqrt(dx * dx + dz * dz));

            // low hull against a sounder foe: open the range for a while (the guns still fire when the foe comes abeam)
            if (own < 0.3 && theirs > own + 0.1 && c.Time >= _openUntil + 15)
            {
                _openUntil = c.Time + 8;
                c.Stats.Retreats++;
                c.Log($"pvp at sea: hull {own:P0}, opening the range");
            }
            bool ram = StuntRow(c, "US_BUMP") >= 0 && own > theirs + 0.15 && distance < 30f;
            if (c.Time >= _nextSteer)
            {
                _nextSteer = c.Time + 2.0;
                if (c.Time < _openUntil) c.Nav.GoTo(x0 - dx / length * 60f, z0 - dz / length * 60f, 4f);
                else if (ram) c.Nav.GoTo(tx, tz, 2f);
                else if (distance > _range * 0.8f) c.Nav.GoTo(tx - dx / length * _range * 0.55f, tz - dz / length * _range * 0.55f, 3f);
                else c.Nav.GoTo(x0 + -dz / length * _circle * 30f, z0 + dx / length * _circle * 30f, 3f);
            }
            c.Nav.Update();
            // the shared sea skills (BotCombatSkills): ram, board a crippled foe, Combat repairing, Full Speed when opening the
            // range, Alert, the cannonball for the foe
            BotCombatSkills.Sea(c, new SeaPicture
            {
                Target = target, Pvp = true, Range = _range, Aimed = _aimedAt == target.Id, Retreating = c.Time < _openUntil,
                Boarding = theirs < 0.4, TargetFleeing = distance > _range && theirs < own,
            });
            if (distance <= _range && c.Time >= _nextShot && Abeam(c, dx, dz))
            {
                c.Client.Interact(target);
                _aimedAt = target.Id;
                c.Stats.Broadsides++;
                _nextShot = c.Time + 1.2;
            }
            else if (distance <= _range && c.Time >= _nextShot + 8)
            {
                _circle = -_circle;
                _nextShot = c.Time;
            }
            return BehaviourResult.Running;
        }

        private static bool Abeam(BotContext c, float dx, float dz)
        {
            Entity self = c.Self;
            float hx = self.DestX - self.X, hz = self.DestZ - self.Z;
            if (hx * hx + hz * hz < 0.01f) return true;
            double heading = Math.Atan2(hx, hz) * 180 / Math.PI;
            double bearing = Math.Atan2(dx, dz) * 180 / Math.PI;
            double relative = ((bearing - heading) % 360 + 540) % 360 - 180;
            return Math.Abs(Math.Abs(relative) - 90) < 40;
        }

        public override void Stop(BotContext c) => c.Nav.Stop();
    }
}
