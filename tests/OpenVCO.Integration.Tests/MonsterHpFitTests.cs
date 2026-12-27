using System.Text.Json;
using VoyageCentury.Core.Data;
using Xunit;

namespace OpenVCO.Integration.Tests;

/// <summary>
/// Land monster HP fit and respawn (docs/content-sources.md "Land monster HP fit" and "Gaps 3 import"): documented HP is kept
/// exactly (the 0.70 instance lines; the 2005 17173 open-world table: Gaps3Tests); the open-world land monsters that table does
/// not list take the open-world fit refitted on its 136 points (tools/analysis/land_monster_hp_fit_gaps3.py ->
/// land_monster_hp_fit_gaps3.json -> ContentGen LandHpFit.Land); the 0.70 Hurricane / Mayan population keeps the 2007 captain fit
/// (land_monster_hp_fit.json) x its fitted factors; open-world spawns carry the stopwatch respawn of research gaps3_respawn,
/// else a timer by tier and level band. Reads both generated sets (0.70 and 1.21) and checks
/// the server honours the timer.
/// </summary>
[Collection("server")]
public sealed class MonsterHpFitTests
{
    private readonly ServerFixture _fixture;

    public MonsterHpFitTests(ServerFixture fixture) => _fixture = fixture;

    private sealed record Fit(double Intercept, double AttackExp, double DefenceExp, double BossFactor, double Normal070, double Elite070,
        double Boss070, int AttackMin, int AttackMax, int DefenceMax, double LooRmseLn, double RmseLn);

    private static Fit LoadFit()
    {
        string path = Path.Combine(TestEnvironment.RepositoryRoot, "data", "game", "research", "land_monster_hp_fit.json");
        using JsonDocument document = JsonDocument.Parse(File.ReadAllText(path));
        JsonElement r = document.RootElement;
        JsonElement family = r.GetProperty("Family070"), range = r.GetProperty("FitRange");
        return new Fit(r.GetProperty("Intercept").GetDouble(), r.GetProperty("AttackExp").GetDouble(), r.GetProperty("DefenceExp").GetDouble(),
            r.GetProperty("BossFactor").GetDouble(), family.GetProperty("Normal").GetDouble(), family.GetProperty("Elite").GetDouble(),
            family.GetProperty("Boss").GetDouble(), range.GetProperty("AttackMin").GetInt32(), range.GetProperty("AttackMax").GetInt32(),
            range.GetProperty("DefenceMax").GetInt32(), r.GetProperty("LooRmseLn").GetDouble(), r.GetProperty("RmseLn").GetDouble());
    }

    /// <summary>The fitted base HP, written independently of ContentGen's LandHpFit.</summary>
    private static double Base(Fit fit, int attack, int defence)
    {
        double a = Math.Clamp(attack, 1, fit.AttackMax), d = Math.Clamp(defence, 0, fit.DefenceMax);
        return Math.Max(Math.Exp(fit.Intercept + fit.AttackExp * Math.Log(a) + fit.DefenceExp * Math.Log(d + 1)), 20 + 8 * attack + 4 * defence);
    }

    private static List<JsonElement> Spawns(string folder)
    {
        string path = Path.Combine(TestEnvironment.RepositoryRoot, "data", "game", folder, "monsters.json");
        using JsonDocument document = JsonDocument.Parse(File.ReadAllText(path));
        return document.RootElement.GetProperty("Spawns").EnumerateArray().Select(s => s.Clone()).ToList();
    }

    private static string Text(JsonElement e, string name) => e.TryGetProperty(name, out JsonElement v) && v.ValueKind == JsonValueKind.String ? v.GetString()! : "";

    private static int Int(JsonElement e, string name) => e.GetProperty(name).GetInt32();

    private static int? Respawn(JsonElement e) => e.TryGetProperty("RespawnSeconds", out JsonElement v) ? v.GetInt32() : null;

    private static HashSet<int> InstanceFloors()
    {
        using JsonDocument document = JsonDocument.Parse(File.ReadAllText(Path.Combine(TestEnvironment.RepositoryRoot, "data", "game", "instances.json")));
        // SharedFloors instances (c6f9cf8, INST-01) open a copy only through their portal; their floors stay shared dungeons that respawn.
        return document.RootElement.GetProperty("Instances").EnumerateArray()
            .Where(i => !(i.TryGetProperty("SharedFloors", out JsonElement shared) && shared.ValueKind == JsonValueKind.True))
            .SelectMany(i => i.GetProperty("Floors").EnumerateArray().Select(f => f.GetInt32())).ToHashSet();
    }

