using VoyageCentury.Core.Data;
using VoyageCentury.Core.Persistence;
using VoyageCentury.Core.Protocol;
using VoyageCentury.Core.Protocol.Packets;

namespace VoyageCentury.Core.Sessions;

/// <summary>
/// Effects that are not plain stat buffs (docs/buffs.md "Route passives, procs and combat effects"): the passive effects of
/// learned work-route stunts (Suspend.ini WORK_USKILL tree texts, "Level N: ..." numbers), critical strikes, passive-chance
/// bonuses, damage taken, shields, drop chances and the "N% chance to ..." procs of buffs (Buffs_suspend.ini, parsed by
/// ContentGen). Which stat a passive stunt feeds is a [server] reading of its introduction text.
/// </summary>
public sealed partial class ClientSession
{
    /// <summary>Weapon a passive needs ("" = any): the stunt's text says "when equipping a sword / an axe / ranged weapons".</summary>
    private sealed record RoutePassive(string[] Stats, string Weapon = "", double Scale = 1);

    /// <summary>
    /// Passive work stunts whose effect the server models -> the effect stats their level number feeds [server reading of the
    /// introduction text]. Stunts that only enhance one active stunt's mechanics (Potshot cooldown, Sword Dance spread,
    /// grappling distance...) are not listed (docs/buffs.md).
    /// </summary>
    public static readonly IReadOnlyDictionary<string, (string[] Stats, string Weapon, double Scale)> RoutePassives =
        new Dictionary<string, (string[], string, double)>(StringComparer.OrdinalIgnoreCase)
        {
            ["WORK_USKILL_HYZS"] = (["ShipHitPercent"], "", 1),            // Powder Knowledge: cannon hit accuracy +N
            ["WORK_USKILL_HB"] = (["ShipDodgePercent"], "", 1),            // Dodge: ship dodge rating +N
            ["WORK_USKILL_ZTXL"] = (["CannonReloadPercent"], "", -1),      // Loading Training: loading time -N %
            ["WORK_USKILL_EWZJ"] = (["HullTakenPercent"], "", -1),         // Additional Armor: hull damage -N %
            ["WORK_USKILL_FHF"] = (["SailTakenPercent"], "", -1),          // Compound Sail: sail damage -N %
            ["WORK_USKILL_YLS"] = (["SailorsTakenPercent"], "", -1),       // Medical Room: sailor damage -N %
            ["WORK_USKILL_SGZS"] = (["SeaDebuffResistPercent"], "", 1),    // Damage Control: N % chance to resist sea debuffs
            ["WORK_USKILL_JSJT"] = (["Hit", "Dodge", "Parry"], "SKILL_SWORD", 1),     // Swordplay
            ["WORK_USKILL_DSJT"] = (["AT", "DF"], "SKILL_FALCHION", 1),     // Falchion Skill ("when equipping a sword": the falchion route)
            ["WORK_USKILL_ZH"] = (["DF"], "SKILL_AXE", 1),                  // Battle Soul (axe): defence
            ["WORK_USKILL_FSJT"] = (["DamagePercent", "DamageReducePercent"], "SKILL_AXE", 1), // Enhanced Axe-playing
            ["WORK_USKILL_QXJT"] = (["CritPercent", "CritResistPercent"], "SKILL_SHOT", 1),  // Enhanced Gun Skill
            ["WORK_USKILL_FC"] = (["MaxHP"], "", 1),                        // Revenge: Max HP +1000 a level
            ["WORK_USKILL_JZ"] = (["MaxHP"], "", 1),                        // Haleness
            ["WORK_USKILL_RQ"] = (["MaxSP"], "", 1),                        // Passion
            ["WORK_USKILL_XY"] = (["Technique"], "", 1),                    // Mind's Eye
            ["WORK_USKILL_WW"] = (["Physique", "Reaction", "Willpower"], "", 1), // Intrepidress
            ["WORK_USKILL_JJDS"] = (["MedicKitPercent"], "", 1),            // First-aid Master: medic/first-aid kits +N %
            ["WORK_USKILL_XLDS"] = (["RepairKitPercent"], "", 1),           // Repair Master: repair kits +N %
            ["WORK_USKILL_YLZS"] = (["HealingPercent"], "", 1),             // Medical Knowledge: First Aid / healing stunts +N %
        };

