using System.Collections.Concurrent;
using System.Runtime.CompilerServices;
using OpenVCO.Bots;
using OpenVCO.Bots.Behaviours;
using OpenVCO.Bots.Knowledge;
using OpenVCO.Bots.Personas;
using OpenVCO.Client;
using OpenVCO.Client.World;
using OpenVCO.Formats.Navigation;
using OpenVCO.Protocol;
using VoyageCentury.Core.Sessions;
using Xunit;
using Xunit.Abstractions;

namespace OpenVCO.Integration.Tests;

internal static class IdleDefaults
{
    /// <summary>Bots in the other tests must work without idle spells (their timings assume it); BotSocialTests opts its
    /// own brains back in (LoiterBehaviour.Enabled / AcknowledgeReflex.Enabled).</summary>
    [ModuleInitializer]
    internal static void Init() => IdleBudget.Enabled = false;
}

/// <summary>
/// Idle and social bots (docs/bots.md "Idle time and manners"): emote limits, the idle budget, the 0.70 emote names, and
/// bots in Athens that sit on valid spots, gather and trade emotes, greet a player who walks up, and go back to work.
/// </summary>
[Collection("server")]
public sealed class BotSocialTests
{
    private readonly ServerFixture _fixture;
    private readonly ITestOutputHelper _output;

    public BotSocialTests(ServerFixture fixture, ITestOutputHelper output)
    {
        _fixture = fixture;
        _output = output;
    }

    [Fact]
    public void Emote_limits_hold_per_bot_per_scene_and_per_player()
    {
        var t = new DateTime(2026, 12, 12, 20, 0, 0, DateTimeKind.Utc);
        SocialBoard.Reset();
        SocialBoard.Clock = () => t;
        try
        {
            // a bot: one emote per 12 s
            Assert.True(SocialBoard.TryEmote("Ana", 1));
            Assert.False(SocialBoard.TryEmote("Ana", 1));
            t = t.AddSeconds(13);
            Assert.True(SocialBoard.TryEmote("Ana", 1));
            // a scene: 8 a minute from all bots
            SocialBoard.Reset();
            for (int i = 0; i < SocialBoard.SceneEmotesPerMinute; i++) Assert.True(SocialBoard.TryEmote("Bot" + i, 2));
            Assert.False(SocialBoard.TryEmote("Late", 2));
            Assert.True(SocialBoard.TryEmote("Late", 3));
            t = t.AddSeconds(61);
            Assert.True(SocialBoard.TryEmote("Later", 2));
            // a player: one greeting from any bot per 45 s, the same bot again only after 15 min
            SocialBoard.Reset();
            Assert.True(SocialBoard.TryAcknowledge("Ana", "Ike", 1));
            t = t.AddSeconds(20);
            Assert.False(SocialBoard.TryAcknowledge("Ben", "Ike", 1));
            t = t.AddSeconds(30);
            Assert.True(SocialBoard.TryAcknowledge("Ben", "Ike", 1));
            t = t.AddMinutes(5);
            Assert.False(SocialBoard.TryAcknowledge("Ana", "Ike", 1));
            t = t.AddMinutes(11);
            Assert.True(SocialBoard.TryAcknowledge("Ana", "Ike", 1));
            // spots: 2.5 m apart
            SocialBoard.ClaimSpot("Ana", 1, 10, 10);
            Assert.False(SocialBoard.SpotFree("Ben", 1, 11, 10));
            Assert.True(SocialBoard.SpotFree("Ben", 1, 13, 10));
            Assert.True(SocialBoard.SpotFree("Ana", 1, 10, 10));
        }
        finally
        {
            SocialBoard.Clock = () => GameClock.UtcNow;
            SocialBoard.Reset();
        }
    }

    [Fact]
    public void Idle_budget_keeps_the_persona_share_and_idles_more_in_the_evening()
    {
        var random = new Random(7);
        foreach (double share in new[] { 0.12, 0.2, 0.4 })
        {
            double idle = 0, work = 0;
            for (int i = 0; i < 20000; i++)
            {
                double spell = 120 * Math.Pow(12.5, random.NextDouble());
                idle += spell;
                work += IdleBudget.WorkGap(random, spell, share);
            }
            double measured = idle / (idle + work);
            _output.WriteLine($"share {share:P0}: measured {measured:P1}");
            Assert.InRange(measured, share - 0.02, share + 0.02);
        }
        Assert.True(IdleBudget.DaypartFactor(20) > IdleBudget.DaypartFactor(15));
        Assert.True(IdleBudget.DaypartFactor(15) > IdleBudget.DaypartFactor(9));
        Assert.True(double.IsPositiveInfinity(IdleBudget.WorkGap(random, 300, 0)));
        // the personas: grinders and pirates the most efficient, socialites the idlest; the mix about a fifth
        Assert.True(PersonaCatalog.Socialite().Idleness > PersonaCatalog.Trader().Idleness);
        Assert.True(PersonaCatalog.Trader().Idleness > PersonaCatalog.Grinder().Idleness);
    }

