using System.Text.Json;
using VoyageCentury.Core.Configuration;

namespace VoyageCentury.Core.Data;

public sealed class SkillRules
{
    public int ExperienceFactor { get; set; } = 50; // 17173 research sec3_skill_xp_curve [high] (rules.json Sources)
    public int PhaseOneCap { get; set; } = 31; // research sec3_skills_and_promotions [high] (rules.json Sources)
    public int PhaseTwoCap { get; set; } = 100; // research sec3_skills_and_promotions [high]; VKen85 Feb 2007: 99 (rules.json Sources)
    public int PromotedSkillLimit { get; set; } = 7; // 7 phase-2 skills incl. Voyage, EN 2007 (8 in CN Ch.2 Pt.2): research sec3_skills_and_promotions + Fandom [high] (rules.json Sources)
    public int FreePromotions { get; set; } = 6; // the 7th promotion costs PaidPromotionFee: research sec3_skills_and_promotions [high] (rules.json Sources)
    public int PromotionFee { get; set; }
    public int PaidPromotionFee { get; set; } = 5000000; // research sec3_skills_and_promotions + Fandom [high] (rules.json Sources)
    public string BornPromoted { get; set; } = "SKILL_NAVIGATE";
    public int TotalLevelCap { get; set; } = 1700;
    public int StuntPointsAtLearning { get; set; } = 1;
    public int LevelsPerStuntPoint { get; set; } = 4; // Sina 197911 + 17173 guide/07 [high] (rules.json Sources)
    public int StuntLevelStep { get; set; } = 6;
    public int StuntLevelOffset { get; set; } = 5;
    public int StuntLevelMax { get; set; } = 10;
    public int UltimateStuntLevelMax { get; set; } = 1;
    public int UltimateStuntSkillLevel { get; set; } = 40;
    public int LateStuntSkillLevel { get; set; } = 60;
    /// <summary>
    /// Skill Tutor price of special-skill level 1, 2, 3 ...: BBO charged 200, 2,700 and 20,200 (BBO live, 33 purchases of Ore and
    /// Lumber Study, Purchasing, Botany Study, Optimizing and Refining and others; docs/research/bbo-deep/econ.md) [bbo-live,
    /// owner decision 2026-12-21]. Was 300 x N. Levels past the list follow the curve those three fit exactly:
    /// <see cref="StuntCurveBase"/> + <see cref="StuntCurveStep"/> x (N - 1)^3 [estimate].
    /// </summary>
    public List<int> StuntPrices { get; set; } = [200, 2700, 20200];
    public int StuntCurveBase { get; set; } = 200;
    public int StuntCurveStep { get; set; } = 2500;

    /// <summary>Silver to learn special-skill level N (see <see cref="StuntPrices"/>).</summary>
    public int StuntPrice(int level)
    {
        if (level <= 0) return 0;
        if (level <= StuntPrices.Count) return StuntPrices[level - 1];
        long n = level - 1;
        return (int)Math.Min(int.MaxValue, StuntCurveBase + (long)StuntCurveStep * n * n * n);
    }
    public int TitlePrice { get; set; } = 3500; // = TitleFees[11], StrategyWiki Skills via research [high] (rules.json Sources)
    /// <summary>Skill title milestones (research sec3_skills_and_promotions, StrategyWiki "Skills", uniform across the 17
    /// skills): skill level -> silver fee and the reputation the title brings. Each milestone has its own title per skill
    /// (Data/SkillTitles.cs, the 0.70 client's title strings), applied for in order at the Skill Tutor's Title tab.</summary>
    public SortedDictionary<int, int> TitleFees { get; set; } = new() { [11] = 3500, [31] = 60000, [51] = 280000, [71] = 840000, [91] = 1800500 };
    public SortedDictionary<int, int> TitleReputation { get; set; } = new() { [11] = 35, [31] = 600, [51] = 2800, [71] = 8400, [91] = 18000 };
    /// <summary>Special-skill level N cost this x N until BBO's prices came in (2026-12-21): what a level without a record of its
    /// price counts as (ClientSession.SkillReset).</summary>
    public int OldStuntPrice { get; set; } = 300;
    /// <summary>Bare-handed Fighting gains this share of the weapon's combat experience: 80 % in BBO live (98 fights, every
    /// hit and kill 0.78-0.80 of the weapon's amount, docs/research/bbo-deep/land.md); was 160 (tristansguide ~1.6x).</summary>
    public int BareHandedSharePercent { get; set; } = 80;
    public int CombatExperiencePerDamage { get; set; } = 10;
    public int VoyageExperience { get; set; } = 50;
    public int VoyageExperienceSeconds { get; set; } = 10;
    // Index 0 = tier 1: a tenth of the later IGG wiki rates for the 2007 pace [estimate]. Rates, interpolation and era
    // caveats are in docs/ship-experience.md.
    public List<int> VoyageByTier { get; set; } = [103, 232, 371, 511, 651, 771, 891, 1011, 1130, 1250];
    public List<int> AdventureVoyageByTier { get; set; } = [309, 695, 1113, 1533, 1952, 2312, 2672, 3032, 3391, 3751];

    public (int Voyage, int Maneuver) SailingTick(ShipDefinition? ship)
    {
        if (ship == null || ship.Tier <= 0) return (VoyageExperience, ManeuverExperience);
        var rates = ship.Kind == ShipRebuildRules.Adventure ? AdventureVoyageByTier : VoyageByTier;
        int tier = Math.Min(ship.Tier, rates.Count);
        if (tier == 0) return (VoyageExperience, ManeuverExperience);
        // Maneuverability trains with the voyage (owner 2026-12-23, docs/design/quest-gaps.md "Maneuverability"): a share of the
        // tier's Voyage EXP, the adventure ship's whole (larger) adventure rate, so discovery grades and adventure tiers open at
        // about the pace Military Equipment opens the warship ladder. Only a ship under way trains it (GainVoyageExperience).
        int share = ship.Kind == ShipRebuildRules.Adventure ? AdventureManeuverSharePercent : ManeuverSharePercent;
        return (rates[tier - 1], Math.Max(ManeuverExperience * tier, (int)((long)rates[tier - 1] * share / 100)));
    }

    /// <summary>Maneuverability EXP a sailing tick of a battle or merchant ship gives, in percent of its Voyage EXP (was 5 x tier,
    /// a 3,900-hour wall to Maneuverability 31) [server choice, owner 2026-12-23].</summary>
    public int ManeuverSharePercent { get; set; } = 50;
    /// <summary>The same for an adventure ship, of its adventure Voyage EXP: the explorer's ship trains it six times faster.</summary>
    public int AdventureManeuverSharePercent { get; set; } = 100;

