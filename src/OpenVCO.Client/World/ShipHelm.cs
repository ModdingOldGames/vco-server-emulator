using System;

namespace OpenVCO.Client.World
{
    /// <summary>
    /// The drawn motion of a full-size ship (own, enemies, convoys): she follows the server's track (<see cref="ShipTrack"/>)
    /// as a ship does. Her bow has a rate of turn that builds up and dies away (the longer the hull, the slower she answers),
    /// her way likewise, and she sails along her bow. Guns, rams and collisions stay with the server's position; the drawn
    /// ship is steered back onto it and never further off than <see cref="MaxDeviation"/>.
    /// Computed in steps of 1/120 s whatever the picture rate and drawn between two of them, so 30 and 144 pictures a second
    /// show the same course.
    /// </summary>
    public sealed class ShipHelm
    {
        private struct State
        {
            public float X, Z, Yaw, Rate, Way, Heel, DriftX, DriftZ;
        }

        public const double StepSeconds = 1.0 / 120.0;
        /// <summary>Furthest the drawn ship may be from the server's (units).</summary>
        public const float MaxDeviation = 2.5f;
        /// <summary>The original's heel limit (0.15 rad) and its rates of building up and righting (0.1 / 0.2 rad/s), degrees.</summary>
        public const float HeelMax = 8.6f, HeelBuild = 5.7f, HeelRight = 11.5f;
        /// <summary>A pause longer than this (a loading hitch) is not sailed through step by step.</summary>
        private const double LongestCatchUp = 0.5;

        private State _last, _next;
        private double _time;
        private int _jumps = -1;
        private float _lag = 0.35f;

        public bool IsSet { get; private set; }

        public float X { get; private set; }
        public float Z { get; private set; }
        /// <summary>Degrees clockwise from +Z, not wrapped (it runs on past 360).</summary>
        public float Yaw { get; private set; }
        /// <summary>Degrees a second, + to starboard.</summary>
        public float Rate { get; private set; }
        public float Way { get; private set; }
        /// <summary>Degrees, + with the rate of turn: a starboard turn lists her to port.</summary>
        public float Heel { get; private set; }

        /// <summary>Seconds her rudder takes to bite: 0.25 for a boat of 8 m up to 0.6 for a hull of 40 m and more.</summary>
        public float RudderLag => _lag;

        public void SetLength(float metres) => _lag = 0.25f + 0.35f * Math.Min(1f, Math.Max(0f, (metres - 8f) / 32f));

        /// <summary>Puts her down on the track without sailing there.</summary>
        public void Snap(ShipTrack track, double now)
        {
            ShipSample at = track.Sample(now);
            _next = new State { X = at.X, Z = at.Z, Yaw = at.Heading, Rate = at.Rate, Way = at.AlongBow ? at.Speed : 0f };
            _last = _next;
            _time = now;
            _jumps = track.Jumps;
            IsSet = true;
            Show(1f);
        }

        /// <summary>Sails her on to now (the clock of <see cref="GameClient.Now"/>).</summary>
        public void Advance(ShipTrack track, double now)
        {
            if (!IsSet || _jumps != track.Jumps || now < _time - 1)
            {
                Snap(track, now);
                return;
            }
            if (now - _time > LongestCatchUp) _time = now - LongestCatchUp;
            while (_time < now)
            {
                _last = _next;
                _time += StepSeconds;
                Step(track.Sample(_time), track.TopRate, (float)StepSeconds);
            }
            Show(1f - (float)((_time - now) / StepSeconds));
        }

        private void Show(float share)
        {
            X = _last.X + (_next.X - _last.X) * share;
            Z = _last.Z + (_next.Z - _last.Z) * share;
            Yaw = _last.Yaw + (_next.Yaw - _last.Yaw) * share;
            Rate = _last.Rate + (_next.Rate - _last.Rate) * share;
            Way = _last.Way + (_next.Way - _last.Way) * share;
            Heel = _last.Heel + (_next.Heel - _last.Heel) * share;
        }

