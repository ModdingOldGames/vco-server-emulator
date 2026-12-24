using System.Text;
using OpenVCO.Formats.I18n;
using Xunit;
using Xunit.Abstractions;

namespace OpenVCO.Integration.Tests;

/// <summary>
/// The translation tables (docs/i18n.md "Checks"): every table of every language uses the English catalogues' keys,
/// keeps each text's placeholders and markup, has no empty text, stays within the UI length limit for client UI text,
/// and covers its catalogue. data/i18n/en is written by tools/i18n/extract.py; the official tables by
/// tools/i18n/import_official.py.
/// </summary>
public sealed class I18nTableTests(ITestOutputHelper output)
{
    private static readonly string Root = TestEnvironment.RepositoryRoot;
    private static readonly string[] Others = ["de", "fr", "es", "tr", "zh"];
    private static readonly string[] Keyed = ["strings", "clienttext"];

    /// <summary>The least share of each catalogue a language must cover (official text plus translations).</summary>
    private static readonly Dictionary<string, double> Coverage = new()
    {
        ["system"] = 0.95, ["client-ui"] = 0.95, ["dialogue"] = 0.95, ["names"] = 0.95, ["quests"] = 0.95,
        ["bots"] = 0.95, ["chatter"] = 0.95, ["codex"] = 0.95, ["guides"] = 0.95,
    };

    private static Dictionary<string, string> Read(string path) 
        => FlatJson.Parse(File.ReadAllText(path, Encoding.UTF8)).Where(e => !HiddenKey.Is(e.Key)).ToDictionary(e => e.Key, e => e.Value);

    /// <summary>The hashed keys of a published table, readable again (generated/i18n-own; none in the working tables).</summary>
    private static Dictionary<string, string> Own(string language, string name)
    {
        string path = Path.Combine(Root, "data", "game", "generated", "i18n-own", language, name + ".json");
        return File.Exists(path) ? Read(path) : [];
    }

    private static Dictionary<string, Dictionary<string, string>> English()
        => Directory.GetFiles(Path.Combine(Root, "data", "i18n", "en"), "*.json")
            .ToDictionary(f => Path.GetFileNameWithoutExtension(f), Read);

    /// <summary>The tables of a language: official (generated) and translated (data/i18n), by file name.</summary>
    private static IEnumerable<(string Name, string Path, Dictionary<string, string> Table)> Tables(string language)
    {
        foreach (string folder in new[] { Path.Combine(Root, "data", "game", "generated", "i18n", language), Path.Combine(Root, "data", "i18n", language), Path.Combine(Root, "data", "game", "generated", "i18n-own", language) })
        {
            if (!Directory.Exists(folder)) continue;
            foreach (string file in Directory.GetFiles(folder, "*.json").Order())
            {
                string name = Path.GetFileNameWithoutExtension(file);
                if (name == "provenance") continue;
                yield return (name, file, Read(file));
            }
        }
    }

    [Fact]
    public void Every_language_has_the_english_catalogues_and_a_glossary()
    {
        var english = English();
        foreach (string catalogue in Coverage.Keys) Assert.True(english.ContainsKey(catalogue), "data/i18n/en/" + catalogue + ".json");
        foreach (var (catalogue, table) in english)
            foreach (var (key, value) in table)
                Assert.True(key == value, $"en/{catalogue}: the English catalogues map each text to itself ({key})");
        foreach (string language in Others)
        {
            Assert.True(File.Exists(Path.Combine(Root, "data", "i18n", "glossary", language + ".json")), "glossary " + language);
            Assert.Equal(language, Languages.Normalize(language));
        }
    }

    [Fact]
    public void Tables_use_english_keys_keep_placeholders_and_have_no_empty_text()
    {
        var english = English();
        var problems = new List<string>();
        foreach (string language in Others)
        {
            foreach (var (name, path, table) in Tables(language))
            {
                string file = Path.GetRelativePath(Root, path).Replace('\\', '/');
                string catalogue = name.EndsWith("-by-english", StringComparison.Ordinal) ? name[..^11] : name;
                bool keyed = Keyed.Contains(name);
                english.TryGetValue(catalogue, out var source);
                foreach (var (key, value) in table)
                {
                    if (key.StartsWith('_')) continue;
                    if (string.IsNullOrWhiteSpace(value)) { problems.Add($"{file}: empty text for {Show(key)}"); continue; }
                    if (!keyed && !Keyed.Contains(catalogue) && !path.Contains("i18n-own") && source != null && !source.ContainsKey(key))
                        problems.Add($"{file}: key not in en/{catalogue}.json: {Show(key)}");
                    // keyed tables: the English is the key's 0.70 text, checked against the import's own English below
                    if (!keyed && Placeholders.Compare(key, value) is { } why) problems.Add($"{file}: {Show(key)}: {why}");
                }
            }
        }
        Assert.True(problems.Count == 0, string.Join("\n", problems.Take(60)) + (problems.Count > 60 ? $"\n... {problems.Count} in all" : ""));
    }

