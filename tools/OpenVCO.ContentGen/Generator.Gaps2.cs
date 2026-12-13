namespace OpenVCO.ContentGen;

/// <summary>
/// Second gaps pass (research_2007/RESEARCH_GAPS2.md, table data/game/research/gaps2_land_monster_hp): the few land
/// monster HP values a 2007 guide prints. Rows whose apply_to_server starts with "yes" name a server scene and monster
/// name; every placed copy (not summoned adds) takes the documented HP instead of the band formula. Open-world mob HP is
/// still unpublished, so the formula HP stays everywhere else.
/// </summary>
public sealed partial class Generator
{
    private void ApplyDocumentedHp()
    {
        LoadResearch();
        if (_research is not { Present: true }) return;
        foreach (ResearchRow row in _research.DocumentedHp)
        {
            if (!row.Text("apply_to_server").StartsWith("yes", StringComparison.OrdinalIgnoreCase)) continue;
            if (row.Int("server_scene") is not int scene || row.Int("hp") is not int hp || hp <= 0) continue;
            string name = row.Text("server_name");
            List<MonsterOut> found = _monsters.Where(m => m.Scene == scene && m.Name == name && m.SummonedBy == null).ToList();
            if (found.Count == 0)
            {
                _notes.Add("documented HP of " + name + " (scene " + scene + "): no such spawn");
                continue;
            }
            foreach (MonsterOut monster in found)
            {
                monster.Source += "; HP " + hp + " (was " + monster.Hp + " [server]) " + row.Cite();
                monster.Hp = hp;
            }
        }
    }
}
