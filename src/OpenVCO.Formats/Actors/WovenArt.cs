using System;
using System.Collections.Generic;

namespace OpenVCO.Formats.Actors
{
    /// <summary>
    /// The woven things of praying people, drawn here knot by knot: five prayer rugs with a niche (after the kinds made in Anatolia: stepped
    /// arch and lamp, tree of life, columns and carnations, hooked lozenges, blossom boughs), two straw mats and a beggar's rag. All
    /// OpenVCO's own drawing, no picture was copied; no writing on any of them. The first row of the picture is the near end, where the
    /// knees are; the niche points to the far end.
    /// </summary>
    public static class WovenArt
    {
        public static readonly IReadOnlyList<string> Names = new[] { "rug-1", "rug-2", "rug-3", "rug-4", "rug-5", "mat-a", "mat-b", "rag", "carpet-1", "carpet-2", "kilim", "coal" };

        public static (int Width, int Height) Size(string name) => name.StartsWith("rug", StringComparison.Ordinal) ? (256, 512) : name.StartsWith("carpet", StringComparison.Ordinal) ? (384, 576) : name == "rag" || name == "kilim" || name == "coal" ? (128, 128) : (256, 256);

        /// <summary>False when there is no picture of that name.</summary>
        public static bool Size(string name, out int width, out int height)
        {
            bool known = false;
            foreach (string n in Names) known |= n == name;
            (width, height) = known ? Size(name) : (0, 0);
            return known;
        }

        /// <summary>RGBA, the near end first; null for an unknown name.</summary>
        public static byte[]? Draw(string name)
        {
            switch (name)
            {
                case "rug-1": return Rug(1);
                case "rug-2": return Rug(2);
                case "rug-3": return Rug(3);
                case "rug-4": return Rug(4);
                case "rug-5": return Rug(5);
                case "mat-a": return Mat(false);
                case "mat-b": return Mat(true);
                case "rag": return Rag();
                case "carpet-1": return Carpet(1);
                case "carpet-2": return Carpet(2);
                case "kilim": return Kilim();
                case "coal": return Coal();
                default: return null;
            }
        }

        // ---- colours: plant dyes, a little faded -----------------------------------------------------------------------------------

        const int Madder = 0x8E3226, Rose = 0xA9604C, Indigo = 0x2B3A58, Blue = 0x54708A, Green = 0x47583A, Sage = 0x7D8560, Ochre = 0xB08237, Straw = 0xC6A766,
            Ivory = 0xCFC0A0, Brown = 0x3B2A20, Warp = 0xB9A688;

        /// <summary>A number from 0 to 1 that is always the same for the same place.</summary>
        static float Noise(int x, int y, int seed)
        {
            uint h = (uint)(x * 374761393 + y * 668265263 + seed * 974634777);
            h = (h ^ (h >> 13)) * 1274126177u;
            return ((h ^ (h >> 16)) & 0xFFFF) / 65535f;
        }

        /// <summary>The same, flowing from place to place.</summary>
        static float Smooth(float x, float y, int seed)
        {
            int ix = (int)Math.Floor(x), iy = (int)Math.Floor(y);
            float fx = x - ix, fy = y - iy;
            fx = fx * fx * (3f - 2f * fx); fy = fy * fy * (3f - 2f * fy);
            float a = Noise(ix, iy, seed) * (1f - fx) + Noise(ix + 1, iy, seed) * fx, b = Noise(ix, iy + 1, seed) * (1f - fx) + Noise(ix + 1, iy + 1, seed) * fx;
            return a * (1f - fy) + b * fy;
        }

        static void Put(byte[] to, int at, int colour, float light, float fade)
        {
            for (int i = 0; i < 3; i++)
            {
                float c = (colour >> (16 - 8 * i)) & 255, w = (Warp >> (16 - 8 * i)) & 255;
                to[at + i] = (byte)Math.Max(0f, Math.Min(255f, (c + (w - c) * fade) * light));
            }
            to[at + 3] = 255;
        }

        // ---- rugs --------------------------------------------------------------------------------------------------------------------

        const int Wide = 128, Long = 256, Field = 33;

