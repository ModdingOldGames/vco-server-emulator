using System;
using System.Numerics;

namespace OpenVCO.Formats.Actors
{
    /// <summary>
    /// Sitting on an edge with the legs hanging over it, OpenVCO's own movement (docs/city-life.md "Ledges and pier edges"): 0.70 has no
    /// clip for it. One turns along the edge, crouches with a hand on the ground, sits down and swings one leg after the other over the
    /// edge; getting up has its own order and timing. Feet and hands that touch the ground stay where they are, the hips go in a
    /// curve, and all measures are the body's own limb lengths. Client and offline checks use this same code.
    ///
    /// Edge space, metres: the origin on the edge at the height of the ground one sits on, +Z out over the drop, +Y up, +X along the edge.
    /// </summary>
    public static class LedgePoses
    {
        /// <summary>Seconds a grown-up takes to sit down and to get up; divided by the person's tempo.</summary>
        public const float DownSeconds = 3.7f, UpSeconds = 3.5f;

        /// <summary>The body's measures, taken from the standing figure.</summary>
        public struct Body
        {
            public float Thigh, Shin, Half, Hips, Ankle, Arm, Side;
            /// <summary>Middle of the hip joints over the ground when seated on it.</summary>
            public float Seat => Shin * .23f + .034f;
            /// <summary>How far behind the edge the hips rest: the hollows of the knees lie just past it.</summary>
            public float Back => Thigh * .78f;
            /// <summary>From the hips to the feet when one sits on the ground with the knees up.</summary>
            public float Tuck => (Thigh + Shin) * .60f;

            public static Body Of(IPoseRig rig)
            {
                const int r = FloorPoses.RightThigh, l = FloorPoses.LeftThigh, a = FloorPoses.RightArm;
                return new Body
                {
                    Thigh = Vector3.Distance(rig.At(r), rig.At(r + 1)), Shin = Vector3.Distance(rig.At(r + 1), rig.At(r + 2)),
                    Half = Math.Abs(rig.At(r).X - rig.At(l).X) / 2f, Hips = (rig.At(r).Y + rig.At(l).Y) / 2f,
                    Ankle = (rig.At(r + 2).Y + rig.At(l + 2).Y) / 2f,
                    Arm = Vector3.Distance(rig.At(a), rig.At(a + 1)) + Vector3.Distance(rig.At(a + 1), rig.At(a + 2)),
                    Side = rig.At(r).X >= rig.At(l).X ? 1f : -1f,
                };
            }
        }

        public struct Pose
        {
            /// <summary>Getting up instead of sitting down.</summary>
            public bool Up;
            /// <summary>0..1 through the movement; sitting down at 1 is the seat itself.</summary>
            public float T;
            /// <summary>Seconds, for breath and the swinging legs.</summary>
            public float Time;
            /// <summary>+1 or -1: which way along the edge one turns; the feet need Tuck metres of free ground on that side.</summary>
            public float Way;
            /// <summary>Where the person comes from (edge space) and which way he looked, degrees; getting up: where he ends.</summary>
            public Vector3 From; public float FromYaw;
            /// <summary>1 in a skirt or robe: the legs go over close together, one just behind the other.</summary>
            public float Skirt;
            /// <summary>How far the legs swing, 0..1.</summary>
            public float Swing;
            /// <summary>How fast they swing, radians a second (0: a grown-up's slow 1.55).</summary>
            public float Beat;
            /// <summary>Where the seated person looks: degrees to his right, and down.</summary>
            public float LookRight, LookDown;
        }

        /// <summary>A foot or a hand: where it is, which way it points, and how much of it is held there (0 = as the clip has it).</summary>
        struct Limb { public Vector3 At, To, Pole; public float Hold; }

