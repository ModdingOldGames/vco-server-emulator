using System.Reflection;
using OpenVCO.Client;
using OpenVCO.Formats.I18n;
using OpenVCO.Protocol;
using VoyageCentury.Core.Configuration;
using VoyageCentury.Core.Data;
using VoyageCentury.Core.Economy;
using VoyageCentury.Core.Hosting;
using VoyageCentury.Core.Persistence;
using VoyageCentury.Core.Population;
using VoyageCentury.Core.Protocol;
using VoyageCentury.Core.Sessions;
using Xunit;

namespace OpenVCO.Integration.Tests;

/// <summary>The six percent effects of worn gear (docs/buffs.md "Effects of worn gear"): what each does, the ceilings, the limits
/// together with buffs, the off hand, and that gear without them fights as before.</summary>
[Collection("server")]
public sealed class GearEffectTests
{
    private const string Sword = "IDName00000347"; // Cutlass
    private const BindingFlags Inner = BindingFlags.Instance | BindingFlags.NonPublic;
    private static readonly TimeSpan Wait = TimeSpan.FromSeconds(10);

    private readonly ServerFixture _fixture;

    public GearEffectTests(ServerFixture fixture) => _fixture = fixture;

    private ServerContext Context => _fixture.Server!.Context;

    private World World => Context.World;

    [Fact]
    public void Each_effect_stops_at_its_ceiling()
    {
        var rules = new CombatRuleSet();
        foreach ((string effect, int most) in new[] { (GearEffects.Critical, 10), (GearEffects.Damage, 10), (GearEffects.Reduction, 10), (GearEffects.Parry, 15), (GearEffects.HpRecovery, 50), (GearEffects.SpRecovery, 50) })
            Assert.Equal([0, 0, 1, most - 1, most, most, most], new[] { -5, 0, 1, most - 1, most, most + 1, 1000 }.Select(points => rules.GearEffect(effect, points)));
        Assert.Equal(6, GearEffects.All.Count);
        Assert.Equal(0, rules.GearEffect("AddAT", 40));
    }

    [Fact]
    public void Reduction_multiplies_with_buffs_and_never_passes_their_limit()
    {
        foreach (int taken in new[] { 1, 2, 7, 99, 1000, 250_000 })
            for (int percent = -150; percent <= 100; percent += 5)
            {
                Assert.Equal(CombatRules.Taken(taken, percent), CombatRules.Taken(taken, percent, 0));
                int geared = CombatRules.Taken(taken, percent, 10);
                Assert.InRange(geared, CombatRules.Taken(taken, -CombatRules.MaxDamageReducePercent), CombatRules.Taken(taken, percent));
            }
        Assert.Equal([900, 450, 270, 250, 250, 1080], new[] { 0, -50, -70, -75, -100, 20 }.Select(percent => CombatRules.Taken(1000, percent, 10)));
    }

    /// <summary>Seeded fights of the simulation without effects end as the code before them ended (written down from commit 0a7fbc29; the second and third again on 2026-12-28, when the
    /// simulation took over the server's order: first the blow is rounded, then the extra damage).</summary>
    [Fact]
    public void A_simulated_fight_with_ordinary_gear_ends_to_the_last_number_as_before()
    {
        Assert.Equal("45000 3467/859 2563/0", Fight(1, 0, 0));
        Assert.Equal("43500 3509/722 2563/0", Fight(2, 0, 5));
        Assert.Equal("42750 3366/762 2636/0", Fight(34, 0, 5));
        Assert.Equal("45000 3348/206 2667/0", Fight(60, 90, 0));
        // and with them it is shorter and hurts less
        long[] Sum(int gear) => Enumerable.Range(1, 40).Select(seed => Run(seed, 0, 0, gear)).Aggregate(new long[2], (sum, r) => [sum[0] + r.Result.Milliseconds, sum[1] + r.Party[0].DamageTaken]);
        long[] plain = Sum(0), geared = Sum(10);
        Assert.InRange(geared[0], plain[0] * 0.80, plain[0] * 0.97);
        Assert.InRange(geared[1], plain[1] * 0.60, plain[1] * 0.92);

        string Fight(int seed, int reduce, int dealt)
        {
            (SimResult result, List<SimFighter> party) = Run(seed, reduce, dealt, 0);
            return result.Milliseconds + " " + string.Join(" ", party.Select(f => f.DamageDealt + "/" + f.DamageTaken));
        }

        (SimResult Result, List<SimFighter> Party) Run(int seed, int reduce, int dealt, int gear)
        {
            var boss = new MonsterDefinition { Id = 1, Name = "Beast", Level = 40, Hp = 6000, Attack = 130, Defence = 60, Hit = 100, Dodge = 10 };
            var party = new List<SimFighter>
            {
                new() { Name = "a", Role = "tank", MaxHp = 1500, MaxSp = 600, Attack = 160, Defence = 120, Hit = 130, Dodge = 40, AttackMilliseconds = 1400, DamageReducePercent = reduce, DamageDealtPercent = dealt,
                    AreaPercent = 100, AreaSp = 50, AreaCooldownSeconds = 10, GearCritical = gear, GearDamage = gear, GearReduction = gear, GearParry = gear },
                new() { Name = "b", Role = "ranged", MaxHp = 1000, MaxSp = 400, Attack = 180, Defence = 60, Hit = 110, Dodge = 30, AttackMilliseconds = 2100, MoraleHpPerSp = 2 },
            };
            return (new BossFightSim(new CombatRuleSet(), new CharacterRules(), seed).Run(boss, null, [], party), party);
        }
    }

