using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;

namespace OpenVCO.Formats.Misc
{
    /// <summary>One NPC of data/game/npc-names.csv.</summary>
    public sealed class NpcNameRow
    {
        /// <summary>The NPC id ("131"), or "event:&lt;key&gt;" for an NPC the server makes for an event (data/game/events.json).</summary>
        public string Id { get; set; } = "";
        /// <summary>The city (or island, station, colony) the NPC stands in: names are unique within it.</summary>
        public string City { get; set; } = "";
        public int Scene { get; set; }
        /// <summary>The 0.70 name: the NPC's key, which every lookup (quests, bots, scripts, Find NPC services) keeps using.</summary>
        public string Original { get; set; } = "";
        /// <summary>Personal name shown over the NPC and in its windows ("Nico"); empty = the NPC shows its 0.70 name.</summary>
        public string Name { get; set; } = "";
        /// <summary>Title shown under the name ("Skill Tutor"); empty = none.</summary>
        public string Title { get; set; } = "";
        /// <summary>Where the name came from (the culture pool, the 0.70 name, a curated entry, "not a person").</summary>
        public string Source { get; set; } = "";

        public override string ToString() => Id + " " + Original + " -> " + NpcNameTable.Label(Name, Title, Original);
    }

    /// <summary>
    /// data/game/npc-names.csv (docs/npc-names.md): the personal name and title of every NPC. The content generator fills in
    /// a row for every NPC it does not find there (a name from the culture pool of the NPC's city, picked by a seeded hash so
    /// the same NPC always gets the same name) and keeps every row it finds, edits included; the server applies the table
    /// when it loads its data. Columns: id, city, scene, original, name, title, source.
    /// </summary>
    public static class NpcNameTable
    {
        public const string FileName = "npc-names.csv";
        public static readonly string[] Columns = { "id", "city", "scene", "original", "name", "title", "source" };

        /// <summary>The name the NPC shows: its personal name, else its 0.70 name.</summary>
        public static string Shown(string name, string original) => string.IsNullOrWhiteSpace(name) ? original : name.Trim();

        /// <summary>One line: "Nico, Skill Tutor"; the shown name alone without a title.</summary>
        public static string Label(string name, string title, string original)
        {
            string shown = Shown(name, original);
            return string.IsNullOrWhiteSpace(title) || string.Equals(title.Trim(), shown, StringComparison.OrdinalIgnoreCase) ? shown : shown + ", " + title.Trim();
        }

        /// <summary>In a sentence: "Nico the Skill Tutor"; the shown name alone without a title, and for a name that is a
        /// description itself ("A Gentleman in Grey").</summary>
        public static string Called(string name, string title, string original)
        {
            string shown = Shown(name, original);
            return string.IsNullOrWhiteSpace(title) || shown.StartsWith("A ", StringComparison.Ordinal) || string.Equals(title.Trim(), shown, StringComparison.OrdinalIgnoreCase) ? shown : shown + " the " + title.Trim();
        }

        public static List<NpcNameRow> Read(string path) => File.Exists(path) ? Parse(File.ReadAllText(path, Encoding.UTF8)) : new List<NpcNameRow>();

        public static List<NpcNameRow> Parse(string text)
        {
            var rows = new List<NpcNameRow>();
            List<List<string>> records = Records(text);
            if (records.Count == 0) return rows;
            List<string> header = records[0].Select(h => h.Trim().ToLowerInvariant()).ToList();
            int Col(string name) => header.IndexOf(name);
            int id = Col("id"), city = Col("city"), scene = Col("scene"), original = Col("original"), name = Col("name"), title = Col("title"), source = Col("source");
            string Cell(List<string> r, int i) => i >= 0 && i < r.Count ? r[i].Trim() : "";
            foreach (List<string> r in records.Skip(1))
            {
                if (r.Count == 0 || r.All(c => c.Trim().Length == 0)) continue;
                rows.Add(new NpcNameRow
                {
                    Id = Cell(r, id), City = Cell(r, city), Scene = int.TryParse(Cell(r, scene), out int s) ? s : 0,
                    Original = Cell(r, original), Name = Cell(r, name), Title = Cell(r, title), Source = Cell(r, source),
                });
            }
            return rows;
        }

        public static void Write(string path, IEnumerable<NpcNameRow> rows)
        {
            var b = new StringBuilder();
            b.Append(string.Join(",", Columns)).Append('\n');
            foreach (NpcNameRow r in rows)
                b.Append(string.Join(",", new[] { r.Id, r.City, r.Scene == 0 ? "" : r.Scene.ToString(System.Globalization.CultureInfo.InvariantCulture), r.Original, r.Name, r.Title, r.Source }.Select(Quote))).Append('\n');
            File.WriteAllText(path, b.ToString(), new UTF8Encoding(false));
        }

        private static string Quote(string cell)
        {
            cell ??= "";
            return cell.IndexOfAny(new[] { ',', '"', '\n', '\r' }) >= 0 ? "\"" + cell.Replace("\"", "\"\"") + "\"" : cell;
        }

        /// <summary>RFC 4180 records (quoted cells may hold commas, quotes and line breaks).</summary>
        internal static List<List<string>> Records(string text)
        {
            var records = new List<List<string>>();
            var record = new List<string>();
            var cell = new StringBuilder();
            bool quoted = false;
            for (int i = 0; i < text.Length; i++)
            {
                char c = text[i];
                if (quoted)
                {
                    if (c == '"' && i + 1 < text.Length && text[i + 1] == '"') { cell.Append('"'); i++; }
                    else if (c == '"') quoted = false;
                    else cell.Append(c);
                }
                else if (c == '"') quoted = true;
                else if (c == ',') { record.Add(cell.ToString()); cell.Clear(); }
                else if (c == '\r') { }
                else if (c == '\n') { record.Add(cell.ToString()); cell.Clear(); records.Add(record); record = new List<string>(); }
                else if (c == '\uFEFF' && i == 0) { }
                else cell.Append(c);
            }
            if (cell.Length > 0 || record.Count > 0) { record.Add(cell.ToString()); records.Add(record); }
            return records;
        }
    }
}
