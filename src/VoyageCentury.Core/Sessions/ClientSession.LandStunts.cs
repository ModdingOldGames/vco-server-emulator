using VoyageCentury.Core.Data;
using VoyageCentury.Core.Logging;
using VoyageCentury.Core.Protocol;
using VoyageCentury.Core.Protocol.Packets;

namespace VoyageCentury.Core.Sessions;

/// <summary>
/// Land stunt mechanics the route passives change (docs/buffs.md "Route passives, procs and combat effects"): Combo Hit
/// (WORK_USKILL_LD) + Swift, Morale (WORK_USKILL_DZ) + Courage, Tornado Slash (WORK_USKILL_XFZ) + Proficiency, Wounding Shot
/// (US_SHOT1) + Enhanced Wounding Shot, Launch Stab (US_SWORD3) + Enhanced Launch Stab; Defensive Stance / Kiss of the Holy
/// Gun hold while moving with their enhancements (ClientSession.Rules.cs OnCourseChanged).
/// </summary>
public sealed partial class ClientSession
{
    /// <summary>Combo Hit: each landed blow adds this much to the next ones (0.70 tree text "Increases the damage by 3 points after every hit").</summary>
    public const int ComboStepDamage = 3;

    /// <summary>Swift: after a miss, Combo Hit goes on with this chance (tree text).</summary>
    public const int SwiftKeepPercent = 50;

    /// <summary>Morale: 1 SP stands for this much HP (tree text "1 SP equals to 2 HP"); Courage raises it to 3 / 4 / 5.</summary>
    public const int MoraleHpPerSp = 2;

    /// <summary>Tornado Slash reaches every enemy within this distance [server].</summary>
    public const float TornadoRadius = 6f;

    /// <summary>Union Spirit (BF3051, "Increases Tornado Slash level by 1").</summary>
    public const string UnionSpiritBuff = "BF3051";

    /// <summary>Wounding Shot holds its target this long (research sec3 "3s+ debuff") [server]; Enhanced Wounding Shot +2.5 s a level.</summary>
    public const double WoundingHoldSeconds = 3;

    /// <summary>A paralysed target does not strike for this long [server].</summary>
    public const int ParalysisSeconds = 2;

    private long _comboUntil;
    private int _comboBonus;

    public bool ComboActive => _comboUntil > GameClock.TickCount64;

    public int ComboBonus => ComboActive ? _comboBonus : 0;

    private void StartCombo(WorkStunt stunt)
    {
        _comboUntil = GameClock.TickCount64 + Math.Max(1, stunt.DurationSeconds > 0 ? stunt.DurationSeconds : 20) * 1000L;
        _comboBonus = 0;
    }

    /// <summary>A landed blow under Combo Hit: the bonus so far, then one step more.</summary>
    public int ComboHit()
    {
        if (!ComboActive) return 0;
        int bonus = _comboBonus;
        _comboBonus += ComboStepDamage;
        return bonus;
    }

    /// <summary>A miss clears the combo, unless Swift keeps it (50 %).</summary>
    public void ComboMissed()
    {
        if (!ComboActive || _comboBonus == 0) return;
        if (WorkStuntLevel("WORK_USKILL_XJ") > 0 && CombatRules.Chance(SwiftKeepPercent)) return;
        _comboBonus = 0;
    }

    /// <summary>HP one SP stands for under Morale (Courage: 3 / 4 / 5).</summary>
    public int MoraleRatio => MoraleHpPerSp + Math.Min(3, WorkStuntLevel("WORK_USKILL_WS"));

    public bool MoraleActive => WorkStuntCatalog.Find("WORK_USKILL_DZ") is { Buff.Length: > 0 } morale && HasBuff(morale.Buff);