    [ClientInstallFact]
    public async Task Ordinary_gear_strikes_and_suffers_by_the_old_formula_and_the_effects_come_on_top()
    {
        using GameClient client = await JoinAsync("geareffect");
        CombatRuleSet rules = Context.Data.Rules.Combat;
        (int spread, int floor, int cap) = (rules.DamageSpreadPercent, rules.HitFloorPercent, rules.GearCriticalCap);
        MonsterDefinition beast = null!;
        lock (World.Sync)
        {
            try
            {
                (rules.DamageSpreadPercent, rules.HitFloorPercent) = (0, 100);
                ClientSession s = Ready("geareffect");
                beast = LandSkillTests.MonsterBeside(Context, s, 899_300_001);
                (beast.Dodge, beast.KillExp) = (1, 1); // no level gained on the way
                beast.Hp = 1_000_000;
                MonsterState state = World.Monster(beast, s.Copy);
                state.Hp = beast.Hp;
                int Blow()
                {
                    GameClock.Advance(TimeSpan.FromSeconds(5));
                    int before = state.Hp;
                    s.Attack(beast);
                    return before - state.Hp;
                }
                int Plain() => Math.Max(1, (int)Math.Round(CombatRules.Raw(rules, s.Properties.Int("AT"), beast.Defence)));

                // the old formula, to the last number
                for (int i = 0; i < 10; i++) { int expected = Plain(); Assert.Equal(expected, Blow()); }
                Assert.Equal(1000, s.ReduceTaken(1000));
                Assert.Equal(0, s.ParryChance);
                Assert.Equal((0, 0, 0, 0, 0), Sheet(s));

                // two pieces that together pass the ceiling
                ItemStack weapon = s.Bags[ViewId.Equipped][1], coat = s.Bags[ViewId.Equipped][2];
                (weapon.Bonus, coat.Bonus) = (Only(GearEffects.Damage, 7), Only(GearEffects.Damage, 7));
                s.RefreshStats();
                for (int i = 0; i < 5; i++) { int expected = Math.Max(1, Plain() * 110 / 100); Assert.Equal(expected, Blow()); }
                Assert.Equal((0, 10, 0, 0, 0), Sheet(s));
                // a special skill does not
                int hp = state.Hp, strike = Math.Max(1, (int)Math.Round(CombatRules.Raw(rules, s.StrikeAttack, beast.Defence)));
                s.CombatTarget = beast.Id;
                Assert.True(Strike(s));
                Assert.Equal(strike, hp - state.Hp);

                // a critical hit is double damage; its ceiling is lifted here so that every blow is one
                rules.GearCriticalCap = 100;
                (weapon.Bonus, coat.Bonus) = (Only(GearEffects.Critical, 60), Only(GearEffects.Critical, 60));
                s.RefreshStats();
                for (int i = 0; i < 5; i++) { int expected = Plain() * rules.CriticalDamagePercent / 100; Assert.Equal(expected, Blow()); }
                hp = state.Hp;
                Assert.True(Strike(s));
                Assert.Equal(strike, hp - state.Hp);
                rules.GearCriticalCap = cap;
                s.RefreshStats();
                Assert.Equal((10, 0, 0, 0, 0), Sheet(s));

                // reduction and parry
                (weapon.Bonus, coat.Bonus) = (new() { [GearEffects.Reduction] = 8, [GearEffects.Parry] = 8 }, new() { [GearEffects.Reduction] = 8, [GearEffects.Parry] = 8 });
                s.RefreshStats();
                Assert.Equal(900, s.ReduceTaken(1000));
                Assert.Equal(15, s.ParryChance);
                Assert.Equal((0, 0, 10, 15, 10), Sheet(s));
                int parried = Enumerable.Range(0, 4000).Count(_ => { int left = s.DefendBlow(1000, out bool parry); Assert.Equal(parry ? 500 : 1000, left); return parry; });
                Assert.InRange(parried, 4000 * 0.15 - 130, 4000 * 0.15 + 130);
                int parryCap = rules.GearParryCap;
                rules.GearParryCap = 90;
                weapon.Bonus = Only(GearEffects.Parry, 90);
                Assert.Equal(rules.ParryCapPercent, s.ParryChance); // the limit of all parry
                rules.GearParryCap = parryCap;

                // the weapon of the off hand gives its effects like every worn piece, under the same ceilings
                (weapon.Bonus, coat.Bonus) = (null, null);
                var pistol = new ItemStack { Name = Pistol, Amount = 1, Bonus = GearEffects.All.ToDictionary(effect => effect, _ => 9) };
                s.Bags[ViewId.Equipped][ViewId.OffHandSlot] = pistol;
                s.RefreshStats();
                Assert.All(GearEffects.All, effect => Assert.Equal(9, s.GearEffect(effect)));
                // and its shot has the damage of all gear
                pistol.Bonus = null;
                weapon.Bonus = Only(GearEffects.Damage, 10);
                s.RefreshStats();
                s.LoadOffHand();
                int shot = Math.Max(1, (int)Math.Round(CombatRules.Raw(rules, s.OffHandAttack(), beast.Defence) * rules.OffHandShotPercent / 100.0));
                s.Character.UniqueSkills.Clear();
                Assert.Equal(Math.Max(1, shot * 110 / 100), Blow());
            }
            finally
            {
                (rules.DamageSpreadPercent, rules.HitFloorPercent, rules.GearCriticalCap) = (spread, floor, cap);
                if (beast != null) Context.Data.Monsters.Remove(beast.Id);
            }
        }
    }

