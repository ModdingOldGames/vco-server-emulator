using OpenVCO.Bots;
using OpenVCO.Bots.Behaviours;
using OpenVCO.Bots.Knowledge;
using OpenVCO.Bots.Navigation;
using OpenVCO.Bots.Personas;
using OpenVCO.Client;
using OpenVCO.Protocol;
using VoyageCentury.Core.Data;
using VoyageCentury.Core.Sessions;
using Xunit;
using Xunit.Abstractions;

namespace OpenVCO.Integration.Tests;

/// <summary>
/// A bot on its way to a quest said "Come closer and I'll trade with you" and walked on: the answer gave it no reason to stay
/// (joined check of the sixth build). Here every bot has an errand across Athens Port that never ends, so nothing is left to chance.
/// </summary>
[Collection("server")]
public sealed class BotWaitsForPlayerTests(ServerFixture fixture, ITestOutputHelper output)
{
    private const int AthensPort = 1024002;
    private static readonly Lazy<WorldAtlas> Atlas = new(() => WorldAtlas.Load(Path.Combine(TestEnvironment.RepositoryRoot, "data", "game"),
        OpenVCO.Formats.ClientVersion.GeneratedFolderName(OpenVCO.Formats.ClientVersion.Detect(TestEnvironment.ClientPath))));

    /// <summary>As strong as a quest under way: up and down between the start point and the docker, 66 m apart.</summary>
    private sealed class Errand : Behaviour
    {
        private bool _back;
        public override double Score(BotContext c) => 0.75;

        public override BehaviourResult Tick(BotContext c)
        {
            (float x, float z) = _back ? (45f, -16f) : (-17f, -40f);
            c.Nav.GoTo(x, z, 2f);
            if (c.Nav.Update() != NavStatus.Moving) _back = !_back;
            return BehaviourResult.Running;
        }

        public override void Stop(BotContext c) => c.Nav.Stop();
    }

    private sealed class Scene(ServerFixture fixture, ITestOutputHelper output, string bot, GameClient human, BotRunner runner, CancellationTokenSource stop, Task running) : IAsyncDisposable
    {
        public readonly List<string> Whispers = [], Notices = [];
        public GameClient Human => human;
        public string Behaviour => runner.Bots[0].Stats?.Behaviour ?? "";
        private World World => fixture.Server!.Context.World;

        public T On<T>(string name, Func<ClientSession, T> read) { lock (World.Sync) return read(World.Sessions.Single(s => s.Name == name)); }
        public (float X, float Z) Bot => On(bot, s => s.Mover!.Now());
        public static float Between((float X, float Z) a, (float X, float Z) b) => MathF.Sqrt((a.X - b.X) * (a.X - b.X) + (a.Z - b.Z) * (a.Z - b.Z));
        public float Apart => Between(Bot, On(human.World.Self.Name, s => s.Mover!.Now()));
        public Task Pump(double seconds) => human.PumpForAsync(TimeSpan.FromSeconds(seconds));
        public Task<bool> Until(Func<bool> condition, double seconds) => human.PumpUntilAsync(condition, TimeSpan.FromSeconds(seconds));

        /// <summary>The bot is so far off and going farther.</summary>
        public async Task Leaving(float from, float to)
        {
            float last = Apart;
            Assert.True(await Until(() =>
            {
                float now = Apart;
                bool leaves = now > last + 0.05f && now >= from && now <= to;
                last = now;
                return leaves;
            }, 60), "the bot never set out");
        }

        public async Task<string> Ask(string text, bool aloud = false)
        {
            await Pump(1.3); // the server's whisper interval
            int before = Whispers.Count;
            if (aloud) human.Say(text); else human.Whisper(bot, text);
            // the server shows him his own whisper under the bot's name first: that is no answer
            string? Answer() => Whispers.Skip(before).FirstOrDefault(line => line != text);
            Assert.True(await Until(() => Answer() != null, 12), $"no answer to '{text}'");
            string answer = Answer()!;
            output.WriteLine($"{text} -> {answer} ({Apart:F1} m apart, {Behaviour})");
            return answer;
        }

        /// <summary>Metres the bot covers in the next seconds, after the second in which it decides.</summary>
        public async Task<float> Covered(double seconds)
        {
            await Pump(1.2);
            (float X, float Z) from = Bot;
            await Pump(seconds);
            float covered = Between(from, Bot);
            output.WriteLine($"{covered:F1} m in {seconds} s, {Behaviour}");
            return covered;
        }

        public async Task GoesOn(double within)
        {
            (float X, float Z) from = Bot;
            using IDisposable faster = GameClock.Faster(6);
            Assert.True(await Until(() => Between(from, Bot) > 10, within), $"the bot did not go on with its errand within {within} s ({Behaviour})");
        }

        public async ValueTask DisposeAsync()
        {
            stop.Cancel();
            try { await running; } catch (OperationCanceledException) { }
            human.Dispose();
            stop.Dispose();
        }
    }

