using OpenVCO.Bots;
using OpenVCO.Bots.Behaviours;
using OpenVCO.Bots.Knowledge;
using OpenVCO.Bots.Personas;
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
/// Bots and pets (docs/bots.md "Pets", docs/pets.md): a playing bot buys the capture food at the Pet Merchant, walks to the
/// Red Fox place of the Athens suburb, tames one under the players' rules, calls it with the whistle and keeps it fed; the
/// abstract tier tames and grows pets cheaply so a promoted bot has a sensible one.
/// </summary>
[Collection("server")]
public sealed class BotPetTests
{
    private readonly ITestOutputHelper _output;

    public BotPetTests(ITestOutputHelper output) => _output = output;

    private void Say(string line)
    {
        try { _output.WriteLine(line); } catch (InvalidOperationException) { }
    }

    private static async Task<EmbeddedServer> StartAsync(Action<PopulationSettings> configure, bool population = true)
    {
        string work = TestFolders.New("pursuit");
        Directory.CreateDirectory(work);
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
        settings.Population.Enabled = population;
        settings.Population.FullBots = false;
        settings.Population.MinBotsAroundPlayer = 0;
        settings.Population.InitialAgeDaysMax = 0;
        settings.Population.TickMilliseconds = 600_000;
        settings.Population.Seed = 7373;
        settings.Population.Guilds = false;
        configure(settings.Population);
        return await EmbeddedServer.StartAsync(settings, default, new EmbeddedServerOptions { ConfigureLogging = false });
    }

    private static T Locked<T>(EmbeddedServer server, Func<T> read)
    {
        lock (server.Context.World.Sync) return read();
    }

    /// <summary>Bot 0 as a fresh character of this persona with these skills and silver, online, doing <paramref name="activity"/> now.</summary>

    private static readonly Lazy<WorldAtlas> LazyAtlas = new(() => WorldAtlas.Load(Path.Combine(TestEnvironment.RepositoryRoot, "data", "game"),
        OpenVCO.Formats.ClientVersion.GeneratedFolderName(OpenVCO.Formats.ClientVersion.Detect(TestEnvironment.ClientPath))));

    private static Persona Only(Persona persona, string name, params string[] keep)
    {
        foreach (string key in persona.Weights.Keys.ToList())
            if (!keep.Contains(key) && key is not ("Defend" or "Rest")) persona.Weights[key] = 0;
        foreach (string pursuit in new[] { "Treasure", "Appraise", "Fish", "Loiter", "Browse", "Unload" })
            if (!keep.Contains(pursuit)) persona.Weights[pursuit] = 0;
        foreach (string pursuit in keep) persona.Weights[pursuit] = Math.Max(1, persona.Weight(pursuit));
        return persona.Clone(name);
    }

    private BotRunner Runner(EmbeddedServer server, string prefix, Persona persona)
    {
        server.Settings.Bots.CharacterNames[BotRunner.AccountName(prefix, 1)] = persona.CharacterName;
        var runner = new BotRunner(new BotRunnerOptions
        {
            ListPort = server.ListPort, AccountPrefix = prefix, Seed = 5, ClientPath = TestEnvironment.ClientPath, Atlas = LazyAtlas.Value,
        }, _ => PersonaBrain.Create(persona));
        runner.Log += line => Say($"{GameClock.Now:HH:mm:ss.f} {line}");
        return runner;
    }

    private static async Task<bool> WaitAsync(Func<bool> condition, TimeSpan timeout)
    {
        DateTime deadline = GameClock.UtcNow + timeout;
        while (GameClock.UtcNow < deadline)
        {
            if (condition()) return true;
            await GameClock.Delay(250);
        }
        return condition();
    }

    private static async Task StopAsync(CancellationTokenSource stop, Task running)
    {
        stop.Cancel();
        try { await running; } catch (OperationCanceledException) { }
    }

    private static ClientSession? Session(EmbeddedServer server, string name)
    {
        lock (server.Context.World.Sync) return server.Context.World.FindPlayer(name);
    }


    [Client070InstallFact]
    public void The_atlas_knows_the_pet_merchants_and_tame_places()
    {
        WorldAtlas atlas = LazyAtlas.Value;
        Assert.Equal(18, atlas.TameSpots.Count);
        AtlasTameSpot fox = atlas.TameSpots.Single(s => s.Name == "Red Fox");
        Assert.Equal(1024999, fox.Scene);
        Assert.Contains(atlas.Npcs, n => n.Scene == 1024001 && n.Sells(fox.Bait));
        Assert.Equal("manual", atlas.PetGoods["Pet_SB0010"].Kind);
        Assert.True(BotPets.Interest(PersonaCatalog.Adventurer()) > 0);
    }

