using VoyageCentury.Core.Data;

namespace VoyageCentury.Core.Sessions;

/// <summary>One party member of a boss fight simulation: stats as the server computes them (ClientSession.ComputeStats).</summary>
public sealed class SimFighter
{
    public string Name { get; init; } = "";
    /// <summary>"tank", "melee", "ranged" or "healer".</summary>
    public string Role { get; init; } = "melee";
    public int MaxHp { get; init; }
    public int MaxSp { get; init; }
    public int Attack { get; init; }
    public int Defence { get; init; }
    public int Hit { get; init; }
    public int Dodge { get; init; }
    public int AttackMilliseconds { get; init; } = 700;
    /// <summary>Damage taken reduction (percent) of the fighter's stance, route passives and buffs.</summary>
    public int DamageReducePercent { get; init; }
    /// <summary>Morale: HP absorbed per SP spent (0 = none; research secB: 2, Improved Morale 3-5).</summary>
    public int MoraleHpPerSp { get; init; }
    /// <summary>Can stun the boss (Stunning / Immobilising shot, research secB: 60 s cooldown).</summary>
    public bool Stunner { get; init; }
    /// <summary>Immune to sleep and silence (a cleansing potion / Holy Defense up when the boss casts).</summary>
    public bool Immune { get; init; }

    /// <summary>Potions the fighter carries into the fight (counts are per fight: Fresh() gives the full supply back).</summary>
    public List<SimPotion> Potions { get; init; } = [];
    /// <summary>HP or SP a lasting potion restores a second (CharacterRules.PotionPerSecond + PotionPerHealingLevel x Healing).</summary>
    public int PotionPulse { get; init; } = 5;

    internal int Hp, Sp;
    internal double HpCarry, SpCarry;
    internal int HealPool, SpPool;
    internal readonly Dictionary<int, long> CoolingUntil = [];
    public int PotionsUsed { get; internal set; }
    internal float X, Z;
    internal long NextAttack, NextStun, SleepUntil, SilenceUntil, NextHeal, NextGroupHeal;
    internal float TargetX, TargetZ;
    internal bool Moving;
    public int Deaths { get; internal set; }
    public long DamageDealt { get; internal set; }
    public long DamageTaken { get; internal set; }
    internal bool Alive => Hp > 0;

    /// <summary>The same fighter with full HP / SP, no deaths and the full potion supply.</summary>
    public SimFighter Fresh(string? name = null) => new()
    {
        Name = name ?? Name, Role = Role, MaxHp = MaxHp, MaxSp = MaxSp, Attack = Attack, Defence = Defence, Hit = Hit, Dodge = Dodge,
        AttackMilliseconds = AttackMilliseconds, DamageReducePercent = DamageReducePercent, MoraleHpPerSp = MoraleHpPerSp, Stunner = Stunner,
        Immune = Immune, PotionPulse = PotionPulse, Potions = Potions.Select(p => p.Fresh()).ToList(),
    };
}

/// <summary>A potion kind in a fighter's bag (GoodsDefinition Heal / Sp / Instant, the article's CoolingKind and CoolTime).</summary>
public sealed class SimPotion
{
    public string Name { get; init; } = "";
    public int Heal { get; init; }
    public int Sp { get; init; }
    public bool Instant { get; init; }
    public int CoolingKind { get; init; }
    public int CoolMilliseconds { get; init; }
    public int Carried { get; init; }
    public int Left { get; internal set; }
    public SimPotion Fresh() => new() { Name = Name, Heal = Heal, Sp = Sp, Instant = Instant, CoolingKind = CoolingKind, CoolMilliseconds = CoolMilliseconds, Carried = Carried, Left = Carried };
}

