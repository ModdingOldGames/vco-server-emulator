using VoyageCentury.Core.Data;
using VoyageCentury.Core.Sessions;

namespace VoyageCentury.Core.Sessions;

/// <summary>
/// The last fight of a road by the server's rules, with the ground between the two: a gun reaches 12 m, the enemy walks 3.5 m/s in legs of one
/// second and strikes within 2.5 m, and nobody recovers while he fights (CharacterRules.CombatRegenPauseSeconds). BossFightSim keeps
/// everybody in reach and lets him recover, which promised too much. Held against real fights by OverlandGunnerTests
/// (docs/design/expeditions.md 5).
/// </summary>
public sealed class OverlandFightSim(CombatRuleSet combat)
{
    /// <summary>A captain or companion as he stands there: his weapon and gear, their skills and effects, and the potions in his bag.</summary>
    public static SimFighter Of(ServerContext context, ClientSession s) => new()
    {
        Name = s.Name, Role = s.FightingSkill() == "SKILL_SHOT" ? "ranged" : "melee", MaxHp = s.MaxHp, MaxSp = s.MaxSp, Attack = s.Properties.Int("AT"), Defence = s.Properties.Int("DF"),
        Hit = s.Properties.Int("HitRatio"), Dodge = s.Properties.Int("DodgeRatio"), AttackMilliseconds = context.Data.Rules.Combat.AttackMilliseconds.GetValueOrDefault(s.FightingSkill(), 700),
        PotionPulse = context.Data.Rules.Character.PotionPerSecond + context.Data.Rules.Character.PotionPerHealingLevel * s.UniqueSkillLevel("US_HEAL"), Skills = SimFighter.SkillsOf(s),
        GearCritical = s.GearEffect(GearEffects.Critical), GearDamage = s.GearEffect(GearEffects.Damage), GearReduction = s.GearEffect(GearEffects.Reduction), GearParry = s.GearEffect(GearEffects.Parry),
        Potions = [.. s.Items.Values.Where(i => i.Amount > 0 && context.Data.HealOf(i.Name) > 0).GroupBy(i => i.Name).Select(g => new SimPotion
        {
            Name = g.Key, Heal = context.Data.HealOf(g.Key), Instant = context.Data.InstantOf(g.Key), Carried = g.Sum(i => i.Amount),
            CoolingKind = ItemCatalog.Number(g.Key, "CoolingKind"), CoolMilliseconds = ItemCatalog.Number(g.Key, "CoolTime"),
        }.Fresh())],
    };

    private const int Step = 250;
    // WorldSettings.RunSpeed: with the 5 m/s of the first version whoever stepped back got a metre and a half too far away (measured 2026-12-28)
    private const float RunSpeed = 4, Beside = 4.5f, StepBack = 7;

    /// <summary>What a gunner does who plays sensibly: after every second shot he steps back from an enemy beside him.</summary>
    public const int Sensible = 50;

    /// <summary>What happened in all fights together, to hold against real ones: seconds, the first one's swings, hits and damage, the enemy's blows, hits and damage, and what potions gave back.</summary>
    public sealed class Tally { public double Seconds, Swings, Hits, Dealt, Blows, Landed, Taken, Healed, Drunk; }
    public Tally Seen { get; } = new();

    private sealed class Man(SimFighter who)
    {
        public readonly SimFighter Who = who;
        public readonly long[] Until = new long[who.Skills.Count], Ready = new long[who.Skills.Count];
        public double Hp = who.MaxHp, Sp = who.MaxSp, Pool;
        public int Left = who.Potions.Sum(p => p.Carried);
        /// <summary>Bottles left of each potion and the end of each cooling kind (ClientSession.UseItem: one CoolTime per CoolingKind).</summary>
        public readonly int[] Stock = [.. who.Potions.Select(p => p.Carried)];
        public readonly Dictionary<int, long> Cooling = [];

        public SimPotion? Bottle(Func<SimPotion, bool> kind, long now) => Who.Potions.Select((p, i) => (p, i))
            .Where(x => kind(x.p) && Stock[x.i] > 0 && (x.p.CoolingKind <= 0 || !Cooling.TryGetValue(x.p.CoolingKind, out long until) || until <= now))
            .Select(x => x.p).MaxBy(p => p.Heal);

