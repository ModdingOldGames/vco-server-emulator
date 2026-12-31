using System.Diagnostics;
using VoyageCentury.Core.Configuration;
using VoyageCentury.Core.Hosting;
using VoyageCentury.Core.Persistence;
using VoyageCentury.Core.Population;
using Xunit;
using Xunit.Abstractions;

namespace OpenVCO.Integration.Tests;

/// <summary>
/// The bots of a population tick run in slices under the world lock (server speed, 2026-12-29, TickSliceMilliseconds): over
/// many hours of each kind the bots' average results in slices stay within 8 % of those in one hold, no bot is left behind, and
/// the lock is let go between slices.
/// </summary>
[Collection("server")]
public sealed class PopulationSliceTests(ITestOutputHelper output)
{
    private static async Task<EmbeddedServer> StartAsync(int slice, int size)
    {
        string work = TestFolders.New("slice");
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
        settings.Population.Seed = 4242;
        settings.Population.Guilds = false;
        settings.Population.Size = size;
        settings.Population.FullBots = false;
        settings.Population.InitialAgeDaysMax = 0;
        settings.Population.TickMilliseconds = 600_000; // the test drives the ticks
        settings.Population.TickSliceMilliseconds = slice;
        return await EmbeddedServer.StartAsync(settings, default, new EmbeddedServerOptions { ConfigureLogging = false });
    }

    private readonly record struct Result(double Money, double Level, double Articles, double Moved, double AtSea);

    /// <summary>The average without the two highest and the two lowest: one bot's single dear sale moves the plain average of 48 by
    /// several per cent (the joined check of the fourth build: reds on both sides of one hold).</summary>
    private static double Trimmed(IEnumerable<double> values, int each = 2)
    {
        List<double> sorted = values.Order().ToList();
        return sorted.Count > 2 * each + 1 ? sorted.Skip(each).Take(sorted.Count - 2 * each).Average() : sorted.Average();
    }

    /// <summary>The figures also go here when the test is green (the runner shows the output of failed tests only).</summary>
    private static readonly string FiguresFile = Path.Combine(Path.GetTempPath(), "openvco-slice-figures.txt");

    private void Say(string line)
    {
        output.WriteLine(line);
        try { File.AppendAllText(FiguresFile, $"{DateTime.Now:yyyy-MM-dd HH:mm:ss} {line}{Environment.NewLine}"); }
        catch (IOException) { }
    }

    private async Task<Result> HourAsync(int slice)
    {
        await using EmbeddedServer server = await StartAsync(slice, 48);
        BotPopulation population = server.Population!;
        Dictionary<string, int> start;
        Dictionary<string, long> silverBefore;
        lock (server.Context.World.Sync)
        {
            start = population.Bots.ToDictionary(b => b.Name, b => population.Record(b)!.Scene);
            silverBefore = population.Bots.ToDictionary(b => b.Name, b => (long)population.Record(b)!.Money + population.Record(b)!.Bank);
        }
        population.Advance(TimeSpan.FromHours(1), TimeSpan.FromMinutes(1));
        lock (server.Context.World.Sync)
        {
            var rows = population.Bots.Where(b => !b.Ephemeral).Select(b => (Bot: b, Record: population.Record(b)!)).ToList();
            double Silver((PopulationBot Bot, CharacterRecord Record) r) => (double)r.Record.Money + r.Record.Bank;
            // who gained most, and doing what: a red then names its cause
            string top = string.Join("; ", rows.Select(r => (r.Bot, r.Record, Gain: Silver(r) - silverBefore.GetValueOrDefault(r.Bot.Name)))
                .OrderByDescending(r => r.Gain).Take(5)
                .Select(r => $"{r.Bot.Name} +{r.Gain:F0} (now {Silver((r.Bot, r.Record)):F0}, total level {population.Progress.TotalLevel(r.Record)}, {r.Bot.Activity?.Kind.ToString() ?? "idle"})"));
            Say($"slice {slice} ms: silver plain average {rows.Average(Silver):F2}, without the 2 highest and 2 lowest {Trimmed(rows.Select(Silver)):F2}; most gained: {top}");
            var result = new Result(
                rows.Average(Silver),
                rows.Average(r => population.Progress.TotalLevel(r.Record)),
                rows.Average(r => (r.Record.Items?.Values.Sum(i => (double)i.Amount) ?? 0) + (r.Record.Bags?.Values.Sum(bag => bag.Values.Sum(i => (double)i.Amount)) ?? 0)),
                rows.Count(r => start.TryGetValue(r.Bot.Name, out int scene) && scene != r.Record.Scene) / (double)rows.Count,
                rows.Count(r => r.Bot.Activity?.AtSea == true) / (double)rows.Count);
            Say($"slice {slice} ms: {result}");
            return result;
        }
    }

