namespace VoyageCentury.Core.Data;

/// <summary>Which of a quest's targets a kill counts for (apart from QuestNames.cs, which the content generator shares).</summary>
public static partial class QuestNames
{
    /// <inheritdoc cref="OpenVCO.Bots.Knowledge.TargetNames.Best"/>
    public static List<string> Best(QuestDefinition quest, string name) => OpenVCO.Bots.Knowledge.TargetNames.Best(quest.Targets.Select(t => t.Name), name);

    /// <inheritdoc cref="OpenVCO.Bots.Knowledge.TargetNames.CountsFor"/>
    public static bool CountsFor(QuestDefinition quest, string target, string name)
        => OpenVCO.Bots.Knowledge.TargetNames.CountsFor(quest.Targets.Select(t => t.Name), target, name);
}
