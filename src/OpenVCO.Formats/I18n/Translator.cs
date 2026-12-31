using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;

namespace OpenVCO.Formats.I18n
{
    /// <summary>
    /// The text of one language (docs/i18n.md). Two kinds of table:
    /// <list type="bullet">
    /// <item>English-keyed ("msgid" tables: system, quests, dialogue, names, client-ui ...): key = the English text the game
    /// shows; a key with {0}, {1} holes is a template for text built at run time ("You buy {0} x {1}.").</item>
    /// <item>Keyed tables (strings: the client's IDName/CtrlT keys; clienttext: NpcTxt..., task:N): key = the 0.70 key.</item>
    /// </list>
    /// <see cref="Translate"/> tries, in order: the exact text, the text without surrounding blanks, the most specific
    /// template (its holes translated in turn when they are names), then line by line, then put together from parts (a
    /// message the server builds from several strings: every part has its own entry). Unknown text stays English.
    /// Thread-safe for reading once loaded.
    /// </summary>
    public sealed class Translator
    {
        private static readonly Regex Hole = new Regex(@"\{(\d+)\}", RegexOptions.CultureInvariant);
        private static readonly Regex Slot = new Regex(@"\$\{(\d+):\w+\}", RegexOptions.CultureInvariant);

        private readonly Dictionary<string, string> _exact = new Dictionary<string, string>(StringComparer.Ordinal);
        private readonly Dictionary<string, Dictionary<string, string>> _keyed = new Dictionary<string, Dictionary<string, string>>(StringComparer.OrdinalIgnoreCase);
        private readonly List<Template> _templates = new List<Template>();
        private readonly Dictionary<string, string> _templateText = new Dictionary<string, string>(StringComparer.Ordinal);
        private bool _sorted = true;

        public Translator(string language) => Language = Languages.Normalize(language);

        public string Language { get; }

        public bool IsEnglish => Language == Languages.English;

        /// <summary>English-keyed entries (exact texts and templates).</summary>
        // published entries under the hash of a text setup cannot find (HiddenKey.Late); hashed is only a text of a listed length
        private readonly Dictionary<string, string> _late = new Dictionary<string, string>(StringComparer.Ordinal);
        private readonly HashSet<int> _lateLengths = new HashSet<int>();

        private bool Known(string english, out string text)
        {
            if (_exact.TryGetValue(english, out text!)) return true;
            return _lateLengths.Contains(english.Length) && _late.TryGetValue(HiddenKey.Late(english), out text!);
        }

        public int Count => _exact.Count + _templates.Count;

        public int TemplateCount => _templates.Count;

        /// <summary>Adds an English-keyed table; later tables win. Empty values are ignored (left to English).</summary>
        public void AddTable(IDictionary<string, string> table)
        {
            lock (_templates)
            {
                var replaced = new HashSet<string>(StringComparer.Ordinal);
                var slots = new Dictionary<string, string>(StringComparer.Ordinal);
                foreach (var entry in table)
                {
                    if (entry.Key.StartsWith(HiddenKey.LatePrefix, StringComparison.Ordinal) && !string.IsNullOrEmpty(entry.Value) &&
                        entry.Key.IndexOf(':', HiddenKey.LatePrefix.Length) is > 0 and int colon && int.TryParse(entry.Key.Substring(HiddenKey.LatePrefix.Length, colon - HiddenKey.LatePrefix.Length), out int length))
                    {
                        _late[entry.Key] = entry.Value;
                        _lateLengths.Add(length);
                    }
                    if (entry.Key.Length == 0 || string.IsNullOrEmpty(entry.Value) || entry.Key[0] == '_') continue;
                    if (IsTemplate(entry.Key)) replaced.Add(entry.Key);
                    else _exact[entry.Key] = entry.Value;
                    // an install text with a slot arrives here with the slot filled: "${0:temp_s}, why are you back?"
                    if (Slot.IsMatch(entry.Key)) slots[Slot.Replace(entry.Key, "{$1}")] = Slot.Replace(entry.Value, "{$1}");
                }
                _parts = null;
                _composed.Clear();
                if (replaced.Count == 0 && slots.Count == 0) return;
                _templates.RemoveAll(t => replaced.Contains(t.Key) || slots.ContainsKey(t.Key));
                foreach (string key in replaced) { _templates.Add(new Template(key, table[key])); _templateText[key] = table[key]; }
                foreach (var slot in slots) { _templates.Add(new Template(slot.Key, slot.Value)); _templateText[slot.Key] = slot.Value; }
                _sorted = false;
            }
        }

