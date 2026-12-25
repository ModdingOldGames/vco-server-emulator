using System.Globalization;
using System.Text;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using Xunit;

namespace OpenVCO.Integration.Tests;

/// <summary>
/// The value ledger (docs/values/*.csv, docs/values/README.md) records each value we took, changed or invented beside its
/// original. This test keeps it from going stale: every row's key must still exist in its file and still hold the value the
/// ledger writes. Change a value, and its ledger row (with the original beside it) changes in the same commit.
/// </summary>
public sealed class ValueLedgerTests
{
    private static readonly string[] Header = ["area", "location", "key", "value", "client070", "period", "bbo", "class", "source", "reason", "decided"];

    private static readonly HashSet<string> Classes = ["original-0.70", "period-source", "bbo", "estimate", "reborn-change", "reborn-addition"];

    private static string Root => TestEnvironment.RepositoryRoot;

    private static IEnumerable<string> LedgerFiles()
        => Directory.GetFiles(Path.Combine(Root, "docs", "values"), "*.csv").Where(f => !Path.GetFileName(f).Contains("unsourced", StringComparison.Ordinal));

    [Fact]
    public void Every_ledger_row_still_finds_its_value()
    {
        var problems = new List<string>();
        int rows = 0;
        var documents = new Dictionary<string, object>(StringComparer.OrdinalIgnoreCase);
        foreach (string ledger in LedgerFiles())
        {
            List<string[]> table = ReadCsv(File.ReadAllText(ledger));
            string name = Path.GetFileName(ledger);
            Assert.True(table.Count > 0 && table[0].SequenceEqual(Header), $"{name}: the header must be {string.Join(",", Header)}");
            for (int i = 1; i < table.Count; i++)
            {
                string[] row = table[i];
                string where = $"{name} line {i + 1} ({(row.Length > 2 ? row[2] : "?")})";
                if (row.Length != Header.Length) { problems.Add($"{where}: {row.Length} columns"); continue; }
                rows++;
                if (!Classes.Contains(row[7])) problems.Add($"{where}: class '{row[7]}' is not one of {string.Join(", ", Classes)}");
                if (row[4].Length == 0 || row[5].Length == 0 || row[6].Length == 0) problems.Add($"{where}: write unknown or - where an original is not known");
                if (row[9].Length == 0 && row[7] is "reborn-change" or "reborn-addition") problems.Add($"{where}: a change or addition needs its reason");
                string path = Path.Combine(Root, row[1]);
                if (!File.Exists(path)) { problems.Add($"{where}: {row[1]} does not exist"); continue; }
                try
                {
                    string? found = Find(path, row[2], documents);
                    if (found == null) problems.Add($"{where}: key not found in {row[1]}");
                    else if (!SameValue(found, row[3])) problems.Add($"{where}: the ledger says {row[3]}, {row[1]} holds {found}");
                }
                catch (Exception e) when (e is InvalidOperationException or FormatException or KeyNotFoundException)
                {
                    problems.Add($"{where}: {e.Message}");
                }
            }
        }
        Assert.True(rows > 0, "the ledger has no rows");
        Assert.True(problems.Count == 0, $"{problems.Count} stale ledger row(s) (docs/values/README.md):\n" + string.Join("\n", problems.Take(60)));
    }

    /// <summary>Columns a measured-BBO table must not carry (docs/research/bbo-measured/README.md): names and texts of the game,
    /// people, sessions and positions. The tables hold numbers and key ids only.</summary>
    private static readonly Regex ForbiddenColumn = new(@"^(name|display_name|\w*_name|names?_key|text|description|detail|chat|line|label|sid|session\w*|epoch|us|utc|\w*_utc|account\w*|character\w*|player_name|serial|\w*_serial|actor|\w*_actor|x|y|z|dest_x|dest_z|guide_x|guide_z)$");

