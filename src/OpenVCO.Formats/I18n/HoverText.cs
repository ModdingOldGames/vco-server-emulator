using System;
using System.Collections.Generic;
using System.Text;
using System.Text.RegularExpressions;

namespace OpenVCO.Formats.I18n
{
    /// <summary>
    /// The 0.70 hover texts (resource/ini/window/suspend/data: skills, effects, window controls). Their English is one piece
    /// between two colour codes, with 0x03 for blanks, numbers of a skill level written out and ${properties}. The
    /// translations (data/i18n/&lt;lang&gt;/hover-by-english.json) are keyed by that piece with plain blanks and a hole for every
    /// number and property, so "Increases damage by 5%" and "... by 10%" are one entry. tools/i18n/hover.py makes the same
    /// keys.
    /// </summary>
    public static class HoverText
    {
        public const string Table = "hover-by-english";

        private static readonly Regex Value = new Regex(@"\$\d?\{([^}]*)\}|\d+(?:[.,]\d+)*", RegexOptions.CultureInvariant);
        private static readonly Regex Hole = new Regex(@"\{(\d+)\}", RegexOptions.CultureInvariant);

        /// <summary>The table key of a piece, and the numbers and ${properties} that stood in its holes.</summary>
        public static string Key(string raw, List<string> values)
        {
            string text = Translator.Collapse(raw);
            return Value.Replace(text, m =>
            {
                values.Add(m.Value);
                return "{" + (values.Count - 1) + "}";
            });
        }

        /// <summary>The translated piece, with the blanks around it, or null when the table does not have it.
        /// <paramref name="property"/> gives the value of a ${Name}.</summary>
        public static string? Translate(Translator translator, string raw, Func<string, string> property)
        {
            if (translator.IsEnglish || string.IsNullOrEmpty(raw)) return null;
            var values = new List<string>();
            string? found = translator.Key(Table, Key(raw, values));
            if (found == null) return null;
            string text = Hole.Replace(found, m =>
            {
                int n = int.Parse(m.Groups[1].Value);
                if (n >= values.Count) return "";
                Match name = Value.Match(values[n]);
                return name.Groups[1].Success ? property(name.Groups[1].Value) : values[n];
            });
            string plain = raw.Replace('\u0003', ' ');
            var result = new StringBuilder(text.Length + 2);
            if (plain.Length > 0 && plain[0] == ' ') result.Append(' ');
            result.Append(text);
            if (plain.Length > 1 && plain[plain.Length - 1] == ' ') result.Append(' ');
            return result.ToString();
        }
    }
}
