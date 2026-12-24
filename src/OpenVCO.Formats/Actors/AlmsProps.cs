using System;
using System.Collections.Generic;
using System.Numerics;

namespace OpenVCO.Formats.Actors
{
    /// <summary>
    /// What beggars, monks and worshippers have with them: bowls, a cap, a cloth, mats, beads, a staff, a dervish's felt hat. OpenVCO's own
    /// small shapes, built here and drawn by the client with the surfaces of the town goods (docs/city-life.md "Beggars, monks and
    /// worshippers"); they are no items and have no item model ids. Metres, +Y up, the origin on the ground or in the grip.
    /// </summary>
    public static class AlmsProps
    {
        /// <summary>One surface of a shape: the name of the client's tile or of a picture of WovenArt, corners, texture coordinates and triangles (clockwise from outside).</summary>
        public sealed class Part
        {
            public Part(string tile) { Tile = tile; }
            public string Tile { get; }
            public readonly List<Vector3> P = new List<Vector3>();
            public readonly List<Vector2> UV = new List<Vector2>();
            public readonly List<int> T = new List<int>();
        }

        public static readonly IReadOnlyList<string> Names = new[]
        {
            "bowl-wood", "bowl-clay", "bowl-brass", "bowl-iron", "bowl-lacquer", "bowl-gourd", "bowl-carried", "basket", "cap", "cloth",
            "mat-a", "mat-b", "rug-1", "rug-2", "rug-3", "rug-4", "rug-5", "rosary", "beads", "staff", "felt-cap",
        };

        /// <summary>Lies on the ground before the person.</summary>
        public static bool Before(string name) => name == "cap" || name == "cloth" || name == "basket" || name.StartsWith("bowl-", StringComparison.Ordinal) && name != "bowl-carried";
        public static bool Under(string name) => name.StartsWith("mat", StringComparison.Ordinal) || name.StartsWith("rug", StringComparison.Ordinal);
        /// <summary>The people's data only say "mat" or "rug": which of them the n-th who has one in this place gets, so that neighbours never
        /// have the same rug. Any other name stays as it is.</summary>
        public static string Which(string name, int n) => name == "rug" ? "rug-" + (n % 5 + 1) : name == "mat" ? (n % 2 == 0 ? "mat-a" : "mat-b") : name;
        /// <summary>Hangs from a hand.</summary>
        public static bool InHand(string name) => name == "rosary" || name == "beads";

        /// <summary>How far before the person it lies (m), clear of the knees.</summary>
        public static float Ahead(FloorPoses.Legs legs) => legs == FloorPoses.Legs.Kneel ? .46f : legs == FloorPoses.Legs.Heels ? .74f : .70f;

        /// <summary>How thick what one kneels on is (m).</summary>
        public const float MatHeight = .018f;

