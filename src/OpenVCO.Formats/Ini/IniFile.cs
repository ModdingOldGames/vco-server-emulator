using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using OpenVCO.Formats.IO;

namespace OpenVCO.Formats.Ini
{
    /// <summary>One line of an INI section: <c>key = value</c>, or a bare word (flag) where <see cref="Value"/> is null.</summary>
    public sealed class IniEntry
    {
        public IniEntry(string key, string? value, int line)
        {
            Key = key;
            Value = value;
            Line = line;
        }

        public string Key { get; }
        /// <summary>Trimmed value, or null for a bare flag line such as <c>Visible</c>.</summary>
        public string? Value { get; }
        /// <summary>1-based source line.</summary>
        public int Line { get; }
        public bool IsFlag => Value == null;

        public override string ToString() => Value == null ? Key : Key + " = " + Value;
    }

    /// <summary>A section; the unnamed section before the first <c>[header]</c> has <see cref="Name"/> "".</summary>
    public sealed class IniSection
    {
        private readonly List<IniEntry> _entries = new List<IniEntry>();

        public IniSection(string name, int line)
        {
            Name = name;
            Line = line;
        }

        public string Name { get; }
        public int Line { get; }
        /// <summary>All entries in file order, duplicates preserved.</summary>
        public IReadOnlyList<IniEntry> Entries => _entries;

        internal void Add(IniEntry entry) => _entries.Add(entry);

        /// <summary>First value for <paramref name="key"/> (case-insensitive), or null.</summary>
        public string? this[string key] => Get(key);

        public string? Get(string key)
        {
            foreach (var entry in _entries)
                if (entry.Value != null && string.Equals(entry.Key, key, StringComparison.OrdinalIgnoreCase))
                    return entry.Value;
            return null;
        }

        /// <summary>Every value for <paramref name="key"/>, in order (duplicate keys are legal in the client's INIs).</summary>
        public IEnumerable<string> GetAll(string key)
        {
            foreach (var entry in _entries)
                if (entry.Value != null && string.Equals(entry.Key, key, StringComparison.OrdinalIgnoreCase))
                    yield return entry.Value;
        }

        public bool ContainsKey(string key) => Get(key) != null;

        /// <summary>True when a bare flag line (no '=') equal to <paramref name="flag"/> exists.</summary>
        public bool HasFlag(string flag)
        {
            foreach (var entry in _entries)
                if (entry.Value == null && string.Equals(entry.Key, flag, StringComparison.OrdinalIgnoreCase))
                    return true;
            return false;
        }

        public IEnumerable<string> Flags
        {
            get
            {
                foreach (var entry in _entries)
                    if (entry.Value == null) yield return entry.Key;
            }
        }

        public int? GetInt(string key)
        {
            string? text = Get(key);
            if (text == null) return null;
            return IniFile.TryParseInt(text, out int value) ? value : (int?)null;
        }

        public float? GetFloat(string key)
        {
            string? text = Get(key);
            if (text == null) return null;
            return IniFile.TryParseFloat(text, out float value) ? value : (float?)null;
        }

        public int GetInt(string key, int fallback) => GetInt(key) ?? fallback;
        public float GetFloat(string key, float fallback) => GetFloat(key) ?? fallback;

        public override string ToString() => "[" + Name + "] (" + _entries.Count + " entries)";
    }

    /// <summary>
    /// Tolerant reader for the client's INI files.
    /// <list type="bullet">
    /// <item>Lines whose first non-blank characters are <c>;</c> or <c>//</c> are comments.
    /// A <c>;</c> later in a line is data (the client uses it as a list separator: <c>LayerAdd=sun_trace:12;shadow:12</c>).</item>
    /// <item>Lines without '=' are flags (e.g. <c>Visible</c>, <c>CITY</c>).</item>
    /// <item>Duplicate sections and keys are preserved in order.</item>
    /// <item>Bytes are scanned GBK-aware (a lead byte 0x81-0xFE swallows its trail byte) so a trail byte that
    /// happens to equal '[' ']' '=' cannot split a token; text is decoded as Latin-1 (lossless) unless an encoding is given.</item>
    /// </list>
    /// </summary>
    public sealed class IniFile
    {
        private readonly List<IniSection> _sections = new List<IniSection>();

        private IniFile()
        {
        }

        /// <summary>All sections in file order; index 0 is the unnamed global section.</summary>
        public IReadOnlyList<IniSection> Sections => _sections;
        public IniSection Global => _sections[0];

        /// <summary>First section with this name (case-insensitive), or null.</summary>
        public IniSection? this[string name] => GetSection(name);

