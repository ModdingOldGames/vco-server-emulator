using OpenVCO.Client;
using OpenVCO.Protocol;
using VoyageCentury.Core.Configuration;
using VoyageCentury.Core.Data;
using VoyageCentury.Core.Hosting;
using VoyageCentury.Core.Persistence;
using VoyageCentury.Core.Population;
using VoyageCentury.Core.Sessions;
using Xunit;
using Xunit.Abstractions;

namespace OpenVCO.Integration.Tests;

/// <summary>
/// The population simulator trades by the session's rules (TradeRules; simulator task B.1/B.4, 2026-12-23): two days of
/// simulated traders, and every purchase they made replayed at a real session given the same Purchasing (US_TRADE) level:
/// the trader would have sold every one of them (no "Purchasing Skill Level insufficient"), and no run took more units than
/// its hold's free load carries by the goods' weight.
/// </summary>
public sealed class TradeReplayTests
{
    private readonly ITestOutputHelper _output;

    public TradeReplayTests(ITestOutputHelper output) => _output = output;

    [Client070InstallFact]
    public async Task Every_simulated_purchase_is_one_the_session_trader_would_sell()
    {
        await using EmbeddedServer server = await StartAsync();
        BotPopulation population = server.Population!;
        var trades = new List<ActivitySimulator.SimulatedTrade>();
        population.Simulator.TradePlanned += t => trades.Add(t);
        lock (server.Context.World.Sync)
            foreach (PopulationBot bot in population.Bots)
            {
                bot.Persona = "trader";
                CharacterRecord record = population.Record(bot)!;
                record.Money = 400_000;
                // a trader who has put Eloquence points into Purchasing: higher goods open, the rest stays refused
                population.Progress.GainExperience(record, "SKILL_SPEECHCRAFT", 3_000_000);
            }
        for (int i = 0; i < 48 * 6; i++)
        {
            lock (server.Context.World.Sync)
                foreach (PopulationBot bot in population.Bots)
                {
                    bot.Online = true;
                    bot.SessionEnd = bot.NextPresenceCheck = population.Now + 6 * 3600;
                }
            population.Advance(TimeSpan.FromMinutes(10), TimeSpan.FromMinutes(1));
        }
        _output.WriteLine($"{trades.Count} simulated purchases, Purchasing {string.Join("/", trades.Select(t => t.Purchasing).Distinct().Order())}, " +
                          $"goods levels {string.Join("/", trades.Select(t => ItemCatalog.Number(t.Goods, "Level", 1)).Distinct().Order())}");
        Assert.True(trades.Count >= 10, "the traders bought too little to judge");
        Assert.Contains(trades, t => ItemCatalog.Number(t.Goods, "Level", 1) > 1);

        using var client = new GameClient(new GameClientOptions { Host = "127.0.0.1", ListPort = server.ListPort, Account = "tradereplay", Password = "secret" });
        await client.JoinAsync("tradereplay");
        Assert.True(await client.PumpUntilAsync(() => client.World.Self.MoveCount > 0, TimeSpan.FromSeconds(10)), "not in the world");
        var refused = new List<string>();
        lock (server.Context.World.Sync)
        {
            ClientSession session = server.Context.World.Sessions.First(s => s.Name == "tradereplay");
            foreach (var trade in trades)
            {
                session.Character.UniqueSkills.RemoveAll(e => e.Key == "US_TRADE");
                if (trade.Purchasing > 0) session.Character.UniqueSkills.Add(new UniqueSkillEntry { Key = "US_TRADE", Level = trade.Purchasing });
                if (session.TradeGoodsOffer(trade.Goods) == 0 && !TradeRules.MayPurchase(trade.Goods, session.UniqueSkillLevel("US_TRADE")))
                    refused.Add($"{trade.Captain}: {trade.Units} {trade.Goods} (level {ItemCatalog.Number(trade.Goods, "Level", 1)}) at Purchasing {trade.Purchasing}");
                Assert.True(trade.Units <= TradeRules.UnitsByWeight(trade.Goods, trade.FreeHold, int.MaxValue), $"{trade.Goods}: {trade.Units} units over the hold");
            }
            // the gate is live at the session: goods above the level are refused
            session.Character.UniqueSkills.RemoveAll(e => e.Key == "US_TRADE");
            string? high = trades.Select(t => t.Goods).FirstOrDefault(g => ItemCatalog.Number(g, "Level", 1) > 1);
            if (high != null) Assert.Equal(0, session.TradeGoodsOffer(high));
        }
        Assert.True(refused.Count == 0, "refused: " + string.Join("; ", refused.Take(10)));
    }

    private static async Task<EmbeddedServer> StartAsync()
    {
        string work = TestFolders.New("tradereplay");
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
        settings.Population.FullBots = false;
        settings.Population.MinBotsAroundPlayer = 0;
        settings.Population.InitialAgeDaysMax = 0;
        settings.Population.TickMilliseconds = 600_000;
        settings.Population.Seed = 4242;
        settings.Population.Guilds = false;
        settings.Population.Size = 4;
        return await EmbeddedServer.StartAsync(settings, default, new EmbeddedServerOptions { ConfigureLogging = false });
    }
}
