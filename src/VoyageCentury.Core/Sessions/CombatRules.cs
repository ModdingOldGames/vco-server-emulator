using VoyageCentury.Core.Data;

namespace VoyageCentury.Core.Sessions;

public readonly record struct VolleyDamage(int Hull, int Sail, int Sailors);

public static class CombatRules
{
    public static bool Chance(int percent) => percent > 0 && Random.Shared.Next(100) < percent;

    /// <summary>
    /// The most the "damage taken" effects together take off a blow (Damage Reduction, damage taken, Enhanced Soul of Saber):
    /// 75 % [server rule, 2026-12-23]. No single 0.70 source asks for more (Frozen Heart 75, Hidden Dragon / Evil Light
    /// rank 8 40) except Hardened Fortitude's literal "500 %", but several stack (an item skill, a route passive, socketed
    /// stones, a pet's protection), and without a cap they reached 100 %: a blow of 1. Shields and Morale come after it.
    /// </summary>
    public const int MaxDamageReducePercent = 75;

    /// <summary>A blow after the summed "damage taken" percent (negative = less), capped at MaxDamageReducePercent.</summary>
    public static int Taken(int taken, int percent)
    {
        if (percent == 0) return taken;
        percent = Math.Max(percent, -MaxDamageReducePercent);
        return Math.Max(1, taken * (100 + percent) / 100);
    }

    public static int HitPercent(CombatRuleSet rules, int hit, int dodge)
        => Math.Clamp(hit - dodge, Math.Clamp(rules.HitFloorPercent, 0, 100), 100);

    public static bool Hits(CombatRuleSet rules, int hit, int dodge) => Chance(HitPercent(rules, hit, dodge));

    public static int Damage(CombatRuleSet rules, int attack, int defence, int percent = 100, double spreadScale = 1)
    {
        attack = Math.Max(1, attack);
        defence = Math.Max(0, defence);
        double raw = Raw(rules, attack, defence);
        double spread = 1.0 + (Random.Shared.NextDouble() * 2.0 - 1.0) * Math.Max(0, rules.DamageSpreadPercent) * Math.Max(0, spreadScale) / 100.0;
        return Math.Max(1, (int)Math.Round(raw * spread * percent / 100.0));
    }

    /// <summary>
    /// A blow under Launch Stab: the raised attack's damage, but never more than the plain attack's damage times the gain the
    /// raised attack has against a defence of <see cref="CombatRuleSet.LaunchStabDefencePercent"/> of the plain attack.
    /// </summary>
    public static int RaisedDamage(CombatRuleSet rules, int raised, int plain, int defence, int percent = 100)
    {
        if (raised <= plain) return Damage(rules, raised, defence, percent);
        double whole = Raw(rules, raised, defence);
        int counted = Math.Min(Math.Max(0, defence), plain * Math.Max(0, rules.LaunchStabDefencePercent) / 100);
        double most = Raw(rules, plain, defence) * Raw(rules, raised, counted) / Math.Max(0.01, Raw(rules, plain, counted));
        double spread = 1.0 + (Random.Shared.NextDouble() * 2.0 - 1.0) * Math.Max(0, rules.DamageSpreadPercent) / 100.0;
        return Math.Max(1, (int)Math.Round(Math.Min(whole, most) * spread * percent / 100.0));
    }

    /// <summary>Damage before spread and percent, by <see cref="CombatRuleSet.DamageFormula"/> x <see cref="CombatRuleSet.DamagePercent"/>.</summary>
    public static double Raw(CombatRuleSet rules, int attack, int defence)
        => Formula(rules, attack, defence) * Math.Max(0, rules.DamagePercent) / 100.0;

