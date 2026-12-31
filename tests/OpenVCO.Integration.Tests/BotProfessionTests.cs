using VoyageCentury.Core.Configuration;
using VoyageCentury.Core.Data;
using VoyageCentury.Core.Hosting;
using VoyageCentury.Core.Persistence;
using VoyageCentury.Core.Population;
using Xunit;
using Xunit.Abstractions;

namespace OpenVCO.Integration.Tests;

/// <summary>New bots carry weapons that mostly fit their profession, and do not level faster for it (docs/bots.md "Weapons
/// and professions").</summary>
public sealed class BotProfessionTests
{
    private readonly ITestOutputHelper _output;
    public BotProfessionTests(ITestOutputHelper output) => _output = output;

    private static readonly string[] Personas = ["grinder", "trader", "gatherer", "adventurer", "socialite", "crafter", "pirate"];
    private static VocationRules Rules => GameRules.Load(EmulatorSettings.Load(TestEnvironment.RepositoryRoot, Path.Combine(TestEnvironment.RepositoryRoot, "config", "emulator.json"))).Vocation;

    private static bool Fits(PopulationBot bot, VocationRules rules) => BotProfession.FitsWeapon(bot, rules);

    [Fact]
    public void Nine_in_ten_weapons_fit_and_every_persona_keeps_its_main_profession()
    {
        VocationRules rules = Rules;
        var seeds = new Random(7);
        var all = new List<PopulationBot>();
        foreach (string persona in Personas)
        {
            Assert.Equal(100, BotProfession.Mix(persona).Sum(m => m.Percent));
            var bots = Enumerable.Range(0, 2000).Select(_ => new PopulationBot { Persona = persona, Seed = seeds.Next() }).ToList();
            foreach (PopulationBot bot in bots) BotProfession.Draw(bot, rules);
            foreach ((int profession, int percent) in BotProfession.Mix(persona))
                Assert.InRange(bots.Count(b => b.Profession == profession) / 20.0, percent - 4, percent + 4);
            Assert.InRange(bots.Count(b => Fits(b, rules)) / 20.0, BotProfession.FittingPercent - 4, BotProfession.FittingPercent + 7); // a bot with two weapons has two that may fit
            all.AddRange(bots);
            _output.WriteLine($"{persona}: {string.Join(", ", bots.GroupBy(b => b.Weapon).OrderBy(g => g.Key).Select(g => $"{g.Key} {g.Count() / 20} %"))}");
        }
        // pirates mostly falchion or axe, a few with a gun, none with a sword
        var pirates = all.Where(b => b.Persona == "pirate").ToList();
        Assert.InRange(pirates.Count(b => b.Weapon == "SKILL_SHOT") / 20.0, 4, 10);
        Assert.InRange(pirates.Count(b => b.Weapon == "SKILL_SWORD") / 20.0, 1, 6);
        // the same seed draws the same again
        var again = new PopulationBot { Persona = all[0].Persona, Seed = all[0].Seed };
        BotProfession.Draw(again, rules);
        Assert.Equal((all[0].Profession, all[0].Weapon), (again.Profession, again.Weapon));
    }

    /// <summary>Over the whole population (its shares of personas) about a third shoot, and Treasure Hunters and Armed
    /// Businessmen are about a quarter (owner decision 2026-12-24).</summary>
    [Fact]
    public void About_a_third_of_new_bots_carry_a_gun()
    {
        VocationRules rules = Rules;
        var seeds = new Random(13);
        double guns = 0, pairs = 0, gunProfessions = 0;
        foreach ((string persona, double share) in new PopulationSettings().PersonaMix)
        {
            var bots = Enumerable.Range(0, 4000).Select(_ => new PopulationBot { Persona = persona, Seed = seeds.Next() }).ToList();
            foreach (PopulationBot bot in bots) BotProfession.Draw(bot, rules);
            guns += share * bots.Count(b => b.Weapon == "SKILL_SHOT") / bots.Count;
            pairs += share * bots.Count(b => b.Pair) / bots.Count; // a pistol beside a blade, once both skills are at 40
            gunProfessions += share * bots.Count(b => b.Profession is BotProfession.Hunter or BotProfession.Businessman) / bots.Count;
        }
        _output.WriteLine($"guns {guns:P1}, pistol beside a blade {pairs:P1}, Treasure Hunters and Armed Businessmen {gunProfessions:P1}");
        // a third shoots (owner 2026-12-24); a few of those take a blade with a pistol instead (owner 2026-12-26)
        Assert.InRange(guns, 0.27, 0.36);
        Assert.InRange(pairs, 0.10, 0.20);
        Assert.InRange(gunProfessions, 0.23, 0.28);
    }

