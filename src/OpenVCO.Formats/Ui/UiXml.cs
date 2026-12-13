using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using OpenVCO.Formats.IO;

namespace OpenVCO.Formats.Ui
{
    /// <summary>One element of a UI XML file with its attributes in file order (names compared case-insensitively).</summary>
    public sealed class UiXmlNode
    {
        private readonly List<KeyValuePair<string, string>> _attributes = new List<KeyValuePair<string, string>>();
        private readonly List<UiXmlNode> _children = new List<UiXmlNode>();

        public UiXmlNode(string element, int line)
        {
            Element = element;
            Line = line;
        }

        public string Element { get; }
        public int Line { get; }
        public UiXmlNode? Parent { get; internal set; }
        public IReadOnlyList<KeyValuePair<string, string>> Attributes => _attributes;
        public IReadOnlyList<UiXmlNode> Children => _children;

        public string? this[string name] => Get(name);

        public string? Get(string name)
        {
            foreach (var a in _attributes)
                if (string.Equals(a.Key, name, StringComparison.OrdinalIgnoreCase)) return a.Value;
            return null;
        }

        public void Set(string name, string value)
        {
            for (int i = 0; i < _attributes.Count; i++)
                if (string.Equals(_attributes[i].Key, name, StringComparison.OrdinalIgnoreCase))
                {
                    _attributes[i] = new KeyValuePair<string, string>(_attributes[i].Key, value);
                    return;
                }
            _attributes.Add(new KeyValuePair<string, string>(name, value));
        }

        public void AddChild(UiXmlNode child)
        {
            child.Parent = this;
            _children.Add(child);
        }

        public IEnumerable<UiXmlNode> Descendants()
        {
            foreach (var c in _children)
            {
                yield return c;
                foreach (var d in c.Descendants()) yield return d;
            }
        }

        public override string ToString() => "<" + Element + (Get("name") is string n ? " name=" + n : "") + "> (" + _children.Count + " children)";
    }

    /// <summary>
    /// Tolerant reader for the client's UI XML (XMLSpy-authored, declared GB2312 or UTF-8). Only the structure matters:
    /// elements and attributes are ASCII, Chinese appears in comments. Text is decoded per the declaration when an
    /// encoding for GB2312 is supplied, otherwise Latin-1 (lossless bytes). Mismatched end tags are recovered and
    /// reported in <see cref="Warnings"/> rather than failing.
    /// </summary>
    public sealed class UiXmlDocument
    {
        private UiXmlDocument(UiXmlNode root) { Root = root; }

        /// <summary>Synthetic root (element "#document") whose children are the top-level elements.</summary>
        public UiXmlNode Root { get; }
        public string DeclaredEncoding { get; private set; } = string.Empty;
        public List<string> Warnings { get; } = new List<string>();

        public static UiXmlDocument Load(string path, Encoding? gbk = null) => Parse(File.ReadAllBytes(path), gbk);

        public static UiXmlDocument Parse(byte[] data, Encoding? gbk = null)
        {
            int start = data.Length >= 3 && data[0] == 0xEF && data[1] == 0xBB && data[2] == 0xBF ? 3 : 0;
            string head = Latin1.GetString(new ReadOnlySpan<byte>(data, start, Math.Min(200, data.Length - start)));
            string declared = string.Empty;
            int enc = head.IndexOf("encoding=", StringComparison.OrdinalIgnoreCase);
            if (enc >= 0 && enc + 10 < head.Length)
            {
                char q = head[enc + 9];
                int end = head.IndexOf(q, enc + 10);
                if (end > enc) declared = head.Substring(enc + 10, end - enc - 10);
            }
            Encoding encoding;
            if (declared.Equals("UTF-8", StringComparison.OrdinalIgnoreCase) || start == 3) encoding = new UTF8Encoding(false, false);
            else if (gbk != null) encoding = gbk;
            else encoding = Latin1Encoding.Instance;
            string text = encoding.GetString(data, start, data.Length - start);
            var doc = Parse(text);
            doc.DeclaredEncoding = declared;
            return doc;
        }

