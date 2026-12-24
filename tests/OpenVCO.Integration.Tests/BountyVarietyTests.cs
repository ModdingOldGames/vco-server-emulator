using OpenVCO.Client;
using OpenVCO.Protocol;
using VoyageCentury.Core.Data;
using VoyageCentury.Core.Persistence;
using VoyageCentury.Core.Sessions;
using Xunit;
using Xunit.Abstractions;

namespace OpenVCO.Integration.Tests;

/// <summary>
/// The land targets of the bounty boards do not repeat themselves (docs/design/bounty-boards.md "Variety"): a captain who reads all
/// boards every day for a week, at every tenth level.
/// </summary>
[Collection("server")]
public sealed class BountyVarietyTests(ServerFixture fixture, ITestOutputHelper output)
{
    [Client070InstallFact]
    public async Task A_week_of_boards_offers_ever_new_land_targets_at_every_level()
    {
        ServerContext context = fixture.Server!.Context;
        BountyDirectory bounties = BountyDirectory.Of(context);
        const string account = "bountyweek";
        using var client = new GameClient(new GameClientOptions { Host = "127.0.0.1", ListPort = fixture.Server!.ListPort, Account = account, Password = "secret", ClientVersion = ProtocolVersion.V070 });
        await client.JoinAsync(account);
        ClientSession? session = null;
        Assert.True(await client.PumpUntilAsync(() =>
        {
            lock (context.World.Sync) session = context.World.Sessions.LastOrDefault(s => s.InWorld && s.Name.Equals(account, StringComparison.OrdinalIgnoreCase));
            return session != null;
        }, TimeSpan.FromSeconds(10)), "not in the world");
        List<int> cities = BountyBoardPlacementTests.Cities(context.Settings).ToList();
        BountyData data = BountyData.For(context.Settings);
        var faults = new List<string>();
        lock (context.World.Sync)
        {
            bounties.SheetSeed = int.TryParse(Environment.GetEnvironmentVariable("OPENVCO_BOUNTY_SEED"), out int seed) ? seed : 1;
            for (int level = 10; level <= 120; level += 10)
            {
                var log = new BountyLog { LandPower = level };
                session!.Character.Bounties = log;
                var week = new List<Bounty>();
                for (int day = 0; day < BountyDirectory.WeekDays; day++)
                {
                    var today = new Dictionary<int, List<Bounty>>();
                    // the round starts somewhere else every day
                    foreach (int city in cities.Skip(day * 4).Concat(cities.Take(day * 4)))
                    {
                        var board = new BountyBoardSheets();
                        foreach (string slot in BountyDirectory.CombatSlots.Where(s => s.StartsWith("land-"))) bounties.Fill(session, log, board, city, slot);
                        string at = $"{bounties.PlaceName(city)} level {level} day {day}";
                        if (board.Sheets.Count != 3 || board.Sheets.Select(b => b.Species).Distinct().Count() != 3) faults.Add($"{at}: {string.Join(", ", board.Sheets.Select(b => b.Species))}");
                        foreach (int other in bounties.NeighboursOf(city / 1000).Where(today.ContainsKey))
                            foreach (string kind in today[other].Select(b => b.Species).Intersect(board.Sheets.Select(b => b.Species))) faults.Add($"{at}: {kind} also hangs next door in {bounties.PlaceName(other * 1000 + 1)}");
                        foreach (Bounty b in board.Sheets)
                        {
                            if (Math.Abs(b.Level - level) > 5) faults.Add($"{at}: {b.Species} level {b.Level}");
                            foreach (Bounty old in week.Where(o => o.City == b.City && o.Species == b.Species && o.Scene == b.Scene)) faults.Add($"{at}: {b.Species} in {bounties.PlaceName(b.Scene)} again");
                        }
                        today[city / 1000] = board.Sheets;
                    }
                    week.AddRange(today.Values.SelectMany(b => b));
                    foreach (BountyPosted posted in log.Posted) posted.Day = DateTime.Parse(posted.Day).AddDays(-1).ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture);
                }
                var perCity = week.GroupBy(b => b.City).ToList();
                List<int> ways = week.Select(b => b.TravelSeconds).Order().ToList();
                int people = week.Count(b => data.NatureOf(b.Species)!.Names != BountyTexts.BeastNames);
                output.WriteLine($"level {level,3}: {week.Select(b => b.Species).Distinct().Count(),2} kinds on {week.Select(b => b.Scene).Distinct().Count(),2} grounds; a city's week "
                    + $"{perCity.Min(c => c.Select(b => b.Species).Distinct().Count())}-{perCity.Max(c => c.Select(b => b.Species).Distinct().Count())} kinds on "
                    + $"{perCity.Min(c => c.Select(b => b.Scene).Distinct().Count())}-{perCity.Max(c => c.Select(b => b.Scene).Distinct().Count())} grounds; people, dead and spirits {100 * people / week.Count} %; "
                    + $"one way median {ways[ways.Count / 2]} s, 90 % {ways[ways.Count * 9 / 10]} s, longest {ways[^1]} s; experience of a sheet median {week.Select(b => b.Experience).Order().ElementAt(week.Count / 2)}");
                foreach (var c in perCity.Where(c => c.Select(b => b.Scene).Distinct().Count() < 3)) faults.Add($"{bounties.PlaceName(c.Key * 1000 + 1)} level {level}: only {c.Select(b => b.Scene).Distinct().Count()} places in a week");
            }
            session!.Character.Bounties = null;
            bounties.SheetSeed = null;
        }
        Assert.True(faults.Count == 0, $"{faults.Count}: " + string.Join("\n", faults.Take(60)));
    }

    /// <summary>Every wanderer is a kind of the wild, and hides on grounds the boards use.</summary>
    [Client070InstallFact]
    public void Wanderers_are_known_kinds_on_known_grounds()
    {
        BountyData data = BountyData.For(fixture.Server!.Context.Settings);
        HashSet<int> grounds = BountyDirectory.Of(fixture.Server!.Context).Grounds.Select(g => g.Scene).ToHashSet();
        Assert.NotEmpty(data.Wanderers);
        Assert.All(data.Wanderers.SelectMany(w => w.Kinds), k => Assert.False(data.NatureOf(k)?.Small ?? true, k));
        Assert.All(data.Wanderers.SelectMany(w => w.Scenes), s => Assert.Contains(s, grounds));
    }
}
