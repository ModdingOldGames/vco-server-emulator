using System.Reflection;
using System.Text.Json;
using System.Text.RegularExpressions;
using OpenVCO.Client;
using OpenVCO.Protocol;
using VoyageCentury.Core.Data;
using VoyageCentury.Core.Population;
using VoyageCentury.Core.Sessions;
using Xunit;
using Xunit.Abstractions;

namespace OpenVCO.Integration.Tests;

/// <summary>
/// The third gaps import (data/game/research/RESEARCH_GAPS3.md, docs/content-sources.md "Gaps 3 import"): the 2005 17173 table
/// of every open-world land monster (HP, kill EXP, AI target, poison, drops) kept exactly in both generated sets; the per-hit +
/// kill experience rule; the yellow-name claim; corpses, stopwatch respawn ranges, the player-count speed-up, kill limits and
/// the Pirate Lair's in-copy respawns; the combat-instructor kill loops; the Q3 quest-loop benchmarks.
/// </summary>
[Collection("server")]
public sealed class Gaps3Tests
{
    private static readonly TimeSpan Wait = TimeSpan.FromSeconds(10);
    private readonly ServerFixture _fixture;
    private readonly ITestOutputHelper _output;

    public Gaps3Tests(ServerFixture fixture, ITestOutputHelper output)
    {
        _fixture = fixture;
        _output = output;
    }

    // ------------------------------------------------------------------ data (no client install needed)

    private sealed record Row(int Index, string Monster, int Level, int Hp, int KillExp, bool LowestHp, int Poison);

    private static List<Row> Table()
    {
        string path = Path.Combine(TestEnvironment.RepositoryRoot, "data", "game", "research", "gaps3_land_monster_hp.json");
        using JsonDocument document = JsonDocument.Parse(File.ReadAllText(path));
        var rows = new List<Row>();
        int index = 0;
        foreach (JsonElement r in document.RootElement.EnumerateArray())
        {
            int i = index++;
            if (!r.GetProperty("source_url").GetString()!.Contains("n850_766716", StringComparison.Ordinal)) continue;
            string notes = r.GetProperty("notes").GetString()!;
            string poison = Regex.Match(notes, @"Poison=([^ |]+)").Groups[1].Value;
            rows.Add(new Row(i, r.GetProperty("monster").GetString()!, int.Parse(r.GetProperty("level").GetString()!), int.Parse(r.GetProperty("hp").GetString()!),
                int.Parse(Regex.Match(notes, @"KillEXP=(\d+)").Groups[1].Value), notes.Contains("血少", StringComparison.Ordinal), int.TryParse(poison, out int p) ? p : 0));
        }
        return rows;
    }

    private static List<JsonElement> Spawns(string folder)
    {
        using JsonDocument document = JsonDocument.Parse(File.ReadAllText(Path.Combine(TestEnvironment.RepositoryRoot, "data", "game", folder, "monsters.json")));
        return document.RootElement.GetProperty("Spawns").EnumerateArray().Select(s => s.Clone()).ToList();
    }

    private static string Text(JsonElement e, string name) => e.TryGetProperty(name, out JsonElement v) && v.ValueKind == JsonValueKind.String ? v.GetString()! : "";

    private static int? Number(JsonElement e, string name) => e.TryGetProperty(name, out JsonElement v) && v.ValueKind == JsonValueKind.Number ? v.GetInt32() : null;

    [Fact]
    public void The_17173_table_has_137_monsters_level_0_to_100_with_the_documented_boss_ratios()
    {
        List<Row> rows = Table();
        Assert.Equal(137, rows.Count);
        Assert.Equal((0, 100), (rows.Min(r => r.Level), rows.Max(r => r.Level)));
        Assert.Contains(rows, r => r.Monster.StartsWith("Crab", StringComparison.Ordinal) && r.Hp == 20 && r.KillExp == 196);
        Assert.Contains(rows, r => r.Monster.StartsWith("Guardian Beast", StringComparison.Ordinal) && r.Hp == 185500 && r.KillExp == 244010);
    }