        static float Ease(float a, float b, float t) { t = Math.Clamp((t - a) / (b - a), 0f, 1f); return t * t * (3f - 2f * t); }
        static float Mix(float a, float b, float w) => a + (b - a) * w;
        static float Bump(float w) => (float)Math.Sin(Math.Clamp(w, 0f, 1f) * Math.PI);
        static Vector3 Ahead(float yaw) { double a = yaw * Math.PI / 180; return new Vector3((float)Math.Sin(a), 0f, (float)Math.Cos(a)); }
        static Vector3 Right(float yaw) { double a = yaw * Math.PI / 180; return new Vector3((float)Math.Cos(a), 0f, -(float)Math.Sin(a)); }

        /// <summary>Where one stands after getting up, clear of the edge.</summary>
        public static (Vector3 At, float Yaw) End(in Body b, float way) => (new Vector3(way * b.Tuck * .80f, 0f, -b.Back - .42f), way * 138f);

        /// <summary>The hips and the way the body faces, in edge space.</summary>
        public static (Vector3 Hips, float Yaw) Hips(in Body b, in Pose p)
        {
            float t = p.T, turned = p.Way * 82f;
            var seat = new Vector3(0f, b.Seat, -b.Back);
            var beside = new Vector3(-p.Way * .03f, b.Seat, -b.Back - .03f);
            if (!p.Up)
            {
                // over the feet, then down: the weight stays over them until the hand has the ground
                float k = Ease(.20f, .485f, t), back = .30f * k + .70f * k * k;
                var stand = new Vector3(beside.X + p.Way * b.Tuck * .92f, b.Hips, -b.Back - .03f);
                float come = Ease(.0f, .20f, t);
                var hips = Vector3.Lerp(new Vector3(p.From.X, b.Hips, p.From.Z), stand, come);
                hips.X = Mix(hips.X, beside.X, back);
                hips.Y = Mix(b.Hips, b.Seat, k) - .015f * Bump((t - .50f) / .09f);
                hips = Vector3.Lerp(hips, seat, Ease(.60f, .88f, t));
                hips.Y += .022f * Bump((t - .60f) / .15f) + .022f * Bump((t - .74f) / .16f);
                float yaw = Mix(p.FromYaw, turned, Ease(.02f, .22f, t));
                yaw = Mix(yaw, p.Way * 40f, Ease(.57f, .74f, t));
                yaw = Mix(yaw, 0f, Ease(.72f, .92f, t));
                return (hips, yaw);
            }
            else
            {
                float k = Ease(.52f, .80f, t), ahead = 1f - (1f - k) * (1f - k), lift = k * k * (1.6f - .6f * k);
                var (end, endYaw) = (p.From, p.FromYaw);
                float feet = beside.X + p.Way * b.Tuck * .80f;
                var hips = Vector3.Lerp(seat, beside, Ease(.10f, .44f, t));
                hips.Y += .026f * Bump((t - .11f) / .17f) + .022f * Bump((t - .28f) / .17f);
                hips.X = Mix(hips.X, feet, ahead * .94f);
                hips.Y = Mix(hips.Y, b.Hips, lift);
                hips = Vector3.Lerp(hips, new Vector3(end.X, b.Hips, end.Z), Ease(.77f, .98f, t));
                float yaw = Mix(0f, p.Way * 46f, Ease(.10f, .29f, t));
                yaw = Mix(yaw, turned, Ease(.27f, .46f, t));
                yaw = Mix(yaw, endYaw, Ease(.76f, .98f, t));
                return (hips, yaw);
            }
        }

        /// <summary>A leg lifted over the edge: q 0 on the ground, 1 hanging.</summary>
        static Vector3 Over(Vector3 ground, Vector3 hang, float q, float lift, in Body b)
        {
            float flat = Ease(.05f, .60f, q), drop = Ease(.48f, 1f, q);
            var at = Vector3.Lerp(ground, hang, flat);
            float high = b.Shin * lift;
            at.Y = Mix(Mix(ground.Y, high, Ease(0f, .34f, q)), hang.Y, drop);
            // never lower than the edge before it is past it
            at.Z += (.13f + .10f * (.46f - lift)) * Bump((q - .1f) / .9f);
            return at;
        }