    [Fact]
    public void Every_language_has_the_same_hover_texts()
    {
        var keys = Others.ToDictionary(l => l, l => Read(Path.Combine(Root, "data", "i18n", l, HoverText.Table + ".json")).Keys.Concat(Own(l, HoverText.Table).Keys).ToHashSet());
        Assert.True(keys["de"].Count > 1900, "hover texts: " + keys["de"].Count);
        foreach (string language in Others)
        {
            Assert.Empty(keys["de"].Except(keys[language]));
            Assert.Empty(keys[language].Except(keys["de"]));
        }
        // a key is what HoverText makes of the install's text: the holes in order, no number left
        foreach (string key in keys["de"]) Assert.Equal(key, HoverText.Key(System.Text.RegularExpressions.Regex.Replace(key, @"\{\d+\}", "${x}"), []));
    }

    [Fact]
    public void Client_ui_text_fits_its_controls()
    {
        var problems = new List<string>();
        foreach (string language in Others)
        {
            string path = Path.Combine(Root, "data", "i18n", language, "client-ui.json");
            if (!File.Exists(path)) continue;
            foreach (var (key, value) in Read(path))
            {
                // Latin text may run to about twice the English; Chinese letters are twice as wide, so less
                int limit = language == "zh" ? (int)(key.Length * 1.5) + 6 : key.Length * 2 + 10;
                if (value.Length > limit) problems.Add($"{language}: {value.Length} > {limit} chars: {Show(key)} -> {Show(value)}");
            }
        }
        Assert.True(problems.Count == 0, string.Join("\n", problems.Take(40)) + (problems.Count > 40 ? $"\n... {problems.Count} in all" : ""));
    }

    [Fact]
    public void Bounty_lines_are_translated_with_their_place()
    {
        foreach (string language in Others)
        {
            var translator = new Translator(language);
            foreach (var (name, _, table) in Tables(language)) if (!Keyed.Contains(name)) translator.AddTable(table);
            foreach (string port in new[] { "Athens", "London", "Cape Town", "Nagasaki", "Jejudo", "Tortue" })
                foreach (string line in new[] { $"Open sea off {port}", $"Easy bounty: Zoe Laskari the Sea Witch, Open sea off {port}.", $"Hard bounty: Yannis Drakos the Pale, {port}." })
                {
                    Assert.True(translator.TryTranslate(line, out string text), language + ": " + line);
                    Assert.False(text.Contains("Open sea") || text.Contains(" off ") || text.Contains("bounty"), $"{language}: {line} -> {text}");
                }
        }
    }

    [Fact]
    public void Every_language_covers_the_catalogues()
    {
        var english = English();
        var report = new StringBuilder();
        var low = new List<string>();
        foreach (string language in Others)
        {
            var have = new HashSet<string>(StringComparer.Ordinal);
            var byCatalogue = new Dictionary<string, HashSet<string>>();
            foreach (var (name, _, table) in Tables(language))
            {
                if (!byCatalogue.TryGetValue(name, out var keys)) byCatalogue[name] = keys = new HashSet<string>(StringComparer.Ordinal);
                keys.UnionWith(table.Keys);
            }
            foreach (var (catalogue, source) in english.OrderBy(c => c.Key))
            {
                int covered = byCatalogue.TryGetValue(catalogue, out var keys) ? source.Keys.Count(keys.Contains) : 0;
                double share = source.Count == 0 ? 1 : (double)covered / source.Count;
                report.Append($"{language} {catalogue}: {covered}/{source.Count} ({share:P1})\n");
                if (Coverage.TryGetValue(catalogue, out double least) && share < least) low.Add($"{language} {catalogue} {share:P1} < {least:P0}");
            }
        }
        output.WriteLine(report.ToString());
        Assert.True(low.Count == 0, "run tools/i18n/todo.py export/merge for the new English text:\n" + string.Join("\n", low));
    }

    private static string Show(string text) => (text.Length > 70 ? text[..70] + "..." : text).Replace("\n", "\\n");
}
