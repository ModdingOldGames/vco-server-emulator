using System.Reflection;
using VoyageCentury.Core.Configuration;
using VoyageCentury.Core.Data;
using VoyageCentury.Core.Hosting;
using VoyageCentury.Core.Persistence;
using VoyageCentury.Core.Population;
using VoyageCentury.Core.Sessions;
using OpenVCO.Protocol;
using Xunit;
using Xunit.Abstractions;

namespace OpenVCO.Integration.Tests;

/// <summary>Measurements, no checks (VCO_BOT_PAIR_COUNT=1): how many bots of level 40 and more really hold two weapons and what keeps the others from
/// it, and whether a bot that means to hold two ever ends up weaker than its twin that does not (docs/backlog.md).</summary>
[Collection("server")]
public sealed class BotPairCountTests(ITestOutputHelper output)
{
    private const string Sword = "SKILL_SWORD", Shot = "SKILL_SHOT", Falchion = "SKILL_FALCHION";
    private static readonly bool Wanted = Environment.GetEnvironmentVariable("VCO_BOT_PAIR_COUNT") == "1";
    private const BindingFlags Inner = BindingFlags.Instance | BindingFlags.NonPublic;

    private static async Task<EmbeddedServer> StartAsync(int size, int age)
    {
        string work = TestFolders.New("botpaircount");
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
        (p.Enabled, p.MinBotsAroundPlayer, p.Seed, p.Size, p.FullBots, p.InitialAgeDaysMax, p.TickMilliseconds, p.Guilds) = (true, 0, 5151, size, false, age, 600_000, false);
        return await EmbeddedServer.StartAsync(settings, default, new EmbeddedServerOptions { ConfigureLogging = false });
    }

    private static Dictionary<int, ItemStack>? Worn(CharacterRecord record) => record.Bags?.GetValueOrDefault(ViewId.Equipped);

    private string Name(EmbeddedServer server, string? item) => item == null ? "nothing" : server.Context.Data.NameOf(item);

    /// <summary>Health with the gear's over what it loses to kill the eight usual monsters nearest to its level.</summary>
    private static double Strength(EmbeddedServer server, CharacterRecord record, int level)
    {
        MethodInfo fight = typeof(ActivitySimulator).GetMethod("Fight", Inner)!, health = typeof(ActivitySimulator).GetMethod("MaxHp", Inner | BindingFlags.Static | BindingFlags.Public, [typeof(CharacterRecord)])!;
        var prey = server.Context.Data.Monsters.Values.Where(m => m.KillExp > 0 && m.Hp > 0 && m.Attack > 0 && m.Boss.Length == 0 && m.SummonedBy.Length == 0 && m.OnlyCopy == 0)
            .OrderBy(m => Math.Abs(m.Level - level)).ThenBy(m => m.Id).Take(8).ToList();
        ActivitySimulator simulator = server.Population!.Simulator;
        double hp = Convert.ToDouble(health.Invoke(health.IsStatic ? null : simulator, [record])) + (Worn(record)?.Values.Sum(w => ItemCatalog.Number(w.Name, "AddMaxHP") + (w.Bonus?.GetValueOrDefault("AddMaxHP") ?? 0)) ?? 0);
        return hp / Math.Max(1, prey.Sum(m => (((double, double))fight.Invoke(simulator, [record, m])!).Item2));
    }

    private void Print(EmbeddedServer server, string head, IReadOnlyList<PopulationBot> bots)
    {
        BotPopulation population = server.Population!;
        RecordProgress progress = population.Progress;
        MethodInfo goal = typeof(ActivitySimulator).GetMethod("SecondSkillGoal", Inner)!;
        var rows = bots.Select(bot =>
        {
            CharacterRecord record = population.Record(bot)!;
            int main = bot.Weapon.Length > 0 ? progress.SkillLevel(record, bot.Weapon) : 0, second = bot.Second.Length > 0 ? progress.SkillLevel(record, bot.Second) : 0;
            string off = Worn(record) is { } worn && ClientSession.OffHandOf(worn) is { } held ? held.Name : "";
            string why = !bot.Pair ? "" : off.Length > 0 ? "holds two" : bot.Second.Length == 0 ? "second kind not chosen yet" : second == 0 ? "second skill never learned"
                : second < (int)goal.Invoke(population.Simulator, [bot.Second])! ? "second skill short of its goal" : bot.Training ? "still training" : "both skills there, no second weapon";
            return (bot, record, Main: main, Second: second, Off: off, Why: why);
        }).ToList();
        foreach ((int from, int to) in new[] { (0, 39), (40, 59), (60, 79), (80, 99), (100, 999) })
        {
            var band = rows.Where(r => r.Main >= from && r.Main <= to).ToList();
            output.WriteLine($"{head}, main weapon {from}-{to}: {band.Count} bots, {band.Count(r => r.bot.Pair)} mean to hold two, {band.Count(r => r.Off.Length > 0)} do; "
                + string.Join(", ", band.Where(r => r.bot.Pair).GroupBy(r => r.Why).Select(g => $"{g.Key} {g.Count()}")));
        }
        foreach (var r in rows.Where(r => r.bot.Pair && r.Main >= 40).OrderBy(r => r.Main))
            output.WriteLine($"  {r.bot.Persona} {r.bot.Weapon} {r.Main} + {r.bot.Second} {r.Second}, silver {r.record.Money}: {Name(server, progress.WornWeapon(r.record))} + {(r.Off.Length > 0 ? Name(server, r.Off) : "nothing")}; {r.Why}");
    }