        static Limb Foot(in Body b, in Pose p, float side, Vector3 clip, Vector3 clipToe, float yaw)
        {
            float t = p.T, turned = p.Way * 82f;
            // the leg next to the edge goes over first and comes back last
            bool near = side * p.Way < 0f;
            var beside = new Vector3(-p.Way * .03f, 0f, -b.Back - .03f);
            float sway = (float)Math.Sin(p.Time * (near ? 1f : .89f) * (p.Beat <= 0f ? 1.55f : p.Beat) + (near ? 0f : 1.9f)) * p.Swing;
            var hang = new Vector3(side * b.Half * 1.12f, b.Seat - b.Shin * (.975f - .03f * Math.Abs(sway)), b.Thigh * .24f + .035f + .075f * sway + .05f * p.Swing);
            var hangTo = Vector3.Normalize(new Vector3(side * .10f, -.42f - .1f * sway, 1f));
            var hangPole = new Vector3(side * .06f, .55f, 1f);
            float reach = p.Up ? .80f : 1f;
            var out82 = Ahead(turned); var right82 = Right(turned);
            var ground = beside + out82 * (b.Tuck * reach + (near ? .05f : -.03f) * (1f - p.Skirt)) + right82 * (side * b.Half * 1.05f);
            ground.Y = b.Ankle;
            var flat = new Vector3(0f, clipToe.Y, 0f);
            float open = side * 9f;
            var groundTo = Vector3.Normalize(Ahead(turned + open) * Flatness(clipToe) + flat);
            var kneeUp = out82 * .55f + new Vector3(0f, 1f, 0f) + right82 * (side * .10f);
            if (!p.Up)
            {
                // two steps while turning
                float a = near ? .015f : .095f, z = a + .125f, step = Ease(a, z, t);
                var start = p.From + Right(p.FromYaw) * clip.X + Ahead(p.FromYaw) * clip.Z; start.Y = b.Ankle;
                var at = Vector3.Lerp(start, ground, Ease(a + .018f, z - .018f, t)); at.Y += .075f * Bump((t - a) / .125f);
                var to = Vector3.Normalize(Vector3.Lerp(Ahead(p.FromYaw + open) * Flatness(clipToe) + flat, groundTo, step));
                float lag = Mix(.160f, .012f, p.Skirt), s = near ? Ease01((t - .565f - .03f * p.Skirt) / .205f) : Ease01((t - .565f - .03f * p.Skirt - lag) / .205f);
                // the heel comes up with the knee, the toes follow
                return new Limb
                {
                    At = s <= 0f ? at : Over(ground, hang, s, Mix(.46f, .36f, p.Skirt), b), To = Vector3.Normalize(Vector3.Lerp(to, hangTo, Ease(.15f, .85f, s))),
                    Pole = Vector3.Lerp(Vector3.Lerp(Ahead(yaw), kneeUp, Ease(.24f, .42f, t)), hangPole, Ease(.2f, .8f, s)), Hold = Ease(0f, .03f, t),
                };
            }
            else
            {
                float lag = Mix(.170f, .012f, p.Skirt), s = near ? Ease01((t - .105f - lag) / .195f) : Ease01((t - .105f) / .195f);
                var at = Over(ground, hang, 1f - s, Mix(.46f, .36f, p.Skirt), b);
                var to = Vector3.Normalize(Vector3.Lerp(hangTo, groundTo, Ease(.25f, .9f, s)));
                var pole = Vector3.Lerp(hangPole, kneeUp, Ease(.2f, .8f, s));
                pole = Vector3.Lerp(pole, Ahead(yaw), Ease(.62f, .78f, t));
                // away from the edge: the leg on the land side first
                float a = near ? .865f : .765f, step = Ease(a, a + .12f, t);
                var home = p.From + Right(p.FromYaw) * clip.X + Ahead(p.FromYaw) * clip.Z; home.Y = b.Ankle;
                if (step > 0f)
                {
                    at = Vector3.Lerp(ground, home, Ease(a + .018f, a + .102f, t)); at.Y += .07f * Bump((t - a) / .12f);
                    to = Vector3.Normalize(Vector3.Lerp(groundTo, Ahead(p.FromYaw + open) * Flatness(clipToe) + flat, step));
                }
                return new Limb { At = at, To = to, Pole = pole, Hold = 1f - Ease(.985f, 1f, t) };
            }
        }