    [ClientInstallFact]
    public async Task Recovery_is_faster_outside_a_fight_only()
    {
        using GameClient client = await JoinAsync("gearrecover");
        lock (World.Sync)
        {
            ClientSession s = Ready("gearrecover");
            CharacterRules body = Context.Data.Rules.Character;
            (int, int) Five()
            {
                GameClock.Advance(TimeSpan.FromSeconds(body.CombatRegenPauseSeconds + 1));
                foreach (string carry in new[] { "_hpRegenCarry", "_spRegenCarry" }) typeof(ClientSession).GetField(carry, Inner)!.SetValue(s, 0.0);
                s.SetHp(1);
                s.SetSp(1);
                for (int i = 0; i < 5; i++) s.Regenerate();
                return (s.Hp - 1, s.Sp - 1);
            }
            (int, int) Expected(double hp, double sp) => ((int)Math.Floor(5 * body.HpPerTick(s.MaxHp) * hp + 1e-9), (int)Math.Floor(5 * body.SpPerTick(s.MaxSp) * sp + 1e-9));
            Assert.Equal(Expected(1, 1), Five());
            s.Bags[ViewId.Equipped][1].Bonus = Only(GearEffects.HpRecovery, 20);
            Assert.Equal(Expected(1.2, 1), Five());
            s.Bags[ViewId.Equipped][2].Bonus = new() { [GearEffects.HpRecovery] = 45, [GearEffects.SpRecovery] = 80 };
            Assert.Equal(Expected(1.5, 1.5), Five());
            s.SetHp(1);
            s.SetSp(1);
            s.MarkInCombat();
            for (int i = 0; i < 5; i++) s.Regenerate();
            Assert.Equal((1, 1), (s.Hp, s.Sp));
        }
    }

