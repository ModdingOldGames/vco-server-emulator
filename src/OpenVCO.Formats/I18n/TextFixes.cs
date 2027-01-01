using System;
using System.Collections.Generic;

namespace OpenVCO.Formats.I18n
{
    /// <summary>
    /// Wordings of the 0.70 text files that Reborn does not repeat: insults and disparaging words for a people, and a man under a woman's name. The files are
    /// the player's own and are read at run time, so every reader (content generator, server, client) passes its text through
    /// here; the translation tables are keyed by the corrected English. Only these words change (docs/values/world.csv).
    /// </summary>
    public static class TextFixes
    {
        /// <summary>data/i18n/&lt;lang&gt;/goods.json: descriptions of the trade goods by goods key, and "&lt;key&gt;.name" for a name
        /// whose English also means something else (the fruit and the day "Date").</summary>
        public const string GoodsTable = "goods";

        /// <summary>task.ini titles whose wording cannot be repeated even here: id -> ours.</summary>
        private static readonly Dictionary<int, string> English = new Dictionary<int, string> { [73903] = "Accra#The Wrestling Match" };

        private static readonly Dictionary<int, string> Chinese = new Dictionary<int, string> { [73903] = "阿克拉#摔跤比赛" };

        /// <summary>Applied in this order; the longer wording stands before the shorter one it contains.</summary>
        private static readonly (string Old, string New)[] Phrases =
        {
            ("Aboriginal's Secret Recipe", "The Secret Recipe"),
            ("Aboriginals' Handicraft", "Local Handicraft"),
            ("Aboriginal Handicrafts are", "Local handicrafts are"),
            ("Aboriginal Woodcarving", "Local Woodcarving"),
            ("The Aboriginal recipe", "The secret recipe"),
            ("The aborigines of Mallorca", "The islanders of Mallorca"),
            ("aborigines on Mallorca Island", "islanders on Mallorca Island"),
            ("luxuries for aboriginals", "luxuries for the local people"),
            ("surrounded by aboriginals", "surrounded by local people"),
            ("told aboriginals", "told the local people"),
            ("local aboriginals", "the local people"),
            ("the aboriginals", "the local people"),
            ("Australian Aborigines are witness", "Aboriginal Australians are witness"),
            ("$Aboriginals$", "$Local people$"),
            ("$Aboriginal$", "$Local man$"),
            ("the Orientals write", "the Chinese write"),
            // the English name of the stone that founds a colony is misspelled
            ("Corerstone", "Cornerstone"),
            ("Malta Denfended War", "Malta Defense War"),
            // the man of "The story of Jarolim": the English step texts give him a woman's name, the title, the ending and the Chinese file do not
            ("Caroline", "Jarolim"),
            ("Carolino", "Jarolim"),
            ("土著的秘方", "秘方"),
            ("土著的手工艺品", "当地的手工艺品"),
            ("土著木雕", "当地木雕"),
            ("当地的土著居民", "当地的居民"),
            ("那里的土著居民", "那里的居民"),
            ("土著居民", "当地居民"),
            ("被土著人包围", "被当地人包围"),
            ("告诉土著人", "告诉当地人"),
            ("当地土著", "当地人"),
            ("该地土著", "当地人"),
            ("\u502d\u4eba\u4e4b\u53cb", "日本之友"),
        };

        /// <summary>Trade goods whose 0.70 description (buyview.ini BaleIntro) does not fit the time or a people (a brand name, a
        /// drug's use, man-made fibres, "Orientals"):
        /// goods key -> ours.</summary>
        private static readonly Dictionary<string, string> GoodsTexts = new Dictionary<string, string>
        {
            ["IDName00003451"] = "Hemp grows fast, is cheap to plant and withstands most pests. Physicians use it as a remedy.",
            ["IDName00003454"] = "Cloth woven from wool. It keeps its wearer warm, so many people like it.",
            ["IDName00003484"] = "Prized in old medicine as a strengthening remedy.",
            ["IDName00003495"] = "Ivory has been carved since ancient times. Most of it is elephant tusk, some comes from walrus or narwhal.",
            ["IDName_Tw0162"] = "A drink much like tea, common in South America. It keeps you awake.",
            ["IDName_Tw0184"] = "A fine fragrance, treasured in Asia since ancient times.",
        };

        /// <summary>The description of a trade good as Reborn shows it in English, from the file's own text.</summary>
        public static string Goods(string key, string? text)
            => GoodsTexts.TryGetValue(key, out string? ours) ? ours : Apply((text ?? "").Replace('\u0003', ' ').Trim());

        /// <summary>Our title for a task, null where the file's own stands.</summary>
        public static string? Title(int task, bool chinese = false)
            => (chinese ? Chinese : English).TryGetValue(task, out string? title) ? title : null;

        private static readonly System.Text.RegularExpressions.Regex LostQuote =
            new System.Text.RegularExpressions.Regex("\u0093([^\u0093\u0094\"?]*)\\?(?=[A-Za-z ])");

        /// <summary>The quotation marks and dashes of the English texts are Windows signs the game reads as control characters:
        /// they were invisible ("Sun Yatsens Uniform"), and some closing ones are a question mark ("dead body?away").</summary>
        public static string Quotes(string text)
        {
            bool any = false;
            foreach (char c in text)
                if (c >= '\u0091' && c <= '\u0097') { any = true; break; }
            if (!any) return text;
            text = LostQuote.Replace(text, m =>
            {
                // the lost mark ended a sentence when a capital follows ("forever spring". Now navigators ...)
                int next = m.Index + m.Length;
                if (text[next] != ' ') return "\"" + m.Groups[1].Value + "\" ";
                return "\"" + m.Groups[1].Value + (next + 1 < text.Length && char.IsUpper(text[next + 1]) ? "\"." : "\"");
            });
            return text.Replace('\u0091', '\'').Replace('\u0092', '\'').Replace('\u0093', '"').Replace('\u0094', '"').Replace('\u0096', '-').Replace("\u0097", " - ");
        }

        /// <summary>The text with the wordings above replaced. A blank may still be the files' 0x03.</summary>
        public static string Apply(string text)
        {
            if (text.IndexOf("borigin", StringComparison.Ordinal) < 0 && text.IndexOf("Orientals", StringComparison.Ordinal) < 0 && text.IndexOf("Carolin", StringComparison.Ordinal) < 0
                && text.IndexOf("Corerstone", StringComparison.Ordinal) < 0 && text.IndexOf("Denfended", StringComparison.Ordinal) < 0
                && text.IndexOf('土') < 0 && text.IndexOf('\u502d') < 0) return text;
            foreach ((string old, string ours) in Phrases)
            {
                text = text.Replace(old, ours, StringComparison.Ordinal);
                if (text.IndexOf('\u0003') >= 0) text = text.Replace(old.Replace(' ', '\u0003'), ours.Replace(' ', '\u0003'), StringComparison.Ordinal);
            }
            return text;
        }
    }
}