    [Theory]
    [InlineData("generated", 120)]
    [InlineData("generated-121", 110)]
    public void Every_spawn_of_a_documented_monster_keeps_its_HP_kill_EXP_target_and_poison_exactly(string folder, int minRows)
    {
        Dictionary<int, Row> rows = Table().ToDictionary(r => r.Index);
        var covered = new HashSet<int>();
        foreach (JsonElement s in Spawns(folder))
        {
            Match m = Regex.Match(Text(s, "Source"), @"documented \(was fit \d+\): research gaps3_land_monster_hp #(\d+) ");
            if (!m.Success || Text(s, "SummonedBy").Length > 0) continue;
            Row row = rows[int.Parse(m.Groups[1].Value)];
            covered.Add(row.Index);
            string what = $"{folder} {Text(s, "Name")} ({row.Monster})";
            Assert.True(row.Hp == s.GetProperty("Hp").GetInt32(), what + " HP");
            Assert.True(row.KillExp == Number(s, "KillExp"), what + " kill EXP");
            // the ordinary Poison Dart Goblins of quest 122 have the Dart Goblin's values and the poison of their name (owner 2026-12-26)
            Assert.True(Text(s, "Source").StartsWith("quest 122:", StringComparison.Ordinal) ? Number(s, "PoisonLevel") == 7 : row.Poison == Number(s, "PoisonLevel"), what + " poison");
            Assert.True(row.LowestHp == (s.TryGetProperty("TargetLowestHp", out JsonElement low) && low.GetBoolean()), what + " target");
        }
        _output.WriteLine($"{folder}: {covered.Count} of 137 rows on spawns");
        Assert.True(covered.Count >= minRows, $"{folder}: only {covered.Count} documented rows placed");
    }

    [Theory]
    [InlineData("generated", "Crab", 20, 196)]
    [InlineData("generated", "Goat", 40, 504)]
    [InlineData("generated", "Wolf Lord", 360, 5530)]
    [InlineData("generated", "Minotaur", 8380, 68055)]
    [InlineData("generated", "Guardian Beast", 185500, 244010)]
    [InlineData("generated-121", "Crab", 20, 196)]
    [InlineData("generated-121", "Bellwether", 50, 504)]
    [InlineData("generated-121", "King Sea Serpent", 8580, 75323)]
    public void Documented_monsters_on_both_sets(string folder, string name, int hp, int exp)
    {
        List<JsonElement> found = Spawns(folder).Where(s => Text(s, "Name") == name).ToList();
        Assert.NotEmpty(found);
        // The leader of a level 3-4 treasure's guardians (Generator.TreasureGuide2008, SummonedBy "treasure:<spot>") is a
        // labelled elite estimate on top of its template: it keeps the documented kill EXP, its HP may only be higher.
        static bool Leader(JsonElement s) => Text(s, "SummonedBy").StartsWith("treasure:", StringComparison.Ordinal)
            && Text(s, "Source").EndsWith("; the leader: elite stats of its level [estimate]", StringComparison.Ordinal);
        Assert.All(found.Where(s => !Leader(s)), s => Assert.Equal((hp, exp), (s.GetProperty("Hp").GetInt32(), Number(s, "KillExp") ?? 0)));
        Assert.All(found.Where(Leader), s =>
        {
            Assert.Equal(exp, Number(s, "KillExp") ?? 0);
            Assert.True(s.GetProperty("Hp").GetInt32() >= hp, $"treasure leader {Text(s, "Name")} below its documented HP");
            Assert.Contains($"a copy of {name} ", Text(s, "Source"));
        });
    }

    [Fact]
    public void Later_cross_checks_stay_notes_and_the_Hurricane_2F_storm_lizards_take_their_documented_4000_HP()
    {
        List<JsonElement> spawns = Spawns("generated");
        // 2011 BBO: Bellwether ~150-210 HP vs the 2005 table's 50 (kept as a note, the 2005 value applies).
        Assert.All(spawns.Where(s => Text(s, "Name") == "Bellwether"), s => Assert.Contains("150-210", Text(s, "Source")));
        List<JsonElement> lizards = spawns.Where(s => Text(s, "SummonedBy").Length > 0 && Text(s, "Source").StartsWith("summoned by Lizard man Lens", StringComparison.Ordinal)).ToList();
        Assert.Equal(10, lizards.Count);
        Assert.All(lizards, s => Assert.Equal(4000, s.GetProperty("Hp").GetInt32()));
    }