    [ClientInstallFact]
    public void Bot_emotes_are_the_0_70_command_window_emotes()
    {
        var actions = _fixture.Server!.Context.Data.Actions;
        foreach (string emote in Emotes070.All)
            Assert.True(actions.Resolve(emote) >= 0, $"{emote} does not resolve to an action");
        Assert.Equal(actions.IndexOf("216"), actions.Resolve(Emotes070.Wave)); // wave0_1
        Assert.Equal(actions.IndexOf("220"), actions.Resolve(Emotes070.Bow));  // salute0
        Assert.True(actions.IndexOf("401") >= 0 && actions.IndexOf("105") >= 0, "sitdown / sitting missing");
    }

    private static WorldAtlas Atlas => LazyAtlas.Value;
    private static readonly Lazy<WorldAtlas> LazyAtlas = new(() => WorldAtlas.Load(Path.Combine(TestEnvironment.RepositoryRoot, "data", "game"),
        OpenVCO.Formats.ClientVersion.GeneratedFolderName(OpenVCO.Formats.ClientVersion.Detect(TestEnvironment.ClientPath))));

    private static async Task<bool> WaitAsync(Func<bool> condition, TimeSpan timeout)
    {
        DateTime deadline = GameClock.UtcNow + timeout;
        while (GameClock.UtcNow < deadline)
        {
            if (condition()) return true;
            await GameClock.Delay(200);
        }
        return condition();
    }

    private T Locked<T>(Func<T> read)
    {
        lock (_fixture.Server!.Context.World.Sync) return read();
    }

