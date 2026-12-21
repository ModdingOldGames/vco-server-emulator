using OpenVCO.Bots;
using OpenVCO.Bots.Knowledge;
using OpenVCO.Bots.Personas;
using OpenVCO.Client;
using OpenVCO.Client.World;
using OpenVCO.Protocol;
using VoyageCentury.Core.Sessions;
using Xunit;
using Xunit.Abstractions;

namespace OpenVCO.Integration.Tests;

/// <summary>Playerbots: quest-doing, duels, following across scenes, and pirates that attack players only when allowed.</summary>
[Collection("server")]
public sealed class BotQuestPvpTests
{
    private readonly ServerFixture _fixture;
    private readonly ITestOutputHelper _output;

    public BotQuestPvpTests(ServerFixture fixture, ITestOutputHelper output)
    {
        _fixture = fixture;
        _output = output;
    }

    private static readonly Lazy<WorldAtlas> LazyAtlas = new(() => WorldAtlas.Load(Path.Combine(TestEnvironment.RepositoryRoot, "data", "game"),
        OpenVCO.Formats.ClientVersion.GeneratedFolderName(OpenVCO.Formats.ClientVersion.Detect(TestEnvironment.ClientPath))));

    private BotRunner Runner(string prefix, Persona persona, int seed)
    {
        var server = _fixture.Server!;
        server.Settings.Bots.CharacterNames[BotRunner.AccountName(prefix, 1)] = persona.CharacterName;
        var runner = new BotRunner(new BotRunnerOptions
        {
            ListPort = server.ListPort, AccountPrefix = prefix, Seed = seed, ClientPath = TestEnvironment.ClientPath, Atlas = LazyAtlas.Value,
        }, _ => PersonaBrain.Create(persona));
        runner.Log += line => { try { _output.WriteLine($"{GameClock.Now:HH:mm:ss.f} {line}"); } catch (InvalidOperationException) { } };
        return runner;
    }

    private static Persona Only(Persona persona, string name, params string[] keep)
    {
        foreach (string key in persona.Weights.Keys.ToList())
            if (!keep.Contains(key) && key is not ("Defend" or "Rest")) persona.Weights[key] = 0;
        return persona.Clone(name);
    }

    private ClientSession? Session(string name)
    {
        lock (_fixture.Server!.Context.World.Sync) return _fixture.Server.Context.World.FindPlayer(name);
    }

    private static async Task<bool> WaitAsync(Func<bool> condition, TimeSpan timeout, GameClient? pump = null)
    {
        DateTime deadline = GameClock.UtcNow + timeout;
        while (GameClock.UtcNow < deadline)
        {
            if (condition()) return true;
            if (pump != null) await pump.PumpForAsync(TimeSpan.FromMilliseconds(250));
            else await GameClock.Delay(250);
        }
        return condition();
    }

    private async Task<(GameClient Client, List<string> Messages, List<string> Scripts)> HumanAsync(string account, string name)
    {
        var client = new GameClient(new GameClientOptions { ListPort = _fixture.Server!.ListPort, Account = account, Password = "pw" });
        var messages = new List<string>();
        var scripts = new List<string>();
        client.SystemMessageReceived += m => { lock (messages) messages.Add(m.Text); };
        client.ScriptReceived += m => { lock (scripts) scripts.Add(m.Text); };
        await client.JoinAsync(name);
        await client.PumpUntilAsync(() => client.World.Self.MoveCount > 0, TimeSpan.FromSeconds(10));
        return (client, messages, scripts);
    }

    private static bool Has(List<string> list, string fragment)
    {
        lock (list) return list.Any(t => t.Contains(fragment, StringComparison.OrdinalIgnoreCase));
    }

    private static async Task StopAsync(CancellationTokenSource stop, Task running)
    {
        stop.Cancel();
        try { await running; } catch (OperationCanceledException) { }
    }

    [ClientInstallFact]
    public async Task Adventurer_bot_takes_and_completes_a_quest()
    {
        Persona persona = Only(PersonaCatalog.Adventurer(), "Questa", "Quest");
        BotRunner runner = Runner("ovbotqu", persona, 21);
        using var stop = GameWait.Timeout(TimeSpan.FromSeconds(200));
        Task running = runner.RunAsync(1, stop.Token);
        // the bot's game minutes (walks, voyages, work) on a game clock four times faster
        using IDisposable faster = GameClock.Faster(4);
        bool done = await WaitAsync(() => runner.Bots.Count > 0 && runner.Bots[0].Stats?.QuestsCompleted >= 1, TimeSpan.FromSeconds(190));
        await StopAsync(stop, running);
        _output.WriteLine("questa: " + runner.Bots[0].Stats);
        Assert.True(done, "the bot completed no quest");
        Assert.True(runner.Bots[0].Stats!.QuestsTaken >= 1);
    }