    [Fact]
    public void A_bot_from_before_keeps_its_weapon()
    {
        for (int seed = 0; seed < 64; seed += 8)
            Assert.Equal(BotProfession.Weapons[seed / 8 % 4], ActivitySimulator.PlannedWeapon(new PopulationBot { Persona = "grinder", Seed = seed }));
        Assert.Equal("SKILL_SHOT", ActivitySimulator.PlannedWeapon(new PopulationBot { Persona = "pirate", Seed = 8 }));
    }

    [Fact]
    public void A_bots_profession_experience_is_paid_as_before_and_a_players_is_untouched()
    {
        VocationRules rules = Rules;
        var seeds = new Random(11);
        foreach (string persona in Personas)
            for (int i = 0; i < 200; i++)
            {
                var bot = new PopulationBot { Persona = persona, Seed = seeds.Next() };
                BotProfession.Draw(bot, rules);
                var record = new CharacterRecord { WorkRoute = bot.Profession };
                BotProfession.KeepPace(bot, record);
                string held = persona is "trader" or "gatherer" or "crafter" ? "SKILL_SWORD" : BotProfession.FormerWeapon(bot);
                Assert.Equal(rules.KillShare(1000, held, BotProfession.Former(persona)),
                    rules.KillShare(1000, record.PaidWeapon(bot.Weapon), record.PaidRoute));
                Assert.Equal(300, rules.KillShare(1000, record.PaidWeapon("SKILL_HAND"), record.PaidRoute));
                Assert.Equal(0, new CharacterRecord { PaceRoute = 5 }.PaidRoute); // no profession yet: no extra
            }
        var player = new CharacterRecord { WorkRoute = BotProfession.Pirate };
        Assert.Equal((BotProfession.Pirate, "SKILL_AXE"), (player.PaidRoute, player.PaidWeapon("SKILL_AXE")));
        Assert.Equal(450, rules.KillShare(1000, player.PaidWeapon("SKILL_AXE"), player.PaidRoute));
    }

    /// <summary>Pairs of measurements for the averages, each pair with a seed of its own; a pair takes about 75 s. One pair cannot
    /// tell a gain from chance: ten runs of today's rules (2026-12-30, seed 4242) gave +3.4 to +13.3 %, average +6.9 %, spread
    /// 3.2, and two of the ten went over the limit. The average of six has an uncertainty of about 1.3: it goes over the limit
    /// by chance in about 1 of 100 runs, and a real gain of about 13 % is found in 98 of 100.</summary>
    private const int Pairs = 6;

    /// <summary>The largest gain the averages may show.</summary>
    private const double Limit = 0.10;

