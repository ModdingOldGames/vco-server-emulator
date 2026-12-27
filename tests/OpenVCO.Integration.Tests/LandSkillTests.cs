using OpenVCO.Client;
using OpenVCO.Protocol;
using VoyageCentury.Core.Data;
using VoyageCentury.Core.Persistence;
using VoyageCentury.Core.Sessions;
using Xunit;

namespace OpenVCO.Integration.Tests;

/// <summary>Land special skills as a player uses them: the F key's message, the values of the character window, the end of the state.</summary>
[Collection("server")]
public sealed class LandSkillTests
{
    private static readonly TimeSpan Wait = TimeSpan.FromSeconds(10);
    private readonly ServerFixture _fixture;

    public LandSkillTests(ServerFixture fixture) => _fixture = fixture;

    private World World => _fixture.Server!.Context.World;

    [Theory]
    [InlineData(6, 2, 7)] // Launch Stab level 1 with an Old Cutlass: was 6
    [InlineData(6, 20, 8)]
    [InlineData(50, 2, 51)]
    [InlineData(100, 20, 120)]
    [InlineData(0, 20, 0)]
    [InlineData(6, 0, 6)]
    public void A_skill_bonus_is_not_lost_to_whole_numbers(int value, int percent, int raised) => Assert.Equal(raised, CombatRules.Raised(value, percent));

    [Theory]
    [InlineData(2, 2, 1)] // the openers' reductions already took at least 1
    [InlineData(50, 2, 49)]
    [InlineData(0, 20, 0)]
    public void A_skill_reduction_takes_at_least_one(int value, int percent, int left) => Assert.Equal(left, CombatRules.Reduced(value, percent));

    [Theory]
    [InlineData(161, 115, 19, 137)] // an ordinary monster of level 59: the whole gain
    [InlineData(161, 115, 255, 52)] // a boss: 61 without the limit, 35 without Launch Stab
    [InlineData(115, 115, 255, 35)]
    public void Launch_Stab_gains_no_more_against_a_strong_defence(int raised, int plain, int defence, int damage)
    {
        var rules = new CombatRuleSet { DefenceOffset = 9, DamagePercent = 100, DamageSpreadPercent = 0, LaunchStabDefencePercent = 20 };
        Assert.Equal(damage, CombatRules.RaisedDamage(rules, raised, plain, defence));
    }

