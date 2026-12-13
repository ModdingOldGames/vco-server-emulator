using System;
using System.Collections.Generic;
using OpenVCO.Protocol;

namespace OpenVCO.Client
{
    /// <summary>
    /// A 0x1b UI script line split for dispatch: the verb, its space-separated words (tokens decoded: 0x03 -> space,
    /// "-" -> empty) and, for verbs that use it, the 0x08-separated fields after the verb (docs/protocol.md section 10).
    /// </summary>
    public sealed class ScriptCommand
    {
        private ScriptCommand(string verb, string[] words, string[] fields, string raw)
        {
            Verb = verb;
            Words = words;
            Fields = fields;
            Raw = raw;
        }

        /// <summary>First word ("MBox", "BuyInfo", "UniqueSkillReload", "3DA" ...).</summary>
        public string Verb { get; }

        /// <summary>Words after the verb, tokens decoded.</summary>
        public string[] Words { get; }

        /// <summary>The text after the verb split on 0x08 (ShowQBox, ut, ConsDetail ...), tokens decoded.</summary>
        public string[] Fields { get; }

        public string Raw { get; }

        /// <summary>Text after the verb, unchanged except that LF/0x08 become spaces (for MBox lines).</summary>
        public string Rest
        {
            get
            {
                int space = Raw.IndexOfAny(new[] { ' ', '\n' });
                return space < 0 ? "" : Raw.Substring(space + 1).Replace('\b', ' ').Replace('\n', ' ').Replace(ScriptText.Blank, ' ').Trim();
            }
        }

        public int Int(int word, int fallback = 0) =>
            word < Words.Length && int.TryParse(Words[word], System.Globalization.NumberStyles.Integer, System.Globalization.CultureInfo.InvariantCulture, out int v) ? v : fallback;

        public string Word(int word) => word < Words.Length ? Words[word] : "";

        public static ScriptCommand Parse(string text)
        {
            text ??= "";
            int end = 0;
            while (end < text.Length && text[end] != ' ' && text[end] != '\n' && text[end] != '\b') end++;
            string verb = text.Substring(0, end);
            string rest = end < text.Length ? text.Substring(end + 1) : "";
            var words = new List<string>();
            foreach (string w in rest.Split(new[] { ' ', '\n' }, StringSplitOptions.RemoveEmptyEntries))
                words.Add(ScriptText.Untoken(w));
            string[] fields = rest.Split('\b');
            for (int i = 0; i < fields.Length; i++) fields[i] = ScriptText.Untoken(fields[i].Trim());
            return new ScriptCommand(verb, words.ToArray(), fields, text);
        }

        public override string ToString() => Raw;
    }
}