    public int SeaBattleExperiencePerDamage { get; set; } = 5;
    public int EloquenceExperiencePerProfit { get; set; } = 10;
    public int MedicineExperiencePerPoint { get; set; } = 5;
    public int ManeuverExperience { get; set; } = 5;
    public int StructureSharePercent { get; set; } = 80;
    /// <summary>Military Equipment EXP of the flagship, in percent of the Sea Battle EXP its captain earns (was all of it)
    /// [bbo-live: 316 of 316 pairs, owner 2026-12-25].</summary>
    public int MilitarySharePercent { get; set; } = 80;
    /// <summary>A new level of Military Equipment mends the flagship's hull and sails, not her armour [bbo-live, owner 2026-12-25].</summary>
    public bool MilitaryLevelMendsShip { get; set; } = true;
    /// <summary>Each teammate in the scene gets this share of a kill's EXP (17173 2005-07-23: +30 % a teammate [high]).</summary>
    public int PartyExperiencePercent { get; set; } = 30;

    // Less experience far below one's own level: Reborn's own addition, in no 0.70, period or BBO source (owner 2026-12-26,
    // docs/systems-070.md "Hunting far below one's level").
    /// <summary>Weapon skill level from which the rule holds; beginners never meet it.</summary>
    public int LevelGapFromLevel { get; set; } = 30;
    /// <summary>A monster this many levels below the weapon skill still pays in full.</summary>
    public int LevelGapFree { get; set; } = 8;
    /// <summary>Points of a hundred each further level takes off.</summary>
    public int LevelGapPercentPerLevel { get; set; } = 5;
    /// <summary>What is always left.</summary>
    public int LevelGapLeastPercent { get; set; } = 10;

    // Two weapons of different schools share the fighting experience: Reborn's own rule (owner 2026-12-29, docs/design/dual-wielding.md).
    /// <summary>The off hand's weapon skill gets this share, the main hand's the rest, whichever hand struck.</summary>
    public int PairSecondExperiencePercent { get; set; } = 50;
    /// <summary>A weapon skill more than this many levels below the other one's earns at most what an enemy of its own level would pay it.</summary>
    public int PairExperienceGap { get; set; } = 8;

    /// <summary>One skill's part of the experience beside a second weapon, held to an enemy of its own level when it is far below the
    /// other. What is cut off goes to nobody.</summary>
    /// <param name="ownWorth">What an ordinary monster of the skill's own level pays for its kill.</param>
    /// <param name="worth">What this enemy pays for its kill.</param>
    public long PairPart(long part, int level, int otherLevel, double ownWorth, double worth)
        => otherLevel - level > PairExperienceGap && worth > ownWorth ? (long)(part * Math.Max(0, ownWorth) / worth) : part;

    /// <summary>The share of a monster's experience a captain gets whose weapon skill stands at <paramref name="skillLevel"/>.</summary>
    public int LevelGapPercent(int skillLevel, int monsterLevel)
    {
        int over = skillLevel - Math.Max(1, monsterLevel) - LevelGapFree;
        return skillLevel < LevelGapFromLevel || over <= 0 ? 100 : Math.Clamp(100 - over * LevelGapPercentPerLevel, Math.Clamp(LevelGapLeastPercent, 0, 100), 100);
    }

    public List<int> WorkExperience { get; set; } = [792, 1781, 2854, 3929, 5004, 6052, 7017, 7921, 8789, 9618];
    public List<string> InitialSkills { get; set; } = ["SKILL_NAVIGATE", "SKILL_SEABATTLE", "SKILL_SPEECHCRAFT", "SKILL_HAND"];
    public Dictionary<string, string> GrantedStunts { get; set; } = new()
    {
        ["SKILL_MINING"] = "US_MINING2",
        ["SKILL_LUMBER"] = "US_LUMBER2",
        ["SKILL_PLANTING"] = "US_PLANTING2",
    };
    public Dictionary<string, string> GrantedTools { get; set; } = new()
    {
        ["SKILL_MINING"] = "IDName00003397",
        ["SKILL_LUMBER"] = "IDName00003400",
        ["SKILL_PLANTING"] = "IDName00003403",
        // 17173 FAQ: "learning Halieutics grants 1 free Poor Fishing Net" [high]
        ["SKILL_HALIEUTICS"] = "IDName00003395",
        // ru-forum 2007-07 craft guide: learning the weaponsmith skill "drops a sledgehammer and a recipe into the bag" [medium];
        // the sewing kit and the vessel follow the same rule [estimate].
        ["SKILL_FOUNDRY"] = "IDName00003406",
        ["SKILL_SHIPBUILDING"] = "IDName00003406", // the same hammers (Almanac 1.09, 2008); the gift follows the foundry's [estimate]
        ["SKILL_SEWING"] = "IDName00003703",
        ["SKILL_ALCHEMY"] = "IDName00003685",
    };

    public int ExperienceToNext(int level) => (int)Math.Min(int.MaxValue, (long)ExperienceFactor * (level + 1) * (level + 1) * (level + 1));

    public int StuntPoints(int skillLevel) => skillLevel <= 0 ? 0 : StuntPointsAtLearning + skillLevel / Math.Max(1, LevelsPerStuntPoint);

    public int StuntSkillLevel(int stuntLevel) => Math.Max(1, StuntLevelStep * stuntLevel - StuntLevelOffset);

    public int WorkExperienceAt(int level)
    {
        if (WorkExperience.Count == 0 || level <= 0) return 0;
        if (level <= WorkExperience.Count) return WorkExperience[level - 1];
        int last = WorkExperience[^1];
        int step = WorkExperience.Count > 1 ? last - WorkExperience[^2] : last;
        return (int)Math.Min(int.MaxValue, last + (long)step * (level - WorkExperience.Count));
    }
}

public sealed class CharacterRules
{
    public int BaseHp { get; set; } = 100; // Tristan Alexandria stats: HP 110 at creation = 100 + 10 [high] (rules.json Sources)
    public int HpPerBareHandedLevel { get; set; } = 10; // Tristan Alexandria stats [high] (rules.json Sources)
    public int BaseSp { get; set; } = 100;
    public int SpPerMedicineLevel { get; set; } = 10;
    public int SpPerSpiritStuntLevel { get; set; } = 5;
    public float BaseLoad { get; set; } = 100f;
    public int LoadPerPracticeStuntLevel { get; set; } = 5;
    public int RunLoadPercent { get; set; } = 90;
    public int RegenerationSeconds { get; set; } = 6;
    /// <summary>Share of max HP / SP a body recovers each RegenerationSeconds where no flat rate applies (monsters, the
    /// population and boss simulations' fallback); players use the flat rates below.</summary>
    public int HpRegenerationPermille { get; set; } = 50;
    public int SpRegenerationPermille { get; set; } = 50;
    /// <summary>
    /// A player recovers this share of his max HP a second, standing: twice BBO's rate (owner decision 2026-12-21). BBO gave
    /// +1 HP every 3.005 s standing (311 ticks, docs/research/bbo-deep/land.md) at the research character's max HP of 320-612 (harmonic mean
    /// 396.6; the 5,752-5,772 HP of an HP robe left out), i.e. 0.0839 % a second; doubled 0.1678 %. 0 = the permille rule.
    /// </summary>
    public double HpRegenerationPercentPerSecond { get; set; } = 0.1678;
    /// <summary>Share of max SP a second, standing: twice BBO's (+1 SP every 4.998 s, 928 ticks, at max SP 198-305, harmonic
    /// mean 210.9: 0.0949 % a second; doubled 0.1897 %).</summary>
    public double SpRegenerationPercentPerSecond { get; set; } = 0.1897;
    /// <summary>The floor under the percentage: at least 1 HP every this many milliseconds, twice BBO's flat 1 HP / 3.0 s
    /// (owner decision 2026-12-21: recovery = the larger of the two; the percentage takes over above 397 max HP); 0 = no floor.</summary>
    public int HpRegenerationMilliseconds { get; set; } = 1500;
    /// <summary>At least 1 SP every this many milliseconds, twice BBO's 1 SP / 5.0 s (the percentage takes over above 211 max
    /// SP); 0 = no floor.</summary>
    public int SpRegenerationMilliseconds { get; set; } = 2500;
    /// <summary>Recovery speed while sitting, percent of the standing speed (BBO live: HP every 2.0 s, SP every 3.32 s
    /// seated, 188 + 1,007 ticks: 150 %; so sitting is twice BBO's seated rate too).</summary>
    public int RestRegenerationPercent { get; set; } = 150;
    /// <summary>Standing recovery stops this long after the character last dealt or took damage (owner decision 2026-12-21: no
    /// passive regeneration in a fight, PvE and PvP; sitting is broken by a blow anyway). 0 = never paused.</summary>
    public int CombatRegenPauseSeconds { get; set; } = 8;