        static byte[] Rug(int kind)
        {
            var knots = new int[Wide * Long];
            for (int y = 0; y < Long; y++)
                for (int x = 0; x < Wide; x++) knots[y * Wide + x] = Knot(kind, x, y);
            var px = new byte[Wide * 2 * Long * 2 * 4];
            for (int y = 0; y < Long; y++)
            {
                // the dye of a new skein is never quite that of the last one
                float skein = .93f + .14f * Smooth(y / 11f, kind * 7.3f, 3) + .03f * (Noise(0, y, kind) - .5f);
                for (int x = 0; x < Wide; x++)
                {
                    float dx = (x - 63.5f) / 22f, knees = (y - 62f) / 26f, head = (y - 196f) / 20f;
                    float wear = .34f * (float)Math.Exp(-dx * dx - knees * knees) + .18f * (float)Math.Exp(-dx * dx - head * head);
                    float fade = .15f + wear * (.5f + Smooth(x / 5f, y / 5f, 11)) + .10f * Smooth(x / 17f, y / 23f, 5);
                    float light = .93f * skein * (.90f + .16f * Noise(x, y, 17)) * (.94f + .10f * Smooth(x / 9f, y / 13f, 23));
                    for (int j = 0; j < 2; j++)
                        for (int i = 0; i < 2; i++)
                            // each knot is a small bow: lit above, dark where the next row was beaten down on it
                            Put(px, ((y * 2 + j) * Wide * 2 + x * 2 + i) * 4, knots[y * Wide + x], light * (j == 0 ? .80f : 1.02f) * (i == 0 ? .95f : 1.02f), fade);
                }
            }
            return px;
        }

        static int Knot(int kind, int x, int y)
        {
            int sx = Math.Min(x, Wide - 1 - x), ey = Math.Min(y, Long - 1 - y), e = Math.Min(sx, ey - 4);
            if (ey < 4) return ey == 3 ? Brown : Ivory;                       // the flat woven ends, whose warps make the fringe
            int field = kind == 1 ? Madder : kind == 2 ? Indigo : kind == 3 ? Green : kind == 4 ? Ochre : Ivory;
            int main = kind == 1 ? Straw : kind == 2 ? Madder : kind == 3 ? Ivory : kind == 4 ? Indigo : Madder;
            int guard = kind == 1 ? Indigo : kind == 2 ? Ivory : kind == 3 ? Madder : kind == 4 ? Ivory : Green;
            if (e < 2) return kind == 2 || kind == 4 ? Madder : Indigo;
            // the border runs up the sides and along the ends; it is counted from the middle, so that both halves match
            bool side = sx <= ey - 4;
            int along = side ? Math.Abs(2 * y - Long + 1) / 2 : Math.Abs(2 * x - Wide + 1) / 2;
            if (e < 8) return Guard(kind, along, e - 2, guard);
            if (e == 8 || e == 25) return Brown;
            if (e < 25) return Main(kind, along, e - 9, main, sx < 25 && ey - 4 < 25 ? Math.Max(sx, ey - 4) - 9 : -1);
            if (e < 31) return Guard(kind + 1, along, e - 26, guard);
            if (e < Field) return Brown;
            return Middle(kind, Math.Abs(2 * x - Wide + 1) / 2, y - Field - 4, Long - 2 * (Field + 4), field);
        }

        /// <summary>The narrow stripes, six knots wide.</summary>
        static int Guard(int kind, int along, int a, int ground)
        {
            int light = ground == Ivory ? Madder : Ivory, other = ground == Indigo ? Rose : Indigo;
            switch (kind % 3)
            {
                case 0:                                                      // teeth that fit into each other
                    return along % 8 < 4 ? (a > along % 4 ? light : ground) : (a > 3 - along % 4 ? light : ground);
                case 1:                                                      // small flowers and dots
                {
                    int p = along % 10 - 5, q = 2 * a - 5;
                    if (Math.Abs(p) * 2 + Math.Abs(q) <= 1) return Ochre;
                    if (Math.Abs(p) * 2 + Math.Abs(q) <= 5) return light;
                    return Math.Abs(p) == 5 && Math.Abs(q) <= 1 ? other : ground;
                }
                default:                                                     // a slanting ribbon
                {
                    int r = (along + a) % 12;
                    return r < 4 ? light : r < 6 ? other : ground;
                }
            }
        }

