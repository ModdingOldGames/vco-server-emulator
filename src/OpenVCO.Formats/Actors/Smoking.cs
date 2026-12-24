using System;
using System.Collections.Generic;
using System.Numerics;

namespace OpenVCO.Formats.Actors
{
    /// <summary>
    /// How somebody smokes, OpenVCO's own movement on the 26-bone figure, standing or seated: the pipe rests in the fist before the belly, goes
    /// to the lips, a slow draw, down again, the smoke breathed out, a long pause. The same for the hose of a water pipe and, with an
    /// upright grip, for a small cup. Space as in IPoseRig. Client, offline pictures and tests use this same code.
    /// </summary>
    public static class Smoking
    {
        /// <summary>Raising, drawing, lowering and breathing out (s).</summary>
        public const float Raise = 1.7f, Pull = 1.9f, Lower = 1.5f, Out = 2.4f;
        /// <summary>From one draw to the end of its smoke, without the pause.</summary>
        public const float Turn = Raise + Pull + Lower + Out;

        public struct Moment
        {
            /// <summary>0 at rest .. 1 at the lips; how hard he draws; how strongly smoke leaves the mouth (all 0..1).</summary>
            public float Lift, Draw, Breath;
        }

        /// <summary>t seconds into a turn; the pause is whatever comes after Turn.</summary>
        public static Moment At(float t)
        {
            var m = new Moment();
            if (t <= 0f || t >= Turn) return m;
            float down = Raise + Pull, away = down + Lower * .55f;
            m.Lift = t < Raise ? Soft(t / Raise) : t < down ? 1f : 1f - Soft((t - down) / Lower);
            m.Draw = Soft((t - Raise) / .5f) * (1f - Soft((t - down + .35f) / .35f));
            float b = (t - away) / (Turn - away);
            m.Breath = b <= 0f ? 0f : Soft(b / .18f) * (1f - Soft((b - .45f) / .55f));
            return m;
        }

        internal static float Soft(float t) { t = Math.Max(0f, Math.Min(1f, t)); return t * t * (3f - 2f * t); }

        /// <summary>Where a held thing is: its origin and its axes Z (away from the lips) and Y (up).</summary>
        public readonly struct Placed
        {
            public Placed(Vector3 at, Vector3 away, Vector3 up) { At = at; Away = away; Up = up; }
            public readonly Vector3 At, Away, Up;
            /// <summary>A point of the thing. Things are the same on both sides, so that the mirrored spaces do not matter.</summary>
            public Vector3 Point(Vector3 p) => At + Vector3.Cross(Up, Away) * p.X + Up * p.Y + Away * p.Z;
        }

        /// <summary>The right hand with a pipe. mouth: Faces.Mouth. Returns where the pipe is: exactly in the fist, and at Lift 1 with its
        /// tip between the lips.</summary>
        public static Placed Hold(IPoseRig rig, in SmokeProps.Pipe pipe, Vector3 mouth, in Moment m, float time, HandHolds.Fist fist)
        {
            float side = HandHolds.Side(rig), arm = HandHolds.Arm(rig, 0), k = m.Lift;
            // the head comes to meet it and lifts a little to breathe out
            Nod(rig, 5f * k - 5f * m.Breath, side * 4f * k);
            var shoulder = rig.At(FloorPoses.RightArm);
            var (lips, face) = Lips(rig, mouth);

            var away = Vector3.Normalize(FloorPoses.Turn(face, 0f, side * pipe.Aside) + new Vector3(0f, -(float)Math.Tan(pipe.Droop * Math.PI / 180f), 0f));
            var up = Vector3.Normalize(FloorPoses.Flat(Vector3.UnitY, away));
            var there = new Placed(lips - away * .010f, away, up);

            float idle = .006f * (float)Math.Sin(time * .9f) + .004f * (float)Math.Sin(time * .37f + 2f);
            bool hose = pipe.Name == "hose-end";
            var restAway = Vector3.Normalize(hose ? new Vector3(-side * .10f, -.62f, .78f) : pipe.Grip.Z > .3f ? new Vector3(-side * .30f, -.80f, .62f) : new Vector3(-side * .30f, -.52f, .80f));
            var restGrip = shoulder + new Vector3(-side * arm * .12f, -arm * .62f + idle, arm * .50f);

            // on the way the hand swings a little out and forward
            float swing = (float)Math.Sin(Math.PI * k);
            var nowAway = Vector3.Normalize(Vector3.Lerp(restAway, there.Away, k));
            var nowUp = Vector3.Normalize(FloorPoses.Flat(Vector3.UnitY, nowAway));
            var grip = Vector3.Lerp(restGrip, there.Point(pipe.Grip), k) + new Vector3(side * .02f, 0f, .05f) * swing;
            var axes = new Placed(Vector3.Zero, nowAway, nowUp);
            var thumb = Vector3.Normalize(axes.Point(pipe.Along));
            var knuckles = Vector3.Lerp(new Vector3(-side * .45f, .35f, .85f), new Vector3(-side * .45f, .90f, .20f), k);
            var got = HandHolds.Round(rig, 0, grip, thumb, knuckles, new Vector3(side * (.35f + .25f * k), -1f, -.35f + .30f * k), fist);
            return new Placed(got - axes.Point(pipe.Grip), nowAway, nowUp);
        }

