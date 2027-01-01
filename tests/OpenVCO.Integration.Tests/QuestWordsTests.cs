using VoyageCentury.Core.Data;
using VoyageCentury.Core.Localization;
using VoyageCentury.Core.Sessions;
using OpenVCO.Client;
using System.Text.RegularExpressions;
using Xunit;
using Xunit.Abstractions;

namespace OpenVCO.Integration.Tests;

/// <summary>The misspelled words of the 0.70 quest texts (QuestWords): single words only, no name, number, code or key changes, and the
/// line that is looked up and translated stays the original one.</summary>
[Collection("server")]
public sealed class QuestWordsTests(ServerFixture fixture, ITestOutputHelper output)
{
    private static readonly Regex Token = new(@"[A-Za-z]+");

    private ServerContext Context => fixture.Server!.Context;

    private static IEnumerable<string> Texts(QuestDefinition q) => new[] { q.Offer, q.Journal, q.Done, q.Ending }.Where(t => t.Length > 0);

    [Fact]
    public void The_list_holds_single_small_words_and_no_name()
    {
        Assert.All(QuestWords.Words, pair =>
        {
            Assert.Matches("^[a-z]+$", pair.Key);
            Assert.Matches("^[A-Za-z]+$", pair.Value);
            Assert.False(QuestWords.Words.ContainsKey(pair.Value), pair.Value);
        });
        var names = Context.Data.Npcs.Values.Select(n => n.Name).Concat(Context.Data.Monsters.Values.Select(m => m.Name)).Concat(Context.Data.SceneNameKeys.Select(s => Context.Data.NameOf(s.Value)))
            .Concat(ItemCatalog.Names.Select(Context.Data.NameOf)).Distinct().ToList();
        Assert.True(names.Count > 1000);
        // a name with a comma of its own ("Salmon,Trout") would get a blank: none of them stands in a quest text
        var texts = QuestBook.For(Context.Settings).Quests.SelectMany(Texts).ToList();
        Assert.Equal([], names.Where(n => QuestWords.Correct(n) != n && (n.Split(' ', ',', '.').Any(w => QuestWords.Words.ContainsKey(w.ToLowerInvariant())) || texts.Any(t => t.Contains(n)))).ToList());
    }

    /// <summary>Over every quest text: letters change only inside a listed word, and all else is one blank more.</summary>
    [Fact]
    public void Nothing_but_the_listed_words_and_missing_blanks_changes()
    {
        int changed = 0;
        foreach (QuestDefinition q in QuestBook.For(Context.Settings).Quests)
            foreach (string text in Texts(q))
            {
                string shown = QuestWords.Correct(text);
                if (shown == text) continue;
                changed++;
                output.WriteLine($"{q.Id}: {shown}");
                Assert.Equal(Regex.Matches(text, @"\d+").Select(m => m.Value), Regex.Matches(shown, @"\d+").Select(m => m.Value));
                Assert.Equal(Token.Matches(text).Select(m => QuestWords.Words.GetValueOrDefault(m.Value.ToLowerInvariant(), m.Value).ToLowerInvariant()),
                    Token.Matches(shown).Select(m => m.Value.ToLowerInvariant()));
                Assert.Equal(shown, QuestWords.Correct(shown));
            }
        Assert.InRange(changed, 20, 200);
    }

    [Theory]
    [InlineData("If you give me enogh material", "If you give me enough material")]
    [InlineData("Accepte the task", "Accept the task")]
    [InlineData("run quicker.And most", "run quicker. And most")]
    [InlineData("IDName00000258 SKILL_i i_1 x", "IDName00000258 SKILL_i i_1 x")]
    [InlineData("vc.igg.com, 3,000 and Sieb.et Zucc, var.Spontanea", "vc.igg.com, 3,000 and Sieb.et Zucc, var.Spontanea")]
    [InlineData("Teysm,et Binn. var,gran", "Teysm,et Binn. var,gran")]
    public void Words_are_put_right_and_codes_stay(string text, string shown) => Assert.Equal(shown, QuestWords.Correct(text));

    [Fact]
    public void The_name_of_the_player_stays() => Assert.Equal("Thay, they said", QuestWords.Correct("Thay, thay said", "Thay"));

    /// <summary>An English player reads the corrected line; the tables still know the original, and another language gets its translation.</summary>
    [ClientInstallFact]
    public async Task The_shown_line_is_right_and_the_table_goes_by_the_original()
    {
        QuestDefinition q = QuestBook.For(Context.Settings).Find(145)!;
        Assert.Contains("dicision", q.Offer);
        using var client = new GameClient(new GameClientOptions { Host = "127.0.0.1", ListPort = fixture.Server!.ListPort, Account = "questwords", Password = "secret" });
        await client.JoinAsync("questwords");
        Assert.True(await client.PumpUntilAsync(() => client.World.Self.MoveCount > 0, TimeSpan.FromSeconds(10)), "not in the world");
        string Offer() { lock (Context.World.Sync) return Context.World.FindPlayer("questwords")!.QuestOffer(q); }
        Assert.Contains("final decision", Offer());
        client.SetLanguage("de");
        Assert.True(await client.PumpUntilAsync(() => { lock (Context.World.Sync) return !Context.World.FindPlayer("questwords")!.English; }, TimeSpan.FromSeconds(10)), "still English");
        Assert.StartsWith("Was ist los?", Offer());
    }
}
