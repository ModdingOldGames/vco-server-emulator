using VoyageCentury.Core.Data;
using VoyageCentury.Core.Logging;
using VoyageCentury.Core.Protocol;

namespace VoyageCentury.Core.Sessions;

/// <summary>
/// The active sea route stunts whose effect is more than their buff icon (sea stunts audit 2026-12-17,
/// docs/research/sea-stunts-audit.md). Their buffs (Buffs.ini BF2001-BF2017) carry no parsed numbers, or wrong ones (the
/// Iron Wall line parses as land damage -30 %, Protective Netting as the caster's attack -20 %), so the stunt's level line
/// of the 0.70 route tree (Suspend.ini WORK_USKILL_*1..5) sets the buff's effects when it is cast:
/// <list type="bullet">
/// <item>Long Shot (PS): cannon range +25 for 30 s;</item>
/// <item>Fusillade (SS): cannon loading time -10 % for 30 s (BF2003, not the article buff BF0030 of the same title);</item>
/// <item>Skills for using cannon / Cannon Attack Technique (SJJQ): the target's accident chance +20/40/60/80/100 for 30 s;</item>
/// <item>Maneuverability (JD): ship dodge +10 for 30 s;</item>
/// <item>Powerful Cast (QLTZ): grappling success and distance +10/20/30 % for 30 s;</item>
/// <item>Protective Netting (FHW): the enemy's grappling success -20/40/60 % for 30 s;</item>
/// <item>Iron Wall (TB): ship dodge +15 a level, mine and ram damage taken -15 % a level, 15 s;</item>
/// <item>Emergency Solution (YJCL): the sea battle accidents on the own ship are cleared after 5/4/3 s;</item>
/// <item>Reserving Cannon Hit (XLPJ): the next broadside does 200/300 % damage.</item>
/// </list>
/// Pursuit's automatic chase (US_CHASE: "Select the target you want to chase, and then your ship will chase it
/// automatically") and the grappling success roll (US_HOOK "determines ... their success rate") live here too.
/// </summary>
public sealed partial class ClientSession
{
    /// <summary>Buff stats the sea stunts set (read by the cannon, accident, grapple and dodge rules).</summary>
    public const string CannonRangeStat = "CannonRangeBonus", AccidentStat = "AccidentPercent",
        GrappleSuccessStat = "GrappleSuccessPercent", GrappleReachStat = "GrappleReachPercent", GrappleResistStat = "GrappleResistPercent";

    /// <summary>Commander (ZHG): the teammates' sea debuff resistance a level (0.70 tree 20 / 40 / 60 %).</summary>
    public const int CommanderResistPerLevel = 20;

    /// <summary>Long Shot's range when the tree text has no number (0.70 short text "Cannon firing-range +25").</summary>
    public const int LongShotRange = 25;
    /// <summary>Fusillade: loading time -10 % (0.70 BF2003 "Reduces time for set the cannonball by 10%").</summary>
    public const int FusilladeReloadPercent = 10;
    /// <summary>Maneuverability: ship dodge +10 (0.70 BF2010 "Adds 10 Ship's Dodge rating").</summary>
    public const int ManeuverabilityDodge = 10;
    /// <summary>Iron Wall: ship dodge +15 a level (0.70 tree "Level 1:15 ... Level 5:75").</summary>
    public const int IronWallDodgePerLevel = 15;

    /// <summary>
    /// Grappling success (US_HOOK) before the stunts: 100 % [server]. 0.70 says the stunt "determines which grapplings may
    /// be equipped and their success rate" but gives no number; a hook in reach always took on this server and the NPC
    /// boarding relies on it, so the base stays 100 and only Protective Netting (-20/40/60) lowers it, Powerful Cast
    /// (+10/20/30) wins some of that back [estimate].
    /// </summary>
    public const int GrappleBaseSuccessPercent = 100;

    private int _reservedVolleyPercent;

