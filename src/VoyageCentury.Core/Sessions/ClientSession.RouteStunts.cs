using VoyageCentury.Core.Data;

namespace VoyageCentury.Core.Sessions;

/// <summary>
/// Passive route stunts that change one other stunt (docs/buffs.md "Route passives, procs and combat effects"). Their level
/// number comes from the Suspend.ini tree text ("Level 3:15% reduction" -> 15, WorkStunt.ValueAt); where the text gives
/// none (single-level "increases the damage" stunts) the server uses the value named below [server].
/// </summary>
public sealed partial class ClientSession
{
    /// <summary>Simulated stunt modifiers: key -> what the level number changes [server reading of the introduction text].</summary>
    public static readonly IReadOnlyDictionary<string, string> RouteStuntModifiers = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
    {
        // Sea.
        ["WORK_USKILL_SXZJ"] = "Underwater Armor: ram damage taken (NPC and player rams) -N %",
        ["WORK_USKILL_ZJZS"] = "Ramming: own ram (US_BUMP) hull damage +N %",
        ["WORK_USKILL_DDYJ"] = "Trajectory Research: own cannon range +N units (broadsides, auto fire, the Arc event)",
        ["WORK_USKILL_PJGL"] = "Cannon Frame Improvement: own firing arc +N degrees",
        ["WORK_USKILL_PHJX"] = "Rapid Firing: Potshot (WORK_USKILL_LS) cooldown -N s",
        ["WORK_USKILL_GGZY"] = "Lengthens Pothook: grappling (US_HOOK) reach +N %",
        ["WORK_USKILL_TJ"] = "Raid: own sailors hit +N % harder in boarding fights (attacking and defending)",
        ["WORK_USKILL_JIANSHOU"] = "Tough Defense: own sailors lost in boarding fights -N %",
        ["WORK_USKILL_QHZJ"] = "Strengthens Chase: Pursuit (US_CHASE) speed factor +N %",
        ["WORK_USKILL_QHQS"] = "Speed Acceleration: Full speed (US_SPEEDUP) allowed below 70/80/90/100 % sail and +5 % speed a level",
        // Land.
        ["WORK_USKILL_YHCS"] = "Enhanced Critical Stab: the sword passive's critical damage +N %",
        ["WORK_USKILL_CS"] = "Enhanced Stab: Stab's (US_SWORD1) hit reduction +N %",
        ["WORK_USKILL_SJZW"] = "Enhanced Sword Dance: Sword Dance (US_SWORD4) hits +10 % and half the damage spread [server]",
        ["WORK_USKILL_KK"] = "Enhanced Fury Slash: Fury Slash (US_FALCHION3) defence loss halved",
        ["WORK_USKILL_SSLK"] = "Lightning Slash Enhancement: the falchion's second hit +N %",
        ["WORK_USKILL_PJHK"] = "Enhanced Power Slash: Power Slash's (US_FALCHION1) defence reduction +N %",
        ["WORK_USKILL_DHZJ"] = "Enhanced Soul of Saber: damage taken -N % while Soul of Saber (US_FALCHION4) is up",
        ["WORK_USKILL_GD"] = "Enhanced Block: the share Block (US_AXE2) takes off +N %",
        ["WORK_USKILL_ZSPK"] = "Enhanced Hack: Thunder Hack's (US_AXE1) dodge reduction +N %",
        ["WORK_USKILL_TFZL"] = "Enhanced Rage of God: Rage of God (US_AXE4) damage +10 % [server]",
        ["WORK_USKILL_JJ"] = "Enhanced Sniping: Sniping (US_SHOT3) damage +N %",
        ["WORK_USKILL_SUSE"] = "Enhanced Rapid Fire: the gun's second hit (US_SHOT2) +10 % [server]",
        ["WORK_USKILL_SCZY"] = "Longer Shot Range: gun reach +N units (monsters and players)",
        ["WORK_USKILL_FJZS"] = "Armor Knowledge: defence coefficient with a gun at least N (0.5 / 0.75 / 1.0; the gun stance alone is 0.3)",
        ["WORK_USKILL_YY"] = "Eagle Eye: Disclosure (WORK_USKILL_SP) cooldown -N s",
        ["WORK_USKILL_QHJB"] = "Strengthens Defense: the Guard (WORK_USKILL_SH) shield absorbs +N %",
        // Mechanics of their own (ClientSession.SeaWeapons.cs, SeaWorld.Weapons.cs, ClientSession.LandStunts.cs).
        ["WORK_USKILL_DMSJ"] = "Canister Ball Knowledge: Canister Balls' Ignite (+ Chaos) chance +N %, stacks = level",
        ["WORK_USKILL_WGSJ"] = "Chain Canister Ball Knowledge: Chain Canister Balls' Damage Square Sail / Damage Rudder chance +N %, stacks = level",
        ["WORK_USKILL_SXSJ"] = "Armour Piercing Ball Knowledge: Armour Piercing Balls' Leak / Smoke chance +N %, stacks = level",
        ["WORK_USKILL_JS"] = "Splash Attack: a volley also hits the ships within N units of its target for half [server share]",
        ["WORK_USKILL_MZJ"] = "Aim: Potshot (WORK_USKILL_LS) may be used, and goes on, while the ship moves",
        ["WORK_USKILL_XLH"] = "Greek Fire: the Fire Thrower's burn +N %",
        ["WORK_USKILL_SMC"] = "Waterproof Cabin: mine damage taken -N %",
        ["WORK_USKILL_KSBL"] = "Rapidly Lay Mines: the mine laying interval -N s",
        ["WORK_USKILL_QHSL"] = "Enhanced Water Mines: own mine damage +N %",
        ["WORK_USKILL_CJB"] = "Shock Wave: own mine radius +N %",
        ["WORK_USKILL_XLCS"] = "Enhanced Launch Stab: Launch Stab (US_SWORD3) no longer slows the attack rate",
        ["WORK_USKILL_XJ"] = "Swift: a miss keeps Combo Hit's build-up with 50 % chance",
        ["WORK_USKILL_QLFS"] = "Enhanced Defensive Stance: Defensive Stance (US_AXE3) holds while moving",
        ["WORK_USKILL_WS"] = "Courage: Morale pays 3 / 4 / 5 HP of damage per SP (2 without)",
        ["WORK_USKILL_CZ"] = "Proficiency: Tornado Slash (WORK_USKILL_XFZ) +N % with a falchion",
        ["WORK_USKILL_SESHANG"] = "Enhanced Wounding Shot: the hold +2.5 s a level and a level-% chance of paralysis",
        ["WORK_USKILL_SQZW"] = "Enhanced Kiss of the Holy Gun: the Holy Gun state holds while moving and Rapid Fire's second hit stays",
    };