        /// <summary>Somebody on a chair or bench lays the left hand on the thigh while the right one smokes: the women's seated clip
        /// holds that arm stiffly out before them. Does nothing for who stands or sits on the ground.</summary>
        public static void Lap(IPoseRig rig)
        {
            var shoulder = rig.At(FloorPoses.LeftArm);
            int thigh = rig.At(FloorPoses.LeftThigh).X * shoulder.X > 0f ? FloorPoses.LeftThigh : FloorPoses.RightThigh;
            Vector3 hip = rig.At(thigh), knee = rig.At(thigh + 1), ankle = rig.At(thigh + 2);
            float length = Vector3.Distance(hip, knee), side = shoulder.X >= 0f ? 1f : -1f;
            if (Math.Abs(hip.Y - knee.Y) > length * .45f || knee.Y - ankle.Y < length * .6f) return;
            var along = Vector3.Normalize(knee - hip);
            var wrist = Vector3.Lerp(hip, knee, .52f) + new Vector3(-side * .01f, length * .27f, 0f);
            FloorPoses.Reach(rig, FloorPoses.LeftArm, FloorPoses.LeftArm + 1, FloorPoses.LeftArm + 2, wrist, new Vector3(side * .55f, -1f, -.45f));
            FloorPoses.Aim(rig, FloorPoses.LeftArm + 2, FloorPoses.LeftArm + 3, Vector3.Normalize(along + new Vector3(-side * .25f, -.04f, 0f)));
            FloorPoses.Roll(rig, 1, new Vector3(0f, -1f, 0f), 1f);
        }

        /// <summary>From the foot of a held cup up to the fingers, and from there to its rim (m).</summary>
        public const float CupFoot = .010f, CupRim = .038f;

        /// <summary>The right hand with a small cup: Lift 1 has its rim at the lips, tipped by Draw. The origin of a cup is in the grip.</summary>
        public static Placed Cup(IPoseRig rig, Vector3 mouth, in Moment m, float time, HandHolds.Fist fist)
        {
            float side = HandHolds.Side(rig), arm = HandHolds.Arm(rig, 0), k = m.Lift;
            Nod(rig, 4f * k - 9f * m.Draw, 0f);
            var shoulder = rig.At(FloorPoses.RightArm);
            var (lips, face) = Lips(rig, mouth);
            float tip = (4f + 34f * m.Draw) * k * (float)Math.PI / 180f;
            var level = Vector3.Normalize(FloorPoses.Flat(face, Vector3.UnitY));
            // tipped towards the face: its rim there is what the lips touch
            var up = Vector3.UnitY * (float)Math.Cos(tip) - level * (float)Math.Sin(tip);
            var away = Vector3.Normalize(FloorPoses.Flat(level, up));
            var at = lips - up * CupRim + away * .031f;
            var rest = shoulder + new Vector3(-side * arm * .10f, -arm * .58f + .005f * (float)Math.Sin(time * .8f), arm * .60f);
            var grip = Vector3.Lerp(rest, at, k) + new Vector3(0f, 0f, .045f) * (float)Math.Sin(Math.PI * k);
            // the open fingers go round it, further from the palm than a stem
            var got = HandHolds.Round(rig, 0, grip, up, new Vector3(-side * .55f, 0f, .85f), new Vector3(side * .45f, -1f, .05f), new HandHolds.Fist(fist.Back, fist.Out + .014f, 34f));
            return new Placed(got, away, up);
        }

        static void Nod(IPoseRig rig, float down, float aside)
        {
            var ahead = rig.With(FloorPoses.Head, new Vector3(0f, 0f, 1f)) - rig.At(FloorPoses.Head);
            rig.Aim(FloorPoses.Head, ahead, FloorPoses.Turn(ahead, down, aside));
        }

        static (Vector3 At, Vector3 Ahead) Lips(IPoseRig rig, Vector3 mouth)
            => (rig.With(FloorPoses.Head, mouth), Vector3.Normalize(rig.With(FloorPoses.Head, new Vector3(0f, 0f, 1f)) - rig.At(FloorPoses.Head)));
    }