        public static UiXmlDocument Parse(string text)
        {
            var root = new UiXmlNode("#document", 0);
            var doc = new UiXmlDocument(root);
            var current = root;
            int i = 0, line = 1, n = text.Length;
            while (i < n)
            {
                char c = text[i];
                if (c == '\n') { line++; i++; continue; }
                if (c != '<') { i++; continue; }
                if (Starts(text, i, "<!--"))
                {
                    int end = text.IndexOf("-->", i + 4, StringComparison.Ordinal);
                    int stop = end < 0 ? n : end + 3;
                    line += Count(text, i, stop);
                    i = stop;
                    continue;
                }
                if (Starts(text, i, "<?") || Starts(text, i, "<!"))
                {
                    int end = text.IndexOf('>', i + 2);
                    int stop = end < 0 ? n : end + 1;
                    line += Count(text, i, stop);
                    i = stop;
                    continue;
                }
                if (i + 1 < n && text[i + 1] == '/')
                {
                    int end = text.IndexOf('>', i + 2);
                    if (end < 0) break;
                    string name = text.Substring(i + 2, end - i - 2).Trim();
                    line += Count(text, i, end);
                    i = end + 1;
                    var probe = current;
                    while (probe != root && !string.Equals(probe.Element, name, StringComparison.OrdinalIgnoreCase)) probe = probe.Parent!;
                    if (probe == root) { doc.Warnings.Add("line " + line + ": stray </" + name + ">"); continue; }
                    if (probe != current) doc.Warnings.Add("line " + line + ": </" + name + "> closes unclosed <" + current.Element + ">");
                    current = probe.Parent!;
                    continue;
                }
                // start tag
                int p = i + 1;
                int nameStart = p;
                while (p < n && !char.IsWhiteSpace(text[p]) && text[p] != '>' && text[p] != '/') p++;
                string element = text.Substring(nameStart, p - nameStart);
                var node = new UiXmlNode(element, line);
                bool selfClosing = false;
                while (p < n)
                {
                    char ch = text[p];
                    if (ch == '\n') { line++; p++; continue; }
                    if (char.IsWhiteSpace(ch)) { p++; continue; }
                    if (ch == '>') { p++; break; }
                    if (ch == '/' && p + 1 < n && text[p + 1] == '>') { selfClosing = true; p += 2; break; }
                    int an = p;
                    while (p < n && text[p] != '=' && !char.IsWhiteSpace(text[p]) && text[p] != '>' && text[p] != '/') p++;
                    string attr = text.Substring(an, p - an);
                    while (p < n && char.IsWhiteSpace(text[p])) { if (text[p] == '\n') line++; p++; }
                    if (p < n && text[p] == '=')
                    {
                        p++;
                        while (p < n && char.IsWhiteSpace(text[p])) { if (text[p] == '\n') line++; p++; }
                        string value;
                        if (p < n && (text[p] == '"' || text[p] == '\''))
                        {
                            char q = text[p];
                            int close = text.IndexOf(q, p + 1);
                            if (close < 0) close = n;
                            value = text.Substring(p + 1, close - p - 1);
                            line += Count(text, p, close);
                            p = Math.Min(n, close + 1);
                        }
                        else
                        {
                            int vs = p;
                            while (p < n && !char.IsWhiteSpace(text[p]) && text[p] != '>') p++;
                            value = text.Substring(vs, p - vs);
                        }
                        if (attr.Length > 0) node.Set(attr, Unescape(value));
                    }
                    else if (attr.Length > 0) node.Set(attr, string.Empty);
                    else p++;
                }
                current.AddChild(node);
                if (!selfClosing) current = node;
                i = p;
            }
            if (current != root) doc.Warnings.Add("unclosed <" + current.Element + "> at end of file");
            return doc;
        }

        private static bool Starts(string text, int at, string prefix) => string.CompareOrdinal(text, at, prefix, 0, prefix.Length) == 0;

        private static int Count(string text, int from, int to)
        {
            int lines = 0;
            for (int k = from; k < to && k < text.Length; k++) if (text[k] == '\n') lines++;
            return lines;
        }

        private static string Unescape(string value)
        {
            if (value.IndexOf('&') < 0) return value;
            var sb = new StringBuilder(value.Length);
            for (int k = 0; k < value.Length; k++)
            {
                char c = value[k];
                if (c == '&')
                {
                    int semi = value.IndexOf(';', k + 1);
                    if (semi > k)
                    {
                        string entity = value.Substring(k + 1, semi - k - 1);
                        string? rep = entity switch { "amp" => "&", "lt" => "<", "gt" => ">", "quot" => "\"", "apos" => "'", _ => null };
                        if (rep == null && entity.StartsWith("#"))
                        {
                            bool hex = entity.StartsWith("#x", StringComparison.OrdinalIgnoreCase);
                            if (int.TryParse(hex ? entity.Substring(2) : entity.Substring(1), hex ? System.Globalization.NumberStyles.HexNumber : System.Globalization.NumberStyles.Integer, System.Globalization.CultureInfo.InvariantCulture, out int code))
                                rep = char.ConvertFromUtf32(code);
                        }
                        if (rep != null) { sb.Append(rep); k = semi; continue; }
                    }
                }
                sb.Append(c);
            }
            return sb.ToString();
        }

        /// <summary>Minimal Latin-1 Encoding (netstandard2.1 has Encoding.Latin1 only from .NET 5).</summary>
        private sealed class Latin1Encoding : Encoding
        {
            public static readonly Latin1Encoding Instance = new Latin1Encoding();
            public override int GetByteCount(char[] chars, int index, int count) => count;
            public override int GetBytes(char[] chars, int charIndex, int charCount, byte[] bytes, int byteIndex)
            {
                for (int k = 0; k < charCount; k++) bytes[byteIndex + k] = (byte)chars[charIndex + k];
                return charCount;
            }
            public override int GetCharCount(byte[] bytes, int index, int count) => count;
            public override int GetChars(byte[] bytes, int byteIndex, int byteCount, char[] chars, int charIndex)
            {
                for (int k = 0; k < byteCount; k++) chars[charIndex + k] = (char)bytes[byteIndex + k];
                return byteCount;
            }
            public override int GetMaxByteCount(int charCount) => charCount;
            public override int GetMaxCharCount(int byteCount) => byteCount;
        }
    }
}
