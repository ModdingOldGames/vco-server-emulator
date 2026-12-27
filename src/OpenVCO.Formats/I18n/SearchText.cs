using System;
using System.Globalization;
using System.Text;

namespace OpenVCO.Formats.I18n
{
    /// <summary>
    /// What a player types into a search box, looked for in a name: small and capital letters are the same, and so are letters
    /// with and without their marks ("Ol" finds "Öl", "istanbul" finds "İstanbul").
    /// </summary>
    public static class SearchText
    {
        public static bool Contains(string text, string wanted)
        {
            if (string.IsNullOrEmpty(wanted)) return true;
            if (string.IsNullOrEmpty(text)) return false;
            return text.IndexOf(wanted, StringComparison.OrdinalIgnoreCase) >= 0
                || (HasMarks(text) || HasMarks(wanted)) && Plain(text).IndexOf(Plain(wanted), StringComparison.Ordinal) >= 0;
        }

        /// <summary>The English name or the one the player reads holds the words.</summary>
        public static bool Contains(string english, string shown, string wanted) => Contains(english, wanted) || Contains(shown, wanted);

        private static bool HasMarks(string text)
        {
            foreach (char c in text) if (c > 127) return true;
            return false;
        }

        /// <summary>The text in small letters without marks.</summary>
        public static string Plain(string text)
        {
            var plain = new StringBuilder(text.Length);
            foreach (char c in text.Normalize(NormalizationForm.FormD))
                if (CharUnicodeInfo.GetUnicodeCategory(c) != UnicodeCategory.NonSpacingMark)
                    plain.Append(c == 'ı' ? 'i' : char.ToLowerInvariant(c));
            return plain.ToString();
        }
    }
}