    /// <summary>HP a standing player recovers per RegenerationSeconds tick (may be a fraction: carry it over).</summary>
    public double HpPerTick(int maxHp) => Per(maxHp, HpRegenerationMilliseconds, HpRegenerationPercentPerSecond, HpRegenerationPermille);

    /// <summary>SP a standing player recovers per RegenerationSeconds tick (may be a fraction: carry it over).</summary>
    public double SpPerTick(int maxSp) => Per(maxSp, SpRegenerationMilliseconds, SpRegenerationPercentPerSecond, SpRegenerationPermille);

    private double Per(int max, int flatMilliseconds, double percentPerSecond, int permille)
    {
        int seconds = Math.Max(1, RegenerationSeconds);
        double flat = flatMilliseconds > 0 ? seconds * 1000.0 / flatMilliseconds : 0;
        double share = percentPerSecond > 0 ? Math.Max(0, max) * percentPerSecond / 100.0 * seconds : 0;
        if (flat <= 0 && share <= 0) return Math.Max(1, (long)max * permille / 1000);
        return Math.Max(flat, share);
    }
    public int PotionPerSecond { get; set; } = 5; // 17173 newbie guide [medium], IGG 2008-2009 (rules.json Sources, research v3/v4)
    public int PotionPerHealingLevel { get; set; } = 1; // 17173 newbie guide [medium], IGG 2008-2009 (rules.json Sources, research v3/v4)
    /// <summary>A death destroys this share of the reputation (17173 zt2-1, 2005-2007: 3% [high]).</summary>
    public int DeathReputationLossPercent { get; set; } = 3;
}

public sealed class CombatRuleSet
{
    /// <summary>Attack before the weapon (BBO live: AT = 5 + the weapon's AddAT at every weapon skill 1-11, in 0.70
    /// units 2: a Short Gun's 7 then hits a level-1 Crab or Turtle for 4-5, docs/research/bbo-deep/land.md); was 1.</summary>
    public int BaseAttack { get; set; } = 2;
    /// <summary>The weapon skill adds nothing to attack up to this level (BBO live: skills 1-11 left AT unchanged), then
    /// <see cref="WeaponSkillAttackPercent"/> % of a point a level, so a level-120 character keeps the attack it had when every
    /// level counted (2 + 109 x 1.1 = 121 = the old 1 + 120).</summary>
    public int WeaponSkillAttackFromLevel { get; set; } = 11;
    public int WeaponSkillAttackPercent { get; set; } = 110;

    /// <summary>Attack the fighting skill adds at this level (see <see cref="WeaponSkillAttackFromLevel"/>).</summary>
    public int SkillAttack(int level) => Math.Max(0, level - WeaponSkillAttackFromLevel) * Math.Max(0, WeaponSkillAttackPercent) / 100;
    public int BaseHitRatio { get; set; } = 80; // BBO character sheet: 80 + skill bare-handed or with an axe [bbo, high] (docs/research/bbo-deep/land.md)
    /// <summary>Lowest hit chance, whatever the dodge (BBO live, the research character in a dodge-240 robe: 36 of 721 swings of level 20-25
    /// monsters landed, 5 %; was 33).</summary>
    public int HitFloorPercent { get; set; } = 5;
    public int DamageSpreadPercent { get; set; } = 10;
    /// <summary>
    /// Land damage formula: "Classic" = A^2 / (A + D + <see cref="DefenceOffset"/>), "Woniu2012" = 0.9 A^2 /
    /// (A + 2 D), never below <see cref="DamageFloorPercent"/> of the attack (fitted to the vc.woniu.com 2012 damage calculator,
    /// equipment_rules.csv combat_damage_formula [medium], a later rebalance, so not the default).
    /// </summary>
    public string DamageFormula { get; set; } = "Classic";
    /// <summary>Woniu2012 floor: at least this share of 0.9 A (calculator output 30 %; its page text says 25 %) [low].</summary>
    public int DamageFloorPercent { get; set; } = 30;
    /// <summary>
    /// Defence every land target has on top of its own, in the damage formula: A^2 / (A + D + DefenceOffset). 9 fits the hand
    /// readings of Bounty Bay Online 1.9 against a Crab (Defence 0 in the 2005 data) for a level 1 character (A = BaseAttack 1
    /// + skill 1 + AddAT): bare hands 1, Short Gun (AddAT 7) 4-5, Broad Axe (6) 4-5, Infantry Falchion (5) 2-3, Cutlass (4) 2,
    /// where A^2 / (A + D) alone gives 2 / 9 / 8 / 7 / 6. It halves a beginner's blow and fades as attack and defence grow
    /// (A 100 vs D 100: -4 %). BBO doubled the monsters' HP but kept the weapons, so the 0.70 blow is taken to be the BBO blow
    /// and a 0.70 kill takes half as many blows as in BBO (docs/content-sources.md "Land damage calibration") [fit, low].
    /// 0 = the formula as written (Woniu2012 reproduces the 2012 calculator only at 0). BaseAttack is 2 since 2026-12-21; where
    /// each part of the formula comes from: docs/content-sources.md "The formula players have".
    /// </summary>
    public int DefenceOffset { get; set; } = 9;
    /// <summary>Share of the formula's value a land blow deals. The alternative BBO 1.9 fit is 50 with DefenceOffset 0: it fits
    /// the Crab readings almost as well but halves every blow at every level (the level-120 instance balance breaks) [fit].</summary>
    public int DamagePercent { get; set; } = 100;
    public Dictionary<string, int> DefencePercent { get; set; } = new()
    {
        ["SKILL_FALCHION"] = 20,
        ["SKILL_AXE"] = -20,
        ["SKILL_SHOT"] = -70,
    };
    public Dictionary<string, int> HitBonus { get; set; } = new()
    {
        ["SKILL_SWORD"] = 16,
        ["SKILL_SHOT"] = -17,
    };
    public Dictionary<string, int> AttackMilliseconds { get; set; } = new()
    {
        // BBO live, the research character (docs/research/bbo-deep/land.md): intervals between two plain swings, gun 2.06 s (731), sword 1.38 s (215),
        // axe 1.72 s (523), falchion 1.38 s (1,223); bare hands not logged, taken as the light blades. Was 0.7 / 0.7 / 0.7 / 1.0 / 1.5 s.
        ["SKILL_HAND"] = 1400,
        ["SKILL_SWORD"] = 1400,
        ["SKILL_FALCHION"] = 1400,
        ["SKILL_AXE"] = 1700,
        ["SKILL_SHOT"] = 2100,
    };
    public int DefencePromotionPercentPerLevel { get; set; } = 1;
    public int DebuffPercentPerLevel { get; set; } = 2;
    public int BuffPercentPerLevel { get; set; } = 2;
    public int PassiveChancePercentPerLevel { get; set; } = 3;
    public int CriticalDamagePercent { get; set; } = 200;
    public int SecondHitPercent { get; set; } = 50;
    public int BlockDamagePercent { get; set; } = 50;
    /// <summary>Share of a blow a parry lets through: the 0.70 sheet tooltip (Suspend.ini Other_000010481, "Parry: the chance to
    /// take only half of the damage") [client]. The Parry rating (Ward, from Swordplay and parry buffs) is read as the chance in
    /// percent, as the sheet's critical rate is [estimate], at most ParryCapPercent [estimate].</summary>
    public int ParryDamagePercent { get; set; } = 50;
    public int ParryCapPercent { get; set; } = 50;
    /// <summary>Ceilings of the six percent effects over all worn gear (Data/GearEffects.cs) [ours, 2026-12-28].</summary>
    public int GearCriticalCap { get; set; } = 10;
    public int GearDamageCap { get; set; } = 10;
    public int GearReductionCap { get; set; } = 10;
    public int GearParryCap { get; set; } = 15;
    public int GearHpRecoveryCap { get; set; } = 50;
    public int GearSpRecoveryCap { get; set; } = 50;

