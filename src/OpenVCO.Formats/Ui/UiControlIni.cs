using System;
using System.Collections.Generic;
using OpenVCO.Formats.Ini;

namespace OpenVCO.Formats.Ui
{
    /// <summary>One section of control.ini / interface_main.ini: a control template or a window layout.</summary>
    public sealed class UiIniTemplate
    {
        private readonly List<KeyValuePair<string, string?>> _entries = new List<KeyValuePair<string, string?>>();

        public UiIniTemplate(string name) { Name = name; }

        public string Name { get; }
        public string Source { get; internal set; } = string.Empty;
        /// <summary>Entries in order; a null value is a bare flag line (CenterX, ShowSelectBar, or a child declared only by its "Child.prop" lines).</summary>
        public IReadOnlyList<KeyValuePair<string, string?>> Entries => _entries;

        public string? Get(string key)
        {
            foreach (var e in _entries)
                if (e.Value != null && string.Equals(e.Key, key, StringComparison.OrdinalIgnoreCase)) return e.Value;
            return null;
        }

        public bool Has(string key)
        {
            foreach (var e in _entries)
                if (string.Equals(e.Key, key, StringComparison.OrdinalIgnoreCase)) return true;
            return false;
        }

        internal void Set(string key, string? value)
        {
            for (int i = 0; i < _entries.Count; i++)
                if (string.Equals(_entries[i].Key, key, StringComparison.OrdinalIgnoreCase))
                {
                    if (value != null || _entries[i].Value == null) _entries[i] = new KeyValuePair<string, string?>(_entries[i].Key, value);
                    return;
                }
            _entries.Add(new KeyValuePair<string, string?>(key, value));
        }

        /// <summary>
        /// Child controls: a key K whose section also has "K.x"/"K.y" lines (value = template section or draw name),
        /// or a bare K with "K.*" property lines (an inline control). Order follows the file.
        /// </summary>
        public IEnumerable<(string Name, string? Template)> Children()
        {
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var e in _entries)
            {
                string key = e.Key;
                if (key.IndexOf('.') >= 0 || !seen.Add(key)) continue;
                bool positioned = Has(key + ".x") || Has(key + ".y");
                if (e.Value != null && positioned) yield return (key, e.Value);
                else if (e.Value == null && HasPrefix(key + ".")) yield return (key, null);
            }
        }

        /// <summary>Properties written in this section for child <paramref name="child"/> ("child.prop = v"), keyed by prop.</summary>
        public Dictionary<string, string?> ChildProperties(string child)
        {
            var result = new Dictionary<string, string?>(StringComparer.OrdinalIgnoreCase);
            string prefix = child + ".";
            foreach (var e in _entries)
                if (e.Key.Length > prefix.Length && e.Key.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
                    result[e.Key.Substring(prefix.Length)] = e.Value;
            return result;
        }

        private bool HasPrefix(string prefix)
        {
            foreach (var e in _entries)
                if (e.Key.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)) return true;
            return false;
        }

        public override string ToString() => "[" + Name + "] " + _entries.Count + " entries";
    }

    /// <summary>
    /// The INI control system (wn_3dwnd.dll): resource/ini/window/control.ini (+ control_En1-8.ow patches) holds control
    /// templates and some window layouts; resource/ini/window/interface_main.ini holds the in-game HUD layouts and colours.
    /// Later files patch earlier sections key by key.
    /// </summary>
    public sealed class UiControlIni
    {
        private readonly Dictionary<string, UiIniTemplate> _templates = new Dictionary<string, UiIniTemplate>(StringComparer.OrdinalIgnoreCase);

        public int Count => _templates.Count;
        public IEnumerable<UiIniTemplate> All => _templates.Values;

        public UiIniTemplate? Get(string? name)
        {
            if (string.IsNullOrEmpty(name)) return null;
            return _templates.TryGetValue(name!.Trim(), out var t) ? t : null;
        }

        public int Load(string path, string? sourceName = null)
        {
            var ini = IniFile.Load(path);
            int count = 0;
            foreach (var section in ini.Sections)
            {
                if (section.Name.Length == 0) continue;
                if (!_templates.TryGetValue(section.Name, out var template))
                {
                    template = new UiIniTemplate(section.Name) { Source = sourceName ?? path };
                    _templates[section.Name] = template;
                }
                foreach (var entry in section.Entries) template.Set(entry.Key, entry.Value);
                count++;
            }
            return count;
        }

        public static UiControlIni LoadDefault(ResourceLocator locator)
        {
            var table = new UiControlIni();
            foreach (string rel in new[] { "ini/window/interface_main.ini", "ini/window/control.ini", "ini/window/control_En1-8.ow" })
            {
                string? p = locator.Find(rel);
                if (p != null) table.Load(p, rel);
            }
            return table;
        }
    }
}