    [Fact]
    public void The_fit_is_within_its_reported_error_and_monotone_inside_its_bounds()
    {
        Fit fit = LoadFit();
        Assert.InRange(fit.RmseLn, 0.01, 0.2);
        Assert.InRange(fit.LooRmseLn, fit.RmseLn, 0.25);
        Assert.InRange(fit.BossFactor, 1.5, 4.0);
        Assert.True(fit.Normal070 < fit.Elite070 && fit.Elite070 < fit.Boss070);
        Assert.True(fit.AttackExp > 0 && fit.DefenceExp > 0);
        // Non-decreasing in attack and defence (so in level for a family whose stats grow with the level), also past the bounds.
        for (int a = 1; a < fit.AttackMax + 50; a += 7)
            for (int d = 0; d < fit.DefenceMax + 50; d += 11)
            {
                Assert.True(Base(fit, a + 7, d) >= Base(fit, a, d), $"not monotone in attack at {a}/{d}");
                Assert.True(Base(fit, a, d + 11) >= Base(fit, a, d), $"not monotone in defence at {a}/{d}");
            }
        // Two documented captain lines: Edward Teach (Atk 297 Def 141, 4,683 HP) and the Aden Gulf leader (318/65, 7,920 HP)
        // are within the fit's 27 % max in-sample error of the captain / battlefield intercepts.
        Assert.InRange(Base(fit, 297, 141), 4683 * 0.5, 4683 * 2.0);
        Assert.InRange(Base(fit, 318, 65), 7920 * 0.5, 7920 * 2.0);
    }

    [Theory]
    [InlineData("1601020", "Golden pirate mineworker", 30000)]
    [InlineData("1601020", "Golden pirate supervisor", 60000)]
    [InlineData("1601020", "Taskmaster Rowan", 300000)]
    [InlineData("1601021", "Lizard man Lens", 310000)]
    [InlineData("1602101", "Evil Mage Image", 790000)]
    [InlineData("1602102", "Mayan Clan Leader", 1000000)]
    [InlineData("1601023", "Grave Robber Leader Dante's skeleton", 650000)]
    public void Documented_HP_is_kept_exactly(string scene, string name, int hp)
    {
        List<JsonElement> found = Spawns("generated").Where(s => Int(s, "Scene").ToString() == scene && Text(s, "Name") == name).ToList();
        Assert.NotEmpty(found);
        Assert.All(found, s => Assert.Equal(hp, Int(s, "Hp")));
        Assert.All(found, s => Assert.Contains(hp.ToString(), Text(s, "Source")));
        // Patty's documented warriors (240,000 HP each) stay too.
        List<JsonElement> warriors = Spawns("generated").Where(s => Text(s, "SummonedBy") == "hurricane-3f").ToList();
        Assert.NotEmpty(warriors);
        Assert.All(warriors, s => Assert.Equal(240000, Int(s, "Hp")));
    }

    private sealed record OpenFit(Dictionary<string, double> Terms, double MiniBoss, int LevelMax, double RmseLn, double LooRmseLn, int Points);

    private static OpenFit LoadOpenFit()
    {
        string path = Path.Combine(TestEnvironment.RepositoryRoot, "data", "game", "research", "land_monster_hp_fit_gaps3.json");
        using JsonDocument document = JsonDocument.Parse(File.ReadAllText(path));
        JsonElement r = document.RootElement;
        return new OpenFit(r.GetProperty("Terms").EnumerateObject().ToDictionary(p => p.Name, p => p.Value.GetDouble()), r.GetProperty("MiniBoss").GetDouble(),
            r.GetProperty("LevelMax").GetInt32(), r.GetProperty("RmseLn").GetDouble(), r.GetProperty("LooRmseLn").GetDouble(), r.GetProperty("Points").GetInt32());
    }

