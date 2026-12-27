using OpenVCO.Bots.Personas;
using VoyageCentury.Core.Configuration;
using VoyageCentury.Core.Data;
using VoyageCentury.Core.Hosting;
using VoyageCentury.Core.Persistence;
using VoyageCentury.Core.Population;
using VoyageCentury.Core.Sessions;
using Xunit;
using Xunit.Abstractions;

namespace OpenVCO.Integration.Tests;

/// <summary>What bots train, spend profession points on and sail by their profession (docs/bots.md "Weapons and professions").</summary>
[Collection("server")]
public sealed class BotPlanTests
{
    private readonly ServerFixture _fixture;
    private readonly ITestOutputHelper _output;

    public BotPlanTests(ServerFixture fixture, ITestOutputHelper output) => (_fixture, _output) = (fixture, output);

    private GameData Data => _fixture.Server!.Context.Data;

    private List<PopulationBot> Crowd(int size)
    {
        var random = new Random(17);
        var bots = new List<PopulationBot>();
        foreach ((string persona, double share) in new PopulationSettings().PersonaMix)
            for (int i = 0; i < size * share; i++)
            {
                var bot = new PopulationBot { Persona = persona, Seed = random.Next() };
                BotProfession.Draw(bot, Data.Rules.Vocation);
                bots.Add(bot);
            }
        return bots;
    }

    [Client070InstallFact]
    public void About_a_fifth_go_their_own_way_and_always_the_same()
    {
        VocationRules rules = Data.Rules.Vocation;
        List<PopulationBot> bots = Crowd(20000);
        double Share(Func<PopulationBot, bool> match) => bots.Count(match) * 100.0 / bots.Count;
        bool Weapon(PopulationBot b) => !BotProfession.FitsWeapon(b, rules);
        bool Work(PopulationBot b) => b.Persona == "trader" && b.Profession != BotProfession.Businessman;
        bool Ship(PopulationBot b) => b.Persona != "trader" && BotProfession.ShipClass(b, rules) is var kind && b.Profession switch
        {
            BotProfession.Officer => kind != ShipClasses.Battle,
            BotProfession.Businessman => kind != ShipClasses.Merchant,
            BotProfession.Pirate => kind == ShipClasses.Merchant,
            _ => kind != ShipClasses.Adventure,
        };
        int Ways(PopulationBot b) => (Weapon(b) ? 1 : 0) + (Work(b) ? 1 : 0) + (Ship(b) ? 1 : 0);
        foreach (int profession in Enumerable.Range(1, 5))
            _output.WriteLine($"{ClientSession.WorkRoutes[profession]}: {Share(b => b.Profession == profession):F1} %");
        foreach (int kind in Enumerable.Range(0, 3)) _output.WriteLine($"{ShipClasses.Name(kind)} ships {Share(b => BotProfession.ShipClass(b, rules) == kind):F1} %");
        _output.WriteLine($"weapon {Share(Weapon):F1} %, work {Share(Work):F1} %, ship {Share(Ship):F1} %, any {Share(b => Ways(b) > 0):F1} %, several {Share(b => Ways(b) > 1):F1} %, " +
            $"late {Share(b => BotProfession.RouteFrom(b) == BotProfession.LateRouteLevel):F1} %, never {Share(b => BotProfession.RouteFrom(b) == int.MaxValue):F1} %, guns {Share(b => b.Weapon == "SKILL_SHOT"):F1} %");
        Assert.InRange(Share(b => Ways(b) > 0), 15, 25);
        Assert.InRange(Share(b => Ways(b) > 1), 0.8, 4);
        Assert.InRange(Share(b => BotProfession.RouteFrom(b) == BotProfession.LateRouteLevel), 4, 6);
        Assert.InRange(Share(b => BotProfession.RouteFrom(b) == int.MaxValue), 1.4, 2.6);
        PopulationBot one = bots[5];
        Assert.Equal((BotProfession.ShipClass(one, rules), BotProfession.RouteFrom(one)), (BotProfession.ShipClass(one, rules), BotProfession.RouteFrom(one)));
    }

