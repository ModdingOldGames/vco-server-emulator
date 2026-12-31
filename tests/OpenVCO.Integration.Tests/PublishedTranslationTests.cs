extern alias contentgen;

using contentgen::OpenVCO.ContentGen;
using OpenVCO.Formats.I18n;
using Xunit;

namespace OpenVCO.Integration.Tests;

/// <summary>
/// The translation tables a release publishes (docs/i18n.md, "Published tables"): no sentence of the original game in
/// them, and the player's setup gets the same tables back from his own 0.70 files.
/// </summary>
public sealed class PublishedTranslationTests
{
    private static string Root => TestEnvironment.RepositoryRoot;

    private static Dictionary<string, string> Read(string path) => File.Exists(path) ? FlatJson.Parse(File.ReadAllText(path)) : [];

    [Fact]
    public void A_hashed_key_is_stable_and_no_table_takes_it_for_a_text()
    {
        string key = HiddenKey.Of("Not enough money.");
        Assert.Equal(key, HiddenKey.Of("Not enough money."));
        Assert.NotEqual(key, HiddenKey.Of("Not enough money"));
        Assert.Equal(HiddenKey.Prefix.Length + 32, key.Length);
        Assert.True(HiddenKey.Is(key));
        var translator = new Translator("de");
        translator.AddTable(new Dictionary<string, string> { [key] = "Nicht genug Geld." });
        translator.AddKeyed("strings", new Dictionary<string, string> { [key] = "Nicht genug Geld." });
        Assert.Equal("Not enough money.", translator.Translate("Not enough money."));   // English, never an empty text
        Assert.Equal(0, translator.Count);
        Assert.Empty(translator.Keyed("strings"));
        // a text setup cannot find is compared by the translator itself
        string late = HiddenKey.Late("A soldier was hurt and now waits for the healer.");
        Assert.False(HiddenKey.Is(late));
        translator.AddTable(new Dictionary<string, string> { [late] = "Ein Soldat wurde verletzt und wartet nun auf den Heiler." });
        Assert.Equal("Ein Soldat wurde verletzt und wartet nun auf den Heiler.", translator.Translate("A soldier was hurt and now waits for the healer."));
        Assert.Equal("Ein Soldat wurde verletzt und wartet nun auf den Heiler.", translator.Exact("A soldier was hurt and now waits for the healer."));
        Assert.Null(translator.Exact("A soldier was hurt and now waits for the healer!"));
        Assert.Equal(0, translator.Count);
    }

    /// <summary>These two tables are published as they are: every line in them is ours, also what an entry keeps as "Original".</summary>
    [ClientInstallFact]
    public void Our_quest_texts_repeat_no_sentence_of_the_original_game()
        => Assert.Equal(0, TextAudit.Run(TestEnvironment.ClientPath!, null, new[] { "quest-rewrites-reborn.json", "quest-amounts-reborn.json" }
            .Select(name => Path.Combine(Root, "data", "game", "research-070", name))));

    [ClientInstallFact]
    public void Setup_gets_every_table_back_and_the_published_copy_holds_no_original_sentence()
    {
        string work = TestFolders.New("i18n-published");
        string published = Path.Combine(work, "data", "i18n"), output = Path.Combine(work, "generated");
        string generated = Path.Combine(Root, "data", "game", "generated");
        Directory.CreateDirectory(output);
        foreach (string file in Directory.GetFiles(generated, "*.json")) File.Copy(file, Path.Combine(output, Path.GetFileName(file)));
        var lost = I18nTables.Publish(TestEnvironment.ClientPath!, Root, generated, published, null);
        Assert.Equal(5, lost.Count);
        // a text of ours that repeats seven words of the game stays English in a release: word it differently
        Assert.True(lost.Values.All(l => l.Count == 0), "translations lost in the release:\n" + string.Join("\n", lost.SelectMany(l => l.Value.Select(t => l.Key + "/" + t)).Take(40)));
        I18nTables.Generate(TestEnvironment.ClientPath!, work, output);
        // the audit finds nothing (the names of pirate ships are longer than a run of words, but no sentences)
        Assert.Equal(0, TextAudit.Run(TestEnvironment.ClientPath!, null, Directory.GetFiles(published, "*.json", SearchOption.AllDirectories)
            .Where(f => Path.GetFileName(f) != "names.json" && !f.Contains("glossary"))));

        foreach (string language in new[] { "de", "fr", "es", "tr", "zh" })
        {
            int all = 0, same = 0;
            foreach (string file in Directory.GetFiles(Path.Combine(Root, "data", "i18n", language), "*.json"))
            {
                string name = Path.GetFileName(file);
                var open = Read(Path.Combine(published, language, name));
                var own = Read(Path.Combine(output, "i18n-own", language, name));
                var translator = new Translator(language);
                translator.AddTable(open);
                foreach ((string key, string text) in Read(file))
                {
                    if (HiddenKey.Is(key)) continue;
                    if (open.ContainsKey(HiddenKey.Late(key))) Assert.Equal(text, translator.Exact(key));   // the game finds it by itself
                    all++;
                    if ((own.GetValueOrDefault(key) ?? open.GetValueOrDefault(key) ?? open.GetValueOrDefault(HiddenKey.Late(key))) == text) same++;
                }
            }
            Assert.True(same >= all * 0.995, $"{language}: {same} of {all} texts came back");
        }
    }
}
