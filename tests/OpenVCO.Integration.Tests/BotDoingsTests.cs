using System.Text;
using OpenVCO.Bots.Behaviours;
using OpenVCO.Formats.I18n;
using Xunit;

namespace OpenVCO.Integration.Tests;

/// <summary>A bot asked for "help" or "status" said "Right now: grind" in every language (Codex, live tests 2): what it does has words now, in each.</summary>
public sealed class BotDoingsTests
{
    private const string Status = "Total skill level 512, 90210 silver, 12 kills, 3 trade runs. Right now: ";

    private static readonly List<string> Behaviours = typeof(Behaviour).Assembly.GetTypes().Where(t => t.IsSubclassOf(typeof(Behaviour)) && !t.IsAbstract)
        .Select(t => t.Name.Replace("Behaviour", "")).ToList();

    [Fact]
    public void Every_behaviour_has_words_of_its_own()
    {
        Assert.True(Behaviours.Count > 35, Behaviours.Count + " behaviours");
        Assert.Empty(Behaviours.Except(BotDoings.Phrases.Keys));
        Assert.Empty(BotDoings.Phrases.Keys.Except(Behaviours));
        Assert.Equal(BotDoings.Phrases["ArenaFight"], BotDoings.Phrase("ArenaFight:chase"));
        Assert.Equal(BotDoings.Nothing, BotDoings.Phrase(""));
        Assert.DoesNotContain(BotDoings.Phrases.Values, p => p.Contains(" in "));
    }

    [Theory]
    [InlineData("de")]
    [InlineData("fr")]
    [InlineData("es")]
    [InlineData("tr")]
    [InlineData("zh")]
    public void The_status_is_in_the_players_language_whatever_the_bot_does(string language)
    {
        Dictionary<string, string> table = FlatJson.Parse(File.ReadAllText(Path.Combine(TestEnvironment.RepositoryRoot, "data", "i18n", language, "bots.json"), Encoding.UTF8));
        var bots = new Translator(language) { FromParts = false };
        bots.AddTable(table);
        foreach (string behaviour in Behaviours.Append("").Append("SomethingNew"))
        {
            string phrase = BotDoings.Phrase(behaviour);
            Assert.True(table.TryGetValue(phrase, out string? own) && own != phrase, phrase + " is not in the table");
            string status = bots.Translate(Status + phrase + "."), here = bots.Translate($"Right now: {phrase} in Athens.");
            Assert.Contains(own!, status);
            Assert.DoesNotContain(phrase, status);
            Assert.DoesNotContain("Right now", status);
            Assert.Contains(own!, here);
            Assert.Contains("Athens", here);
        }
    }
}
