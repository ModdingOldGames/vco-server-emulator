using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using OpenVCO.Formats.Ini;

namespace OpenVCO.Formats.Ui
{
    /// <summary>
    /// Display strings used by the UI. The client keeps them in INI-shaped ".idres" files
    /// (<c>[KEY]</c> then <c>name=Text</c>): resource/UI/lang/china/mapped/{TextList,ui,namelist}.idres hold the English
    /// text of the 1.21 build (despite the folder name), resource/ui_template/lang/china/mapped/{TextList,ui}.idres hold
    /// the original Chinese. In the English files byte 0x03 stands for a space ("Selling\x03Column").
    /// Install-root Language.ini ([LanguageText] TEXT_*=...) carries the launcher/patcher strings.
    /// </summary>
    public sealed class UiTextTable
    {
        private readonly Dictionary<string, string> _text = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

        public int Count => _text.Count;
        public IEnumerable<KeyValuePair<string, string>> Entries => _text;

        /// <summary>Loads an .idres file; later loads override earlier keys. Returns the number of keys read.</summary>
        public int LoadIdres(string path, Encoding? encoding = null)
        {
            var ini = IniFile.Load(path, encoding);
            int count = 0;
            foreach (var section in ini.Sections)
            {
                if (section.Name.Length == 0) continue;
                string? value = section.Get("name");
                if (value == null) continue;
                _text[section.Name] = Clean(value);
                count++;
            }
            return count;
        }

        /// <summary>Loads a flat <c>KEY=Text</c> section (Language.ini [LanguageText]).</summary>
        public int LoadFlat(string path, string sectionName, Encoding? encoding = null)
        {
            var ini = IniFile.Load(path, encoding);
            var section = ini.GetSection(sectionName);
            if (section == null) return 0;
            int count = 0;
            foreach (var entry in section.Entries)
            {
                if (entry.Value == null) continue;
                _text[entry.Key] = Clean(entry.Value);
                count++;
            }
            return count;
        }

        public bool TryGet(string key, out string text)
        {
            if (key != null && _text.TryGetValue(key, out var found)) { text = found; return true; }
            text = string.Empty;
            return false;
        }

        public string? Get(string key) => TryGet(key, out var t) ? t : null;

        /// <summary>
        /// Resolves a caption attribute: a text id (CtrlT*, UITEXT*, IDName*, Other_*, combo_* ...) becomes its string;
        /// anything else is returned as literal text. Empty stays empty.
        /// </summary>
        public string Resolve(string? captionOrKey)
        {
            if (string.IsNullOrEmpty(captionOrKey)) return string.Empty;
            return TryGet(captionOrKey!, out var t) ? t : Clean(captionOrKey!);
        }

        /// <summary>Replaces the 0x03 space marker and trims.</summary>
        public static string Clean(string text) => I18n.TextFixes.Quotes(I18n.TextFixes.Apply(text.Replace('\u0003', ' ').Trim()));

        /// <summary>
        /// Loads the standard tables of an install: English idres (TextList, ui, namelist), then Language.ini.
        /// Pass <paramref name="chinese"/> to load the ui_template originals instead of the English text.
        /// </summary>
        public static UiTextTable LoadDefault(ResourceLocator locator, bool chinese = false, Encoding? encoding = null)
        {
            var table = new UiTextTable();
            string folder = chinese ? "ui_template/lang/china/mapped" : "UI/lang/china/mapped";
            foreach (string name in new[] { "namelist.idres", "TextList.idres", "ui.idres" })
            {
                string? path = locator.Find(folder + "/" + name) ?? locator.Find("UI/lang/china/mapped/" + name);
                if (path != null) table.LoadIdres(path, encoding);
            }
            string language = Path.Combine(locator.ClientRoot, "..", "Language.ini");
            if (!File.Exists(language)) language = Path.Combine(locator.ClientRoot, "Language.ini");
            if (File.Exists(language)) table.LoadFlat(language, "LanguageText", encoding);
            return table;
        }
    }
}
