namespace OpenVCO.ContentGen;

/// <summary>
/// Silver of two dungeon monsters as BBO's captains found it (owner decision 2026-12-30, docs/bbo-ingest-1229.md): the 2005 table gave
/// them the silver of a far weaker monster. The range is ours, around BBO's mean.
/// </summary>
public sealed partial class Generator
{
    private static readonly (int Scene, string Name, int Gold, int GoldMax, string Bbo)[] BboSilver1230 =
    [
        (1505005, "Skeleton Swordsman", 3300, 4100, "BBO about 3,620 on average, 37 kills"),
        (1032022, "Anubis", 3660, 4260, "BBO about 3,960 on average, 7 kills"),
    ];

    private void ApplyBboSilver1230()
    {
        foreach ((int scene, string name, int gold, int goldMax, string bbo) in BboSilver1230)
        {
            List<MonsterOut> found = _monsters.Where(m => m.Scene == scene && m.Name == name && string.IsNullOrEmpty(m.SummonedBy)).ToList();
            if (found.Count == 0) { _notes.Add($"BBO silver 1230: no {name} in {scene}"); continue; }
            foreach (MonsterOut m in found)
            {
                m.Source += $"; silver {gold}-{goldMax} (was {m.Gold}-{m.GoldMax ?? m.Gold}): {bbo}, checkpoint 20261229T0550Z [bbo-live; owner 2026-12-30]";
                (m.Gold, m.GoldMax) = (gold, goldMax);
            }
        }
    }
}
