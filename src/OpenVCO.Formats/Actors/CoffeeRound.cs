using System;
using System.Collections.Generic;
using System.Numerics;

namespace OpenVCO.Formats.Actors
{
    /// <summary>
    /// Three men round a water pipe on a carpet (docs/city-life.md "Pipes and water pipes"): where they sit and where the things stand. The
    /// middle of the carpet is the origin, +Z looks to the street, the wall is behind. Two smoke, each with a hose of his own and by
    /// turns, the third has coffee.
    /// </summary>
    public static class CoffeeRound
    {
        /// <summary>Half of the ground it needs: to the sides, back and front (m).</summary>
        public const float Aside = 1.34f, Deep = .92f;

        public static readonly Vector3 Pipe = new Vector3(0f, 0f, .34f);

        /// <summary>Place and yaw (degrees) of each man: with his back to the wall, on the left and on the right of the pipe.</summary>
        public static readonly IReadOnlyList<(Vector3 At, float Yaw)> Seats = new[]
        {
            (new Vector3(0f, 0f, -.46f), 0f), (new Vector3(-.80f, 0f, .26f), 84f), (new Vector3(.80f, 0f, .24f), -83f),
        };

        /// <summary>What stands and lies there besides the men; a "carpet" is one of the carpets, a "narghile" one of the water pipes.</summary>
        public static readonly IReadOnlyList<(string Name, Vector3 At, float Yaw)> Things = new[]
        {
            ("carpet", Vector3.Zero, 90f), ("narghile", Pipe, 0f), ("coffee-tray", new Vector3(.04f, 0f, .655f), 205f),
            ("bolster", new Vector3(-.72f, 0f, -.60f), -14f), ("bolster", new Vector3(.74f, 0f, -.60f), 12f),
        };

        public static string Which(string name, int n) => name == "carpet" || name == "narghile" ? name + "-" + (n % 2 + 1) : name;

        /// <summary>Which man has a hose: his port on the pipe looks at him.</summary>
        public static bool Smokes(int seat) => seat < 2;
        public static float PortYaw(int seat) => seat == 0 ? (float)Math.PI : (float)Math.PI * -.5f;

        /// <summary>Seconds of one round: each of the two draws once, the third drinks between them.</summary>
        public const float Round = 27f;

        /// <summary>What the man on that seat does at that second.</summary>
        public static Smoking.Moment Do(int seat, float time)
        {
            float t = time % Round - (seat == 0 ? 1f : seat == 1 ? 14.5f : 8.5f);
            if (seat < 2) return Smoking.At(t);
            // a sip: up, tipped, down
            var m = new Smoking.Moment();
            if (t <= 0f || t >= 5f) return m;
            m.Lift = Smoking.Soft(t / 1.5f) * (1f - Smoking.Soft((t - 3.4f) / 1.6f));
            m.Draw = Smoking.Soft((t - 1.4f) / .6f) * (1f - Smoking.Soft((t - 2.7f) / .6f));
            return m;
        }

        /// <summary>The belly of the water pipe, for the hoses.</summary>
        public static readonly Hose.Limb Belly = new Hose.Limb(Pipe + new Vector3(0f, .08f, 0f), Pipe + new Vector3(0f, .15f, 0f), .108f);

        /// <summary>The legs of a seated man as the hose meets them, with the robe that lies over both knees; lift: FloorPoses.Pose.Lift, the
        /// more of it the thicker the robe.</summary>
        public static void Limbs(IPoseRig rig, float lift, List<Hose.Limb> into, Func<Vector3, Vector3> toWorld)
        {
            float r = .098f + .35f * lift;
            Vector3 hips = default, knees = default, ankles = default;
            foreach (int b in new[] { FloorPoses.RightThigh, FloorPoses.LeftThigh })
            {
                into.Add(new Hose.Limb(toWorld(rig.At(b)), toWorld(rig.At(b + 1)), r));
                into.Add(new Hose.Limb(toWorld(rig.At(b + 1)), toWorld(rig.At(b + 2)), r * .8f));
                hips += rig.At(b) / 2f; knees += rig.At(b + 1) / 2f; ankles += rig.At(b + 2) / 2f;
            }
            into.Add(new Hose.Limb(toWorld(hips), toWorld(knees), r));
            into.Add(new Hose.Limb(toWorld(knees), toWorld(ankles), r * .8f));
            into.Add(new Hose.Limb(toWorld(rig.At(FloorPoses.RightThigh + 1)), toWorld(rig.At(FloorPoses.LeftThigh + 1)), r));
        }
    }
}
