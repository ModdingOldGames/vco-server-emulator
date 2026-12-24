using System;
using System.Numerics;

namespace OpenVCO.Formats.Actors
{
    /// <summary>
    /// What a walking person carries, OpenVCO's own holds on the standing 26-bone figure: a fist closed round an upright shaft (a staff,
    /// the pole of a lantern), and a bowl in both hands before the belly. Space as in IPoseRig: the person's own, metres, +Z ahead.
    /// </summary>
    public static class HandHolds
    {
        /// <summary>The middle of the closed fist from the finger joint, back towards the wrist and out of the palm (m), and how far the
        /// fingers still have to close (degrees). Measured on the 0.70 hands: most hang with their fingers bent already.</summary>
        public readonly struct Fist
        {
            public Fist(float back, float reach, float close) { Back = back; Out = reach; Close = close; }
            public readonly float Back, Out, Close;
        }

        /// <summary>The fist of a figure: the bare workers' long flat hands have to close further round something nearer to the palm.</summary>
        public static Fist FistOf(int model) => model == 3205009 ? new Fist(.024f, .029f, 88f) : new Fist(.012f, .034f, 42f);

        /// <summary>Which way (-1 or 1 on X) the arm of bones 17-20 hangs.</summary>
        public static float Side(IPoseRig rig) => rig.At(FloorPoses.RightArm).X >= rig.At(FloorPoses.LeftArm).X ? 1f : -1f;

        /// <summary>Where the hand takes the staff, up from its foot, and how long the staff is, to the eyes of who carries it.</summary>
        public static (float Grip, float Length) Fit(IPoseRig rig) => (rig.At(FloorPoses.RightArm).Y - Arm(rig, 0) * .66f, rig.At(FloorPoses.Head).Y + .10f);

        /// <summary>How far aside the foot of the staff stands (m).</summary>
        public static float Aside(IPoseRig rig) => Math.Abs(rig.At(FloorPoses.RightArm).X) + .15f;

        /// <summary>The right hand closed round a staff whose foot is at tip; the hand goes with the staff a little. Returns the middle of
        /// the fist: the staff runs from tip through it.</summary>
        public static Vector3 Staff(IPoseRig rig, Vector3 tip, float grip, Fist fist)
        {
            float side = Side(rig);
            var shoulder = rig.At(FloorPoses.RightArm);
            float arm = Arm(rig, 0);
            var at = new Vector3(shoulder.X + side * .07f, 0f, shoulder.Z + arm * .46f + Math.Clamp((tip.Z - .28f) * .34f, -.16f, .10f));
            float x = at.X - tip.X, z = at.Z - tip.Z;
            at.Y = tip.Y + (float)Math.Sqrt(Math.Max(.04f, grip * grip - x * x - z * z));
            return Upright(rig, 0, at, Vector3.Normalize(at - tip), fist);
        }

        /// <summary>A fist round a shaft that runs through at in the direction up, the thumb above. Returns where the fist came to be, which
        /// is elsewhere only when the arm is too short.</summary>
        public static Vector3 Upright(IPoseRig rig, int hand, Vector3 at, Vector3 up, Fist fist)
        {
            float side = hand == 0 ? Side(rig) : -Side(rig);
            return Round(rig, hand, at, up, new Vector3(-side * .30f, -.05f, 1f), new Vector3(side * .35f, -1f, -.45f), fist);
        }

        /// <summary>A fist round a shaft that runs through at, the thumb on the side of the direction thumb; the knuckles point as near to
        /// knuckles as the shaft lets them, the elbow hangs towards elbow. Returns where the fist came to be.</summary>
        public static Vector3 Round(IPoseRig rig, int hand, Vector3 at, Vector3 thumb, Vector3 knuckles, Vector3 elbow, Fist fist)
        {
            int b = hand == 0 ? FloorPoses.RightArm : FloorPoses.LeftArm;
            float side = hand == 0 ? Side(rig) : -Side(rig);
            var up = thumb;
            var ahead = Vector3.Normalize(FloorPoses.Flat(knuckles, up));
            var palm = Vector3.Cross(up, ahead) * -side;
            float palmLength = Vector3.Distance(rig.At(b + 2), rig.At(b + 3));
            var wrist = at - ahead * (palmLength - fist.Back) - palm * fist.Out;
            FloorPoses.Reach(rig, b, b + 1, b + 2, wrist, elbow);
            FloorPoses.Aim(rig, b + 2, b + 3, ahead);
            FloorPoses.Roll(rig, hand, palm, 1f);
            float a = fist.Close * (float)Math.PI / 180f;
            rig.Aim(b + 3, palm, palm * (float)Math.Cos(a) - ahead * (float)Math.Sin(a));
            return rig.At(b + 2) + ahead * (palmLength - fist.Back) + palm * fist.Out;
        }