    [Theory]
    [InlineData("generated")]
    [InlineData("generated-121")]
    public void Every_spawn_has_a_kill_EXP_rising_with_the_level(string folder)
    {
        List<JsonElement> spawns = Spawns(folder);
        Assert.All(spawns, s => Assert.True(Number(s, "KillExp") > 0, $"{Text(s, "Name")} has no kill EXP"));
        var fitted = spawns.Where(s => Text(s, "Source").Contains("kill EXP: 17173 2005 normal kill EXP of the level [estimate]", StringComparison.Ordinal))
            .GroupBy(s => s.GetProperty("Level").GetInt32()).OrderBy(g => g.Key).Select(g => (Level: g.Key, Exp: g.Max(s => Number(s, "KillExp")!.Value))).ToList();
        for (int i = 1; i < fitted.Count; i++) Assert.True(fitted[i].Exp >= fitted[i - 1].Exp, $"{folder}: level {fitted[i].Level}");
    }

    [Fact]
    public void The_research_loot_tables_take_the_17173_rates_and_amounts()
    {
        using JsonDocument document = JsonDocument.Parse(File.ReadAllText(Path.Combine(TestEnvironment.RepositoryRoot, "data", "game", "generated", "resources.json")));
        JsonElement tables = document.RootElement.GetProperty("LootTables");
        // Crab: 螃蟹钳 100 %, 1-2.
        JsonElement crab = tables.GetProperty("research:Crab").EnumerateArray().Single();
        Assert.Equal((100, 1, 2), (crab.GetProperty("ChancePercent").GetInt32(), crab.GetProperty("Amount").GetInt32(), crab.GetProperty("AmountMax").GetInt32()));
        // Goat: 羊毛 30 %, 羊绒 15 %.
        var goat = tables.GetProperty("research:Goat").EnumerateArray().Select(d => d.GetProperty("ChancePercent").GetInt32()).ToList();
        Assert.Contains(30, goat);
        Assert.Contains(15, goat);
    }

    [Fact]
    public void The_combat_instructor_loops_pay_the_researched_rewards_and_repeat()
    {
        using JsonDocument document = JsonDocument.Parse(File.ReadAllText(Path.Combine(TestEnvironment.RepositoryRoot, "data", "game", "generated", "quests.json")));
        var quests = document.RootElement.GetProperty("Quests").EnumerateArray().ToDictionary(q => q.GetProperty("Id").GetInt32(), q => q.Clone());
        foreach ((int[] ids, int weapon, int bare) in new[] { (new[] { 201, 202, 203, 204 }, 400_000, 80_000), (new[] { 222, 223, 224, 225 }, 2_000_000, 400_000), (new[] { 241, 242, 243, 244 }, 3_000_000, 600_000) })
            foreach (int id in ids)
            {
                JsonElement q = quests[id];
                Assert.Equal(weapon, q.GetProperty("Experience").GetInt32());
                Assert.StartsWith("SKILL_", Text(q, "Skill"));
                Assert.Equal(bare, q.GetProperty("SkillRewards").GetProperty("SKILL_HAND").GetInt32());
                Assert.True(q.GetProperty("Repeatable").GetBoolean());
            }
        Assert.Equal(new[] { "SKILL_FALCHION", "SKILL_SWORD", "SKILL_SHOT", "SKILL_AXE" }, new[] { 222, 223, 224, 225 }.Select(id => Text(quests[id], "Skill")));
    }