    /// <summary>What counts of the worn points of one of the six effects.</summary>
    public int GearEffect(string effect, int worn) => Math.Clamp(worn, 0, Math.Max(0, effect switch
    {
        GearEffects.Critical => GearCriticalCap,
        GearEffects.Damage => GearDamageCap,
        GearEffects.Reduction => GearReductionCap,
        GearEffects.Parry => GearParryCap,
        GearEffects.HpRecovery => GearHpRecoveryCap,
        GearEffects.SpRecovery => GearSpRecoveryCap,
        _ => 0,
    }));

    public int CounterDamagePercent { get; set; } = 50;
    public int RageOfGodPercent { get; set; } = 300;
    public int SnipingBonusPercentPerLevel { get; set; } = 10;
    public int SwordDanceHits { get; set; } = 5;
    public int StuntSeconds { get; set; } = 20;
    public int HolyGunSeconds { get; set; } = 30;
    public int DefensiveStanceDefencePerLevel { get; set; } = 2;
    /// <summary>Launch Stab: attack +20 % and BuffPercentPerLevel more a level, swings 20 % longer. The direction (more attack, slower,
    /// not with Critical Stab) is the 0.70 text's, the amounts are ours [estimate]; +2 % a level with swings 50 % longer cost 18-40 %
    /// of the damage at every level (measured 2026-12-25).</summary>
    public int LaunchStabAttackPercent { get; set; } = 20;
    public int LaunchStabSlowPercent { get; set; } = 20;
    /// <summary>Launch Stab once Enhanced Launch Stab is learned: no slower swings (0.70 text), so a smaller gain, +17 % and 1 % more
    /// a level [estimate]: with the full gain it gave +55 % damage over a minute together with Sword Dance at level 10.</summary>
    public int EnhancedLaunchStabAttackPercent { get; set; } = 17;
    public int EnhancedLaunchStabAttackPercentPerLevel { get; set; } = 1;
    /// <summary>The attack Launch Stab adds at a level, in per cent.</summary>
    public int LaunchStabGain(int level, bool enhanced)
        => enhanced ? EnhancedLaunchStabAttackPercent + EnhancedLaunchStabAttackPercentPerLevel * level : LaunchStabAttackPercent + BuffPercentPerLevel * level;
    /// <summary>Launch Stab's gain on a blow counts the target's defence only up to this share of the user's own attack: the damage
    /// formula squares the attack, so a boss's defence turned +40 % attack into +70 % damage. Ordinary monsters stay below it [estimate].</summary>
    public int LaunchStabDefencePercent { get; set; } = 20;
    /// <summary>Sword Dance's blows can miss as ordinary ones do ("five times normal damage" in the 0.70 text says nothing of it) [estimate].</summary>
    public bool SwordDanceCanMiss { get; set; } = true;
    /// <summary>Fury Slash: swings this much faster (0.70 text: attack speed and accuracy up, defence down; the amount is ours [estimate]).</summary>
    public int FurySlashSpeedPercent { get; set; } = 15;
    public int MonsterAttackMilliseconds { get; set; } = 2000;
    /// <summary>Monsters that strike faster than MonsterAttackMilliseconds, by name (BBO live: Red Fox, Bellwether and
    /// Coyote every 1.03 s, every other land monster every 2.06 s; docs/research/bbo-deep/land.md).</summary>
    public Dictionary<string, int> MonsterAttackMillisecondsByName { get; set; } = [];
    /// <summary>
    /// The pace monsters (and pets) really strike at (CombatRules.MonsterBlowPace). The world moves them on a one-second timer that comes a
    /// little late, never early (GameTimeProvider); until 28 December 2026 every blow was set due at its own tick plus the interval, so a set
    /// time that was not a whole second was rounded up to the next one, and a whole second slipped one more second about half the time, more
    /// on a busy computer (measured on the running server 27/28 December 2026, FightMeasureTests.Rhythm_of_blows_on_the_running_server:
    /// 2000 ms gave 2522 ms on a quiet computer, 2667 ms on a busy one). Now the due time is carried on (CombatRules.NextBlowAt), so the
    /// pace holds on every computer, and the intervals are set to what players had on a quiet computer, so the game is not harder than it
    /// was [ours, coordinator's decision 2026-12-28]: true = that pace (whole seconds up, a whole second plus MonsterBlowSlipMilliseconds);
    /// false = the set intervals above as they are (BBO's own pace, 2.06 s: harder by about a quarter).
    /// </summary>
    public bool MonsterLivePace { get; set; } = true;
    /// <summary>What a whole-second interval lost on a quiet computer before the repair (half the one-second ticks) [measured, ours].</summary>
    public int MonsterBlowSlipMilliseconds { get; set; } = 500;
    /// <summary>How close the player must be to swing a melee weapon (units, centre to centre).</summary>
    public float MeleeReach { get; set; } = 2.5f;
    /// <summary>Reach per fighting skill when it differs from <see cref="MeleeReach"/> (guns).</summary>
    public Dictionary<string, float> AttackReach { get; set; } = new()
    {
        ["SKILL_SHOT"] = 12f,
    };
    /// <summary>Two weapons (docs/design/dual-wielding.md; 0.70 has none, all of it is ours): any one-handed weapon in either hand. The level
    /// both weapon skills need (one skill, when both weapons use the same).</summary>
    public int OffHandSkillLevel { get; set; } = 10;
    /// <summary>The level simulated captains wait for before they take a second weapon; never below the players' rule.</summary>
    public int OffHandBotSkillLevel { get; set; } = 40;
    /// <summary>One price for every pair, whatever the hands hold: what the main hand's ordinary blows deal, on monsters and on players.
    /// Critical blows do not work between players, so the pair would lose more there.</summary>
    public int PairDamagePercent { get; set; } = 91;
    public int PairDamagePlayerPercent { get; set; } = 100;
    /// <summary>What a special skill deals from either hand, on monsters and on players.</summary>
    public int PairStuntPercent { get; set; } = 90;
    public int PairStuntPlayerPercent { get; set; } = 70;
    /// <summary>Damage of a heavy weapon's own blows and skills, on monsters and players (owner 2026-12-29): great swords, long blades and
    /// every axe, one-handed ones in either hand too (ClientSession.Heavy).</summary>
    public int HeavyWeaponPercent { get; set; } = 115;
    /// <summary>What the worn armour is worth beside a second weapon, on the mean of what both weapons' stances make of it.</summary>
    public int PairArmourPercent { get; set; } = 85;
    /// <summary>The share of the gain a stance of the off hand's skill gives (Launch Stab's attack, Fury Slash's speed and hit): it works on
    /// the main hand's blows too.</summary>
    public int OffHandStancePercent { get; set; } = 50;
    /// <summary>A blade in the off hand strikes after this many ordinary blows of the main hand.</summary>
    public int OffHandBladeEvery { get; set; } = 3;
    /// <summary>The time its blow takes before the main hand strikes again (our left-arm cut keeps the right arm at rest for 24 of 30 frames).</summary>
    public int OffHandBladeMilliseconds { get; set; } = 800;
    /// <summary>Its share of an ordinary blow with its own skill and attack, on monsters and on players.</summary>
    public int OffHandBladePercent { get; set; } = 75;
    public int OffHandBladePlayerPercent { get; set; } = 85;
    /// <summary>How far a pistol in the off hand fires beside a blade, by itself and with Shooting's special skills (a pistol in the main hand
    /// reaches 12 m, and the second one then as far).</summary>
    public float OffHandReach { get; set; } = 6f;
    public int OffHandReloadSeconds { get; set; } = 14;
    /// <summary>The automatic shot's share of an ordinary pistol blow, on monsters and on players. Owner's limit between equals: one shot
    /// at most a quarter of the health, with one special skill (Sword Dance is the strongest) at most 40 %.</summary>
    public int OffHandShotPercent { get; set; } = 150;
    public int OffHandShotPlayerPercent { get; set; } = 180;
    /// <summary>Auto-attack gives up on a target farther away than this.</summary>
    public float ChaseLimit { get; set; } = 60f;
    /// <summary>Maximum distance to retain a target. Normal attacks use MeleeReach.</summary>
    public float MonsterReach { get; set; } = 14f;
    /// <summary>The dungeons, whose monsters follow by time instead (World.Follow.cs).</summary>
    public FollowRules Follow { get; set; } = new();
    /// <summary>Metres per second during a land pursuit [BBO 4.3 at a player's 5.0, the same share of our 4.0].</summary>
    public float MonsterChaseSpeed { get; set; } = 3.5f;
    /// <summary>A monster that fights nearer to a standing player than this (they walked into one another) takes one step back
    /// (World.MakeRoom); 0 = never [reborn-addition].</summary>
    public float MonsterTooNear { get; set; } = 0.8f;
    public float AggroRadius { get; set; } = 10f;
    /// <summary>Idle wandering (World.Wander, WORLD-03): a monster nobody fights walks a leg to a spot within this many metres
    /// of its spawn now and then; 0 = monsters hold their spot [estimate].</summary>
    public float MonsterWanderRadius { get; set; } = 7f;
    /// <summary>Walking pace of an idle leg, metres per second [estimate].</summary>
    public float MonsterWalkSpeed { get; set; } = 1.4f;
    /// <summary>Seconds between two wander decisions, drawn between these [estimate].</summary>
    public int MonsterWanderPauseMinSeconds { get; set; } = 6;
    public int MonsterWanderPauseMaxSeconds { get; set; } = 16;
    /// <summary>Share of the decisions that start a leg (the rest stand on) [estimate].</summary>
    public int MonsterWanderChancePercent { get; set; } = 60;
    /// <summary>Kinds that never wander (name contains): scarecrows are training posts.</summary>
    public List<string> StationaryMonsters { get; set; } = ["Scarecrow"];

