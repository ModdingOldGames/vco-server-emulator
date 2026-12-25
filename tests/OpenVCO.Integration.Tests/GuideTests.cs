using System.Text.RegularExpressions;
using VoyageCentury.Core.Configuration;
using VoyageCentury.Core.Data;
using Xunit;

namespace OpenVCO.Integration.Tests;

/// <summary>
/// The player guides (docs/guides/*.md, format in docs/guides/README.md): front matter, cross links that point at real
/// entities, and generated tables that match the server's data. Run with UPDATE_GUIDES=1 to rewrite the generated blocks.
/// </summary>
[Collection("server")] // some tests change the shared rules for a while (faster gathering): the tables must not be read then
public sealed class GuideTests
{
    private static readonly string Folder = Path.Combine(TestEnvironment.RepositoryRoot, "docs", "guides");
    private static readonly string[] Categories = ["Basics", "Character", "Combat", "Sea", "Economy", "World", "Society", "Extras"];
    private static readonly string[] Kinds = ["item", "monster", "npc", "scene", "quest", "ship", "skill", "guide", "pet"];
    private static readonly Regex LinkPattern = new(@"\[\[(?<kind>[a-z]+):(?<id>[^\]|\\]+)(\\?\|(?<label>[^\]]*))?\]\]");
    private static readonly Regex ShotPattern = new(@"!\[[^\]]*\]\(shot:(?<file>[^)]+)\)");

    private static IEnumerable<string> Guides() => Directory.Exists(Folder)
        ? Directory.EnumerateFiles(Folder, "*.md").Where(f => !Path.GetFileName(f).Equals("README.md", StringComparison.OrdinalIgnoreCase)).Order()
        : [];

    /// <summary>The front matter's key: value lines.</summary>
    private static Dictionary<string, string> FrontMatter(string text)
    {
        var lines = text.Replace("\r\n", "\n").Split('\n');
        Assert.Equal("---", lines[0]);
        int end = Array.IndexOf(lines, "---", 1);
        Assert.True(end > 0, "front matter not closed");
        return lines[1..end].Where(l => l.Contains(':')).ToDictionary(l => l[..l.IndexOf(':')].Trim(), l => l[(l.IndexOf(':') + 1)..].Trim());
    }

    [Fact]
    public void Every_guide_has_its_front_matter()
    {
        var ids = new HashSet<string>();
        foreach (string file in Guides())
        {
            var front = FrontMatter(File.ReadAllText(file));
            Assert.Equal(Path.GetFileNameWithoutExtension(file), front["id"]);
            Assert.True(ids.Add(front["id"]));
            Assert.False(string.IsNullOrWhiteSpace(front["title"]), file);
            Assert.Contains(front["category"], Categories);
            Assert.True(int.TryParse(front["order"], out _), file + ": order");
            if (front.TryGetValue("related", out string? related))
                Assert.Matches(@"^\[([a-z]+:[^,\]]+(, *[a-z]+:[^,\]]+)*)?\]$", related);
            // no local paths of the author's machine in a published guide
            Assert.DoesNotMatch(@"(?i)[a-z]:[\\/]+users[\\/]+|/home/[^/\s]+/", File.ReadAllText(file));
        }
    }

    [ClientInstallFact]
    public void Generated_tables_match_the_server_data()
    {
        var context = Context();
        bool update = Environment.GetEnvironmentVariable("UPDATE_GUIDES") == "1";
        var stale = new List<string>();
        foreach (string file in Guides())
        {
            string text = File.ReadAllText(file);
            string filled = GuideTables.Fill(text, context);
            if (filled == text) continue;
            if (update) File.WriteAllText(file, filled);
            else stale.Add(Path.GetFileName(file));
        }
        Assert.True(stale.Count == 0, "stale generated tables (run the tests with UPDATE_GUIDES=1): " + string.Join(", ", stale));
    }

    [ClientInstallFact]
    public void Cross_links_point_at_real_entities()
    {
        var context = Context();
        context.LoadItems();
        var guides = Guides().Select(Path.GetFileNameWithoutExtension).ToHashSet();
        string generated = TestEnvironment.GeneratedFolder;
        string skills = File.ReadAllText(Path.Combine(generated, "skills.json")) + File.ReadAllText(Path.Combine(generated, "catalog-skills.json"))
            + File.ReadAllText(Path.Combine(generated, "catalog-tooltips.json"));
        var quests = context.Quests.Quests.Select(q => q.Id).ToHashSet();
        var ships = context.Ships.Ships.Select(s => s.Name).ToHashSet();
        var scenes = System.Text.Json.JsonDocument.Parse(File.ReadAllText(Path.Combine(generated, "scenes.json"))).RootElement
            .GetProperty("Scenes").EnumerateArray().Select(s => s.GetProperty("Id").GetInt32()).ToHashSet();
        var pets = PetCatalog.For(context.Settings).ByKey.Keys.ToHashSet(StringComparer.Ordinal);
        var broken = new List<string>();
        foreach (string file in Guides())
        {
            string text = File.ReadAllText(file);
            var front = FrontMatter(text);
            var targets = LinkPattern.Matches(text).Select(m => (Kind: m.Groups["kind"].Value, Id: m.Groups["id"].Value.Trim())).ToList();
            if (front.TryGetValue("related", out string? related))
                targets.AddRange(related.Trim('[', ']').Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
                    .Select(t => (Kind: t[..t.IndexOf(':')], Id: t[(t.IndexOf(':') + 1)..])));
            foreach (var (kind, id) in targets)
            {
                bool ok = kind switch
                {
                    "guide" => guides.Contains(id),
                    "item" => ItemCatalog.Find(id) != null,
                    "npc" => int.TryParse(id, out int npc) && context.Data.Npcs.ContainsKey(npc),
                    "monster" => int.TryParse(id, out int monster) && context.Data.Monsters.ContainsKey(monster),
                    "quest" => int.TryParse(id, out int quest) && quests.Contains(quest),
                    "scene" => int.TryParse(id, out int scene) && (context.Data.SceneNameKeys.ContainsKey(scene) || scenes.Contains(scene)),
                    "ship" => ships.Contains(id),
                    "skill" => skills.Contains('"' + id + '"', StringComparison.Ordinal),
                    "pet" => pets.Contains(id),
                    _ => false,
                };
                if (!ok) broken.Add($"{Path.GetFileName(file)}: [[{kind}:{id}]]");
            }
            foreach (Match shot in ShotPattern.Matches(text))
                Assert.Matches(@"^[a-z0-9-]+\.png$", shot.Groups["file"].Value);
        }
        Assert.True(broken.Count == 0, "broken guide links:\n" + string.Join("\n", broken));
        Assert.All(Kinds, k => Assert.Matches("^[a-z]+$", k));
    }

    private static GuideTables.Context Context()
    {
        string root = TestEnvironment.RepositoryRoot;
        EmulatorSettings settings = EmulatorSettings.Load(root, Path.Combine(root, "config", "emulator.json"));
        settings.ClientPath = TestEnvironment.ClientPath!; // the install the other tests use, not whatever emulator.json names
        return new GuideTables.Context(settings, GameData.Load(settings));
    }
}