    /// <summary>Q3 quest-loop benchmarks: the repeats a loop takes through its band (tristansguide / ebook: 5 Seville repeats reach
    /// level 21, 5 Sicily repeats level 31, 7-8 Dakar repeats level 41), with the kills of each repeat at 2 x kill EXP.</summary>
    [Fact]
    public void The_quest_loops_take_the_researched_number_of_repeats_through_their_band()
    {
        var rules = new SkillRules();
        long Cumulative(int level) => Enumerable.Range(1, level - 1).Sum(l => (long)rules.ExperienceToNext(l));
        Assert.Equal(2_668_000, Cumulative(21)); // the research's "Lv 20 = 2,668,000" counts from level 1 to 21
        Assert.Equal(37_066_000, Cumulative(41));
        List<JsonElement> spawns = Spawns("generated");
        double Exp(string name) => spawns.Where(s => Text(s, "Name") == name).Select(s => (double)Number(s, "KillExp")!.Value).First();
        double seville = 400_000 + 5 * 2 * (Exp("Wild Wolf") + Exp("Jackal") + Exp("Coyote"));
        double sicily = 2_000_000 + 8 * 2 * (Exp("Toad") + Exp("Bull Frog") + Exp("Poisonous Frog"));
        double dakar = 3_000_000 + 10 * 2 * (Exp("Grizzly Bear") + Exp("Brown Bear") + Exp("Black Bear"));
        double r1 = (Cumulative(21) - Cumulative(11)) / seville, r2 = (Cumulative(31) - Cumulative(21)) / sicily, r3 = (Cumulative(41) - Cumulative(31)) / dakar;
        _output.WriteLine($"repeats: Seville {r1:0.0} (research 5), Sicily {r2:0.0} (5), Dakar {r3:0.0} (7-8)");
        Assert.InRange(r1, 4, 6.5);
        Assert.InRange(r2, 4, 6.5);
        Assert.InRange(r3, 6, 9);
    }

    [Fact]
    public void Per_hit_experience_is_damage_over_max_HP_times_the_kill_EXP_as_the_video_popups_show()
    {
        var crab = new MonsterDefinition { Name = "Crab", Hp = 20, KillExp = 196 };
        var fox = new MonsterDefinition { Name = "Red Fox", Level = 1, Hp = 45, KillExp = 330 };
        Assert.Equal(39, ClientSession.HitExperience(crab, 4, 20, 10));
        Assert.Equal(29, ClientSession.HitExperience(crab, 3, 20, 10));
        Assert.Equal(176, ClientSession.HitExperience(fox, 24, 45, 10));
        // Overkill pays only the HP that was left; a whole kill pays the kill EXP once in hits (plus the kill EXP on the kill).
        Assert.Equal(49, ClientSession.HitExperience(crab, 100, 5, 10));
        Assert.Equal(392, ActivitySimulator.KillExperience(crab, new SkillRules()));
        // Without a kill EXP the old rule: damage x (level + 1) x CombatExperiencePerDamage.
        Assert.Equal(4 * 2 * 10, ClientSession.HitExperience(new MonsterDefinition { Level = 1, Hp = 20 }, 4, 20, 10));
    }

    // ------------------------------------------------------------------ server behaviour

    private ServerContext Context => _fixture.Server!.Context;

    private World World => Context.World;

    private async Task<GameClient> JoinAsync(string account)
    {
        var client = new GameClient(new GameClientOptions { Host = "127.0.0.1", ListPort = _fixture.Server!.ListPort, Account = account, Password = "secret" });
        await client.JoinAsync(account);
        Assert.True(await client.PumpUntilAsync(() => client.World.Self.MoveCount > 0 && client.World.Views.Count > 0, Wait), "not in the world");
        Assert.True(await client.PumpUntilAsync(() => Find(account) != null, Wait), "no session");
        return client;
    }

    private ClientSession? Find(string account)
    {
        lock (World.Sync) return World.Sessions.LastOrDefault(s => s.InWorld && s.Name.Equals(account, StringComparison.OrdinalIgnoreCase));
    }

    private static readonly MethodInfo WoundMethod = typeof(ClientSession).GetMethod("Wound", BindingFlags.NonPublic | BindingFlags.Instance)!;