    [ClientInstallFact]
    public async Task Between_players_the_same_formulas_and_ceilings_hold()
    {
        using GameClient one = await JoinAsync("gearduelone"), two = await JoinAsync("geardueltwo");
        CombatRuleSet rules = Context.Data.Rules.Combat;
        (int spread, int floor) = (rules.DamageSpreadPercent, rules.HitFloorPercent);
        lock (World.Sync)
        {
            try
            {
                (rules.DamageSpreadPercent, rules.HitFloorPercent) = (0, 100);
                ClientSession s = Ready("gearduelone"), foe = Ready("geardueltwo");
                (float x, float z) = s.Mover!.Now();
                foe.Mover!.MoveTo(x, z); // there after the first five seconds
                foe.Bags[ViewId.Equipped][2].Bonus = Only("AddMaxHP", 1_000_000);
                foe.RefreshStats();
                int Blow()
                {
                    GameClock.Advance(TimeSpan.FromSeconds(5));
                    foe.SetHp(foe.MaxHp);
                    typeof(ClientSession).GetMethod("StrikePlayer", Inner)!.Invoke(s, [foe]);
                    return foe.MaxHp - foe.Hp;
                }
                int Plain() => Math.Max(1, (int)Math.Round(CombatRules.Raw(rules, s.Properties.Int("AT"), foe.Properties.Int("DF"))));
                Assert.Equal(Plain(), Blow());
                s.Bags[ViewId.Equipped][1].Bonus = Only(GearEffects.Damage, 40);
                s.RefreshStats();
                Assert.Equal(Plain() * 110 / 100, Blow());
                foe.Bags[ViewId.Equipped][2].Bonus![GearEffects.Reduction] = 40;
                foe.RefreshStats();
                Assert.Equal(Plain() * 110 / 100 * 90 / 100, Blow());
            }
            finally { (rules.DamageSpreadPercent, rules.HitFloorPercent) = (spread, floor); }
        }
    }

    /// <summary>The tooltip of the row Damage Reduction reads GearReduction in the client: another piece must change it at once, not at
    /// the next login.</summary>
    [ClientInstallFact]
    public async Task The_client_hears_of_every_sum_when_a_piece_changes()
    {
        using GameClient client = await JoinAsync("gearsheet");
        foreach (int points in new[] { 3, 8, 0 })
        {
            lock (World.Sync)
            {
                ClientSession s = points == 3 ? Ready("gearsheet") : World.Sessions.Single(x => x.Name == "gearsheet");
                s.Bags[ViewId.Equipped][2].Bonus = GearEffects.All.ToDictionary(effect => effect, _ => points);
                s.RefreshStats();
            }
            foreach (string row in new[] { "DoubleDamage", "AddDamageScope", "AddDamageSco0_", "Ward", "GearReduction" })
                Assert.True(await client.PumpUntilAsync(() => client.World.Self.Int(row) == points, Wait), $"{row}: {client.World.Self.Int(row)} instead of {points}");
        }
    }

    /// <summary>Articles of the original that had no source in any version up to 0.3.2, so nobody's own piece changes when an expedition
    /// gives them with effects. Add a name only after checking the same for it.</summary>
    private static readonly HashSet<string> NobodyHadThem =
    [
        "IDName00000425", "IDName00000430", "IDName00000477", "IDName00000482", "IDName00000487", "IDName00000489", "IDName00000490",
        "IDName00000491", "IDName00000492", "IDName00000493", "IDName00000494", "IDName00000495", "IDName00000496", "IDName00000498",
        "IDName00003579", "IDName00003580", "IDName00003581", "IDName00003582", "IDName00003583", "IDName_XZB000066", "IDName_XZB000067",
    ];

    /// <summary>No article has one of the six names but the expeditions' own (OVR...) and those nobody can have had.</summary>
    [ClientInstallFact]
    public void No_article_from_before_became_stronger()
    {
        CombatRuleSet rules = Context.Data.Rules.Combat;
        foreach (string item in ItemCatalog.Names.Where(item => GearEffects.Any(item, null)))
        {
            Assert.True(item.StartsWith("OVR", StringComparison.Ordinal) || NobodyHadThem.Contains(item), item + " is an article players may already have: it must stay as it is");
            foreach (string effect in GearEffects.All) Assert.InRange(GearEffects.Points(item, null, effect), 0, rules.GearEffect(effect, int.MaxValue));
        }
        // the names travel to the client
        Assert.All(GearEffects.All.Append("GearReduction"), name => Assert.True(PropertyTable.Has(name), name));
        PropertyBag shown = ClientSession.ItemProperties(new ItemStack { Name = Sword, Amount = 1, Bonus = Only(GearEffects.Damage, 5) }, 1);
        Assert.Equal(5, shown.Int(GearEffects.Damage));
    }