    /// <summary>Morale: HP damage is paid with SP while it lasts (SP runs out: the rest hurts).</summary>
    private int MoraleAbsorb(int taken)
    {
        if (taken <= 0 || !MoraleActive || Sp <= 0) return taken;
        int ratio = MoraleRatio;
        int sp = Math.Min(Sp, (taken + ratio - 1) / ratio);
        SetSp(Sp - sp);
        return Math.Max(0, taken - sp * ratio);
    }

    /// <summary>In either hand: a blade beside a pistol does.</summary>
    private bool HoldingMeleeWeapon => FightingSkill() is not ("SKILL_SHOT" or BareHands) || HoldsOffHandBlade;

    private string? TornadoRefusal()
    {
        if (AtSea) return "That special skill can only be used on land.";
        if (!HoldingMeleeWeapon) return "Tornado Slash needs a close combat weapon.";
        return MonstersAround(TornadoRadius).Count == 0 ? NoSkillTarget() : null;
    }

    private List<MonsterDefinition> MonstersAround(float radius)
    {
        if (Mover == null) return [];
        (float x, float z) = Mover.Now();
        return Context.Data.Monsters.InScene(Scene)
            .Where(monster => MaySee(monster) && !Context.World.Monster(monster, Copy).Dead && Distance(monster, x, z) <= radius
                && !Boarding.Friendly(this, monster) && SkillMayStrike(monster))
            .ToList();
    }

    /// <summary>Tornado Slash: every enemy within reach takes 70 / 80 / 90 % (tree text), +3 / 6 / 9 % with a falchion
    /// (Proficiency: the 0.70 text says "sword", BBO's text and live tooltip say "falchion", the same correction BBO made to
    /// Falchion Skill, whose 0.70 text also says "sword"; both are the falchion route's [bbo-1.9 client + BBO live, decision
    /// in docs/research/bbo-wiki-crossref-skills.md]).</summary>
    public int TornadoPercent(int level)
    {
        if (HasBuff(UnionSpiritBuff)) level++;
        double percent = WorkStuntCatalog.Find("WORK_USKILL_XFZ")?.ValueAt(level) ?? 70;
        if (BlowSkill == "SKILL_FALCHION") percent += RouteValue("WORK_USKILL_CZ");
        return (int)Math.Round(percent);
    }

    private void TornadoSlash(int level)
    {
        if (!_offHandBlow && FightingSkill() == Shooting && HoldsOffHandBlade)
        {
            WithOffHand(() => { TornadoSlash(level); return true; }); // the left hand's blade does it
            return;
        }
        int percent = TornadoPercent(level);
        CombatRuleSet combat = Rule.Combat;
        PlayAction(Context.Data.Actions.Attack, "(tornado slash)", attack: true);
        int struck = 0;
        foreach (MonsterDefinition monster in MonstersAround(TornadoRadius))
        {
            MonsterState state = Context.World.Monster(monster, Copy);
            Context.World.Provoke(monster, this);
            Wound(monster, state, CombatRules.Damage(combat, StrikeAttack, MonsterDefence(monster, state), StuntPercent(percent, player: false)), 0xff8000);
            struck++;
        }
        LastTornadoTargets = struck;
    }

    /// <summary>Enemies the last Tornado Slash struck (tests).</summary>
    public int LastTornadoTargets { get; private set; }

    /// <summary>Wounding Shot: the target cannot move (run) for 3 s + 2.5 s a level of Enhanced Wounding Shot, which also gives
    /// a level-% chance of paralysis (no strikes for ParalysisSeconds) [tree text; base hold server].</summary>
    public double WoundingHold => WoundingHoldFor(1, WorkStuntLevel("WORK_USKILL_SESHANG"));

    /// <summary>Wounding Shot's level adds 0.2 s a level above 1 [estimate, docs/research/bbo-wiki-crossref-skills.md: the 0.70
    /// and BBO texts say "1 level improvement will enhance the skill's effect" and name no number; before, its level did
    /// nothing], so level 10 holds 4.8 s; Enhanced Wounding Shot adds 2.5 s a level on top.</summary>
    public const double WoundingHoldSecondsPerLevel = 0.2;

