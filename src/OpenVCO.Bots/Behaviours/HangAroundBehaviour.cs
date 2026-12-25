using System;
using OpenVCO.Bots.Navigation;
using OpenVCO.Formats.Navigation;

namespace OpenVCO.Bots.Behaviours
{
    /// <summary>
    /// The population's "HangAround" errand (a town scene a player is in is kept at a minimum crowd): the bot arrives out of
    /// the player's sight, walks in to the anchor the population picked near the player, then stays around it: short
    /// strolls within <see cref="Radius"/> and pauses, like someone idling in town. Memory[<see cref="AnchorKey"/>] holds
    /// (scene, x, z); the behaviour only scores in that scene.
    /// </summary>
    public sealed class HangAroundBehaviour : Behaviour
    {
        public const string AnchorKey = "HangAround.Anchor";

        /// <summary>Memory key of a float stroll radius for this bot (a few metres: it stands about at a shop).</summary>
        public const string RadiusKey = "HangAround.Radius";

        private double _pauseUntil;
        private int _legs;
        private bool _walking;

        /// <summary>Stroll radius around the anchor (m).</summary>
        public float Radius { get; set; } = 18f;

        public override double Score(BotContext c)
            => c.See.OnLand && c.Memory.TryGetValue(AnchorKey, out object? value) && value is ValueTuple<int, float, float> anchor
               && anchor.Item1 == c.See.SceneId ? 0.6 : 0;

        public override void Start(BotContext c)
        {
            _legs = 0;
            _pauseUntil = 0;
            _walking = Next(c);
        }

        private bool Next(BotContext c)
        {
            if (!(c.Memory.TryGetValue(AnchorKey, out object? value) && value is ValueTuple<int, float, float> anchor)) return false;
            double angle = c.Random.NextDouble() * Math.PI * 2;
            float radius = c.Memory.TryGetValue(RadiusKey, out object? own) && own is float r && r > 0 ? r : Radius;
            double distance = radius * (0.2 + 0.8 * c.Random.NextDouble());
            float tx = anchor.Item2 + (float)(Math.Cos(angle) * distance), tz = anchor.Item3 + (float)(Math.Sin(angle) * distance);
            NavGrid? grid = c.Nav.Grid;
            (float X, float Z)? open = grid?.NearestWalkable(tx, tz, 8);
            if (open != null) (tx, tz) = (open.Value.X, open.Value.Z);
            if (OpenVCO.Formats.Scenes.Camps.Inside(c.See.SceneId, tx, tz)) return false; // not among other people's tents
            c.Nav.GoTo(tx, tz, 1.5f);
            return true;
        }

        public override BehaviourResult Tick(BotContext c)
        {
            if (c.Time < _pauseUntil) return BehaviourResult.Running;
            if (_walking)
            {
                NavStatus status = c.Nav.Update();
                if (status == NavStatus.Moving) return BehaviourResult.Running;
                _walking = false;
                _legs++;
                // stand a while where it got to (a stroll, a look around, a chat nearby)
                _pauseUntil = c.Time + 5 + c.Random.NextDouble() * 20;
                return BehaviourResult.Running;
            }
            if (_legs >= 4) return BehaviourResult.Done;
            _walking = Next(c);
            return _walking ? BehaviourResult.Running : BehaviourResult.Failed;
        }

        public override void Stop(BotContext c) => c.Nav.Stop();
    }
}