    [ClientInstallFact]
    public async Task Bots_set_to_40_60_80_and_100_that_mean_to_hold_two()
    {
        if (!Wanted) return;
        await using EmbeddedServer server = await StartAsync(100, 0);
        BotPopulation population = server.Population!;
        population.Advance(TimeSpan.FromHours(1), TimeSpan.FromMinutes(10));
        List<PopulationBot> chosen;
        lock (server.Context.World.Sync)
        {
            chosen = population.Bots.Where(b => b.Weapon is Sword or Falchion or Shot).ToList();
            for (int i = 0; i < chosen.Count; i++)
            {
                CharacterRecord record = population.Record(chosen[i])!;
                int level = 40 + 20 * (i % 4);
                (chosen[i].Pair, record.Money) = (true, 100 * level * level);
                record.AdvancedSkills.Add(chosen[i].Weapon);
                population.Progress.SetSkillLevel(record, chosen[i].Weapon, level);
            }
        }
        foreach (int days in new[] { 3, 7 })
        {
            population.Advance(TimeSpan.FromDays(days), TimeSpan.FromMinutes(10));
            lock (server.Context.World.Sync) Print(server, $"set, {(days == 3 ? 3 : 10)} days later", chosen);
        }
    }

    [ClientInstallFact]
    public async Task Bots_that_grew_up_over_up_to_240_days()
    {
        if (!Wanted) return;
        await using EmbeddedServer server = await StartAsync(70, 240);
        server.Population!.Advance(TimeSpan.FromHours(6), TimeSpan.FromMinutes(10));
        lock (server.Context.World.Sync) Print(server, "grown", server.Population.Bots.ToList());
    }

    /// <summary>The same bot three times over: without the wish for two weapons, with it, and without it again (what the third differs from the first by
    /// has nothing to do with a pair). Below 40 the rule allows no pair at all.</summary>
    [ClientInstallFact]
    public async Task A_bot_that_means_to_hold_two_beside_its_twin()
    {
        if (!Wanted) return;
        await using EmbeddedServer server = await StartAsync(3, 0);
        BotPopulation population = server.Population!;
        foreach (int money in new[] { 2_000_000, 30_000 })
            foreach (string second in new[] { Sword, Falchion, Shot })
                foreach (int level in new[] { 12, 20, 32, 40, 60, 80, 100 })
                {
                    (double Strength, string Text) After(bool pair)
                    {
                        PopulationBot bot = population.Bots[0];
                        CharacterRecord record = population.Record(bot)!;
                        (bot.Persona, bot.Weapon, bot.Profession, bot.Pair, bot.Planned, bot.Training, bot.Second) = ("grinder", Sword, BotProfession.Officer, pair, true, false, second);
                        (record.Money, record.Items, record.Warehouse, record.WorkRoute, record.Bags) = (money, [], [], 0, null);
                        bot.History.Clear();
                        record.UniqueSkills.Clear();
                        foreach (string other in BotProfession.Weapons) population.Progress.SetSkillLevel(record, other, other == Sword || other == second ? level : 0);
                        foreach (string known in new[] { Sword, Shot, Falchion }) if (population.Progress.SkillLevel(record, known) > 30) record.AdvancedSkills.Add(known);
                        for (int i = 0; i < 4; i++)
                        {
                            lock (server.Context.World.Sync)
                            {
                                TradePort at = population.World.PortNamed("Genoa")!;
                                long now = population.Now;
                                (bot.Online, bot.SessionEnd, bot.NextPresenceCheck, bot.Clock, bot.Hp) = (true, now + 6 * 3600, now + 6 * 3600, now, 1);
                                bot.Activity = new PopulationActivity { Kind = ActivitySimulator.Errand, Scene = at.Scene, X = at.X, Z = at.Z, ToX = at.X, ToZ = at.Z, Start = now, End = now + 60 };
                            }
                            population.Advance(TimeSpan.FromMinutes(2), TimeSpan.FromMinutes(1));
                        }
                        lock (server.Context.World.Sync)
                            return (Strength(server, record, level), $"silver {record.Money}, route {record.WorkRoute}, wears {string.Join(", ", (Worn(record) ?? []).OrderBy(w => w.Key).Select(w => Name(server, w.Value.Name)))}; {string.Join(" | ", bot.History)}");
                    }
                    var one = After(false);
                    var two = After(true);
                    var again = After(false);
                    output.WriteLine($"{level} {Sword} and {second}, {money} silver: {100 * two.Strength / one.Strength:F0} % of the twin, the twin again {100 * again.Strength / one.Strength:F0} %");
                    if (two.Strength < .97 * one.Strength || again.Strength < .97 * one.Strength || two.Strength < .97 * again.Strength)
                        output.WriteLine($"   one:   {one.Text}\n   two:   {two.Text}\n   again: {again.Text}");
                }
    }
}