        /// <summary>The shape, or null for an unknown name.</summary>
        public static List<Part>? Make(string name)
        {
            var s = new Shape();
            switch (name)
            {
                case "bowl-wood": Bowl(s, "Handle", .105f, .072f, .045f); break;
                case "bowl-clay": Bowl(s, "Clay", .10f, .066f, .045f); break;
                case "bowl-brass": Bowl(s, "Brass", .11f, .062f, .05f); break;
                case "bowl-lacquer": Bowl(s, "Ink", .095f, .082f, .045f); break;
                case "bowl-gourd": Bowl(s, "Rind", .11f, .082f, .02f); break;
                case "bowl-iron":
                    // the round alms bowl of a monk, drawn in at the rim
                    s.Turn("Ink", Vector3.Zero, 20, (0f, 0f), (0f, .05f), (.02f, .088f), (.06f, .11f), (.10f, .105f), (.13f, .084f), (.136f, .08f), (.128f, .078f), (.09f, .092f), (.05f, .09f), (.03f, 0f));
                    break;
                case "bowl-carried":
                    s.Turn("Ink", new Vector3(0f, -.07f, 0f), 18, (0f, 0f), (0f, .05f), (.02f, .088f), (.06f, .11f), (.10f, .105f), (.13f, .088f));
                    s.Turn("Handle", new Vector3(0f, .06f, 0f), 18, (0f, .09f), (.012f, .088f), (.022f, .03f), (.022f, 0f));
                    break;
                case "basket":
                    s.Turn("Straw", Vector3.Zero, 18, (0f, 0f), (0f, .085f), (.03f, .115f), (.065f, .135f), (.072f, .135f), (.068f, .125f), (.03f, .105f), (.016f, 0f));
                    break;
                case "cap":
                    // a soft cap laid upside down, its brim sunk to one side
                    s.Turn("Leather", Vector3.Zero, 18, p => new Vector3(p.X * 1.12f, p.Y * (1f + 1.2f * p.X + .05f * (float)Math.Sin(p.Z * 40f)), p.Z * .94f),
                        (0f, 0f), (.004f, .07f), (.03f, .105f), (.065f, .118f), (.07f, .122f), (.062f, .11f), (.028f, .092f), (.014f, 0f));
                    break;
                case "cloth": Cloth(s); break;
                case "mat-a": Woven(s, name, .36f, .36f, -.10f, .003f, 0); break;
                case "mat-b": Woven(s, name, .37f, .35f, -.10f, .004f, 0); break;
                case "rug-1": case "rug-2": case "rug-3": case "rug-4": case "rug-5":
                    Woven(s, name, .355f + .004f * (name[4] - '3'), .64f - .008f * (name[4] - '3'), .12f, .0045f, 38);
                    break;
                case "rosary": Loop(s, "Handle", 22, .066f, .0062f, true); break;
                case "beads": Loop(s, "Handle", 27, .078f, .0075f, false); break;
                case "staff":
                    // one metre from the foot up: stretched to who carries it (HandHolds.Fit)
                    s.Turn("Handle", Vector3.Zero, 8, p => p + new Vector3(.004f * (float)Math.Sin(p.Y * 9f), 0f, .003f * (float)Math.Sin(p.Y * 6.5f + 1f)),
                        (0f, 0f), (0f, .012f), (.25f, .013f), (.5f, .0135f), (.75f, .014f), (.93f, .015f), (.985f, .019f), (1f, .012f), (1f, 0f));
                    break;
                case "felt-cap":
                    // the tall honey-coloured felt hat of the Mevlevi
                    s.Turn("Felt", Vector3.Zero, 20, (-.05f, .098f), (.02f, .098f), (.12f, .090f), (.20f, .080f), (.226f, .068f), (.236f, .04f), (.239f, 0f));
                    break;
                default: return SmokeProps.Make(name);
            }
            return s.Parts;
        }

        static void Bowl(Shape s, string tile, float r, float h, float foot)
            => s.Turn(tile, Vector3.Zero, 20, (0f, 0f), (0f, foot), (.006f, foot + .004f), (h * .35f, r * .78f), (h * .75f, r * .96f), (h, r), (h + .002f, r - .004f), (h * .97f, r - .009f), (h * .7f, r * .87f), (h * .4f, r * .68f), (h * .2f, 0f));

        /// <summary>Something woven lying flat, drawn by WovenArt: its edges run a little unevenly, and the warps hang out at both ends.</summary>
        internal static void Woven(Shape s, string name, float halfWidth, float halfLength, float ahead, float uneven, int fringe)
        {
            int nx = halfWidth > .6f ? 14 : 8, nz = halfLength > 1f ? 22 : fringe > 0 ? 14 : 8, seed = name[name.Length - 1];
            var part = s.On(name);
            float Wave(float a, float k) => uneven * ((float)Math.Sin(a * 17f + seed * k) + .5f * (float)Math.Sin(a * 41f + seed));
            Vector3 At(float u, float v, float y)
            {
                float x = (u - .5f) * 2f, z = (v - .5f) * 2f;
                return new Vector3(x * (halfWidth + Wave(z * .6f, 1.3f + x)), y, ahead + z * (halfLength + Wave(x * .5f, 2.1f + z)));
            }
            int first = part.P.Count;
            for (int j = 0; j <= nz + 2; j++)
                for (int i = 0; i <= nx + 2; i++)
                {
                    // the outermost ring is the edge going down to the floor
                    float u = Math.Clamp((i - 1f) / nx, 0f, 1f), v = Math.Clamp((j - 1f) / nz, 0f, 1f);
                    bool rim = i == 0 || j == 0 || i == nx + 2 || j == nz + 2;
                    var p = At(u, v, rim ? .001f : MatHeight * .72f + .0025f * (float)Math.Sin(u * 9f + seed) * (float)Math.Sin(v * 13f));
                    if (i == 0) p.X -= .004f; else if (i == nx + 2) p.X += .004f;
                    if (j == 0) p.Z -= .004f; else if (j == nz + 2) p.Z += .004f;
                    part.P.Add(p);
                    part.UV.Add(new Vector2(u, v));
                }
            int row = nx + 3;
            for (int j = 0; j < nz + 2; j++)
                for (int i = 0; i < nx + 2; i++)
                {
                    int a = first + j * row + i;
                    part.T.AddRange(new[] { a, a + row, a + row + 1, a, a + row + 1, a + 1 });
                }
            for (int end = 0; end < 2; end++)
                for (int i = 0; i < fringe; i++)
                {
                    // knotted bundles of warps, no two quite alike; the picture's first rows are bare warp
                    float u = (i + .5f) / fringe, w = .0062f, lean = .010f * (float)Math.Sin(i * 2.7f + seed + end), far = .042f + .011f * (float)Math.Sin(i * 5.1f + seed * 3f + end * 2f);
                    float outward = end == 0 ? -1f : 1f;
                    var root = At(u, end, .007f);
                    var tip = root + new Vector3(lean, -.0045f, outward * far);
                    int k = part.P.Count;
                    part.P.Add(root + new Vector3(-w, 0f, 0f)); part.P.Add(root + new Vector3(w, 0f, 0f));
                    part.P.Add(tip + new Vector3(w * .55f, 0f, 0f)); part.P.Add(tip + new Vector3(-w * .55f, 0f, 0f));
                    for (int c = 0; c < 4; c++) part.UV.Add(new Vector2(u, end == 0 ? .004f : .996f));
                    part.T.AddRange(end == 0 ? new[] { k, k + 1, k + 2, k, k + 2, k + 3 } : new[] { k, k + 3, k + 2, k, k + 2, k + 1 });
                }
        }