public sealed class SimResult
{
    public string Boss { get; init; } = "";
    public bool Cleared { get; set; }
    public int Seconds { get; set; }
    /// <summary>The fight's length at the simulation step (250 ms); Seconds is it truncated.</summary>
    public long Milliseconds { get; set; }
    public int Deaths { get; set; }
    public int Storms { get; set; }
    public int StormsInterrupted { get; set; }
    public long StormDamageTaken { get; set; }
    public int Executions { get; set; }
    public int Sleeps { get; set; }
    public int AddsKilled { get; set; }
    /// <summary>Potions the party drank, in the fight and in the rest after it.</summary>
    public int PotionsUsed { get; set; }
    /// <summary>Seconds of sitting after the fight (with the healer's heals and the potions still working) until every living
    /// fighter has full HP and SP again (Run with rest: true; capped at 1,800).</summary>
    public int RestSeconds { get; set; }
    /// <summary>Lowest HP share (percent) a living fighter has when the fight ends (the rest before the next pull).</summary>
    public int HpLeftPercent { get; set; } = 100;
    public string Log { get; set; } = "";
    public override string ToString()
        => $"{Boss}: {(Cleared ? "cleared" : "FAILED")} in {Seconds / 60}:{Seconds % 60:00}, deaths {Deaths}, storms {Storms} ({StormsInterrupted} interrupted, {StormDamageTaken} damage taken), executions {Executions}, sleeps {Sleeps}, adds killed {AddsKilled}";
}

/// <summary>
/// A seeded simulation of a 5-player party against an instance floor boss of the 0.70 research (research070.json Bosses,
/// World.Bosses.cs): the same hit and damage formulas (CombatRules), the boss's own stats and adds (MonsterDefinitions of
/// the floor, SummonedBy), and the boss mechanics as the server runs them: add waves, area storms with their warning,
/// radius and stun interrupt, sleep (woken by damage, resisted by Immune), silence, execute, second phase with defence loss.
/// The party plays "correctly" (docs/instances-colonies-arenas.md "Fighting the floor bosses"): the tank holds the boss, the
/// melee kill the adds first, the gunner stuns the boss when it gathers a storm, everybody else in the circle steps out
/// during the warning and comes back, the next fighter holds the boss while its target sleeps, the healer
/// heals (research secB: Instant Heal = the caster's Max SP, 5 s cooldown, 100 SP; Group Heal 300 SP, 10 s, 10 m - its
/// amount, a quarter of Max SP, is [server]), and fighters drink the potions they carry as a player would: an instant one (each
/// kind on its CoolTime) below 40 % HP, a lasting HP potion below 80 % when none is working, a lasting SP potion whenever its
/// SP fits; lasting potions pay PotionPulse a second (ClientSession.PulsePotions).
/// </summary>
public sealed class BossFightSim
{
    private readonly CombatRuleSet _combat;
    private readonly CharacterRules _body;
    private readonly Random _random;
    private const int Step = 250;
    private const float RunSpeed = 5f;
    private const float MeleeRange = 2f, RangedRange = 10f;

    public BossFightSim(CombatRuleSet combat, CharacterRules body, int seed)
    {
        _combat = combat;
        _body = body;
        _random = new Random(seed);
    }

    private bool Chance(int percent) => percent > 0 && _random.Next(100) < percent;

    private int Damage(int attack, int defence, int percent = 100)
    {
        double raw = CombatRules.Raw(_combat, attack, defence);
        double spread = 1.0 + (_random.NextDouble() * 2.0 - 1.0) * Math.Max(0, _combat.DamageSpreadPercent) / 100.0;
        return Math.Max(1, (int)Math.Round(raw * spread * percent / 100.0));
    }

    private sealed class SimMonster
    {
        public MonsterDefinition Definition = null!;
        public int Hp;
        public float X, Z;
        public long NextAttack;
        public long StunnedUntil;
        public SimFighter? Target;
        public bool Alive => Hp > 0;
    }