    /// <summary>Reserving Cannon Hit: the next broadside's damage percent (100 when none is reserved); a broadside spends it.</summary>
    public int ReservedVolleyPercent => _reservedVolleyPercent > 0 ? _reservedVolleyPercent : 100;

    /// <summary>The broadside that fires: its damage percent, and the reservation is spent.</summary>
    public int SpendReservedVolley()
    {
        int percent = ReservedVolleyPercent;
        if (_reservedVolleyPercent > 0)
        {
            _reservedVolleyPercent = 0;
            SystemMessage($"Reserving Cannon Hit: this broadside does {percent}% damage.", SystemMessageKind.Prompt);
        }
        return percent;
    }

    /// <summary>The level number of an active route stunt's tree line, or the fallback when the tree has none.</summary>
    private static int StuntValue(WorkStunt stunt, int level, int fallback)
    {
        double value = stunt.ValueAt(level);
        return value > 0 ? (int)Math.Round(value) : fallback;
    }

    /// <summary>The buff numbers of an active sea route stunt at this level (null: the buff's own numbers).</summary>
    public static Dictionary<string, int>? SeaWorkStuntEffects(WorkStunt stunt, int level) => stunt.Key switch
    {
        "WORK_USKILL_PS" => new() { [CannonRangeStat] = StuntValue(stunt, level, LongShotRange) },
        "WORK_USKILL_SS" => new() { ["CannonReloadPercent"] = -FusilladeReloadPercent },
        "WORK_USKILL_SJJQ" => new() { [AccidentStat] = StuntValue(stunt, level, 20 * level) },
        "WORK_USKILL_JD" => new() { ["ShipDodgePercent"] = StuntValue(stunt, level, ManeuverabilityDodge) },
        "WORK_USKILL_QLTZ" => new() { [GrappleSuccessStat] = StuntValue(stunt, level, 10 * level), [GrappleReachStat] = StuntValue(stunt, level, 10 * level) },
        "WORK_USKILL_FHW" => new() { [GrappleResistStat] = StuntValue(stunt, level, 20 * level) },
        "WORK_USKILL_TB" => new() { ["ShipDodgePercent"] = IronWallDodgePerLevel * Math.Max(1, level) },
        // Salvo's buff (BF2001) parses right: +10 cannon hit.
        _ => null,
    };

    /// <summary>Sets an active stunt's buff numbers for its level (the buff was applied by UseWorkStunt).</summary>
    private void SetStuntBuffEffects(string buff, Dictionary<string, int> effects)
    {
        if (buff.Length == 0 || !_buffs.TryGetValue(buff, out ActiveBuff? active)) return;
        active.StuntEffects = effects;
        if (BuffChangesStats(active.Definition)) RefreshStats();
    }

    /// <summary>The sea part of PerformWorkStunt: buff numbers by level, Emergency Solution, Reserving Cannon Hit.</summary>
    private void PerformSeaWorkStunt(WorkStunt stunt, int level)
    {
        if (SeaWorkStuntEffects(stunt, level) is { } effects) SetStuntBuffEffects(stunt.Buff, effects);
        switch (stunt.Key)
        {
            case "WORK_USKILL_YJCL":
                int delay = StuntValue(stunt, level, Math.Max(1, 6 - level));
                int scene = Scene;
                SystemMessage($"Emergency Solution: your crew deals with the damage ({delay} s).", SystemMessageKind.Prompt);
                Sea.Later(delay, () =>
                {
                    if (!InWorld || !AtSea || SeaSunk || Scene != scene) return;
                    int cleared = ClearSeaAccidents();
                    SystemMessage(cleared > 0 ? $"Emergency Solution: {cleared} accident(s) on your ship dealt with." : "Emergency Solution: there was nothing to deal with.", SystemMessageKind.Prompt);
                });
                break;
            case "WORK_USKILL_XLPJ":
                _reservedVolleyPercent = StuntValue(stunt, level, 100 + 100 * level);
                SystemMessage($"Reserving Cannon Hit: the next broadside does {_reservedVolleyPercent}% damage.", SystemMessageKind.Prompt);
                break;
        }
    }

