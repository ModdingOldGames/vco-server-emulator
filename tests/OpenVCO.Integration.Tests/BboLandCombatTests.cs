using OpenVCO.Client;
using OpenVCO.Protocol;
using VoyageCentury.Core.Data;
using VoyageCentury.Core.Persistence;
using VoyageCentury.Core.Sessions;
using Xunit;

namespace OpenVCO.Integration.Tests;

/// <summary>
/// Land combat, experience and recovery rules taken from the research character's BBO live research log (docs/research/bbo-deep/land.md, research
/// checkpoint 20261221T1420Z): swing intervals, hit ratings and the hit floor, fast monsters, the Bare-handed share, the killing
/// blow's experience, dodge from the weapon skill, attack without the weapon skill up to level 11, early damage and the HP / SP
/// recovery (twice BBO's, owner decision 2026-12-21).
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
        // 731 gun, 215 sword, 523 axe and 1,223 falchion intervals between two plain swings (medians 2.06 / 1.38 / 1.72 / 1.38 s);
        // bare hands (not logged) swing as the light blades
        Assert.Equal(2100, combat.AttackMilliseconds["SKILL_SHOT"]);
        Assert.Equal(1400, combat.AttackMilliseconds["SKILL_SWORD"]);
        Assert.Equal(1700, combat.AttackMilliseconds["SKILL_AXE"]);
        Assert.Equal(1400, combat.AttackMilliseconds["SKILL_FALCHION"]);
        Assert.Equal(1400, combat.AttackMilliseconds["SKILL_HAND"]);
        // the character sheet: 80 + skill bare-handed and with an axe, 96 + skill with a sword, 63 + skill with a gun
        Assert.Equal(16, combat.HitBonus["SKILL_SWORD"]);
        Assert.Equal(-17, combat.HitBonus["SKILL_SHOT"]);
        Assert.Equal(64, CombatRules.HitPercent(combat, 64, 0));
        // a dodge-240 robe against hit 125: 36 of 721 blows still landed
        Assert.Equal(5, CombatRules.HitPercent(combat, 125, 240));
        // Red Fox, Bellwether and Coyote strike every 1.03 s, the rest every 2.06 s in BBO (the set intervals 1000 / 2000)
        Assert.Equal(1000, combat.MonsterAttackMillisecondsByName["Red Fox"]);
        Assert.Equal(1000, combat.MonsterAttackMillisecondsByName["Coyote"]);
        Assert.Equal(2000, combat.MonsterAttackMilliseconds);
        // ours: the live pace players had on a quiet computer (Combat.MonsterLivePace, measured 27/28 Dec): 1000 -> 1400, 2000 -> 2500;
        // an enemy with its own BlowEveryMs (expeditions) keeps it exactly
        Assert.Equal(1400, CombatRules.MonsterAttackMilliseconds(combat, new MonsterDefinition { Name = "Red Fox" }));
        Assert.Equal(1400, CombatRules.MonsterAttackMilliseconds(combat, new MonsterDefinition { Name = "Coyote" }));
        Assert.Equal(2500, CombatRules.MonsterAttackMilliseconds(combat, new MonsterDefinition { Name = "Crab" }));
        Assert.Equal(2000, CombatRules.MonsterAttackMilliseconds(combat, new MonsterDefinition { Name = "Crab", BlowEveryMs = 2000 }));
    }

    [Fact]
    public void The_weapon_skill_adds_no_attack_up_to_level_11_and_early_blows_hit_as_in_BBO()
    {
        CombatRuleSet combat = Context.Data.Rules.Combat;
        Assert.Equal(2, combat.BaseAttack);
        Assert.Equal(0, combat.SkillAttack(1));
        Assert.Equal(0, combat.SkillAttack(11));
        Assert.Equal(1, combat.SkillAttack(12));
        // level 120: 2 + 109 x 1.1 = 121, the attack the old 1 + 120 gave
        Assert.Equal(121, combat.BaseAttack + combat.SkillAttack(120));
        MonsterDefinition Mob(string name) => Context.Data.Monsters.Values.Where(m => m.Name == name).OrderBy(m => m.Id).First();
        double Blow(int addAt, string monster) => Math.Max(1, CombatRules.Raw(combat, combat.BaseAttack + addAt, Mob(monster).Defence));
        // BBO means (BBO live, research checkpoint 20261221T1420Z): Short Gun (AddAT 7) on a Crab 4.48 (n=56), on a Red Fox 4.47
        // (n=247); Cutlass (4) on a Pheasant or Hedgehog 2.0 (n=127); falchion (5) on a Pheasant 2.82 (n=65); bare hands 1
        Assert.InRange(Blow(7, "Crab"), 4.0, 5.0);
        Assert.InRange(Blow(7, "Red Fox"), 3.8, 5.0);
        Assert.InRange(Blow(4, "Pheasant"), 1.7, 2.5);
        Assert.InRange(Blow(4, "Hedgehog"), 1.7, 2.5);
        Assert.InRange(Blow(5, "Pheasant"), 2.3, 3.2);
        Assert.Equal(1, Blow(0, "Red Fox"));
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
    public void Recovery_is_twice_BBO_flat_or_a_share_of_the_maximum_whichever_is_larger()
    {
        CharacterRules body = Context.Data.Rules.Character;
        // BBO: 1 HP every 3.005 s at the research character's max HP (harmonic mean 396.6) and 1 SP every 4.998 s at max SP 210.9, 150 % sitting;
        // Reborn: twice that, the larger of a flat 1 HP / 1.5 s (1 SP / 2.5 s) and the same rate as a share of the maximum
        // (owner decision 2026-12-21)
        Assert.Equal(1500, body.HpRegenerationMilliseconds);
        Assert.Equal(2500, body.SpRegenerationMilliseconds);
        Assert.Equal(0.1678, body.HpRegenerationPercentPerSecond, 6);
        Assert.Equal(0.1897, body.SpRegenerationPercentPerSecond, 6);
        Assert.Equal(150, body.RestRegenerationPercent);
        // at the research character's maxima: one point every 1.50 s and 2.50 s, twice BBO's
        Assert.InRange(6.0 / body.HpPerTick(397), 1.49, 1.51);
        Assert.InRange(6.0 / body.SpPerTick(211), 2.49, 2.51);
        // below the break-even the flat floor: 4 HP and 2.4 SP a 6 s tick (a starting character)
        Assert.Equal(4.0, body.HpPerTick(130), 6);
        Assert.Equal(2.4, body.SpPerTick(150), 6);
        // a level-120 body (5,000 HP): the share, 50 HP a tick (it was 250 at 5 % / 6 s)
        Assert.Equal(50.34, body.HpPerTick(5000), 2);
        // neither rule set: the old permille share
        Assert.Equal(10, new CharacterRules { HpRegenerationPercentPerSecond = 0, HpRegenerationMilliseconds = 0 }.HpPerTick(200));
    }

    [Client070InstallFact]
    public async Task A_session_dodges_with_its_weapon_skill_and_recovers_a_share_of_its_maximum()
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
            // as the research character with a sword at 4 and Bare-handed at 6-7 (her dodge 9 = the dress's 5 + 4): dodge 4, hit 100 (80 + 4 + 16)
            Assert.Equal(4, s.Properties.Int("DodgeRatio"));
            Assert.Equal(100, s.Properties.Int("HitRatio"));
            // attack 2 + the Cutlass's 4: the sword level adds nothing yet (the research character's AT stayed 5 + AddAT up to skill 11)
            Assert.Equal(6, s.Properties.Int("AT"));
            Research070Helpers.SetSkill(Context, s, "SKILL_SWORD", 20);
            s.RefreshStats();
            Assert.Equal(2 + 9 * 110 / 100 + 4, s.Properties.Int("AT"));

            // five 6 s ticks, the fractions carried: 5 x the tick's amount (flat floor or share, the larger)
            CharacterRules body = Context.Data.Rules.Character;
            s.SetHp(1);
            s.SetSp(1);
            for (int i = 0; i < 5; i++) s.Regenerate();
            Assert.Equal(1 + (int)Math.Floor(5 * body.HpPerTick(s.MaxHp) + 1e-9), s.Hp);
            Assert.Equal(1 + (int)Math.Floor(5 * body.SpPerTick(s.MaxSp) + 1e-9), s.Sp);

            // no standing recovery in a fight (owner decision 2026-12-21): a blow dealt or taken pauses it for 8 s, then it resumes
            Assert.Equal(8, body.CombatRegenPauseSeconds);
            s.SetHp(1);
            s.SetSp(1);
            s.MarkInCombat();
            Assert.True(s.InCombat);
            for (int i = 0; i < 5; i++) s.Regenerate();
            Assert.Equal((1, 1), (s.Hp, s.Sp));
            GameClock.Advance(TimeSpan.FromSeconds(body.CombatRegenPauseSeconds + 0.5));
            Assert.False(s.InCombat);
            s.Regenerate();
            Assert.True(s.Hp > 1 && s.Sp > 1, $"recovery did not resume after the fight: HP {s.Hp}, SP {s.Sp}");
        }
    }

    private ClientSession? Find(string account)
    {
        lock (World.Sync) return World.Sessions.LastOrDefault(s => s.InWorld && s.Name.Equals(account, StringComparison.OrdinalIgnoreCase));
    }
}
