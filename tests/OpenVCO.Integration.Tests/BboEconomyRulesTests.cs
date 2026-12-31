using VoyageCentury.Core.Data;
using VoyageCentury.Core.Sessions;
using Xunit;

namespace OpenVCO.Integration.Tests;

/// <summary>
/// The economy, crafting and gathering rules matched to the research character's BBO field data (checkpoint 20261221T1420Z,
/// docs/research/bbo-deep/econ.md): felling and mining succeed at least 80% on a grade the worker may collect, sowing and
/// picking wild plants always succeed, Ore / Lumber Study alone open a grade, a failed stroke gives no work EXP, and the
/// Compose timer of processing and alchemy drops to 2 s at level 4 and 1 s at level 6. Owner rule: gathering never gets
/// slower than it was, so every chance is at least the old one.
/// </summary>
[Collection("server")]
public sealed class BboEconomyRulesTests
{
    private readonly ServerFixture _fixture;

    public BboEconomyRulesTests(ServerFixture fixture) => _fixture = fixture;

    /// <summary>The old chance (60% at the grade's skill, +4% a level, at most 95%), for the never-slower check.</summary>
    private static int OldChance(int skill, int grade) => Math.Clamp(60 + 4 * (skill - 1 - (grade - 1) * 10), 0, 95);

    [Fact]
    public void Felling_and_mining_succeed_at_least_80_percent_and_never_less_than_before()
    {
        var rules = new GatheringRules();
        foreach (string skill in new[] { "SKILL_LUMBER", "SKILL_MINING" })
        {
            // BBO: ~80% at every level 1-17 (1,085 strokes); the old rule gave 60% at the grade's first level
            Assert.Equal(80, rules.Chance(1, 1, skill));
            Assert.Equal(80, rules.Chance(8, 2, skill));
            Assert.Equal(80, rules.Chance(13, 3, skill));
            // past the floor the old climb still holds, up to 97% (BBO: 96.3 and 97.7% of the best workers' strokes, docs/bbo-ingest-1229.md)
            Assert.Equal(88, rules.Chance(8, 1, skill));
            Assert.Equal(97, rules.Chance(30, 1, skill));
            for (int level = 1; level <= 120; level++)
            for (int grade = 1; grade <= 10; grade++)
                Assert.True(rules.Chance(level, grade, skill) >= OldChance(level, grade), $"{skill} {level} grade {grade} slower than before");
        }
    }

    [Fact]
    public void Sowing_and_picking_always_succeed_and_fishing_keeps_its_formula()
    {
        var rules = new GatheringRules();
        // BBO: 113 sowings and 28 wild picks, none failed
        for (int level = 1; level <= 60; level++) Assert.Equal(100, rules.Chance(level, 1, "SKILL_PLANTING"));
        // no BBO fishing sample: the old formula
        for (int level = 1; level <= 60; level++)
        for (int grade = 1; grade <= 5; grade++)
            Assert.Equal(OldChance(level, grade), rules.Chance(level, grade, "SKILL_HALIEUTICS"));
    }

    [Fact]
    public void Study_alone_opens_an_ore_or_log_grade_and_fishing_still_needs_the_skill()
    {
        var rules = new GatheringRules();
        // BBO: Iron Ore at Mining 8 and Level 2 logs at Timber-felling 9 right after Study 2; Copper / Level 3 at 13 / 15 after Study 3
        Assert.True(rules.CanCollect(2, 7, 2, 3));
        Assert.True(rules.CanCollect(3, 13, 3, 3));
        Assert.False(rules.CanCollect(2, 30, 1, 3));   // study 1: grade 2 stays closed
        Assert.False(rules.CanCollect(4, 30, 4, 3));   // the Inferior tool still caps at 3
        // fishing has no study (int.MaxValue): grade 2 at skill 11 as before
        Assert.False(rules.CanCollect(2, 10, int.MaxValue, 10));
        Assert.True(rules.CanCollect(2, 11, int.MaxValue, 10));
        rules.StudyOpensGrade = false;
        Assert.False(rules.CanCollect(2, 7, 2, 3));
    }

    [Fact]
    public void A_failed_stroke_gives_no_work_experience()
    {
        var rules = new GatheringRules();
        // BBO: 232 failed felling and mining strokes moved no counter
        Assert.Equal(0, rules.FailureExperience(1584));
        rules.FailureExperiencePercent = 25;
        Assert.Equal(396, rules.FailureExperience(1584));
    }