        /// <summary>Adds a keyed table under a name ("strings", "clienttext"); later tables win per key.</summary>
        public void AddKeyed(string name, IDictionary<string, string> table)
        {
            if (!_keyed.TryGetValue(name, out var keyed)) _keyed[name] = keyed = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            foreach (var entry in table)
                if (!string.IsNullOrEmpty(entry.Value) && entry.Key.Length > 0 && entry.Key[0] != '_') keyed[entry.Key] = entry.Value;
        }

        /// <summary>A keyed table's entries (empty when none was loaded).</summary>
        public IReadOnlyDictionary<string, string> Keyed(string name)
            => _keyed.TryGetValue(name, out var keyed) ? keyed : (IReadOnlyDictionary<string, string>)new Dictionary<string, string>();

        /// <summary>The text of a keyed entry, or null.</summary>
        public string? Key(string table, string key)
            => key != null && _keyed.TryGetValue(table, out var keyed) && keyed.TryGetValue(key, out var text) ? text : null;

        /// <summary>
        /// For each English text of a keyed table (e.g. namelist key -> "Impure Mineral"), adds the translated entry of the
        /// same key as an English-keyed entry, unless one exists already: item names inside sentences ("You buy 3 x Impure
        /// Mineral") translate through the templates' holes. Texts shared by keys with different translations keep the first.
        /// </summary>
        public void AddByEnglish(string table, IEnumerable<KeyValuePair<string, string>> englishByKey)
        {
            if (!_keyed.TryGetValue(table, out var keyed)) return;
            foreach (var entry in englishByKey)
            {
                string english = entry.Value?.Trim() ?? "";
                if (english.Length == 0 || _exact.ContainsKey(english) || IsTemplate(english)) continue;
                if (keyed.TryGetValue(entry.Key, out var text)) { _exact[english] = text; _parts = null; }
            }
        }

        /// <summary>
        /// The reverse of <see cref="AddByEnglish"/>: keys of a keyed table that have no entry get the English-keyed
        /// translation of their English text (the machine translations of keyed tables are kept by English text, once per
        /// distinct text: data/i18n/&lt;lang&gt;/strings-by-english.json). Blanks in the English are collapsed for the lookup.
        /// </summary>
        public int FillKeyed(string table, IEnumerable<KeyValuePair<string, string>> englishByKey)
        {
            if (!_keyed.TryGetValue(table, out var keyed)) _keyed[table] = keyed = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            int filled = 0;
            foreach (var entry in englishByKey)
            {
                if (keyed.ContainsKey(entry.Key) || string.IsNullOrEmpty(entry.Value)) continue;
                string english = Collapse(entry.Value);
                if (Known(english, out var text)) { keyed[entry.Key] = text; filled++; }
            }
            return filled;
        }

        /// <summary>Whitespace runs as one space, trimmed (the form the tools key client texts by).</summary>
        public static string Collapse(string text) => Regex.Replace(text.Replace('\u0003', ' '), @"\s+", " ").Trim();

        public static bool IsTemplate(string key) => key.IndexOf('{') >= 0 && Hole.IsMatch(key);

        /// <summary>The exact entry of an English text, or null.</summary>
        public string? Exact(string english) => english != null && Known(english, out var text) ? text : null;