    /// <summary>
    /// The sea battle accidents on the own ship (Emergency Solution): the ammunition accidents (Chaos, Ignite, Leak, Damage
    /// Square Sail, Damage Rudder, Smoke: BF2051-BF2056) and the sea monsters' billow / cyclone (JuLang / JuFeng); not scurvy
    /// or other debuffs. Returns how many went.
    /// </summary>
    public int ClearSeaAccidents()
    {
        List<string> keys = _buffs.Keys.Where(IsSeaAccident).ToList();
        foreach (string key in keys) RemoveBuff(key);
        return keys.Count;
    }

    public static bool IsSeaAccident(string key)
        => key is SeaAccident.Chaos or SeaAccident.Ignite or SeaAccident.Leak or SeaAccident.SquareSail or SeaAccident.Rudder or SeaAccident.Smoke
           || key.StartsWith("JuLang", StringComparison.OrdinalIgnoreCase) || key.StartsWith("JuFeng", StringComparison.OrdinalIgnoreCase);

    /// <summary>Iron Wall's level while its buff runs (0 otherwise).</summary>
    public int IronWallLevel
        => WorkStuntCatalog.Find("WORK_USKILL_TB") is { } wall && wall.Buff.Length > 0 && HasBuff(wall.Buff) ? Math.Max(1, WorkStuntLevel("WORK_USKILL_TB")) : 0;

    // ---------------------------------------------------------------- grappling success

    /// <summary>Chance (percent) that this captain's grappling hooks take on a ship whose captain has these grapple resists.</summary>
    public int GrappleSuccessPercent(int targetResist)
        => Math.Clamp(GrappleBaseSuccessPercent + BuffEffect(GrappleSuccessStat) - targetResist, 0, 100);

    /// <summary>Protective Netting on this ship: the enemy's grappling success -N %.</summary>
    public int GrappleResist => Math.Max(0, BuffEffect(GrappleResistStat));

    /// <summary>Powerful Cast: grappling distance +N %.</summary>
    public int GrappleReachPercent => Math.Max(0, BuffEffect(GrappleReachStat));

    // ---------------------------------------------------------------- Pursuit: the automatic chase

    /// <summary>Seconds between the chase's course updates, and how close it sails (units) [server].</summary>
    public const double PursuitSteerSeconds = 1.5;
    public const float PursuitCloseTo = 20f;

    private int _pursuitSerial;

    /// <summary>Last point the chase steered for (tests).</summary>
    public (float X, float Z)? PursuitAim { get; private set; }

    /// <summary>Pursuit started: the ship sails after the target (SeaTarget) until the stance ends, the target is gone or
    /// the captain changes course himself (which ends the stance, ClientSession.Rules OnCourseChanged).</summary>
    private void StartPursuitChase()
    {
        int serial = ++_pursuitSerial;
        int scene = Scene;
        void Steer()
        {
            if (serial != _pursuitSerial || !InWorld || !AtSea || SeaSunk || Scene != scene || SeaStance != SeaStancePursuit || Mover == null) return;
            if (SeaTargetPosition(SeaTarget, out SeaNpcState? npc, out ClientSession? player) is not { } at
                || npc is { Dead: true } || player is { SeaSunk: true }) return;
            (float x, float z) = Mover.Now();
            float distance = SeaDistance(x, z, at.X, at.Z);
            if (distance > PursuitCloseTo && !HelmHeld)
            {
                float k = (distance - PursuitCloseTo * 0.5f) / distance;
                float gx = x + (at.X - x) * k, gz = z + (at.Z - z) * k;
                PursuitAim = (gx, gz);
                ClearRoute();
                StartRoute(PlanRoute(gx, gz), automatic: true);
            }
            Sea.Later(PursuitSteerSeconds, Steer);
        }
        Steer();
    }

    /// <summary>A new stance (or none) stops the chase.</summary>
    private void StopPursuitChase() => _pursuitSerial++;
}