    [ClientInstallFact]
    public async Task Bot_accepts_a_duel_fights_it_and_follows_a_player_into_another_scene()
    {
        Persona persona = Only(PersonaCatalog.Socialite(), "Duella", "Socialize");
        persona.Weights["Socialize"] = 0.1;
        BotRunner runner = Runner("ovbotdu", persona, 31);
        using var stop = GameWait.Timeout(TimeSpan.FromSeconds(200));
        Task running = runner.RunAsync(1, stop.Token);
        (GameClient human, List<string> messages, _) = await HumanAsync("itduelist", "Duelist");
        using GameClient _human = human;
        Assert.True(await WaitAsync(() => human.World.Players.Any(p => p.Name == "Duella"), TimeSpan.FromSeconds(30), human), "the bot never showed up");

        // Follow across scenes: the player walks out of the Athens dock into the city through the exit.
        await WaitAsync(() => false, TimeSpan.FromSeconds(1.5), human);
        human.Whisper("Duella", "follow");
        await WaitAsync(() => false, TimeSpan.FromSeconds(3), human);
        int from = human.World.SceneId;
        AtlasLink exit = LazyAtlas.Value.LinksFrom(from).Where(l => !l.Sail && l.TargetScene > 0 && LazyAtlas.Value.KindOf(l.TargetScene) == SceneKind.City)
            .OrderBy(l => (l.X - human.World.Self.X) * (l.X - human.World.Self.X) + (l.Z - human.World.Self.Z) * (l.Z - human.World.Self.Z)).First();
        float offset = Math.Max(10f, exit.Radius + 6f);
        human.Say(FormattableString.Invariant($"/tp {exit.X + offset} {exit.Z}"));
        await WaitAsync(() => false, TimeSpan.FromSeconds(4), human);
        human.MoveTo(exit.X, exit.Z);
        Assert.True(await WaitAsync(() => human.World.SceneId == exit.TargetScene, TimeSpan.FromSeconds(15), human), "the player did not take the exit");
        bool followed = await WaitAsync(() => Session("Duella")?.Scene == exit.TargetScene, TimeSpan.FromSeconds(60), human);
        Assert.True(followed, $"the bot did not follow into {exit.TargetScene}");
        human.Whisper("Duella", "stop");
        await WaitAsync(() => human.World.Players.Any(p => p.Name == "Duella"), TimeSpan.FromSeconds(10), human);
        Entity? duella = human.World.Players.FirstOrDefault(p => p.Name == "Duella");
        if (duella != null) human.Say(FormattableString.Invariant($"/tp {duella.X + 2f} {duella.Z}"));
        await WaitAsync(() => false, TimeSpan.FromSeconds(1.5), human);

        human.Command("Duel Duella");
        Assert.True(await WaitAsync(() => Has(messages, "duel between"), TimeSpan.FromSeconds(15), human), "the bot did not accept the duel");
        Assert.True(await WaitAsync(() => Has(messages, "strikes at you in the duel") || Has(messages, "wins the duel") || Has(messages, "draw"), TimeSpan.FromSeconds(60), human),
            "the bot never fought");
        Assert.True(runner.Bots[0].Stats!.DuelsFought >= 1);
        human.Say("/heal");

        await StopAsync(stop, running);
        _output.WriteLine("duella: " + runner.Bots[0].Stats);
        Assert.True(runner.Bots[0].Stats!.ScenesFollowed >= 1);
    }

    [ClientInstallFact]
    public async Task Pirate_bot_attacks_player_ships_only_when_allowed()
    {
        (GameClient human, List<string> messages, _) = await HumanAsync("itmerchant", "Merchant");
        using GameClient _human = human;
        human.Say("/exp SKILL_HAND 6000000");
        human.Say("/ship 1024003");
        Assert.True(await WaitAsync(() => human.World.SceneId == 1024003, TimeSpan.FromSeconds(10), human));

        async Task<bool> Sail(string prefix, string name, bool allowed)
        {
            Persona persona = Only(PersonaCatalog.Pirate(), name, "Pirate");
            persona.AttacksPlayers = allowed;
            var server = _fixture.Server!;
            server.Settings.Bots.CharacterNames[BotRunner.AccountName(prefix, 1)] = name;
            BotRunner runner = Runner(prefix, persona, 41);
            using var stop = GameWait.Timeout(TimeSpan.FromSeconds(150));
            Task running = runner.RunAsync(1, stop.Token);
            // the bot's game minutes (walks, voyages, work) on a game clock four times faster
            using IDisposable faster = GameClock.Faster(4);
            await WaitAsync(() => Session(name) != null, TimeSpan.FromSeconds(20), human);
            lock (server.Context.World.Sync)
            {
                ClientSession pirate = Session(name)!;
                pirate.GainSkillExperience("SKILL_HAND", 6_000_000);
                // the levels raise max HP, not HP: heal him, or the bot first sits out its wounds (recovery is now 0.17 % of max
                // HP a second, docs/research/bbo-deep/land.md) and the voyage never starts inside the test window
                pirate.SetHp(pirate.MaxHp);
                pirate.SetSp(pirate.MaxSp);
            }
            lock (messages) messages.Clear();
            bool attacked = await WaitAsync(() =>
            {
                ClientSession? bot = Session(name);
                if (bot is { AtSea: true, Scene: 1024003 } && bot.Mover != null)
                {
                    (float bx, float bz) = bot.Mover.Now();
                    if (MathF.Abs(human.World.Self.X - bx) > 60f || MathF.Abs(human.World.Self.Z - bz) > 60f)
                        human.Say(FormattableString.Invariant($"/tp {bx + 25f} {bz}"));
                }
                return Has(messages, name + " attacks your ship");
            }, TimeSpan.FromSeconds(allowed ? 120 : 45), human);
            await StopAsync(stop, running);
            _output.WriteLine($"{name} ({(allowed ? "allowed" : "not allowed")}): {runner.Bots[0].Stats}");
            return attacked;
        }

        Assert.False(await Sail("ovbotpa", "Peaceful", allowed: false), "a pirate attacked a player without permission");
        Assert.True(await Sail("ovbotpb", "Corsair", allowed: true), "the allowed pirate never attacked the player ship");
    }
}
