using VoyageCentury.Core.Configuration;
using VoyageCentury.Core.Data;
using VoyageCentury.Core.Hosting;
using VoyageCentury.Core.Persistence;
using VoyageCentury.Core.Population;
using Xunit;
using Xunit.Abstractions;

namespace OpenVCO.Integration.Tests;

/// <summary>Bots and pack animals (ActivitySimulator.PackAnimals): who buys one, the packs, loading in the field and unloading in town.</summary>
[Collection("server")]
public sealed class PackAnimalBotTests(ITestOutputHelper output)
{
    private static async Task<EmbeddedServer> StartAsync(Action<PopulationSettings> configure)
    {
        string work = TestFolders.New("packbots"), root = TestEnvironment.RepositoryRoot;
        Directory.CreateDirectory(work);
        EmulatorSettings settings = EmulatorSettings.Load(root, Path.Combine(root, "config", "emulator.json"));
        settings.ClientPath = TestEnvironment.ClientPath!;
        settings.ListPort = settings.GamePort = 0;
        settings.Bots.Enabled = false;
        settings.PlayerBots.Count = 0;
        settings.SeaCombat.Encounters = false;
        settings.AccountsFile = Path.Combine(work, "accounts.json");
        settings.GuildsFile = Path.Combine(work, "guilds.json");
        settings.LegacyCharactersFile = Path.Combine(work, "none.json");
        settings.Logging.File = Path.Combine(work, "emulator.log");
        settings.Population.Enabled = true;
        settings.Population.MinBotsAroundPlayer = settings.Population.MaxFullBots = 0;
        settings.Population.InitialAgeDaysMax = 0;
        settings.Population.TickMilliseconds = 600_000;
        settings.Population.Seed = 7373;
        settings.Population.Guilds = false;
        configure(settings.Population);
        return await EmbeddedServer.StartAsync(settings, default, new EmbeddedServerOptions { ConfigureLogging = false, StartBots = false });
    }

    [Client070InstallFact]
    public async Task A_rich_gatherer_buys_an_animal_dresses_it_and_carries_with_it()
    {
        await using EmbeddedServer server = await StartAsync(p => p.Size = 4);
        BotPopulation population = server.Population!;
        lock (server.Context.World.Sync)
        {
            PackAnimalCatalog book = PackAnimalCatalog.For(server.Context.Settings);
            PopulationBot bot = population.Bots[0];
            CharacterRecord record = population.Record(bot)!;
            bot.Persona = "gatherer";
            while (!ActivitySimulator.WantsPackAnimal(bot)) bot.Seed++;
            long now = population.Now;
            void Run(int hours)
            {
                for (int i = 0; i < hours; i++)
                {
                    bot.Online = true;
                    bot.SessionEnd = bot.NextPresenceCheck = now + 48 * 3600;
                    bot.Hp = 1;
                    population.Simulator.Run(bot, record, now += 3600, new Random(i));
                }
            }
            bot.Clock = now;
            record.Money = 10_000;
            population.Progress.SetSkillLevel(record, "SKILL_MINING", 40);
            Run(5);
            Assert.Null(record.PackTrain);
            record.Money = 2_000_000;
            Run(300);
            foreach (string line in bot.History.TakeLast(20)) output.WriteLine(line);
            PackTrain train = record.PackTrain!;
            Assert.NotNull(train);
            Assert.Equal("mule", train.Active); // the horse asks for a skill of 60
            Assert.Equal(["donkey", "mule"], train.Owned);
            Assert.Equal(3, train.Worn.Count);
            Assert.True(train.Goods.Count <= book.Slots(train));
            Assert.True(PackAnimalCatalog.Load(train) <= book.LoadMax(train));
            Assert.All(train.Goods.Values, item => Assert.Null(book.Refusal(item, atSea: false)));
        }
    }

    [Client070InstallFact]
    public async Task Without_the_setting_no_bot_buys_one()
    {
        await using EmbeddedServer server = await StartAsync(p => { p.Size = 20; p.PackAnimals = false; });
        BotPopulation population = server.Population!;
        lock (server.Context.World.Sync) foreach (PopulationBot bot in population.Bots) if (population.Record(bot) is { } r) r.Money = 5_000_000;
        population.Advance(TimeSpan.FromDays(3));
        lock (server.Context.World.Sync) Assert.All(population.Bots, bot => Assert.Null(population.Record(bot)?.PackTrain));
    }
}