    /// <summary>Hours of each kind for the averages: one hour of 48 bots takes about 1.3 s, and a single hour scatters by 11 to
    /// 14 % in silver by itself (the joined check of the fifth build: 35 repeats, one hold 1,821 with a spread of 199, slices
    /// 1,835 with 263), so one hour against two cannot tell a loss from chance.</summary>
    private const int HoursEach = 40;

    /// <summary>The largest difference the averages may show, as a share of the one-hold average.</summary>
    private const double Limit = 0.08;

    private sealed record Sample(string What, List<double> Hold, List<double> Sliced)
    {
        public double HoldMean => Hold.Average();
        public double SlicedMean => Sliced.Average();
        public static double Spread(List<double> v) { double m = v.Average(); return Math.Sqrt(v.Sum(x => (x - m) * (x - m)) / (v.Count - 1)); }
        /// <summary>Uncertainty of the difference of the two averages (one standard error).</summary>
        public double Uncertainty => Math.Sqrt(Spread(Hold) * Spread(Hold) / Hold.Count + Spread(Sliced) * Spread(Sliced) / Sliced.Count);
    }

    [ClientInstallFact]
    public async Task An_hour_in_slices_gives_the_bots_what_an_hour_in_one_hold_gives()
    {
        // in turns, so that whatever the machine does meanwhile falls on both kinds alike
        var hold = new List<Result>();
        var sliced = new List<Result>();
        for (int i = 0; i < HoursEach; i++)
        {
            hold.Add(await HourAsync(0));
            sliced.Add(await HourAsync(1));
        }
        var failures = new List<string>();
        void Compare(string what, Func<Result, double> value, double floor)
        {
            var s = new Sample(what, hold.Select(value).ToList(), sliced.Select(value).ToList());
            double diff = s.SlicedMean - s.HoldMean, allowed = Math.Max(floor, Math.Abs(s.HoldMean) * Limit), se = s.Uncertainty;
            // a real difference of allowed + 2 uncertainties is found in 98 of 100 runs of this test; no difference turns it red
            // only when chance alone goes past allowed
            double found = allowed + 2 * se;
            double spreadRatio = Sample.Spread(s.Sliced) / Math.Max(1e-9, Sample.Spread(s.Hold));
            Say($"{what}: one hold {s.HoldMean:F2} (spread {Sample.Spread(s.Hold):F2}), slices {s.SlicedMean:F2} (spread {Sample.Spread(s.Sliced):F2}, " +
                $"{spreadRatio:F2} times), {HoursEach} hours each; difference {diff:+0.00;-0.00} +- {se:F2}, allowed {allowed:F2}; " +
                $"a difference of {found:F2} ({found / Math.Max(1e-9, Math.Abs(s.HoldMean)):P0}) or more is surely found");
            if (Math.Abs(diff) > allowed) failures.Add($"{what}: slices {s.SlicedMean:F2}, one hold {s.HoldMean:F2} (+- {se:F2}, allowed {allowed:F2})");
        }
        Compare("silver", r => r.Money, 50);
        Compare("levels", r => r.Level, 0.5);
        Compare("goods", r => r.Articles, 2);
        Compare("left their scene", r => r.Moved, 0.08);
        Compare("at sea", r => r.AtSea, 0.08);
        Assert.True(failures.Count == 0, string.Join("; ", failures));
    }

    [ClientInstallFact]
    public async Task No_bot_is_left_behind_and_the_lock_is_free_between_slices()
    {
        await using EmbeddedServer server = await StartAsync(1, 96);
        BotPopulation population = server.Population!;
        double most = 0;
        using var done = new CancellationTokenSource();
        Task advance = Task.Run(() =>
        {
            try { population.Advance(TimeSpan.FromHours(2), TimeSpan.FromMinutes(30)); }
            finally { done.Cancel(); }
        });
        while (!done.IsCancellationRequested)
        {
            long start = Stopwatch.GetTimestamp();
            lock (server.Context.World.Sync) { }
            most = Math.Max(most, Stopwatch.GetElapsedTime(start).TotalMilliseconds);
            await Task.Delay(2);
        }
        await advance;
        long now = population.Now;
        lock (server.Context.World.Sync)
        {
            List<PopulationBot> behind = population.Bots.Where(b => b.Tier == BotTier.Abstract && b.Clock < now - 60).ToList();
            output.WriteLine($"longest wait for the world lock during the ticks {most:F0} ms; {behind.Count} of {population.Bots.Count} bots behind");
            Assert.Empty(behind);
        }
        Assert.True(most < 250, $"the world lock was held {most:F0} ms in one piece");
    }
}
