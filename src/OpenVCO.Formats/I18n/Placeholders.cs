using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;

namespace OpenVCO.Formats.I18n
{
    /// <summary>
    /// The parts of a text a translation must keep as they are (docs/i18n.md "Placeholders and markup"): {0} holes,
    /// printf codes (%d, %s, %.1f), the 0.70 highlight codes (\1c4294953984# ... \1c0#), link markup
    /// (\LAskGoToObj CJ024001 NPC02474#name\E\#: the link head up to '#' and the \E\# end), the dollar-brace name slots
    /// of the quest texts, {player}-style names, and the 0x03/0x08 script separators.
    /// </summary>
    public static class Placeholders
    {
        private static readonly Regex Token = new Regex(
            @"\{\d+\}|\{[A-Za-z_]+\}|%(?:\d+\$)?[-+0#]*\d*(?:\.\d+)?[sdifxXuc]|\\1c\d+#|\\L[A-Za-z]+(?: [^#\\]*)?#|\\E\\#|\\[A-Za-z]\b|\$\{\d+:\w+\}|\n|\u0003|\u0008",
            RegexOptions.CultureInvariant);

        /// <summary>The placeholders of a text, sorted (their order may change in a translation).</summary>
        public static List<string> Of(string text)
        {
            var list = Token.Matches(text ?? "").Cast<Match>().Select(m => m.Value).ToList();
            list.Sort(StringComparer.Ordinal);
            return list;
        }

        /// <summary>Null when the translation keeps the source's placeholders; otherwise what differs.</summary>
        public static string? Compare(string source, string translation)
        {
            var a = Of(source);
            var b = Of(translation);
            // line breaks may be added or removed by a translator in long texts; holes, codes and links may not
            a.RemoveAll(t => t == "\n");
            b.RemoveAll(t => t == "\n");
            if (a.SequenceEqual(b)) return null;
            var missing = Except(a, b);
            var extra = Except(b, a);
            return (missing.Count > 0 ? "missing " + string.Join(" ", missing.Select(Show)) : "")
                + (missing.Count > 0 && extra.Count > 0 ? "; " : "")
                + (extra.Count > 0 ? "extra " + string.Join(" ", extra.Select(Show)) : "");
        }

        private static List<string> Except(List<string> a, List<string> b)
        {
            var rest = new List<string>(b);
            var result = new List<string>();
            foreach (string t in a)
                if (!rest.Remove(t)) result.Add(t);
            return result;
        }

        private static string Show(string token) => token.Replace("\u0003", "<03>").Replace("\u0008", "<08>").Replace("\n", "<LF>");
    }
}