        /// <summary>The text of a template as it stands, holes and all, or null: for a caller that fills the holes itself.</summary>
        public string? TemplateText(string key)
        {
            lock (_templates) return _templateText.TryGetValue(key, out var text) ? text : null;
        }

        /// <summary>The text in this language; English (unchanged) when nothing matches.</summary>
        public string Translate(string? english) => TryTranslate(english, out string text) ? text : english ?? "";

        /// <summary>For the search for untranslated text (tools/i18n/missing.py): called with a text no entry matches, or with
        /// the untranslated part of a matched template and that template. Null (off) in normal play.</summary>
        public Action<string, string?>? Missed { get; set; }

        /// <summary>Whether a text that matches nothing whole is put together from the entries that make it up. Off for chat:
        /// a player's own line must not be translated because it contains a known phrase.</summary>
        public bool FromParts { get; set; } = true;

        /// <summary>The way back to English (the client's Loc.ToEnglish, tables inverted): in a line about a person all holes stay as they
        /// are, what he said included.</summary>
        public bool ToEnglish { get; set; }

        /// <summary>The lines that name a person, by their English, and which holes are names. A name is no word: "Marco wants to trade
        /// with you" was answered to a captain "Frame", because marco is Spanish for the frame of a picture.</summary>
        private static readonly Dictionary<string, int[]> People = new Dictionary<string, int[]>(StringComparer.Ordinal)
        {
            ["{0} wants to trade with you. Select {1} and click Exchange to accept."] = new[] { 0, 1 },
            ["{0} refuses trade requests."] = new[] { 0 },
            ["{0} refuses team invitations."] = new[] { 0 },
            ["{0} invites you to join a team."] = new[] { 0 },
            ["{0} asks to join {1}."] = new[] { 0, 1 },
            ["{0} attacks you!"] = new[] { 0 },
            ["{0} attacks your ship!"] = new[] { 0 },
            ["The duel between {0} and {1} begins! ({2} seconds)"] = new[] { 0, 1 },
            ["{0} wins the duel against {1}."] = new[] { 0, 1 },
            ["{0} ran from the duel; {1} wins."] = new[] { 0, 1 },
            ["[Whisper] {0}: {1}"] = new[] { 0 },
        };

        // the last texts that needed the slow way (null: nothing fits), so a notice sent to many players costs one search
        private readonly Dictionary<string, string?> _composed = new Dictionary<string, string?>(StringComparer.Ordinal);

        /// <summary>Stands before a text that is to stay as it is, whole: speech of a road whose page has no translation yet. Known words
        /// inside it would give a sentence in two languages. The client takes the sign away (Loc.Tr).</summary>
        public const char AsItIs = '\u0001';

        public bool TryTranslate(string? english, out string text)
        {
            if (!string.IsNullOrEmpty(english) && english![0] == AsItIs) { text = english; return false; }
            if (!IsEnglish && _parts == null) Parts();   // built once, not at the cost of the first text
            _until = Stopwatch.GetTimestamp() + Budget;
            bool found = TryTranslate(english, 0, out text);
            if (!found && Missed != null && !IsEnglish && english != null && HasLetters(english)) Missed(english, null);
            return found;
        }