    private static double Formula(CombatRuleSet rules, int attack, int defence)
    {
        attack = Math.Max(1, attack);
        defence = Math.Max(0, defence) + Math.Max(0, rules.DefenceOffset);
        if (!string.Equals(rules.DamageFormula, "Woniu2012", StringComparison.OrdinalIgnoreCase)) return (double)attack * attack / (attack + defence);
        double value = 0.9 * attack * attack / (attack + 2.0 * defence);
        return Math.Max(value, 0.9 * attack * Math.Clamp(rules.DamageFloorPercent, 0, 100) / 100.0);
    }

    public static int Reduced(int value, int percent) => Math.Max(0, value * Math.Max(0, 100 - percent) / 100);

    /// <summary>A value raised by a skill's percent, the gain rounded up: a small value still rises by 1 (Soldier96 2026-12-25: Launch
    /// Stab level 1 gave +2 % of 6 attack, which whole numbers lost). Reduced rounds its loss up in the same way.</summary>
    public static int Raised(int value, int percent) => value <= 0 || percent <= 0 ? value : value + (value * percent + 99) / 100;

    public static int MonsterHit(CombatRuleSet rules, MonsterDefinition monster)
        => monster.Hit > 0 ? monster.Hit : rules.MonsterHitBase + rules.MonsterRatingPerTier * monster.Level;

    /// <summary>Milliseconds between a monster's blows: its own entry in MonsterAttackMillisecondsByName, else the common rate.</summary>
    public static int MonsterAttackMilliseconds(CombatRuleSet rules, MonsterDefinition monster)
        => Math.Max(500, rules.MonsterAttackMillisecondsByName.TryGetValue(monster.Name, out int own) && own > 0 ? own : rules.MonsterAttackMilliseconds);

    public static int MonsterDodge(CombatRuleSet rules, MonsterDefinition monster)
        => monster.Dodge > 0 ? monster.Dodge : rules.MonsterDodgeBase + rules.MonsterRatingPerTier * monster.Level;

    public static int SeaHitPercent(ShipRules rules, int cannonFightLevel, int penalty)
        => Math.Clamp(rules.BaseHitPercent + rules.HitPercentPerCannonFightLevel * cannonFightLevel - penalty, 5, 100);

    /// <summary>
    /// Cannon accuracy rating of a battery: base + per Cannon Fighting level - stance penalty + buffs/route passives, capped at
    /// the 0.70 patch's cannon hit cap (250, research secA #10 [high]: "Cannon Accuracy cap raised to 250"). The hit chance is
    /// the rating less the target's dodge rating, 0-100 %: a rating above 100 only buys margin against dodging ships.
    /// </summary>
    public static int CannonAccuracy(ShipRules rules, int cannonFightLevel, int penalty, int bonus, int cap)
        => Math.Min(Math.Max(100, cap), rules.BaseHitPercent + rules.HitPercentPerCannonFightLevel * cannonFightLevel - penalty + bonus);

    public static int CannonHitPercent(int accuracy, int dodge) => Math.Clamp(accuracy - Math.Max(0, dodge), 0, 100);

    public static int SeaHits(int balls, int percent, Random? random = null)
    {
        int hits = 0;
        for (int i = 0; i < balls; i++)
        {
            if (percent > 0 && (random ?? Random.Shared).Next(100) < percent) hits++;
        }
        return hits;
    }

    /// <summary>How far (tenths of a degree) a target lies off the beam of a battery: 0 = square abeam. relativeTenths is the
    /// bearing relative to the heading (+ starboard, - port); side 0 = port, 1 = starboard.</summary>
    public static double OffBeamTenths(double relativeTenths, int side) => Math.Abs(side == 0 ? relativeTenths + 900.0 : relativeTenths - 900.0);

    /// <summary>
    /// Firing arc of a battery. A cannon's FireAngle is its whole arc (17173 ship/05: standard 90, howitzer 60, buckshot 160,
    /// long cannon 45 degrees; the item tooltip shows it as "Firing Angle"), centred on the beam, so a target bears when it
    /// lies within FireAngle / 2 of the beam. slackDegrees widens that for the difference between the server's dead-reckoned
    /// heading and the heading the client shows while the ship turns.
    /// </summary>
    public static bool InFiringArc(double relativeTenths, int side, float fireAngle, float slackDegrees)
        => OffBeamTenths(relativeTenths, side) <= HalfArcTenths(fireAngle, slackDegrees);

