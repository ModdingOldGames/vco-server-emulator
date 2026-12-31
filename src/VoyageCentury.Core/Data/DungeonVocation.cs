namespace VoyageCentury.Core.Data;

/// <summary>
/// Vocation experience of a kill in a dungeon, percent of the usual share (rules.json Vocation.Dungeons; owner decision 2026-12-30).
/// BBO pays the vocation with every blow, Reborn with the kill alone; in the dungeons, where that made the hour poorer than in the
/// open country, the kill pays more. Skill experience, silver and spoils are untouched. Hurricane Island and Maya are not in the list.
/// </summary>
public sealed class DungeonVocation
{
    public List<int> Scenes { get; set; } = [];

    /// <summary>Of an ordinary monster.</summary>
    public int Percent { get; set; } = 150;

    /// <summary>Of a strong one or a boss.</summary>
    public int StrongPercent { get; set; } = 200;

    /// <summary>Strong is whoever pays this many times the kill experience of the place's ordinary monsters.</summary>
    public int StrongFrom { get; set; } = 4;

    /// <summary>Writes each resident's share down (GameData.Load). Whoever comes for a treasure, a bounty or a boss's call
    /// is no resident, nor is a tame animal of the pet catchers (its few points would make every monster beside it a strong one).</summary>
    public void Mark(IEnumerable<MonsterDefinition> monsters)
    {
        foreach (var place in monsters.Where(m => Scenes.Contains(m.Scene) && m.KillExp > 0 && !m.Guard && m.SummonedBy.Length == 0
            && !m.Name.StartsWith("Tamable ", StringComparison.Ordinal)).GroupBy(m => m.Scene))
        {
            int ordinary = place.Min(m => m.KillExp);
            foreach (MonsterDefinition monster in place)
                monster.VocationPercent = monster.KillExp >= (long)ordinary * StrongFrom ? StrongPercent : Percent;
        }
    }
}