        /// <summary>The wide border, sixteen knots: a flower, then a leaf or a star, and so on; a square with a star in each corner.</summary>
        static int Main(int kind, int along, int a, int ground, int corner)
        {
            int ink = ground == Ivory || ground == Straw ? Indigo : Ivory;
            if (corner >= 0 && corner < 16)
            {
                // the same distance from the corner's middle both ways gives the star its eight points
                int u = Math.Abs(2 * a - 15), v = Math.Abs(2 * corner - 15);
                if (Math.Max(u, v) == 15) return ink;
                if (u + v <= 4) return Ochre;
                if (u + v <= 13 || Math.Max(u, v) <= 7) return kind == 5 || ground == Madder ? Ivory : Madder;
                return ground;
            }
            int step = kind == 3 ? 20 : kind == 4 ? 22 : 18, cell = along / step, p = along % step - step / 2, q = 2 * a - 15;
            float d = (float)Math.Sqrt(p * p * 4 + q * q) / 2f;
            bool odd = cell % 2 == 1;
            if (kind == 4)
            {
                // hooked stars, turn about in two colours
                int m = Math.Abs(p) + Math.Abs(q) / 2;
                if (m <= 1) return Ivory;
                if (m <= 3) return odd ? Indigo : Madder;
                if (m <= 6) return odd ? Rose : Ochre;
                if (m <= 8 && (Math.Abs(p) <= 1 || Math.Abs(q) <= 2)) return Ivory;
                return Math.Abs(p) == step / 2 && Math.Abs(q) < 12 || Math.Abs(p) >= 8 && Math.Abs(q) == 11 ? Blue : ground;
            }
            if (odd && kind != 1)
            {
                // a carnation or tulip looking outwards on its stalk
                int up = 15 - a;
                if (up < 6) return p == 0 || up == Math.Abs(p) + 1 && Math.Abs(p) < 4 ? (ground == Ivory ? Green : Sage) : ground;
                int open = (up - 5) * 3 / 4 + 1;
                if (up < 13 && Math.Abs(p) <= open) return up >= 11 && (p + 40) % 3 == 0 ? ground : up < 8 ? Green : kind == 5 ? Straw : ground == Madder ? Ochre : Madder;
                return Vine(p, q, step, ground);
            }
            // a round flower of eight petals
            double turn = Math.Atan2(q / 2f, p);
            float edge = 5.1f + 1.3f * (float)Math.Cos(8 * turn);
            if (d < 1.6f) return Ochre;
            if (d < 2.7f) return ink;
            if (d < edge) return kind == 1 ? (odd ? Indigo : Madder) : kind == 5 ? Ivory : ground == Madder ? Ivory : odd ? Indigo : Rose;
            return Vine(p, q, step, ground);
        }

        /// <summary>The small leaves between the flowers.</summary>
        static int Vine(int p, int q, int step, int ground)
        {
            int off = step / 2 - Math.Abs(p), leaf = Math.Abs(Math.Abs(q) - 9);
            if (off * 2 + leaf <= 4) return ground == Ivory || ground == Straw ? Green : Sage;
            return off == 0 && Math.Abs(q) < 6 ? (ground == Madder ? Indigo : Blue) : ground;
        }

        /// <summary>The middle: x knots off the centre line (0 to 30), y up from the near end.</summary>
        static int Middle(int kind, int x, int y, int tall, int field)
        {
            int spring = tall * 60 / 100, apex = tall * 87 / 100;
            float t = (y - spring) / (float)(apex - spring);
            int half = 28;                                                    // half the width of the niche here
            if (y > spring)
                switch (kind)
                {
                    case 1: half = 28 - (y - spring) / 5 * 3; break;                                          // steps
                    case 2: half = t > 1f ? -1 : (int)(28f * (1f - t * t) * (1f - .30f * t) + (t > .8f ? 1 : 0)); break;  // a pointed arch
                    case 3: half = t > .72f ? -1 : (int)(24f * Math.Sqrt(Math.Max(0f, 1f - t * t / .52f))); break;         // a round arch on columns
                    case 4: half = 26 - (y - spring) * 26 / (apex - spring) + ((y - spring) / 3 % 2 == 0 ? 2 : 0); break; // a hooked gable
                    default: half = t > 1f ? -1 : (int)(28f * Math.Pow(1f - t, .62f)); break;                    // an onion
                }
            int line = kind == 5 ? Indigo : Ivory;
            if (y < 2 || x > 30) return line;
            if (x > half + 2 || half < 0) return Spandrel(kind, x, y - spring, field);
            if (x > half) return line;
            switch (kind)
            {
                case 1: return Lamp(x, y, spring, apex, field);
                case 2: return Tree(x, y, field);
                case 3: return Columns(x, y, spring, field);
                case 4: return Lozenges(x, y, apex, field);
                default: return Boughs(x, y, field);
            }
        }

