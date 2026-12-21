using OpenVCO.Formats.Navigation;

namespace OpenVCO.ContentGen;

/// <summary>
/// Quest targets the world fields more of than the research places. The research spawns one of each land mini-boss
/// (ResearchCount: "count [low]"), but a few 0.70 tasks ask for several kills of one: the Oslo Ares task 60103 asks for
/// 5 Frenzied Bears on Mallorca (task.ini 6010301 "Go to Mallorca Island and kill 5 Frenzied Bears there.", 17173
/// '杀死狂怒熊5只'), and Mallorca Inland had a single bear on a 10 min timer, so the task took 40 minutes of waiting.
/// Owner decision 2026-12-21: about five bears, a quest-mob respawn, on walkable ground. The extra spawns are copies of the
/// placed one (its research stats, loot and kill EXP), set in a ring around it on open, reachable ground of its scene, and
/// get ids after every other monster, so no other spawn moves or changes id. KeepMonstersOnGround checks them like the rest.
/// The respawn of the whole group is 5 min, the timer of the other mini-boss quest targets (Tomb Raider Leader, 60101 asks
/// for 3; Queen Bee, 61201) [design].
/// </summary>
public sealed partial class Generator
{
    private sealed record QuestTargetSpawn(string Name, int Scene, int Total, int RespawnSeconds, float Ring, string Why);

    private static readonly QuestTargetSpawn[] QuestTargetSpawns070 =
    {
        new("Frenzied Bear", 1508011, 5, 300, 18f,
            "Oslo Ares task 60103 asks for 5 kills on Mallorca (task.ini 6010301; 17173 '杀死狂怒熊5只'), the research places one; owner decision 2026-12-21 [design]"),
    };

    private void AddQuestTargetSpawns070()
    {
        int added = 0;
        foreach (QuestTargetSpawn t in QuestTargetSpawns070)
        {
            List<MonsterOut> group = _monsters.Where(m => m.Scene == t.Scene && m.Name == t.Name && string.IsNullOrEmpty(m.SummonedBy)).OrderBy(m => m.Id).ToList();
            if (group.Count == 0) { _notes.Add($"quest target spawns: no {t.Name} in {t.Scene}; none added"); continue; }
            if (GroundOf(t.Scene) is not { } ground) { _notes.Add($"quest target spawns: {t.Scene} has no walk grid; no {t.Name} added"); continue; }
            MonsterOut anchor = group[0];
            float clearance = ClearanceOf(anchor.Model);
            // the placed one may still stand off the walk patch here (KeepMonstersOnGround moves it later): the ring is
            // centred on the open ground nearest to it
            if (ground.Nearest(anchor.X, anchor.Z, clearance, null, 10f) is not { } centre) { _notes.Add($"quest target spawns: no open ground near {t.Name} {anchor.Id}; none added"); continue; }
            float cx = centre.X, cz = centre.Z;
            int nextId = _monsters.Max(m => m.Id) + 1;
            int wanted = t.Total - group.Count;
            for (int i = 0; i < wanted; i++)
            {
                // evenly round the placed one; each spot on open ground within the ring band, apart from the others, and walkable to it
                double angle = 2 * Math.PI * i / wanted;
                float px = cx + t.Ring * (float)Math.Cos(angle), pz = cz + t.Ring * (float)Math.Sin(angle);
                bool Accept(float x, float z)
                    => Sq(x - cx) + Sq(z - cz) <= Sq(t.Ring * 1.7f)
                       && group.All(m => Sq(x - m.X) + Sq(z - m.Z) >= Sq(8f))
                       && ground.Reachable(x, z)
                       && ground.WalkDistance(cx, cz, x, z, t.Ring * 4f) != null;
                if (ground.Nearest(px, pz, clearance, Accept, t.Ring) is not { } at)
                {
                    _notes.Add($"quest target spawns: no open ground for {t.Name} #{group.Count + 1} near ({px:0.#}, {pz:0.#}) in {t.Scene}");
                    continue;
                }
                MonsterOut copy = CloneMonster(anchor);
                copy.Id = nextId++;
                copy.X = R2(at.X); copy.Y = R2(at.Y + 0.05f); copy.Z = R2(at.Z);
                copy.Source = anchor.Source + $"; copy of {anchor.Id} for a quest target: {t.Name} x{t.Total} in {t.Scene}, {t.Why}";
                _monsters.Add(copy);
                group.Add(copy);
                added++;
            }
            foreach (MonsterOut m in group)
            {
                m.RespawnSeconds = t.RespawnSeconds;
                m.RespawnMaxSeconds = null;
                AddSource(m, $"; quest target group of {group.Count}, respawn {t.RespawnSeconds} s (the mini-boss quest targets' timer) [design]");
            }
        }
        _notes.Add($"quest target spawns: {added} spawns added ({string.Join(", ", QuestTargetSpawns070.Select(t => $"{t.Name} x{t.Total} in {t.Scene}"))})");
    }
}
