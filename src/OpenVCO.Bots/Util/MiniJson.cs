using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;

namespace OpenVCO.Bots.Util
{
    /// <summary>
    /// Small JSON reader (objects -> Dictionary&lt;string, object?&gt;, arrays -> List&lt;object?&gt;, numbers -> double, strings,
    /// bools, null). netstandard2.1 has no System.Text.Json and the bot library must stay dependency-free for Unity.
    /// Tolerates // and /* */ comments and trailing commas like the server's reader.
    /// </summary>
    public static class MiniJson
    {
        public static object? Parse(string text)
        {
            var reader = new Reader(text);
            reader.Skip();
            object? value = reader.Value();
            reader.Skip();
            if (!reader.AtEnd) throw new FormatException($"JSON: unexpected text at {reader.Position}");
            return value;
        }

        public static Dictionary<string, object?>? AsObject(object? value) => value as Dictionary<string, object?>;

        public static List<object?> AsList(object? value) => value as List<object?> ?? new List<object?>();

        public static object? Get(this Dictionary<string, object?> obj, string key)
            => obj.TryGetValue(key, out object? value) ? value : null;

        public static string Str(this Dictionary<string, object?> obj, string key, string fallback = "")
            => obj.TryGetValue(key, out object? value) && value != null ? Convert.ToString(value, CultureInfo.InvariantCulture) ?? fallback : fallback;

        public static double Num(this Dictionary<string, object?> obj, string key, double fallback = 0)
            => obj.TryGetValue(key, out object? value) && value is double number ? number : fallback;

        public static int Int(this Dictionary<string, object?> obj, string key, int fallback = 0)
            => obj.TryGetValue(key, out object? value) && value is double number ? (int)number : fallback;

        public static bool Bool(this Dictionary<string, object?> obj, string key, bool fallback = false)
            => obj.TryGetValue(key, out object? value) && value is bool flag ? flag : fallback;

        private sealed class Reader
        {
            private readonly string _text;
            private int _at;

            public Reader(string text) => _text = text;

            public int Position => _at;
            public bool AtEnd => _at >= _text.Length;

            public void Skip()
            {
                while (_at < _text.Length)
                {
                    char c = _text[_at];
                    if (char.IsWhiteSpace(c) || c == '\uFEFF') _at++;
                    else if (c == '/' && _at + 1 < _text.Length && _text[_at + 1] == '/')
                    {
                        while (_at < _text.Length && _text[_at] != '\n') _at++;
                    }
                    else if (c == '/' && _at + 1 < _text.Length && _text[_at + 1] == '*')
                    {
                        int end = _text.IndexOf("*/", _at + 2, StringComparison.Ordinal);
                        _at = end < 0 ? _text.Length : end + 2;
                    }
                    else break;
                }
            }

            public object? Value()
            {
                if (AtEnd) throw new FormatException("JSON: unexpected end");
                char c = _text[_at];
                switch (c)
                {
                    case '{': return Object();
                    case '[': return Array();
                    case '"': return String();
                    case 't': Expect("true"); return true;
                    case 'f': Expect("false"); return false;
                    case 'n': Expect("null"); return null;
                    default: return Number();
                }
            }

            private void Expect(string word)
            {
                if (string.CompareOrdinal(_text, _at, word, 0, word.Length) != 0) throw new FormatException($"JSON: expected {word} at {_at}");
                _at += word.Length;
            }

            private Dictionary<string, object?> Object()
            {
                var result = new Dictionary<string, object?>(StringComparer.Ordinal);
                _at++;
                while (true)
                {
                    Skip();
                    if (AtEnd) throw new FormatException("JSON: unterminated object");
                    if (_text[_at] == '}') { _at++; return result; }
                    string key = String();
                    Skip();
                    if (AtEnd || _text[_at] != ':') throw new FormatException($"JSON: expected ':' at {_at}");
                    _at++;
                    Skip();
                    result[key] = Value();
                    Skip();
                    if (!AtEnd && _text[_at] == ',') _at++;
                }
            }

            private List<object?> Array()
            {
                var result = new List<object?>();
                _at++;
                while (true)
                {
                    Skip();
                    if (AtEnd) throw new FormatException("JSON: unterminated array");
                    if (_text[_at] == ']') { _at++; return result; }
                    result.Add(Value());
                    Skip();
                    if (!AtEnd && _text[_at] == ',') _at++;
                }
            }

            private string String()
            {
                if (_text[_at] != '"') throw new FormatException($"JSON: expected string at {_at}");
                _at++;
                var builder = new StringBuilder();
                while (true)
                {
                    if (AtEnd) throw new FormatException("JSON: unterminated string");
                    char c = _text[_at++];
                    if (c == '"') return builder.ToString();
                    if (c != '\\') { builder.Append(c); continue; }
                    char e = _text[_at++];
                    switch (e)
                    {
                        case 'n': builder.Append('\n'); break;
                        case 't': builder.Append('\t'); break;
                        case 'r': builder.Append('\r'); break;
                        case 'b': builder.Append('\b'); break;
                        case 'f': builder.Append('\f'); break;
                        case 'u':
                            builder.Append((char)int.Parse(_text.Substring(_at, 4), NumberStyles.HexNumber, CultureInfo.InvariantCulture));
                            _at += 4;
                            break;
                        default: builder.Append(e); break;
                    }
                }
            }

            private double Number()
            {
                int start = _at;
                while (_at < _text.Length && "+-0123456789.eE".IndexOf(_text[_at]) >= 0) _at++;
                if (start == _at) throw new FormatException($"JSON: unexpected '{_text[_at]}' at {_at}");
                return double.Parse(_text.Substring(start, _at - start), NumberStyles.Float, CultureInfo.InvariantCulture);
            }
        }
    }
}