        private bool TryTranslate(string? english, int depth, out string text)
        {
            text = english ?? "";
            if (IsEnglish || string.IsNullOrEmpty(english)) return false;
            if (Known(english!, out var found)) { text = found; return true; }
            string trimmed = english!.Trim();
            if (trimmed.Length == 0) return false;
            if (trimmed.Length != english.Length && Known(trimmed, out found))
            {
                text = Keep(english, trimmed, found);
                return true;
            }
            if (!HasLetters(trimmed)) return false;
            if (FromParts)
                foreach (string article in Articles)   // "the Crete Peg Leg Raiding Ship"
                    if (trimmed.StartsWith(article, StringComparison.Ordinal) && _exact.TryGetValue(trimmed.Substring(article.Length), out found))
                    {
                        text = Keep(english, trimmed, found);
                        return true;
                    }
            if (FromParts && Labelled(trimmed, out found))
            {
                text = Keep(english, trimmed, found);
                return true;
            }
            // before the templates: "150 Leather, 150 Level 4 Timber" also fits "{0}{1} Level {2}"
            if (depth > 0 && CountedGoods(trimmed, out found))
            {
                text = Keep(english, trimmed, found);
                return true;
            }
            if (depth < 3 && TryTemplate(trimmed, depth, out found))
            {
                text = Keep(english, trimmed, found);
                return true;
            }
            // a part of a message keeps the blank that joins it to the next (" You win {0} points.", "{0} seconds, then ")
            if (depth < 3 && trimmed.Length != english.Length && TryTemplate(english, depth, out found)) { text = found; return true; }
            if (depth == 0 && english.IndexOf('\n') >= 0)
            {
                string[] lines = english.Split('\n');
                bool any = false;
                for (int i = 0; i < lines.Length; i++)
                {
                    bool cr = lines[i].EndsWith("\r", StringComparison.Ordinal);
                    string line = cr ? lines[i].Substring(0, lines[i].Length - 1) : lines[i];
                    if (TryTranslate(line, 1, out string done)) { lines[i] = done + (cr ? "\r" : ""); any = true; }
                }
                if (any) { text = string.Join("\n", lines); return true; }
            }
            if (depth > 0 && NameWithTitle(trimmed, out found))
            {
                text = Keep(english, trimmed, found);
                return true;
            }
            if (FromParts && depth < 2 && trimmed.Length >= 24 && TryParts(english, depth, out found)) { text = found; return true; }
            return false;
        }

        /// <summary>A person's label, as windows and lists show it: "Verne, Profession Mentor" (NpcNameTable.Label).</summary>
        private bool Labelled(string english, out string text)
        {
            text = english;
            int at = english.IndexOf(", ", StringComparison.Ordinal);
            if (at <= 0 || at > 30 || at + 2 >= english.Length || !char.IsUpper(english[0]) || !char.IsUpper(english[at + 2]) || !_exact.TryGetValue(english.Substring(at + 2), out var title)) return false;
            string name = english.Substring(0, at);
            if (_exact.TryGetValue(name, out var known)) name = known;
            text = name + (Language == "zh" ? "，" : ", ") + title;
            return true;
        }

        /// <summary>The articles a task asks for: "40 Mutton, 40 Beef, 1 Merchant Prince Hat". Every one must be known.</summary>
        private bool CountedGoods(string english, out string text)
        {
            text = english;
            if (!CountedList.IsMatch(english)) return false;
            bool all = true, zh = Language == "zh";
            string list = Counted.Replace(english, m =>
            {
                if (!_exact.TryGetValue(m.Groups[2].Value, out var article)) { all = false; return m.Value; }
                return (m.Index > 0 ? zh ? "、" : ", " : "") + m.Groups[1].Value + (zh ? "份" : " ") + article;
            });
            if (!all) return false;
            text = list;
            return true;
        }

        /// <summary>Inside a sentence: a list of articles, a list of short lines, or a person with a title ("Verne the
        /// Profession Mentor", shown as "Verne (Berufsmentor)" like the name plates).</summary>
        private bool NameWithTitle(string english, out string text)
        {
            text = english;
            if (Amounts.IsMatch(english))
            {
                // a list of articles: "3 x Pearl (1/3), 2 x Dye"
                bool all = true;
                text = Amounts.Replace(english, m =>
                {
                    if (!_exact.TryGetValue(m.Groups[2].Value, out var article)) { all = false; return m.Value; }
                    return m.Groups[1].Value + article + m.Groups[3].Value;
                });
                if (all) return true;
                text = english;
            }
            if (ListOfNames(english, out text)) return true;
            if (english.IndexOf("; ", StringComparison.Ordinal) > 0)
            {
                // a list of short lines: "Athens: held by the crown; Madeira: held by Red Guild"
                string[] lines = english.Split(new[] { "; " }, StringSplitOptions.None);
                bool all = true;
                for (int i = 0; i < lines.Length && all; i++)
                {
                    int colon = lines[i].IndexOf(": ", StringComparison.Ordinal);
                    if (colon <= 0 || !_exact.TryGetValue(lines[i].Substring(0, colon), out var head)) all = false;
                    else if (TryTranslate(lines[i].Substring(colon + 2), 2, out var rest)) lines[i] = head + ": " + rest;
                    else all = false;
                }
                if (all) { text = string.Join("; ", lines); return true; }
            }
            int at = english.IndexOf(" the ", StringComparison.Ordinal);
            if (at <= 0 || at > 30 || !char.IsUpper(english[0]) || !_exact.TryGetValue(english.Substring(at + 5), out var title)) return false;
            string name = english.Substring(0, at);
            if (_exact.TryGetValue(name, out var known)) name = known;
            text = Language == "zh" ? name + "（" + title + "）" : name + " (" + title + ")";
            return true;
        }