        static int Spandrel(int kind, int x, int y, int field)
        {
            int ground = kind == 1 ? Indigo : kind == 2 ? Rose : kind == 3 ? Madder : kind == 4 ? Green : Blue;
            int row = y / 9, p = (x + (row % 2) * 5) % 10 - 5, q = y % 9 - 4, m = Math.Abs(p) + Math.Abs(q);
            if (kind == 4) return (x + y) % 9 == 0 || (x - y + 900) % 9 == 0 ? Straw : m == 0 ? Ivory : ground;
            if (m == 0) return Ochre;
            if (m == 1 || m == 2 && p != 0 && q != 0) return kind == 2 ? Indigo : Ivory;
            return m == 3 && q < 0 && p == 0 ? Sage : ground;
        }

        /// <summary>A mosque lamp on its chain, two ewers' worth of flowers at the foot.</summary>
        static int Lamp(int x, int y, int spring, int apex, int field)
        {
            int top = apex - 4, hang = spring + 2, l = y - (hang - 34);
            if (y >= hang && y < top) return x == 0 || (y % 5 == 0 && x == 1) ? Straw : field;
            if (l >= 0 && l < 34)
            {
                int r = l < 4 ? 5 - l / 2 : l < 8 ? 3 : l < 20 ? 4 + (int)(7.5 * Math.Sin((l - 8) / 12.0 * Math.PI)) : l < 28 ? 4 + (l - 20) / 2 : 8;
                if (l >= 28) return x == (34 - l) * 8 / 6 ? Straw : field;     // the three chains
                if (x == r || l == 0 || l == 27 && x < r) return x <= r ? Ivory : field;
                if (x < r)
                {
                    int m = x + Math.Abs(l - 14);
                    return m <= 2 ? Madder : m <= 4 ? Ivory : l % 6 == 0 ? Ochre : Blue;
                }
            }
            return Sprig(x - 14, y - 6, field, Ivory, Ochre) ?? (y < 44 ? Sprig(x, y - 10, field, Straw, Indigo) : null) ?? Dots(x, y, field, Rose);
        }

        static int Dots(int x, int y, int field, int dot) => x % 12 == 6 && y % 14 == 7 || (x % 12 == 5 || x % 12 == 7) && y % 14 == 7 || x % 12 == 6 && (y % 14 == 6 || y % 14 == 8) ? dot : field;

        /// <summary>A small plant with three flowers, 24 knots high, its root at 0,0.</summary>
        static int? Sprig(int x, int y, int field, int flower, int heart)
        {
            if (y < 0 || y > 30) return null;
            int a = Math.Abs(x);
            int Bloom(int cx, int cy) { int m = Math.Abs(a - cx) + Math.Abs(y - cy); return m <= 1 ? 2 : m <= 3 ? 1 : 0; }
            int b = Math.Max(Bloom(0, 26), Math.Max(Bloom(7, 18), Bloom(5, 10)));
            if (b == 2) return heart;
            if (b == 1) return flower;
            if (a == 0 && y < 24 || a == (y - 8) * 7 / 9 && y >= 8 && y < 17 || a == (y - 3) && y < 9 && y > 3) return field == Green ? Straw : Sage;
            return null;
        }

        /// <summary>The tree of life: a stem to the top of the arch, boughs that rise and end in blossoms and leaves.</summary>
        static int Tree(int x, int y, int field)
        {
            if (y < 4) return field;
            if (y < 14) return x <= (14 - y) / 2 + 3 ? (y % 3 == 0 ? Ochre : Madder) : field;                       // the mound it grows on
            int high = y - 14, bough = high / 15, up = high % 15;
            if (x <= (y < 60 ? 1 : 0)) return Straw;
            int reach = Math.Min(23, 25 - bough * 2);
            if (bough < 8 && x <= reach)
            {
                int curve = x * x / 46 + x / 5;
                if (up == curve) return Straw;
                int end = reach * reach / 46 + reach / 5, m = Math.Abs(x - reach + 2) + Math.Abs(up - end);
                if (m <= 1) return Ochre;
                if (m <= 3) return bough % 2 == 0 ? Rose : Ivory;
                int along = x % 6 - 3, off = up - curve;
                if (x > 3 && off != 0 && Math.Abs(off) <= 2 && Math.Abs(along) + Math.Abs(off) <= 2) return bough % 2 == 0 ? Sage : Blue;
            }
            return field;
        }

