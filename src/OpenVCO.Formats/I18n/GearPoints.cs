using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace OpenVCO.Formats.I18n
{
    /// <summary>
    /// The words for what a worn article or one copy of it adds ("damage taken -5 %"): the six percent effects of worn gear, which
    /// the 0.70 tooltip has no line for, and the plain points a copy may bring over its article. Server labels, tooltips and the
    /// translation tables (client-ui.json) use the same English texts.
    /// </summary>
    public static class GearPoints
    {
        /// <summary>The percent effects of worn gear, in the order the tooltip shows them.</summary>
        public static readonly IReadOnlyList<KeyValuePair<string, string>> Effects = new[]
        {
            new KeyValuePair<string, string>("AddCritical", "chance of a critical hit +{0} % (ordinary blows)"),
            new KeyValuePair<string, string>("AddDamagePercent", "damage dealt +{0} % (ordinary blows)"),
            new KeyValuePair<string, string>("AddReduction", "damage taken -{0} %"),
            new KeyValuePair<string, string>("AddParry", "chance to parry +{0} %"),
            new KeyValuePair<string, string>("AddHpRecovery", "HP recover {0} % faster outside a fight"),
            new KeyValuePair<string, string>("AddSpRecovery", "SP recover {0} % faster outside a fight"),
        };

        private static readonly Dictionary<string, string> Words = new[]
        {
            new KeyValuePair<string, string>("AddAT", "attack +{0}"), new KeyValuePair<string, string>("AddDF", "defence +{0}"),
            new KeyValuePair<string, string>("AddHitRatio", "accuracy +{0}"), new KeyValuePair<string, string>("AddDodgeRatio", "dodge +{0}"),
            new KeyValuePair<string, string>("AddMaxHP", "maximum HP +{0}"), new KeyValuePair<string, string>("AddMaxSP", "maximum SP +{0}"),
        }.Concat(Effects).ToDictionary(pair => pair.Key, pair => pair.Value);

        /// <summary>Every English text (translation tables, tests).</summary>
        public static IEnumerable<string> Texts => Words.Values;

        /// <summary>The words for the points of one stat, "" for a stat without any.</summary>
        public static string Say(string stat, int points, Func<string, string> translate)
            => Words.TryGetValue(stat, out string? words) ? string.Format(CultureInfo.InvariantCulture, translate(words), points) : "";

        /// <summary>The tooltip lines of an article's percent effects; <paramref name="points"/> reads one property of it.</summary>
        public static List<string> EffectLines(Func<string, int> points, Func<string, string> translate)
            => Effects.Where(effect => points(effect.Key) != 0).Select(effect => Say(effect.Key, points(effect.Key), translate)).ToList();

        /// <summary>English words made by <see cref="Say"/> ("damage taken -5 %", from a server label) in the player's language;
        /// null when they are none of these.</summary>
        public static string? Translate(string said, Func<string, string> translate)
        {
            foreach (string words in Words.Values)
            {
                int at = words.IndexOf("{0}", StringComparison.Ordinal);
                string before = words.Substring(0, at), after = words.Substring(at + 3);
                if (said.Length <= before.Length + after.Length || !said.StartsWith(before, StringComparison.Ordinal) || !said.EndsWith(after, StringComparison.Ordinal)) continue;
                if (int.TryParse(said.Substring(before.Length, said.Length - before.Length - after.Length), NumberStyles.Integer, CultureInfo.InvariantCulture, out int points))
                    return string.Format(CultureInfo.InvariantCulture, translate(words), points);
            }
            return null;
        }
    }
}
