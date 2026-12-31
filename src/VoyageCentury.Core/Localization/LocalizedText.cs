using System.Text;
using System.Text.Json.Nodes;
using OpenVCO.Formats.I18n;

namespace VoyageCentury.Core.Localization;

/// <summary>Translation of the OpenVCO JSON channels (Codex, Voyage Log) and of the guides' Markdown (docs/i18n.md).</summary>
public static class LocalizedText
{
    /// <summary>Fields that are identifiers or are sent back by the client in a request: never translated.</summary>
    private static readonly HashSet<string> Keep = new(StringComparer.Ordinal)
    {
        "Kind", "Id", "T", "Mark", "Query", "Icon", "Group", "Groups", "Key", "Keys", "Command", "Scene", "Model", "File", "Shot",
        "Npc", "Props", "Target", "Item", "Items", "Skill", "Link", "Url", "Picture", "Category", "State", "Best",
    };

    /// <summary>The JSON with every display string translated (fields in <see cref="Keep"/> stay as they are).</summary>
    public static string Json(string json, Translator text) => Json(json, text, (line, _) => text.Translate(line).TrimStart(Translator.AsItIs));

    /// <summary>A Codex page, list or search result: its lines are put together from names and links (<see cref="CodexText"/>).
    /// The body of a guide comes translated (<see cref="Markdown"/>), only the names of its links are still English.</summary>
    public static string Codex(string json, Translator text, bool guide = false)
        => Json(json, text, (line, body) => guide && body ? CodexText.Links(line, text) : CodexText.Line(line, text));

    private static string Json(string json, Translator text, Func<string, bool, string> translate)
    {
        if (text.IsEnglish || json.Length == 0) return json;
        JsonNode? root;
        try
        {
            root = JsonNode.Parse(json);
        }
        catch (System.Text.Json.JsonException)
        {
            return json;
        }
        if (root == null) return json;
        Walk(root, translate, false);
        return root.ToJsonString(VoyageCentury.Core.Data.Codex.CodexBook.Wire);
    }

    private static void Walk(JsonNode node, Func<string, bool, string> translate, bool body)
    {
        switch (node)
        {
            case JsonObject obj:
                foreach (string name in obj.Select(p => p.Key).ToList())
                {
                    JsonNode? child = obj[name];
                    // "Groups" of a list are names the client sends back; those of a search result hold the hits
                    if (child == null || Keep.Contains(name) && !(name == "Groups" && child is JsonArray { Count: > 0 } a && a[0] is JsonObject)) continue;
                    if (child is JsonValue value && value.TryGetValue(out string? s)) obj[name] = s.Length == 0 ? s : translate(s, body);
                    else Walk(child, translate, body || name == "Blocks");
                }
                break;
            case JsonArray array:
                for (int i = 0; i < array.Count; i++)
                {
                    JsonNode? child = array[i];
                    if (child == null) continue;
                    if (child is JsonValue value && value.TryGetValue(out string? s)) array[i] = s.Length == 0 ? s : translate(s, body);
                    else Walk(child, translate, body);
                }
                break;
        }
    }

    /// <summary>
    /// A guide's Markdown in another language, unit by unit as tools/i18n/extract.py cuts it (the keys of
    /// data/i18n/&lt;lang&gt;/guides.json): a paragraph (its lines joined by spaces), a heading, a list item or a table row.
    /// Units without a translation stay English; code fences stay as they are.
    /// </summary>
    public static string Markdown(string markdown, Translator text)
    {
        if (text.IsEnglish) return markdown;
        var output = new StringBuilder();
        var paragraph = new List<string>();
        bool fence = false;
        void Flush()
        {
            if (paragraph.Count == 0) return;
            string joined = string.Join(" ", paragraph);
            if (text.Exact(joined) is { } done) output.Append(done).Append('\n');
            else foreach (string line in paragraph) output.Append(line).Append('\n');
            paragraph.Clear();
        }
        string[] lines = markdown.Replace("\r", "").Split('\n');
        for (int i = 0; i < lines.Length; i++)
        {
            string raw = lines[i], line = raw.TrimEnd();
            if (line.StartsWith("```", StringComparison.Ordinal))
            {
                Flush();
                fence = !fence;
                output.Append(raw).Append('\n');
                continue;
            }
            if (fence)
            {
                output.Append(raw).Append('\n');
                continue;
            }
            if (line.Trim().Length == 0)
            {
                Flush();
                output.Append('\n');
                continue;
            }
            if (Unit.IsMatch(line))
            {
                Flush();
                string unit = line.Trim();
                // a list item goes on in the indented lines under it (CodexMarkdown): one sentence, one key
                if (Item.IsMatch(line))
                    while (i + 1 < lines.Length && lines[i + 1].StartsWith("  ", StringComparison.Ordinal) && lines[i + 1].Trim().Length > 0 && !Item.IsMatch(lines[i + 1]))
                        unit += " " + lines[++i].Trim();
                string indent = line[..(line.Length - line.TrimStart().Length)];
                output.Append(Separator.IsMatch(line) ? line : indent + (text.Exact(unit) ?? unit)).Append('\n');
                continue;
            }
            paragraph.Add(line.Trim());
        }
        Flush();
        return output.ToString().TrimEnd('\n') + (markdown.EndsWith('\n') ? "\n" : "");
    }

    private static readonly System.Text.RegularExpressions.Regex Unit = new(@"^\s*(#{1,6}\s|[-*+]\s|\d+\.\s|\|)");
    private static readonly System.Text.RegularExpressions.Regex Item = new(@"^\s*([-*+]\s|\d+[.)]\s)");
    private static readonly System.Text.RegularExpressions.Regex Separator = new(@"^\s*\|[\s:|-]+\|?\s*$");
}