    // The suburbs of the cities (1001999 Oslo to 1060999 Ulleung) have their own rhythm, after recorded BBO monster positions (docs/monster-movement.md):
    // several straight legs in a row, then a longer rest. BBO speeds are scaled by 0.8 (its player runs 5.0 m/s, ours 4.0).
    // Dungeons, adventure islands (Crete and Corsica Inland, 15xx999), guards and bosses keep the values above.
    /// <summary>How far a peaceful suburb monster roams from its spawn. BBO's level off near 30 m; kept shorter so hunting keeps
    /// its pace. Aggressive ones keep <see cref="MonsterWanderRadius"/>, so no safe place becomes dangerous [estimate].</summary>
    public float SuburbAnimalWanderRadius { get; set; } = 12f;
    /// <summary>Grounds where a peaceful kind roams less, because its hunters would lose more than 5 % of their kills: the
    /// bellwethers of Alexandria (simulated 6 % fewer at 12 m, 3 % at 9 m) [estimate].</summary>
    public List<RoamGround> SuburbRoamGrounds { get; set; } = [new(1032999, "Bellwether", BellwetherRadius)];
    /// <summary>The Alexandria bellwethers' ground (m) and the slower paces (m/s) of SuburbSlowWalkers.</summary>
    public const float BellwetherRadius = 9f;
    public const float HarePace = 0.4f, ToadPace = 0.8f, ScorpionPace = 1f, GoatPace = 1.2f, GoblinPace = 1.5f, FoxPace = 1.6f;
    /// <summary>Walking pace in the suburbs (BBO 2.2 m/s x 0.8).</summary>
    public float SuburbWalkSpeed { get; set; } = 1.8f;
    /// <summary>Kinds that walk slower (name contains, the first match counts): hare and hedgehog BBO 0.5 m/s x 0.8; the others so
    /// that the 0.70 walk clip needs no more than about twice its own pace [estimate].</summary>
    public List<SlowWalker> SuburbSlowWalkers { get; set; } =
    [
        new("Hare", HarePace), new("Hedgehog", HarePace), new("Toad", ToadPace), new("Frog", ToadPace), new("Scorpion", ScorpionPace), new("Goat", GoatPace),
        new("Lizard", GoatPace), new("Dart Goblin", GoblinPace), new("Fox", FoxPace), new("Rhinoceros", FoxPace), new("Zebra", FoxPace),
    ];
    /// <summary>A leg is 1 m plus an exponential draw with this mean (m); it never takes longer than SuburbLegMaxSeconds.</summary>
    public float SuburbLegMean { get; set; } = 7f;
    public float SuburbLegMaxSeconds { get; set; } = 8f;
    /// <summary>Share of the legs followed by a rest of SuburbRestMinSeconds to SuburbRestMaxSeconds; after the others it walks on
    /// within SuburbShortPauseMaxSeconds.</summary>
    public int SuburbRestPercent { get; set; } = 42;
    public int SuburbRestMinSeconds { get; set; } = 5;
    public int SuburbRestMaxSeconds { get; set; } = 20;
    public int SuburbShortPauseMaxSeconds { get; set; } = 3;