        /// <summary>A list of names, each perhaps with something in brackets: "Tortue (Tailor, level 25-95), Algiers (Tailor)". Every
        /// name must be known.</summary>
        private bool ListOfNames(string english, out string text)
        {
            text = english;
            if (!NameList.IsMatch(english)) return false;
            bool all = true, zh = Language == "zh";
            string list = NameInList.Replace(english, m =>
            {
                if (!all || !_exact.TryGetValue(m.Groups[1].Value, out var name)) { all = false; return m.Value; }
                if (m.Groups[2].Success)
                {
                    string[] inside = m.Groups[2].Value.Split(new[] { ", " }, StringSplitOptions.None);
                    for (int i = 0; i < inside.Length && all; i++)
                        if (TryTranslate(inside[i], 2, out var done)) inside[i] = done; else all = false;
                    name += zh ? "（" + string.Join("，", inside) + "）" : " (" + string.Join(", ", inside) + ")";
                }
                return (m.Index > 0 ? zh ? "、" : ", " : "") + name;
            });
            if (!all) return false;
            text = list;
            return true;
        }

        private static readonly Regex NameList = new Regex(@"^\p{Lu}[^,;:()]*(?: \([^()]+\))(?:, \p{Lu}[^,;:()]*(?: \([^()]+\)))*$", RegexOptions.CultureInvariant);
        private static readonly Regex NameInList = new Regex(@"(?:^|, )(\p{Lu}[^,;:()]*?)(?: \(([^()]+)\))(?=, |$)", RegexOptions.CultureInvariant);

        private static readonly Regex Amounts = new Regex(@"(?<=^|, )(\d[\d,.]* x )(.+?)( \(\d+/\d+(?: delivered)?\))?(?=, \d|$)", RegexOptions.CultureInvariant);

        /// <summary>Articles with their numbers and nothing else; a name may have a comma of its own ("Lieutenant, Junior Grade Gun").</summary>
        private static readonly Regex CountedList = new Regex(@"^\d+ (?!x )\p{Lu}[^.;:!?]*$", RegexOptions.CultureInvariant);
        private static readonly Regex Counted = new Regex(@"(?:^|, )(\d+) (?!x )(.+?)(?=, \d|$)", RegexOptions.CultureInvariant);

        private static readonly string[] Articles = { "a ", "an ", "the ", "your ", "The " };

        private const int MostComposed = 512, LongestComposed = 1200;

        private bool TryParts(string english, int depth, out string text)
        {
            text = english;
            if (english.Length > LongestComposed) return false;
            lock (_composed)
                if (Missed == null && _composed.TryGetValue(english, out var before))
                {
                    if (before == null) return false;
                    text = before;
                    return true;
                }
            string? done = Compose(english, depth);
            lock (_composed)
            {
                if (_composed.Count >= MostComposed) _composed.Clear();
                _composed[english] = done;
            }
            if (done == null) return false;
            text = done;
            return true;
        }