        /// <summary>Two columns carry the arch; carnations grow between them.</summary>
        static int Columns(int x, int y, int spring, int field)
        {
            int c = Math.Abs(x - 23);
            if (y < spring + 1 && c <= 4)
            {
                if (y < 8 || y > spring - 7) return c == 4 ? Brown : y % 3 == 0 ? Ochre : Ivory;                    // foot and capital
                if (c <= 2) return (y + x) % 7 < 2 ? Madder : c == 2 ? Straw : Ivory;                              // a winding stripe
                return field;
            }
            if (y >= 8 && y < 84)
            {
                int stem = (y - 8) % 38, side = (y - 8) / 38, a = x;
                if (a <= 14)
                {
                    int fan = stem - 24;
                    if (fan >= 0 && fan < 9 && a <= fan * 3 / 4 + 2) return fan > 6 && a % 3 == 1 ? field : fan < 2 ? Sage : side == 0 ? Rose : Ivory;
                    if (a == 0 && stem < 26) return Straw;
                    if (stem < 20 && a > 0 && a == (stem - 4) * 2 / 3 && a < 10) return Sage;
                    int m = Math.Abs(a - 10) + Math.Abs(stem - 20);
                    if (m <= 1) return Ochre;
                    if (m <= 3) return Madder;
                }
            }
            return x < 18 && y > 90 ? Dots(x + 6, y, field, Straw) : field;
        }

        /// <summary>Hooked lozenges one above the other, a ram's horn under the gable.</summary>
        static int Lozenges(int x, int y, int apex, int field)
        {
            int n = (y - 6) / 34, q = Math.Abs((y - 6) % 34 - 17), m = x + q;
            if (y >= 6 && n < 3)
            {
                if (m <= 2) return Ivory;
                if (m <= 5) return n == 1 ? Madder : Indigo;
                if (m <= 7) return Ivory;
                if (m <= 12) return n == 1 ? Indigo : Madder;
                if (m == 13) return Brown;
                // hooks along the rim
                if (m <= 17 && q % 5 == 1 && x > 1) return Brown;
                if (m == 17 && q % 5 <= 2 && x > 1) return Brown;
            }
            int h = y - (apex - 40);
            if (h >= 0 && h < 26)
            {
                if (x <= 1) return Madder;
                int r = (int)Math.Round(Math.Sqrt((x - 6) * (x - 6) + (h - 16) * (h - 16)));
                if (r >= 4 && r <= 5 && !(h < 16 && x > 6)) return Madder;
            }
            return x > 18 && y % 17 < 5 && x + y % 17 < 25 ? Green : field;
        }

        /// <summary>Blossom boughs round a medallion on a light ground.</summary>
        static int Boughs(int x, int y, int field)
        {
            int cy = 62, dy = y - cy;
            float d = (float)Math.Sqrt(x * x + dy * dy * .55f);
            double turn = Math.Atan2(dy * .74, x);
            float rim = 13.5f + 2f * (float)Math.Cos(8 * turn);
            if (d < 2.5f) return Ochre;
            if (d < 5.5f + (float)Math.Cos(8 * turn)) return Madder;
            if (d < rim - 1.4f) return Green;
            if (d < rim) return Brown;
            return Sprig(x, y - 96, field, Madder, Ochre) ?? Sprig(x, 30 - y, field, Madder, Ochre) ?? Sprig(x - 19, y - 84, field, Rose, Indigo)
                ?? Sprig(x - 19, 41 - y, field, Rose, Indigo) ?? (x > 17 && Math.Abs(dy) < 14 && x + Math.Abs(dy) / 3 == 22 ? Green : (int?)null) ?? field;
        }

        // ---- carpets to sit on: no niche, the pattern is the same from both ends -------------------------------------------------------

        const int CarpetWide = 192, CarpetLong = 288;