    [Fact]
    public void The_prompt_for_an_advanced_resource_is_the_BBO_line()
        => Assert.Equal("Your collection level is too low, and you are not able to collect any advanced resources.", ClientSession.AdvancedResourceMessage);

    [Fact]
    public void Processing_and_alchemy_speed_up_with_level_but_never_take_longer_than_the_recipe()
    {
        var rules = new RecipeRules();
        var timber = new RecipeDefinition { Name = "IDName00003846", Category = "SKILL_LUMBER", Seconds = 3 };
        // BBO 10 / 5 / 3 s at levels 1-3 are slower than our 3 s: ours stays
        Assert.Equal(3000, rules.CraftMilliseconds(timber, 1));
        Assert.Equal(3000, rules.CraftMilliseconds(timber, 3));
        // BBO 2 s at 4-5 and 1 s from 6 (Pig Iron, Timber, Low-level Healing Potion)
        Assert.Equal(2000, rules.CraftMilliseconds(timber, 4));
        Assert.Equal(2000, rules.CraftMilliseconds(timber, 5));
        Assert.Equal(1000, rules.CraftMilliseconds(timber, 6));
        Assert.Equal(1000, rules.CraftMilliseconds(timber, 60));
        var potion = new RecipeDefinition { Name = "IDName00003637", Category = "SKILL_ALCHEMY", Seconds = 3 };
        Assert.Equal(1000, rules.CraftMilliseconds(potion, 11));
        // no BBO timer for foundry: the recipe time
        var gun = new RecipeDefinition { Name = "IDName00003541", Category = "SKILL_FOUNDRY", Seconds = 5 };
        Assert.Equal(5000, rules.CraftMilliseconds(gun, 40));
    }

    /// <summary>
    /// Strokes in an hour of felling at one stroke per interval: the worker strokes while he has the SP, otherwise sits down
    /// until his SP is full again (as the harvest autopilot does). Regeneration ticks every RegenerationSeconds.
    /// </summary>
    private static int StrokesPerHour(CharacterRules body, GatheringRules gathering, int maxSp)
    {
        const int step = 100;   // ms
        double sp = maxSp, carry = 0;
        long nextStroke = 0, nextTick = body.RegenerationSeconds * 1000L;
        bool sitting = false;
        int strokes = 0;
        for (long t = 0; t < 3_600_000; t += step)
        {
            if (t >= nextTick)
            {
                nextTick += body.RegenerationSeconds * 1000L;
                carry += body.SpPerTick(maxSp) * (sitting ? body.RestRegenerationPercent / 100.0 : 1);
                int whole = (int)Math.Floor(carry + 1e-9);
                carry -= whole;
                sp = Math.Min(maxSp, sp + whole);
                if (sitting && sp >= maxSp) sitting = false;
            }
            if (sitting || t < nextStroke) continue;
            if (sp < gathering.SpCost) { sitting = true; continue; }
            sp -= gathering.SpCost;
            strokes++;
            nextStroke = t + gathering.Interval("SKILL_LUMBER");
        }
        return strokes;
    }

    [Fact]
    public void Felling_at_4_SP_with_doubled_regeneration_is_no_slower_than_before()
    {
        // before: 2 SP a stroke, 5 % of max SP every 6 s standing (the old permille rule), 3x sitting
        var oldBody = new CharacterRules { HpRegenerationMilliseconds = 0, SpRegenerationMilliseconds = 0, HpRegenerationPercentPerSecond = 0, SpRegenerationPercentPerSecond = 0, RestRegenerationPercent = 300 };
        var oldGathering = new GatheringRules { SpCost = 2 };
        // now: 4 SP a stroke (BBO) against the current regeneration rule (owner: twice BBO's 1 SP / 5.0 s standing, 3.33 s
        // sitting); whatever form that rule takes, a worker at BaseSp must keep his strokes an hour
        var body = new CharacterRules();
        var gathering = new GatheringRules();
        Assert.Equal(4, gathering.SpCost);
        foreach (int maxSp in new[] { 100, 200, 500 })
        {
            int before = StrokesPerHour(oldBody, oldGathering, maxSp), now = StrokesPerHour(body, gathering, maxSp);
            Assert.True(now >= before, $"max SP {maxSp}: {now} strokes an hour, was {before}");
            Assert.Equal(300, now);   // one every 12 s for the whole hour: the worker never has to sit
        }
        // BBO's own regeneration (1 SP every 5 s) would make him sit: fewer strokes, the reason for the doubling
        var bboBody = new CharacterRules { HpRegenerationMilliseconds = 3000, SpRegenerationMilliseconds = 5000, HpRegenerationPercentPerSecond = 0, SpRegenerationPercentPerSecond = 0 };
        Assert.True(StrokesPerHour(bboBody, gathering, 100) < 300);
    }

