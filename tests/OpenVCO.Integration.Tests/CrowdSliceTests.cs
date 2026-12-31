using System.Text.Json;
using System.Text.Json.Nodes;
using VoyageCentury.Core.Configuration;
using VoyageCentury.Core.Hosting;
using VoyageCentury.Core.Persistence;
using VoyageCentury.Core.Population;
using Xunit;
using Xunit.Abstractions;

namespace OpenVCO.Integration.Tests;

/// <summary>
/// A crowd bot's head start runs in slices under the world lock (server speed, 2026-12-30, GrowTo with TickSliceMilliseconds):
/// on a fixed clock it takes exactly the steps, in the same order, that a simulated day per hold takes, and ends with the same
/// character (skills, money, bag, kit); it never enters the world and is forgotten afterwards.
/// </summary>
[Collection("server")]
public sealed class CrowdSliceTests(ITestOutputHelper output)
{
    private static async Task<EmbeddedServer> StartAsync()
    {
        string work = TestFolders.New("crowdslice");
        Directory.CreateDirectory(work);
        string root = TestEnvironment.RepositoryRoot;
        EmulatorSettings settings = EmulatorSettings.Load(root, Path.Combine(root, "config", "emulator.json"));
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
        settings.Population.MinBotsAroundPlayer = 0;
        settings.Population.Seed = 4243;
        settings.Population.Guilds = false;
        settings.Population.Size = 0;
        settings.Population.FullBots = false;
        settings.Population.InitialAgeDaysMax = 0;
        settings.Population.TickMilliseconds = 600_000; // no ticks of its own while the head start runs
        return await EmbeddedServer.StartAsync(settings, default, new EmbeddedServerOptions { ConfigureLogging = false });
    }

    private sealed record Grown(string Name, string Character, List<long> Steps, int Holds, bool Gone);

    private async Task<Grown> GrowAsync(int slice, int target, long until)
    {
        await using EmbeddedServer server = await StartAsync();
        BotPopulation population = server.Population!;
        (CharacterRecord record, BotPopulation.GrowTrace trace) = population.GrowSample(target, slice, until);
        bool gone;
        lock (server.Context.World.Sync)
            gone = server.Context.Accounts.FindCharacter(record.Name) == null && server.Context.World.FindPlayer(record.Name) == null && population.Bot(record.Name) == null;
        string character = WithoutWallClock(JsonSerializer.SerializeToNode(record)!).ToJsonString();
        output.WriteLine($"slice {slice} ms: {record.Name} level {population.Progress.TotalLevel(record)}, {trace.Steps.Count} steps in {trace.Holds} holds, silver {record.Money}");
        return new Grown(record.Name, character, trace.Steps, trace.Holds, gone);
    }

    // fields the real clock writes (creation and login stamps) are left out: they differ between two servers started apart
    private static JsonNode WithoutWallClock(JsonNode node)
    {
        if (node is JsonObject o)
            foreach (string key in o.Select(p => p.Key).ToList())
                if (key.Contains("Created") || key.Contains("Login") || key.EndsWith("At", StringComparison.Ordinal) || key.Contains("Time") || key.Contains("Date")) o.Remove(key);
                else if (o[key] is { } child) WithoutWallClock(child);
        if (node is JsonArray a) foreach (JsonNode? child in a) if (child != null) WithoutWallClock(child);
        return node;
    }

    [ClientInstallFact]
    public async Task A_crowd_head_start_in_slices_takes_the_same_steps_and_ends_with_the_same_character()
    {
        long until = DateTimeOffset.UtcNow.ToUnixTimeSeconds() / 86400 * 86400;
        const int target = 60;
        Grown day = await GrowAsync(0, target, until), again = await GrowAsync(0, target, until);
        Grown sliced = await GrowAsync(20, target, until), fine = await GrowAsync(1, target, until);
        Assert.Equal(day.Steps, again.Steps);
        Assert.Equal(day.Character, again.Character); // the baseline is deterministic on a fixed clock

        foreach (Grown run in new[] { sliced, fine })
        {
            Assert.Equal(day.Name, run.Name);
            Assert.Equal(day.Steps, run.Steps);
            Assert.Equal(day.Character, run.Character);
            Assert.True(run.Holds >= day.Holds, $"slices took {run.Holds} holds, a day per hold {day.Holds}");
            Assert.True(run.Gone, "the sample character was left behind");
        }
        Assert.True(day.Gone);
        Assert.True(day.Steps.Count > 48, $"only {day.Steps.Count} steps: the head start fitted into one hold and proves nothing");
    }

