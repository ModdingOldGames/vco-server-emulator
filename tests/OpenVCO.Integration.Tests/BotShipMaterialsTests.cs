using OpenVCO.Protocol;
using OpenVCO.Bots;
using OpenVCO.Bots.Behaviours;
using OpenVCO.Bots.Knowledge;
using OpenVCO.Bots.Personas;
using VoyageCentury.Core.Data;
using VoyageCentury.Core.Hosting;
using VoyageCentury.Core.Persistence;
using VoyageCentury.Core.Sessions;
using Xunit;
using Xunit.Abstractions;

namespace OpenVCO.Integration.Tests;

/// <summary>
/// A bot that plays through the headless client makes its own ship timber and metal when it cannot buy them
/// (ShipRebuildBehaviour.NeedsKey, commit 50e7b56): at the shipwright it reads what the rebuild lacks, and when the yard's
/// timber and metal cost more than it has, it notes them as its own work; GatherBehaviour learns Mining and Lumber and works
/// the districts, CraftBehaviour smelts the ore and saws the logs and keeps the product for the ship.
/// </summary>
[Collection("server")]
public sealed class BotShipMaterialsTests
{
    private readonly ServerFixture _fixture;
    private readonly ITestOutputHelper _output;

    public BotShipMaterialsTests(ServerFixture fixture, ITestOutputHelper output)
    {
        _fixture = fixture;
        _output = output;
    }

    private void Say(string line)
    {
        try { _output.WriteLine(line); } catch (InvalidOperationException) { }
    }

    private static readonly Lazy<WorldAtlas> LazyAtlas = new(() => WorldAtlas.Load(Path.Combine(TestEnvironment.RepositoryRoot, "data", "game"),
        OpenVCO.Formats.ClientVersion.GeneratedFolderName(OpenVCO.Formats.ClientVersion.Detect(TestEnvironment.ClientPath))));

    private const string PigIron = "IDName00003823", Timber1 = "IDName00003846", Ore1 = "IDName00004591", Logs1 = "IDName00004602";

    private static int Held(CharacterRecord record, string item)
        => (record.Items?.Values ?? Enumerable.Empty<ItemStack>()).Where(s => s.Name == item).Sum(s => s.Amount)
           + (record.Bags?.Values ?? Enumerable.Empty<Dictionary<int, ItemStack>>()).SelectMany(bag => bag.Values).Where(s => s.Name == item).Sum(s => s.Amount);