    /// <summary>The gaps3 open-world fit, written independently of ContentGen's LandHpFit.OpenWorldLn.</summary>
    private static double OpenHp(OpenFit fit, int level, int attack, int defence, int rank)
    {
        double l = Math.Log(Math.Clamp(level, 0, fit.LevelMax) + 1), sum = 0;
        foreach ((string term, double value) in fit.Terms)
            sum += value * term switch
            {
                "Intercept" => 1, "LnLevel1" => l, "LnLevel1Sq" => l * l, "LnLevel1Cube" => l * l * l,
                "LnAtk" => Math.Log(Math.Max(1, attack)), "LnDef1" => Math.Log(Math.Max(0, defence) + 1), _ => throw new FormatException(term),
            };
        return Math.Exp(sum + rank switch { 2 => fit.MiniBoss, 1 => fit.MiniBoss / 2, _ => 0 });
    }

    [Fact]
    public void The_open_world_fit_of_the_17173_table_is_within_its_reported_error_and_rises_with_the_level()
    {
        OpenFit fit = LoadOpenFit();
        Assert.True(fit.Points >= 130, $"{fit.Points} points");
        Assert.InRange(fit.RmseLn, 0.05, 0.25);
        Assert.InRange(fit.LooRmseLn, fit.RmseLn, 0.25);
        Assert.InRange(Math.Exp(fit.MiniBoss), 3.0, 4.5); // the table's mini-bosses are 3.5-4.5x a normal of their tier
        for (int level = 2; level < fit.LevelMax; level++)
            Assert.True(OpenHp(fit, level + 1, 0, 0, 0) > OpenHp(fit, level, 0, 0, 0), $"not rising at level {level}");
        // Documented points the fit must come near (17173 2005): Lv 15 Wild Wolf 70, Lv 50 Skeleton Swordsman 1,030, Lv 98 Golum 5,555.
        Assert.InRange(OpenHp(fit, 15, 0, 0, 0), 70 * 0.6, 100 * 1.4);
        Assert.InRange(OpenHp(fit, 50, 0, 0, 0), 875 * 0.7, 1065 * 1.3);
        Assert.InRange(OpenHp(fit, 98, 0, 0, 0), 4755 * 0.7, 5555 * 1.3);
    }

    [Theory]
    [InlineData("generated")]
    [InlineData("generated-121")]
    public void Open_world_monsters_the_17173_table_does_not_list_take_the_open_world_fit(string folder)
    {
        OpenFit fit = LoadOpenFit();
        List<JsonElement> fitted = Spawns(folder).Where(s => Text(s, "Source").Contains("HP fit (2005 17173 open-world table", StringComparison.Ordinal)).ToList();
        Assert.True(fitted.Count >= 15, $"{folder}: only {fitted.Count} fitted spawns");
        foreach (JsonElement s in fitted)
        {
            string source = Text(s, "Source");
            int rank = source.Contains(") boss [estimate]", StringComparison.Ordinal) ? 2 : source.Contains(") elite [estimate]", StringComparison.Ordinal) ? 1 : 0;
            double expected = OpenHp(fit, Int(s, "Level"), Int(s, "Attack"), Int(s, "Defence"), rank);
            Assert.True(Math.Abs(Int(s, "Hp") - expected) <= 1, $"{folder} {Text(s, "Name")}: HP {Int(s, "Hp")}, fit {expected:0}");
        }
        // The research monsters the 2005 table lacks (StrategyWiki only): the Guardian Elf Tiger takes the fit of its level.
        JsonElement tiger = fitted.First(s => Text(s, "Name") == "Guardian Elf Tiger");
        Assert.Equal((int)Math.Round(OpenHp(fit, 98, 0, 0, Text(tiger, "Source").Contains(") boss [estimate]", StringComparison.Ordinal) ? 2 : 0)), Int(tiger, "Hp"));
    }