        /// <summary>From behind to the front by way of the outer side, the short way for a wrist.</summary>
        static Vector3 Round(Vector3 behind, float side, Vector3 front, float w)
        {
            var aside = new Vector3(side, -.24f, 0f);
            return w < .5f ? Vector3.Lerp(Vector3.Normalize(behind), aside, w * 2f) : Vector3.Lerp(aside, Vector3.Normalize(front), w * 2f - 1f);
        }

        static float Ease01(float q) => Math.Clamp(q, 0f, 1f);
        static float Flatness(Vector3 v) => (float)Math.Sqrt(v.X * v.X + v.Z * v.Z);

        static Limb Hand(in Body b, in Pose p, float side, float yaw, Vector3 knee, Vector3 hip)
        {
            float t = p.T, turned = p.Way * 82f;
            bool near = side * p.Way < 0f;
            float palm = b.Arm * .155f; // the wrist over the ground when the hand lies on it
            // beside the hips, the fingers at the edge
            var rest = new Vector3(side * (b.Half + b.Arm * .22f), palm, -b.Back + b.Thigh * .13f);
            var restTo = new Vector3(side * .22f, -.24f, 1f);
            // behind the hips, on the land side
            var behind = new Vector3(-p.Way * b.Arm * .20f, palm, -b.Back - b.Arm * .20f);
            var behindTo = new Vector3(-p.Way * .55f, -.27f, -1f);
            var elbow = Right(yaw) * (side * .8f) - Ahead(yaw) + new Vector3(0f, .15f, 0f);
            var thigh = Vector3.Lerp(hip, knee, .66f) + new Vector3(0f, b.Thigh * .21f, 0f);
            var along = Vector3.Normalize(knee - hip + new Vector3(0f, -.02f, 0f));
            if (!p.Up)
            {
                if (near)
                {
                    // on the knee while going down, then to its place at the edge
                    float on = Ease(.24f, .34f, t), move = Ease(.40f, .53f, t);
                    var at = Vector3.Lerp(thigh, rest, move); at.Y += .05f * Bump(move);
                    return new Limb { At = at, To = Vector3.Lerp(along, restTo, move), Pole = elbow, Hold = on };
                }
                float down = Ease(.36f, .535f, t), over = Ease(.78f, .96f, t);
                var a = Vector3.Lerp(behind, rest, over); a.Y += .09f * Bump(over);
                return new Limb { At = a, To = Round(behindTo, side, restTo, over), Pole = elbow, Hold = down };
            }
            else
            {
                if (near)
                {
                    float move = Ease(.42f, .54f, t);
                    var at = Vector3.Lerp(rest, thigh, move); at.Y += .05f * Bump(move);
                    return new Limb { At = at, To = Vector3.Lerp(restTo, along, move), Pole = elbow, Hold = 1f - Ease(.66f, .82f, t) };
                }
                float back = Ease(.0f, .13f, t);
                var a = Vector3.Lerp(rest, behind, back); a.Y += .07f * Bump(back);
                return new Limb { At = a, To = Round(behindTo, side, restTo, 1f - back), Pole = elbow, Hold = 1f - Ease(.555f, .72f, t) };
            }
        }

