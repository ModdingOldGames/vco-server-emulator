namespace VoyageCentury.Core.Data;

/// <summary>
/// Matching a journal's kill target against a killed monster's or sunk ship's name: the rules live with the bots
/// (OpenVCO.Bots.Knowledge.TargetNames), which count their own kills against the same targets.
/// </summary>
public static partial class QuestNames
{
    /// <summary>Journal names with no monster of that name -> the monster that stands in [server].</summary>
    public static IReadOnlyDictionary<string, string> Aliases => OpenVCO.Bots.Knowledge.TargetNames.Aliases;

    public static bool Matches(string wanted, string name) => OpenVCO.Bots.Knowledge.TargetNames.Matches(wanted, name);

    /// <inheritdoc cref="OpenVCO.Bots.Knowledge.TargetNames.SameCreature"/>
    public static bool SameCreature(string wanted, string name) => OpenVCO.Bots.Knowledge.TargetNames.SameCreature(wanted, name);
}
