using System;
using System.Linq;

namespace OpenVCO.Formats.I18n
{
    /// <summary>Captions of a row of tabs in a language whose words are longer than the row (the chat tabs of the OpenVCO
    /// client).</summary>
    public static class CaptionRow
    {
        /// <summary>
        /// Makes one caption smaller, a size at a time, until it fits or <paramref name="least"/> is reached; returns the size it
        /// has then. <paramref name="set"/> sets a size and returns the one the label took: the original pixel fonts have a few
        /// sizes only and go back to theirs, and then no smaller one is tried (the client hung for ever here in every language
        /// but English, 2026-12-23). At most one step per size, whatever the label does.
        /// </summary>
        public static int Shrink(int size, int least, Func<int, int> set, Func<bool> fits)
        {
            for (int smaller = size - 1; smaller >= least; smaller--)
            {
                if (set(smaller) != smaller) return set(size);
                if (fits()) return smaller;
            }
            return Math.Min(size, Math.Max(least, 1));
        }

        /// <summary>The full captions, the widest replaced by their short forms until the row fits. Each caption is shortened
        /// at most once, so it ends for any texts and widths; a row that is still too wide stays so.</summary>
        public static string[] Fit(string[] full, string[] small, Func<string, float> width, float available)
        {
            var shown = (string[])full.Clone();
            var widths = shown.Select(width).ToArray();
            var shortened = new bool[shown.Length];
            while (widths.Sum() > available)
            {
                int widest = -1;
                for (int i = 0; i < shown.Length; i++)
                    if (!shortened[i] && (widest < 0 || widths[i] > widths[widest])) widest = i;
                if (widest < 0) break;
                shortened[widest] = true;
                shown[widest] = small[widest];
                widths[widest] = width(small[widest]);
            }
            return shown;
        }
    }
}