    /// <summary>Every special skill of a plan is in the profession's own tree, and all levels a plan names can be reached.</summary>
    [Client070InstallFact]
    public void Points_go_to_the_professions_own_tree_and_never_beyond_what_a_player_has()
    {
        var own = new Dictionary<int, HashSet<string>>();
        string tips = File.ReadAllText(Path.Combine(TestEnvironment.RepositoryRoot, "data", "game", "generated", "catalog-tooltips.json"));
        foreach (int profession in Enumerable.Range(1, 5))
        {
            ProfessionRule rule = Data.Research070.Profession(profession)!;
            foreach (string weapon in BotProfession.Weapons)
            {
                foreach (string pool in new[] { "Land", "Sea" })
                    foreach ((string key, int level) in BotPlan.Points(profession, pool, weapon, _ => 100))
                    {
                        Assert.Contains($"\"{key}{profession}\"", tips);
                        WorkStunt stunt = WorkStuntCatalog.Find(key)!;
                        Assert.Equal(pool, stunt.Pool);
                    }
                var record = new CharacterRecord { WorkRoute = profession };
                foreach (int level in new[] { 5, 20, 45, 80, 120 })
                {
                    BotPlan.Spend(record, rule, level, weapon, _ => 100);
                    foreach (string pool in ClientSession.WorkPools)
                    {
                        int spent = record.UniqueSkills.Where(e => WorkStuntCatalog.Find(e.Key)!.Pool == pool).Sum(e => e.Level);
                        Assert.InRange(spent, 0, rule.Points(pool, level));
                        if (level == 45) Assert.True(spent >= rule.Points(pool, level) - 1, $"{profession} {pool} {weapon}: {spent} of {rule.Points(pool, level)}");
                    }
                }
                Assert.All(record.UniqueSkills, e => Assert.InRange(e.Level, 1, WorkStuntCatalog.Node(profession, e.Key)!.MaxLevel));
                Assert.All(record.UniqueSkills, e => Assert.All(WorkStuntCatalog.Node(profession, e.Key)!.Requires,
                    need => Assert.True(record.UniqueSkills.Any(o => o.Key == need.Key && o.Level >= need.Level), $"{e.Key} without {need.Key}")));
            }
            Assert.Empty(BotPlan.Spend(new CharacterRecord(), rule, 120, "SKILL_SWORD", _ => 100));
        }
    }

    [Client070InstallFact]
    public void A_bot_from_before_changes_its_weapon_only_while_it_is_a_beginner_with_it()
    {
        VocationRules rules = Data.Rules.Vocation;
        var young = new PopulationBot { Persona = "adventurer", Seed = 4 };
        var record = new CharacterRecord { WorkRoute = BotProfession.Hunter };
        BotProfession.Adopt(young, record, "SKILL_AXE", 29, rules);
        Assert.Equal(("SKILL_SHOT", BotProfession.Hunter), (young.Weapon, young.Profession));
        Assert.Equal((BotProfession.Hunter, "SKILL_AXE"), (record.PaceRoute, record.PaceWeapon));
        var old = new PopulationBot { Persona = "adventurer", Seed = 4 };
        BotProfession.Adopt(old, new CharacterRecord { WorkRoute = BotProfession.Hunter }, "SKILL_AXE", 30, rules);
        Assert.Equal("SKILL_AXE", old.Weapon);
        Assert.Equal(BotProfession.RouteLevel, BotProfession.RouteFrom(old));
    }