    [ClientInstallTheory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Sword_Dance_misses_a_target_that_dodges_only_when_the_rule_says_so(bool canMiss)
    {
        string account = canMiss ? "skilldancea" : "skilldanceb";
        using GameClient client = await JoinAsync(account);
        ClientSession s = SessionOf(account);
        CombatRuleSet rules = _fixture.Server!.Context.Data.Rules.Combat;
        (int floor, bool rule) = (rules.HitFloorPercent, rules.SwordDanceCanMiss);
        MonsterDefinition beast = null!;
        try
        {
            MonsterState state;
            lock (World.Sync)
            {
                Research070Helpers.SetSkill(_fixture.Server!.Context, s, "SKILL_SWORD", 40);
                Research070Helpers.SetSkill(_fixture.Server!.Context, s, "SKILL_LEECHCRAFT", 40);
                Arm(s, "US_SWORD4");
                (rules.HitFloorPercent, rules.SwordDanceCanMiss) = (0, canMiss);
                beast = MonsterBeside(_fixture.Server!.Context, s, 899_100_002);
                beast.Dodge = 100_000;
                state = World.Monster(beast, s.Copy);
                state.Hp = 1000;
                s.SetSp(s.MaxSp);
                s.CombatTarget = beast.Id;
            }
            int sp = s.Sp;
            client.UseSkill(0);
            Assert.True(await client.PumpUntilAsync(() => { lock (World.Sync) return s.Sp < sp; }, Wait), $"the skill was not used, SP {sp}");
            lock (World.Sync) Assert.Equal(canMiss, state.Hp == 1000);
        }
        finally
        {
            lock (World.Sync)
            {
                (rules.HitFloorPercent, rules.SwordDanceCanMiss) = (floor, rule);
                if (beast != null) _fixture.Server!.Context.Data.Monsters.Remove(beast.Id);
            }
        }
    }

    [ClientInstallFact]
    public async Task Launch_Stab_at_level_1_shows_in_the_character_window_and_ends() => await LaunchStabAsync("launchstabone", enhanced: false, raised: 8);

    [ClientInstallFact]
    public async Task Enhanced_Launch_Stab_at_level_1_shows_in_the_character_window_and_ends() => await LaunchStabAsync("launchstabtwo", enhanced: true, raised: 8);

    [ClientInstallTheory]
    [InlineData(1, 22, 18)]
    [InlineData(10, 40, 27)]
    public void Enhanced_Launch_Stab_raises_attack_less(int level, int normal, int enhanced)
    {
        CombatRuleSet rules = _fixture.Server!.Context.Data.Rules.Combat;
        Assert.Equal((normal, enhanced), (rules.LaunchStabGain(level, false), rules.LaunchStabGain(level, true)));
    }

    private async Task LaunchStabAsync(string account, bool enhanced, int raised)
    {
        using var client = new GameClient(new GameClientOptions { Host = "127.0.0.1", ListPort = _fixture.Server!.ListPort, Account = account, Password = "secret" });
        await client.JoinAsync(account);
        Assert.True(await client.PumpUntilAsync(() => client.World.Self.MoveCount > 0, Wait), "not in the world");
        lock (World.Sync)
        {
            ClientSession s = World.Sessions.Single(x => x.Name == account);
            Research070Helpers.SetSkill(_fixture.Server!.Context, s, "SKILL_SWORD", 4);
            s.Character.Bags ??= [];
            s.Character.Bags[ViewId.Equipped] = new Dictionary<int, ItemStack> { [4] = new ItemStack { Name = "IDName00000347", Amount = 1 } }; // Cutlass, AddAT 4
            s.Character.UniqueSkills.Clear();
            s.Character.UniqueSkills.Add(new UniqueSkillEntry { Key = "US_SWORD3", Level = 1 });
            if (enhanced) s.Character.UniqueSkills.Add(new UniqueSkillEntry { Key = "WORK_USKILL_XLCS", Level = 1 });
            s.SendSkillState();
            s.RefreshStats();
            s.SetSp(s.MaxSp);
        }
        Assert.True(await client.PumpUntilAsync(() => client.World.Self.Int("AT") == 6, Wait), "attack before: " + client.World.Self.Int("AT"));
        client.UseSkill(0);
        Assert.True(await client.PumpUntilAsync(() => client.World.Self.Int("AT") == raised, Wait), "attack under Launch Stab: " + client.World.Self.Int("AT"));
        lock (World.Sync) Assert.Equal(6, World.Sessions.Single(x => x.Name == account).StrikeAttack); // skill blows gain nothing
        GameClock.Advance(TimeSpan.FromSeconds(20));
        Assert.True(await client.PumpUntilAsync(() => client.World.Self.Int("AT") == 6, Wait), "attack after 20 s: " + client.World.Self.Int("AT"));
    }

    [ClientInstallFact]
    public async Task In_a_duel_a_skill_strikes_the_opponent_and_not_the_monster_beside_him()
    {
        using GameClient one = await JoinAsync("skillduelone"), two = await JoinAsync("skilldueltwo");
        ClientSession s = SessionOf("skillduelone"), foe = SessionOf("skilldueltwo");
        MonsterDefinition beast = null!;
        try
        {
            float x, z;
            lock (World.Sync)
            {
                foreach (ClientSession fighter in new[] { s, foe }) Research070Helpers.SetSkill(_fixture.Server!.Context, fighter, "SKILL_SWORD", 30);
                Arm(s, "US_SWORD1");
                (x, z) = s.Mover!.Now();
            }
            two.Say(FormattableString.Invariant($"/tp {x} {z + 1}"));
            await two.PumpUntilAsync(() => false, TimeSpan.FromMilliseconds(500));
            one.Command("Duel skilldueltwo");
            await one.PumpUntilAsync(() => false, TimeSpan.FromMilliseconds(500));
            lock (World.Sync) { foe.AnswerDuel(true); beast = MonsterBeside(_fixture.Server!.Context, s, 899_100_001); }
            Assert.True(await one.PumpUntilAsync(() => { lock (World.Sync) return s.MayAttackPlayer(foe, out _); }, Wait), "no duel");
            await StrikesFollowTheTargetAsync(one, s, foe, beast, World);
        }
        finally { lock (World.Sync) if (beast != null) _fixture.Server!.Context.Data.Monsters.Remove(beast.Id); }
    }

    /// <summary>The skill strikes the player while he is the target (also after a step back), the monster once that is.</summary>
    internal static async Task StrikesFollowTheTargetAsync(GameClient client, ClientSession s, ClientSession foe, MonsterDefinition beast, World world)
    {
        MonsterState state;
        lock (world.Sync) state = world.Monster(beast, s.Copy);
        async Task CastAsync(Action aim)
        {
            const System.Reflection.BindingFlags inner = System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic;
            lock (world.Sync)
            {
                // the cooldown of the last one is over, and no ordinary swing gets in between
                ((System.Collections.IDictionary)typeof(ClientSession).GetField("_skillReady", inner)!.GetValue(s)!).Clear();
                typeof(ClientSession).GetField("_nextAttackAt", inner)!.SetValue(s, GameClock.TickCount64 + 600_000);
                state.Hp = 1000;
                s.SetHp(s.MaxHp); foe.SetHp(foe.MaxHp); s.SetSp(s.MaxSp);
                aim();
            }
            int sp = s.Sp;
            client.UseSkill(0);
            Assert.True(await client.PumpUntilAsync(() => { lock (world.Sync) return s.Sp < sp; }, Wait), "the skill was not used");
        }

        int whole = foe.MaxHp;
        int lost = 0;
        void Lost(string when) { lock (world.Sync) lost = whole - foe.Hp; Assert.True(lost > 0, when + ": the opponent lost nothing"); Assert.True(state.Hp == 1000, when + ": the monster was struck"); }
        await CastAsync(() => s.StartPlayerAutoAttack(foe));
        Lost("fighting the player");
        await CastAsync(() => { s.StartPlayerAutoAttack(foe); s.StopAutoAttack(); });
        Lost("after a step back");
        await CastAsync(() => s.StartAutoAttack(beast));
        lock (world.Sync) Assert.True(state.Hp < 1000, $"the monster chosen as the new target was not struck: target {s.AutoAttackTarget}/{s.CombatTarget}, monster {beast.Id} HP {state.Hp} of {beast.Hp} at {state.X:F1},{state.Z:F1}, player at {s.Mover!.Now()}, opponent {foe.Hp}/{whole}");
    }

    internal static void Arm(ClientSession s, string skill)
    {
        s.Character.Bags ??= [];
        s.Character.Bags[ViewId.Equipped] = new Dictionary<int, ItemStack> { [4] = new ItemStack { Name = "IDName00000347", Amount = 1 } };
        s.Character.UniqueSkills.Clear();
        s.Character.UniqueSkills.Add(new UniqueSkillEntry { Key = skill, Level = 1 });
        s.SendSkillState();
        s.RefreshStats();
    }

    /// <summary>A peaceful monster of the test's own, one step beside the player.</summary>
    internal static MonsterDefinition MonsterBeside(ServerContext context, ClientSession s, int id)
    {
        MonsterDefinition model = context.Data.Monsters.Values.Where(m => m.Boss.Length == 0 && !m.Guard).OrderBy(m => m.Id).First();
        MonsterDefinition own = System.Text.Json.JsonSerializer.Deserialize<MonsterDefinition>(System.Text.Json.JsonSerializer.Serialize(model))!;
        own.Id = id;
        own.Scene = s.Scene;
        own.Aggressive = false;
        own.Hp = 1000;
        (float x, float z) = s.Mover!.Now();
        (own.X, own.Z) = (x + 1, z);
        context.Data.Monsters[id] = own;
        MonsterState state = context.World.Monster(own, s.Copy);
        (state.X, state.Z) = (x + 1, z);
        return own;
    }

    private ClientSession SessionOf(string name) { lock (World.Sync) return World.Sessions.Single(x => x.Name == name); }

    private async Task<GameClient> JoinAsync(string account)
    {
        var client = new GameClient(new GameClientOptions { Host = "127.0.0.1", ListPort = _fixture.Server!.ListPort, Account = account, Password = "secret" });
        await client.JoinAsync(account);
        Assert.True(await client.PumpUntilAsync(() => client.World.Self.MoveCount > 0, Wait), "not in the world");
        return client;
    }
}
