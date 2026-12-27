using System.Reflection;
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

/// <summary>Bots with a pistol beside their sword or falchion (docs/bots.md "Two weapons"): who means to, how they train the
/// second skill, that they buy and hold the pistol by the players' rules, and that they fight by the same numbers.</summary>
[Collection("server")]
public sealed class BotPairTests(ITestOutputHelper output)
{
    private const string Sword = "SKILL_SWORD", Shot = "SKILL_SHOT";

    private static async Task<EmbeddedServer> StartAsync()
    {
        string work = TestFolders.New("botpair");
        Directory.CreateDirectory(work);
        string root = TestEnvironment.RepositoryRoot;
        EmulatorSettings settings = EmulatorSettings.Load(root, Path.Combine(root, "config", "emulator.json"));
        settings.ClientPath = TestEnvironment.ClientPath!;
        (settings.ListPort, settings.GamePort) = (0, 0);
        settings.Bots.Enabled = false;
        settings.PlayerBots.Count = 0;
        settings.SeaCombat.Encounters = false;
        settings.AccountsFile = Path.Combine(work, "accounts.json");
        settings.GuildsFile = Path.Combine(work, "guilds.json");
        settings.LegacyCharactersFile = Path.Combine(work, "none.json");
        settings.Logging.File = Path.Combine(work, "emulator.log");
        PopulationSettings p = settings.Population;
        (p.Enabled, p.MinBotsAroundPlayer, p.Seed, p.Size, p.FullBots, p.InitialAgeDaysMax, p.TickMilliseconds, p.Guilds) = (true, 0, 5151, 3, false, 0, 600_000, false);
        return await EmbeddedServer.StartAsync(settings, default, new EmbeddedServerOptions { ConfigureLogging = false });
    }

    private static (PopulationBot Bot, CharacterRecord Record) Fighter(EmbeddedServer server, int sword, int shot)
    {
        BotPopulation population = server.Population!;
        PopulationBot bot = population.Bots[0];
        CharacterRecord record = population.Record(bot)!;
        (bot.Persona, bot.Weapon, bot.Profession, bot.Pair, bot.Planned, bot.Training) = ("grinder", Sword, BotProfession.Officer, true, true, false);
        record.Money = 2_000_000;
        record.Items = [];
        record.Warehouse = [];
        record.WorkRoute = 0;
        foreach (string other in BotProfession.Weapons) population.Progress.SetSkillLevel(record, other, other == Sword ? sword : other == Shot ? shot : 0);
        foreach (string known in new[] { Sword, Shot }) if (population.Progress.SkillLevel(record, known) > 30) record.AdvancedSkills.Add(known);
        return (bot, record);
    }

    private static void Errand(EmbeddedServer server, PopulationBot bot)
    {
        BotPopulation population = server.Population!;
        lock (server.Context.World.Sync)
        {
            TradePort at = population.World.PortNamed("Genoa")!;
            long now = population.Now;
            (bot.Online, bot.SessionEnd, bot.NextPresenceCheck, bot.Clock, bot.Hp) = (true, now + 6 * 3600, now + 6 * 3600, now, 1);
            bot.Activity = new PopulationActivity { Kind = ActivitySimulator.Errand, Scene = at.Scene, X = at.X, Z = at.Z, ToX = at.X, ToZ = at.Z, Start = now, End = now + 60 };
        }
        population.Advance(TimeSpan.FromMinutes(2), TimeSpan.FromMinutes(1));
    }

    private static Dictionary<int, ItemStack> Worn(CharacterRecord record) => record.Bags![ViewId.Equipped];

