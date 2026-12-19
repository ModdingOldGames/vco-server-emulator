using System.Collections.Generic;
using System;
using System.Linq;
using OpenVCO.Client;
using OpenVCO.Client.World;
using OpenVCO.Bots.Knowledge;

namespace OpenVCO.Bots.Behaviours
{
    /// <summary>
    /// At sea, runs from NPC ships the bot cannot take: a ship far above its Sea Battle level close by, or any hostile ship
    /// when its own hull is low (encounter pirates, instance fleets that turned on it). Sails straight away from the threat
    /// until it is well clear; repairs are then the Pirate/Repair behaviours' business. Encounter ships give up once the
    /// quarry is far enough (server EscapeDistance). A bot with mines in its mine cell drops them across the chaser's path
    /// (BotCombatSkills.LayMine).
    /// </summary>
    public sealed class SeaEvadeBehaviour : Behaviour
    {
        private const float Danger = 160f;
        private const float Clear = 260f;
        private int _threat;
        private double _nextSteer;
        private double _since;
        private (float X, float Z) _lastSpot;
        private double _movedAt;
        /// <summary>Threats the bot could not get away from and that did not close in: left alone for a while (time they are
        /// ignored until), so a ship pinned in a corner of the chart by a boss that never attacks does not stand there for ever.</summary>
        private readonly Dictionary<int, double> _ignored = new Dictionary<int, double>();
        private const double StuckAfter = 30, IgnoreFor = 300;

        public override double Score(BotContext c)
        {
            if (!c.See.AtSea) return 0;
            if (_threat != 0) return 0.97;
            return Threat(c, Danger) != null ? 0.97 : 0;
        }

        /// <summary>The nearest NPC ship within range that is too strong for the bot now, or a navy ship (patrol, frigate) while
        /// the bot has notoriety: they hunt notorious captains (server SeaWorld.Traffic).</summary>
        private bool Ignored(BotContext c, int id) => _ignored.TryGetValue(id, out double until) && c.Time < until;

        private Entity? Threat(BotContext c, float within)
        {
            int level = Math.Max(1, c.See.SkillLevel("SKILL_SEABATTLE"));
            bool weak = c.See.ShipHullRatio < 0.45;
            bool wanted = c.Self.Int("Notoriety") > 0;
            return c.See.SeaNpcs
                .Where(s => s.Int("Dead") == 0 && c.See.DistanceTo(s) < within && !(Ignored(c, s.Id)))
                .Where(s => weak || s.Int("Level") > level + 15 || wanted && TrafficShips.RoleOf(s.Name) == TrafficShips.Role.Navy)
                .OrderBy(c.See.DistanceTo)
                .FirstOrDefault();
        }

        public override void Start(BotContext c)
        {
            Entity? threat = Threat(c, Danger);
            _threat = threat?.Id ?? 0;
            _nextSteer = 0;
            _since = _movedAt = c.Time;
            _lastSpot = c.See.Position;
            if (threat != null) c.Log($"running from {threat.Name} (level {threat.Int("Level")}), hull {c.See.ShipHullRatio:P0}");
        }

        public override BehaviourResult Tick(BotContext c)
        {
            if (!c.See.AtSea) return Finish();
            Entity? threat = _threat != 0 ? c.World.Find(_threat) : null;
            if (threat == null || !threat.Visible || threat.Int("Dead") != 0 || c.See.DistanceTo(threat) > Clear)
            {
                c.Log("clear of the threat");
                return Finish();
            }
            (float px, float pz) = c.See.Position;
            if (Math.Abs(px - _lastSpot.X) + Math.Abs(pz - _lastSpot.Z) > 5f)
            {
                _lastSpot = (px, pz);
                _movedAt = c.Time;
            }
            // pinned (the chart's edge, a coast) with the threat not closing in: leave it be and let the other work go on
            if (c.Time - _movedAt > StuckAfter && c.Time - c.See.LastAttackedAt > StuckAfter)
            {
                c.Log($"cannot get away from {threat.Name}, and it does not attack: carrying on");
                _ignored[threat.Id] = c.Time + IgnoreFor;
                return Finish();
            }
            if (c.Time >= _nextSteer)
            {
                _nextSteer = c.Time + 2;
                (float x, float z) = c.See.Position;
                (float tx, float tz) = threat.PositionAt(GameClient.Now);
                float dx = x - tx, dz = z - tz;
                float length = Math.Max(0.1f, (float)Math.Sqrt(dx * dx + dz * dz));
                c.Nav.GoTo(x + dx / length * 80f, z + dz / length * 80f, 4f);
            }
            c.Nav.Update();
            // Full Speed (sails below 60 %) and Combat repairing (hull below half) on the way out; a mine into the chaser's path
            BotCombatSkills.Sea(c, new SeaPicture { Retreating = true, Pursuer = threat });
            return BehaviourResult.Running;
        }

        private BehaviourResult Finish()
        {
            _threat = 0;
            return BehaviourResult.Done;
        }

        public override void Stop(BotContext c)
        {
            _threat = 0;
            c.Nav.Stop();
        }
    }
}