    /// <summary>Whether the monster walks in the suburb rhythm.</summary>
    public static bool SuburbWalker(MonsterDefinition monster) => monster.Scene % 1000 == 999 && monster.Scene < 1_500_000 && !monster.Guard && monster.Boss.Length == 0;

    /// <summary>How far the monster may wander from its spawn (m): its own radius, else the rule for its place and temper.</summary>
    public float RoamOf(MonsterDefinition monster)
        => monster.WanderRadius > 0f ? monster.WanderRadius
            : monster.WanderRadius < 0f ? 0f
            : MonsterWanderRadius > 0f && SuburbWalker(monster) && !monster.Aggressive
                ? SuburbRoamGrounds.FirstOrDefault(ground => ground.Scene == monster.Scene && ground.Name == monster.Name)?.Radius ?? SuburbAnimalWanderRadius
            : MonsterWanderRadius;

    public float SuburbSpeedOf(MonsterDefinition monster)
        => Math.Max(0.1f, SuburbSlowWalkers.FirstOrDefault(slow => monster.Name.Contains(slow.Name, StringComparison.OrdinalIgnoreCase))?.Speed ?? SuburbWalkSpeed);
    public int FleeHpPercent { get; set; } = 25;
    public float FleeDistance { get; set; } = 25f;
    public float FleeSpeed { get; set; } = 5f;
    public int MonsterHitBase { get; set; } = 85;
    public int MonsterDodgeBase { get; set; } = 5;
    public int MonsterRatingPerTier { get; set; } = 9;
    /// <summary>Seconds a land corpse stays (monsters without their own CorpseSeconds); 0 = removed at once. The stopwatch
    /// measured 17-23 s on beach crabs and 35-38 s on the Depressed Poet (research gaps3_respawn) [estimate for the rest].</summary>
    public int CorpseSeconds { get; set; } = 20;
    /// <summary>Damaged open-world land monsters belong to their attacker (yellow name: experience, kill credit and spoils) until
    /// this many seconds after his last hit (research gaps3_respawn #8, 17173 2007-03-14 [high]).</summary>
    public int OwnershipSeconds { get; set; } = 20;
    /// <summary>Spawn ticks accelerate with the players in the scene (17173 2007-03-14 [high], no rate published): each player
    /// beyond the first takes this share off the respawn, never below RespawnMinPercent [estimate].</summary>
    public int RespawnPercentPerExtraPlayer { get; set; } = 10;
    public int RespawnMinPercent { get; set; } = 50;
    /// <summary>A spot whose RespawnLimit is used up (Pyramid mini-bosses: 3 kills a run) comes back once its scene has been
    /// empty of players this long (a new run) [server].</summary>
    public int RespawnRunResetMinutes { get; set; } = 10;
}

public sealed class ClockRules
{
    public int HourSeconds { get; set; } = 60; // 1 game hour = 1 real minute, research sec7 [high] (rules.json Sources)
    public int StartYear { get; set; } = 1500;
    public string Epoch { get; set; } = "2026-01-01";
}

public sealed class NobilityRules
{
    public int ReputationFactor { get; set; } = 50; // Rep 50R^4: research sec3_nobility_ranks (Sina 1406224144 + Tristan) [high]
    public int AmityStep { get; set; } = 8; // Amity 4 + 8R: research sec3_nobility_ranks [high]
    public int AmityBase { get; set; } = 4; // Amity 4 + 8R: research sec3_nobility_ranks [high]
    public int FeeFactor { get; set; } = 200; // fee 200R^4: research sec3_nobility_ranks [high]
    public bool RequireAmity { get; set; } = true;
    public List<string> Titles { get; set; } =
    [
        "Warrior", "Hero", "Knight", "Chevalier", "Baronet", "Baron", "Viscount", "Count", "Marquis", "Duke", "Arch-Duke", "Royal Highness",
    ];
    /// <summary>Titles of ranks 1-12 by faction (research sec3_nobility_ranks: European = Titles; Japanese, Chinese, Korean and
    /// pirate titles in English renderings of the Chinese names).</summary>
    public Dictionary<string, List<string>> FactionTitles { get; set; } = [];
    /// <summary>The ladder each nation's court grants (Japan: Japanese, Korea: Korean, Ming Empire: Chinese, Crete Pirates: Pirate);
    /// every other nation grants the European titles (docs/titles-reputation.md).</summary>
    public Dictionary<string, string> NationLadders { get; set; } = [];
    /// <summary>Name of rank 0 by ladder (0.70 ebooktask.ini EB030501: Commoner; the pirates' "Wanderers").</summary>
    public Dictionary<string, string> RankZero { get; set; } = [];
    /// <summary>Amity a new character starts with per nation (research sec7, Tristan + Sina 2005 [high]).</summary>
    public Dictionary<string, int> StartingAmity { get; set; } = [];
    /// <summary>Nation every character starts with (CountryName, until it joins another one: Nations.ChangeNation); the old single
    /// amity moves here.</summary>
    public string HomeNation { get; set; } = "Greece";
    /// <summary>Silver a ruler asks for making a captain a citizen of his nation [ours: no source names a price].</summary>
    public int CitizenFee { get; set; } = 5000;
    /// <summary>Amity with the new nation from which its ruler takes a captain in. 0: a player went over to Holland with an amity
    /// of 0 (IGG forum, topic 20153, 1 October 2007) [medium].</summary>
    public int CitizenMinAmity { get; set; } = 0;
    /// <summary>The same for the pirates, whose friendship "must be over 0" (0.70 handbook, ebooktask.ini EB030802) [client, high].</summary>
    public int PirateCitizenMinAmity { get; set; } = 1;
    public int CitizenAmity(string nation) => Ladder(nation) == "Pirate" ? PirateCitizenMinAmity : CitizenMinAmity;
    /// <summary>Nations of scene groups that are no market port (Beijing, Jejudo, Ulleung): NationOfScene falls back to these.</summary>
    public Dictionary<int, string> GroupNations { get; set; } = [];
    /// <summary>The rulers who grant titles, one court per row (docs/titles-reputation.md).</summary>
    public List<NobleCourt> Courts { get; set; } = [];

    /// <summary>The ladder a nation's court grants ("European" when not listed).</summary>
    public string Ladder(string nation) => NationLadders.TryGetValue(nation, out string? ladder) ? ladder : "European";

    /// <summary>Name of a rank in a ladder, rank 0 included ("Commoner").</summary>
    public string RankName(int rank, string ladder = "European")
        => rank <= 0 ? (RankZero.TryGetValue(ladder, out string? name) ? name : "Commoner") : Title(rank, ladder);

