using VoyageCentury.Core.Configuration;
using VoyageCentury.Core.Data;
using VoyageCentury.Core.Hosting;
using VoyageCentury.Core.Persistence;
using VoyageCentury.Core.Population;
using VoyageCentury.Core.Sessions;
using Xunit;
using Xunit.Abstractions;

namespace OpenVCO.Integration.Tests;

/// <summary>What a world of bots brings to the markets and what it does all day, printed by article level: the same seed run on two
/// builds shows what a change to the bots costs the market (docs/bots.md "Weapons and professions"). VCO_BOT_SUPPLY_DAYS /
/// _BOTS / _SEED: a longer measurement.</summary>
public sealed class BotSupplyTests(ITestOutputHelper output)
{
    [Client070InstallFact]
    public async Task Bots_supply_the_market_with_every_kind_of_material()
    {
        int Number(string name, int fallback) => int.TryParse(Environment.GetEnvironmentVariable(name), out int n) ? n : fallback;
        int days = Number("VCO_BOT_SUPPLY_DAYS", 4), size = Number("VCO_BOT_SUPPLY_BOTS", 60), seed = Number("VCO_BOT_SUPPLY_SEED", 77), age = Number("VCO_BOT_SUPPLY_AGE", 21);
        string work = TestFolders.New("botsupply");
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
        PopulationSettings p = settings.Population;
        (p.Enabled, p.MinBotsAroundPlayer, p.Seed, p.Size, p.FullBots, p.InitialAgeDaysMax, p.TickMilliseconds) = (true, 0, seed, size, false, age, 60_000);
        await using EmbeddedServer server = await EmbeddedServer.StartAsync(settings, default, new EmbeddedServerOptions { ConfigureLogging = false });
        BotPopulation population = server.Population!;
        Systems070Directory house = Systems070Directory.Of(server.Context);
        Dictionary<string, (string Skill, int Level)> materials = GameplayData.For(settings).Nodes
            .SelectMany(n => n.Yields.Select(y => (y.Item, n.Skill, y.Level))).GroupBy(y => y.Item).ToDictionary(g => g.Key, g => (g.First().Skill, g.Min(y => y.Level)));
        var seen = new HashSet<long>();
        var lots = new Dictionary<string, (int Lots, long Pieces)>();
        var doing = new Dictionary<string, int>();
        lock (server.Context.World.Sync) foreach (AuctionLot lot in house.Lots) seen.Add(lot.Id);
        int gathered = population.Bots.Sum(b => b.Gathered), crafted = population.Bots.Sum(b => b.Crafted), listed = population.Bots.Sum(b => b.LotsListed);
        var clock = System.Diagnostics.Stopwatch.StartNew();
        for (int half = 0; half < days * 48; half++)
        {
            population.Advance(TimeSpan.FromMinutes(30));
            lock (server.Context.World.Sync)
            {
                foreach (AuctionLot lot in house.Lots.Where(l => seen.Add(l.Id)))
                {
                    string kind = materials.TryGetValue(lot.Item, out var m) ? $"{m.Skill["SKILL_".Length..]} level {m.Level:00}" : RecordProgress.GearClass(lot.Item) != 0 ? "gear" : "other";
                    (int n, long pieces) = lots.GetValueOrDefault(kind);
                    lots[kind] = (n + 1, pieces + lot.Amount);
                }
                foreach (PopulationBot bot in population.Bots.Where(b => b.Online)) doing[bot.Activity?.Kind ?? "-"] = doing.GetValueOrDefault(bot.Activity?.Kind ?? "-") + 1;
            }
        }
        lock (server.Context.World.Sync)
        {
            output.WriteLine($"{size} bots, seed {seed}, {days} days in {clock.Elapsed.TotalSeconds:F0} s: gathered {population.Bots.Sum(b => b.Gathered) - gathered}, crafted {population.Bots.Sum(b => b.Crafted) - crafted}, lots {population.Bots.Sum(b => b.LotsListed) - listed}");
            foreach ((string kind, (int n, long pieces)) in lots.OrderBy(l => l.Key, StringComparer.Ordinal)) output.WriteLine($"LOT {kind}: {n} lots, {pieces} pieces");
            int all = Math.Max(1, doing.Values.Sum());
            foreach ((string kind, int n) in doing.OrderByDescending(d => d.Value)) output.WriteLine($"DO {kind}: {n * 100.0 / all:F1} %");
            CharacterRecord[] records = population.Bots.Select(b => population.Record(b)!).ToArray();
            output.WriteLine($"MEAN profession level {records.Average(r => population.Progress.VocationLevel(r)):F2}, total skill level {records.Average(r => population.Progress.TotalLevel(r)):F1}, silver {records.Average(r => (double)r.Money):F0}, " +
                $"ship attributes fight {records.Average(r => r.Fleet.FirstOrDefault()?.LevelFight ?? 0):F1} load {records.Average(r => r.Fleet.FirstOrDefault()?.LevelLoad ?? 0):F1} move {records.Average(r => r.Fleet.FirstOrDefault()?.LevelMove ?? 0):F1}, " +
                $"bought ships {population.Bots.Sum(b => b.ShipsBought)}, rebuilt {population.Bots.Sum(b => b.ShipsRebuilt)}, deaths {population.Bots.Sum(b => b.Deaths)}, kills {population.Bots.Sum(b => b.Kills)}, trade profit {population.Bots.Sum(b => b.TradeProfit)}");
        }
        Assert.True(lots.Keys.Count(k => k.Contains("level")) >= 3, "materials reach the market");
    }
}