        public IniSection? GetSection(string name)
        {
            foreach (var section in _sections)
                if (string.Equals(section.Name, name, StringComparison.OrdinalIgnoreCase))
                    return section;
            return null;
        }

        /// <summary>Value of <paramref name="key"/> in section <paramref name="section"/> (use "" for the global section).</summary>
        public string? Get(string section, string key) => GetSection(section)?.Get(key);

        public static IniFile Load(string path, Encoding? encoding = null, bool gbkAware = true) => Parse(File.ReadAllBytes(path), encoding, gbkAware);

        public static IniFile Parse(string text) => Parse(Latin1.GetBytes(text), null, false);

        public static IniFile Parse(byte[] data, Encoding? encoding = null, bool gbkAware = true)
        {
            var ini = new IniFile();
            var current = new IniSection(string.Empty, 0);
            ini._sections.Add(current);
            int start = 0, lineNumber = 0;
            int offset = data.Length >= 3 && data[0] == 0xEF && data[1] == 0xBB && data[2] == 0xBF ? 3 : 0;
            start = offset;
            while (start <= data.Length)
            {
                int end = start;
                while (end < data.Length && data[end] != (byte)'\n') end++;
                lineNumber++;
                int lineEnd = end;
                if (lineEnd > start && data[lineEnd - 1] == (byte)'\r') lineEnd--;
                ParseLine(ini, ref current, data, start, lineEnd, lineNumber, encoding, gbkAware);
                if (end >= data.Length) break;
                start = end + 1;
            }
            return ini;
        }

        private static void ParseLine(IniFile ini, ref IniSection current, byte[] data, int start, int end, int lineNumber, Encoding? encoding, bool gbkAware)
        {
            while (start < end && IsBlank(data[start])) start++;
            while (end > start && IsBlank(data[end - 1])) end--;
            if (start >= end) return;
            byte first = data[start];
            if (first == (byte)';' || first == (byte)'#') return;
            if (first == (byte)'/' && start + 1 < end && data[start + 1] == (byte)'/') return;

            if (first == (byte)'[')
            {
                int close = Find(data, start + 1, end, (byte)']', gbkAware);
                if (close > start)
                {
                    current = new IniSection(Decode(data, start + 1, close, encoding).Trim(), lineNumber);
                    ini._sections.Add(current);
                    return;
                }
            }

            int equals = Find(data, start, end, (byte)'=', gbkAware);
            if (equals < 0)
            {
                current.Add(new IniEntry(Decode(data, start, end, encoding), null, lineNumber));
                return;
            }
            string key = Decode(data, start, equals, encoding).Trim();
            string value = Decode(data, equals + 1, end, encoding).Trim();
            current.Add(new IniEntry(key, value, lineNumber));
        }

        private static bool IsBlank(byte b) => b == (byte)' ' || b == (byte)'\t' || b == 0;

        private static int Find(byte[] data, int start, int end, byte target, bool gbkAware)
        {
            for (int i = start; i < end; i++)
            {
                byte b = data[i];
                if (b == target) return i;
                if (gbkAware && b >= 0x81 && b <= 0xFE && i + 1 < end) i++;
            }
            return -1;
        }

        private static string Decode(byte[] data, int start, int end, Encoding? encoding)
        {
            if (end <= start) return string.Empty;
            return encoding == null ? Latin1.GetString(new ReadOnlySpan<byte>(data, start, end - start)) : encoding.GetString(data, start, end - start);
        }

        public static bool TryParseInt(string text, out int value)
        {
            text = text.Trim();
            if (text.StartsWith("0x", StringComparison.OrdinalIgnoreCase))
                return int.TryParse(text.Substring(2), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out value);
            if (int.TryParse(text, NumberStyles.Integer, CultureInfo.InvariantCulture, out value)) return true;
            if (float.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out float f) && Math.Abs(f) < int.MaxValue)
            {
                value = (int)f;
                return true;
            }
            return false;
        }

        public static bool TryParseFloat(string text, out float value)
        {
            text = text.Trim();
            if (text.EndsWith("f", StringComparison.OrdinalIgnoreCase)) text = text.Substring(0, text.Length - 1);
            return float.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out value);
        }

        /// <summary>Strips one pair of surrounding double quotes.</summary>
        public static string Unquote(string text)
        {
            text = text.Trim();
            return text.Length >= 2 && text[0] == '"' && text[text.Length - 1] == '"' ? text.Substring(1, text.Length - 2) : text;
        }
    }
}