        /// <summary>Lays entries end to end over the text, the longest that fits at each place. Null unless they cover
        /// nearly all of it: half a translated sentence reads worse than an English one.</summary>
        private string? Compose(string english, int depth)
        {
            var result = new StringBuilder();
            int position = 0, open = 0, letters = 0, covered = 0;
            foreach (char c in english) if (char.IsLetter(c)) letters++;
            PartIndex parts = Parts();
            while (position < english.Length)
            {
                if (Spent) return null;
                int length = 0;
                string part = "";
                if (english.Length - position >= Shortest && parts.Entries.TryGetValue(english.Substring(position, Shortest), out var keys))
                    foreach (string key in keys)
                    {
                        int end = position + key.Length;
                        // a part ends where a word does; the whole text itself was looked up before
                        if (end > english.Length || (position == 0 && end == english.Length) || (end < english.Length && char.IsLetterOrDigit(english[end - 1]) && char.IsLetterOrDigit(english[end]))) continue;
                        if (string.CompareOrdinal(english, position, key, 0, key.Length) != 0) continue;
                        length = key.Length;
                        part = _exact[key];
                        break;
                    }
                foreach (Template template in parts.At(english, position).Concat(parts.Short))
                {
                    if (template.Literal <= length || template.Head.Length == 0 && position > 0) continue;
                    if (string.CompareOrdinal(english, position, template.Head, 0, template.Head.Length) != 0 || english.IndexOf(template.Anchor, position, StringComparison.Ordinal) < 0) continue;
                    Match match = Try(template.Start, english.Substring(position));
                    if (!match.Success || match.Length <= length || Loose(template, match)) continue;
                    if (match.Length == english.Length) continue;
                    int stop = position + match.Length;   // "{0} sold" is no part of "Plano de armadura de soldado"
                    if (stop < english.Length && char.IsLetterOrDigit(english[stop - 1]) && char.IsLetterOrDigit(english[stop])) continue;
                    length = match.Length;
                    part = Fill(template, match, depth);
                }
                if (length == 0 && english[position] == ' ')
                {
                    // the blank between two sentences, when the next one was not stored with it
                    if (result.Length > 0 && result[result.Length - 1] != ' ') result.Append(' ');
                    position++;
                    continue;
                }
                if (length == 0)
                {
                    // on to the next word
                    int next = position;
                    while (next < english.Length && !char.IsWhiteSpace(english[next])) next++;
                    while (next < english.Length && char.IsWhiteSpace(english[next])) next++;
                    result.Append(english, position, next - position);
                    position = next;
                    if (++open > 12) return null;
                    continue;
                }
                for (int i = position; i < position + length; i++) if (char.IsLetter(english[i])) covered++;
                result.Append(part);
                position += length;
            }
            return covered * 10 >= letters * 8 && covered > 0 ? result.ToString() : null;
        }

        /// <summary>The entries and templates by how they begin, so a long text asks each place for the few that can stand
        /// there: the client looks at every text on screen, most of them translated already.</summary>
        private sealed class PartIndex
        {
            public readonly Dictionary<string, List<string>> Entries = new Dictionary<string, List<string>>(StringComparer.Ordinal);
            public readonly Dictionary<string, List<Template>> Templates = new Dictionary<string, List<Template>>(StringComparer.Ordinal);
            public readonly List<Template> Short = new List<Template>();   // begins with a hole or a word of one or two letters
            private static readonly List<Template> None = new List<Template>();

            public List<Template> At(string text, int position)
                => position + HeadLength <= text.Length && Templates.TryGetValue(text.Substring(position, HeadLength), out var found) ? found : None;
        }

        private const int Shortest = 6, HeadLength = 3;
        private PartIndex? _parts;

