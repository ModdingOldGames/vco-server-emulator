using System.Text.RegularExpressions;

namespace VoyageCentury.Core.Data.Codex;

/// <summary>
/// The guides' markdown (docs/guides/README.md) as Codex blocks: headings, paragraphs, bullet and numbered lists, pipe
/// tables, block quotes, code fences and screenshot captions. Inline markup (**bold**, *italic*, `code`) stays in the
/// text for the client; every [[kind:id|label]] link goes through the resolver, which gives the canonical link or, for a
/// target that is unknown or hidden in this world, the bare label. Plain web links keep their text only, HTML comments
/// (the generated-table markers) are dropped.
/// </summary>
public static class CodexMarkdown
{
    /// <summary>[[kind:id|label]] or [[kind:id]].</summary>
    public static readonly Regex Link = new(@"\[\[(?<kind>[a-z]+):(?<id>[^\]|]+)(\|(?<label>[^\]]*))?\]\]", RegexOptions.CultureInvariant);
    private static readonly Regex Shot = new(@"^!\[(?<caption>[^\]]*)\]\((?<target>[^)]*)\)\s*$", RegexOptions.CultureInvariant);
    private static readonly Regex Heading = new(@"^(?<level>#{1,6})\s+(?<text>.*?)\s*#*\s*$", RegexOptions.CultureInvariant);
    private static readonly Regex Bullet = new(@"^(?<indent>\s*)[-*+]\s+(?<text>.*)$", RegexOptions.CultureInvariant);
    private static readonly Regex Numbered = new(@"^(?<indent>\s*)(?<n>\d+)[.)]\s+(?<text>.*)$", RegexOptions.CultureInvariant);
    private static readonly Regex WebLink = new(@"(?<!!)\[(?<text>[^\]]+)\]\((?<url>[^)\s]+)\)", RegexOptions.CultureInvariant);
    private static readonly Regex Comment = new(@"<!--.*?-->", RegexOptions.CultureInvariant | RegexOptions.Singleline);
    private static readonly Regex Separator = new(@"^\|?\s*:?-{2,}:?\s*(\|\s*:?-{2,}:?\s*)*\|?\s*$", RegexOptions.CultureInvariant);

    /// <summary>Resolves one link: returns the text to keep ("[[kind:id|label]]" or a plain label).</summary>
    public delegate string LinkResolver(string kind, string id, string? label);

    public static string Inline(string text, LinkResolver resolve)
    {
        text = WebLink.Replace(text, m => m.Groups["text"].Value);
        return Link.Replace(text, m => resolve(m.Groups["kind"].Value, m.Groups["id"].Value.Trim(),
            m.Groups["label"].Success ? m.Groups["label"].Value.Trim() : null));
    }

