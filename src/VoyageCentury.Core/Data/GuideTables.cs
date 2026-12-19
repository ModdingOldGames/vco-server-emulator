using System.Globalization;
using System.Reflection;
using System.Text;
using System.Text.RegularExpressions;
using VoyageCentury.Core.Configuration;

namespace VoyageCentury.Core.Data;

/// <summary>Marks a static method <c>string Name(GuideTables.Context context, string args)</c> as the builder of the guide
/// table <c>&lt;!-- gen:name args --&gt;</c> (docs/guides/README.md).</summary>
[AttributeUsage(AttributeTargets.Method)]
public sealed class GuideTableAttribute(string name) : Attribute
{
    public string Name { get; } = name;
}

/// <summary>
/// Fills the generated tables of the player guides (docs/guides/*.md): every block between <c>&lt;!-- gen:name [args] --&gt;</c>
/// and <c>&lt;!-- /gen --&gt;</c> is rebuilt from the server's own data and rules by the method that carries
/// <see cref="GuideTableAttribute"/> with that name (the GuideTables.*.cs files), so the numbers in the guides stay what the
/// server does. The committed files are always filled; GuideTests fails when one is stale and rewrites them with
/// UPDATE_GUIDES=1.
/// </summary>
public static partial class GuideTables
{
    /// <summary>What a table builder may read: the settings and the loaded game data (quest book, ships and the item
    /// catalogue on first use).</summary>
    public sealed class Context(EmulatorSettings settings, GameData data)
    {
        public EmulatorSettings Settings { get; } = settings;
        public GameData Data { get; } = data;
        public GameRules Rules => Data.Rules;
        private QuestBook? _quests;
        public QuestBook Quests => _quests ??= QuestBook.For(Settings);
        private ShipCatalogData? _ships;
        public ShipCatalogData Ships => _ships ??= ShipCatalog.Load(Settings);
        private bool _items;
        /// <summary>Loads the item catalogue once (ItemCatalog is static).</summary>
        public void LoadItems()
        {
            if (_items) return;
            ItemCatalog.Load(Settings);
            _items = true;
        }
        /// <summary>The display name of a string key (item, monster, scene, ...), without the client's colour marks.</summary>
        public string Name(string key) => Data.NameOf(key).Replace('\u0003', ' ').Trim();
        private Dictionary<int, string>? _scenes;
        /// <summary>A scene's display name ("Athens City", from the generated scenes.json, which tells apart scenes that share
        /// a client name key such as Tortue and Athens), or its number when it has none.</summary>
        public string Scene(int id)
        {
            _scenes ??= LoadSceneNames();
            if (_scenes.TryGetValue(id, out string? name) && name.Length > 0) return name;
            return Data.SceneNameKeys.TryGetValue(id, out string? key) && Name(key) is { Length: > 0 } named ? named : id.ToString(CultureInfo.InvariantCulture);
        }
        /// <summary>Colony scenes (1701-1704xxx): a guild's colony, not a place a captain sails to.</summary>
        public static bool IsColony(int scene) => scene / 1000 is >= 1701 and <= 1709;
        private Dictionary<int, string> LoadSceneNames()
        {
            string path = Path.Combine(GeneratedContent.Folder(Settings), "scenes.json");
            var names = new Dictionary<int, string>();
            if (!File.Exists(path)) return names;
            using var document = System.Text.Json.JsonDocument.Parse(File.ReadAllText(path));
            foreach (var scene in document.RootElement.GetProperty("Scenes").EnumerateArray())
                if (scene.TryGetProperty("Name", out var name) && name.GetString() is { Length: > 0 } text)
                    names[scene.GetProperty("Id").GetInt32()] = text;
            return names;
        }
    }

    private static readonly Regex Block = new(@"<!-- gen:(?<name>[\w-]+)(?<args>[^>]*?) -->\r?\n(?<body>.*?)<!-- /gen -->",
        RegexOptions.Singleline | RegexOptions.CultureInvariant);

    private static Dictionary<string, MethodInfo>? _builders;

    /// <summary>Every table name a guide can ask for.</summary>
    public static IReadOnlyDictionary<string, MethodInfo> Builders => _builders ??= typeof(GuideTables)
        .GetMethods(BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic)
        .Select(m => (Method: m, Attribute: m.GetCustomAttribute<GuideTableAttribute>()))
        .Where(p => p.Attribute != null)
        .ToDictionary(p => p.Attribute!.Name, p => p.Method, StringComparer.Ordinal);

    /// <summary>The guide text with every generated block rebuilt. An unknown table name throws.</summary>
    public static string Fill(string markdown, Context context)
    {
        string newline = markdown.Contains("\r\n", StringComparison.Ordinal) ? "\r\n" : "\n";
        return Block.Replace(markdown, match =>
        {
            string name = match.Groups["name"].Value, args = match.Groups["args"].Value.Trim();
            if (!Builders.TryGetValue(name, out MethodInfo? builder)) throw new InvalidDataException($"unknown guide table gen:{name}");
            // numbers in the builders' interpolated text: invariant, whatever the machine's culture
            CultureInfo culture = CultureInfo.CurrentCulture;
            CultureInfo.CurrentCulture = CultureInfo.InvariantCulture;
            string body;
            try { body = ((string)builder.Invoke(null, [context, args])!).Replace("\r\n", "\n").TrimEnd('\n'); }
            finally { CultureInfo.CurrentCulture = culture; }
            return $"<!-- gen:{name}{(args.Length > 0 ? " " + args : "")} -->{newline}{body.Replace("\n", newline)}{newline}<!-- /gen -->";
        });
    }

    /// <summary>A markdown pipe table. Cells are formatted invariantly; pipes and line breaks in a cell are escaped.</summary>
    public static string Table(IReadOnlyList<string> header, IEnumerable<IReadOnlyList<object?>> rows)
    {
        var text = new StringBuilder();
        text.Append("| ").Append(string.Join(" | ", header.Select(Cell))).Append(" |\n");
        text.Append('|').Append(string.Concat(header.Select(_ => "---|"))).Append('\n');
        foreach (var row in rows)
        {
            if (row.Count != header.Count) throw new InvalidDataException($"guide table row has {row.Count} cells, header {header.Count}");
            text.Append("| ").Append(string.Join(" | ", row.Select(Cell))).Append(" |\n");
        }
        return text.ToString();
    }

    /// <summary>One table cell as text: numbers with thousands separators, booleans as yes / no.</summary>
    public static string Cell(object? value) => value switch
    {
        null => "",
        bool b => b ? "yes" : "no",
        int i => i.ToString("#,0", CultureInfo.InvariantCulture),
        long l => l.ToString("#,0", CultureInfo.InvariantCulture),
        double d => d.ToString("#,0.##", CultureInfo.InvariantCulture),
        float f => f.ToString("#,0.##", CultureInfo.InvariantCulture),
        decimal m => m.ToString("#,0.##", CultureInfo.InvariantCulture),
        _ => (Convert.ToString(value, CultureInfo.InvariantCulture) ?? "").Replace("|", "\\|").Replace("\r", "").Replace("\n", " "),
    };

    /// <summary>A cross link in the guide syntax: [[kind:id|label]].</summary>
    public static string Link(string kind, object id, string? label = null)
        => label is { Length: > 0 } ? $"[[{kind}:{Cell(id).Replace(",", "")}|{label.Replace("|", "/").Replace("]", ")")}]]" : $"[[{kind}:{Cell(id).Replace(",", "")}]]";
}