    [ClientInstallFact]
    public async Task Bots_weigh_the_effects_but_a_clearly_better_piece_wins()
    {
        await using EmbeddedServer server = await BotServerAsync();
        BotPopulation population = server.Population!;
        ActivitySimulator simulator = population.Simulator;
        lock (server.Context.World.Sync)
        {
            CharacterRecord record = population.Record(population.Bots[0])!;
            foreach (string other in BotProfession.Weapons) population.Progress.SetSkillLevel(record, other, other == "SKILL_SWORD" ? 40 : 0);
            population.Progress.EnsureBags(record);
            record.Bags![ViewId.Equipped].Clear();
            string[] swords = ItemCatalog.Names.Where(n => ItemCatalog.Number(n, "Kind") == 5 && ItemCatalog.Number(n, "AddAT") >= 30).OrderBy(n => n, StringComparer.Ordinal).ToArray();
            string[] coats = ItemCatalog.Names.Where(n => RecordProgress.GearClass(n) == 2 && ItemCatalog.Number(n, "AddDF") >= 30).OrderBy(n => n, StringComparer.Ordinal).ToArray();
            Assert.True(swords.Length > 10 && coats.Length > 10);
            foreach ((string[] pieces, int gear, string stat) in new[] { (swords, 1, "AddAT"), (coats, 2, "AddDF") })
                foreach (string piece in pieces)
                {
                    int own = ItemCatalog.Number(piece, stat);
                    if (!GearEffects.Any(piece, null)) Assert.Equal(own, simulator.GearWorth(record, piece, null, gear)); // the order of ordinary gear stays
                    double all = simulator.GearWorth(record, piece, GearEffects.All.ToDictionary(effect => effect, _ => 1000), gear);
                    Assert.InRange(all, own + 1, own * 1.1 + 0.11);
                    double one = simulator.GearWorth(record, piece, Only(GearEffects.Damage, 1), gear);
                    Assert.InRange(one, own + 0.01, own * 1.1 + 0.11);
                    double rest = simulator.GearWorth(record, piece, Only(GearEffects.HpRecovery, 50), gear);
                    double plain = simulator.GearWorth(record, piece, null, gear); // some finds of the roads have effects of their own
                    Assert.InRange(rest, plain + 0.01, plain + 0.99); // breaks a tie, no more
                }
            // a ceiling the hat has filled already leaves the coat nothing to add
            string hat = ItemCatalog.Names.First(n => RecordProgress.GearClass(n) == 3);
            record.Bags![ViewId.Equipped][3] = new ItemStack { Name = hat, Amount = 1, Bonus = Only(GearEffects.Reduction, 10) };
            Assert.Equal(ItemCatalog.Number(coats[0], "AddDF"), simulator.GearWorth(record, coats[0], Only(GearEffects.Reduction, 10), 2));
        }
    }

    [Fact]
    public void A_better_copy_tells_the_client_its_stops_and_counts_its_points_once()
    {
        const string ring = "OVR11820";
        ItemStack copy = OverlandFinds.GearCopy(ring, 15, Context.Data.PriceOf(ring));
        PropertyBag bag = ClientSession.ItemProperties(copy, 0), plain = ClientSession.ItemProperties(new ItemStack { Name = ring, Amount = 1 }, 0);
        Assert.Equal(15, Convert.ToInt32(bag["ExpeditionStops"]));
        Assert.False(plain.ContainsKey("ExpeditionStops"));
        Assert.NotEmpty(copy.Bonus!);
        foreach ((string stat, int points) in copy.Bonus!) Assert.Equal(ItemCatalog.Number(ring, stat) + points, Convert.ToDouble(bag[stat]));
        Assert.Equal("Ring", bag["GoodsType"]);
    }