    [Fact]
    public void Bbo_measured_tables_hold_no_names_texts_or_positions()
    {
        string folder = Path.Combine(Root, "docs", "research", "bbo-measured");
        var tables = Directory.GetFiles(folder, "*.csv", SearchOption.AllDirectories);
        Assert.NotEmpty(tables);
        var problems = new List<string>();
        foreach (string table in tables)
        {
            List<string[]> rows = ReadCsv(File.ReadAllText(table));
            if (rows.Count == 0) continue;
            foreach (string column in rows[0].Where(c => ForbiddenColumn.IsMatch(c)))
                problems.Add($"{Path.GetRelativePath(folder, table)}: column {column}");
        }
        Assert.True(problems.Count == 0, "the measured BBO tables must not carry names, texts, sessions or positions:\n" + string.Join("\n", problems));
    }

    private static string? Find(string path, string key, Dictionary<string, object> documents)
    {
        if (path.EndsWith(".json", StringComparison.OrdinalIgnoreCase))
        {
            if (!documents.TryGetValue(path, out object? doc)) documents[path] = doc = JsonNode.Parse(File.ReadAllText(path))!;
            return JsonValue(Follow((JsonNode)doc, key));
        }
        if (path.EndsWith(".csv", StringComparison.OrdinalIgnoreCase))
        {
            if (!documents.TryGetValue(path, out object? doc)) documents[path] = doc = ReadCsv(File.ReadAllText(path));
            return CsvValue((List<string[]>)doc, key);
        }
        if (path.EndsWith(".cs", StringComparison.OrdinalIgnoreCase))
        {
            if (!documents.TryGetValue(path, out object? doc)) documents[path] = doc = File.ReadAllText(path);
            return CodeValue((string)doc, key);
        }
        throw new InvalidOperationException("the ledger reads only .json, .csv and .cs files");
    }

    private static readonly Regex Token = new(@"([^.\[{]+)|\[(\d+)\]|\{([^=}]+)=([^}]*)\}");

    /// <summary>A dotted path: Name, [n] for an index, {Prop=value} for the one element whose Prop is (or, for a list, holds) value.</summary>
    private static JsonNode? Follow(JsonNode node, string key)
    {
        JsonNode? current = node;
        foreach (Match m in Token.Matches(key))
        {
            if (current == null) return null;
            if (m.Groups[1].Success) current = current is JsonObject o && o.TryGetPropertyValue(m.Groups[1].Value, out JsonNode? v) ? v : throw new KeyNotFoundException($"no {m.Groups[1].Value}");
            else if (m.Groups[2].Success)
            {
                int index = int.Parse(m.Groups[2].Value, CultureInfo.InvariantCulture);
                current = current is JsonArray a && index < a.Count ? a[index] : throw new KeyNotFoundException($"no [{index}]");
            }
            else
            {
                string prop = m.Groups[3].Value, wanted = m.Groups[4].Value;
                bool Matches(JsonNode? x) => x is JsonArray list ? list.Any(y => JsonValue(y) == wanted) : JsonValue(x) == wanted;
                var hits = (current as JsonArray ?? throw new KeyNotFoundException($"{{{prop}=...}} needs a list"))
                    .Where(e => e is JsonObject o && o.TryGetPropertyValue(prop, out JsonNode? p) && Matches(p)).ToList();
                if (hits.Count != 1) throw new KeyNotFoundException($"{hits.Count} elements with {prop}={wanted}");
                current = hits[0];
            }
        }
        return current;
    }

    private static string? JsonValue(JsonNode? node) => node switch
    {
        null => null,
        JsonValue v when v.TryGetValue(out string? s) => s,
        JsonValue v when v.TryGetValue(out bool b) => b ? "true" : "false",
        JsonValue v => v.ToJsonString(),
        _ => node.ToJsonString(),
    };

    /// <summary>column=value.column: the one row whose first column is value; column=value alone asks only that the row exists.</summary>
    private static string? CsvValue(List<string[]> table, string key)
    {
        Match m = Regex.Match(key, @"^([^=]+)=([^.]*)(?:\.(.+))?$");
        if (!m.Success) throw new FormatException($"'{key}' is not column=value.column");
        int by = Array.IndexOf(table[0], m.Groups[1].Value);
        if (by < 0) throw new KeyNotFoundException($"no column {m.Groups[1].Value}");
        var hits = table.Skip(1).Where(r => r.Length > by && r[by] == m.Groups[2].Value).ToList();
        if (hits.Count != 1) throw new KeyNotFoundException($"{hits.Count} rows with {m.Groups[1].Value}={m.Groups[2].Value}");
        if (!m.Groups[3].Success) return "present";
        int column = Array.IndexOf(table[0], m.Groups[3].Value);
        if (column < 0) throw new KeyNotFoundException($"no column {m.Groups[3].Value}");
        return hits[0].Length > column ? hits[0][column] : "";
    }