        private PartIndex Parts()
        {
            lock (_templates)
            {
                if (_parts != null) return _parts;
                var index = new PartIndex();
                foreach (string key in _exact.Keys)
                {
                    if (key.Length < Shortest) continue;
                    string start = key.Substring(0, Shortest);
                    if (!index.Entries.TryGetValue(start, out var list)) index.Entries[start] = list = new List<string>();
                    list.Add(key);
                }
                foreach (var list in index.Entries.Values) list.Sort((a, b) => b.Length.CompareTo(a.Length));
                foreach (Template template in Sorted())
                {
                    if (template.Tail.Length == 0) continue;   // ends with a hole: no telling where it stops
                    if (template.Head.Length < HeadLength) { index.Short.Add(template); continue; }
                    string start = template.Head.Substring(0, HeadLength);
                    if (!index.Templates.TryGetValue(start, out var list)) index.Templates[start] = list = new List<Template>();
                    list.Add(template);
                }
                return _parts = index;
            }
        }

        /// <summary>A match, or none when the pattern takes too long on this text (many holes, a long text).</summary>
        private static Match Try(Regex pattern, string text)
        {
            if (Spent) return Match.Empty;
            try { return pattern.Match(text); }
            catch (RegexMatchTimeoutException) { return Match.Empty; }
        }

        // The time one text may take, whatever it is: the client translates on its main thread. When it is spent nothing more
        // matches and the text stays as it is. Usual texts take a few milliseconds.
        private static readonly long Budget = Stopwatch.Frequency / 2;
        [ThreadStatic] private static long _until;
        private static bool Spent => Stopwatch.GetTimestamp() > _until;

        private static readonly TimeSpan Patience = TimeSpan.FromMilliseconds(100);   // one pattern

        private List<Template> Sorted()
        {
            lock (_templates)
            {
                if (!_sorted)
                {
                    // most specific first: the longest literal text wins over a looser pattern
                    _templates.Sort((a, b) => b.Literal.CompareTo(a.Literal));
                    _sorted = true;
                }
                return _templates;
            }
        }

        /// <summary>A pattern of little text ("{0} and {1} {2}.") that swallowed a whole sentence: not what it is for.</summary>
        private bool Loose(Template template, Match match)
        {
            for (int n = 0; n < template.Holes; n++)
            {
                string value = match.Groups["h" + n].Value;
                // a long name is a name ("handing in {0}"), and the line of a trade route has a line of its own in its last hole
                if (value.Length > 40 && template.Literal < 16 && template.Key != RouteLine && !CountedList.IsMatch(value) && !Known(value, out _)) return true;
                if (template.Literal < 30 && SentenceEnd.IsMatch(value)) return true;
            }
            return false;
        }

        /// <summary>What a trade route is doing (TradeRouteBehaviour.Status): "Stop 1/2 Genoa: asking for the quest Delicious Orange Juice".</summary>
        private const string RouteLine = "Stop {0}/{1} {2}: {3}";

        /// <summary>A hole holds the end of one sentence and the start of the next, and is no text of its own.</summary>
        private bool Swallowed(Template template, Match match)
        {
            for (int n = 0; n < template.Holes; n++)
            {
                string value = match.Groups["h" + n].Value;
                if (NextSentence.IsMatch(value) && !_exact.ContainsKey(value)) return true;
            }
            return false;
        }

        private static readonly Regex NextSentence = new Regex(@"[a-z0-9)][.!?] +[A-Z]", RegexOptions.CultureInvariant);

        // "Mr. Ether's Cigarette Factory" is one name, not the end of a sentence
        private static readonly Regex SentenceEnd = new Regex(@"[a-z)](?<!\b(?:Mr|Mrs|Dr|St))[.!?] +[A-Z]", RegexOptions.CultureInvariant);

        private string Fill(Template template, Match match, int depth)
        {
            var holes = new string[template.Holes];
            for (int n = 0; n < template.Holes; n++)
            {
                string value = match.Groups["h" + n].Value;
                if (template.Persons != null && (ToEnglish || Array.IndexOf(template.Persons, n) >= 0)) { holes[n] = value; continue; }
                bool known = TryTranslate(value, depth + 1, out string done);
                holes[n] = known ? done : value;
                if (!known && Missed != null && HasLetters(value)) Missed(value, template.Key);
            }
            return Hole.Replace(template.Text, m =>
            {
                int n = int.Parse(m.Groups[1].Value);
                return n < holes.Length ? holes[n] : m.Value;
            });
        }