    /// <summary>Runs the fight for at most limitSeconds (an instance copy lives 120-180 minutes).</summary>
    public SimResult Run(MonsterDefinition boss, BossRule? rule, IReadOnlyList<MonsterDefinition> adds, IReadOnlyList<SimFighter> party, int limitSeconds = 7200, bool rest = false)
    {
        var result = new SimResult { Boss = boss.Name };
        var log = new System.Text.StringBuilder();
        var main = new SimMonster { Definition = boss, Hp = boss.Hp };
        var minions = new List<SimMonster>();
        foreach (SimFighter f in party) { f.Hp = f.MaxHp; f.Sp = f.MaxSp; }
        void Place()
        {
            int ring = 0;
            foreach (SimFighter f in party.Where(f => f.Alive && f.SleepUntil <= Now && !f.Moving))
            {
                float range = f.Role is "ranged" or "healer" ? RangedRange : MeleeRange;
                double angle = ring++ * 1.2566;
                f.X = main.X + range * (float)Math.Cos(angle);
                f.Z = main.Z + range * (float)Math.Sin(angle);
            }
        }
        long now = 0;
        Now = 0;
        SimFighter? tank = party.FirstOrDefault(f => f.Role == "tank") ?? party[0];
        main.Target = tank;
        Place();
        long nextWave = 0, nextStorm = rule is { AoePerSecond: > 0, AoeEverySeconds: > 0 } ? rule.AoeEverySeconds * 500L : long.MaxValue;
        long castAt = 0, stormUntil = 0, nextSleep = long.MaxValue, nextRegen = _body.RegenerationSeconds * 1000L;
        float stormX = 0, stormZ = 0;
        int defenceLoss = 0;
        long defenceLossUntil = 0;
        bool secondPhase = false;
        MonsterDefinition? phaseTwo = rule is { SummonOnDeath: true } ? adds.FirstOrDefault() : null;
        int attackDelay = _combat.MonsterAttackMilliseconds;
        long nextPulse = 1000;

        for (now = 0; now <= limitSeconds * 1000L; now += Step)
        {
            Now = now;
            if (party.All(f => !f.Alive)) break;
            // ---- adds: waves below the HP share, as World.TickBosses
            if (rule is { SummonCount: > 0, SummonOnDeath: false, SummonEverySeconds: > 0 } && main.Alive
                && (rule.SummonBelowPercent >= 100 || 100L * main.Hp < (long)boss.Hp * rule.SummonBelowPercent))
            {
                if (nextWave == 0) nextWave = rule.SummonBelowPercent >= 100 ? now + rule.SummonEverySeconds * 1000L : now;
                if (now >= nextWave)
                {
                    nextWave = now + rule.SummonEverySeconds * 1000L;
                    int woken = 0;
                    foreach (MonsterDefinition add in adds)
                    {
                        if (woken >= rule.SummonCount) break;
                        if (minions.Any(m => m.Definition == add && m.Alive)) continue;
                        minions.RemoveAll(m => m.Definition == add);
                        minions.Add(new SimMonster { Definition = add, Hp = add.Hp, X = main.X + 2, Z = main.Z, Target = main.Target, NextAttack = now + attackDelay / 2 });
                        woken++;
                    }
                }
            }
            // ---- storm warning, interrupt, storm
            if (rule != null && main.Alive && castAt == 0 && now >= nextStorm && now >= stormUntil)
            {
                castAt = now + Math.Max(0, rule.AoeWarningSeconds) * 1000L;
                stormX = main.X;
                stormZ = main.Z;
                result.Storms++;
                SimFighter? stunner = party.FirstOrDefault(f => f.Stunner && f.Alive && now >= f.NextStun && f.SleepUntil <= now && f.SilenceUntil <= now);
                if (stunner != null && rule.AoeInterruptible)
                {
                    stunner.NextStun = now + 60_000;
                    if (Chance(CombatRules.HitPercent(_combat, stunner.Hit, CombatRules.MonsterDodge(_combat, boss)))) main.StunnedUntil = now + 5000;
                }
                // everybody inside the circle who can move steps out during the warning
                foreach (SimFighter f in party.Where(f => f.Alive && f.SleepUntil <= now))
                {
                    float dx = f.X - stormX, dz = f.Z - stormZ, d = MathF.Sqrt(dx * dx + dz * dz);
                    if (d > rule.AoeRadius) continue;
                    if (d < 0.01f) { dx = 1; dz = 0; d = 1; }
                    f.TargetX = stormX + dx / d * (rule.AoeRadius + 2);
                    f.TargetZ = stormZ + dz / d * (rule.AoeRadius + 2);
                    f.Moving = true;
                }
            }
            if (rule != null && castAt != 0 && now < castAt && rule.AoeInterruptible && now < main.StunnedUntil)
            {
                castAt = 0;
                nextStorm = now + rule.AoeEverySeconds * 1000L;
                result.StormsInterrupted++;
                foreach (SimFighter f in party) f.Moving = false;
                Place();
            }
            if (rule != null && castAt != 0 && now >= castAt)
            {
                castAt = 0;
                nextStorm = now + rule.AoeEverySeconds * 1000L;
                stormUntil = now + Math.Max(1, rule.AoeSeconds) * 1000L;
                if (rule.SleepSeconds > 0) nextSleep = now + Math.Max(1, rule.AoeSeconds) * 1000L;
                foreach (SimFighter f in party.Where(f => f.Alive && InCircle(f, stormX, stormZ, rule.AoeRadius) && !f.Immune))
                    f.SilenceUntil = now + rule.SilenceSeconds * 1000L;
            }
            if (rule != null && now < stormUntil && now % 1000 == 0)
                foreach (SimFighter f in party.Where(f => f.Alive && InCircle(f, stormX, stormZ, rule.AoeRadius)))
                {
                    int before = f.Hp;
                    Hurt(f, rule.AoePerSecond, raw: true);
                    result.StormDamageTaken += before - Math.Max(0, f.Hp);
                }
            if (rule != null && now >= stormUntil && party.Any(f => f.Moving) && castAt == 0)
            {
                foreach (SimFighter f in party) f.Moving = false;
                Place();
            }
            // ---- sleep: when the storm ends, the boss's target; the boss turns on the next fighter (World.TickSleep)
            if (rule is { SleepSeconds: > 0 } && now >= nextSleep && main.Alive && main.Target is { } sleeper)
            {
                nextSleep = rule.AoeEverySeconds > 0 ? now + rule.AoeEverySeconds * 1000L : long.MaxValue;
                if (!sleeper.Immune)
                {
                    sleeper.SleepUntil = now + rule.SleepSeconds * 1000L;
                    result.Sleeps++;
                    SimFighter? next = party.Where(f => f.Alive && f != sleeper && f.SleepUntil <= now).OrderBy(f => f.Role == "melee" ? 0 : f.Role == "tank" ? 1 : 2).FirstOrDefault();
                    if (next != null) main.Target = next;
                }
            }
            // ---- movement
            foreach (SimFighter f in party.Where(f => f.Moving && f.Alive && f.SleepUntil <= now))
            {
                float dx = f.TargetX - f.X, dz = f.TargetZ - f.Z, d = MathF.Sqrt(dx * dx + dz * dz), stepLen = RunSpeed * Step / 1000f;
                if (d <= stepLen) { f.X = f.TargetX; f.Z = f.TargetZ; }
                else { f.X += dx / d * stepLen; f.Z += dz / d * stepLen; }
            }
            // ---- monsters strike
            foreach (SimMonster monster in minions.Where(m => m.Alive).Prepend(main).Where(m => m.Alive).ToList())
            {
                if (monster.Target is not { Alive: true } || (monster == main && monster.Target.SleepUntil > now))
                    monster.Target = party.Where(f => f.Alive && f.SleepUntil <= now).OrderBy(f => f.Role == "tank" ? 0 : f.Role == "melee" ? 1 : 2).FirstOrDefault()
                        ?? party.FirstOrDefault(f => f.Alive);
                if (monster.Target == null || now < monster.NextAttack || now < monster.StunnedUntil) continue;
                monster.NextAttack = now + CombatRules.MonsterAttackMilliseconds(_combat, monster.Definition);
                SimFighter victim = monster.Target;
                if (!Chance(CombatRules.HitPercent(_combat, CombatRules.MonsterHit(_combat, monster.Definition), victim.Dodge))) continue;
                int taken = Damage(monster.Definition.Attack, Math.Max(0, victim.Defence - (now < defenceLossUntil ? defenceLoss : 0)));
                if (monster == main && rule is { ExecuteBelowHp: > 0 } && victim.Hp < rule.ExecuteBelowHp)
                {
                    taken = Math.Max(taken, victim.Hp);
                    result.Executions++;
                }
                Hurt(victim, taken, raw: false);
            }
            // ---- potions
            Potions(party, now, ref nextPulse);
            // ---- party acts
            foreach (SimFighter f in party.Where(f => f.Alive && f.SleepUntil <= now && !f.Moving))
            {
                if (f.Role == "healer" && Heal(f, party, now, 70)) continue;
                if (now < f.NextAttack) continue;
                f.NextAttack = now + f.AttackMilliseconds;
                SimMonster? target = f.Role == "melee" ? minions.FirstOrDefault(m => m.Alive) ?? (main.Alive ? main : null) : main.Alive ? main : minions.FirstOrDefault(m => m.Alive);
                if (target == null) continue;
                if (!Chance(CombatRules.HitPercent(_combat, f.Hit, CombatRules.MonsterDodge(_combat, target.Definition)))) continue;
                int dealt = Damage(f.Attack, target.Definition.Defence);
                target.Hp -= dealt;
                f.DamageDealt += dealt;
                if (target.Hp > 0) continue;
                if (target != main) { result.AddsKilled++; continue; }
                if (phaseTwo != null && !secondPhase)
                {
                    secondPhase = true;
                    main = new SimMonster { Definition = phaseTwo, Hp = phaseTwo.Hp, X = main.X, Z = main.Z, Target = tank, NextAttack = now + attackDelay / 2 };
                    defenceLoss = rule!.DefenceLoss;
                    defenceLossUntil = now + Math.Max(1, rule.DefenceLossSeconds) * 1000L;
                    log.AppendLine($"{now / 1000}s: second phase {phaseTwo.Name} {phaseTwo.Hp} HP");
                }
            }
            // ---- regeneration (CharacterRules.HpPerTick / SpPerTick, as ClientSession.Regenerate, every RegenerationSeconds)
            if (now >= nextRegen)
            {
                nextRegen = now + _body.RegenerationSeconds * 1000L;
                Regenerate(party, 100);
            }
            if (!main.Alive && (phaseTwo == null || secondPhase))
            {
                result.Cleared = true;
                break;
            }
        }
        result.Seconds = (int)(now / 1000);
        result.Milliseconds = now;
        if (rest && result.Cleared && party.Any(f => f.Alive))
        {
            // Sit down (RestRegenerationPercent) until everybody is full; the healer keeps healing, the potions keep working.
            long start = now, end = now + 1_800_000L;
            int seated = Math.Max(100, _body.RestRegenerationPercent);
            nextRegen = now + _body.RegenerationSeconds * 1000L;
            while (now < end && party.Any(f => f.Alive && (f.Hp < f.MaxHp || f.Sp < f.MaxSp)))
            {
                now += Step;
                Now = now;
                Potions(party, now, ref nextPulse);
                SimFighter? healer = party.FirstOrDefault(f => f.Role == "healer" && f.Alive);
                if (healer != null) Heal(healer, party, now, 100);
                if (now >= nextRegen)
                {
                    nextRegen = now + _body.RegenerationSeconds * 1000L;
                    Regenerate(party, seated);
                }
            }
            result.RestSeconds = (int)((now - start) / 1000);
        }
        result.PotionsUsed = party.Sum(f => f.PotionsUsed);
        result.Deaths = party.Sum(f => f.Deaths);
        result.Cleared &= party.Any(f => f.Alive);
        result.HpLeftPercent = party.Where(f => f.Alive).Select(f => (int)(100L * f.Hp / Math.Max(1, f.MaxHp))).DefaultIfEmpty(0).Min();
        result.Log = log.ToString();
        return result;
    }