    public static double WoundingHoldFor(int stuntLevel, int enhanced)
        => WoundingHoldSeconds + WoundingHoldSecondsPerLevel * Math.Max(0, stuntLevel - 1) + 2.5 * Math.Max(0, enhanced);

    public void WoundingShotHits(MonsterDefinition monster, MonsterState state) => WoundingShotHits(monster, state, 1);

    public void WoundingShotHits(MonsterDefinition monster, MonsterState state, int stuntLevel)
    {
        long now = GameClock.TickCount64;
        state.HeldUntil = Math.Max(state.HeldUntil, now + (long)(WoundingHoldFor(stuntLevel, WorkStuntLevel("WORK_USKILL_SESHANG")) * 1000));
        int paralysis = WorkStuntLevel("WORK_USKILL_SESHANG");
        if (paralysis > 0 && CombatRules.Chance(paralysis))
        {
            state.StunnedUntil = Math.Max(state.StunnedUntil, now + ParalysisSeconds * 1000L);
            LastProc = "Paralysis:WORK_USKILL_SESHANG";
        }
    }

    /// <summary>Starts a combat state (IsUSSword3, IsUSAxe3, IsUSShot4...) as its stunt would (GM, tests).</summary>
    public void StartCombatState(string name, int seconds) => StartState(name, seconds);

    public bool CombatStateActive(string name) => StateActive(name);

    /// <summary>The swing interval with Launch Stab's slower attacks (Enhanced Launch Stab keeps the speed).</summary>
    public long LaunchStabDelay(long milliseconds)
        => StateActive("IsUSSword3") && WorkStuntLevel("WORK_USKILL_XLCS") <= 0 ? milliseconds * (100 + Rule.Combat.LaunchStabSlowPercent) / 100 : milliseconds;

    /// <summary>The swing interval under the weapon's stance: Launch Stab slows it, Fury Slash quickens it (0.70 texts).</summary>
    public long StanceDelay(long milliseconds)
        => LaunchStabDelay(StateActive("IsUSFalchion3") ? milliseconds * 100 / (100 + Math.Max(0, StanceGain("SKILL_FALCHION", Rule.Combat.FurySlashSpeedPercent))) : milliseconds);

    /// <summary>Kiss of the Holy Gun stops the gun's Rapid Fire second hit unless Enhanced Kiss of the Holy Gun is learned.</summary>
    private bool HolyGunStopsRapidFire => StateActive("IsUSShot4") && WorkStuntLevel("WORK_USKILL_SQZW") <= 0;

    /// <summary>Refusals of active work stunts with mechanics (before SP and cooldown are spent).</summary>
    private string? WorkStuntRefusal(WorkStunt stunt) => stunt.Key switch
    {
        "WORK_USKILL_LS" => PotshotRefusal(),
        "WORK_USKILL_XFZ" => TornadoRefusal(),
        _ => null,
    };

    /// <summary>Active work stunts whose effect is more than their buff.</summary>
    private void PerformWorkStunt(WorkStunt stunt, int level)
    {
        // the sea stunts' buff numbers by level, Emergency Solution, Reserving Cannon Hit (ClientSession.SeaRouteStunts.cs)
        if (stunt.Sea) PerformSeaWorkStunt(stunt, level);
        switch (stunt.Key)
        {
            case "WORK_USKILL_LS":
                StartPotshot(stunt, level);
                break;
            case "WORK_USKILL_XFZ":
                TornadoSlash(level);
                break;
            case "WORK_USKILL_LD":
                StartCombo(stunt);
                break;
            case "WORK_USKILL_SLYS":
                // Explosion Delay: the client's buff is titled "Mine Delay" (BF2016), so the title match finds none.
                if (stunt.Buff.Length == 0) ApplyBuff(SeaWorld.MineDelayBuff, 60, "work stunt " + stunt.Key);
                break;
        }
    }
}
