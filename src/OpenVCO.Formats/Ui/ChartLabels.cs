using System;
using System.Collections.Generic;

namespace OpenVCO.Formats.Ui
{
    /// <summary>
    /// Where the names of the ports stand on the sea chart. The 0.70 marks of the Mediterranean lie a few pixels apart; a name
    /// that found no room to the right of its dot used to be hidden, and Genoa and Thassos were bare dots (MAP-01, players'
    /// report 2026-12-24). Now every name is shown, close to its dot where it covers nothing or the least.
    /// </summary>
    public static class ChartLabels
    {
        /// <summary>Half the size of a dot.</summary>
        public const float Dot = 4f;

        /// <summary>A name further from its dot than this is tied to it with a line.</summary>
        public const float Tied = 8f;

        /// <summary>Orders the names are placed in; the best result counts.</summary>
        private const int Tries = 12;

        /// <summary>
        /// The lower left corner of each name relative to its dot (y up). <paramref name="dots"/>, the chart
        /// (<paramref name="width"/> x <paramref name="height"/>) and the names' <paramref name="widths"/> are in pixels;
        /// <paramref name="dot"/> is half the size of a dot (the icons of a town map are larger).
        /// </summary>
        public static (float X, float Y)[] Place(IReadOnlyList<(float X, float Y)> dots, IReadOnlyList<float> widths, float width, float height, float textHeight = 12f, float dot = Dot)
        {
            int n = Math.Min(dots.Count, widths.Count);
            var spots = new (float X, float Y)[n][];
            var alone = new float[n][];
            for (int i = 0; i < n; i++)
            {
                List<(float X, float Y, float Cost)> all = Spots(widths[i], textHeight, dot + 1f);
                spots[i] = new (float X, float Y)[all.Count];
                alone[i] = new float[all.Count];
                for (int s = 0; s < all.Count; s++)
                {
                    var spot = all[s];
                    spots[i][s] = (spot.X, spot.Y);
                    float x = dots[i].X + spot.X, y = dots[i].Y + spot.Y;
                    // off the chart counts double, another port's dot four times
                    float cost = spot.Cost + (widths[i] * textHeight - Overlap(x, y, widths[i], textHeight, 0, 0, width, height)) * 2f;
                    float own = Away(x, y, widths[i], textHeight, dots[i]);
                    for (int k = 0; k < n; k++)
                    {
                        if (k == i) continue;
                        cost += Overlap(x, y, widths[i], textHeight, dots[k].X - dot, dots[k].Y - dot, 2 * dot, 2 * dot) * 4f;
                        // nearer to another port's dot than to its own it must keep clear of it, or it is read as that port's name ("Corsica" beside Bordeaux)
                        float other = Away(x, y, widths[i], textHeight, dots[k]);
                        if (other < own + 1f) cost += Math.Max(0f, dot + Tied - other) * 12f;
                        // nor may the line to a name that stands apart run over it ("Génova" across the dot of Venice), unless the two dots all but touch
                        if (own > dot + Tied && Math.Max(Math.Abs(dots[k].X - dots[i].X), Math.Abs(dots[k].Y - dots[i].Y)) > dot + 1f && LineAway(spot.X, spot.Y, widths[i], textHeight, (dots[k].X - dots[i].X, dots[k].Y - dots[i].Y)) < dot + 1f) cost += 120f;
                    }
                    alone[i][s] = cost;
                }
            }

            float Pair(int i, int s, int k, int t) => Overlap(dots[i].X + spots[i][s].X, dots[i].Y + spots[i][s].Y, widths[i], textHeight,
                dots[k].X + spots[k][t].X, dots[k].Y + spots[k][t].Y, widths[k], textHeight) * 2f;

            int[] best = new int[n];
            float bestTotal = float.MaxValue;
            for (int run = 0; run < Tries && n > 0; run++)
            {
                var chosen = new int[n];
                for (int i = 0; i < n; i++)
                    for (int s = 1; s < alone[i].Length; s++)
                        if (alone[i][s] < alone[i][chosen[i]]) chosen[i] = s;
                // each name in turn takes its best spot; the total only falls, so this settles
                bool changed = true;
                for (int pass = 0; pass < 40 && changed; pass++)
                {
                    changed = false;
                    for (int step = 0; step < n; step++)
                    {
                        int i = run % 2 == 0 ? (step + run * n / Tries) % n : (2 * n - 1 - step - run * n / Tries) % n;
                        int now = chosen[i];
                        float least = float.MaxValue;
                        for (int pick = -1; pick < alone[i].Length; pick++)
                        {
                            int s = pick < 0 ? now : pick;
                            float cost = alone[i][s];
                            for (int k = 0; k < n && cost < least; k++)
                                if (k != i) cost += Pair(i, s, k, chosen[k]);
                            if (cost >= least - 1e-3f) continue;
                            least = cost;
                            chosen[i] = s;
                        }
                        changed |= chosen[i] != now;
                    }
                }
                float total = 0;
                for (int i = 0; i < n; i++)
                {
                    total += alone[i][chosen[i]];
                    for (int k = 0; k < i; k++) total += Pair(i, chosen[i], k, chosen[k]);
                }
                if (total >= bestTotal) continue;
                bestTotal = total;
                best = chosen;
            }
            var result = new (float X, float Y)[n];
            for (int i = 0; i < n; i++) result[i] = spots[i][best[i]];
            return result;
        }