        /// <summary>A bowl of that radius held in both hands before the belly. Returns the middle of the bowl.</summary>
        public static Vector3 Bowl(IPoseRig rig, float radius, float sway)
        {
            var chest = (rig.At(FloorPoses.RightArm) + rig.At(FloorPoses.LeftArm)) / 2f;
            float arm = Arm(rig, 0);
            var centre = chest + new Vector3(0f, -arm * .70f + sway, arm * .42f + radius * .6f);
            for (int i = 0; i < 2; i++)
            {
                int b = i == 0 ? FloorPoses.RightArm : FloorPoses.LeftArm;
                float side = i == 0 ? Side(rig) : -Side(rig);
                var fingers = Vector3.Normalize(new Vector3(-side * .55f, -.10f, .85f));
                var palm = Vector3.Normalize(new Vector3(-side * .70f, .75f, -.05f));
                float palmLength = Vector3.Distance(rig.At(b + 2), rig.At(b + 3));
                var under = centre + new Vector3(side * radius * .92f, -.045f, -radius * .05f);
                FloorPoses.Reach(rig, b, b + 1, b + 2, under - fingers * palmLength * .85f - palm * .030f, new Vector3(side * .6f, -1f, -.35f));
                FloorPoses.Aim(rig, b + 2, b + 3, fingers);
                FloorPoses.Roll(rig, i, palm, 1f);
            }
            return centre;
        }

        internal static float Arm(IPoseRig rig, int hand)
        {
            int b = hand == 0 ? FloorPoses.RightArm : FloorPoses.LeftArm;
            return Vector3.Distance(rig.At(b), rig.At(b + 1)) + Vector3.Distance(rig.At(b + 1), rig.At(b + 2));
        }
    }

    /// <summary>
    /// The foot of a walking staff in the world: set down ahead with each second step, when the other side's foot comes down, left where it
    /// is while its owner walks past it, then lifted and brought forward. Standing still, he keeps it a little before him.
    /// </summary>
    public sealed class StaffStep
    {
        /// <summary>Phase of the 0.70 walking clip at which the foot opposite the staff comes down, and the share of the cycle the staff
        /// then stays on the ground.</summary>
        public const float Plant = .22f, Stay = .42f;
        /// <summary>How high the foot is lifted (m), how far ahead it is set down walking and standing (m).</summary>
        public const float Lift = .05f, AheadWalking = .50f, AheadStanding = .33f;

        public Vector3 Tip { get; private set; }
        public bool Down { get; private set; }
        Vector3 _from;
        float _swing;
        bool _set, _timed;

        /// <summary>One frame. root (ground: the height of the ground where the foot goes), ahead and aside (a vector with the length the staff stands off) in the world; phase of the walking clip.</summary>
        public Vector3 Step(Vector3 root, Vector3 ahead, Vector3 aside, float ground, float phase, bool walking, float dt)
        {
            var rest = root + ahead * (walking ? AheadWalking : AheadStanding) + aside;
            rest.Y = ground;
            if (!_set || Vector3.DistanceSquared(Tip, root) > 2.25f) { Tip = rest; Down = _set = true; _timed = false; return Tip; }
            float u = phase - Plant;
            u -= (float)Math.Floor(u);
            if (walking && !_timed)
            {
                if (u < Stay)
                {
                    if (!Down) { Down = true; Tip = rest; }
                    // out of step (just set off, or a sharp turn): fetch it at once
                    else if (Vector3.Dot(Tip - root, ahead) < -.30f || Vector3.Distance(Tip, rest) > .85f) Begin(true);
                }
                else
                {
                    if (Down) Begin(false);
                    Swing(rest, (u - Stay) / (1f - Stay));
                }
            }
            else if (!_timed && (!Down || Vector3.Distance(new Vector3(Tip.X, rest.Y, Tip.Z), rest) > .20f)) Begin(true);
            if (_timed)
            {
                _swing += dt / .45f;
                Swing(rest, Math.Min(1f, _swing));
                if (_swing >= 1f) { _timed = false; Down = true; }
            }
            return Tip;
        }

        void Begin(bool timed) { _from = Tip; Down = false; _timed = timed; _swing = 0f; }

        void Swing(Vector3 to, float s)
        {
            float k = s * s * (3f - 2f * s);
            var p = Vector3.Lerp(_from, to, k);
            Tip = new Vector3(p.X, p.Y + Lift * (float)Math.Sin(Math.PI * s), p.Z);
        }
    }
}