    private const string Literal = @"(-?[0-9][0-9_]*(?:\.[0-9_]+)?(?:[eE][-+]?[0-9]+)?[fFdDmMlLuU]*|true|false|""(?:[^""\\]|\\.)*""|\[[-0-9_.,\s fFdDmMlL]*\]|\[\s*""[^""\]]*""(?:\s*,\s*""[^""\]]*"")*\s*\])";

    /// <summary>Name or Type.Name: the literal after "Name =", "Name { get; set; } =" or "Name:" (const, static readonly, property
    /// initializer, named argument); for a dictionary's entry its key, the literal after ["key"] =.</summary>
    private static string? CodeValue(string code, string key)
    {
        string name = key, scope = code;
        int dot = key.LastIndexOf('.');
        if (dot > 0)
        {
            Match type = Regex.Match(code, $@"\b(class|record|struct|enum)\s+{Regex.Escape(key[..dot])}\b");
            if (!type.Success) throw new KeyNotFoundException($"no type {key[..dot]}");
            scope = code[type.Index..];
            name = key[(dot + 1)..];
        }
        var found = Regex.Matches(scope, $@"\b{Regex.Escape(name)}(?:""\])?\s*(?:\{{\s*get;[^}}]*\}}\s*)?(?:=(?![=>])|:)\s*{Literal}").Select(m => m.Groups[1].Value).ToList();
        if (found.Count == 0) return null;
        if (found.Distinct().Count() > 1 && dot < 0) throw new KeyNotFoundException($"{name} has several literals ({string.Join(", ", found.Distinct())}): write Type.{name}");
        string literal = found[0];
        if (literal.StartsWith('"')) return Regex.Unescape(literal[1..^1]);
        // a list [5, 6.5f] or ["A", "B"]: as JSON without spaces, without the number suffixes
        if (literal.StartsWith('[')) return "[" + string.Join(",", literal[1..^1].Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).Select(x => x.StartsWith('"') ? x : Number(x))) + "]";
        return Number(literal);
    }

    private static string Number(string literal) => literal.TrimEnd('f', 'F', 'd', 'D', 'm', 'M', 'l', 'L', 'u', 'U').Replace("_", "");

    private static bool SameValue(string found, string written)
    {
        if (found == written) return true;
        const NumberStyles n = NumberStyles.Float;
        if (decimal.TryParse(found, n, CultureInfo.InvariantCulture, out decimal a) && decimal.TryParse(written, n, CultureInfo.InvariantCulture, out decimal b)) return a == b;
        // a short list or object: compare as JSON, whitespace aside
        try { return JsonNode.DeepEquals(JsonNode.Parse(found), JsonNode.Parse(written)); }
        catch (System.Text.Json.JsonException) { return false; }
    }

    /// <summary>RFC 4180: commas, quotes doubled inside quoted fields, line breaks inside quotes.</summary>
    private static List<string[]> ReadCsv(string text)
    {
        var rows = new List<string[]>();
        var row = new List<string>();
        var field = new StringBuilder();
        bool quoted = false, any = false;
        for (int i = 0; i < text.Length; i++)
        {
            char c = text[i];
            if (quoted)
            {
                if (c == '"' && i + 1 < text.Length && text[i + 1] == '"') { field.Append('"'); i++; }
                else if (c == '"') quoted = false;
                else field.Append(c);
                continue;
            }
            switch (c)
            {
                case '"': quoted = true; any = true; break;
                case ',': row.Add(field.ToString()); field.Clear(); any = true; break;
                case '\r': break;
                case '\n':
                    if (any || field.Length > 0) { row.Add(field.ToString()); rows.Add([.. row]); }
                    row.Clear(); field.Clear(); any = false; break;
                default: field.Append(c); any = true; break;
            }
        }
        if (any || field.Length > 0) { row.Add(field.ToString()); rows.Add([.. row]); }
        return rows;
    }
}