        static byte[] Carpet(int kind)
        {
            var px = new byte[CarpetWide * 2 * CarpetLong * 2 * 4];
            for (int y = 0; y < CarpetLong; y++)
            {
                float skein = .93f + .13f * Smooth(y / 13f, kind * 5.1f, 61) + .03f * (Noise(0, y, kind + 60) - .5f);
                for (int x = 0; x < CarpetWide; x++)
                {
                    int colour = CarpetKnot(kind, x, y);
                    float fade = .10f + .20f * Smooth(x / 21f, y / 26f, 63) * Smooth(x / 5f, y / 5f, 65) + .10f * Smooth(x / 33f, y / 41f, 67);
                    float light = .92f * skein * (.90f + .16f * Noise(x, y, 69)) * (.94f + .10f * Smooth(x / 11f, y / 15f, 71));
                    for (int j = 0; j < 2; j++)
                        for (int i = 0; i < 2; i++)
                            Put(px, ((y * 2 + j) * CarpetWide * 2 + x * 2 + i) * 4, colour, light * (j == 0 ? .80f : 1.02f) * (i == 0 ? .95f : 1.02f), fade);
                }
            }
            return px;
        }

        static int CarpetKnot(int kind, int x, int y)
        {
            int sx = Math.Min(x, CarpetWide - 1 - x), ey = Math.Min(y, CarpetLong - 1 - y), e = Math.Min(sx, ey - 4);
            if (ey < 4) return ey == 3 ? Brown : Ivory;
            int main = kind == 1 ? Indigo : Madder, guard = kind == 1 ? Ochre : Ivory;
            if (e < 2) return kind == 1 ? Madder : Indigo;
            bool side = sx <= ey - 4;
            int along = side ? Math.Abs(2 * y - CarpetLong + 1) / 2 : Math.Abs(2 * x - CarpetWide + 1) / 2;
            if (e < 8) return Guard(kind + 1, along, e - 2, guard);
            if (e == 8 || e == 25) return Brown;
            if (e < 25) return Main(kind == 1 ? 2 : 5, along, e - 9, main, sx < 25 && ey - 4 < 25 ? Math.Max(sx, ey - 4) - 9 : -1);
            if (e < 31) return Guard(kind + 2, along, e - 26, guard);
            if (e < Field) return Brown;
            // counted from the middle both ways, so that all four quarters match
            int u = Math.Abs(2 * x - CarpetWide + 1) / 2, v = Math.Abs(2 * y - CarpetLong + 1) / 2;
            return kind == 1 ? Medallion(u, v) : Stars(u, v);
        }

        /// <summary>A lobed medallion with pendants on a madder field full of vines, a quarter of another one in each corner.</summary>
        static int Medallion(int u, int v)
        {
            const int wide = CarpetWide / 2 - Field, high = CarpetLong / 2 - Field - 4;
            int inside = Lobes(u, v, 41f, 56f);
            if (inside >= 0) return inside;
            int pendant = Math.Abs(v - 71) + u * 2;
            if (v > 58 && pendant < 14) return pendant < 3 ? Ochre : pendant < 7 ? Madder : pendant < 11 ? Ivory : Indigo;
            if (u <= 1 && v < 62) return Ivory;
            int corner = Lobes(wide - u, high - v, 34f, 40f);
            if (corner >= 0) return corner;
            // the field: a lattice of thin stems with a flower at each crossing and leaves between
            int a = (u + v * 2 / 3 + 900) % 22, b = (u - v * 2 / 3 + 900) % 22, p = Math.Min(a, 22 - a), q = Math.Min(b, 22 - b);
            if (p + q <= 2) return Ochre;
            if (p + q <= 5) return (a + b) % 3 == 0 ? Ivory : Straw;
            if (p == 11 && q < 4 || q == 11 && p < 4) return Blue;
            if (p <= 0 || q <= 0) return (u + v) % 7 < 2 ? Sage : 0x6E3A2A;
            return p > 8 && q > 8 ? Rose : Madder;
        }