    private long Now { get; set; }

    private void Regenerate(IReadOnlyList<SimFighter> party, int percent)
    {
        foreach (SimFighter f in party.Where(f => f.Alive))
        {
            f.HpCarry += _body.HpPerTick(f.MaxHp) * percent / 100.0;
            f.SpCarry += _body.SpPerTick(f.MaxSp) * percent / 100.0;
            int hp = (int)f.HpCarry, sp = (int)f.SpCarry;
            f.HpCarry -= hp;
            f.SpCarry -= sp;
            f.Hp = Math.Min(f.MaxHp, f.Hp + hp);
            f.Sp = Math.Min(f.MaxSp, f.Sp + sp);
        }
    }

    /// <summary>Drinking (ClientSession.UseItem: one article a use, each CoolingKind on its CoolTime) and the lasting potions'
    /// pulse every second (ClientSession.PulsePotions: the HP pool ends when HP is full).</summary>
    private static void Potions(IReadOnlyList<SimFighter> party, long now, ref long nextPulse)
    {
        foreach (SimFighter f in party.Where(f => f.Alive && f.SleepUntil <= now))
        {
            bool Ready(SimPotion p) => p.Left > 0 && (p.CoolingKind <= 0 || !f.CoolingUntil.TryGetValue(p.CoolingKind, out long until) || until <= now);
            void Drink(SimPotion p)
            {
                p.Left--;
                f.PotionsUsed++;
                if (p.CoolingKind > 0 && p.CoolMilliseconds > 0) f.CoolingUntil[p.CoolingKind] = now + p.CoolMilliseconds;
            }
            if (f.Hp * 100L < f.MaxHp * 40L && f.Potions.Where(p => p.Instant && p.Heal > 0 && Ready(p)).MaxBy(p => p.Heal) is { } instant)
            {
                Drink(instant);
                f.Hp = Math.Min(f.MaxHp, f.Hp + instant.Heal);
            }
            if (f.HealPool <= 0 && f.Hp * 100L < f.MaxHp * 80L && f.Potions.Where(p => !p.Instant && p.Heal > 0 && Ready(p)).MaxBy(p => p.Heal) is { } lasting)
            {
                Drink(lasting);
                f.HealPool += lasting.Heal;
            }
            if (f.SpPool <= 0 && f.Potions.Where(p => !p.Instant && p.Sp > 0 && Ready(p) && f.Sp + p.Sp <= f.MaxSp).MaxBy(p => p.Sp) is { } refresh)
            {
                Drink(refresh);
                f.SpPool += refresh.Sp;
            }
        }
        if (now < nextPulse) return;
        nextPulse = now + 1000;
        foreach (SimFighter f in party.Where(f => f.Alive))
        {
            if (f.HealPool > 0)
            {
                int amount = Math.Min(f.PotionPulse, f.HealPool);
                f.HealPool -= amount;
                f.Hp = Math.Min(f.MaxHp, f.Hp + amount);
                if (f.Hp >= f.MaxHp) f.HealPool = 0;
            }
            if (f.SpPool > 0)
            {
                int amount = Math.Min(f.PotionPulse, f.SpPool);
                f.SpPool -= amount;
                f.Sp = Math.Min(f.MaxSp, f.Sp + amount);
            }
        }
    }

