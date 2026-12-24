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
    }

    [ClientInstallFact]
    public void Setup_gets_every_table_back_and_the_published_copy_holds_no_original_sentence()
    {
        string work = TestFolders.New("i18n-published");
        string published = Path.Combine(work, "data", "i18n"), output = Path.Combine(work, "generated");
        string generated = Path.Combine(Root, "data", "game", "generated");
        Directory.CreateDirectory(output);
        foreach (string file in Directory.GetFiles(generated, "*.json")) File.Copy(file, Path.Combine(output, Path.GetFileName(file)));
        int left = I18nTables.Publish(TestEnvironment.ClientPath!, Root, generated, published, null);
        Assert.InRange(left, 0, 400);   // texts that mix the original with ours, in all six folders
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
                foreach ((string key, string text) in Read(file))
                {
                    if (HiddenKey.Is(key)) continue;
                    all++;
                    if ((own.GetValueOrDefault(key) ?? open.GetValueOrDefault(key)) == text) same++;
                }
            }
            Assert.True(same >= all * 0.995, $"{language}: {same} of {all} texts came back");
        }
    }
}