        /// <summary>The colour within a lobed oval, or -1 outside it.</summary>
        static int Lobes(int u, int v, float wide, float high)
        {
            float x = u / wide, y = v / high, d = (float)Math.Sqrt(x * x + y * y);
            double turn = Math.Atan2(y, x);
            float rim = .90f + .075f * (float)Math.Abs(Math.Cos(turn * 4)) + (y > x ? .05f * (y - x) : 0f);
            if (d > rim) return -1;
            if (d > rim - .055f) return Ivory;
            if (d > rim - .085f) return Brown;
            float s = d / rim;
            if (s < .10f) return Ochre;
            if (s < .24f + .04f * (float)Math.Cos(turn * 8)) return Ivory;
            if (s < .30f + .04f * (float)Math.Cos(turn * 8)) return Madder;
            if (s > .52f && s < .57f) return Straw;
            // flowers on a ring of vine
            float ring = Math.Abs(s - .74f) * wide, beat = (float)Math.Cos(turn * 12);
            if (beat > .55f && ring < 5.2f * (beat - .3f)) return ring < 1.2f ? Ochre : Rose;
            if (ring < .8f) return Sage;
            float inner = Math.Abs(s - .41f) * wide, leaf = (float)Math.Cos(turn * 8 + Math.PI);
            if (leaf > .6f && inner < 2.6f) return Blue;
            return s < .52f ? 0x33506A : Indigo;
        }

        /// <summary>Rows of eight-sided stars and small crosses all over a dark ground.</summary>
        static int Stars(int u, int v)
        {
            const int cell = 38;
            int cu = (u + cell / 2) / cell, cv = (v + cell / 2) / cell, p = Math.Abs(u - cu * cell), q = Math.Abs(v - cv * cell);
            bool odd = (cu + cv) % 2 == 1;
            int round = Math.Max(Math.Max(p, q), (p + q) * 7 / 10);
            if (round <= 15)
            {
                if (round == 15) return Ivory;
                if (round == 14) return Brown;
                int star = Math.Min(Math.Max(p, q), (p + q) * 7 / 10);
                if (star <= 1) return Ochre;
                if (star <= 4) return odd ? Ivory : Madder;
                if (star <= 5) return Brown;
                if (star <= 8) return odd ? Madder : Straw;
                if (star == 9) return Ivory;
                return (p + q) % 6 < 2 ? (odd ? Straw : Rose) : odd ? Blue : Green;
            }
            // the diamond between four stars
            int m = Math.Abs(p - cell / 2) + Math.Abs(q - cell / 2);
            if (m <= 1) return Ivory;
            if (m <= 4) return Rose;
            if (m <= 6) return Straw;
            if (m == 9) return Sage;
            return Indigo;
        }

        /// <summary>The flat-woven stripes of a bolster.</summary>
        static byte[] Kilim()
        {
            const int n = 128;
            var px = new byte[n * n * 4];
            int[] bands = { Madder, Straw, Indigo, Ivory, Green, Madder, Ochre, Indigo };
            for (int y = 0; y < n; y++)
                for (int x = 0; x < n; x++)
                {
                    int band = y / 16, in_ = y % 16, colour = bands[band];
                    int tooth = Math.Abs(x % 16 - 8);
                    if (band % 2 == 0 && in_ > 3 && in_ < 12 && tooth + Math.Abs(in_ * 2 - 15) / 2 < 6) colour = tooth + Math.Abs(in_ * 2 - 15) / 2 < 3 ? Ochre : Ivory;
                    if (in_ < 1) colour = Brown;
                    float light = .84f + .10f * ((x + y) % 2) + .12f * Noise(x, y / 2, 81) + .06f * Smooth(x / 13f, y / 9f, 83);
                    Put(px, (y * n + x) * 4, colour, light, .12f + .14f * Smooth(x / 19f, y / 17f, 85));
                }
            return px;
        }

        /// <summary>Charcoal under ash: grey crusts, black edges, and the glow in the cracks between them, no two places alike.</summary>
        static byte[] Coal()
        {
            const int n = 128;
            var px = new byte[n * n * 4];
            for (int y = 0; y < n; y++)
                for (int x = 0; x < n; x++)
                {
                    float crust = Smooth(x / 15f, y / 13f, 91), fine = Smooth(x / 5f, y / 5f, 93);
                    // a crack where the big and the small pattern cross their middle
                    float crack = Math.Max(0f, 1f - Math.Abs(crust + .35f * fine - .66f) * 9f), heat = Smooth(x / 31f, y / 27f, 95);
                    float ash = Math.Max(0f, Math.Min(1f, (crust - .30f) * 2.2f)), grain = .82f + .30f * Noise(x, y, 97);
                    float glow = crack * (.35f + .9f * heat);
                    int at = (y * n + x) * 4;
                    px[at] = (byte)Math.Min(255f, (38f + 104f * ash) * grain * (1f - .5f * glow) + 205f * glow);
                    px[at + 1] = (byte)Math.Min(255f, (34f + 100f * ash) * grain * (1f - .7f * glow) + 72f * glow);
                    px[at + 2] = (byte)Math.Min(255f, (32f + 95f * ash) * grain * (1f - .9f * glow) + 14f * glow);
                    px[at + 3] = 255;
                }
            return px;
        }