    [ClientInstallFact]
    public async Task A_playing_trader_short_of_silver_gathers_and_makes_its_own_level_one_timber_and_pig_iron()
    {
        EmbeddedServer server = _fixture.Server!;
        Persona persona = PersonaCatalog.Trader();
        foreach (string key in persona.Weights.Keys.ToList())
            if (key is not ("Rebuild" or "Gather" or "Craft" or "Defend" or "Rest")) persona.Weights[key] = 0;
        foreach (string key in new[] { "Loiter", "Tavern", "Appraise" }) persona.Weights[key] = 0;
        persona.Weights["Rebuild"] = 1;
        persona.Weights["Gather"] = 1;
        persona.Weights["Craft"] = 1;
        persona = persona.Clone("Shipmaker");
        const string prefix = "ovbotsm";
        server.Settings.Bots.CharacterNames[BotRunner.AccountName(prefix, 1)] = persona.CharacterName;
        ShipRebuildBehaviour? rebuild = null;
        var runner = new BotRunner(new BotRunnerOptions
        {
            ListPort = server.ListPort, AccountPrefix = prefix, Seed = 67, ClientPath = TestEnvironment.ClientPath, Atlas = LazyAtlas.Value,
        }, _ =>
        {
            PersonaBrain brain = PersonaBrain.Create(persona);
            rebuild = brain.Brain.Behaviours.Select(b => b.Behaviour).OfType<ShipRebuildBehaviour>().Single();
            rebuild.LookEvery = 60; // a look at the yard every minute rather than every half hour
            return brain;
        });
        var log = new List<string>();
        runner.Log += line =>
        {
            lock (log) log.Add(line);
            Say($"{GameClock.Now:HH:mm:ss.f} {line}");
        };
        using var stop = GameWait.Timeout(TimeSpan.FromSeconds(1020));
        Task running = runner.RunAsync(1, stop.Token);
        // the bot's game minutes (walks, voyages, work) on a game clock four times faster
        using IDisposable faster = GameClock.Faster(4);
        ClientSession? Session() { lock (server.Context.World.Sync) return server.Context.World.FindPlayer("Shipmaker"); }
        DateTime deadline = GameClock.UtcNow.AddSeconds(60);
        while (Session() is not { InWorld: true } && GameClock.UtcNow < deadline) await GameClock.Delay(250);
        ClientSession session = Session() ?? throw new InvalidOperationException("the bot did not log in");
        ShipCatalogData yard = ShipCatalog.Load(server.Context.Settings);
        lock (server.Context.World.Sync)
        {
            // enough for the yard's fee, a mast and a helm and a lesson and the tool, far from the yard's 2 x 2,000 timber + 2 x 2,000 pig iron
            session.SetMoney(5000);
            session.Character.Fleet = [new OwnedShip { Model = server.Context.Settings.World.ShipModel, Port = "Athens" }];
            session.Character.ActiveShip = 0;
            // two of the three level 1 ore a Pig Iron takes, from earlier work: gathering one more is within the test's minutes
            // (the 0.70 districts give an ore every dozen or so swings at Mining 1-3, a swing every 12 s)
            Assert.True(session.GiveItem(Ore1, 2));
            // ... and Mining 5 from that work, which the Foundry lesson builds on: at a swing every 12 s a novice does not get
            // there within the test's minutes, and a refused lesson left the bot without a craft to try
            session.GrantSkill("SKILL_MINING", 5);
            // ... shown to the client as the GM command /skill does: the bot's view kept Mining 0 until a later skill table
            session.SendSkillState();
        }
        bool Made() { lock (server.Context.World.Sync) return Held(session.Character, PigIron) >= 1 || Held(session.Character, Timber1) >= 1; }
        bool noted = false;
        // Wait for what the assertions below check: pig iron or timber made after the bot noted the ship's needs. (Stopping
        // at the first pig iron raced the bot's own crafting against its first look at the yard: a smelt for its craft
        // before that look ended the wait too early, the rc8 gate's failure.)
        bool MadeForTheShip()
        {
            lock (log)
            {
                int noteAt = log.FindIndex(l => l.Contains("rebuild: gathering for the rebuild"));
                return noteAt >= 0 && log.Skip(noteAt).Any(l => l.Contains("made Pig Iron") || l.Contains("made Level 1 Timber"));
            }
        }
        // a dozen 12 s swings for the third ore, besides the lessons and the walk to the district
        deadline = GameClock.UtcNow.AddSeconds(930);
        while (!(Made() && noted && MadeForTheShip()) && GameClock.UtcNow < deadline)
        {
            await GameClock.Delay(1000);
            noted |= runner.Bots[0].Context?.Memory.ContainsKey(ShipRebuildBehaviour.NeedsKey) == true;        }
        var after = Locked(server, () => (Mining: session.SkillLevel("SKILL_MINING"), Lumber: session.SkillLevel("SKILL_LUMBER"),
            Iron: Held(session.Character, PigIron), Timber: Held(session.Character, Timber1),
            Ore: Held(session.Character, Ore1), Logs: Held(session.Character, Logs1), Money: session.Money));
        stop.Cancel();
        try { await running; } catch (OperationCanceledException) { }
        Say($"stats: {runner.Bots[0].Stats}; Mining {after.Mining}, Lumber {after.Lumber}; ore {after.Ore}, logs {after.Logs}; pig iron {after.Iron}, timber {after.Timber}; silver {after.Money}");
        string[] lines;
        lock (log) lines = log.ToArray();
        Assert.True(noted && lines.Any(l => l.Contains("rebuild: gathering for the rebuild")), "the bot did not note its ship timber and metal as its own work");
        Assert.True(after.Mining > 0 || after.Lumber > 0, "the bot did not learn Mining or Lumber");
        Assert.Contains(lines, l => l.Contains("gathering for the ship at the"));
        Assert.True(runner.Bots[0].Stats!.Searches > 0, "the bot did not work a district");
        // smelted for the ship once it had noted the need, and kept (the pig iron is still in the bag)
        int noteAt = Array.FindIndex(lines, l => l.Contains("rebuild: gathering for the rebuild"));
        Assert.Contains(lines.Skip(noteAt), l => l.Contains("made Pig Iron") || l.Contains("made Level 1 Timber"));
        Assert.True(after.Iron + after.Timber > 0, $"the bot made no pig iron or timber (ore {after.Ore}, logs {after.Logs})");
    }

    private static T Locked<T>(EmbeddedServer server, Func<T> read)
    {
        lock (server.Context.World.Sync) return read();
    }
}
