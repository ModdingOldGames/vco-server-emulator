using OpenVCO.Client;
using OpenVCO.Protocol;
using VoyageCentury.Core.Data;
using VoyageCentury.Core.Persistence;
using VoyageCentury.Core.Sessions;
using Xunit;

namespace OpenVCO.Integration.Tests;

/// <summary>
/// Land combat, experience and recovery rules taken from the tester's BBO live research log (docs/research/bbo-deep/land.md, research
/// checkpoint 20261221T1420Z): swing intervals, hit ratings and the hit floor, fast monsters, the Bare-handed share, the killing
/// blow's experience, dodge from the weapon skill and the flat HP / SP recovery.
/// </summary>
[Collection("server")]
public sealed class BboLandCombatTests
{
    private static readonly TimeSpan Wait = TimeSpan.FromSeconds(10);
    private readonly ServerFixture _fixture;

    public BboLandCombatTests(ServerFixture fixture) => _fixture = fixture;

    private ServerContext Context => _fixture.Server!.Context;

    private World World => Context.World;

    [Fact]
    public void Swings_hits_and_monster_blows_follow_the_live_timings()
    {
        CombatRuleSet combat = Context.Data.Rules.Combat;
        // player swing intervals stay as they were: BBO's (gun 2.06, sword 1.38, axe 1.72, falchion 1.38 s) would cut level-120
        // damage per second by 30-50 % and fail the instance balance (owner decision, docs/research/bbo-deep/land.md)
        // the character sheet: 80 + skill bare-handed and with an axe, 96 + skill with a sword, 63 + skill with a gun
        Assert.Equal(16, combat.HitBonus["SKILL_SWORD"]);
        Assert.Equal(-17, combat.HitBonus["SKILL_SHOT"]);
        Assert.Equal(64, CombatRules.HitPercent(combat, 64, 0));
        // a dodge-240 robe against hit 125: 36 of 721 blows still landed
        Assert.Equal(5, CombatRules.HitPercent(combat, 125, 240));
        // Red Fox, Bellwether and Coyote strike every 1.03 s, the rest every 2.06 s
        Assert.Equal(1000, CombatRules.MonsterAttackMilliseconds(combat, new MonsterDefinition { Name = "Red Fox" }));
        Assert.Equal(1000, CombatRules.MonsterAttackMilliseconds(combat, new MonsterDefinition { Name = "Coyote" }));
        Assert.Equal(2000, CombatRules.MonsterAttackMilliseconds(combat, new MonsterDefinition { Name = "Crab" }));
    }

    [Fact]
    public void Bare_hands_take_80_percent_and_the_killing_blow_pays_the_kill_only()
    {
        Assert.Equal(80, Context.Data.Rules.Skills.BareHandedSharePercent);
        // Turtle (0.70: 20 HP, KillExp 196): a 5-point blow pays 49, the blow that kills pays nothing by itself (CreditKill pays
        // the 196); BBO doubled both HP and kill EXP and paid 48 and 392
        var turtle = new MonsterDefinition { Name = "Turtle", Hp = 20, KillExp = 196 };
        Assert.Equal(49, ClientSession.BlowExperience(turtle, 5, 20, 10));
        Assert.Equal(0, ClientSession.BlowExperience(turtle, 5, 2, 10));
        Assert.Equal(0, ClientSession.BlowExperience(turtle, 2, 2, 10));
    }

    [Fact]
    public void Recovery_is_a_flat_point_every_few_seconds()
    {
        CharacterRules body = Context.Data.Rules.Character;
        // BBO: 1 HP every 3.0 s and 1 SP every 5.0 s whatever the maximum (max HP 130-5,772 alike), 150 % while sitting;
        // Reborn recovers twice as fast (owner decision 2026-12-21): 1 HP / 1.5 s, 1 SP / 2.5 s
        Assert.Equal(1500, body.HpRegenerationMilliseconds);
        Assert.Equal(2500, body.SpRegenerationMilliseconds);
        Assert.Equal(4.0, body.HpPerTick(130), 6);
        Assert.Equal(4.0, body.HpPerTick(5772), 6);
        Assert.Equal(2.4, body.SpPerTick(200), 6);
        Assert.Equal(150, body.RestRegenerationPercent);
        var old = new CharacterRules { HpRegenerationMilliseconds = 0, SpRegenerationMilliseconds = 0 };
        Assert.Equal(10, old.HpPerTick(200));
    }

    [Client070InstallFact]
    public async Task A_session_dodges_with_its_weapon_skill_and_recovers_flat_points()
    {
        const string account = "bbolandiri";
        using var client = new GameClient(new GameClientOptions
        {
            Host = "127.0.0.1", ListPort = _fixture.Server!.ListPort, Account = account, Password = "secret", ClientVersion = ProtocolVersion.V070,
        });
        await client.JoinAsync(account);
        Assert.True(await client.PumpUntilAsync(() => client.World.Self.MoveCount > 0 && Find(account) != null, Wait), "not in the world");
        lock (World.Sync)
        {
            ClientSession s = Find(account)!;
            Research070Helpers.SetSkill(Context, s, "SKILL_SWORD", 4);
            Research070Helpers.SetSkill(Context, s, "SKILL_HAND", 6);
            s.Character.Bags ??= [];
            // a Cutlass (AddAT 4) in hand, nothing else worn
            s.Character.Bags[ViewId.Equipped] = new Dictionary<int, ItemStack> { [4] = new ItemStack { Name = "IDName00000347", Amount = 1 } };
            s.RefreshStats();
            Assert.Equal("SKILL_SWORD", s.FightingSkill());
            // as the tester with a sword at 4 and Bare-handed at 6-7 (her dodge 9 = the dress's 5 + 4): dodge 4, hit 100 (80 + 4 + 16)
            Assert.Equal(4, s.Properties.Int("DodgeRatio"));
            Assert.Equal(100, s.Properties.Int("HitRatio"));

            // one 6 s tick: 4 HP and 2.4 SP (the fraction carries), at any max HP
            s.SetHp(1);
            s.SetSp(1);
            s.Regenerate();
            Assert.Equal(5, s.Hp);
            Assert.Equal(3, s.Sp);
            s.Regenerate();
            Assert.Equal(9, s.Hp);
            Assert.Equal(5, s.Sp);
            s.Regenerate();
            s.Regenerate();
            s.Regenerate();
            Assert.Equal(21, s.Hp);
            Assert.Equal(13, s.Sp); // 5 ticks x 2.4 = 12
        }
    }

    private ClientSession? Find(string account)
    {
        lock (World.Sync) return World.Sessions.LastOrDefault(s => s.InWorld && s.Name.Equals(account, StringComparison.OrdinalIgnoreCase));
    }
}