    [Client070InstallFact]
    public async Task Pirates_and_hunters_mean_to_hold_two_weapons_most_often()
    {
        await using EmbeddedServer server = await StartAsync();
        VocationRules rules = server.Context.Data.Rules.Vocation;
        var random = new Random(5);
        var bots = new List<PopulationBot>();
        foreach ((string persona, double share) in new PopulationSettings().PersonaMix)
            for (int i = 0; i < 20000 * share; i++)
            {
                var bot = new PopulationBot { Persona = persona, Seed = random.Next() };
                BotProfession.Draw(bot, rules);
                bots.Add(bot);
            }
        foreach (var group in bots.GroupBy(b => b.Profession).OrderBy(g => g.Key))
        {
            double share = group.Count(b => b.Pair) * 100.0 / group.Count();
            output.WriteLine($"{ClientSession.WorkRoutes[group.Key]}: {share:F1} %");
            Assert.InRange(share, BotProfession.PairPercent(group.Key) - 2.5, BotProfession.PairPercent(group.Key) + 2.5);
        }
        output.WriteLine($"all: {bots.Count(b => b.Pair) * 100.0 / bots.Count:F1} %");
        Assert.All(bots.Where(b => b.Pair), b => Assert.Contains(b.Weapon, new[] { Sword, "SKILL_FALCHION" }));
        Assert.True(BotProfession.PairPercent(BotProfession.Pirate) > 2 * BotProfession.PairPercent(BotProfession.Officer));
    }

    [Client070InstallFact]
    public async Task A_bot_ready_for_it_buys_a_pistol_for_the_off_hand_and_fights_about_as_well()
    {
        await using EmbeddedServer server = await StartAsync();
        (PopulationBot bot, CharacterRecord record) = Fighter(server, 45, 45);
        for (int i = 0; i < 3; i++) Errand(server, bot);
        RecordProgress progress = server.Population!.Progress;
        ItemStack? pistol = ClientSession.OffHandOf(Worn(record));
        output.WriteLine($"{server.Context.Data.NameOf(progress.WornWeapon(record) ?? "")} and {server.Context.Data.NameOf(pistol?.Name ?? "")}; " + string.Join(" | ", bot.History));
        Assert.NotNull(pistol);
        Assert.Equal(Sword, progress.FightSkill(record));
        Assert.Contains(record.UniqueSkills, e => e.Key == "US_SHOT3");
        Assert.Contains(record.UniqueSkills, e => e.Key == "US_SWORD1");

        MethodInfo fight = typeof(ActivitySimulator).GetMethod("Fight", BindingFlags.Instance | BindingFlags.NonPublic)!;
        MonsterDefinition prey = server.Context.Data.Monsters.Values.Where(m => m.Level is >= 38 and <= 45 && m.KillExp > 0).OrderBy(m => m.Id).First();
        double Seconds() => (((double KillSeconds, double DamagePerKill))fight.Invoke(server.Population.Simulator, [record, prey])!).KillSeconds - ActivitySimulator.KillOverheadSeconds;
        double both = Seconds();
        Worn(record).Remove(ViewId.OffHandSlot);
        double alone = Seconds();
        output.WriteLine($"{prey.Name}: {both:F1} s with both, {alone:F1} s with the blade alone");
        Assert.InRange(alone / both, 0.8, 1.02);
    }

    [Client070InstallFact]
    public async Task A_bot_short_of_the_second_skill_trains_it_with_a_gun_and_keeps_its_blade()
    {
        await using EmbeddedServer server = await StartAsync();
        (PopulationBot bot, CharacterRecord record) = Fighter(server, 42, 20);
        RecordProgress progress = server.Population!.Progress;
        // it buys its blade first: a bot with empty hands would have none to put away
        bot.Pair = false;
        Errand(server, bot);
        Assert.Equal(Sword, progress.FightSkill(record));
        bot.Pair = true;
        int gun = 0, blade = 0;
        for (int i = 0; i < 16; i++)
        {
            Errand(server, bot);
            Assert.Null(ClientSession.OffHandOf(Worn(record)));
            Assert.Equal(bot.Training ? Shot : Sword, progress.FightSkill(record));
            Assert.NotNull(progress.WornWeapon(record));
            if (!bot.Training) { blade++; continue; }
            gun++;
            Assert.Contains(record.Warehouse.Values, s => ItemCatalog.Text(s.Name, "NeedSkill") == Sword);
        }
        output.WriteLine($"{gun} times with a gun, {blade} with the blade; " + string.Join(" | ", bot.History));
        Assert.True(gun > 2 && blade > 1);
        progress.SetSkillLevel(record, Shot, 40);
        Errand(server, bot);
        Assert.False(bot.Training);
        Assert.NotNull(ClientSession.OffHandOf(Worn(record)));
    }
}