    [Fact]
    public void Trade_goods_sell_at_BBO_multipliers_away_from_producers_and_half_price_at_home()
    {
        var market = new MarketRules();
        Assert.Equal(50, market.SellBackPercent);   // BBO 32-71 %, mean 48 % (18 pairs)
        // BBO: 1.2x at ~100 map units (Olive Istanbul -> Athens 24 -> 32) to 2-4x at ~230 (Banana Athens -> Tripoli 4.3x)
        Assert.InRange(100 + market.PremiumPercent(99f), 150, 190);
        Assert.InRange(100 + market.PremiumPercent(230f), 250, 290);
        Assert.Equal(330, market.PremiumPercent(1500f));   // the cap: BBO's highest seen, 4.27x
        Assert.Equal(market.PremiumBasePercent, market.PremiumPercent(null));
    }

    [Fact]
    public void Special_skills_cost_BBO_prices()
    {
        var skills = new SkillRules();
        Assert.Equal(200, skills.StuntPrice(1));
        Assert.Equal(2700, skills.StuntPrice(2));
        Assert.Equal(20200, skills.StuntPrice(3));
        Assert.Equal(200 + 2500 * 27, skills.StuntPrice(4));   // the same curve past the observed three [estimate]
        Assert.Equal(200 + 2500 * 729, skills.StuntPrice(10));
    }

    [ClientInstallFact]
    public void Generated_market_and_rules_files_carry_the_owner_decisions()
    {
        var settings = _fixture.Server!.Settings;
        GameplayData gameplay = GameplayData.For(settings);
        Assert.Equal(50, gameplay.Market.SellBackPercent);
        Assert.Equal(700, gameplay.Market.PremiumPer1000Percent);
        Assert.Equal(330, gameplay.Market.PremiumMaxPercent);
        var rules = _fixture.Server.Context.Data.Rules;
        Assert.Equal(new[] { 200, 2700, 20200 }, rules.Skills.StuntPrices);
        // recruits 150 (half BBO's 300), treatment 75 at the docks and 37 at a tavern (half BBO's 150, tavern cheaper)
        Assert.Equal(150, SeaNpcs.Load(settings).Rules.SailorPrice);
    }

    [ClientInstallFact]
    public void The_generated_rules_keep_the_BBO_defaults()
    {
        var settings = _fixture.Server!.Settings;
        GatheringRules gathering = GameplayData.For(settings).Gathering;
        Assert.Equal(80, gathering.MinChancePercent);
        Assert.True(gathering.StudyOpensGrade);
        Assert.Equal(0, gathering.FailureExperiencePercent);
        Assert.Equal(12000, gathering.CooldownMilliseconds);   // never slower: ours stays 12.0 s (BBO 12.4 s)
        Assert.Equal(4, gathering.SpCost);                     // BBO's 4 SP (owner decision), with regeneration at twice BBO's
        RecipeBook book = RecipeBook.For(settings);
        Assert.Equal(1000, book.Rules.CraftMilliseconds(book.ByName["IDName00003823"], 7));   // Pig Iron at Mining 7
        Assert.Equal(1000, book.Rules.CraftMilliseconds(book.ByName["IDName00003846"], 7));   // Level 1 Timber
        Assert.Equal(1000, book.Rules.CraftMilliseconds(book.ByName["IDName00003637"], 6));   // Low-level Healing Potion
        Assert.Equal(3, book.ByName["IDName00003823"].Ingredients.Single().Amount);           // 3 Impure Mineral per Pig Iron
        Assert.Equal(3, book.ByName["IDName00003846"].Ingredients.Single().Amount);           // 3 Level 1 logs per Timber
    }
}
