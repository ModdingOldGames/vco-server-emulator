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
        string release = Directory.CreateTempSubdirectory("openvco-release-").FullName;
        try
        {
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
        finally { Directory.Delete(release, true); }
    }

    private static string Git(string folder, string arguments)
    {
        using Process git = Process.Start(new ProcessStartInfo("git", arguments) { WorkingDirectory = folder, RedirectStandardOutput = true })!;
        string text = git.StandardOutput.ReadToEnd();
        git.WaitForExit();
        return text;
    }
}
