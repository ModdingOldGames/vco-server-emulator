using OpenVCO.Bots;
using OpenVCO.Bots.Knowledge;
using OpenVCO.Bots.Personas;
using OpenVCO.Protocol;
using VoyageCentury.Core.Data;
using VoyageCentury.Core.Sessions;
using Xunit;
using Xunit.Abstractions;

namespace OpenVCO.Integration.Tests;

/// <summary>A bot with a pink name repents where no guard sees it (docs/research/town-guards.md "Bots"): the guards see as far as in the game.</summary>
[Collection("server")]
public sealed class BotRepentTests(ServerFixture fixture, ITestOutputHelper output)
{
    private const int Dock = 1024002, Suburb = 1024999;

    private static readonly Lazy<WorldAtlas> LazyAtlas = new(() => WorldAtlas.Load(Path.Combine(TestEnvironment.RepositoryRoot, "data", "game"),
        OpenVCO.Formats.ClientVersion.GeneratedFolderName(OpenVCO.Formats.ClientVersion.Detect(TestEnvironment.ClientPath))));

    [ClientInstallFact]
    public void The_bots_know_the_guarded_gates_the_server_has()
    {
        WorldAtlas atlas = LazyAtlas.Value;
        GameData data = fixture.Server!.Context.Data;
        Assert.True(atlas.GuardedGate(Suburb));
        // every standing guard of the server is near a post the bots know
        var guards = data.Monsters.Values.Where(m => m.Guard && m.Patrol == null && m.Scene % 1000 == 999).ToList();
        Assert.NotEmpty(guards);
        Assert.All(guards, g => Assert.Contains(atlas.GuardPosts(g.Scene), p => MathF.Sqrt((p.X - g.X) * (p.X - g.X) + (p.Z - g.Z) * (p.Z - g.Z)) <= p.Spread + 6f));
    }