    private static bool Wound(ClientSession session, MonsterDefinition monster, MonsterState state, int dealt)
        => (bool)WoundMethod.Invoke(session, [monster, state, dealt, 0xffff00u, true])!;

    private long Cumulative(ClientSession session, string skill)
    {
        SkillRules rules = Context.Data.Rules.Skills;
        int level = session.SkillLevel(skill);
        return Enumerable.Range(1, Math.Max(0, level - 1)).Sum(l => (long)rules.ExperienceToNext(l)) + session.Character.SkillExperience.GetValueOrDefault(skill);
    }

    private static MonsterDefinition Clone(MonsterDefinition m, Action<MonsterDefinition> change)
    {
        var copy = new MonsterDefinition
        {
            Id = m.Id, Scene = m.Scene, Model = m.Model, Name = m.Name, Level = m.Level, Hp = m.Hp, Attack = m.Attack, Defence = m.Defence, Hit = m.Hit,
            Dodge = m.Dodge, Gold = m.Gold, GoldMax = m.GoldMax, KillExp = m.KillExp, X = m.X, Y = m.Y, Z = m.Z, RespawnUntil = m.RespawnUntil,
            RespawnInCopies = m.RespawnInCopies,
        };
        change(copy);
        return copy;
    }

    private void Revive(MonsterDefinition m, int copy = 0)
    {
        MonsterState state = World.Monster(m, copy);
        (state.Dead, state.Hp, state.Owner, state.OwnedUntil, state.Exhausted, state.Respawns, state.CorpseShown) = (false, m.Hp, null, 0, false, 0, false);
    }

    [ClientInstallFact]
    public async Task A_damaged_monster_belongs_to_its_first_attacker_until_20_seconds_after_his_last_hit()
    {
        using GameClient a = await JoinAsync("claimer");
        using GameClient b = await JoinAsync("thief");
        MonsterDefinition crab = Context.Data.Monsters[203];
        Assert.Equal((20, 196), (crab.Hp, crab.KillExp));
        lock (World.Sync)
        {
            ClientSession sa = Find("claimer")!, sb = Find("thief")!;
            Revive(crab);
            MonsterState state = World.Monster(crab);
            long xpA = Cumulative(sa, "SKILL_HAND"), xpB = Cumulative(sb, "SKILL_HAND");
            int moneyA = sa.Money, moneyB = sb.Money;
            Assert.True(Wound(sa, crab, state, 1));
            Assert.Same(sa, state.Owner);
            Assert.True(World.ClaimedByOther(state, sb));
            // The thief's killing blow: no experience for him; the claimer gets the kill EXP, the silver and the spoils.
            Assert.False(Wound(sb, crab, state, 100));
            Assert.True(state.Dead);
            Assert.Equal(xpB, Cumulative(sb, "SKILL_HAND"));
            Assert.Equal(moneyB, sb.Money);
            Assert.Equal(xpA + 196 / 20 + 196, Cumulative(sa, "SKILL_HAND"));
            Assert.InRange(sa.Money - moneyA, crab.Gold, Math.Max(crab.Gold, crab.GoldMax));
            // The corpse stays (20 s for a beach crab) before the spot returns.
            Assert.True(state.CorpseShown);
            // After the claim lapses anybody may take it; teammates share it from the start.
            Revive(crab);
            Wound(sa, crab, state, 1);
            state.OwnedUntil = GameClock.TickCount64 - 1;
            Assert.False(World.ClaimedByOther(state, sb));
            state.OwnedUntil = GameClock.TickCount64 + 20_000;
            var team = new Team(990, sa);
            team.Members.Add(sb);
            PropertyInfo teamProperty = typeof(ClientSession).GetProperty(nameof(ClientSession.Team))!;
            teamProperty.SetValue(sa, team);
            teamProperty.SetValue(sb, team);
            try
            {
                Assert.False(World.ClaimedByOther(state, sb));
                // The kill of a teammate: the killer gets the kill EXP, each teammate in the scene 30 % of it. The killing blow
                // pays no share of the 19 HP it took on top (BBO live: the lethal hit pays the kill value only,
                // docs/research/bbo-deep/land.md).
                long xpA2 = Cumulative(sa, "SKILL_HAND"), xpB2 = Cumulative(sb, "SKILL_HAND");
                Wound(sb, crab, state, 100);
                Assert.Equal(xpB2 + 196, Cumulative(sb, "SKILL_HAND"));
                Assert.Equal(xpA2 + 196 * Context.Data.Rules.Skills.PartyExperiencePercent / 100, Cumulative(sa, "SKILL_HAND"));
            }
            finally
            {
                teamProperty.SetValue(sa, null);
                teamProperty.SetValue(sb, null);
                Revive(crab);
            }
        }
    }