    private static bool InCircle(SimFighter f, float x, float z, float radius)
        => (f.X - x) * (f.X - x) + (f.Z - z) * (f.Z - z) <= radius * radius;

    /// <summary>Damage after the fighter's reduction and Morale (SP pays HP), as ClientSession.ReduceTaken; damage wakes a sleeper.</summary>
    private void Hurt(SimFighter f, int amount, bool raw)
    {
        int taken = f.DamageReducePercent != 0 ? Math.Max(1, amount * Math.Max(0, 100 - f.DamageReducePercent) / 100) : amount;
        if (f.MoraleHpPerSp > 0 && f.Sp > 0)
        {
            int absorbed = Math.Min(taken, f.Sp * f.MoraleHpPerSp);
            f.Sp -= (absorbed + f.MoraleHpPerSp - 1) / f.MoraleHpPerSp;
            taken -= absorbed;
        }
        f.DamageTaken += taken;
        f.SleepUntil = 0;
        f.Hp -= taken;
        if (f.Hp > 0) return;
        f.Hp = 0;
        f.Deaths++;
    }

    /// <summary>Healer: Instant Heal (Max SP, 5 s, 100 SP) on the lowest member under the threshold (70 % in a fight, 100 % at
    /// rest), Group Heal (a quarter of Max SP, 10 s, 300 SP) when two members within 10 m are under 80 %.</summary>
    private bool Heal(SimFighter healer, IReadOnlyList<SimFighter> party, long now, int threshold)
    {
        if (healer.SilenceUntil > now) return false;
        var near = party.Where(f => f.Alive && (f.X - healer.X) * (f.X - healer.X) + (f.Z - healer.Z) * (f.Z - healer.Z) <= 100 + 1e-3).ToList();
        if (now >= healer.NextGroupHeal && healer.Sp >= 300 && near.Count(f => f.Hp * 100 < f.MaxHp * 80) >= 2)
        {
            healer.NextGroupHeal = now + 10_000;
            healer.Sp -= 300;
            foreach (SimFighter f in near) f.Hp = Math.Min(f.MaxHp, f.Hp + healer.MaxSp / 4);
            return true;
        }
        SimFighter? low = party.Where(f => f.Alive && f.Hp * 100L < f.MaxHp * (long)threshold).OrderBy(f => (double)f.Hp / f.MaxHp).FirstOrDefault();
        if (low != null && now >= healer.NextHeal && healer.Sp >= 100)
        {
            healer.NextHeal = now + 5_000;
            healer.Sp -= 100;
            low.Hp = Math.Min(low.MaxHp, low.Hp + healer.MaxSp);
            return true;
        }
        return false;
    }
}
