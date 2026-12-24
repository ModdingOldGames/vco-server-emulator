using System.Diagnostics;
using VoyageCentury.Core.Configuration;
using VoyageCentury.Core.Hosting;
using VoyageCentury.Core.Population;
using Xunit;
using Xunit.Abstractions;

namespace OpenVCO.Integration.Tests;

/// <summary>
/// Server startup with a living population (docs/bots.md "Population", startup): the console server reports Ready before
/// the population exists and creates / loads it in the background, bots appearing over time; a restart catches the
/// saved bots up on the time the server was down.
/// </summary>
[Collection("server")]
public sealed class PopulationStartupTests
{
    private readonly ITestOutputHelper _output;

    public PopulationStartupTests(ITestOutputHelper output) => _output = output;

    private static EmulatorSettings Settings(string work, int size)
    {
        string root = TestEnvironment.RepositoryRoot;
        EmulatorSettings settings = EmulatorSettings.Load(root, Path.Combine(root, "config", "emulator.json"));
        settings.Admin.AllAccountsAreAdmins = true; // GM / QA commands drive the test
        settings.ClientPath = TestEnvironment.ClientPath!;
        settings.ListPort = 0;
        settings.GamePort = 0;
        settings.Bots.Enabled = false;
        settings.PlayerBots.Count = 0;
        settings.SeaCombat.Encounters = false;
        settings.AccountsFile = Path.Combine(work, "accounts.json");
        settings.GuildsFile = Path.Combine(work, "guilds.json");
        settings.LegacyCharactersFile = Path.Combine(work, "none.json");
        settings.Logging.File = Path.Combine(work, "emulator.log");
        settings.Population.Enabled = true;
        settings.Population.MinBotsAroundPlayer = 0; // the town crowd adds bots; the tests that count bots place their own
        settings.Population.Size = size;
        settings.Population.Guilds = false;
        settings.Population.FullBots = false;
        return settings;
    }

    /// <summary>
    /// Ready must not wait for the bot population (that is what the test checks: 0 of 200 bots warm at Ready). The time itself is
    /// the game data load, which grew with rc10 (guards, patrols, BBO spawns, NPC names): about 4.6 s alone and up to 6.5 s
    /// beside five other test shards in December 2026, so the limit is 8 s (was 5 s). A load that waited for the population
    /// would take a minute here (warm after ~70 s). On a machine at full load (several test runs at once, 2026-12-23) the same
    /// start took 5.7 to 8.8 s, on this commit's code and on 6920a98's alike, and the warm-up 110 to 137 s: the limit grows with
    /// the warm-up measured in the same run (an eighth of it, which is these 8 s and a bit on a quiet machine).
    /// </summary>
    private const int ReadyLimitMs = 8000;
    private const int ReadyShareOfWarmUp = 8;

    [ClientInstallFact]
    public async Task Ready_comes_before_the_population_and_bots_appear_over_time()
    {
        string work = TestFolders.New("popstart");
        Directory.CreateDirectory(work);
        var options = new EmbeddedServerOptions { ConfigureLogging = false, PopulationInBackground = true };
        var watch = Stopwatch.StartNew();
        EmbeddedServer server = await EmbeddedServer.StartAsync(Settings(work, 200), default, options);
        double readyMs = watch.Elapsed.TotalMilliseconds;
        BotPopulation population;
        int atReady;
        long limitMs;
        await using (server)
        {
            population = server.Population!;
            atReady = population.WarmCount;
            _output.WriteLine($"Ready after {readyMs:F0} ms with {atReady}/200 bots");
            Assert.False(population.IsWarm);
            // the server answers while the world warms up
            Assert.True(server.ListPort > 0 && server.GamePort > 0);
            using (var probe = new System.Net.Sockets.TcpClient()) await probe.ConnectAsync("127.0.0.1", server.GamePort);
            // 200 bots with up to 21 days of head start take 2-3 minutes alone; under parallel test load 3 minutes ran out (rc8)
            Task finished = await Task.WhenAny(population.WarmUp, Task.Delay(TimeSpan.FromMinutes(6)));
            Assert.Same(population.WarmUp, finished);
            _output.WriteLine($"warm after {watch.ElapsedMilliseconds} ms");
            limitMs = Math.Max(ReadyLimitMs, watch.ElapsedMilliseconds / ReadyShareOfWarmUp);
            Assert.True(readyMs < limitMs, $"Ready took {readyMs:F0} ms, limit {limitMs} ms");
            Assert.Equal(200, population.Bots.Count);
            Assert.Equal(200, population.WarmCount);
            Assert.True(atReady < 200);
            // pretend the server was down for two days: the restart catches the saved bots up
            lock (server.Context.World.Sync)
                foreach (PopulationBot bot in population.Bots) bot.Clock = population.Now - 2 * 86400;
        }

        // restart on the same data: the 200 bots load, Ready is just as quick, nothing new is created
        watch.Restart();
        EmbeddedServer again = await EmbeddedServer.StartAsync(Settings(work, 200), default, options);
        await using (again)
        {
            Assert.True(watch.ElapsedMilliseconds < limitMs, $"restart Ready took {watch.ElapsedMilliseconds} ms, limit {limitMs} ms");
            BotPopulation loaded = again.Population!;
            await loaded.WarmUp.WaitAsync(TimeSpan.FromMinutes(4));
            Assert.Equal(200, loaded.Bots.Count);
            _output.WriteLine($"restart warm after {watch.ElapsedMilliseconds} ms");
            lock (again.Context.World.Sync)
                Assert.All(loaded.Bots, bot => Assert.True(loaded.Now - bot.Clock < 120, $"{bot.Name} clock {loaded.Now - bot.Clock} s behind"));
        }
        try { Directory.Delete(work, true); } catch (IOException) { }
    }
}
