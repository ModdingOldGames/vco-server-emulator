using System;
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

        public override double Score(BotContext c)
        {
            if (_inside != 0) return 0.6;
            if (!c.See.OnLand || c.Time - _lastVisit < Interval) return 0;
            return c.Atlas.LinksFrom(c.See.SceneId).Any(l => c.Atlas.KindOf(l.TargetScene) == SceneKind.Interior) ? 0.2 : 0;
        }

        public override void Start(BotContext c)
        {
            if (_inside != 0) return;
            AtlasLink? door = c.Atlas.LinksFrom(c.See.SceneId).Where(l => c.Atlas.KindOf(l.TargetScene) == SceneKind.Interior)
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
