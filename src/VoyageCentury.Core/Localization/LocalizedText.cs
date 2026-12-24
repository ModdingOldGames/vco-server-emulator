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
        "Npc", "Target", "Item", "Items", "Skill", "Link", "Url", "Picture", "Category", "State",
    };

    /// <summary>The JSON with every display string translated (fields in <see cref="Keep"/> stay as they are).</summary>
    public static string Json(string json, Translator text)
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
        Walk(root, text, "");
        return root.ToJsonString(VoyageCentury.Core.Data.Codex.CodexBook.Wire);
    }

    private static void Walk(JsonNode node, Translator text, string field)
    {
        switch (node)
        {
            case JsonObject obj:
                foreach (string name in obj.Select(p => p.Key).ToList())
                {
                    JsonNode? child = obj[name];
                    if (child == null || Keep.Contains(name)) continue;
                    if (child is JsonValue value && value.TryGetValue(out string? s)) obj[name] = Translate(s, text);
                    else Walk(child, text, name);
                }
                break;
            case JsonArray array:
                for (int i = 0; i < array.Count; i++)
                {
                    JsonNode? child = array[i];
                    if (child == null) continue;
                    if (child is JsonValue value && value.TryGetValue(out string? s)) array[i] = Translate(s, text);
                    else Walk(child, text, field);
                }
                break;
        }
    }

    private static string Translate(string s, Translator text) => s.Length == 0 ? s : text.Translate(s);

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
        foreach (string raw in markdown.Replace("\r", "").Split('\n'))
        {
            string line = raw.TrimEnd();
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
    private static readonly System.Text.RegularExpressions.Regex Separator = new(@"^\s*\|[\s:|-]+\|?\s*$");
}