        public void Drink(SimPotion potion, long now)
        {
            Stock[Who.Potions.IndexOf(potion)]--;
            Left--;
            if (potion.CoolingKind > 0 && potion.CoolMilliseconds > 0) Cooling[potion.CoolingKind] = now + potion.CoolMilliseconds;
        }
        public long Next, Walks, Asked;
        /// <summary>Metres still to go on the way back (he runs on for a moment while he already aims again).</summary>
        public float Far;
        public float Gap;
        public bool Gun => Who.Role == "ranged";
        public int Plus(Func<SimSkill, int> stat, long now) => Who.Skills.Where((_, i) => Until[i] > now).Sum(stat);

        /// <summary>His gear's skills as ClientSession.UseItemSkills: the guarding ones below 70 % of his hit points, the others with his blow.</summary>
        public void Use(bool struck, long now)
        {
            if (struck && Hp * 100 >= (Who.MaxHp + Plus(k => k.MaxHp, now)) * ClientSession.ItemSkillGuardPercent) return;
            for (int i = 0; i < Until.Length; i++)
            {
                SimSkill skill = Who.Skills[i];
                if (skill.Guarding != struck || Sp < skill.SpCost || Until[i] > now || Ready[i] > now) continue;
                (Until[i], Ready[i]) = (now + skill.Seconds * 1000L, now + skill.Cooldown * 1000L);
                Sp -= skill.SpCost;
            }
        }
    }

    /// <summary>Fights won out of a hundred, and what is left of the first one's hit points on average after a won one. The enemy holds to the first who still stands; steps = after so many of a hundred shots a gunner steps back.</summary>
    public (double Won, double Left) Run(IReadOnlyList<SimFighter> party, MonsterDefinition enemy, int steps = Sensible, float distance = 8, int fights = 200)
    {
        List<double> won = [.. Enumerable.Range(1, fights).AsParallel().WithDegreeOfParallelism(4).Select(seed => Fight(party, enemy, steps, distance, new Random(seed))).Where(left => left >= 0)];
        return (100.0 * won.Count / fights, won.Count == 0 ? 0 : won.Average());
    }