        // ---- straw and cloth ---------------------------------------------------------------------------------------------------------

        /// <summary>Rush matting with bands of cloth sewn on: along two sides, or twilled and bound all round.</summary>
        static byte[] Mat(bool twill)
        {
            const int n = 256;
            var px = new byte[n * n * 4];
            for (int y = 0; y < n; y++)
                for (int x = 0; x < n; x++)
                {
                    int sx = Math.Min(x, n - 1 - x), sy = Math.Min(y, n - 1 - y), edge = twill ? Math.Min(sx, sy) : sx;
                    float wear = .55f * Smooth(x / 38f, y / 31f, 41) + .25f * Smooth(x / 9f, y / 11f, 43), light, fade;
                    int colour;
                    if (edge < 17)
                    {
                        colour = twill ? 0x54372A : 0x2F3A44;
                        bool seam = edge == 14 && (x + y) % 7 < 4;
                        light = .86f + .10f * ((x + y) % 2) + .10f * Noise(x / 2, y / 2, 7) - (edge < 2 ? .15f : 0f) - (edge > 15 ? .3f : 0f);
                        if (seam) { colour = Straw; light = .8f; }
                        fade = .08f + wear * .22f;
                    }
                    else
                    {
                        // bundles of rush: every stalk has its own tone
                        int stalk, run; float round;
                        if (twill)
                        {
                            bool over = ((x / 8 + y / 8 * 2) % 4 + 4) % 4 < 2;
                            stalk = over ? y / 4 : x / 4 + 500; run = over ? x / 8 : y / 8;
                            round = ((over ? y : x) % 4) / 3f;
                        }
                        else
                        {
                            int band = x / 12;
                            stalk = y / 4; run = band;
                            round = ((y + (band % 2) * 2) % 4) / 3f;
                            if (x % 12 == 0) round = -.35f;                      // the thread that binds them
                        }
                        light = .60f + .30f * (1f - Math.Abs(round * 2f - 1f)) + .16f * Noise(stalk, twill ? run / 6 : run / 5, 9) + .06f * Noise(x, y, 13);
                        if (round < 0f) light = .50f;
                        colour = Noise(stalk, 3, 19) < .14f ? 0x9C9159 : Noise(stalk, 5, 19) < .2f ? 0xA3864F : 0xB29A62;
                        if (Noise(stalk, run, 29) > .99f) light *= .75f;        // a broken stalk
                        fade = 0f;
                        light *= 1.02f - .30f * wear;
                    }
                    Put(px, (y * n + x) * 4, colour, light, fade);
                }
            return px;
        }

        /// <summary>Coarse cloth, washed out and stained, with a sewn-on patch.</summary>
        static byte[] Rag()
        {
            const int n = 128;
            var px = new byte[n * n * 4];
            for (int y = 0; y < n; y++)
                for (int x = 0; x < n; x++)
                {
                    bool patch = x > 74 && x < 108 && y > 18 + x / 20 && y < 50;
                    bool stitch = (x == 76 || x == 106 || Math.Abs(y - 48) < 1 || y == 20 + x / 20) && patch && (x + y) % 5 < 3;
                    int colour = stitch ? Brown : patch ? 0x5E5444 : 0x7A6B55;
                    if (!patch && y % 26 < 3) colour = 0x5F5748;                 // the woven stripe has nearly gone
                    float light = .74f + .16f * ((x + y) % 2) + .14f * Noise(x, y, 3) - .32f * Smooth(x / 24f, y / 19f, 31) + .10f * Smooth(x / 7f, y / 9f, 37);
                    light *= 1f - .22f * Math.Max(0f, Smooth(x / 15f, y / 13f, 51) - .45f) / .55f;
                    Put(px, (y * n + x) * 4, colour, light, 0f);
                }
            return px;
        }
    }
}