    [ClientInstallFact]
    public async Task A_crowd_bot_that_walked_off_comes_again_as_the_same_character_and_brings_no_silver_twice()
    {
        await using EmbeddedServer server = await StartAsync();
        long until = DateTimeOffset.UtcNow.ToUnixTimeSeconds() / 86400 * 86400;
        (bool same, bool hidden, long before, long after) = server.Population!.ReserveRoundTrip(40, until);
        output.WriteLine($"same {same}, hidden while waiting {hidden}, silver {before} then {after}");
        Assert.True(same, "another character (or a copy) came back from the reserve");
        Assert.True(hidden, "the waiting crowd bot was still in the world or findable by name");
        Assert.Equal(before, after);
    }

    [ClientInstallFact]
    public async Task A_crowd_bot_waiting_for_its_turn_to_grow_takes_one_that_walked_off_meanwhile()
    {
        await using EmbeddedServer server = await StartAsync();
        long until = DateTimeOffset.UtcNow.ToUnixTimeSeconds() / 86400 * 86400;
        (bool same, bool held, long waited) = server.Population!.ReserveTakenWhileWaitingForTurn(40, until);
        output.WriteLine($"same {same}, the other still growing {held}, waited {waited} ms");
        Assert.True(same, "the waiting crowd bot did not take the one that walked off");
        Assert.True(held, "it got the turn first: the walked-off one waited behind a grow");
        Assert.True(waited < 5000, $"it waited {waited} ms although one of its band was in the reserve");
    }

    /// <summary>A strong captain's crowd (total level about 330, band 264-396): how long a head start to each part of the band
    /// takes, and whether it lands in the band (Crowd third: Genoa got 1 crowd bot in 4 minutes at a share of 0.25, 6 at 0.35).</summary>
    [ClientInstallFact]
    public async Task A_head_start_for_a_strong_captain_lands_in_his_band()
    {
        long until = DateTimeOffset.UtcNow.ToUnixTimeSeconds() / 86400 * 86400;
        foreach (int target in new[] { 270, 330, 396 })
        {
            await using EmbeddedServer server = await StartAsync();
            var watch = System.Diagnostics.Stopwatch.StartNew();
            (CharacterRecord record, BotPopulation.GrowTrace trace) = server.Population!.GrowSample(target, 20, until);
            int level = server.Population!.Progress.TotalLevel(record);
            output.WriteLine($"target {target}: level {level}, {trace.Steps.Count} steps in {trace.Holds} holds, {watch.ElapsedMilliseconds} ms unpaced");
            Assert.InRange(level, 264, 396);
        }
    }

    /// <summary>A crowd bot whose whole head start ran out below a strong captain's band (Crowd world: 6 of 13 new ones for a
    /// captain of about 330, five of them below the band) counts for the captain it was grown for and comes again for one of the
    /// same strength, but not for a much weaker captain; a captain with enough such bots round him needs no further grows.</summary>
    [ClientInstallFact]
    public async Task A_crowd_bot_whose_head_start_ran_out_counts_for_the_captain_it_was_grown_for()
    {
        await using EmbeddedServer server = await StartAsync();
        long until = DateTimeOffset.UtcNow.ToUnixTimeSeconds() / 86400 * 86400;
        const int captain = 396, other = 100, min = 5; // band 317-475; the head start ends near 292 (A_head_start_for_a_strong_captain_lands_in_his_band)
        var r = server.Population!.SpentCrowdSample(captain, other, min, until);
        output.WriteLine($"grown for {captain}: reached {r.Reached}, head start spent {r.Spent}; counts for {captain} {r.CountsForHim}, for {other} {r.CountsForOther}; "
            + $"missing with {min} round him {r.MissingWithAll}, with {min - 1} {r.MissingWithOneFewer}; comes again for {other} {r.ComesForOther}, for {captain} {r.ComesForHim}");
        Assert.True(r.Spent, $"the head start reached {r.Reached} and did not run out: the case is not tested");
        Assert.True(r.Reached < 317, $"it reached {r.Reached}, inside the band anyway: the case is not tested");
        Assert.True(r.CountsForHim, "a bot whose whole head start ran out does not count for the captain it was grown for");
        Assert.False(r.CountsForOther, "it counts for a captain far below its aim");
        Assert.Equal(0, r.MissingWithAll);
        Assert.Equal(1, r.MissingWithOneFewer);
        Assert.False(r.ComesForOther, "it came again from the reserve for a much weaker captain");
        Assert.True(r.ComesForHim, "it did not come again from the reserve for a captain of the same strength");
    }
}
