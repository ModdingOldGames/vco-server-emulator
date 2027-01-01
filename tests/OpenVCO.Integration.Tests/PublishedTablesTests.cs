extern alias contentgen;

using System.Diagnostics;
using System.Globalization;
using contentgen::OpenVCO.ContentGen;
using Xunit;

namespace OpenVCO.Integration.Tests;

/// <summary>What a player's setup makes from the published tables is the game of this repository (docs/releasing-data.md).</summary>
public sealed class PublishedTablesTests
{
    [ClientInstallFact]
    public void Published_tables_give_the_same_game()
    {
        string repository = TestEnvironment.RepositoryRoot;
        if (File.Exists(Path.Combine(repository, "data", "game", "inputs.json"))) return;   // a published tree: nothing to hash
        CultureInfo.CurrentCulture = CultureInfo.InvariantCulture;   // as in the tool itself (InvariantGlobalization)
        string release = Directory.CreateDirectory(TestFolders.New("release")).FullName;
        string[] files = Git(repository, "ls-files data").Split('\n', StringSplitOptions.RemoveEmptyEntries);
        foreach (string file in files.Where(f => !PublishedTables.LeftOut.Any(l => System.Text.RegularExpressions.Regex.IsMatch(f, l.Pattern))))
        {
            Directory.CreateDirectory(Path.GetDirectoryName(Path.Combine(release, file))!);
            File.Copy(Path.Combine(repository, file), Path.Combine(release, file), true);
        }
        PublishedTables.Publish(TestEnvironment.ClientPath!, repository, release, files);
        Assert.Empty(PublishedTables.MissingInputs(release));

        string output = Path.Combine(release, "data", "game", "generated");
        Assert.Equal(0, contentgen::OpenVCO.ContentGen.Program.Main(["generate", "--client", TestEnvironment.ClientPath!, "--repo", release, "--out", output, "--check"]));

        File.Delete(Path.Combine(release, "data", "game", "research-070", "bbo", "bbo_atlas_guards_070.csv"));
        Assert.Single(PublishedTables.MissingInputs(release));
        Assert.NotEqual(0, contentgen::OpenVCO.ContentGen.Program.Main(["generate", "--client", TestEnvironment.ClientPath!, "--repo", release, "--out", output, "--check"]));
    }

    /// <summary>An article that stands in the hand-made items.json as well as in the generated one vanishes from the next run, with the
    /// drops and the givers that hang on it, unless Curated.PricedByHandOnly names it. The quick guard of the run above.</summary>
    [Fact]
    public void No_hand_made_article_takes_a_generated_one_away()
    {
        string game = Path.Combine(TestEnvironment.RepositoryRoot, "data", "game");
        HashSet<string> Goods(string file)
        {
            using var json = System.Text.Json.JsonDocument.Parse(File.ReadAllText(Path.Combine(game, file)), new() { CommentHandling = System.Text.Json.JsonCommentHandling.Skip, AllowTrailingCommas = true });
            return json.RootElement.GetProperty("Goods").EnumerateObject().Select(p => p.Name).ToHashSet();
        }
        string made = Path.Combine("generated", "items.json");
        if (!File.Exists(Path.Combine(game, made))) return;   // a published tree before its setup
        Assert.Equal(Curated.PricedByHandOnly.Order(), Goods("items.json").Intersect(Goods(made)).Order());
    }

    private static string Git(string folder, string arguments)
    {
        using Process git = Process.Start(new ProcessStartInfo("git", arguments) { WorkingDirectory = folder, RedirectStandardOutput = true })!;
        string text = git.StandardOutput.ReadToEnd();
        git.WaitForExit();
        return text;
    }
}