        private static string Keep(string original, string trimmed, string translated)
        {
            int start = original.IndexOf(trimmed, StringComparison.Ordinal);
            return original.Substring(0, start) + translated + original.Substring(start + trimmed.Length);
        }

        private static bool HasLetters(string text)
        {
            foreach (char c in text) if (char.IsLetter(c)) return true;
            return false;
        }

        private bool TryTemplate(string english, int depth, out string text)
        {
            text = english;
            foreach (Template template in Sorted())
            {
                if (english.Length < template.Literal || english.IndexOf(template.Anchor, StringComparison.Ordinal) < 0) continue;
                if (Spent) return false;
                Match match = Try(template.Pattern, english);
                if (!match.Success || Loose(template, match)) continue;
                // "..., you have {0}." also fits "..., you have 12. A Docker sells provisions.": the hole took the next sentence
                // along. Sentence by sentence reads right; when that does not cover the text, the template stands as before.
                if (FromParts && depth == 0 && Swallowed(template, match) && TryParts(english, depth, out text)) return true;
                text = Fill(template, match, depth);
                return true;
            }
            return false;
        }

        private sealed class Template
        {
            public Template(string key, string text)
            {
                Key = key;
                Text = text;
                Persons = People.TryGetValue(key, out var persons) || People.TryGetValue(text, out persons) ? persons : null;
                var pattern = new StringBuilder();
                int last = 0, literal = 0, holes = 0;
                string anchor = "";
                var seen = new HashSet<int>();
                foreach (Match m in Hole.Matches(key))
                {
                    string piece = key.Substring(last, m.Index - last);
                    pattern.Append(Regex.Escape(piece));
                    literal += piece.Length;
                    if (piece.Trim().Length > anchor.Trim().Length) anchor = piece;
                    int n = int.Parse(m.Groups[1].Value);
                    // a hole used twice must hold the same text the second time
                    // a hole glued to a word or to another hole may be empty: "minute{1}", "wins{1}!", "{0}{1} rounds"
                    bool empty = m.Index > 0 && !char.IsWhiteSpace(key[m.Index - 1]) || m.Index + m.Length < key.Length && key[m.Index + m.Length] == '{';
                    pattern.Append(seen.Add(n) ? "(?<h" + n + (empty ? ">.*?)" : ">.+?)") : @"\k<h" + n + ">");
                    if (Head == null) Head = piece;
                    holes = Math.Max(holes, n + 1);
                    last = m.Index + m.Length;
                }
                string tail = key.Substring(last);
                pattern.Append(Regex.Escape(tail));
                Head ??= "";
                Tail = tail;
                literal += tail.Length;
                if (tail.Trim().Length > anchor.Trim().Length) anchor = tail;
                Literal = literal;
                Holes = holes;
                Anchor = anchor.Length > 0 ? anchor : key;
                Pattern = new Regex("^" + pattern + "$", RegexOptions.Singleline | RegexOptions.CultureInvariant, Patience);
                _start = pattern.ToString();
            }

            private readonly string _start;
            private Regex? _startPattern;

            /// <summary>The text before the first hole and after the last.</summary>
            public string Head { get; }
            public string Tail { get; }

            /// <summary>The pattern at the start of a longer text.</summary>
            public Regex Start => _startPattern ??= new Regex("^" + _start, RegexOptions.Singleline | RegexOptions.CultureInvariant, Patience);

            public string Key { get; }
            public string Text { get; }
            /// <summary>The holes that are names of persons (People), null in other lines.</summary>
            public int[]? Persons { get; }
            public int Literal { get; }
            public int Holes { get; }
            public string Anchor { get; }
            public Regex Pattern { get; }
        }
    }
}
