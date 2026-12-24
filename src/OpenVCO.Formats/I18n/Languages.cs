using System;
using System.Collections.Generic;

namespace OpenVCO.Formats.I18n
{
    /// <summary>The languages OpenVCO ships (docs/i18n.md "Adding a language"). English is the source and the fallback.</summary>
    public static class Languages
    {
        public const string English = "en";

        /// <summary>Code, English name, own name. Order = the order of the language choice in the client's options.</summary>
        public static readonly IReadOnlyList<(string Code, string Name, string Native)> All = new[]
        {
            ("en", "English", "English"),
            ("de", "German", "Deutsch"),
            ("fr", "French", "Fran\u00e7ais"),
            ("es", "Spanish", "Espa\u00f1ol"),
            ("tr", "Turkish", "T\u00fcrk\u00e7e"),
            ("zh", "Simplified Chinese", "\u7b80\u4f53\u4e2d\u6587"),
        };

        /// <summary>A known language code ("de", "zh"...), lower case; anything else is English.</summary>
        public static string Normalize(string? code)
        {
            if (string.IsNullOrWhiteSpace(code)) return English;
            string c = code!.Trim().ToLowerInvariant();
            int dash = c.IndexOfAny(new[] { '-', '_' });
            if (dash > 0) c = c.Substring(0, dash);
            foreach (var language in All)
                if (language.Code == c) return c;
            return English;
        }

        /// <summary>Text in this language needs glyphs beyond Latin-1 (the 0.70 bitmap faces): Turkish, Chinese.</summary>
        public static bool NeedsExtendedGlyphs(string code) => code == "tr" || code == "zh";

        /// <summary>Chinese: no spaces between words, wrap anywhere.</summary>
        public static bool IsCjk(string code) => code == "zh";
    }
}
