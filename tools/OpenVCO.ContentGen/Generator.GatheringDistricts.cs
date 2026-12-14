using System.Numerics;
using VoyageCentury.Core.Data;

namespace OpenVCO.ContentGen;

public sealed partial class Generator
{
    // Lower bound of each three-grade band, 0 = no evidence for this activity.
    // 2008-04-16 IGG thread 27038 (research-070/igg-forum/gathering_found.csv),
    // StrategyWiki Materials and Wikibooks. See docs/gathering-070.md for exceptions.
    private static readonly (int Scene, int Wood, int Ore)[] Districts =
    [
        (1001999,3,2), (1003999,3,2), (1004999,3,4), (1007999,3,2),
        (1011999,3,4), (1012999,4,3), (1016999,2,1), (1018999,1,2),
        (1022999,1,1), (1024999,1,1), (1026999,1,1), (1030999,1,1),
        (1032999,1,1), (1033999,1,1), (1034999,2,1), (1035999,4,3),
        (1036999,4,3), (1037999,3,4), (1040999,8,0), (1041999,5,6),
        (1043999,6,7), (1047999,7,6), (1048999,7,6), (1051999,7,6),
        (1058999,6,7), (1059999,6,7), (1060999,7,6),
        (1501001,2,3), (1502001,2,1), (1503001,7,8), (1504999,1,2),
        (1505002,3,3), (1506001,1,1), (1507001,1,2), (1508001,1,2),
        (1508008,0,3), (1508011,1,2), (1508018,0,3), (1509001,5,4),
        (1509002,5,0), (1509011,5,4), (1510001,6,5),
        (1601020,0,10), (1601022,10,0),
    ];

    private void ApplyGatheringDistricts()
    {
        var files = new SceneFiles(_client.Resources.ResourceRoot);
        // Beirut Dock is documented separately. Decorative trees in other
        // ports do not establish a timber district (e.g. the Athens quay).
        Add(1030002, 1, true, urban: true);
        foreach (var (id, wood, ore) in Districts)
        {
            Add(id, wood, true);
            Add(id, ore, false);
            if (id == 1509011) Add(id, 5, false, stacks: true);
            if (id % 1000 != 999 || id >= 1500000) continue;
            Add(id - 998, wood, true, urban: true); // city only
        }

        void Add(int id, int first, bool timber, bool urban = false, bool stacks = false)
        {
            if (first == 0 || !_scenes.TryGetValue(id, out var scene) || scene.Surface == null || files.IsSea(id)) return;
            string skill = timber ? "SKILL_LUMBER" : "SKILL_MINING";
            var yields = (timber ? _logs : _ores).Where(y => y.Level >= first && y.Level <= first + 2)
                .Select(y => new YieldOut { Item = y.Key, Level = y.Level }).ToList();
            var existing = _nodes.Where(n => n.Scene == id && n.Skill == skill && !stacks).ToList();
            string origin = id == 1505002 && timber ? "Timber Part 2, Crete beach [medium]"
                : urban && id != 1030002 ? "local wood band extended to town [estimate]" : "IGG #27038 (2008), Materials [medium]";
            string source = $"{origin}, grades {first}-{yields.Max(y => y.Level)}; special material grades [estimate]";
            if (existing.Count > 0)
            {
                foreach (var node in existing)
                {
                    node.Yields = yields;
                    node.Source = $"map mark '{node.Name}' of {id} [high]; {source}";
                }
                return;
            }

            var random = new Random(id + (stacks ? 2 : timber ? 1 : 0));
            Vector3? ground = null;
            if (timber)
            {
                foreach (var tree in files.TreeTrunks(id).OrderBy(t => Vector3.DistanceSquared(t, scene.Spawn)))
                {
                    if (scene.Surface.Snap(tree.X, tree.Z, 3) is not { } p || Math.Abs(p.Y - tree.Y) > 5) continue;
                    ground = p;
                    break;
                }
                if (urban && ground == null) return;
            }
            // No district mark in this map. Use open ground off the arrival point.
            bool onTree = ground != null;
            ground ??= scene.Surface.Sample(random, p => Vector3.Distance(p, scene.Spawn) > 15 &&
                _nodes.All(n => n.Scene != id || Vector3.Distance(p, new Vector3(n.X, n.Y, n.Z)) > 20) &&
                new[] { (6,0), (-6,0), (0,6), (0,-6) }.All(o =>
                    scene.Surface.HeightAt(p.X + o.Item1, p.Z + o.Item2) is float y && Math.Abs(p.Y - y) < 2));
            if (ground == null) ground = scene.Surface.Center();
            _nodes.Add(new NodeOut
            {
                Id = $"{id}-" + (timber ? "wood" : stacks ? "stacks" : "ore"), Scene = id,
                Skill = skill, Name = timber ? "Timber Felling District" : "Mining District",
                X = ground.Value.X, Y = ground.Value.Y, Z = ground.Value.Z,
                Tools = _nodes.First(n => n.Skill == skill).Tools, Yields = yields,
                Source = source + (onTree ? "; scene trunk near walk patch" : "; location on walk patch [estimate]")
            });
        }
    }
}
