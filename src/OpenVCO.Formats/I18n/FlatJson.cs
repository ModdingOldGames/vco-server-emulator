using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;

namespace OpenVCO.Formats.I18n
{
    /// <summary>
    /// Reads the translation tables (docs/i18n.md): one JSON object of string keys and string values. Values that are not
    /// strings (objects, numbers) are skipped, so a table may carry a "_note" object. No dependency on a JSON library
    /// (the Unity client runs this on netstandard2.1).
    /// </summary>
    public static class FlatJson
    {
        public static Dictionary<string, string> Parse(string json)
        {
            var result = new Dictionary<string, string>(StringComparer.Ordinal);
            int i = 0;
            Skip(json, ref i);
            if (i >= json.Length || json[i] != '{') throw new FormatException("a translation table is one JSON object");
            i++;
            while (true)
            {
                Skip(json, ref i);
                if (i >= json.Length) throw new FormatException("unexpected end of table");
                if (json[i] == '}') return result;
                if (json[i] == ',') { i++; continue; }
                string key = ReadString(json, ref i);
                Skip(json, ref i);
                if (i >= json.Length || json[i] != ':') throw new FormatException("':' expected after \"" + key + "\"");
                i++;
                Skip(json, ref i);
                if (i < json.Length && json[i] == '"') result[key] = ReadString(json, ref i);
                else SkipValue(json, ref i);
            }
        }

        /// <summary>Writes a table as the tools write it (sorted keys, one entry per line, UTF-8 characters unescaped).</summary>
        public static string Write(IEnumerable<KeyValuePair<string, string>> entries)
        {
            var list = new List<KeyValuePair<string, string>>(entries);
            list.Sort((a, b) => string.CompareOrdinal(a.Key, b.Key));
            var text = new StringBuilder("{\n");
            for (int n = 0; n < list.Count; n++)
            {
                text.Append(' ').Append(Quote(list[n].Key)).Append(": ").Append(Quote(list[n].Value));
                text.Append(n + 1 < list.Count ? ",\n" : "\n");
            }
            return text.Append("}\n").ToString();
        }

        public static string Quote(string value)
        {
            var text = new StringBuilder("\"");
            foreach (char c in value)
            {
                switch (c)
                {
                    case '"': text.Append("\\\""); break;
                    case '\\': text.Append("\\\\"); break;
                    case '\n': text.Append("\\n"); break;
                    case '\r': text.Append("\\r"); break;
                    case '\t': text.Append("\\t"); break;
                    default:
                        if (c < 0x20) text.Append("\\u").Append(((int)c).ToString("x4", CultureInfo.InvariantCulture));
                        else text.Append(c);
                        break;
                }
            }
            return text.Append('"').ToString();
        }

        private static void Skip(string s, ref int i)
        {
            while (i < s.Length && (char.IsWhiteSpace(s[i]) || s[i] == '\uFEFF')) i++;
        }

        private static string ReadString(string s, ref int i)
        {
            if (s[i] != '"') throw new FormatException("string expected at " + i);
            i++;
            var text = new StringBuilder();
            while (i < s.Length)
            {
                char c = s[i++];
                if (c == '"') return text.ToString();
                if (c != '\\') { text.Append(c); continue; }
                if (i >= s.Length) break;
                char e = s[i++];
                switch (e)
                {
                    case 'n': text.Append('\n'); break;
                    case 'r': text.Append('\r'); break;
                    case 't': text.Append('\t'); break;
                    case 'b': text.Append('\b'); break;
                    case 'f': text.Append('\f'); break;
                    case 'u':
                        text.Append((char)int.Parse(s.Substring(i, 4), NumberStyles.HexNumber, CultureInfo.InvariantCulture));
                        i += 4;
                        break;
                    default: text.Append(e); break;
                }
            }
            throw new FormatException("unterminated string");
        }

        private static void SkipValue(string s, ref int i)
        {
            int depth = 0;
            while (i < s.Length)
            {
                char c = s[i];
                if (c == '"') { ReadString(s, ref i); if (depth == 0) return; continue; }
                if (c == '{' || c == '[') depth++;
                else if (c == '}' || c == ']')
                {
                    if (depth == 0) return;
                    depth--;
                    if (depth == 0) { i++; return; }
                }
                else if (c == ',' && depth == 0) return;
                i++;
            }
        }
    }
}
