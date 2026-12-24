using System;
using System.Numerics;

namespace OpenVCO.Formats.Actors
{
    /// <summary>The skeleton a floor pose is put on. All vectors in the person's own space in metres: +X to the person's right-hand
    /// limb side (bone 4 is on it), +Y up from the ground, +Z ahead.</summary>
    public interface IPoseRig
    {
        Vector3 At(int bone);
        /// <summary>Turns a bone, and all that hangs on it, so that the direction <paramref name="from"/> becomes <paramref name="to"/>.</summary>
        void Aim(int bone, Vector3 from, Vector3 to);
        /// <summary>Moves the whole body.</summary>
        void Shift(Vector3 by);
        /// <summary>Which way the palm looks (0 = the arm of bones 17-20, 1 = that of 22-25).</summary>
        Vector3 Palm(int hand);
        /// <summary>Where a point now is that goes with a bone and lies atRest from it when the figure stands as it was modelled.</summary>
        Vector3 With(int bone, Vector3 atRest);
    }

    /// <summary>
    /// People on the ground, OpenVCO's own poses (docs/city-life.md "Beggars, monks and worshippers"): 0.70 has no clip that kneels, sits on the
    /// heels or sits cross-legged. The legs, trunk and arms of the standing 26-bone figure are put where a person on the ground has
    /// them, measured in its own limb lengths, so that every body fits. Client and offline checks use this same code.
    /// </summary>
    public static class FloorPoses
    {
        public enum Legs { Kneel, Heels, Crossed }
        public enum Hands { Joined, Lap, Thighs, Beg, Beads }

        /// <summary>Middle of the knee and of the ankle over the ground when they rest on it, in parts of the shin.</summary>
        public const float KneeRest = .15f, AnkleRest = .17f;
        public const int RightThigh = 4, LeftThigh = 8, Spine = 12, Shoulders = 13, Neck = 14, Head = 15, RightArm = 17, LeftArm = 22;

        public struct Pose
        {
            public Legs Legs; public Hands Hands;
            /// <summary>Seconds, for breath and small movements; each person gets another start.</summary>
            public float Time;
            /// <summary>0 standing .. 1 down.</summary>
            public float Down;
            /// <summary>0..1: the begging hand held out, or the head bowed deeper in prayer.</summary>
            public float Raise;
            /// <summary>The head turned aside, degrees.</summary>
            public float Look;
            /// <summary>How much higher this body has to be so that its shoes and hem lie on the ground and not in it (m).</summary>
            public float Lift;
        }

        /// <summary>Hip, knee and ankle of one leg at rest on the ground.</summary>
        public static (Vector3 Hip, Vector3 Knee, Vector3 Ankle, Vector3 Toes) Leg(Legs legs, float side, float half, float thigh, float shin)
        {
            float knee = KneeRest * shin, ankle = AnkleRest * shin;
            Vector3 hip, k, a;
            switch (legs)
            {
                case Legs.Kneel:
                    k = new Vector3(side * half * 1.15f, knee, thigh * .10f);
                    hip = new Vector3(side * half, knee + Rest(thigh, k.X - side * half, k.Z), 0f);
                    a = new Vector3(side * half * .9f, ankle, 0f);
                    a.Z = k.Z - Rest(shin, a.X - k.X, a.Y - k.Y);
                    return (hip, k, a, new Vector3(0f, -.16f, -1f));
                case Legs.Heels:
                    hip = new Vector3(side * half, shin * .56f, 0f);
                    k = new Vector3(side * half * 1.6f, knee, 0f);
                    k.Z = Rest(thigh, k.X - hip.X, k.Y - hip.Y);
                    a = new Vector3(side * half * .75f, ankle, 0f);
                    a.Z = k.Z - Rest(shin, a.X - k.X, a.Y - k.Y);
                    return (hip, k, a, new Vector3(-side * .15f, -.16f, -1f));
                default:
                    hip = new Vector3(side * half, shin * .33f, 0f);
                    // one shin lies before the other
                    float before = side > 0f ? .07f : 0f;
                    var outward = Vector3.Normalize(new Vector3(side * .80f, 0f, .60f));
                    float drop = shin * .22f - hip.Y;
                    k = hip + outward * Rest(thigh, drop, 0f) + new Vector3(0f, drop, 0f);
                    a = new Vector3(-side * shin * .16f, ankle, 0f);
                    a.Z = k.Z - Rest(shin, a.X - k.X, a.Y - k.Y) + before;
                    if (a.Z < shin * .34f) a.Z = shin * .34f + before;
                    return (hip, k, a, new Vector3(-side, -.10f, .15f));
            }
        }

        static float Rest(float length, float a, float b) => (float)Math.Sqrt(Math.Max(1e-4f, length * length - a * a - b * b));