    public static List<CodexBlock> ToBlocks(string markdown, LinkResolver resolve)
    {
        var blocks = new List<CodexBlock>();
        string[] lines = Comment.Replace(markdown.Replace("\r\n", "\n"), "").Split('\n');
        var paragraph = new List<string>();
        void Flush()
        {
            if (paragraph.Count == 0) return;
            blocks.Add(new CodexBlock { T = "p", Text = Inline(string.Join(' ', paragraph), resolve) });
            paragraph.Clear();
        }
        for (int i = 0; i < lines.Length; i++)
        {
            string line = lines[i].TrimEnd();
            string trimmed = line.Trim();
            if (trimmed.Length == 0) { Flush(); continue; }
            if (trimmed.StartsWith("```", StringComparison.Ordinal))
            {
                Flush();
                for (i++; i < lines.Length && !lines[i].Trim().StartsWith("```", StringComparison.Ordinal); i++)
                    blocks.Add(new CodexBlock { T = "code", Text = lines[i].TrimEnd() });
                continue;
            }
            if (Heading.Match(trimmed) is { Success: true } h)
            {
                Flush();
                int level = Math.Min(3, h.Groups["level"].Value.Length);
                blocks.Add(new CodexBlock { T = "h" + level, Text = Inline(h.Groups["text"].Value, resolve) });
                continue;
            }
            if (Shot.Match(trimmed) is { Success: true } s)
            {
                Flush();
                blocks.Add(new CodexBlock { T = "shot", Text = Inline(s.Groups["caption"].Value, resolve), Value = ShotFile(s.Groups["target"].Value) });
                continue;
            }
            if (trimmed is "---" or "***" or "___")
            {
                Flush();
                blocks.Add(new CodexBlock { T = "rule" });
                continue;
            }
            if (trimmed.StartsWith('|'))
            {
                Flush();
                var rows = new List<CodexRow>();
                for (; i < lines.Length && lines[i].Trim().StartsWith('|'); i++)
                {
                    string row = lines[i].Trim();
                    if (Separator.IsMatch(row)) continue;
                    rows.Add(new CodexRow { Cells = Cells(row).Select(c => Inline(c, resolve)).ToArray() });
                }
                i--;
                if (rows.Count > 0) blocks.Add(new CodexBlock { T = "table", Rows = rows.ToArray() });
                continue;
            }
            if (trimmed.StartsWith('>'))
            {
                Flush();
                var quote = new List<string>();
                for (; i < lines.Length && lines[i].Trim().StartsWith('>'); i++) quote.Add(lines[i].Trim().TrimStart('>').Trim());
                i--;
                blocks.Add(new CodexBlock { T = "quote", Text = Inline(string.Join(' ', quote.Where(q => q.Length > 0)), resolve) });
                continue;
            }
            Match item = Bullet.Match(line);
            Match number = item.Success ? Match.Empty : Numbered.Match(line);
            if (item.Success || number.Success)
            {
                Flush();
                Match m = item.Success ? item : number;
                var text = new List<string> { m.Groups["text"].Value.Trim() };
                // continuation lines of the item (indented, not a new item or block)
                while (i + 1 < lines.Length && lines[i + 1].StartsWith("  ", StringComparison.Ordinal) && lines[i + 1].Trim().Length > 0
                       && !Bullet.IsMatch(lines[i + 1]) && !Numbered.IsMatch(lines[i + 1]))
                    text.Add(lines[++i].Trim());
                int depth = m.Groups["indent"].Value.Replace("\t", "  ").Length / 2;
                blocks.Add(new CodexBlock
                {
                    T = "li",
                    Text = Inline(string.Join(' ', text), resolve),
                    Mark = (depth > 0 ? new string(' ', depth) : "") + (item.Success ? "" : m.Groups["n"].Value + "."),
                });
                continue;
            }
            paragraph.Add(trimmed);
        }
        Flush();
        return blocks;
    }

    private static IEnumerable<string> Cells(string row)
    {
        string inner = row.Trim();
        if (inner.StartsWith('|')) inner = inner[1..];
        if (inner.EndsWith('|') && !inner.EndsWith("\\|", StringComparison.Ordinal)) inner = inner[..^1];
        // a [[kind:id|label]] link keeps its pipe
        var cells = new List<string>();
        int depth = 0, start = 0;
        for (int i = 0; i < inner.Length; i++)
        {
            if (i + 1 < inner.Length && inner[i] == '[' && inner[i + 1] == '[') { depth++; i++; continue; }
            if (i + 1 < inner.Length && inner[i] == ']' && inner[i + 1] == ']') { depth = Math.Max(0, depth - 1); i++; continue; }
            if (inner[i] == '|' && depth == 0 && (i == 0 || inner[i - 1] != '\\'))
            {
                cells.Add(inner[start..i].Trim().Replace("\\|", "|"));
                start = i + 1;
            }
        }
        cells.Add(inner[start..].Trim().Replace("\\|", "|"));
        return cells;
    }

    /// <summary>The words of a guide for the search index (markup and link targets removed, labels kept).</summary>
    /// <summary>The picture file of a screenshot target ("shot:deck.png" is "deck.png").</summary>
    private static string ShotFile(string target) => target.StartsWith("shot:", StringComparison.Ordinal) ? target[5..] : Path.GetFileName(target);

    public static string PlainText(string markdown)
    {
        string text = Comment.Replace(markdown, " ");
        text = Link.Replace(text, m => m.Groups["label"].Success ? m.Groups["label"].Value : " ");
        text = WebLink.Replace(text, m => m.Groups["text"].Value);
        return Regex.Replace(text, @"[#*`>|_\[\]()!-]+", " ");
    }
}
