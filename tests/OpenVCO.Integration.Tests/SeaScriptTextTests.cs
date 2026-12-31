using OpenVCO.Bots.Navigation;
using OpenVCO.Formats.I18n;
using Xunit;

namespace OpenVCO.Integration.Tests;

/// <summary>
/// What the client shows at sea while a script sails: the sail bar, the script banner, Auto Navigate's messages. They were
/// English in every language on 2026-12-25: "Wind Power Level 6" was taken for a level of something ("Wind Power Stufe 6"),
/// the banner is joined from pieces, and the messages of the client's autopilot stood in the bots' table, which the client
/// does not load.
/// </summary>
public class SeaScriptTextTests
{
    public static TheoryData<string> Others => new("de", "es", "fr", "tr", "zh");

    /// <summary>Only the tables tools/sync-unity.sh gives the client (Core/Loc.cs).</summary>
    internal static Translator Client(string language)
    {
        var translator = new Translator(language);
        foreach (string name in new[] { "client-ui", "names", "strings-by-english", "system", "company-quests", "overland-names" })
        {
            string path = Path.Combine(TestEnvironment.RepositoryRoot, "data", "i18n", language, name + ".json");
            if (File.Exists(path)) translator.AddTable(FlatJson.Parse(File.ReadAllText(path)));
        }
        return translator;
    }

    /// <summary>The bag shows an article of the expeditions by the name in the client's own tables (UiText.Get, ServerArticles).</summary>
    [Theory]
    [MemberData(nameof(Others))]
    public void Every_article_of_the_expeditions_has_its_name_in_the_client(string language)
    {
        var client = Client(language);
        string path = Path.Combine(TestEnvironment.RepositoryRoot, "data", "game", "generated", "strings.json");
        using var strings = System.Text.Json.JsonDocument.Parse(File.ReadAllText(path));
        var names = strings.RootElement.GetProperty("Strings").EnumerateObject().Where(p => p.Name.StartsWith("OVR", StringComparison.Ordinal)).Select(p => p.Value.GetString()!).Distinct().ToList();
        Assert.True(names.Count > 600, names.Count + " names");
        Assert.Empty(names.Where(name => client.Exact(name) is not { } text || text == name));
    }

    [Theory]
    [MemberData(nameof(Others))]
    public void The_sail_bar_and_the_script_banner_are_in_the_players_language(string language)
    {
        var client = Client(language);
        // the client fills these itself, so a more general template cannot take the line
        foreach (string key in new[] { "Wind Power Level {0}", "Script running: {0}", "Paused: {0}", "to {0}, about {1} left", "Distance {0} left  - berth beside the Docker" })
        {
            string text = client.Translate(key);
            Assert.True(text != key && text.Contains("{0}") && text.Contains("{1}") == key.Contains("{1}"), $"{language}: {key} -> {text}");
        }
        foreach (string word in new[] { "Auto navigate", "Auto path", "Auto battle", "Trade route", "Harvest", "Find NPC", "Leave", "Teleport Back" })
            Assert.True(client.Translate(word) != word, language + ": " + word);
        string eta = client.Translate(VoyagePilot.Eta(26 * 60));
        Assert.StartsWith("26", eta);
        if (language is "tr" or "zh") Assert.DoesNotContain("min", eta);
    }

    [Theory]
    [MemberData(nameof(Others))]
    public void What_a_script_says_at_sea_is_in_the_players_language(string language)
    {
        var client = Client(language);
        string[] english =
        [
            "Caught in a storm: Auto Navigate stopped. Your ship lies at anchor; resume once you are out.",
            "Auto Navigate waits until your ship is out of the storm.",
            "Auto Navigate cancelled", "Auto Navigate works only at sea.", "Auto Navigate paused.",
            "You took the helm: Auto Navigate paused.",
            "Your ship was hit: Auto Navigate stopped.", "Your ship sank: Auto Navigate ended.",
            "Hull at 34 %: Auto Navigate stopped. Repair the ship.",
            "Provisions for 2 day(s) left: Auto Navigate stopped.",
            "Pirates sighted: Auto Navigate stopped.", "A hostile ship turns on you: Auto Navigate stopped.",
            "Arrived in Venice", "No known route to Venice.",
            "Searching for ships", "The sea is clear", "Out of cannonballs: sea battle stopped.",
            "Under attack: the route waits (auto battle is off)",
        ];
        var left = new List<string>();
        foreach (string line in english)
        {
            string text = client.Translate(line);
            if (text == line || text.Contains("Auto Navigate") || text.Contains("stopped") || text.Contains("Pirates sighted") || text.Contains("hostile ship")) left.Add($"{line} -> {text}");
        }
        Assert.True(left.Count == 0, language + ":\n" + string.Join("\n", left));
    }
}