    /// <summary>What is left of the first one's hit points in percent, or -1 when all have fallen.</summary>
    private double Fight(IReadOnlyList<SimFighter> party, MonsterDefinition enemy, int steps, float distance, Random random)
    {
        List<Man> men = [.. party.Select(p => new Man(p) { Gap = distance })];
        double foe = enemy.Hp;
        var seen = new Tally();
        double Over(double left, long at)
        {
            lock (Seen)
            {
                Seen.Seconds += at / 1000.0; Seen.Swings += seen.Swings; Seen.Hits += seen.Hits; Seen.Dealt += seen.Dealt;
                Seen.Blows += seen.Blows; Seen.Landed += seen.Landed; Seen.Taken += seen.Taken; Seen.Healed += seen.Healed; Seen.Drunk += seen.Drunk;
            }
            return left;
        }
        float reach = enemy.Reach > 0 ? enemy.Reach : combat.MeleeReach;
        long strikes = 1500;
        bool Lands(int hit, int dodge) => random.Next(100) < CombatRules.HitPercent(combat, hit, dodge);
        for (long now = 0; now < 900_000; now += Step)
        {
            Man? target = men.Find(m => m.Hp > 0);
            if (target == null) return Over(-1, now);
            // the world moves its enemies once a second: each walks a leg or strikes, and one who has just walked strikes a second later
            bool acts = now % 1000 == 0, shoots = acts && enemy.ShotPercent > 0 && target.Gap > reach && target.Gap <= MonsterDefinition.ShotReach && now >= strikes, walks = acts && !shoots && target.Gap > reach;
            if (acts)
            {
                if (walks) target.Gap -= Math.Min(target.Gap - World.HaltGap(enemy, combat), combat.MonsterChaseSpeed * 0.95f);
                foreach (Man man in men.Where(m => m.Hp > 0 && m.Pool > 0))
                {
                    double drunk = Math.Min(man.Pool, man.Who.PotionPulse);
                    man.Pool -= drunk;
                    double old = man.Hp;
                    man.Hp = Math.Min(man.Who.MaxHp + man.Plus(k => k.MaxHp, now), man.Hp + drunk);
                    seen.Healed += man.Hp - old;
                }
            }
            if (shoots || acts && !walks && target.Gap <= reach && now >= strikes)
            {
                strikes = CombatRules.NextBlowAt(strikes, now, CombatRules.MonsterAttackMilliseconds(combat, enemy));
                seen.Blows++;
                if (Lands(CombatRules.MonsterHit(combat, enemy), target.Who.Dodge + target.Plus(k => k.Dodge, now)))
                {
                    int blow = CombatRules.Damage(combat, enemy.Attack, target.Who.Defence + target.Plus(k => k.Defence, now), dice: random);
                    if (shoots) blow = Math.Max(1, blow * enemy.ShotPercent / 100);
                    if (Math.Min(target.Who.GearParry + target.Plus(k => k.Parry, now), combat.ParryCapPercent) is > 0 and var parry && random.Next(100) < parry) blow = Math.Max(1, blow * combat.ParryDamagePercent / 100);
                    double taken = CombatRules.Taken(blow, -target.Who.DamageReducePercent - target.Plus(k => k.DamageReducePercent, now), target.Who.GearReduction);
                    (seen.Landed, seen.Taken) = (seen.Landed + 1, seen.Taken + taken);
                    target.Hp -= taken;
                    target.Use(struck: true, now);
                }
            }
            // drinking as BossFightSim.Potions (one rule for both reckonings, 2026-12-28): an instant potion below 40 % of the hit points,
            // a lasting one below 80 % when none is still paying out; each cooling kind on its CoolTime
            foreach (Man man in men.Where(m => m.Hp > 0 && m.Left > 0))
            {
                double top = man.Who.MaxHp + man.Plus(k => k.MaxHp, now);
                if (man.Hp < 0.4 * top && man.Bottle(p => p.Instant && p.Heal > 0, now) is { } instant)
                {
                    man.Drink(instant, now);
                    man.Hp = Math.Min(top, man.Hp + instant.Heal);
                    if (man == men[0]) seen.Drunk++;
                }
                if (man.Pool <= 0 && man.Hp < 0.8 * top && man.Bottle(p => !p.Instant && p.Heal > 0, now) is { } lasting)
                {
                    man.Drink(lasting, now);
                    man.Pool = lasting.Heal;
                    if (man == men[0]) seen.Drunk++;
                }
            }
            // the players act after the enemy, as in the server: whoever steps back no longer escapes a blow that has just fallen (measured 2026-12-28)
            foreach (Man man in men.Where(m => m.Hp > 0))
            {
                float own = man.Gun ? combat.AttackReach.GetValueOrDefault("SKILL_SHOT", 12) : combat.MeleeReach, step = RunSpeed * Step / 1000;
                if (man.Far > 0) { man.Gap += Math.Min(step, man.Far); man.Far -= step; }
                if (now < man.Walks) continue;
                if (man == target && man.Gun && man.Gap < Beside && man.Next > now && man.Asked != man.Next)
                {
                    man.Asked = man.Next;
                    if (random.Next(100) < steps) { man.Walks = now + 1500; man.Gap += step; man.Far = StepBack - step; continue; }
                }
                if (man.Gap > own) { man.Gap = Math.Max(man.Gun ? own - 1.5f : own * 0.7f, man.Gap - step); continue; }
                if (now < man.Next) continue;
                man.Next = now + man.Who.AttackMilliseconds;
                if (man == men[0]) seen.Swings++;
                if (!Lands(man.Who.Hit + man.Plus(k => k.Hit, now), CombatRules.MonsterDodge(combat, enemy))) continue;
                double before = foe;
                int struck = Math.Max(1, CombatRules.Damage(combat, man.Who.Attack + man.Plus(k => k.Attack, now), enemy.Defence, dice: random) * (100 + man.Who.DamageDealtPercent + man.Who.GearDamage + man.Plus(k => k.DamagePercent, now)) / 100);
                if (man.Who.GearCritical + man.Plus(k => k.CritPercent, now) is > 0 and var critical && random.Next(100) < critical) struck = struck * combat.CriticalDamagePercent / 100;
                foe -= struck;
                if (man == men[0]) (seen.Hits, seen.Dealt) = (seen.Hits + 1, seen.Dealt + before - Math.Max(0, foe));
                man.Use(struck: false, now);
                if (foe <= 0) return Over(Math.Max(0, 100 * men[0].Hp / men[0].Who.MaxHp), now);
            }
        }
        return Over(-1, 900_000);
    }
}