        public static void Apply(IPoseRig rig, in Pose pose)
        {
            float w = Math.Clamp(pose.Down, 0f, 1f);
            if (w <= 0f) return;
            float breath = (float)Math.Sin(pose.Time * 1.35f), slow = (float)Math.Sin(pose.Time * .31f + 1f), slower = (float)Math.Sin(pose.Time * .173f);
            float thigh = Vector3.Distance(rig.At(RightThigh), rig.At(RightThigh + 1)), shin = Vector3.Distance(rig.At(RightThigh + 1), rig.At(RightThigh + 2));
            float side = rig.At(RightThigh).X >= rig.At(LeftThigh).X ? 1f : -1f;
            float half = Math.Abs(rig.At(RightThigh).X - rig.At(LeftThigh).X) / 2f;
            var middle = (rig.At(RightThigh) + rig.At(LeftThigh)) / 2f;
            var ankles = new[] { rig.At(RightThigh + 2), rig.At(LeftThigh + 2) };
            var toes = new[] { rig.At(RightThigh + 3) - ankles[0], rig.At(LeftThigh + 3) - ankles[1] };
            var rest = new[] { Leg(pose.Legs, side, half, thigh, shin), Leg(pose.Legs, -side, half, thigh, shin) };
            var lift = new Vector3(0f, pose.Lift, 0f);
            for (int i = 0; i < 2; i++) { rest[i].Hip += lift; rest[i].Knee += lift; rest[i].Ankle += lift; }
            rig.Shift((new Vector3(0f, rest[0].Hip.Y, 0f) - middle) * w);
            for (int i = 0; i < 2; i++)
            {
                int b = i == 0 ? RightThigh : LeftThigh;
                var (hip, knee, ankle, toe) = rest[i];
                Reach(rig, b, b + 1, b + 2, Vector3.Lerp(ankles[i], ankle, w), Vector3.Lerp(new Vector3(0f, 0f, 1f), knee - (hip + ankle) / 2f, w));
                Aim(rig, b + 2, b + 3, Vector3.Lerp(Vector3.Normalize(toes[i]), Vector3.Normalize(toe), w));
            }

            // the trunk: upright in prayer and meditation, bent a little when begging or bowing
            float bow = pose.Hands == Hands.Beg ? 10f + 5f * pose.Raise : pose.Hands == Hands.Joined ? 4f + 9f * pose.Raise : pose.Legs == Legs.Crossed ? 1f : 4f;
            float nod = pose.Hands == Hands.Beg ? 6f - 22f * pose.Raise : pose.Hands == Hands.Joined ? 16f + 10f * pose.Raise : 9f;
            Lean(rig, Spine, Shoulders, (bow * .5f + .6f * breath) * w);
            Lean(rig, Shoulders, Neck, (bow * .5f + .5f * breath) * w);
            Lean(rig, Neck, Head, nod * .4f * w);
            // the head has no bone after it: turn it by the frame it hangs in
            var ahead = Turn(new Vector3(0f, 0f, 1f), 1f, 0f);
            float yaw = (pose.Look + (pose.Hands == Hands.Beg ? 5f * slow : 1.2f * slow)) * w;
            rig.Aim(Head, ahead, Turn(ahead, 0f, yaw));
            rig.Aim(Head, ahead, Turn(ahead, (nod * .6f + 1.2f * slower) * w, 0f));

            for (int i = 0; i < 2; i++) Arm(rig, pose, i, i == 0 ? side : -side, rest[i], w, breath, thigh);
        }