    [Client070InstallFact]
    public async Task An_abstract_bot_tames_a_pet_and_it_grows_while_the_bot_plays()
    {
        await using EmbeddedServer server = await StartAsync(p => p.Size = 2);
        BotPopulation population = server.Population!;
        PopulationBot bot;
        CharacterRecord record;
        string petId;
        lock (server.Context.World.Sync)
        {
            bot = population.Bots[0];
            record = population.Record(bot)!;
            bot.Persona = "adventurer";
            record.Money = 2_000_000;
            record.Items?.Clear();
            long now = population.Now;
            bot.Online = true;
            bot.SessionEnd = now + 48 * 3600;
            bot.NextPresenceCheck = now + 48 * 3600;
            bot.Clock = now;
            // Keep the first tame roll independent of the wall clock and
            // random spending on other activities. Then simulate normal play.
            bot.Activity = new PopulationActivity { Kind = ActivitySimulator.Idle, Scene = 1024001, Start = now, End = now + 3600 };
            population.Simulator.Run(bot, record, now + 1800, new Random(14));
            var pet = Assert.Single(record.Items!.Values, s => s.Pet != null).Pet!;
            petId = pet.Id;
            Assert.Equal(30, pet.MinutesOut);
        }
        population.Advance(TimeSpan.FromHours(30), TimeSpan.FromMinutes(30));
        var pets = Locked(server, () => record.Items!.Values.Where(s => s.Pet != null).Select(s => (s.Name, s.Pet!.Kind, s.Pet.Level, s.Pet.Fealty, s.Pet.Gorge)).ToList());
        foreach (string line in Locked(server, () => bot.History.ToList())) Say(line);
        foreach (var pet in pets) Say($"{pet.Name} {pet.Kind} level {pet.Level} fealty {pet.Fealty} gorge {pet.Gorge}");
        Assert.NotEmpty(pets);
        Assert.True(Locked(server, () => record.Items!.Values.Any(i => i.Pet?.Id == petId)), "a bot keeps its pet when unloading");
        Assert.True(pets.Count <= 2, "an adventurer keeps at most two pets");
        PetCatalog book = PetCatalog.For(server.Context.Settings);
        Assert.All(pets, p => Assert.Equal(book.ByKey[p.Kind].Whistle, p.Name));
        Assert.True(pets[0].Level > 1, "the pet out with the bot gains a level");
        Assert.True(pets[0].Gorge >= book.Rules.FullFrom, "a bot with silver keeps its pet fed");
    }

    [Client070InstallFact]
    public async Task A_playing_bot_buys_food_tames_a_red_fox_and_calls_it_with_the_whistle()
    {
        await using EmbeddedServer server = await StartAsync(_ => { }, population: false);
        Persona persona = Only(PersonaCatalog.Adventurer(), "Tamer", "Pet");
        BotRunner runner = Runner(server, "ovbotpet", persona);
        using var stop = GameWait.Timeout(TimeSpan.FromSeconds(560));
        Task running = runner.RunAsync(1, stop.Token);
        // the bot's game minutes (walks, voyages, work) on a game clock four times faster
        using IDisposable faster = GameClock.Faster(4);
        Assert.True(await WaitAsync(() => Session(server, "Tamer") is { InWorld: true }, TimeSpan.FromSeconds(40)), "the bot did not log in");
        lock (server.Context.World.Sync) Session(server, "Tamer")!.SetMoney(20000);
        bool tamed = await WaitAsync(() => Locked(server, () => Session(server, "Tamer")?.PetWhistles().Any() == true), TimeSpan.FromSeconds(420));
        Say(Locked(server, () => string.Join(", ", Session(server, "Tamer")!.Items.Values.Select(s => s.Name + " x" + s.Amount))));
        Assert.True(tamed, "the bot tamed no pet");
        bool called = await WaitAsync(() => Locked(server, () => Session(server, "Tamer")?.ActivePet != null), TimeSpan.FromSeconds(40));
        string kind = Locked(server, () => Session(server, "Tamer")?.PetWhistles().FirstOrDefault().Whistle?.Pet?.Kind ?? "");
        bool fed = await WaitAsync(() => Locked(server, () => Session(server, "Tamer")?.ActivePet is { AutoFeedBelow: 40 }), TimeSpan.FromSeconds(20));
        await StopAsync(stop, running);
        Assert.True(called, "the bot did not call its pet with the whistle");
        Assert.True(fed, "the bot did not set its pet's auto-recover thresholds");
        Assert.Equal("Red Fox", PetCatalog.For(server.Context.Settings).ByKey[kind].Name);
    }

    [Client070InstallFact]
    public async Task A_bot_keeps_its_pet_in_the_whistle_in_a_port_and_calls_it_in_the_suburb()
    {
        // rc10: a bot's Killer Bee (1520 HP) trotted beside the Athens Port arrival point and read as a wild monster
        await using EmbeddedServer server = await StartAsync(_ => { }, population: false);
        Persona persona = Only(PersonaCatalog.Adventurer(), "Keeper");
        BotRunner runner = Runner(server, "ovbotkeep", persona);
        using var stop = GameWait.Timeout(TimeSpan.FromSeconds(120));
        Task running = runner.RunAsync(1, stop.Token);
        Assert.True(await WaitAsync(() => Session(server, "Keeper") is { InWorld: true }, TimeSpan.FromSeconds(40)), "the bot did not log in");
        const int athensPort = 1024002, athensSuburb = 1024999;
        lock (server.Context.World.Sync)
        {
            ClientSession keeper = Session(server, "Keeper")!;
            if (keeper.Scene != athensPort) keeper.EnterScene(athensPort);
            Assert.Equal("dock", TownLife.PlaceOf(server.Context, athensPort, atSea: false));
            PetRecord pet = keeper.GivePet("Killer Bee", 30)!;
            Assert.True(keeper.SummonPet(pet));
        }
        bool recalled = await WaitAsync(() => Locked(server, () => Session(server, "Keeper")?.ActivePet == null), TimeSpan.FromSeconds(20));
        lock (server.Context.World.Sync) Session(server, "Keeper")!.EnterScene(athensSuburb);
        bool called = await WaitAsync(() => Locked(server, () => Session(server, "Keeper") is { Scene: athensSuburb, ActivePet: not null }), TimeSpan.FromSeconds(30));
        await StopAsync(stop, running);
        Assert.True(recalled, "the bot kept its pet out in Athens Port");
        Assert.True(called, "the bot did not call its pet in Athens Suburb");
    }
}
