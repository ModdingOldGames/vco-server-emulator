using System;
using System.Collections.Generic;

namespace OpenVCO.Client.World
{
    /// <summary>Where the server's ship is at a moment of her track (units, degrees clockwise from +Z, degrees and units a second).</summary>
    public struct ShipSample
    {
        public float X, Z, Heading, Rate, Speed, VelocityX, VelocityZ;
        /// <summary>She sails along her bow; false on a leg at an angle to it (hauled by grapples, backing off).</summary>
        public bool AlongBow;
    }

    /// <summary>
    /// The server's ship movement (0x2a chords, docs/protocol.md "Ship movement") put together again to one unbroken track.
    /// The server sends each chord 0.1 s before the one under way ends: drawn from its arrival, the ship jumps ahead by that
    /// much at an order's first chord and stands or jumps by the timer's error at every later one. Here a chord that goes on
    /// from the last one starts when that one ends, the arc between its two headings is drawn as an arc, and the heading
    /// runs evenly from the first to the second.
    /// </summary>
    public sealed class ShipTrack
    {
        private struct Leg
        {
            public double Start, End;
            public float X0, Z0, X1, Z1, Speed, H0, Swing, Course, Rate;
            public bool Arc;
        }

        /// <summary>Seconds over which her way is taken to die once a leg has run out with no other behind it.</summary>
        private const double FadeSeconds = 0.12;
        private const float ChainGap = 0.6f;
        /// <summary>A placement this far from where the track has her is no sailing (teleport, new scene).</summary>
        public const float JumpDistance = 40f;

        private readonly List<Leg> _legs = new List<Leg>();
        private readonly Queue<float> _rates = new Queue<float>();

        /// <summary>Counts placements she did not sail to: the drawn ship is set there.</summary>
        public int Jumps { get; private set; }

        public bool HasLegs => _legs.Count > 0;

        /// <summary>Highest rate of turn (degrees a second) of the last legs: her helm, as far as this client has seen it.</summary>
        public float TopRate { get; private set; } = 6f;

        public void Append(double now, float x, float z, float destX, float destZ, float speed, int startTenths, int endTenths, int turnTenths)
        {
            float dx = destX - x, dz = destZ - z;
            float length = MathF.Sqrt(dx * dx + dz * dz);
            bool moves = speed > 0.01f && length > 1e-3f;
            var leg = new Leg
            {
                X0 = x, Z0 = z, X1 = moves ? destX : x, Z1 = moves ? destZ : z, Speed = moves ? speed : 0f,
                H0 = startTenths / 10f, Swing = Wrap((endTenths - startTenths) / 10f),
            };
            double seconds = moves ? length / speed : 0;
            leg.Course = moves ? (float)(Math.Atan2(dx, dz) * 180 / Math.PI) : leg.H0 + leg.Swing;
            leg.Arc = moves && Math.Abs(Wrap(leg.Course - leg.H0 - leg.Swing / 2f)) < 5f && Math.Abs(leg.Swing) < 45f;
            // an arc's bow arrives with the chord; on any other leg she swings at the rate the server gave
            leg.Rate = leg.Arc ? Math.Abs(leg.Swing) / (float)Math.Max(0.02, seconds) : Math.Abs(turnTenths) / 10f;

            double start = now;
            if (_legs.Count > 0)
            {
                Leg last = _legs[_legs.Count - 1];
                float gx = x - last.X1, gz = z - last.Z1;
                if (moves && last.Speed > 0f && gx * gx + gz * gz < ChainGap * ChainGap && now > last.End - 0.3 && now < last.End + 0.5)
                {
                    start = Math.Max(last.End, now);
                }
                else
                {
                    ShipSample at = Sample(now);
                    float jx = x - at.X, jz = z - at.Z;
                    if (jx * jx + jz * jz > JumpDistance * JumpDistance) { _legs.Clear(); Jumps++; }
                    else
                    {
                        // a new order: whatever was still to come of the old one is not sailed
                        while (_legs.Count > 0 && _legs[_legs.Count - 1].Start >= now) _legs.RemoveAt(_legs.Count - 1);
                    }
                }
            }
            else Jumps++;
            leg.Start = start;
            leg.End = start + seconds;
            _legs.Add(leg);
            while (_legs.Count > 6) _legs.RemoveAt(0);
            _rates.Enqueue(leg.Rate);
            while (_rates.Count > 12) _rates.Dequeue();
            float top = 3f;
            foreach (float rate in _rates) top = MathF.Max(top, rate);
            TopRate = top;
        }

        public ShipSample Sample(double t)
        {
            if (_legs.Count == 0) return default;
            int i = _legs.Count - 1;
            while (i > 0 && _legs[i].Start > t) i--;
            Leg leg = _legs[i];
            double span = leg.End - leg.Start;
            float s = span <= 1e-6 ? 1f : (float)Math.Min(1.0, Math.Max(0.0, (t - leg.Start) / span));
            float swung = leg.Arc ? s * leg.Swing
                : leg.Rate <= 0f ? leg.Swing
                : MathF.Sign(leg.Swing) * MathF.Min(Math.Abs(leg.Swing), leg.Rate * (float)Math.Max(0.0, t - leg.Start));
            var sample = new ShipSample { Heading = leg.H0 + swung, AlongBow = leg.Arc || leg.Speed <= 0f };
            if (leg.Arc)
            {
                // the cubic that leaves along the first heading and arrives along the second
                float dx = leg.X1 - leg.X0, dz = leg.Z1 - leg.Z0, length = MathF.Sqrt(dx * dx + dz * dz);
                (float ax, float az) = Direction(leg.H0);
                (float bx, float bz) = Direction(leg.H0 + leg.Swing);
                float s2 = s * s, s3 = s2 * s, h1 = s3 - 2 * s2 + s, h2 = 3 * s2 - 2 * s3, h3 = s3 - s2;
                sample.X = leg.X0 + h2 * dx + (h1 * ax + h3 * bx) * length;
                sample.Z = leg.Z0 + h2 * dz + (h1 * az + h3 * bz) * length;
            }
            else
            {
                sample.X = leg.X0 + (leg.X1 - leg.X0) * s;
                sample.Z = leg.Z0 + (leg.Z1 - leg.Z0) * s;
            }
            float way = leg.Speed;
            if (t >= leg.End) way *= (float)Math.Exp(-(t - leg.End) / FadeSeconds);
            sample.Speed = way < 0.02f ? 0f : way;
            sample.Rate = leg.Arc && way > 0f ? MathF.Sign(leg.Swing) * leg.Rate * (way / leg.Speed)
                : !leg.Arc && Math.Abs(swung) < Math.Abs(leg.Swing) ? MathF.Sign(leg.Swing) * leg.Rate : 0f;
            (float vx, float vz) = Direction(leg.Arc ? sample.Heading : leg.Course);
            sample.VelocityX = vx * sample.Speed;
            sample.VelocityZ = vz * sample.Speed;
            return sample;
        }

        internal static (float X, float Z) Direction(float degrees)
        {
            float r = degrees * MathF.PI / 180f;
            return (MathF.Sin(r), MathF.Cos(r));
        }

        /// <summary>An angle in degrees brought to -180..180 (so 179 to -179 is 2 degrees, not 358).</summary>
        public static float Wrap(float degrees)
        {
            degrees %= 360f;
            if (degrees > 180f) degrees -= 360f;
            else if (degrees < -180f) degrees += 360f;
            return degrees;
        }
    }
}