    [ClientInstallTheory]
    [InlineData(Dock)]
    [InlineData(Suburb)]
    public async Task A_pink_bot_repents_out_of_the_guards_sight_and_is_not_arrested(int from)
    {
        var server = fixture.Server!;
        PvpRules pvp = On(context => context.Data.Rules.Pvp);
        int seconds = pvp.ResipiscenceSeconds;
        Assert.True(pvp.GuardSight >= 16f);
        string name = from == Dock ? "Dockpenitent" : "Gatepenitent", prefix = from == Dock ? "ovbotrpa" : "ovbotrpb";
        Persona persona = PersonaCatalog.Adventurer();
        foreach (string key in persona.Weights.Keys.ToList()) if (key is not ("Defend" or "Rest")) persona.Weights[key] = 0;
        persona = persona.Clone(name);
        server.Settings.Bots.CharacterNames[BotRunner.AccountName(prefix, 1)] = persona.CharacterName;
        var runner = new BotRunner(new BotRunnerOptions { ListPort = server.ListPort, AccountPrefix = prefix, Seed = 51, ClientPath = TestEnvironment.ClientPath, Atlas = LazyAtlas.Value },
            _ => PersonaBrain.Create(persona));
        using var stop = GameWait.Timeout(TimeSpan.FromSeconds(200));
        var said = new System.Collections.Concurrent.ConcurrentQueue<string>();
        runner.Log += said.Enqueue;
        Task running = runner.RunAsync(1, stop.Token);
        bool arrested = false;
        string trail = "";
        ClientSession? Bot(World world) => world.FindPlayer(persona.CharacterName) is { InWorld: true } bot ? bot : null;
        async Task<bool> Wait(Func<ClientSession, bool> done, double limit)
        {
            DateTime end = GameClock.UtcNow.AddSeconds(limit);
            while (GameClock.UtcNow < end)
            {
                bool hit = On(context =>
                {
                    if (Bot(context.World) is not { Mover: not null } bot) return false;
                    arrested |= bot.Imprisoned;
                    var (x, z) = bot.Mover!.Now();
                    string at = $" {bot.Scene}:{x:0},{z:0}{(bot.Repenting ? "R" : "")}{(bot.Imprisoned ? "!" : "")}";
                    if (!trail.EndsWith(at, StringComparison.Ordinal)) trail += at;
                    return done(bot);
                });
                if (hit) return true;
                await GameClock.Delay(250);
            }
            return false;
        }
        float NextGuard(ClientSession bot)
        {
            var (x, z) = bot.Mover!.Now();
            return On(context => context.Data.Monsters.Values.Where(m => m.Guard && m.Scene == bot.Scene)
                .Select(m => { MonsterState s = context.World.Monster(m); return MathF.Sqrt((s.X - x) * (s.X - x) + (s.Z - z) * (s.Z - z)); }).DefaultIfEmpty(999f).Min());
        }
        try
        {
            pvp.ResipiscenceSeconds = 12;
            Assert.True(await Wait(_ => true, 30), "the bot never came in");
            await GameClock.Delay(2000);
            (float X, float Z) post = from == Suburb ? LazyAtlas.Value.GuardPosts(Suburb).Select(p => (p.X, p.Z)).First() : On(context => Bot(context.World)!.Mover!.Now());
            void Near(ClientSession bot, float metres)
            {
                // open ground this far from the next guard
                var grid = bot.MovementGrid!;
                var guards = On(context => context.Data.Monsters.Values.Where(m => m.Guard && m.Scene == bot.Scene).Select(m => context.World.Monster(m)).Select(m => (m.X, m.Z)).ToList());
                for (float r = 5; r < 90; r += 2)
                    for (int i = 0; i < 24; i++)
                    {
                        float x = post.X + r * MathF.Cos(i * MathF.PI / 12), z = post.Z + r * MathF.Sin(i * MathF.PI / 12);
                        float next = guards.Min(g => MathF.Sqrt((g.X - x) * (g.X - x) + (g.Z - z) * (g.Z - z)));
                        if (!grid.IsWalkable(x, z) || next < metres || next > metres + 2) continue;
                        bot.TeleportTo(x, z);
                        return;
                    }
                Assert.Fail("no open ground near the gate");
            }
            if (from == Suburb)
            {
                On(context => { ClientSession bot = Bot(context.World)!; bot.Travel(Suburb); return 0; });
                await GameClock.Delay(2500);
            }
            On(context =>
            {
                ClientSession bot = Bot(context.World)!;
                Near(bot, from == Suburb ? 20f : 24f); // where one arrives in the dock a guard stands in sight: that is his luck, not the bot's fault
                bot.Character.Notoriety = pvp.PinkNotoriety;
                bot.SetProperty("Notoriety", pvp.PinkNotoriety, visibleToOthers: true);
                return 0;
            });
            Assert.True(await Wait(bot => bot.Repenting, 90), "the bot did not begin Resipiscence:" + trail);
            float far = On(context => NextGuard(Bot(context.World)!));
            Assert.True(far > pvp.GuardSight + 8, $"it repents {far:0} m from a guard:" + trail);
            if (from == Suburb)
            {
                // a guard comes near (the bot is put near him): it moves off and repents elsewhere
                On(context => { Near(Bot(context.World)!, 21f); return 0; });
                Assert.True(await Wait(bot => !bot.Repenting, 10), "it stayed beside the guard");
                Assert.True(await Wait(bot => bot.Repenting && NextGuard(bot) > pvp.GuardSight + 8, 60), "it did not begin again:" + trail);
            }
            Assert.True(await Wait(bot => bot.Notoriety == 0, 60), "the name did not turn blue:" + trail);
            Assert.False(arrested, "arrested:" + trail);
        }
        finally
        {
            output.WriteLine(trail);
            foreach (string line in said) output.WriteLine(line);
            pvp.ResipiscenceSeconds = seconds;
            stop.Cancel();
            try { await running; } catch (OperationCanceledException) { }
        }
    }

    private T On<T>(Func<ServerContext, T> action)
    {
        var context = fixture.Server!.Context;
        lock (context.World.Sync) return action(context);
    }
}
