using System.Text.RegularExpressions;
using VoyageCentury.Core.Configuration;
using VoyageCentury.Core.Logging;

namespace VoyageCentury.Core.Data.Codex;

/// <summary>One player guide (docs/guides/&lt;id&gt;.md; format in docs/guides/README.md).</summary>
public sealed record Guide(string Id, string Title, string Category, int Order, IReadOnlyList<string> Related, string Summary, string Body);

/// <summary>
/// The player guides the in-game Codex shows (docs/codex.md). Source: docs/guides/*.md in the repository; a published
/// server carries them as data/guides/*.md (VoyageCentury.Server.csproj), which is looked at first. A file without front
/// matter (README.md) is not a guide.
/// </summary>
public sealed class GuideBook
{
    public static readonly string[] Categories = ["Basics", "Character", "Combat", "Sea", "Economy", "World", "Society", "Extras"];

    private static readonly Regex Flow = new(@"^\[(?<items>.*)\]$", RegexOptions.CultureInvariant);

    public IReadOnlyList<Guide> Guides { get; }
    public IReadOnlyDictionary<string, Guide> ById { get; }
    public string Folder { get; }

    private GuideBook(IReadOnlyList<Guide> guides, string folder)
    {
        Guides = guides.OrderBy(g => CategoryIndex(g.Category)).ThenBy(g => g.Order).ThenBy(g => g.Title, StringComparer.Ordinal).ToList();
        ById = Guides.GroupBy(g => g.Id, StringComparer.OrdinalIgnoreCase).ToDictionary(g => g.Key, g => g.First(), StringComparer.OrdinalIgnoreCase);
        Folder = folder;
    }

    public static int CategoryIndex(string category)
    {
        int i = Array.FindIndex(Categories, c => c.Equals(category, StringComparison.OrdinalIgnoreCase));
        return i < 0 ? Categories.Length : i;
    }

    /// <summary>The folder the guides are read from: data/guides (published server), else docs/guides (repository).</summary>
    public static string? FolderOf(EmulatorSettings settings)
    {
        foreach (string relative in new[] { Path.Combine("data", "guides"), Path.Combine("docs", "guides") })
        {
            string folder = settings.Resolve(relative);
            if (Directory.Exists(folder) && Directory.EnumerateFiles(folder, "*.md").Any()) return folder;
        }
        return null;
    }

    public static GuideBook Load(EmulatorSettings settings)
    {
        string? folder = FolderOf(settings);
        if (folder == null) return new GuideBook([], "");
        var guides = new List<Guide>();
        foreach (string file in Directory.EnumerateFiles(folder, "*.md").Order(StringComparer.Ordinal))
        {
            try
            {
                if (Parse(Path.GetFileNameWithoutExtension(file), File.ReadAllText(file)) is { } guide) guides.Add(guide);
            }
            catch (IOException e)
            {
                Log.Warn("Codex", $"guide {file} not read: {e.Message}");
            }
        }
        return new GuideBook(guides, folder);
    }

    public static GuideBook From(IEnumerable<Guide> guides) => new(guides.ToList(), "");

    private static readonly System.Runtime.CompilerServices.ConditionalWeakTable<EmulatorSettings, GuideBook> Loaded = new();

    /// <summary>The guides of a server's settings, read once.</summary>
    public static GuideBook For(EmulatorSettings settings) => Loaded.GetValue(settings, Load);

    /// <summary>A guide from its file text; null without front matter (README.md, notes).</summary>
    public static Guide? Parse(string fileId, string text)
    {
        string[] lines = text.Replace("\r\n", "\n").Replace('\r', '\n').Split('\n');
        if (lines.Length == 0 || lines[0].Trim() != "---") return null;
        int end = Array.FindIndex(lines, 1, line => line.Trim() == "---");
        if (end < 0) return null;
        var front = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        for (int i = 1; i < end; i++)
        {
            int colon = lines[i].IndexOf(':');
            if (colon <= 0) continue;
            front[lines[i][..colon].Trim()] = lines[i][(colon + 1)..].Trim().Trim('"');
        }
        string id = front.TryGetValue("id", out string? given) && given.Length > 0 ? given : fileId;
        string title = front.TryGetValue("title", out string? t) && t.Length > 0 ? t : id;
        int order = front.TryGetValue("order", out string? o) && int.TryParse(o, out int n) ? n : 1000;
        List<string> related = [];
        if (front.TryGetValue("related", out string? r) && Flow.Match(r) is { Success: true } m)
            related = m.Groups["items"].Value.Split(',').Select(x => x.Trim().Trim('"', '\'')).Where(x => x.Length > 0).ToList();
        return new Guide(id, title, front.GetValueOrDefault("category") ?? "Extras", order, related,
            front.GetValueOrDefault("summary") ?? "", string.Join('\n', lines.Skip(end + 1)).Trim());
    }
}