    private async Task<Scene> MeetAsync(string tag)
    {
        var server = fixture.Server!;
        string bot = "Waits" + tag, player = "Asker" + tag, prefix = "ovbotw" + tag;
        Persona persona = PersonaCatalog.Socialite().Clone(bot);
        foreach (string key in persona.Weights.Keys.Concat(["Loiter", "Tavern", "Unload", "Outfit", "Appraise", "Pet"]).ToList()) persona.Weights[key] = 0;
        server.Settings.Bots.CharacterNames[BotRunner.AccountName(prefix, 1)] = bot;
        var runner = new BotRunner(new BotRunnerOptions { ListPort = server.ListPort, AccountPrefix = prefix, Seed = 11, ClientPath = TestEnvironment.ClientPath, Atlas = Atlas.Value }, _ =>
        {
            PersonaBrain brain = PersonaBrain.Create(persona);
            brain.Brain.Add(new Errand());
            return brain;
        });
        runner.Log += line => { try { output.WriteLine(line); } catch (InvalidOperationException) { } };
        // the player stands there first: the bot sets out at once
        var human = new GameClient(new GameClientOptions { ListPort = server.ListPort, Account = "itasker" + tag, Password = "pw" });
        await human.JoinAsync(player);
        Assert.True(await human.PumpUntilAsync(() => human.World.Self.MoveCount > 0, TimeSpan.FromSeconds(20)));
        var stop = GameWait.Timeout(TimeSpan.FromSeconds(400));
        var scene = new Scene(fixture, output, bot, human, runner, stop, runner.RunAsync(1, stop.Token));
        human.ChatReceived += line => { if (line.Speaker == bot) scene.Whispers.Add(line.Text); };
        human.SystemMessageReceived += message => scene.Notices.Add(message.Text);
        Assert.True(await human.PumpUntilAsync(() => human.World.Players.Any(p => p.Name == bot), TimeSpan.FromSeconds(30)), "the bot never showed up");
        return scene;
    }

    [ClientInstallFact]
    public async Task Asked_for_a_trade_it_comes_stays_while_the_window_is_open_and_then_goes_on()
    {
        await using Scene scene = await MeetAsync("a");
        await scene.Leaving(12, 18);
        Assert.Contains("Come closer", await scene.Ask("trade"));
        Assert.True(await scene.Until(() => scene.Apart <= 8, 12), $"it asked him to come closer and walked on: {scene.Apart:F0} m apart, {scene.Behaviour}");
        await scene.Ask("trade");
        Assert.Contains(scene.Notices, n => n.Contains("wants to trade with you"));
        scene.Human.Command("Exchange Waitsa");
        Assert.True(await scene.Until(() => scene.Human.World.View(ViewId.TradeMine) != null, 10), "no trade window");
        // longer than it waits for anything else
        using (GameClock.Faster(8)) await scene.Pump(60);
        Assert.NotNull(scene.Human.World.View(ViewId.TradeMine));
        Assert.True(scene.Apart <= 10, $"it left the open trade: {scene.Apart:F0} m apart");
        scene.Human.Command("CancelExchange");
        await scene.GoesOn(60);
    }

    [ClientInstallTheory]
    [InlineData("b", "hello there", false)]
    [InlineData("c", "party", false)]
    [InlineData("d", "duel", false)]
    [InlineData("e", "stop", false)]
    [InlineData("f", "trade", false)]
    [InlineData("g", "Waitsg hello", true)]
    public async Task Spoken_to_it_stands_for_a_while_and_then_goes_on(string tag, string text, bool aloud)
    {
        await using Scene scene = await MeetAsync(tag);
        await scene.Leaving(1, 5);
        await scene.Ask(text, aloud);
        float covered = await scene.Covered(2.5);
        Assert.True(covered < 1.5f, $"asked '{text}' it answered and walked on, {covered:F0} m in 2.5 s");
        await scene.GoesOn(60);
    }

    [ClientInstallFact]
    public async Task When_the_player_does_not_come_it_goes_on_too()
    {
        await using Scene scene = await MeetAsync("h");
        await scene.Leaving(12, 18);
        Assert.Contains("Come closer", await scene.Ask("trade"));
        scene.Human.Say("/go 1024001");
        Assert.True(await scene.Until(() => scene.Human.World.SceneId == 1024001, 20), "the player did not leave");
        float covered = await scene.Covered(5);
        Assert.True(covered < 1.5f, $"it did not wait, {covered:F0} m in 5 s");
        await scene.GoesOn(60);
    }

    [ClientInstallFact]
    public async Task Attacked_while_it_waits_it_defends_itself()
    {
        await using Scene scene = await MeetAsync("i");
        World world = fixture.Server!.Context.World;
        var ground = MonsterGround.Of(fixture.Server!.Settings, AthensPort)!;
        MonsterDefinition monster = fixture.Server!.Context.Data.Monsters.InScene(AthensPort).Where(m => ground.Reachable(m.X + 2, m.Z)).MinBy(m => m.Level)!;
        output.WriteLine($"{monster.Name}, level {monster.Level}");
        foreach (string name in new[] { "Askeri", "Waitsi" }) scene.On(name, s => { s.TeleportTo(monster.X + 2, monster.Z); return 0; });
        await scene.Ask("stop");
        Assert.True(await scene.Until(() => scene.Behaviour == "WaitForPlayer", 5), $"it does not wait ({scene.Behaviour})");
        scene.On("Waitsi", s => { world.Provoke(monster, s); return 0; });
        Assert.True(await scene.Until(() => scene.Behaviour == "Defend", 20), $"it let itself be beaten ({scene.Behaviour})");
    }
}