    /// <summary>The hose of a water pipe: a line of points of a fixed length that hangs between its two ends, lies on the carpet and over the
    /// knees of the smoker, and follows the hand. Both ends are always exactly where they are held.</summary>
    public sealed class Hose
    {
        public const int Points = 26;
        public const float Length = 1.12f, Radius = .0092f;
        const float Step = 1f / 60f;

        public readonly Vector3[] P = new Vector3[Points];
        readonly Vector3[] _last = new Vector3[Points];
        bool _set;
        float _rest;

        /// <summary>A round obstacle, a leg: from, to, radius.</summary>
        public readonly struct Limb
        {
            public Limb(Vector3 a, Vector3 b, float r) { A = a; B = b; R = r; }
            public readonly Vector3 A, B; public readonly float R;
        }

        /// <summary>from and to: the ends; out and into: the way it leaves the pipe and enters the mouthpiece; floor: height of the carpet.</summary>
        public void Move(Vector3 from, Vector3 out_, Vector3 to, Vector3 into, float floor, IReadOnlyList<Limb> limbs, float dt)
        {
            if (!_set || Vector3.Distance(P[0], from) + Vector3.Distance(P[Points - 1], to) > .8f)
            {
                _set = true;
                for (int i = 0; i < Points; i++)
                {
                    float t = i / (Points - 1f);
                    P[i] = _last[i] = Vector3.Lerp(from, to, t) - new Vector3(0f, 1.1f * t * (1f - t), 0f);
                }
                for (int i = 0; i < 150; i++) Once(from, out_, to, into, floor, limbs);
            }
            _rest = Math.Min(_rest + dt, .1f);
            while (_rest >= Step) { _rest -= Step; Once(from, out_, to, into, floor, limbs); }
            Pin(from, out_, to, into);
        }

        void Pin(Vector3 from, Vector3 out_, Vector3 to, Vector3 into)
        {
            const float seg = Length / (Points - 1);
            P[0] = from; P[1] = from + out_ * seg;
            P[Points - 1] = to; P[Points - 2] = to - into * seg;
        }

        void Once(Vector3 from, Vector3 out_, Vector3 to, Vector3 into, float floor, IReadOnlyList<Limb> limbs)
        {
            const float seg = Length / (Points - 1);
            for (int i = 0; i < Points; i++)
            {
                var v = (P[i] - _last[i]) * .90f;
                _last[i] = P[i];
                P[i] += v - new Vector3(0f, 9.8f * Step * Step, 0f);
            }
            for (int n = 0; n < 14; n++)
            {
                Pin(from, out_, to, into);
                for (int i = 1; i < Points; i++) Apart(i - 1, i, seg, true);
                // it does not kink: points two apart keep their distance
                for (int i = 2; i < Points; i++) Apart(i - 2, i, seg * 1.93f, false);
                for (int i = 4; i < Points; i++) Apart(i - 4, i, seg * 3.45f, false);
                for (int i = 0; i < Points; i++)
                {
                    for (int l = 0; l < limbs.Count; l++)
                    {
                        var ab = limbs[l].B - limbs[l].A;
                        float t = Math.Max(0f, Math.Min(1f, Vector3.Dot(P[i] - limbs[l].A, ab) / Math.Max(1e-6f, ab.LengthSquared())));
                        var d = P[i] - (limbs[l].A + ab * t);
                        float r = limbs[l].R + Radius, far = d.Length();
                        if (far < r) P[i] += (far > 1e-4f ? d / far : Vector3.UnitY) * (r - far);
                    }
                    if (P[i].Y < floor + Radius)
                    {
                        // on the carpet it hardly slides
                        P[i].Y = floor + Radius;
                        _last[i] = Vector3.Lerp(_last[i], P[i], .35f);
                    }
                }
            }
            Pin(from, out_, to, into);
        }

        /// <summary>The line drawn through the points without corners: at runs from 0 to Points - 1.</summary>
        public Vector3 On(float at)
        {
            int i = Math.Max(0, Math.Min(Points - 2, (int)at));
            float t = at - i;
            Vector3 a = P[Math.Max(0, i - 1)], b = P[i], c = P[i + 1], d = P[Math.Min(Points - 1, i + 2)];
            return .5f * (2f * b + (c - a) * t + (2f * a - 5f * b + 4f * c - d) * t * t + (3f * b - a - 3f * c + d) * t * t * t);
        }

        void Apart(int a, int b, float want, bool exact)
        {
            var d = P[b] - P[a];
            float far = d.Length();
            if (far < 1e-6f || !exact && far >= want) return;
            var by = d * ((far - want) / far * .5f);
            P[a] += by; P[b] -= by;
        }
    }
}