    /// <summary>The same bots (same names, personas and seeds) with the weapons of before and with the new ones, over the
    /// same simulated days; the averages of several pairs count. VCO_BOT_WEAPON_DAYS / VCO_BOT_WEAPON_BOTS / VCO_BOT_WEAPON_SEED /
    /// VCO_BOT_WEAPON_PAIRS (at least 4): a longer measurement.</summary>
    [ClientInstallFact]
    public async Task New_bots_level_no_faster_than_before()
    {
        int Number(string name, int fallback) => int.TryParse(Environment.GetEnvironmentVariable(name), out int n) ? n : fallback;
        int days = Number("VCO_BOT_WEAPON_DAYS", 6), size = Number("VCO_BOT_WEAPON_BOTS", 120), seed = Number("VCO_BOT_WEAPON_SEED", 4242);
        int pairs = Math.Max(4, Number("VCO_BOT_WEAPON_PAIRS", Pairs));
        List<Row> before = [], after = [];
        List<double> levelGains = [], totalGains = []; // per pair, as a share of before
        for (int i = 0; i < pairs; i++)
        {
            List<Row> old = await MeasureAsync(false, size, days, seed + i), now = await MeasureAsync(true, size, days, seed + i);
            before.AddRange(old);
            after.AddRange(now);
            levelGains.Add(now.Average(r => r.Vocation) / old.Average(r => r.Vocation) - 1);
            totalGains.Add(now.Average(r => (double)r.Total) / old.Average(r => (double)r.Total) - 1);
            _output.WriteLine($"PAIR seed {seed + i}: profession level {old.Average(r => r.Vocation):F2} -> {now.Average(r => r.Vocation):F2} ({levelGains[^1] * 100:+0.0;-0.0} %), total skill level {old.Average(r => r.Total):F2} -> {now.Average(r => r.Total):F2} ({totalGains[^1] * 100:+0.0;-0.0} %)");
        }
        foreach (string persona in Personas)
        {
            var b = before.Where(r => r.Persona == persona).ToList();
            var a = after.Where(r => r.Persona == persona).ToList();
            if (b.Count > 0) _output.WriteLine($"{persona,-10} {b.Count / pairs,3} bots: profession level {b.Average(r => r.Vocation):F1} -> {a.Average(r => r.Vocation):F1}, total skill level {b.Average(r => r.Total):F1} -> {a.Average(r => r.Total):F1}, kills {b.Average(r => r.Kills):F0} -> {a.Average(r => r.Kills):F0}, knocked out {b.Average(r => r.Deaths):F1} -> {a.Average(r => r.Deaths):F1}");
        }
        // the total is a sum over all skills: which ones it grows by, and how many skills a bot has
        foreach (string persona in Personas.Append("all"))
        {
            var b = before.Where(r => persona == "all" || r.Persona == persona).ToList();
            var a = after.Where(r => persona == "all" || r.Persona == persona).ToList();
            if (b.Count == 0) continue;
            double Of(List<Row> rows, string key) => rows.Average(r => (double)r.Skills.GetValueOrDefault(key));
            var parts = b.Concat(a).SelectMany(r => r.Skills.Keys).Distinct().Select(key => (Key: key, Old: Of(b, key), New: Of(a, key))).OrderByDescending(p => Math.Abs(p.New - p.Old)).ToList();
            _output.WriteLine($"{persona} by skill: {b.Average(r => r.Skills.Count(s => s.Value > 0)):F1} -> {a.Average(r => r.Skills.Count(s => s.Value > 0)):F1} skills a bot; " +
                string.Join(", ", parts.Select(p => $"{p.Key.Replace("SKILL_", "")} {p.Old:F1} -> {p.New:F1} ({p.New - p.Old:+0.0;-0.0;0})")));
        }
        string[] sellers = ["trader", "gatherer", "crafter"];
        foreach (string persona in sellers)
        {
            string Market(List<Row> rows)
            {
                var own = rows.Where(r => r.Persona == persona).ToList();
                return own.Count == 0 ? "-" : $"gathered {own.Average(r => r.Gathered):F0}, crafted {own.Average(r => r.Crafted):F0}, lots {own.Average(r => r.Lots):F1}, trade profit {own.Average(r => r.Profit):F0}, silver {own.Average(r => r.Silver):F0}";
            }
            _output.WriteLine($"{persona} a bot: {Market(before)} -> {Market(after)}");
        }
        double levelBefore = before.Average(r => r.Vocation), levelAfter = after.Average(r => r.Vocation);
        double totalBefore = before.Average(r => r.Total), totalAfter = after.Average(r => r.Total);
        _output.WriteLine($"all {size} over {days} days, {pairs} pairs: profession level {levelBefore:F2} -> {levelAfter:F2}, total skill level {totalBefore:F1} -> {totalAfter:F1}; weapons " +
            string.Join(", ", after.GroupBy(r => r.Weapon).OrderBy(g => g.Key).Select(g => $"{g.Key} {g.Count()}")) + " (before " +
            string.Join(", ", before.GroupBy(r => r.Weapon).OrderBy(g => g.Key).Select(g => $"{g.Key} {g.Count()}")) + ")");
        var failures = new List<string>();
        void Compare(string what, double old, double now, List<double> gains)
        {
            double gain = now / old - 1, mean = gains.Average();
            double spread = Math.Sqrt(gains.Sum(g => (g - mean) * (g - mean)) / (gains.Count - 1)), uncertainty = spread / Math.Sqrt(gains.Count);
            // a real gain of the limit + 2 uncertainties is found in 98 of 100 runs of this test
            string line = $"{what}: average {old:F2} -> {now:F2}, {gain * 100:+0.0;-0.0} % +- {uncertainty * 100:F1} (spread {spread * 100:F1} over {gains.Count} pairs), allowed +{Limit * 100:F0} %";
            _output.WriteLine($"{line}; a real gain of {(Limit + 2 * uncertainty) * 100:F0} % or more is surely found");
            if (gain > Limit) failures.Add(line);
        }
        Compare("profession level", levelBefore, levelAfter, levelGains);
        Compare("total skill level", totalBefore, totalAfter, totalGains);
        Assert.True(failures.Count == 0, string.Join("; ", failures));
        Assert.True(after.Count(r => r.Holds) >= after.Count * 9 / 10, "new bots hold the weapon they drew");
        Assert.True(after.Count(r => r.Fits) > before.Count(r => r.Fits), "the new weapons fit more often");
    }