        /// <summary>The spots round a dot, the usual one (to the right, level with it) first; the further off, the dearer.</summary>
        private static List<(float X, float Y, float Cost)> Spots(float w, float h, float gap)
        {
            var spots = new List<(float X, float Y, float Cost)>();
            foreach (float aside in new[] { 0f, 14f, 28f })
                foreach (float shift in new[] { 0f, 6f, -6f, 12f, -12f, 18f, -18f, 26f, -26f, 34f, -34f })
                {
                    float cost = Math.Abs(shift) * 1.5f + aside * 1.5f;
                    spots.Add((gap + aside, -h / 2 + shift, cost));
                    spots.Add((-gap - aside - w, -h / 2 + shift, cost + 0.75f));
                }
            foreach (float off in new[] { 0f, 8f, 16f, 26f, 36f })
                foreach (float along in new[] { 0f, -1f, -0.5f, -0.25f, -0.75f })
                {
                    spots.Add((along * w, gap + off, 9f + off * 1.5f));
                    spots.Add((along * w, -gap - h - off, 9f + off * 1.5f));
                }
            return spots;
        }

        /// <summary>How far a point lies from a rectangle (lower left corner, size); 0 inside.</summary>
        public static float Away(float x, float y, float w, float h, (float X, float Y) point)
        {
            float dx = Math.Max(0f, Math.Max(x - point.X, point.X - x - w)), dy = Math.Max(0f, Math.Max(y - point.Y, point.Y - y - h));
            return (float)Math.Sqrt(dx * dx + dy * dy);
        }

        /// <summary>How far a point lies from the line between a dot (at 0, 0) and its name (lower left corner relative to it).</summary>
        public static float LineAway(float x, float y, float w, float h, (float X, float Y) point)
        {
            float ex = Math.Max(x, Math.Min(0f, x + w)), ey = Math.Max(y + 2f, Math.Min(0f, y + h - 2f));
            float length = ex * ex + ey * ey;
            float t = length <= 0f ? 0f : Math.Max(0f, Math.Min(1f, (point.X * ex + point.Y * ey) / length));
            float dx = point.X - t * ex, dy = point.Y - t * ey;
            return (float)Math.Sqrt(dx * dx + dy * dy);
        }

        /// <summary>The area two rectangles (lower left corner, size) share.</summary>
        public static float Overlap(float ax, float ay, float aw, float ah, float bx, float by, float bw, float bh)
        {
            float x = Math.Min(ax + aw, bx + bw) - Math.Max(ax, bx), y = Math.Min(ay + ah, by + bh) - Math.Max(ay, by);
            return x <= 0 || y <= 0 ? 0 : x * y;
        }
    }
}