    /// <summary>Passive work stunts that roll on a landed blow: Fury ("Frenzy" for 30 s), Heart Impairing (debuff on a player).</summary>
    private static readonly (string Stunt, string Kind)[] RouteProcs = [("WORK_USKILL_KB", "Frenzy"), ("WORK_USKILL_CX", "HeartImpairing")];

    /// <summary>The effect of the learned passive route stunts on one stat (with the weapon they need).</summary>
    public int RouteEffect(string stat)
    {
        if (Character.UniqueSkills.Count == 0) return 0;
        double total = 0;
        string? fight = null;
        foreach (UniqueSkillEntry learned in Character.UniqueSkills)
        {
            if (!RoutePassives.TryGetValue(learned.Key, out var passive) || Array.IndexOf(passive.Stats, stat) < 0) continue;
            if (passive.Weapon.Length > 0 && (fight ??= BlowSkill) != passive.Weapon) continue;
            WorkStunt? stunt = WorkStuntCatalog.Find(learned.Key);
            if (stunt == null) continue;
            total += stunt.ValueAt(learned.Level) * passive.Scale;
        }
        return (int)Math.Round(total);
    }

    // ---------------------------------------------------------------- land combat

    /// <summary>A passive stunt's trigger chance with the passive-chance bonuses ("Passive Skill Hap") of buffs.</summary>
    public int PassiveChance(int percent) => percent <= 0 ? 0 : percent * (100 + Math.Max(-100, BuffEffect("PassivePercent"))) / 100;

    /// <summary>Critical strike: the critical chance of buffs, route passives and worn gear (x CriticalDamagePercent) [server: the sheet's Shocking Strike row].</summary>
    private bool RollCritical(int targetResist = 0)
        => CombatRules.Chance(Math.Clamp(BuffEffect("CritPercent") + GearEffect(GearEffects.Critical) - targetResist, 0, 100));

    /// <summary>Damage this player takes after "damage taken" buffs, the axe passive's reduction, worn gear and shields.</summary>
    public int ReduceTaken(int taken)
    {
        // a guarding item skill is used when the blow comes and HP is already low (ClientSession.ItemSkills.cs)
        UseItemSkills(struck: true);
        int percent = BuffEffect("DamageTakenPercent") - BuffEffect("DamageReducePercent");
        // Enhanced Soul of Saber: N % less damage while Soul of Saber is up.
        if (StateActive("IsUSFalchion4")) percent -= (int)RouteValue("WORK_USKILL_DHZJ");
        taken = CombatRules.Taken(taken, percent, GearEffect(GearEffects.Reduction));
        foreach (ActiveBuff buff in _buffs.Values.Where(b => b.Definition.Effect("Shield") > 0).ToList())
        {
            int shield = buff.Definition.Effect("Shield") * buff.ShieldPercent / 100;
            if (buff.Absorbed >= shield) continue;
            int absorb = Math.Min(taken, shield - buff.Absorbed);
            buff.Absorbed += absorb;
            taken -= absorb;
            if (buff.Absorbed >= shield) RemoveBuff(buff.Definition.Key);
            if (taken <= 0) return 0;
        }
        // Morale (work stunt): what is left is paid with SP (ClientSession.LandStunts.cs).
        return MoraleAbsorb(taken);
    }

    /// <summary>The procs of the active buffs (land procs only, or sea procs only).</summary>
    private IEnumerable<(BuffProc Proc, string Buff)> ActiveProcs(bool sea)
        => _buffs.Values.Where(b => b.Definition.Procs != null)
            .SelectMany(b => b.Definition.Procs!.Where(p => p.Sea == sea).Select(p => (p, b.Definition.Key)));

    /// <summary>Last proc that fired (tests, GM).</summary>
    public string LastProc { get; private set; } = "";