    [Fact]
    public void The_070_population_takes_its_family_factors_and_rises_with_the_level()
    {
        Fit fit = LoadFit();
        List<JsonElement> population = Spawns("generated").Where(s => Text(s, "Source").Contains("factor of the documented Hurricane/Mayan lines", StringComparison.Ordinal)
                                                                       && !Text(s, "Source").Contains("(was ", StringComparison.Ordinal) && Text(s, "SummonedBy").Length == 0
                                                                       && !Text(s, "Source").Contains("; HP " + Int(s, "Hp") + " research", StringComparison.Ordinal)
                                                                       && !Text(s, "Source").Contains("->" + Int(s, "Hp") + ": research", StringComparison.Ordinal)).ToList();
        Assert.True(population.Count > 150, $"only {population.Count} fitted 0.70 population spawns");
        foreach (JsonElement s in population)
        {
            string source = Text(s, "Source");
            double factor = source.Contains("(0.70 boss", StringComparison.Ordinal) ? fit.Boss070 : source.Contains("(0.70 elite", StringComparison.Ordinal) ? fit.Elite070 : fit.Normal070;
            double expected = Base(fit, Int(s, "Attack"), Int(s, "Defence")) * factor;
            Assert.True(Math.Abs(Int(s, "Hp") - expected) <= 1, $"{Text(s, "Name")}: HP {Int(s, "Hp")}, fit {expected:0}");
        }
        // Within a rank the Stats070 family grows with the level, and so does its fitted HP.
        foreach (string rank in new[] { "(0.70 normal", "(0.70 elite" })
        {
            var byLevel = population.Where(s => Text(s, "Source").Contains(rank, StringComparison.Ordinal)).GroupBy(s => Int(s, "Level")).OrderBy(g => g.Key)
                .Select(g => (Level: g.Key, Min: g.Min(s => Int(s, "Hp")), Max: g.Max(s => Int(s, "Hp")))).ToList();
            Assert.True(byLevel.Count > 3, rank);
            for (int i = 1; i < byLevel.Count; i++)
                Assert.True(byLevel[i].Min >= byLevel[i - 1].Max, $"{rank}: level {byLevel[i].Level} {byLevel[i].Min} < level {byLevel[i - 1].Level} {byLevel[i - 1].Max}");
        }
        // The undocumented explorer of Hurricane 1F lands between the two documented miners (30,000 / 60,000).
        int explorer = Spawns("generated").Where(s => Text(s, "Name") == "Golden pirate explorer").Select(s => Int(s, "Hp")).First();
        Assert.InRange(explorer, 30000, 60000);
    }

    private static int? Optional(JsonElement e, string name) => e.TryGetProperty(name, out JsonElement v) && v.ValueKind == JsonValueKind.Number ? v.GetInt32() : null;