        static void Arm(IPoseRig rig, in Pose pose, int i, float side, (Vector3 Hip, Vector3 Knee, Vector3 Ankle, Vector3 Toes) leg, float w, float breath, float thigh)
        {
            int up = i == 0 ? RightArm : LeftArm;
            var shoulder = rig.At(up); var chest = (rig.At(RightArm) + rig.At(LeftArm)) / 2f;
            float arm = Vector3.Distance(shoulder, rig.At(up + 1)) + Vector3.Distance(rig.At(up + 1), rig.At(up + 2));
            Vector3 wrist, fingers, palm, elbow = new Vector3(side * .55f, -1f, -.25f);
            // on the thigh, palm down
            var on = Vector3.Lerp(leg.Hip, leg.Knee, .62f) + new Vector3(-side * .01f, thigh * .27f, 0f);
            var onFingers = Vector3.Normalize(leg.Knee - leg.Hip + new Vector3(-side * thigh * .25f, 0f, 0f));
            var down = new Vector3(0f, -1f, 0f);
            switch (pose.Hands)
            {
                case Hands.Joined:
                    wrist = chest + new Vector3(side * arm * .055f, -arm * .40f + .004f * breath, arm * .50f);
                    fingers = Vector3.Normalize(new Vector3(-side * .06f, .92f, .38f)); palm = new Vector3(-side, 0f, 0f);
                    break;
                case Hands.Lap:
                    wrist = new Vector3(side * arm * .23f, leg.Hip.Y + thigh * (.33f + (i == 0 ? .05f : 0f)), thigh * .42f);
                    fingers = Vector3.Normalize(new Vector3(-side, -.12f, .18f)); palm = new Vector3(0f, 1f, .1f);
                    elbow = new Vector3(side, -.7f, -.1f);
                    break;
                case Hands.Beg when i == 0:
                {
                    var held = chest + new Vector3(side * arm * .20f, -arm * (.40f - .012f * breath), arm * .84f);
                    float r = .35f + .65f * pose.Raise;
                    wrist = Vector3.Lerp(on, held, r);
                    fingers = Vector3.Normalize(Vector3.Lerp(onFingers, new Vector3(-side * .1f, .12f, 1f), r));
                    palm = new Vector3(-side * .25f, 1f, 0f);
                    break;
                }
                case Hands.Beads when i == 0:
                    wrist = chest + new Vector3(side * arm * .24f, -arm * .56f + .004f * breath, arm * .48f);
                    fingers = Vector3.Normalize(new Vector3(-side * .75f, .10f, .65f)); palm = new Vector3(-side * .2f, .9f, -.3f);
                    break;
                default:
                    wrist = on; fingers = onFingers; palm = down;
                    break;
            }
            Reach(rig, up, up + 1, up + 2, Vector3.Lerp(rig.At(up + 2), wrist, w), elbow);
            Aim(rig, up + 2, up + 3, Vector3.Lerp(Vector3.Normalize(rig.At(up + 3) - rig.At(up + 2)), fingers, w));
            Roll(rig, i, palm, w);
        }

        /// <summary>Turns a hand about its fingers until the palm looks that way.</summary>
        internal static void Roll(IPoseRig rig, int i, Vector3 palm, float w)
        {
            int up = i == 0 ? RightArm : LeftArm;
            var along = Vector3.Normalize(rig.At(up + 3) - rig.At(up + 2));
            Vector3 now = Flat(rig.Palm(i), along), want = Flat(palm, along);
            if (now.LengthSquared() <= 1e-4f || want.LengthSquared() <= 1e-4f) return;
            // by the share the pose has
            float angle = (float)Math.Atan2(Vector3.Dot(Vector3.Cross(now, want), along), Vector3.Dot(now, want)) * w;
            for (int half = 0; half < 2; half++)
            {
                now = Flat(rig.Palm(i), along);
                rig.Aim(up + 2, now, Vector3.Transform(now, Quaternion.CreateFromAxisAngle(along, angle * .5f)));
            }
        }

        internal static Vector3 Flat(Vector3 v, Vector3 axis) => v - axis * Vector3.Dot(v, axis);

        /// <summary>Pitch (down positive) and yaw of a direction, degrees.</summary>
        internal static Vector3 Turn(Vector3 v, float pitch, float yaw)
            => Vector3.Transform(Vector3.Transform(v, Quaternion.CreateFromAxisAngle(Vector3.UnitX, pitch * (float)Math.PI / 180f)), Quaternion.CreateFromAxisAngle(Vector3.UnitY, yaw * (float)Math.PI / 180f));

        internal static void Lean(IPoseRig rig, int bone, int next, float degrees)
        {
            var v = rig.At(next) - rig.At(bone);
            if (v.LengthSquared() > 1e-6f) rig.Aim(bone, v, Turn(v, degrees, 0f));
        }

        internal static void Aim(IPoseRig rig, int bone, int next, Vector3 to)
        {
            var v = rig.At(next) - rig.At(bone);
            if (v.LengthSquared() > 1e-8f) rig.Aim(bone, v, to);
        }

        /// <summary>Two limbs of a triangle: the end to the target, the joint between them towards the pole.</summary>
        internal static void Reach(IPoseRig rig, int upper, int lower, int end, Vector3 target, Vector3 pole)
        {
            var s = rig.At(upper);
            float a = Vector3.Distance(s, rig.At(lower)), b = Vector3.Distance(rig.At(lower), rig.At(end));
            if (a < 1e-4f || b < 1e-4f) return;
            var to = target - s;
            float d = Math.Clamp(to.Length(), Math.Abs(a - b) + 1e-3f, (a + b) * .999f);
            var dir = Vector3.Normalize(to);
            var bend = Flat(pole, dir);
            if (bend.LengthSquared() < 1e-6f) bend = Flat(new Vector3(0f, -1f, .01f), dir);
            bend = Vector3.Normalize(bend);
            float along = (a * a + d * d - b * b) / (2f * d);
            var joint = s + dir * along + bend * (float)Math.Sqrt(Math.Max(0f, a * a - along * along));
            rig.Aim(upper, rig.At(lower) - s, joint - s);
            rig.Aim(lower, rig.At(end) - rig.At(lower), s + dir * d - rig.At(lower));
        }
    }
}