        /// <summary>
        /// Puts the figure, standing in its idle clip, into the movement. The person's own space has its origin under the hips and looks along
        /// the returned yaw: place the figure there first (edge space), its feet at the height of the ground.
        /// </summary>
        public static void Apply(IPoseRig rig, in Pose p, in Body b)
        {
            var (hips, yaw) = Hips(b, p);
            var ahead = Ahead(yaw); var right = Right(yaw);
            Vector3 In(Vector3 v) => new Vector3(Vector3.Dot(v, right), v.Y, Vector3.Dot(v, ahead));
            Vector3 Local(Vector3 v) => In(new Vector3(v.X - hips.X, v.Y, v.Z - hips.Z));
            const int thighR = FloorPoses.RightThigh, thighL = FloorPoses.LeftThigh;
            var middle = (rig.At(thighR) + rig.At(thighL)) / 2f;
            var clip = new[] { rig.At(thighR + 2) - new Vector3(middle.X, 0f, middle.Z), rig.At(thighL + 2) - new Vector3(middle.X, 0f, middle.Z) };
            var toe = new[] { Vector3.Normalize(rig.At(thighR + 3) - rig.At(thighR + 2)), Vector3.Normalize(rig.At(thighL + 3) - rig.At(thighL + 2)) };
            float inIt = p.Up ? 1f - Ease(.94f, 1f, p.T) : Ease(0f, .06f, p.T);
            rig.Shift(new Vector3(-middle.X * inIt, hips.Y - middle.Y, -middle.Z * inIt));

            // the trunk: forward over the feet when the hips leave or meet the ground, back when the legs go over
            float t = p.T, bow, side;
            float breath = (float)Math.Sin(p.Time * 1.3f);
            if (!p.Up)
            {
                bow = 36f * Bump((t - .20f) / .36f) - 13f * Bump((t - .56f) / .20f) - 9f * Bump((t - .72f) / .20f) + 9f * Ease(.84f, 1f, t);
                side = 9f * Bump((t - .34f) / .40f);
            }
            else
            {
                bow = 9f * (1f - Ease(0f, .14f, t)) - 15f * Bump((t - .09f) / .21f) - 9f * Bump((t - .27f) / .20f) + 47f * Bump((t - .43f) / .37f);
                side = 10f * Bump((t - .06f) / .50f);
            }
            bow += .7f * breath * (p.Up ? 0f : Ease(.9f, 1f, t));
            Tilt(rig, FloorPoses.Spine, FloorPoses.Shoulders, bow * .60f, -p.Way * side * .6f);
            Tilt(rig, FloorPoses.Shoulders, FloorPoses.Neck, bow * .40f, -p.Way * side * .4f);
            // the eyes: on the ground while feet and hands look for their places, then out over the water
            float look = p.Up ? -.55f * bow + 14f * Bump((t - .08f) / .42f) : -.55f * bow + 17f * Bump((t - .04f) / .80f) + 4f * Ease(.9f, 1f, t);
            FloorPoses.Lean(rig, FloorPoses.Neck, FloorPoses.Head, look * .4f);
            var face = new Vector3(0f, 0f, 1f);
            rig.Aim(FloorPoses.Head, face, FloorPoses.Turn(face, look * .6f, 0f));

            for (int i = 0; i < 2; i++)
            {
                int j = i == 0 ? thighR : thighL;
                float s = i == 0 ? b.Side : -b.Side;
                var foot = Foot(b, p, s, clip[i], toe[i], yaw);
                Put(rig, j, Local(foot.At), In(foot.Pole), In(foot.To), foot.Hold);
            }
            // the trunk goes with a hand that would not reach its place
            var trunk = rig.At(FloorPoses.Neck) - rig.At(FloorPoses.Spine);
            float low = 1f - Ease(b.Seat + b.Shin * .06f, b.Seat + b.Shin * .9f, hips.Y);
            for (int round = 0; round < 6; round++)
                for (int i = 0; i < 2; i++)
                {
                    int j = i == 0 ? thighR : thighL, arm = i == 0 ? FloorPoses.RightArm : FloorPoses.LeftArm;
                    Vector3 World(Vector3 v) => new Vector3(hips.X, 0f, hips.Z) + right * v.X + ahead * v.Z + new Vector3(0f, v.Y, 0f);
                    var hand = Hand(b, p, i == 0 ? b.Side : -b.Side, yaw, World(rig.At(j + 1)), World(rig.At(j)));
                    Vector3 to = Local(hand.At) - rig.At(arm), from = rig.At(arm) - rig.At(FloorPoses.Spine);
                    float need = (to.Length() - b.Arm * .985f) * Ease(.2f, 1f, hand.Hold) * low;
                    if (need <= 0f) continue;
                    rig.Aim(FloorPoses.Spine, from, from + Vector3.Normalize(to) * Math.Min(need * 1.1f, b.Arm * .2f));
                }
            // and the head stays up
            var leans = rig.At(FloorPoses.Neck) - rig.At(FloorPoses.Spine);
            rig.Aim(FloorPoses.Neck, leans, Vector3.Lerp(leans, trunk, .75f));
            // seated, the head is level whatever the trunk does, and looks where the person looks
            float seated = p.Up ? 0f : Ease(.84f, 1f, t);
            if (seated > 0f)
            {
                double aside = p.LookRight * Math.PI / 180, below = (p.LookDown + 3f) * Math.PI / 180;
                var eyes = new Vector3((float)(Math.Sin(aside) * Math.Cos(below)), -(float)Math.Sin(below), (float)(Math.Cos(aside) * Math.Cos(below)));
                foreach ((int bone, float share) in new[] { (FloorPoses.Neck, .4f), (FloorPoses.Head, 1f) })
                {
                    var now = Vector3.Normalize(rig.With(FloorPoses.Head, Vector3.UnitZ) - rig.At(FloorPoses.Head));
                    rig.Aim(bone, now, Vector3.Normalize(Vector3.Lerp(now, eyes, seated * share)));
                }
            }
            for (int i = 0; i < 2; i++)
            {
                int j = i == 0 ? thighR : thighL, arm = i == 0 ? FloorPoses.RightArm : FloorPoses.LeftArm;
                float s = i == 0 ? b.Side : -b.Side;
                Vector3 World(Vector3 v) => new Vector3(hips.X, 0f, hips.Z) + right * v.X + ahead * v.Z + new Vector3(0f, v.Y, 0f);
                var hand = Hand(b, p, s, yaw, World(rig.At(j + 1)), World(rig.At(j)));
                if (hand.Hold <= 0f) continue;
                Put(rig, arm, Local(hand.At), In(hand.Pole), In(hand.To), hand.Hold);
                FloorPoses.Roll(rig, i, new Vector3(0f, -1f, 0f), hand.Hold);
            }
        }

