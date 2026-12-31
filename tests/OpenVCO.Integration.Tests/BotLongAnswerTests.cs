using System.Text;
using OpenVCO.Bots;
using OpenVCO.Client;
using OpenVCO.Client.World;
using OpenVCO.Formats.I18n;
using OpenVCO.Protocol;
using VoyageCentury.Core.Sessions;
using Xunit;
using Xunit.Abstractions;

namespace OpenVCO.Integration.Tests;

/// <summary>
/// The longest answers of the bots reach a player whole, in each language: a bot's line is not cut at the 64 letters of the
/// box a player types in, so the language tables know it (docs/bots.md).
/// </summary>
[Collection("server")]
public sealed class BotLongAnswerTests(ServerFixture fixture, ITestOutputHelper output)
{
    private const string Bot = "Longtalker";
    private const string Help = "Try: follow, stop, come, party, leave, trade, duel, status, where";
    private const string Status = "Total skill level {0}, {1} silver, {2} kills, {3} trade runs. Right now: {4}.";
    private static readonly string[] Values = ["1234", "56789012", "3456", "789", "zzq"];

    private static Dictionary<string, string> Table(string language)
        => FlatJson.Parse(File.ReadAllText(Path.Combine(TestEnvironment.RepositoryRoot, "data", "i18n", language, "bots.json"), Encoding.UTF8))
            .Where(p => !HiddenKey.Is(p.Key)).ToDictionary(p => p.Key, p => p.Value);

    private static string Fill(string text)
    {
        for (int i = 0; i < Values.Length; i++) text = text.Replace("{" + i + "}", Values[i]);
        return text;
    }

    /// <summary>The help, the status, and the three longest whole sentences of the language's table (without the orders to a local model).</summary>
    private static List<(string English, string Text)> Longest(string language)
    {
        Dictionary<string, string> table = Table(language);
        IEnumerable<string> sentences = table.Keys.Where(k => char.IsUpper(k[0]) && ".!?".Contains(k[^1]) && !Translator.IsTemplate(k)
            && !k.Contains("FACTS") && !k.Contains("AI,") && !k.Contains('\n')).OrderByDescending(k => table[k].Length).ThenBy(k => k, StringComparer.Ordinal).Take(3);
        return new[] { Help, Status }.Concat(sentences).Distinct().Select(k => (Fill(k), Fill(table[k]))).ToList();
    }

    private sealed class Speaker : IBotBrain
    {
        public readonly Queue<Action<BotContext>> Orders = new();

        public void Tick(BotContext context)
        {
            lock (Orders)
                if (context.PendingChat == 0 && Orders.TryDequeue(out Action<BotContext>? order)) order(context);
        }
    }

    [ClientInstallTheory]
    [InlineData("en")]
    [InlineData("de")]
    [InlineData("fr")]
    [InlineData("es")]
    [InlineData("tr")]
    [InlineData("zh")]
    public async Task The_longest_answers_arrive_whole_in_the_language_of_the_player(string language)
    {
        var server = fixture.Server!;
        var brain = new Speaker();
        string account = server.Context.Settings.Bots.AccountPrefix + "long";
        server.Context.Settings.Bots.CharacterNames[account + "01"] = Bot;
        var runner = new BotRunner(new BotRunnerOptions { ListPort = server.ListPort, AccountPrefix = account, FirstIndex = 1, Seed = 7 }, _ => brain);
        using var stop = new CancellationTokenSource(TimeSpan.FromSeconds(120));
        Task running = runner.RunAsync(1, stop.Token);

        string name = "Longear" + language;
        using var player = new GameClient(new GameClientOptions { ListPort = server.ListPort, Account = "itlong" + language, Password = "pw", Language = language });
        var heard = new List<string>();
        player.ChatReceived += line => { if (line.Speaker == Bot) heard.Add(WireText.Decode(line.Text)); };
        await player.JoinAsync(name);
        Assert.True(await player.PumpUntilAsync(() => server.Context.World.FindPlayer(Bot)?.InWorld == true && player.World.Self.MoveCount > 0, TimeSpan.FromSeconds(30)), "the bot is not in the world");

        List<(string English, string Text)> answers = Longest(language);
        lock (brain.Orders)
            foreach ((string english, _) in answers) brain.Orders.Enqueue(c => c.Whisper(name, english));
        await player.PumpUntilAsync(() => heard.Count >= answers.Count, TimeSpan.FromSeconds(20));
        foreach (string line in heard) output.WriteLine($"{line.Length}: {line}");
        Assert.Equal(answers.Select(a => a.Text), heard);
        Assert.Contains(answers, a => a.English.Length > ClientSession.ChatLength);

        stop.Cancel();
        try { await running; } catch (OperationCanceledException) { }
        await player.PumpUntilAsync(() => server.Context.World.FindPlayer(Bot) == null, TimeSpan.FromSeconds(10));
    }

    /// <summary>Every sentence of the table fits into one line of a bot, with 20 letters for each value in it (small letters start the log's own lines).</summary>
    [Fact]
    public void Every_answer_fits_into_one_line()
        => Assert.Empty(Table("en").Keys.Where(k => char.IsUpper(k[0]) && k.Length + 20 * k.Count(c => c == '{') > ClientSession.BotChatLength));
}