        /// <summary>A worn rag, crumpled, with a few small coins on its flat middle.</summary>
        static void Cloth(Shape s)
        {
            const int n = 10; const float half = .125f;
            var part = s.On("rag");
            int first = part.P.Count;
            for (int j = 0; j <= n; j++)
                for (int i = 0; i <= n; i++)
                {
                    float u = i / (float)n, v = j / (float)n, x = (u - .5f) * 2f * half, z = (v - .5f) * 2f * half;
                    float edge = Math.Max(Math.Abs(u - .5f), Math.Abs(v - .5f)) * 2f, fold = Math.Max(0f, edge - .3f) / .7f;
                    float y = .004f + fold * (.020f * (float)Math.Abs(Math.Sin(x * 41f + z * 27f)) + .012f * (float)Math.Abs(Math.Sin(z * 63f - x * 31f))) * (edge > .95f ? .35f : 1f);
                    // the corners are drawn in, the border runs unevenly
                    float draw = 1f - .16f * Math.Abs(u - .5f) * Math.Abs(v - .5f) * 4f;
                    part.P.Add(new Vector3(x * draw + fold * .014f * (float)Math.Sin(z * 37f + 1f), y, z * draw + fold * .014f * (float)Math.Sin(x * 43f)));
                    part.UV.Add(new Vector2(u, v));
                }
            for (int j = 0; j < n; j++)
                for (int i = 0; i < n; i++)
                {
                    int a = first + j * (n + 1) + i, b = a + 1, c = a + n + 1, d = c + 1;
                    part.T.AddRange(new[] { a, c, d, a, d, b });
                }
            foreach (var (x, z, r) in new[] { (-.022f, .012f, .012f), (.018f, .020f, .011f), (.006f, -.022f, .013f) })
                s.Turn("Coin", new Vector3(x, .0045f, z), 10, (0f, r), (.0025f, r), (.0025f, 0f));
        }

        /// <summary>A string of beads hanging from the hand at the origin, in the XY plane; the knot, or a small cross, below.</summary>
        static void Loop(Shape s, string tile, int beads, float r, float bead, bool cross)
        {
            float tall = r * 1.55f;
            for (int i = 0; i < beads; i++)
            {
                double a = 2 * Math.PI * i / beads;
                var at = new Vector3(r * .62f * (float)Math.Sin(a), -tall + tall * (float)Math.Cos(a), 0f);
                float q = i % 9 == 0 ? bead * 1.35f : bead;
                s.Turn(tile, at, 6, (-q, 0f), (-q * .55f, q * .83f), (q * .55f, q * .83f), (q, 0f));
            }
            float low = -2f * tall - bead;
            if (cross)
            {
                s.Box("Handle", new Vector3(0f, low - .028f, 0f), .0075f, .05f, .005f);
                s.Box("Handle", new Vector3(0f, low - .020f, 0f), .030f, .0075f, .005f);
            }
            else s.Turn("Wax", new Vector3(0f, low - .03f, 0f), 6, (-.025f, .009f), (.01f, .006f), (.022f, 0f));
        }

