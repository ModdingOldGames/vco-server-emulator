extern alias contentgen;

using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using contentgen::OpenVCO.ContentGen;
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
    private static readonly string[] Keyed = ["strings", "clienttext", TextFixes.GoodsTable];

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

    /// <summary>The English 0.70 title of task 73903 is a racist insult; ours replaces it wherever the title is read.</summary>
    [Fact]
    public void No_racist_insult_stands_in_a_text_of_the_game()
    {
        var insult = new System.Text.RegularExpressions.Regex("n[i]gg[e]r|negr[e]ss|chin[k]s?\b|[黑]鬼|[黑]奴|[倭]人之友", System.Text.RegularExpressions.RegexOptions.IgnoreCase);
        foreach (string folder in new[] { "data", "docs" })
            foreach (string file in Directory.GetFiles(Path.Combine(Root, folder), "*", SearchOption.AllDirectories).Where(f => Path.GetExtension(f) is ".json" or ".md" or ".csv"))
                Assert.False(insult.IsMatch(File.ReadAllText(file)), Path.GetRelativePath(Root, file));
    }

    [Client070InstallFact]
    public void The_replaced_title_wins_over_task_ini()
        => Assert.Equal("Accra#The Wrestling Match", VoyageCentury.Core.Data.ClientText.For(Path.Combine(TestEnvironment.ClientPath!, "resource")).TaskTitle(73903));

    [Theory]
    [InlineData("Luanda#Aboriginal's\u0003Secret\u0003Recipe", "Luanda#The\u0003Secret\u0003Recipe")]
    [InlineData("I heard that the Orientals write with Brush Pens", "I heard that the Chinese write with Brush Pens")]
    [InlineData("Australian\u0003Aborigines\u0003are\u0003witness to", "Aboriginal\u0003Australians\u0003are\u0003witness to")]
    [InlineData("Oriental White Crane", "Oriental White Crane")]
    [InlineData("Every year local aboriginals hold a grand festival.", "Every year the local people hold a grand festival.")]
    [InlineData("Malta Denfended War Daily Quest", "Malta Defense War Daily Quest")]
    [InlineData("Corerstone", "Cornerstone")]
    public void Disparaging_words_of_the_files_are_replaced(string text, string ours) => Assert.Equal(ours, OpenVCO.Formats.I18n.TextFixes.Apply(text));

    /// <summary>TextFixes.Apply looks for a few marks first and leaves a text without them alone: each wording must hold one of them.</summary>
    [Fact]
    public void Every_replaced_wording_is_reached()
    {
        var phrases = ((string Old, string New)[])typeof(OpenVCO.Formats.I18n.TextFixes).GetField("Phrases", System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.NonPublic)!.GetValue(null)!;
        Assert.Equal([], phrases.Select(p => p.Old).Where(old => OpenVCO.Formats.I18n.TextFixes.Apply(old) == old));
    }

    /// <summary>The goods a trader's window can show: those our data names, and the cargo of pirate ships, any trade good up to
    /// level 10 (ClientSession.SeaEncounters).</summary>
    private static HashSet<string> GoodsPlayersCanGet()
    {
        var goods = ObtainableArticles();
        foreach (string file in new[] { Path.Combine(Root, "data", "game", "generated", "items.json"), Path.Combine(Root, "data", "game", "itemprops.json") })
        {
            using JsonDocument document = JsonDocument.Parse(File.ReadAllText(file));
            JsonElement items = document.RootElement.TryGetProperty("ItemProps", out JsonElement props) ? props : document.RootElement;
            foreach (JsonProperty item in items.EnumerateObject())
                if (item.Value.ValueKind == JsonValueKind.Object && item.Value.TryGetProperty("ItemType", out JsonElement type) && type.GetInt32() == 14
                    && item.Value.TryGetProperty("Level", out JsonElement level) && level.GetInt32() <= 10) goods.Add(item.Name);
        }
        return goods;
    }

    [ClientInstallFact]
    public void Every_goods_description_a_trader_shows_is_translated()
    {
        HashSet<string> obtainable = GoodsPlayersCanGet();
        var shown = new InstallText(TestEnvironment.ClientPath!).GoodsTexts().Keys.Where(obtainable.Contains).ToList();
        Assert.True(shown.Count >= 160, "goods with a description: " + shown.Count);
        foreach (string language in Others)
        {
            Dictionary<string, string> table = Read(Path.Combine(Root, "data", "i18n", language, TextFixes.GoodsTable + ".json"));
            Assert.True(shown.All(table.ContainsKey), language + ": " + string.Join(", ", shown.Where(key => !table.ContainsKey(key))));
            // three lines of the parchment; a longer text shrinks until it is hard to read
            Assert.All(table, entry => Assert.True(entry.Value.Length <= (language == "zh" ? 60 : 130), $"{language}: {entry.Key}: {entry.Value.Length} characters"));
        }
    }

    [ClientInstallFact]
    public void The_goods_descriptions_fit_the_time_and_every_people()
    {
        Dictionary<string, string> texts = new InstallText(TestEnvironment.ClientPath!).GoodsTexts();
        Assert.Contains("strengthening remedy", texts["IDName00003484"]);
        Assert.DoesNotContain(texts, entry => Regex.IsMatch(entry.Value, "viagra|marijuana|hallucinogen|manmade|synthetic ivor|by Indians|Orientals|borigin(?!al Australians)", RegexOptions.IgnoreCase));
    }

    [Client070InstallFact]
    public void No_task_text_keeps_them()
    {
        VoyageCentury.Core.Data.ClientText text = VoyageCentury.Core.Data.ClientText.For(Path.Combine(TestEnvironment.ClientPath!, "resource"));
        Assert.DoesNotContain(text.Entries, e => e.Value.Contains("borigin", StringComparison.Ordinal) || e.Value.Contains("the Orientals", StringComparison.Ordinal));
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

    /// <summary>A row like "{0} and {1}" matches every text with an "and" in it: a finished Chinese task line lost its own
    /// words to it. Such a text needs a row of its own with the whole line.</summary>
    [Fact]
    public void No_row_is_only_a_joining_word_between_placeholders()
    {
        var bare = new System.Text.RegularExpressions.Regex(@"^\{\d\},? (and|or|of|to|in|on|at|for|from|with|by) \{\d\}\.?$");
        Assert.Empty(English().SelectMany(table => table.Value.Keys.Where(key => bare.IsMatch(key)).Select(key => table.Key + ": " + key)));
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

    /// <summary>Lists of every article there is. An article named in any other data file is one players can get, the rule of
    /// tools/i18n/hover.py (obtainable_articles).</summary>
    private static readonly HashSet<string> Catalogues =
    [
        "itemprops.json", "items.json", "item-pictures.json", "no-cash-shop.json", "item-looks.json", "item-models.json", "catalog-items.json",
        "catalog-tooltips.json", "strings.json", "buffs.json", "summary.json", "research070.json", "server-articles.json", "article-skills.json",
    ];

    internal static HashSet<string> ObtainableArticles()
    {
        string data = Path.Combine(Root, "data", "game"), generated = Path.Combine(data, "generated");
        var named = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (string file in Directory.GetFiles(data, "*.json").Concat(Directory.GetFiles(generated, "*.json")))
            if (!Catalogues.Contains(Path.GetFileName(file)))
                foreach (Match m in Regex.Matches(File.ReadAllText(file), "\"([A-Za-z][A-Za-z0-9_]+)\"")) named.Add(m.Groups[1].Value);
        using JsonDocument buffs = JsonDocument.Parse(File.ReadAllText(Path.Combine(generated, "buffs.json")));
        foreach (JsonProperty medicine in buffs.RootElement.GetProperty("ItemProps").EnumerateObject())
            if (medicine.Name.StartsWith("DJ", StringComparison.Ordinal)) named.Add(medicine.Name);   // the Apothecary's shelf
        foreach (Match m in Regex.Matches(File.ReadAllText(Path.Combine(data, "no-cash-shop.json")), "\"([A-Za-z0-9_]+)\"")) named.Remove(m.Groups[1].Value);
        return named;
    }

    /// <summary>The article descriptions stand apart from the other hover texts in the 0.70 file, and the list of texts to
    /// translate once left them out: 496 articles were English in every language.</summary>
    [ClientInstallFact]
    public void Every_article_players_can_get_has_its_description_translated()
    {
        HashSet<string> obtainable = ObtainableArticles();
        var install = new InstallText(TestEnvironment.ClientPath!);
        var pieces = I18nTables.HoverFiles.SelectMany(install.ArticlePieces).Where(p => obtainable.Contains(p.Article))
            .Select(p => (p.Article, Key: HoverText.Key(p.Piece, [])))
            .Where(p => Regex.IsMatch(Regex.Replace(p.Key, @"\{\d+\}", ""), "[A-Za-z]{2}") && p.Key != "null").ToList();
        Assert.True(pieces.Count > 700, "article descriptions found: " + pieces.Count);
        var problems = new List<string>();
        foreach (string language in Others)
        {
            var table = Read(Path.Combine(Root, "data", "i18n", language, HoverText.Table + ".json")).Keys.Concat(Own(language, HoverText.Table).Keys).ToHashSet();
            problems.AddRange(pieces.Where(p => !table.Contains(p.Key)).DistinctBy(p => p.Key).Select(p => $"{language}: {p.Article}: {p.Key}"));
        }
        Assert.True(problems.Count == 0, $"{problems.Count} descriptions without a translation (tools/i18n/todo.py export --only hover):\n" + string.Join("\n", problems.Take(40)));
    }

    /// <summary>A potion's effect is named by the article alone, and the list of texts to translate once left such effects out:
    /// the Poisoning Potion's and Gingerbread's cells and chat lines were English in every language.</summary>
    [Fact]
    public void Every_effect_of_an_article_players_can_get_is_translated()
    {
        HashSet<string> obtainable = ObtainableArticles();
        using JsonDocument data = JsonDocument.Parse(File.ReadAllText(Path.Combine(Root, "data", "game", "generated", "buffs.json")));
        var texts = data.RootElement.GetProperty("Buffs").EnumerateArray()
            .Where(buff => buff.GetProperty("Items").EnumerateArray().Any(item => obtainable.Contains(item.GetString()!)))
            .SelectMany(buff => new[] { buff.GetProperty("Title").GetString()!, buff.GetProperty("Text").GetString()! })
            .Where(text => Regex.IsMatch(text, "[A-Za-z]{2}")).Distinct().ToList();
        Assert.True(texts.Count > 20, "effect texts found: " + texts.Count);
        var problems = new List<string>();
        foreach (string language in Others)
        {
            var hover = new HashSet<string>(Read(Path.Combine(Root, "data", "i18n", language, HoverText.Table + ".json")).Keys.Concat(Own(language, HoverText.Table).Keys), StringComparer.OrdinalIgnoreCase);
            var own = Tables(language).SelectMany(table => table.Table.Keys).ToHashSet();
            problems.AddRange(texts.Where(text => !hover.Contains(HoverText.Key(text, [])) && !own.Contains(text)).Select(text => $"{language}: {text}"));
        }
        Assert.True(problems.Count == 0, string.Join("\n", problems));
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
