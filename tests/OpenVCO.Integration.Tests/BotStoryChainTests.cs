using OpenVCO.Bots;
using OpenVCO.Bots.Knowledge;
using OpenVCO.Bots.Personas;
using OpenVCO.Protocol;
using VoyageCentury.Core.Sessions;
using VoyageCentury.Core.Data;
using VoyageCentury.Core.Persistence;
using Xunit;
using Xunit.Abstractions;

namespace OpenVCO.Integration.Tests;

/// <summary>
/// A player bot plays two rebuilt 0.70 stories to their ending as a player does: 516 "The story of Jarolim" (a cutlass
/// bought and handed in, a sail to Tripoli, a herb delivered) and 528 "The secret of the pyramid" (Alexandria, Seville,
/// Athens and Algiers, the Horus Eye Talisman bought for 10,000 silver). The test starts the first step and lifts the
/// bot's profession level past the chains' mid-way gates (14 and 20); everything else is the bot's own play.
/// </summary>
[Collection("server")]
public sealed class BotStoryChainTests
{
    private readonly ServerFixture _fixture;
    private readonly ITestOutputHelper _output;

    public BotStoryChainTests(ServerFixture fixture, ITestOutputHelper output)
    {
        _fixture = fixture;
        _output = output;
    }

    private static readonly Lazy<WorldAtlas> LazyAtlas = new(() => WorldAtlas.Load(Path.Combine(TestEnvironment.RepositoryRoot, "data", "game"),
        OpenVCO.Formats.ClientVersion.GeneratedFolderName(OpenVCO.Formats.ClientVersion.Detect(TestEnvironment.ClientPath))));

    private void Say(string line)
    {
        try { _output.WriteLine($"{GameClock.Now:HH:mm:ss.f} {line}"); } catch (InvalidOperationException) { }
    }

    private ClientSession? Session(string name)
    {
        lock (_fixture.Server!.Context.World.Sync) return _fixture.Server.Context.World.FindPlayer(name);
    }

    /// <summary>Game seconds per real second while the bot plays (server, headless client and bot share the clock).</summary>
    private const double Speed = 20;

    /// <summary>Game time the bot has for a story (the longest has taken about 55 game minutes).</summary>
    private static readonly TimeSpan GameBudget = TimeSpan.FromMinutes(240);

    /// <summary>Real time a story may take before it is stopped and failed.</summary>
    private static readonly TimeSpan HardLimit = TimeSpan.FromMinutes(14);

    [ClientInstallTheory]
    [Trait("Category", "Slow")]
    [InlineData(516, 5160400, "Jarola")]
    [InlineData(528, 5280700, "Pyramida")]
    public async Task A_bot_plays_a_story_to_its_ending(int story, int last, string name)
    {
        var server = _fixture.Server!;
        Persona persona = PersonaCatalog.Adventurer();
        foreach (string key in persona.Weights.Keys.ToList())
            if (key is not ("Quest" or "Defend" or "Rest")) persona.Weights[key] = 0;
        persona = persona.Clone(name);
        string prefix = "ovbotst" + story % 100;
        server.Settings.Bots.CharacterNames[BotRunner.AccountName(prefix, 1)] = persona.CharacterName;
        var runner = new BotRunner(new BotRunnerOptions
        {
            ListPort = server.ListPort, AccountPrefix = prefix, Seed = story, ClientPath = TestEnvironment.ClientPath, Atlas = LazyAtlas.Value,
        }, _ => PersonaBrain.Create(persona));
        runner.Log += Say;
        // real time: nothing can hold a shard longer than this
        using var stop = new CancellationTokenSource(HardLimit + TimeSpan.FromMinutes(1));
        Task running = runner.RunAsync(1, stop.Token);
        using IDisposable faster = GameClock.Faster(Speed);
        QuestBook book = QuestBook.For(server.Context.Settings);
        var chain = new List<int> { story };
        while (book.Find(chain[^1])!.Next is int next && next != 0) chain.Add(next);
        Assert.Equal(last, chain[^1]);
        bool started = false;
        var done = new HashSet<int>();
        // the game-time budget (what 40 real minutes were at speed 6), and a real-time limit over it
        DateTime deadline = GameClock.UtcNow + GameBudget, hardDeadline = DateTime.UtcNow + HardLimit, nextState = GameClock.UtcNow;
        while (GameClock.UtcNow < deadline && DateTime.UtcNow < hardDeadline && !done.Contains(last) && !running.IsCompleted)
        {
            await Task.Delay(100);
            ClientSession? s = Session(persona.CharacterName);
            if (s == null) continue;
            lock (server.Context.World.Sync)
            {
                if (!started)
                {
                    started = true;
                    s.Character.Quests.Clear();
                    s.SetVocationLevel(20);
                    s.SetMoney(40000);
                    s.StartQuest(book.Find(story)!);
                    Say($"starting {story}: {chain.Count} steps");
                }
                foreach (int id in s.Character.CompletedQuests.Select(q => q.Id).Where(chain.Contains).Where(done.Add).ToList())
                    Say($"== {id} done: scene {s.Scene}, silver {s.Money}");
                if (GameClock.UtcNow >= nextState)
                {
                    nextState = GameClock.UtcNow.AddMinutes(3);
                    Say($"state: scene {s.Scene}{(s.AtSea ? " at sea" : "")}, open {string.Join(",", s.Character.Quests.Select(q => q.Id))}, silver {s.Money}");
                }
            }
        }
        stop.Cancel();
        // the bot loop ends at its next tick once cancelled: never wait on it for ever
        try { await running.WaitAsync(TimeSpan.FromMinutes(2)); }
        catch (OperationCanceledException) { }
        catch (TimeoutException) { Assert.Fail("the bot did not stop within two minutes of the cancel"); }
        Say("completed: " + string.Join(",", done.OrderBy(i => i)) + " / " + runner.Bots[0].Stats);
        foreach (int id in chain) Assert.True(done.Contains(id), $"step {id} not completed (done: {string.Join(",", done.OrderBy(i => i))})");
    }
}
