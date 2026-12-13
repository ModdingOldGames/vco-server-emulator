using System;
using System.Collections.Generic;
using System.Globalization;

namespace OpenVCO.Client.World
{
    /// <summary>One row of a wn_3dwnd text table (docs/protocol.md section 14): cells after the table id, column 0 = key.</summary>
    public sealed class TextRow
    {
        internal TextRow(string[] cells, double receivedAt)
        {
            Cells = cells;
            ReceivedAt = receivedAt;
        }

        public string Key => Cells.Length > 0 ? Cells[0] : "";

        public string[] Cells { get; internal set; }

        /// <summary>How many times the row was added without a removal in between (the original draws it as a stack counter).</summary>
        public int Count { get; internal set; } = 1;

        /// <summary>&lt;see cref="GameClient.Now"/&gt; when the row was last added or updated.</summary>
        public double ReceivedAt { get; internal set; }

        public string Cell(int column) => column < Cells.Length ? Cells[column] : "";

        public int IntCell(int column, int fallback = 0)
            => int.TryParse(Cell(column), NumberStyles.Integer, CultureInfo.InvariantCulture, out int v) ? v : fallback;

        /// <summary>For tables whose column 2 is a countdown in seconds (table 10, buffs): seconds left at &lt;paramref name="now"/&gt;.</summary>
        public double SecondsLeft(double now, int column = 2) => Math.Max(0, IntCell(column) - (now - ReceivedAt));
    }

    /// <summary>
    /// The client-side text tables of wn_3dwnd, filled by the 0x1b script verbs "ut &lt;table&gt;\b&lt;cells&gt;" (add/update),
    /// "dt &lt;table&gt;\b&lt;key&gt;" (remove) and "ct &lt;table&gt;" (clear); the message's object id owns the rows (1 = the player).
    /// Table 10 holds buffs: key = Buffs.ini section, column 1 stack count, column 2 seconds left.
    /// </summary>
    public sealed class TextTables
    {
        public const int Buffs = 10;

        private readonly Dictionary<int, Dictionary<int, List<TextRow>>> _tables = new Dictionary<int, Dictionary<int, List<TextRow>>>();

        /// <summary>Rows of one owner in one table (empty when none), in arrival order.</summary>
        public IReadOnlyList<TextRow> Rows(int table, int owner)
            => _tables.TryGetValue(table, out var owners) && owners.TryGetValue(owner, out var rows) ? rows : (IReadOnlyList<TextRow>)Array.Empty<TextRow>();

        /// <summary>Owners that have rows in a table.</summary>
        public IEnumerable<int> Owners(int table)
            => _tables.TryGetValue(table, out var owners) ? owners.Keys : (IEnumerable<int>)Array.Empty<int>();

        public static bool IsTableVerb(string verb) => verb == "ut" || verb == "dt" || verb == "ct";

        /// <summary>Applies an ut/dt/ct line; returns the table id, or -1 when the line is not a table verb.</summary>
        public int Apply(int owner, ScriptCommand command, double now)
        {
            if (!IsTableVerb(command.Verb) || command.Fields.Length == 0) return -1;
            if (!int.TryParse(command.Fields[0].Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out int table)) return -1;
            if (!_tables.TryGetValue(table, out var owners)) _tables[table] = owners = new Dictionary<int, List<TextRow>>();
            if (!owners.TryGetValue(owner, out var rows)) owners[owner] = rows = new List<TextRow>();
            switch (command.Verb)
            {
                case "ct":
                    rows.Clear();
                    break;
                case "dt":
                {
                    string key = command.Fields.Length > 1 ? command.Fields[1] : "";
                    rows.RemoveAll(r => r.Key == key);
                    break;
                }
                default:
                {
                    var cells = new string[command.Fields.Length - 1];
                    Array.Copy(command.Fields, 1, cells, 0, cells.Length);
                    string key = cells.Length > 0 ? cells[0] : "";
                    TextRow? row = rows.Find(r => r.Key == key);
                    if (row == null) rows.Add(new TextRow(cells, now));
                    else
                    {
                        row.Cells = cells;
                        row.ReceivedAt = now;
                        row.Count++;
                    }
                    break;
                }
            }
            return table;
        }

        /// <summary>Drops rows of every owner except the player (scene change: other objects are gone).</summary>
        internal void ClearOthers()
        {
            foreach (var owners in _tables.Values)
            {
                var drop = new List<int>();
                foreach (int owner in owners.Keys) if (owner != OpenVCO.Protocol.ProtocolConstants.SelfObjectId) drop.Add(owner);
                foreach (int owner in drop) owners.Remove(owner);
            }
        }
    }
}