        private void Step(ShipSample at, float topRate, float dt)
        {
            float ex = at.X - _next.X, ez = at.Z - _next.Z;

            // the rudder: the server's rate of turn, corrected for the angle and the distance she is off
            float want = at.Heading;
            if (at.AlongBow && at.Speed > 0.5f)
            {
                (float sx, float sz) = ShipTrack.Direction(at.Heading + 90f);
                float across = ex * sx + ez * sz;
                float back = MathF.Atan2(0.5f * across, MathF.Max(2f, at.Speed)) * 180f / MathF.PI;
                want += Math.Min(10f, Math.Max(-10f, back));
            }
            float off = ShipTrack.Wrap(want - _next.Yaw);
            float limit = topRate * 1.25f;
            float rate = Math.Min(limit, Math.Max(-limit, at.Rate + off / (3f * _lag)));
            float bite = limit / (1.5f * _lag);
            _next.Rate += Math.Min(bite, Math.Max(-bite, (rate - _next.Rate) / _lag)) * dt;
            _next.Yaw += _next.Rate * dt;

            // her way: the server's, trimmed by how far she is ahead or astern
            (float fx, float fz) = ShipTrack.Direction(_next.Yaw);
            float along = ex * fx + ez * fz;
            float ordered = at.AlongBow ? at.Speed : at.VelocityX * fx + at.VelocityZ * fz;
            float way = ordered + along * 0.9f;
            if (ordered >= 0f) way = Math.Min(ordered * 1.4f + 1f, Math.Max(ordered > 0.5f ? ordered * 0.3f : 0f, way));
            _next.Way += Math.Min(8f, Math.Max(-8f, (way - _next.Way) / 0.3f)) * dt;
            // a leg at an angle to the bow (hauled alongside): the part across the bow
            float driftX = 0f, driftZ = 0f;
            if (!at.AlongBow)
            {
                driftX = at.VelocityX - fx * ordered;
                driftZ = at.VelocityZ - fz * ordered;
            }
            _next.DriftX += (driftX - _next.DriftX) * dt / 0.3f;
            _next.DriftZ += (driftZ - _next.DriftZ) * dt / 0.3f;
            _next.X += (fx * _next.Way + _next.DriftX) * dt;
            _next.Z += (fz * _next.Way + _next.DriftZ) * dt;

            // what steering does not bring back is drawn in gently beyond one unit, and held at MaxDeviation
            ex = at.X - _next.X;
            ez = at.Z - _next.Z;
            float distance = MathF.Sqrt(ex * ex + ez * ez);
            float free = at.Speed > 0.02f ? 1f : 0f;
            if (distance > free + 1e-4f)
            {
                float pull = (distance - free) * (1f - MathF.Exp(-dt * 1.6f));
                pull = Math.Max(pull, distance - MaxDeviation);
                _next.X += ex / distance * pull;
                _next.Z += ez / distance * pull;
            }

            float heel = HeelMax * Math.Min(1f, Math.Max(-1f, _next.Rate / MathF.Max(4f, topRate))) * Math.Min(1f, Math.Abs(_next.Way) / 3f);
            float change = (heel - _next.Heel) * 1.8f;
            float most = Math.Abs(heel) > Math.Abs(_next.Heel) ? HeelBuild : HeelRight;
            _next.Heel += Math.Min(most, Math.Max(-most, change)) * dt;
        }
    }

    /// <summary>The bow of a toy ship on the world map. There the server turns every ship at once (as BBO's: 3,600 tenths of
    /// a degree a second) and her position runs along the new course from the first moment; only the drawn bow comes round
    /// softly, in about half a second for a right angle.</summary>
    public sealed class ChartHelm
    {
        private const double StepSeconds = 1.0 / 120.0;
        private const float Stiffness = 9f, TopRate = 240f;
        private float _last, _next, _rate;
        private double _time;

        public float Yaw { get; private set; }

        public void Snap(float yaw, double now)
        {
            _last = _next = Yaw = yaw;
            _rate = 0f;
            _time = now;
        }

        public void Advance(float yaw, double now)
        {
            if (now - _time > 0.5 || now < _time - 1) _time = now - 0.5;
            while (_time < now)
            {
                _last = _next;
                _time += StepSeconds;
                float off = ShipTrack.Wrap(yaw - _next);
                _rate += (Stiffness * Stiffness * off - 2f * Stiffness * _rate) * (float)StepSeconds;
                _rate = Math.Min(TopRate, Math.Max(-TopRate, _rate));
                _next += _rate * (float)StepSeconds;
            }
            Yaw = _last + (_next - _last) * (1f - (float)((_time - now) / StepSeconds));
        }
    }
}