        /// <summary>Two limbs and the end of them; the joint starts out where the clip has it, so nothing jumps.</summary>
        static void Put(IPoseRig rig, int first, Vector3 at, Vector3 pole, Vector3 to, float hold)
        {
            if (hold <= 0f) return;
            Vector3 a = rig.At(first), m = rig.At(first + 1), e = rig.At(first + 2), along = Vector3.Normalize(rig.At(first + 3) - e);
            var now = FloorPoses.Flat(m - a, Vector3.Normalize(e - a));
            if (now.LengthSquared() > 1e-6f) now = Vector3.Normalize(now);
            FloorPoses.Reach(rig, first, first + 1, first + 2, Vector3.Lerp(e, at, hold), Vector3.Lerp(now, Vector3.Normalize(pole), hold));
            FloorPoses.Aim(rig, first + 2, first + 3, Vector3.Lerp(along, Vector3.Normalize(to), hold));
        }

        /// <summary>Leans a part of the trunk forward and to the side (degrees; side + = to +X).</summary>
        static void Tilt(IPoseRig rig, int bone, int next, float forward, float side)
        {
            var v = rig.At(next) - rig.At(bone);
            if (v.LengthSquared() <= 1e-6f) return;
            var to = Vector3.Transform(Vector3.Transform(v, Quaternion.CreateFromAxisAngle(Vector3.UnitX, forward * (float)Math.PI / 180f)),
                Quaternion.CreateFromAxisAngle(Vector3.UnitZ, -side * (float)Math.PI / 180f));
            rig.Aim(bone, v, to);
        }
    }
}