    /// <summary>A world of bots after some days: what each profession learned, spent and sails, and what the markets got.
    /// VCO_BOT_PLAN_OLD=1 runs the old plans; VCO_BOT_PLAN_DAYS / _BOTS / _SEED a longer measurement.</summary>
    [Client070InstallFact]
    public async Task Each_profession_trains_what_it_is_good_at()
    {
        int Number(string name, int fallback) => int.TryParse(Environment.GetEnvironmentVariable(name), out int n) ? n : fallback;
        int days = Number("VCO_BOT_PLAN_DAYS", 6), size = Number("VCO_BOT_PLAN_BOTS", 60), seed = Number("VCO_BOT_PLAN_SEED", 77);
        string work = TestFolders.New("botplan");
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
        bool old = Environment.GetEnvironmentVariable("VCO_BOT_PLAN_OLD") == "1";
        p.ProfessionWeapons = !old;
        (p.Enabled, p.MinBotsAroundPlayer, p.Seed, p.Size, p.FullBots, p.InitialAgeDaysMax, p.TickMilliseconds) = (true, 0, seed, size, false, 0, 60_000);
        await using EmbeddedServer server = await EmbeddedServer.StartAsync(settings, default, new EmbeddedServerOptions { ConfigureLogging = false });
        BotPopulation population = server.Population!;
        population.Advance(TimeSpan.FromDays(days), TimeSpan.FromMinutes(10));
        lock (server.Context.World.Sync)
        {
            VocationRules rules = server.Context.Data.Rules.Vocation;
            foreach (PopulationBot bot in old ? [] : population.Bots)
            {
                CharacterRecord record = population.Record(bot)!;
                if (record.WorkRoute == 0) { Assert.DoesNotContain(record.UniqueSkills, e => e.Key.StartsWith("WORK_")); continue; }
                ProfessionRule rule = server.Context.Data.Research070.Profession(record.WorkRoute)!;
                foreach (string pool in ClientSession.WorkPools)
                    Assert.True(record.UniqueSkills.Where(e => WorkStuntCatalog.Find(e.Key) is { } s && s.Pool == pool).Sum(e => e.Level) <= rule.Points(pool, population.Progress.VocationLevel(record)), bot.Name);
                Assert.Equal(bot.Profession, record.WorkRoute);
            }
            if (!old) Assert.Contains(population.Bots, b => population.Record(b)!.UniqueSkills.Any(e => e.Key.StartsWith("WORK_")));
            // every class of ship is got on with: what a profession's captains sail, and what the next rebuild waits for
            ShipCatalogData yard = ShipCatalog.Load(server.Context.Settings);
            int Tier(PopulationBot b) => population.Record(b)!.Fleet is { Count: > 0 } fleet && yard.Find(fleet[population.Record(b)!.ActiveShip].Model) is { } ship ? ship.Tier : 0;
            foreach (var group in population.Bots.GroupBy(b => (b.Profession, Kind: population.Simulator.ShipClass(b))).OrderBy(g => g.Key))
                _output.WriteLine($"ships: {ClientSession.WorkRoutes[group.Key.Profession]}, {ShipClasses.Name(group.Key.Kind)}: {group.Count()} bots, level {group.Average(Tier):F2}, highest {group.Max(Tier)}, rebuilt {group.Sum(b => b.ShipsRebuilt)}; {population.Simulator.ShipOutlook(group.MaxBy(Tier)!, population.Record(group.MaxBy(Tier)!)!)}");
            foreach (var group in population.Bots.GroupBy(b => b.Profession).OrderBy(g => g.Key))
                _output.WriteLine($"{ClientSession.WorkRoutes[group.Key]}: {group.Count()} bots, points spent {group.Average(b => population.Record(b)!.UniqueSkills.Where(e => e.Key.StartsWith("WORK_")).Sum(e => e.Level)):F1}, " +
                    $"sea battle {group.Average(b => population.Progress.SkillLevel(population.Record(b)!, "SKILL_SEABATTLE")):F1}, voyage {group.Average(b => population.Progress.SkillLevel(population.Record(b)!, "SKILL_NAVIGATE")):F1}, medicine {group.Average(b => population.Progress.SkillLevel(population.Record(b)!, "SKILL_LEECHCRAFT")):F1}");
        }
    }
}
