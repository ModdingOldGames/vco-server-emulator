using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace OpenVCO.Formats.I18n
{
    /// <summary>
    /// The skill of an article ("Skill: Bombardment Evading") in plain words, made from the effect values the server applies, so
    /// that the tooltip cannot drift from what the skill does. data/game/generated/article-skills.json holds, per article, the
    /// skill key, and per skill its values ("DF 35,ShipHitPercent 35", for a skill that is used "Hit 10|30 60 10": seconds,
    /// cooldown, SP). The content generator writes it beside buffs.json, tools/sync-unity.sh copies it to the client.
    /// </summary>
    public sealed class ArticleSkill
    {
        public const string File = "article-skills.json";

        /// <summary>What the server's effect does, by stat. "At sea" ones stand in a sentence of their own.</summary>
        private static readonly Dictionary<string, string> OnFoot = new Dictionary<string, string>
        {
            ["AT"] = "attack +{0}", ["Hit"] = "accuracy +{0}", ["HitPercent"] = "accuracy +{0} %", ["DF"] = "defence +{0}", ["Dodge"] = "dodge +{0}",
            ["MaxHP"] = "maximum HP +{0}", ["DamagePercent"] = "damage dealt +{0} %", ["DamageReducePercent"] = "damage taken -{0} %",
            ["CritPercent"] = "chance of a critical hit +{0} %", ["Parry"] = "chance to parry +{0} %", ["AttackSpeedPercent"] = "attack speed +{0} %",
            ["PassivePercent"] = "your weapon's passive skill strikes {0} % more often", ["HpRegenPercent"] = "HP recover {0} % faster outside a fight",
            ["SpRegenPercent"] = "SP recover {0} % faster outside a fight", ["MoveSpeedPercent"] = "you run {0} % faster",
        };

        private static readonly Dictionary<string, string> AtSea = new Dictionary<string, string>
        {
            ["ShipHitPercent"] = "At sea: your cannons' chance to hit is {0} points higher.",
            ["ShipDodgePercent"] = "At sea: enemy cannons' chance to hit your ship is {0} points lower.",
        };

        /// <summary>Values the server only shows on the character sheet: no fight reads them, so the sentence does not promise them.</summary>
        public static readonly IReadOnlyCollection<string> SheetOnly = new[] { "Physique", "Reaction", "Willpower" };

        public const string FootLine = "On foot: {0}.", WornLine = "Works by itself while worn.",
            UsedLine = "Use it from the skill bar on land: it lasts {0} s, is ready again after {1} s and costs {2} SP.";

        /// <summary>Every English text the sentences are made of (translation tables, tests).</summary>
        public static IEnumerable<string> Texts => OnFoot.Values.Concat(AtSea.Values).Concat(new[] { FootLine, WornLine, UsedLine });

        public List<KeyValuePair<string, int>> Effects { get; } = new List<KeyValuePair<string, int>>();
        public int Seconds { get; private set; }
        public int Cooldown { get; private set; }
        public int SpCost { get; private set; }

        /// <summary>A skill with a cooldown is used from the skill bar; the others work while the article is worn.</summary>
        public bool Used => Cooldown > 0;

        /// <summary>The skill's line of the file.</summary>
        public static string Line(IEnumerable<KeyValuePair<string, int>> effects, int seconds, int cooldown, int spCost)
        {
            string values = string.Join(",", effects.Where(e => e.Value != 0).OrderBy(e => e.Key, StringComparer.Ordinal).Select(e => e.Key + " " + e.Value.ToString(CultureInfo.InvariantCulture)));
            return cooldown > 0 ? string.Format(CultureInfo.InvariantCulture, "{0}|{1} {2} {3}", values, seconds, cooldown, spCost) : values;
        }

        public static ArticleSkill Parse(string line)
        {
            var skill = new ArticleSkill();
            string[] halves = line.Split('|');
            foreach (string effect in halves[0].Split(new[] { ',' }, StringSplitOptions.RemoveEmptyEntries))
            {
                string[] pair = effect.Split(' ');
                skill.Effects.Add(new KeyValuePair<string, int>(pair[0], int.Parse(pair[1], CultureInfo.InvariantCulture)));
            }
            if (halves.Length > 1)
            {
                int[] use = halves[1].Split(' ').Select(n => int.Parse(n, CultureInfo.InvariantCulture)).ToArray();
                (skill.Seconds, skill.Cooldown, skill.SpCost) = (use[0], use[1], use[2]);
            }
            return skill;
        }

        /// <summary>The skill of an article in the file's table, null when it has none.</summary>
        public static ArticleSkill? Of(IReadOnlyDictionary<string, string> table, string article)
            => article.Length > 0 && table.TryGetValue(article, out string? key) && table.TryGetValue(key, out string? line) ? Parse(line) : null;

        /// <summary>The sentences, one per line: what it does on foot, what it does at sea, and how it works.</summary>
        public List<string> Lines(Func<string, string> translate)
        {
            string Say(string text, params object[] numbers) => string.Format(CultureInfo.InvariantCulture, translate(text), numbers);
            var lines = new List<string>();
            var foot = Effects.Where(e => OnFoot.ContainsKey(e.Key)).Select(e => Say(OnFoot[e.Key], e.Value)).ToList();
            if (foot.Count > 0) lines.Add(Say(FootLine, string.Join(", ", foot)));
            lines.AddRange(Effects.Where(e => AtSea.ContainsKey(e.Key)).Select(e => Say(AtSea[e.Key], e.Value)));
            if (lines.Count > 0) lines.Add(Used ? Say(UsedLine, Seconds, Cooldown, SpCost) : translate(WornLine));
            return lines;
        }
    }
}
