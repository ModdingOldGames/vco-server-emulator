using VoyageCentury.Core.Protocol;

namespace VoyageCentury.Core.Data;

/// <summary>
/// The six percent effects of worn gear (docs/buffs.md "Effects of worn gear"), whole numbers, on an article beside AddAT or on a
/// copy (ItemStack.Bonus). 0.70 and BBO have the effects, no source gives a formula for gear; the ceilings are ours. The worn
/// points of all pieces are added first (ClientSession.WornSum) and cut to CombatRuleSet.GearCap where they are used.
/// </summary>
public static class GearEffects
{
    public const string Critical = "AddCritical", Damage = "AddDamagePercent", Reduction = "AddReduction", Parry = "AddParry",
        HpRecovery = "AddHpRecovery", SpRecovery = "AddSpRecovery";

    public static readonly IReadOnlyList<string> All = [Critical, Damage, Reduction, Parry, HpRecovery, SpRecovery];

    /// <summary>What an article or a copy of it gives of one stat.</summary>
    public static int Points(string item, IReadOnlyDictionary<string, int>? bonus, string stat)
        => ItemCatalog.Number(item, stat) + (bonus?.GetValueOrDefault(stat) ?? 0);

    /// <summary>It has at least one of the six.</summary>
    public static bool Any(string item, IReadOnlyDictionary<string, int>? bonus) => All.Any(effect => Points(item, bonus, effect) != 0);

    /// <summary>How much more ordinary blows deal on average (1 = as without).</summary>
    public static double BlowFactor(CombatRuleSet rules, int critical, int damage)
        => (100 + damage) / 100.0 * (1 + critical / 100.0 * (rules.CriticalDamagePercent - 100) / 100.0);

    /// <summary>The share of the enemies' blows that is left on average (1 = as without).</summary>
    public static double TakenFactor(CombatRuleSet rules, int reduction, int parry)
        => (100 - reduction) / 100.0 * (1 - parry / 100.0 * (100 - Math.Clamp(rules.ParryDamagePercent, 0, 100)) / 100.0);
}