    /// <summary>Every noble title of a rank, in every ladder.</summary>
    public IEnumerable<string> TitlesOfRank(int rank) => new[] { Title(rank) }.Concat(FactionTitles.Keys.Select(ladder => Title(rank, ladder))).Where(title => title.Length > 0).Distinct();

    /// <summary>The highest rank the ladders have (12: 0.70 ebooktask.ini lists levels 0-12).</summary>
    public int MaxRank => Titles.Count;

    /// <summary>The title of a rank (1-12) in a faction ("European" or unknown: <see cref="Titles"/>).</summary>
    public string Title(int rank, string faction = "European")
    {
        List<string> titles = FactionTitles.TryGetValue(faction, out List<string>? own) && own.Count > 0 ? own : Titles;
        return rank >= 1 && rank <= titles.Count ? titles[rank - 1] : "";
    }

    public long Reputation(int rank) => (long)ReputationFactor * rank * rank * rank * rank;

    public int Amity(int rank) => AmityStep * rank + AmityBase;

    public long Fee(int rank) => (long)FeeFactor * rank * rank * rank * rank;
}

/// <summary>
/// A ruler who grants titles (rules.json Nobility.Courts): an existing NPC (<see cref="Npc"/>) gets the title option, or the
/// server places one (<see cref="Id"/>, <see cref="Model"/>) at the 0.70 map pin.
/// </summary>
public sealed class NobleCourt
{
    public string Nation { get; set; } = "";
    public string City { get; set; } = "";
    public string Name { get; set; } = "";
    public int Scene { get; set; }
    public float X { get; set; }
    public float Y { get; set; }
    public float Z { get; set; }
    /// <summary>Existing NPC that is this ruler (0: the server adds one with <see cref="Id"/>).</summary>
    public int Npc { get; set; }
    public int Id { get; set; }
    public int Model { get; set; }
    public string Source { get; set; } = "";
    /// <summary>The NPC id serving this court once installed.</summary>
    public int NpcId => Npc > 0 ? Npc : Id;
}

/// <summary>
/// [OpenVCO] Fine work: the points a crafter adds to the attack of a weapon or the defence of an outfit or hat (rules.json
/// Economy.FineWork; the owner's rule of 2026-12-29). The Russian forum of June and July 2007 says only that a higher producer
/// level brings higher bonuses, with +20 attack seen; every number here is ours. The lead is the craft skill above the recipe's level.
/// </summary>
public sealed class FineWorkRules
{
    /// <summary>What every made piece has at least.</summary>
    public int Least { get; set; } = 1;
    /// <summary>The lead that brings the best chance and the most points: this much, and RecipeLevelPercent of the recipe's level more,
    /// so that the same lead counts for less on a high recipe.</summary>
    public int FullLead { get; set; } = 20;
    public int RecipeLevelPercent { get; set; } = 50;
    /// <summary>Chance of more than the least: at the recipe's own level, what a full lead adds, and the limit.</summary>
    public int ChancePercent { get; set; } = 5;
    public int LeadChancePercent { get; set; } = 90;
    public int MaxChancePercent { get; set; } = 95;
    /// <summary>The most points a full lead can bring, as a share of the piece's own attack or defence, and the most that is possible at any lead.</summary>
    public int MostPercent { get; set; } = 15;
    public int MostAtLeast { get; set; } = 2;

    /// <summary>The share of the full lead reached, 0 to 1.</summary>
    private double Lead(int skillLevel, int recipeLevel)
        => Math.Clamp((skillLevel - recipeLevel) / Math.Max(1, FullLead + Math.Max(0, recipeLevel) * RecipeLevelPercent / 100.0), 0, 1);

    /// <summary>Chance in percent that a piece gets more than the least.</summary>
    public int Chance(int skillLevel, int recipeLevel)
        => Math.Clamp((int)Math.Round(ChancePercent + LeadChancePercent * Lead(skillLevel, recipeLevel)), 0, MaxChancePercent);

    /// <summary>The most points possible on a piece whose own attack or defence is <paramref name="value"/>.</summary>
    public int Most(int value, int skillLevel, int recipeLevel)
    {
        int full = Math.Max(MostAtLeast, (int)Math.Round(value * MostPercent / 100.0, MidpointRounding.AwayFromZero));
        return Math.Max(MostAtLeast, 1 + (int)Math.Floor((full - 1) * Lead(skillLevel, recipeLevel) + 1e-9));
    }

    /// <summary>The points of one made piece: the least, or by the chance 2 to the most; the higher, the rarer (weights falling evenly to 1).</summary>
    public int Roll(int value, int skillLevel, int recipeLevel, Random random)
    {
        if (random.Next(100) >= Chance(skillLevel, recipeLevel)) return Least;
        int most = Most(value, skillLevel, recipeLevel), low = Least + 1, kinds = most - low + 1;
        if (kinds <= 1) return most;
        int draw = random.Next(kinds * (kinds + 1) / 2);
        for (int points = low, weight = kinds; ; points++, weight--)
        {
            if (draw < weight) return points;
            draw -= weight;
        }
    }
}