    [ClientInstallFact]
    public async Task The_corpse_stays_then_the_spot_returns_after_its_own_timer_and_a_kill_limit_rests_the_spot()
    {
        using GameClient a = await JoinAsync("corpses");
        MonsterDefinition real = Context.Data.Monsters[202];
        MonsterDefinition quick = Clone(real, m => { m.CorpseSeconds = 1; m.RespawnSeconds = 3; m.RespawnMaxSeconds = 3; });
        try
        {
            lock (World.Sync)
            {
                Revive(real);
                World.Monster(real).Dead = true;
                World.ScheduleRespawn(quick);
                Assert.True(World.Monster(real).CorpseShown);
            }
            await Task.Delay(1600);
            lock (World.Sync) Assert.Equal((true, false), (World.Monster(real).Dead, World.Monster(real).CorpseShown));
            await Task.Delay(2400);
            lock (World.Sync) Assert.Equal((false, 1), (World.Monster(real).Dead, World.Monster(real).Respawns));
            // A spot with a kill limit of 1 (the Pyramid mini-bosses have 3): the second death rests it.
            MonsterDefinition limited = Clone(real, m => { m.CorpseSeconds = 0; m.RespawnSeconds = 1; m.RespawnLimit = 1; });
            lock (World.Sync)
            {
                World.Monster(real).Dead = true;
                World.ScheduleRespawn(limited);
                Assert.True(World.Monster(real).Exhausted);
            }
            await Task.Delay(1500);
            lock (World.Sync) Assert.True(World.Monster(real).Dead);
        }
        finally
        {
            lock (World.Sync) Revive(real);
        }
    }

    [ClientInstallFact]
    public void The_Pirate_Lair_mini_bosses_return_in_the_copy_until_Harold_VII_falls()
    {
        MonsterDefinition? harold = Context.Data.Monsters.Values.FirstOrDefault(m => m.Name == "Harold VII");
        if (harold == null) return; // beta 1.21: no Hurricane Island
        List<MonsterDefinition> minis = Context.Data.Monsters.Values.Where(m => m.Scene == harold.Scene && m.RespawnInCopies).ToList();
        Assert.Equal(5, minis.Count);
        Assert.All(minis, m => Assert.Equal((60, 600, "Harold VII"), (m.RespawnSeconds, m.RespawnMaxSeconds, m.RespawnUntil)));
        MonsterDefinition quick = Clone(minis[0], m => { m.RespawnSeconds = 1; m.RespawnMaxSeconds = 1; m.CorpseSeconds = 0; });
        const int alive = 99_101, fallen = 99_102;
        try
        {
            lock (World.Sync)
            {
                World.Monster(harold, alive);
                World.Monster(harold, fallen).Dead = true;
                foreach (int copy in new[] { alive, fallen })
                {
                    World.Monster(quick, copy).Dead = true;
                    World.ScheduleRespawn(quick, copy);
                }
            }
            Thread.Sleep(1600);
            lock (World.Sync)
            {
                Assert.False(World.Monster(quick, alive).Dead);
                Assert.True(World.Monster(quick, fallen).Dead);
            }
        }
        finally
        {
            lock (World.Sync)
            {
                World.ForgetCopy(alive);
                World.ForgetCopy(fallen);
            }
        }
    }
}