    [Theory]
    [InlineData("generated")]
    [InlineData("generated-121")]
    public void Respawn_follows_the_stopwatch_rows_else_the_tier_and_level_band(string folder)
    {
        HashSet<int> floors = InstanceFloors();
        List<JsonElement> spawns = Spawns(folder);
        var bands = new HashSet<int> { 30, 45, 60, 90, 300, 600, 1200 };
        using JsonDocument density = JsonDocument.Parse(File.ReadAllText(Path.Combine(TestEnvironment.RepositoryRoot, "data", "game", "monster-density.json")));
        Dictionary<int, float> longer = density.RootElement.GetProperty("Scenes").EnumerateArray().ToDictionary(p => Int(p, "Scene"), p => p.GetProperty("Respawn").GetSingle());
        int lair = 0;
        foreach (JsonElement s in spawns)
        {
            string name = Text(s, "Name");
            int? respawn = Respawn(s), max = Optional(s, "RespawnMaxSeconds"), corpse = Optional(s, "CorpseSeconds");
            if (Text(s, "SummonedBy").Length > 0)
            {
                Assert.Null(respawn);
                continue;
            }
            if (floors.Contains(Int(s, "Scene")))
            {
                // Hurricane 6F (Harold's camp = the Pirate Lair): the five mini-bosses return in the copy until Harold VII falls (1-10 min).
                if (respawn != null)
                {
                    lair++;
                    Assert.Equal((1601025, 60, 600, "Harold VII"), (Int(s, "Scene"), respawn.Value, max ?? 0, Text(s, "RespawnUntil")));
                    Assert.True(s.GetProperty("RespawnInCopies").GetBoolean());
                }
                continue;
            }
            Assert.NotNull(respawn);
            (int, int?, int?) Expected() => name switch
            {
                "Crab" => (16, 23, 20),
                "Turtle" or "Goat" or "Bellwether" or "Reindeer" or "Red Fox" or "Pheasant" or "Hare" or "Hedgehog" => (35, 60, null),
                "Depressed Poet" or "Mad Blacksmith" or "Greedy Merchant" or "Evil Alchemist" => (26, 38, 36),
                "Minotaur" or "King Sea Serpent" => (60, 180, null),
                // research v4: the T-Rex of the Rain Forest returns once a week (IGG Monsters Guide)
                "Ancient Tyrannosaurus Rex" when folder == "generated" => (604800, null, Optional(s, "CorpseSeconds")),
                _ => (0, null, null),
            };
            (int low, int? high, int? body) = Expected();
            // the fuller suburbs and dungeons (owner 2026-12-26, data/game/monster-density.json) return so many times as slowly
            float slower = folder == "generated" && Text(s, "Source").Contains("; respawn x", StringComparison.Ordinal) ? longer[Int(s, "Scene")] : 1f;
            (low, high) = ((int)MathF.Round(low * slower), high is int most ? (int)MathF.Round(most * slower) : null);
            if (low > 0) Assert.True((low, high, body) == (respawn!.Value, max, corpse), $"{folder} {name}: {respawn}-{max} s, corpse {corpse}");
            else if (Optional(s, "RespawnLimit") is int limit)
                Assert.True(folder == "generated" && limit == 3 && respawn == 3600 && Int(s, "Scene") is 1032021 or 1032022, $"{folder} {name}: limit {limit}");
            else Assert.True(bands.Any(b => (int)MathF.Round(b * slower) == respawn!.Value) && max == null, $"{folder} {name}: {respawn} s is no band timer");
        }
        Assert.Equal(folder == "generated" ? 5 : 0, lair);
        // Live counts of the stopwatch videos: 10 crabs and 8 sea turtles a generated dock beach, 2 of each level-10 suburb mini-boss.
        // (The research places crabs and turtles on the docks of the starter cities Beirut, Istanbul and Alexandria; Istanbul
        // Port keeps no monsters since 2026-12-22, owner. The 1.21 tables predate that and are not regenerated here.)
        int[] crabDocks = folder == "generated" ? [1030002, 1032002] : [1026002, 1030002, 1032002];
        Assert.All(spawns.Where(s => Text(s, "Name") == "Crab" && crabDocks.Contains(Int(s, "Scene"))).GroupBy(s => Int(s, "Scene")), g => Assert.Equal(10, g.Count()));
        Assert.Equal(crabDocks.Length, spawns.Where(s => Text(s, "Name") == "Crab" && crabDocks.Contains(Int(s, "Scene"))).Select(s => Int(s, "Scene")).Distinct().Count());
        if (folder == "generated") Assert.DoesNotContain(spawns, s => Int(s, "Scene") == 1026002);
        Assert.All(spawns.Where(s => Text(s, "Name") == "Greedy Merchant").GroupBy(s => Int(s, "Scene")), g => Assert.Equal(2, g.Count()));
    }

    [ClientInstallFact]
    public void The_server_returns_a_kill_after_the_monsters_own_timer()
    {
        var context = _fixture.Server!.Context;
        MonsterDefinition timed = context.Data.Monsters.Values.First(m => m.RespawnSeconds > 0 && m.Level >= 60);
        Assert.Equal(timed.RespawnSeconds, context.World.RespawnSeconds(timed));
        var untimed = new MonsterDefinition { Name = "untimed", Hp = 10 };
        Assert.Equal(context.Settings.World.RespawnSeconds, context.World.RespawnSeconds(untimed));
        // Hand-made Athens monsters carry their timer too (data/game/monsters.json): the beach crab's 16-23 s.
        Assert.Contains(context.Data.Monsters.Values, m => m.Id == 200 && m.RespawnSeconds == 16 && m.RespawnMaxSeconds == 23 && m.CorpseSeconds == 20);
        MonsterDefinition crab = context.Data.Monsters[200];
        var random = new Random(7);
        for (int i = 0; i < 50; i++)
        {
            Assert.InRange(context.World.RespawnDelaySeconds(crab, 1, random), 16, 23);
            // Spawn ticks speed up with the players in the scene: 10 % a player beyond the first, never below half.
            Assert.InRange(context.World.RespawnDelaySeconds(crab, 3, random), 16 * 0.8, 23 * 0.8);
            Assert.InRange(context.World.RespawnDelaySeconds(crab, 40, random), 16 * 0.5, 23 * 0.5);
        }
    }
}