        internal sealed class Shape
        {
            public readonly List<Part> Parts = new List<Part>();

            public Part On(string tile)
            {
                foreach (var p in Parts) if (p.Tile == tile) return p;
                var made = new Part(tile);
                Parts.Add(made);
                return made;
            }

            public void Turn(string tile, Vector3 centre, int sides, params (float Y, float R)[] profile) => Turn(tile, centre, sides, p => p, profile);

            /// <summary>A silhouette turned about Y, from the bottom outside up over the rim and down inside.</summary>
            public void Turn(string tile, Vector3 centre, int sides, Func<Vector3, Vector3> bend, params (float Y, float R)[] profile)
            {
                var part = On(tile);
                int first = part.P.Count;
                for (int j = 0; j < profile.Length; j++)
                    for (int i = 0; i <= sides; i++)
                    {
                        double a = 2 * Math.PI * i / sides;
                        part.P.Add(centre + bend(new Vector3((float)Math.Sin(a) * profile[j].R, profile[j].Y, (float)Math.Cos(a) * profile[j].R)));
                        part.UV.Add(new Vector2(i / (float)sides, j / (profile.Length - 1f)));
                        if (i == 0 || j == 0) continue;
                        int k = part.P.Count - 1, prev = k - sides - 1;
                        if (profile[j - 1].R > 0f) part.T.AddRange(new[] { prev - 1, prev, k });
                        if (profile[j].R > 0f) part.T.AddRange(new[] { prev - 1, k, k - 1 });
                    }
            }

            /// <summary>A round rod along a line of points, closed at both ends.</summary>
            public void Tube(string tile, IReadOnlyList<Vector3> line, IReadOnlyList<float> radius, int sides)
            {
                var part = On(tile);
                int first = part.P.Count, n = line.Count;
                var across = Vector3.Zero;
                for (int j = 0; j < n; j++)
                {
                    var along = Vector3.Normalize(line[Math.Min(n - 1, j + 1)] - line[Math.Max(0, j - 1)]);
                    if (j == 0) across = Math.Abs(along.Y) > .9f ? Vector3.UnitX : Vector3.UnitY;
                    across = Vector3.Normalize(across - along * Vector3.Dot(across, along));
                    var other = Vector3.Cross(along, across);
                    for (int i = 0; i <= sides; i++)
                    {
                        double a = 2 * Math.PI * i / sides;
                        part.P.Add(line[j] + (across * (float)Math.Cos(a) + other * (float)Math.Sin(a)) * radius[j]);
                        part.UV.Add(new Vector2(i / (float)sides, j / (n - 1f)));
                        if (i == 0 || j == 0) continue;
                        int k = part.P.Count - 1, prev = k - sides - 1;
                        part.T.AddRange(new[] { prev - 1, k, prev, prev - 1, k - 1, k });
                    }
                }
                for (int end = 0; end < 2; end++)
                {
                    int ring = first + (end == 0 ? 0 : (n - 1) * (sides + 1)), c = part.P.Count;
                    part.P.Add(line[end == 0 ? 0 : n - 1]); part.UV.Add(new Vector2(.5f, .5f));
                    for (int i = 0; i < sides; i++) part.T.AddRange(end == 0 ? new[] { c, ring + i, ring + i + 1 } : new[] { c, ring + i + 1, ring + i });
                }
            }

            public void Box(string tile, Vector3 c, float w, float h, float d)
            {
                var x = new Vector3(w / 2f, 0f, 0f); var y = new Vector3(0f, h / 2f, 0f); var z = new Vector3(0f, 0f, d / 2f);
                Side(tile, c + z, -x, y); Side(tile, c - z, x, y); Side(tile, c + x, z, y); Side(tile, c - x, -z, y); Side(tile, c + y, x, z); Side(tile, c - y, x, -z);
            }

            void Side(string tile, Vector3 o, Vector3 u, Vector3 v)
            {
                var part = On(tile);
                int k = part.P.Count;
                part.P.Add(o - u - v); part.P.Add(o - u + v); part.P.Add(o + u + v); part.P.Add(o + u - v);
                part.UV.Add(new Vector2(0f, 0f)); part.UV.Add(new Vector2(0f, 1f)); part.UV.Add(new Vector2(1f, 1f)); part.UV.Add(new Vector2(1f, 0f));
                part.T.AddRange(new[] { k, k + 1, k + 2, k, k + 2, k + 3 });
            }
        }
    }
}
