using System;
using System.Collections.Generic;
using System.Numerics;

namespace OpenVCO.Formats.Actors
{
    /// <summary>Finds the mouth on the head of a 0.70 figure, so that a cup or the mouthpiece of a pipe reaches it (OpenVCO's own measuring).</summary>
    public static class Faces
    {
        /// <summary>How far before the head's bone the front of the face lies on the middle line at that height, or null; nothing beyond far counts
        /// (the brim of a hat). corners: triangles, three corners each, the figure at rest, +Y up, +Z ahead.</summary>
        public static float? Front(IReadOnlyList<Vector3> corners, Vector3 head, float height, float far = .19f)
        {
            float x = head.X, y = head.Y + height;
            float? best = null;
            for (int i = 0; i + 2 < corners.Count; i += 3)
            {
                Vector3 a = corners[i], b = corners[i + 1], c = corners[i + 2];
                float area = (b.X - a.X) * (c.Y - a.Y) - (c.X - a.X) * (b.Y - a.Y);
                if (Math.Abs(area) < 1e-9f) continue;
                float u = ((b.X - x) * (c.Y - y) - (c.X - x) * (b.Y - y)) / area, v = ((c.X - x) * (a.Y - y) - (a.X - x) * (c.Y - y)) / area, w = 1f - u - v;
                if (u < -1e-4f || v < -1e-4f || w < -1e-4f) continue;
                float z = u * a.Z + v * b.Z + w * c.Z - head.Z;
                if (z < far && (!best.HasValue || z > best)) best = z;
            }
            return best;
        }

        /// <summary>The middle of the lips, or null when there is no face.</summary>
        public static Vector3? Lips(IReadOnlyList<Vector3> corners, Vector3 head)
        {
            float nose = 0f, tip = float.MinValue;
            for (float h = -.10f; h <= .08f; h += .004f)
                if (Front(corners, head, h) is float z && z - .09f * h > tip) { tip = z - .09f * h; nose = h; }
            if (tip < .05f) return null;
            float at = nose - .032f;
            return Front(corners, head, at) is float front ? head + new Vector3(0f, at, front) : (Vector3?)null;
        }

        /// <summary>The lips of the townsmen who may smoke, from their head bone: up and ahead in millimetres. Found with Lips and looked at one by one;
        /// who is missing here has a face it does not find (a low hat, a stoop), a monk's look, something in the hand, or a hand that does not close round a stem. The 3206xxx and
        /// 3207xxx people are the 3205xxx ones in other clothes.</summary>
        static readonly Dictionary<int, (int Up, int Ahead)> Known = new Dictionary<int, (int, int)>
        {
            { 3201003, (0, 118) }, { 3201005, (4, 113) }, { 3201006, (12, 108) }, { 3201012, (16, 117) }, { 3201013, (-4, 134) }, { 3201014, (8, 104) },
            { 3201016, (16, 120) }, { 3201023, (16, 103) }, { 3201032, (16, 123) }, { 3201053, (-48, 134) }, { 3201054, (-52, 129) },
            { 3201062, (44, 124) }, { 3201063, (-16, 136) }, { 3201064, (32, 129) }, { 3201065, (24, 110) }, { 3201069, (20, 116) }, { 3201070, (44, 114) },
            { 3201071, (40, 136) }, { 3201072, (32, 127) }, { 3201073, (36, 127) }, { 3201074, (32, 133) }, { 3201077, (36, 102) }, { 3201078, (40, 102) },
            { 3201080, (-80, 87) }, { 3201081, (40, 102) }, { 3201083, (40, 98) }, { 3201084, (36, 103) }, { 3202001, (44, 105) }, { 3202003, (4, 98) },
            { 3202005, (16, 107) }, { 3202008, (0, 79) }, { 3202009, (20, 97) }, { 3202010, (-12, 127) }, { 3202011, (4, 77) }, { 3202012, (16, 99) },
            { 3202021, (8, 95) }, { 3202022, (0, 110) }, { 3202023, (0, 110) }, { 3202027, (12, 94) }, { 3202028, (12, 94) }, { 3202029, (24, 105) },
            { 3202030, (24, 105) }, { 3202031, (8, 100) }, { 3202043, (4, 108) }, { 3203001, (20, 141) }, { 3203003, (20, 99) },
            { 3203009, (-4, 103) }, { 3203011, (24, 97) }, { 3205001, (20, 108) }, { 3205002, (20, 120) },
            { 3205003, (24, 121) }, { 3205006, (4, 153) }, { 3205007, (24, 121) }, { 3205009, (-4, 103) }, { 3205010, (-4, 103) }, { 3205011, (-4, 103) },
            { 3205014, (4, 109) }, { 3205017, (20, 125) }, { 3205018, (32, 110) }, { 3205020, (-12, 152) }, { 3205029, (4, 116) }, { 3205035, (-4, 124) },
            { 3205036, (28, 156) }, { 3205037, (16, 137) }, { 3205039, (16, 136) }, { 3205043, (0, 110) }, { 3205044, (16, 126) },
        };

        public static IEnumerable<int> Smokers => Known.Keys;

        /// <summary>Turbans with a cap painted into their middle: from above it looks like a hole, so these men are not picked for places where
        /// one looks down on them for long.</summary>
        public static bool PaintedCap(int model) => model is 3202022 or 3202023 or 3202027 or 3202028 or 3202029 or 3202030 or 3202031;

        /// <summary>The lips from the head bone, in the figure's space at rest (m); false for somebody who does not smoke.</summary>
        public static bool Mouth(int model, out Vector3 lips)
        {
            int same = model / 1000 == 3206 || model / 1000 == 3207 ? 3205000 + model % 1000 : model;
            bool known = Known.TryGetValue(same, out var mm);
            lips = new Vector3(0f, mm.Up / 1000f, mm.Ahead / 1000f);
            return known;
        }
    }
}