    private sealed record Row(string Persona, double Vocation, int Total, int Kills, int Deaths, string Weapon, bool Fits, bool Holds, int Gathered, int Crafted, int Lots, long Profit, long Silver, Dictionary<string, int> Skills);

    private static async Task<List<Row>> MeasureAsync(bool professionWeapons, int size, int days, int seed)
    {
        string work = TestFolders.New("botweapons");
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
        p.Enabled = true;
        p.MinBotsAroundPlayer = 0;
        p.Seed = seed;
        p.Guilds = false;
        p.Size = size;
        p.FullBots = false;
        p.InitialAgeDaysMax = 0;
        p.TickMilliseconds = 60_000;
        p.ProfessionWeapons = professionWeapons;
        await using EmbeddedServer server = await EmbeddedServer.StartAsync(settings, default, new EmbeddedServerOptions { ConfigureLogging = false });
        BotPopulation population = server.Population!;
        if (int.TryParse(Environment.GetEnvironmentVariable("VCO_BOT_PAIR_LEVEL"), out int pairs)) server.Context.Data.Rules.Combat.OffHandBotSkillLevel = pairs;
        population.Advance(TimeSpan.FromDays(days), TimeSpan.FromMinutes(10));
        VocationRules rules = server.Context.Data.Rules.Vocation;
        lock (server.Context.World.Sync)
            return population.Bots.Select(bot =>
            {
                CharacterRecord record = population.Record(bot)!;
                (int level, long into, long next) = rules.Progress(record.VocationExp);
                string weapon = population.Progress.FightSkill(record);
                return new Row(bot.Persona, level + (next > 0 ? into / (double)next : 0), population.Progress.TotalLevel(record), bot.Kills, bot.Deaths,
                    weapon, record.WorkRoute > 0 && rules.FavouredSkills[record.WorkRoute].Contains(weapon), weapon == bot.Weapon, bot.Gathered, bot.Crafted, bot.LotsListed, bot.TradeProfit, bot.SilverEarned,
                    population.Progress.SkillKeys(record).Distinct().ToDictionary(key => key, key => population.Progress.SkillLevel(record, key)));
            }).ToList();
    }
}