    public static double HalfArcTenths(float fireAngle, float slackDegrees)
        => (Math.Clamp(fireAngle, 1f, 180f) / 2.0 + Math.Max(0f, slackDegrees)) * 10.0;

    public static VolleyDamage Volley(int hits, int cannonAttack, AmmunitionDefinition ball, int armourHull, int armourSail, int percent = 100,
        Random? random = null)
    {
        if (hits <= 0) return new VolleyDamage(0, 0, 0);
        double power = (double)hits * Math.Max(0, cannonAttack) * percent / 100.0;
        int hull = ball.Hull <= 0 ? 0 : Math.Max(hits, (int)Math.Round(power * ball.Hull) - Math.Max(0, armourHull));
        int sail = ball.Sail <= 0 ? 0 : Math.Max(hits, (int)Math.Round(power * ball.Sail) - Math.Max(0, armourSail));
        double crew = power * Math.Max(0, ball.Sailor);
        int sailors = (int)Math.Floor(crew);
        if ((random ?? Random.Shared).NextDouble() < crew - sailors) sailors++;
        return new VolleyDamage(hull, sail, sailors);
    }

    public static float ShipSpeed(ShipRules rules, float baseSpeed, int propulsion, float sailFraction, int sailHp, int sailMax,
        int healthySailors, int sailorsBase, int load, int loadMax, float stanceFactor)
    {
        float reference = Math.Max(1, rules.ReferencePropulsion);
        float drive = 1f + (propulsion - reference) / reference * rules.PropulsionWeight;
        // Sail durability: no loss of speed down to SailSlowdownPercent (66 %), then down to NoSailSpeedFactor at 0
        // (vc.woniu.com 2008 woniu/rules_found.csv row 4; research v4 rules_found_v4.csv row 29: "below 66 % the ship slows").
        float sailShare = sailMax <= 0 ? 1f : Math.Clamp((float)sailHp / sailMax, 0f, 1f);
        float knee = Math.Clamp(rules.SailSlowdownPercent / 100f, 0.01f, 1f);
        float cloth = sailShare >= knee ? 1f : rules.NoSailSpeedFactor + (1f - rules.NoSailSpeedFactor) * sailShare / knee;
        // Full speed with 42 % of the crew limit plus one (52pk guide, research v6/rules_found.csv rows 70 and 90).
        int needed = (int)Math.Ceiling(sailorsBase * rules.FullSpeedCrewPercent / 100f) + 1;
        float crew = Math.Clamp((float)healthySailors / Math.Max(1, needed), rules.NoCrewSpeedFactor, 1f);
        float cargo = 1f;
        float limit = rules.OverloadPercent / 100f;
        float carried = loadMax <= 0 ? 0f : (float)load / loadMax;
        if (carried > limit && limit < 1f)
            cargo = Math.Clamp(1f - (1f - rules.FullLoadSpeedFactor) * (carried - limit) / (1f - limit), rules.FullLoadSpeedFactor, 1f);
        return MathF.Max(rules.MinimumSpeed, baseSpeed * MathF.Max(0.1f, drive) * sailFraction * cloth * crew * cargo * stanceFactor);
    }

    public static int TurnRate(ShipRules rules, int turning, int hull, int hullMax, int bonusPercent = 0)
    {
        float damage = hullMax <= 0 ? 1f : Math.Clamp((float)hull / hullMax, 0f, 1f);
        float factor = rules.WreckedTurnFactor + (1f - rules.WreckedTurnFactor) * damage;
        return Math.Clamp((int)(turning * rules.TurnRatePerPoint * factor * (100 + bonusPercent) / 100f), 30, 1800);
    }
}