    /// <summary>Route passives whose stunt the server does not simulate (none left: every one of the 65 is applied).</summary>
    public static readonly IReadOnlyDictionary<string, string> RouteStuntsNotSimulated = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

    /// <summary>The level number of a learned route passive (0 when it is not learned).</summary>
    public double RouteValue(string key)
    {
        int level = WorkStuntLevel(key);
        return level <= 0 || WorkStuntCatalog.Find(key) is not { } stunt ? 0 : stunt.ValueAt(level);
    }

    /// <summary>A percentage scaled by a learned passive's "+N %" (100 -> 100 + N).</summary>
    private int RoutePercent(string key, int percent) => (int)Math.Round(percent * (100 + RouteValue(key)) / 100.0);

    /// <summary>A percentage scaled by a fixed bonus when the (single-level) passive is learned [server].</summary>
    private int RouteFixedPercent(string key, int percent, int bonus) => WorkStuntLevel(key) > 0 ? percent * (100 + bonus) / 100 : percent;

    /// <summary>Second hit of the falchion (Lightning Slash Enhancement +N %) and the gun (Enhanced Rapid Fire +10 % [server]).</summary>
    public int SecondHitPercent(string fight) => fight switch
    {
        "SKILL_FALCHION" => RoutePercent("WORK_USKILL_SSLK", Rule.Combat.SecondHitPercent),
        "SKILL_SHOT" => RouteFixedPercent("WORK_USKILL_SUSE", Rule.Combat.SecondHitPercent, 10),
        _ => Rule.Combat.SecondHitPercent,
    };

    /// <summary>Own cannon range with Trajectory Research and Long Shot (ClientSession.SeaRouteStunts.cs).</summary>
    public float CannonRange(CannonDefinition cannon) => Sea.CannonReach(cannon) + (float)RouteValue("WORK_USKILL_DDYJ") + Math.Max(0, BuffEffect(CannonRangeStat));

    /// <summary>Own firing arc with Cannon Frame Improvement.</summary>
    public float CannonFireAngle(CannonDefinition cannon) => cannon.FireAngle + (float)RouteValue("WORK_USKILL_PJGL");

    /// <summary>Ram damage this ship takes, after Underwater Armor and Iron Wall (-15 % a level while it runs: 0.70 BF2007
    /// "Reduces both mine damage and ramming damage by 15%", tree 15..75).</summary>
    public int RamTaken(int hull) => hull <= 0 ? hull
        : Math.Max(1, (int)Math.Round(hull * Math.Max(0, 100 - RouteValue("WORK_USKILL_SXZJ") - IronWallPercentPerLevel * IronWallLevel) / 100.0));

    /// <summary>Raid: the attack of this captain's sailors in a boarding fight (percent).</summary>
    public int BoardingAttackPercent => RoutePercent("WORK_USKILL_TJ", 100);

    /// <summary>Tough Defense: the share of the boarding losses this captain's crew takes (percent).</summary>
    public int BoardingTakenPercent => (int)Math.Max(0, 100 - RouteValue("WORK_USKILL_JIANSHOU"));

    /// <summary>Damage share a Block leaves (BlockDamagePercent), with Enhanced Block taking off N % more.</summary>
    public int BlockTakenPercent()
    {
        int blocked = RoutePercent("WORK_USKILL_GD", 100 - Rule.Combat.BlockDamagePercent);
        return Math.Clamp(100 - blocked, 0, 100);
    }

    /// <summary>Cooldowns of active work stunts shortened by a passive: Potshot (Rapid Firing), Disclosure (Eagle Eye).</summary>
    private static readonly (string Stunt, string Passive)[] CooldownPassives = [("WORK_USKILL_LS", "WORK_USKILL_PHJX"), ("WORK_USKILL_SP", "WORK_USKILL_YY")];

    public int WorkStuntCooldown(WorkStunt stunt)
    {
        double seconds = stunt.CooldownSeconds;
        foreach ((string key, string passive) in CooldownPassives)
            if (stunt.Key.Equals(key, StringComparison.OrdinalIgnoreCase)) seconds -= RouteValue(passive);
        return Math.Max(1, (int)Math.Round(seconds));
    }

    /// <summary>Full speed's sail limit: the rule's, raised by Speed Acceleration to 70/80/90 % (level 4: any sail).</summary>
    public int FullSpeedSailLimit(int rule)
    {
        int level = WorkStuntLevel("WORK_USKILL_QHQS");
        return level <= 0 ? rule : level >= 4 ? 0 : Math.Max(rule, 60 + 10 * level);
    }
}