    [Fact]
    public void The_words_stand_in_every_language_and_find_their_way_back()
    {
        foreach (string language in new[] { "de", "es", "fr", "tr", "zh" })
        {
            Dictionary<string, string> table = FlatJson.Parse(File.ReadAllText(Path.Combine(TestEnvironment.RepositoryRoot, "data", "i18n", language, "client-ui.json")));
            foreach (string text in GearPoints.Texts.Append("Your gear takes {0} % off every blow against you.").Append("From an expedition of {0} stops: better made, all included above."))
                Assert.True(table.TryGetValue(text, out string? own) && own != text && own.Contains("{0}"), language + ": " + text);
        }
        Assert.Equal(GearEffects.All, GearPoints.Effects.Select(effect => effect.Key));
        Assert.Contains("ordinary blows", GearPoints.Say(GearEffects.Critical, 3, text => text));
        Assert.Contains("ordinary blows", GearPoints.Say(GearEffects.Damage, 3, text => text));
        string label = ItemQuality.Label(Sword, new Dictionary<string, int> { ["AddAT"] = 2, [GearEffects.Reduction] = 5, [GearEffects.Damage] = 3 }, 0, 0);
        Assert.Equal("Fine work, +2 attack, damage taken -5 %, damage dealt +3 % (ordinary blows)", label);
        Assert.Equal("[damage taken -5 %]", GearPoints.Translate("damage taken -5 %", text => "[" + text + "]"));
        Assert.Null(GearPoints.Translate("worn 60 %", text => text));
        Assert.Equal(["damage taken -5 %"], GearPoints.EffectLines(stat => stat == GearEffects.Reduction ? 5 : 0, text => text));
    }

    // ---------------------------------------------------------------- helpers

    private static Dictionary<string, int> Only(string effect, int points) => new() { [effect] = points };

    private static string Pistol => ItemCatalog.Names.Where(n => ItemCatalog.Number(n, "Kind") == 8 && !ClientSession.TwoHanded(n) && ItemCatalog.Number(n, "AddAT") > 0 && ItemCatalog.Number(n, "NeedSkillLevel") <= 40)
        .OrderBy(n => ItemCatalog.Number(n, "AddAT")).ThenBy(n => n, StringComparer.Ordinal).First();

    /// <summary>Critical, damage, reduction, parry, the gear's own reduction: the rows of the character window.</summary>
    private static (int, int, int, int, int) Sheet(ClientSession s)
        => (s.Properties.Int("DoubleDamage"), s.Properties.Int("AddDamageScope"), s.Properties.Int("AddDamageSco0_"), s.Properties.Int("Ward"), s.Properties.Int("GearReduction"));

    /// <summary>One plain blow of a special skill (Sniping without its bonus).</summary>
    private static bool Strike(ClientSession s)
    {
        MethodInfo strike = typeof(ClientSession).GetMethod("StrikeStunt", Inner)!;
        object?[] with = strike.GetParameters().Select(p => p.HasDefaultValue ? p.DefaultValue : p.Name == "level" ? 1 : (object)"").ToArray();
        return (bool)strike.Invoke(s, with)!;
    }

    /// <summary>Sword and Shooting 40, no special skills, a Cutlass and plain clothes.</summary>
    private ClientSession Ready(string account)
    {
        ClientSession s = World.Sessions.Single(x => x.Name == account);
        foreach (string skill in new[] { "SKILL_SWORD", "SKILL_SHOT" })
        {
            if (!s.Character.AdvancedSkills.Contains(skill)) s.Character.AdvancedSkills.Add(skill);
            Research070Helpers.SetSkill(Context, s, skill, 40);
        }
        s.Character.UniqueSkills.Clear();
        s.Bags[ViewId.Equipped].Clear();
        s.Bags[ViewId.Equipped][1] = new ItemStack { Name = Sword, Amount = 1 };
        string clothes = ItemCatalog.Names.Where(n => ItemCatalog.Text(n, "WearProp") == "BodyType" && ItemCatalog.Number(n, "AddDF") > 0 && !Context.Data.Buffs.ItemSkills.ContainsKey(n))
            .OrderBy(n => ItemCatalog.Number(n, "AddDF")).ThenBy(n => n, StringComparer.Ordinal).First();
        s.Bags[ViewId.Equipped][2] = new ItemStack { Name = clothes, Amount = 1 };
        s.RefreshStats();
        s.SetHp(s.MaxHp);
        return s;
    }

    private async Task<GameClient> JoinAsync(string account)
    {
        var client = new GameClient(new GameClientOptions { Host = "127.0.0.1", ListPort = _fixture.Server!.ListPort, Account = account, Password = "secret" });
        await client.JoinAsync(account);
        Assert.True(await client.PumpUntilAsync(() => client.World.Self.MoveCount > 0, Wait), "not in the world");
        return client;
    }

    private static async Task<EmbeddedServer> BotServerAsync()
    {
        string work = TestFolders.New("geareffects");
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
}