public sealed class EconomyRules
{
    public int SilverCap { get; set; } = 2100000000;
    public int WarehouseSlots { get; set; } = 18; // Sina 223460 + VKen85 [high] (rules.json Sources)
    public int WarehouseLoad { get; set; } = 500; // Sina 223460 + VKen85 [high] (rules.json Sources)
    public int WarehouseLoadPrice { get; set; } = 500; // 17173 newbie guide hhsj.17173.com/guide/14.htm [medium] (rules.json Sources, research v3)
    /// <summary>Loads the Warehouse Manager sells at once, each at <see cref="WarehouseLoadPrice"/> [our value: 10 since the start,
    /// 100 and 500 because load is what a big warehouse runs out of].</summary>
    public int[] WarehouseLoadLots { get; set; } = [10, 100, 500];
    /// <summary>Slots of a row the captain adds to his warehouse (WarehouseSpace) [our value: a row of the window].</summary>
    public int WarehouseRowSlots { get; set; } = 6;
    /// <summary>Silver for the first added row, the second, and so on; as many rows as prices [our values: about one hour of hunting
    /// at level 10 for the first, eleven at level 90 for the last]. 54 slots in all are the original's three warehouses of 18
    /// (research v4); there investing raised the load only. No load comes with a row.</summary>
    public int[] WarehouseRowPrices { get; set; } = [10_000, 40_000, 120_000, 400_000, 1_500_000, 5_000_000];
    /// <summary>Slots of the account's shared storage (every character of the account, at a banker): the bank coffer of IGG's
    /// Newbie Guide (vc.igg.com/getting aid=112, 2008), 120 slots within 50,000 loads [high] (research v4 rules #10). Stacks a character already keeps above the
    /// slot count or the load stay and can be taken out; only new stacks need a free slot and room.</summary>
    public int SharedStorageSlots { get; set; } = 120;
    /// <summary>Load the shared storage holds (0 = no limit).</summary>
    public int SharedStorageLoad { get; set; } = 50000;
    /// <summary>The trader's discount for an eloquent captain (0.70: numtostring.ini [DlgBuyBale] 7 "10% Discount").</summary>
    public int TradeDiscountPercent { get; set; } = 10;
    /// <summary>[OpenVCO] Discount per trade good (item key -&gt; percent) instead of TradeDiscountPercent; empty by default,
    /// as 0.70 only knows 10 %.</summary>
    public Dictionary<string, int> TradeDiscountByGood { get; set; } = new(StringComparer.Ordinal);
    public int TradeBonusPercent { get; set; } = 10; // VKen85 Feb 2007 [medium] (rules.json Sources)
    public int TradeTaxPercent { get; set; } = 1; // base port tax, VKen85 Feb 2007 [medium] (rules.json Sources)
    public int TradePriceCapFactor { get; set; } = 20;
    public int SellBackPercent { get; set; } = 50;
    /// <summary>[OpenVCO] The most an NPC shop pays for a command weapon drawing of any level (0 = no limit): what it pays for one
    /// of level 1. A smuggler's captain drops one of his rank 15 % of the time, and at half price one of level 10 paid 900,000.</summary>
    public int CommandDrawingSellBack { get; set; } = 975;
    /// <summary>[OpenVCO] Silver an hour a crafter earns at most by making clothes and arms of shop goods and selling them to a
    /// merchant, by the level of the recipe: what hunting pays at that level (ShopMadePrices). Empty = no limit.</summary>
    public Dictionary<int, int> CraftSilverPerHour { get; set; } = [];
    /// <summary>[OpenVCO] How much better than the shop's a made weapon, outfit or hat comes out.</summary>
    public FineWorkRules FineWork { get; set; } = new();
    public int PirateReputationPerLevel { get; set; } = 10;
    /// <summary>
    /// [OpenVCO] Carrying quests: a Bring quest for trade goods (cargo) may be handed in over several trips. Each talk to
    /// the quest's NPC takes the goods aboard and counts them (the journal shows what was delivered); the quest completes
    /// when the total is reached. Merchant quests ask for up to 500 crates, more than any hold carries at once.
    /// </summary>
    public bool PartialQuestDelivery { get; set; } = true;
}

public sealed class GuildRules
{
    public int FounderSkillLevel { get; set; } = 11; // any skill Lv 11, Sina 215950 [high] (rules.json Sources)
    public int CreationFee { get; set; } = 100000; // Sina 215950 [high] (rules.json Sources)
    public int Supporters { get; set; } = 4; // a 5-person party, Sina 215950 [high] (rules.json Sources)
    public bool RequireSupporters { get; set; } = true;
    public int MemberLimit { get; set; } = 20;
    /// <summary>Commercialization (BusinessDegree) a guild needs for each level, by level (index 0 and 1 unused): level 2 500,
    /// 3 2,000, 4 4,500, 5 9,000 (Zephyrus guild forum 2008-02-29 [medium]); the last entry is the top level [server].</summary>
    public int[] LevelCommerce { get; set; } = [0, 0, 500, 2000, 4500, 9000];
    /// <summary>Silver given to the guild fund per contribution point (Zephyrus guild forum 2008-02-16: "one contribution point
    /// for each 500 silver you give" [medium]).</summary>
    public int SilverPerContribution { get; set; } = 500;
    /// <summary>The materials of a commercialization task by level 1-10 (0.70 stuffmap.ini [ConsResMetal] / [ConsResWood] [client]).</summary>
    public List<string> TaskMetals { get; set; } = [];
    public List<string> TaskTimbers { get; set; } = [];
    /// <summary>A level-n task asks for TaskBase - n metals or timbers of level n [medium: worked out from the forum tables].</summary>
    public int TaskBase { get; set; } = 16;
    /// <summary>Contribution per task level: a level-n task gives n commercialization and 50 n contribution [medium].</summary>
    public int TaskContributionPerLevel { get; set; } = 50;
}

/// <summary>
/// Pet needs (rules.json "Pets"). Research sec7_misc_chars_pets_chat_patches: VKen85's FAQ (Feb 2007) copying the official
/// VCO pet guide [high]: satiation 0-100 drops 1 a minute while the pet is out and 1 on dismissal; at 70-100 it gains 1 health
/// and 1 loyalty every 30 minutes; at 0-49 it loses 1 health and 1 loyalty every 5 minutes; at 0 loyalty it runs away for good;
/// a summoned pet gives +50% land combat experience (17173, Nov 2007).
/// </summary>
public sealed class GameRules
{
    public SkillRules Skills { get; set; } = new();
    public CharacterRules Character { get; set; } = new();
    public CombatRuleSet Combat { get; set; } = new();
    public ClockRules Clock { get; set; } = new();
    public NobilityRules Nobility { get; set; } = new();
    public EconomyRules Economy { get; set; } = new();
    public GuildRules Guild { get; set; } = new();
    public PvpRules Pvp { get; set; } = new();
    public SiegeRules Siege { get; set; } = new();
    /// <summary>The vocation (profession) level and its experience (docs/systems-070.md "Vocation level").</summary>
    public VocationRules Vocation { get; set; } = new();
    /// <summary>What achievements pay (docs/design/achievements.md section 4).</summary>
    public AchievementRules Achievements { get; set; } = new();
    /// <summary>The boarding deck fight (docs/research/boarding.md).</summary>
    public BoardingRules Boarding { get; set; } = new();
    public Dictionary<int, string> CityNames { get; set; } = [];
    /// <summary>Where the values come from ("Section.Field" -> source and confidence); informational.</summary>
    public Dictionary<string, string> Sources { get; set; } = [];

    public static GameRules Load(EmulatorSettings settings)
    {
        string path = settings.Resolve("data\\game\\rules.json");
        if (!File.Exists(path)) return new GameRules();
        return JsonSerializer.Deserialize<GameRules>(File.ReadAllText(path), EmulatorSettings.Json) ?? new GameRules();
    }
}

public readonly record struct GameTime(int Year, int Month, int Day, int Hour)
{
    public static GameTime Now(ClockRules rules)
    {
        DateTime epoch = DateTime.TryParse(rules.Epoch, System.Globalization.CultureInfo.InvariantCulture,
            System.Globalization.DateTimeStyles.AssumeUniversal | System.Globalization.DateTimeStyles.AdjustToUniversal, out DateTime parsed)
            ? parsed
            : new DateTime(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc);
        long hours = Math.Max(0, (long)((GameClock.UtcNow - epoch).TotalSeconds / Math.Max(1, rules.HourSeconds)));
        long days = hours / 24;
        long months = days / 30;
        return new GameTime(rules.StartYear + (int)(months / 12), (int)(months % 12) + 1, (int)(days % 30) + 1, (int)(hours % 24));
    }

    public bool Night => Hour < 6 || Hour >= 20;
}

/// <summary>A kind of monster that walks slower than the others (CombatRuleSet.SuburbSlowWalkers), metres per second.</summary>
public sealed record SlowWalker(string Name, float Speed);

/// <summary>How far a kind roams on one ground (CombatRuleSet.SuburbRoamGrounds), metres.</summary>
public sealed record RoamGround(int Scene, string Name, float Radius);