    /// <summary>Procs on a blow that landed on a monster: bleed (extra damage), weaken, stun, double damage; route procs.</summary>
    public int ProcsOnMonster(MonsterDefinition monster, MonsterState state, int dealt)
    {
        int extra = 0;
        foreach ((BuffProc proc, string buff) in ActiveProcs(sea: false))
        {
            if (!CombatRules.Chance(proc.Chance)) continue;
            LastProc = proc.Kind + ":" + buff;
            switch (proc.Kind)
            {
                case "Bleed":
                    extra += Math.Max(1, proc.Amount);
                    break;
                case "Double":
                    extra += dealt;
                    break;
                case "Weaken":
                    foreach ((string stat, int amount) in proc.Stats ?? [])
                    {
                        string key = stat switch { "DF" or "DFPercent" => "DF", "Hit" => "Hit", "AT" or "DamagePercent" => "AT", _ => stat };
                        int percent = stat.EndsWith("Percent", StringComparison.Ordinal) ? amount : Math.Min(90, amount * 100 / Math.Max(1, key == "DF" ? monster.Defence : key == "AT" ? monster.Attack : 100));
                        state.Weakened[key] = (Math.Clamp(percent, 1, 90), GameClock.TickCount64 + Math.Max(1, proc.Seconds) * 1000L);
                    }
                    break;
                case "Stun":
                    state.StunnedUntil = GameClock.TickCount64 + Math.Max(1, proc.Seconds) * 1000L;
                    break;
            }
        }
        RouteProcsOnHit(null);
        return extra;
    }

    /// <summary>Passive route procs on a landed blow: Fury's "Frenzy" on self, Heart Impairing on a struck player.</summary>
    private void RouteProcsOnHit(ClientSession? player)
    {
        foreach ((string key, string kind) in RouteProcs)
        {
            int level = WorkStuntLevel(key);
            if (level <= 0 || WorkStuntCatalog.Find(key) is not { } stunt || !CombatRules.Chance((int)Math.Round(stunt.ValueAt(level)))) continue;
            if (kind == "Frenzy")
            {
                string? frenzy = Context.Data.Buffs.ByKey.Values.FirstOrDefault(b => !b.Debuff && b.Title.TrimEnd('.').Equals("Frenzy", StringComparison.OrdinalIgnoreCase))?.Key
                    ?? Context.Data.Buffs.Find("BF2029")?.Key;
                if (frenzy != null)
                {
                    ApplyBuff(frenzy, 30, "route " + key);
                    LastProc = "Frenzy:" + key;
                }
            }
            else if (player != null && Context.Data.Buffs.Find("BF2023") != null)
            {
                player.ApplyBuff("BF2023", 5, "route " + key + " of " + Name, byPlayer: true);
                LastProc = "HeartImpairing:" + key;
            }
        }
    }

    /// <summary>Procs on a blow that landed on a player: bleed adds damage, stuns and the route debuffs apply to him.</summary>
    public int ProcsOnPlayer(ClientSession target, int dealt)
    {
        int extra = 0;
        foreach ((BuffProc proc, string buff) in ActiveProcs(sea: false))
        {
            if (!CombatRules.Chance(proc.Chance)) continue;
            LastProc = proc.Kind + ":" + buff;
            if (proc.Kind == "Bleed") extra += Math.Max(1, proc.Amount);
            else if (proc.Kind == "Double") extra += dealt;
            else if (proc.Kind == "Stun") target.ApplyBuff("BF0553", Math.Max(1, proc.Seconds), "proc of " + Name, byPlayer: true);
        }
        RouteProcsOnHit(target);
        return extra;
    }

    /// <summary>Sea procs on a broadside that hit an NPC ship: immobile / grounded (the ship stops), a sea debuff.</summary>
    private void ProcsOnShip(SeaNpcState ship)
    {
        foreach ((BuffProc proc, string buff) in ActiveProcs(sea: true))
        {
            if (!CombatRules.Chance(proc.Chance)) continue;
            LastProc = proc.Kind + ":" + buff;
            if (proc.Kind == "Immobile") ship.HeldUntil = GameClock.TickCount64 + Math.Max(1, proc.Seconds) * 1000L;
        }
    }

    /// <summary>Extra loot chance of "drop rate" buffs (Wish Roller, Luck).</summary>
    public int DropChance(int percent) => Math.Clamp(percent * (100 + Math.Max(0, BuffEffect("DropPercent"))) / 100, 0, 100);
}