    /// <summary>
    /// Four idle bots in the start town: two sit down (AskSit) on spots of the standing ground (on the walk grid, nothing
    /// crossing the body) apart from everyone, two gather and trade emotes (each bot at most one per 12 s). A watcher sees
    /// the 401 sitdown and the held 105 seated pose; one who arrives later sees them seated too. A player who walks up to the
    /// group gets a wave, bow or nod. When the spell is over the sitters stand up and the bots go on with something else.
    /// </summary>
    [ClientInstallFact]
    public async Task Idle_bots_sit_on_valid_spots_gather_trade_emotes_greet_a_player_and_go_back_to_work()
    {
        var server = _fixture.Server!;
        SocialBoard.Reset();
        LoiterBehaviour.GroundShare = 1; // this one is about the ground; the benches are in BotSeatTests
        var names = new[] { "Sedia", "Sedib", "Talka", "Talkb" };
        var modes = new[] { LoiterBehaviour.Mode.Sit, LoiterBehaviour.Mode.Sit, LoiterBehaviour.Mode.Chat, LoiterBehaviour.Mode.Chat };
        var runner = new BotRunner(new BotRunnerOptions { ListPort = server.ListPort, ClientPath = TestEnvironment.ClientPath, Atlas = Atlas, Seed = 41 }, _ => new WanderBrain());
        string logFile = Path.Combine(_fixture.WorkDirectory, "social-bots.log");
        runner.Log += line => { lock (runner) File.AppendAllText(logFile, $"{GameClock.Now:HH:mm:ss.f} {line}{Environment.NewLine}"); };
        _output.WriteLine("bot log: " + logFile);
        using var stop = new CancellationTokenSource();
        var brains = new List<PersonaBrain>();
        var handles = new List<BotHandle>();
        var loops = new List<Task>();

        // the watcher: a plain player in the start town, recording what it sees the bots do
        using var watcher = new GameClient(new GameClientOptions { ListPort = server.ListPort, Account = "socwatch", Password = "x" });
        await watcher.JoinAsync("Watcher");
        await watcher.PumpUntilAsync(() => watcher.World.Self.MoveCount > 0, TimeSpan.FromSeconds(10));
        var seen = new ConcurrentQueue<(DateTime At, int Id, int Action)>();
        watcher.ActionPlayed += a => seen.Enqueue((GameClock.UtcNow, a.ObjectId, a.Action));
        // stand off to the side so the bots' arrival is not "walking up"
        (float wx, float wz) = (watcher.World.Self.X, watcher.World.Self.Z);
        NavGrid? grid = NavGridCache.Get(TestEnvironment.ClientPath, watcher.World.SceneId);
        (float X, float Z) aside = grid?.NearestWalkable(wx + 22, wz, 12) ?? (wx + 22, wz);
        watcher.MoveTo(aside.X, aside.Z);

        for (int i = 0; i < names.Length; i++)
        {
            Persona persona = PersonaCatalog.Socialite().Clone(names[i]);
            persona.Chattiness = 1.5; // always the waving kind (0.2 + 0.6 x chattiness)
            foreach (string key in persona.Weights.Keys.ToList()) persona.Weights[key] = key is "Defend" or "Rest" or "Wander" ? persona.Weights[key] : 0;
            PersonaBrain brain = PersonaBrain.Create(persona);
            LoiterBehaviour loiter = brain.Brain.Find<LoiterBehaviour>()!;
            loiter.Enabled = true;
            loiter.ForceMode = modes[i];
            loiter.FixedSeconds = modes[i] == LoiterBehaviour.Mode.Sit ? 50 : 70;
            foreach (AcknowledgeReflex reflex in brain.Brain.Reflexes.OfType<AcknowledgeReflex>()) reflex.Enabled = true;
            // the account is the character's name (BotRunner joins with the account as the name)
            (BotHandle handle, Task loop) = runner.StartBot(names[i], brain, stop.Token, 100 + i, c => c.Memory[LoiterBehaviour.DueKey] = 0.0);
            brains.Add(brain);
            handles.Add(handle);
            loops.Add(loop);
        }
        try
        {
            ClientSession Session(string name) => server.Context.World.Sessions.Single(s => s.Name == name);
            // pump the watcher in the background
            var pump = Task.Run(async () => { while (!stop.IsCancellationRequested) { watcher.Pump(); await Task.Delay(50); } });

            Assert.True(await WaitAsync(() => Locked(() => server.Context.World.Sessions.Count(s => names.Contains(s.Name) && s.Resting)) == 2, TimeSpan.FromSeconds(60)),
                "the two sitters did not sit down");
            int scene = Locked(() => Session(names[0]).Scene);
            StandingGround? ground = StandingGround.Get(server.Settings.ResourcePath, scene);
            Assert.NotNull(ground);
            var spots = Locked(() => names.Select(n => (Name: n, At: Session(n).Mover!.Now())).ToList());
            foreach (var s in spots) _output.WriteLine($"{s.Name} at ({s.At.Item1:F1}, {s.At.Item2:F1}) {ground!.Check(s.At.Item1, s.At.Item2)}");
            for (int i = 0; i < 2; i++)
            {
                var at = spots[i].At;
                Assert.Equal(StandingGround.Fault.None, ground!.Check(at.Item1, at.Item2));
                foreach (var other in spots.Where(o => o.Name != spots[i].Name))
                    Assert.True(Distance(at, other.At) >= 2.4f, $"{spots[i].Name} sits {Distance(at, other.At):F1} m from {other.Name}");
            }
            // the watcher saw the sitdown (401) and holds the seated pose (105) on both
            int sitdown = server.Context.Data.Actions.IndexOf("401"), sitting = server.Context.Data.Actions.IndexOf("105");
            int[] sitterIds = Locked(() => names.Take(2).Select(n => Session(n).ObjectId).ToArray());
            Assert.True(await WaitAsync(() => sitterIds.All(id => watcher.World.Entities.TryGetValue(id, out Entity? e) && e.Action == sitting), TimeSpan.FromSeconds(5)),
                "the watcher does not see the sitters seated");
            Assert.All(sitterIds, id => Assert.Contains(seen, s => s.Id == id && s.Action == sitdown));
            // someone arriving later sees them seated as well (ShowTo places a resting player seated)
            using (var late = new GameClient(new GameClientOptions { ListPort = server.ListPort, Account = "soclate", Password = "x" }))
            {
                await late.JoinAsync("Latecomer");
                await late.PumpUntilAsync(() => sitterIds.All(id => late.World.Entities.ContainsKey(id)), TimeSpan.FromSeconds(10));
                // the pose comes in a message of its own after the entity
                await late.PumpUntilAsync(() => sitterIds.All(id => late.World.Entities[id].Action == sitting), TimeSpan.FromSeconds(5));
                Assert.All(sitterIds, id => Assert.Equal(sitting, late.World.Entities[id].Action));
                late.Disconnect();
            }

            // the talkers gather and trade emotes
            int[] talkerIds = Locked(() => names.Skip(2).Select(n => Session(n).ObjectId).ToArray());
            var conversation = Emotes070.Conversation.Select(e => server.Context.Data.Actions.Resolve(e)).ToHashSet();
            Assert.True(await WaitAsync(() => seen.Count(s => talkerIds.Contains(s.Id) && conversation.Contains(s.Action)) >= 2, TimeSpan.FromSeconds(60)),
                "the talkers traded no emotes");
            var talk = Locked(() => names.Skip(2).Select(n => Session(n).Mover!.Now()).ToList());
            Assert.True(Distance(talk[0], talk[1]) < 4.5f, $"the talkers stand {Distance(talk[0], talk[1]):F1} m apart, not together");

            // the watcher walks up to the talkers: one of them greets it (wave, bow or nod)
            var greeting = Emotes070.Greeting.Select(e => server.Context.Data.Actions.Resolve(e)).ToHashSet();
            int before = seen.Count(s => talkerIds.Contains(s.Id) && greeting.Contains(s.Action));
            DateTime walkUp = GameClock.UtcNow;
            (float tx, float tz) = talk[0];
            watcher.MoveTo(tx + 3.5f, tz);
            Assert.True(await WaitAsync(() => seen.Count(s => talkerIds.Contains(s.Id) && greeting.Contains(s.Action) && s.At >= walkUp) > 0, TimeSpan.FromSeconds(20)),
                $"nobody greeted the player who walked up to ({tx + 3.5f:F1}, {tz:F1}); talkers at "
                + string.Join(", ", Locked(() => names.Skip(2).Select(n => Session(n).Mover!.Now()).Select(p => $"({p.Item1:F1}, {p.Item2:F1})")))
                + "; " + string.Join(" | ", brains.Skip(2).Select(b => string.Join(" / ", b.Brain.History.TakeLast(3)))));

            // per bot: no two emotes closer than the bot interval (a little slack for the network)
            foreach (int id in talkerIds.Concat(sitterIds))
            {
                var times = seen.Where(s => s.Id == id && (conversation.Contains(s.Action) || greeting.Contains(s.Action))).Select(s => s.At).OrderBy(x => x).ToList();
                for (int k = 1; k < times.Count; k++)
                    Assert.True((times[k] - times[k - 1]).TotalSeconds >= SocialBoard.BotEmoteSeconds - 1.5, $"bot {id} emoted twice within {(times[k] - times[k - 1]).TotalSeconds:F1} s");
            }

            // the spell ends: sitters stand up, every bot goes on with something else and has its next spell ahead
            Assert.True(await WaitAsync(() => Locked(() => server.Context.World.Sessions.Count(s => names.Contains(s.Name) && s.Resting)) == 0, TimeSpan.FromSeconds(90)),
                "the sitters did not stand up");
            Assert.True(await WaitAsync(() => brains.All(b => b.Brain.History.Any(h => h.Contains("Loiter done"))), TimeSpan.FromSeconds(60)), "an idle spell did not end");
            Assert.True(await WaitAsync(() => brains.All(b => b.Brain.History.SkipWhile(h => !h.Contains("Loiter done")).Any(h => h.Contains("-> ") && !h.Contains("Loiter"))),
                TimeSpan.FromSeconds(30)), "a bot did not go back to another activity");
            foreach (BotHandle h in handles)
            {
                BotContext c = h.Context!;
                // the next spell lies ahead, or was a short draw and has begun by now
                bool again = brains[handles.IndexOf(h)].Brain.History.SkipWhile(l => !l.Contains("Loiter done")).Any(l => l.Contains("-> Loiter"));
                Assert.True(c.Memory[LoiterBehaviour.DueKey] is double due && (due > c.Time || again), "no next spell drawn");
                _output.WriteLine($"{c.See.Name}: emotes {c.Stats.Emotes}, greeted {c.Stats.Acknowledged}; {string.Join(" | ", brains[handles.IndexOf(h)].Brain.History.TakeLast(6))}");
            }
            _output.WriteLine($"emotes allowed {SocialBoard.EmotesAllowed}, refused {SocialBoard.EmotesRefused}");
            stop.Cancel();
            await pump;
        }
        finally
        {
            stop.Cancel();
            await Task.WhenAll(loops).WaitAsync(TimeSpan.FromSeconds(10)).ContinueWith(_ => { });
            watcher.Disconnect();
            LoiterBehaviour.GroundShare = 0.17;
            SocialBoard.Reset();
        }
    }

    private static float Distance((float X, float Z) a, (float X, float Z) b) => MathF.Sqrt((a.X - b.X) * (a.X - b.X) + (a.Z - b.Z) * (a.Z - b.Z));
}
