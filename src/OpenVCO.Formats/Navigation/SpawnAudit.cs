using System;
using System.Collections.Generic;
using System.Linq;

namespace OpenVCO.Formats.Navigation
{
    /// <summary>
    /// Audit of the land monster spawns of one scene against its <see cref="SpawnGround"/>: each spot's
    /// <see cref="SpawnGround.Fault"/>, monsters stacked on one another, and pack members cut off from their pack (a wall, a
    /// cliff or a fence between them: the walking distance is much longer than the straight one, or there is no way round
    /// within <see cref="PackReach"/>). Shared by the content generator (before / after its placement pass) and the tests.
    /// </summary>
    public static class SpawnAudit
    {
        /// <summary>One spawn: a monster's spot, its room (<see cref="SpawnGround.Clearance"/>) and, for dormant ones (boss adds,
        /// treasure guardians), the key that wakes it.</summary>
        public sealed class Spawn
        {
            public int Id { get; set; }
            public string Name { get; set; } = "";
            public float X { get; set; }
            public float Y { get; set; } = float.NaN;
            public float Z { get; set; }
            public float Clearance { get; set; } = 1f;
            public string SummonedBy { get; set; } = "";
        }

        /// <summary>Problem kinds beside the <see cref="SpawnGround.Fault"/>s.</summary>
        public const string Stacked = "Stacked", CutOff = "CutOffFromPack";

        /// <summary>Monsters of one name standing this close (chained) form one pack (as the server's ContentFixes.Packs).</summary>
        public const float PackLink = 12f;

        /// <summary>Walking distance searched between pack members.</summary>
        public const float PackReach = 60f;

        public sealed class Problem
        {
            public Spawn Spawn { get; set; } = null!;
            public string Kind { get; set; } = "";
            public string Detail { get; set; } = "";
            public override string ToString() => $"{Spawn.Name} ({Spawn.Id}) at ({Spawn.X:F1}, {Spawn.Z:F1}): {Kind}{(Detail.Length > 0 ? " - " + Detail : "")}";
        }

        public static List<Problem> Check(SpawnGround ground, IReadOnlyList<Spawn> spawns)
        {
            var problems = new List<Problem>();
            foreach (Spawn s in spawns)
            {
                SpawnGround.Fault fault = ground.Check(s.X, s.Z, s.Y, s.Clearance);
                if (fault == SpawnGround.Fault.None) continue;
                string detail = fault is SpawnGround.Fault.Floating or SpawnGround.Fault.Buried && ground.FloorAt(s.X, s.Z) is float floor
                    ? $"y {s.Y:F1}, ground {floor:F1}" : "";
                problems.Add(new Problem { Spawn = s, Kind = fault.ToString(), Detail = detail });
            }
            // Stacked: two monsters closer than their bodies (dormant ones only against their own wave).
            for (int i = 0; i < spawns.Count; i++)
            for (int j = i + 1; j < spawns.Count; j++)
            {
                Spawn a = spawns[i], b = spawns[j];
                if (a.SummonedBy != b.SummonedBy) continue;
                float limit = 0.5f * (a.Clearance + b.Clearance);
                float dx = a.X - b.X, dz = a.Z - b.Z;
                if (dx * dx + dz * dz < limit * limit)
                    problems.Add(new Problem { Spawn = b, Kind = Stacked, Detail = $"{Math.Sqrt(dx * dx + dz * dz):F1} m from {a.Name} ({a.Id})" });
            }
            foreach (List<Spawn> pack in Packs(spawns))
            {
                Spawn anchor = pack[0];
                if (!ground.Grid.IsWalkable(anchor.X, anchor.Z)) continue;
                foreach (Spawn member in pack.Skip(1))
                {
                    if (!ground.Grid.IsWalkable(member.X, member.Z)) continue;
                    float straight = (float)Math.Sqrt((anchor.X - member.X) * (anchor.X - member.X) + (anchor.Z - member.Z) * (anchor.Z - member.Z));
                    float? walk = ground.WalkDistance(anchor.X, anchor.Z, member.X, member.Z, PackReach);
                    if (walk is float d && d <= straight * 1.5f + 4f) continue;
                    problems.Add(new Problem
                    {
                        Spawn = member, Kind = CutOff,
                        Detail = walk is float w ? $"{w:F0} m round to {anchor.Name} ({anchor.Id}) {straight:F0} m away" : $"no way to {anchor.Name} ({anchor.Id}) {straight:F0} m away",
                    });
                }
            }
            return problems;
        }

        /// <summary>Monsters of one name (and wake key) standing within <see cref="PackLink"/> of each other, chained; each pack
        /// ordered by id.</summary>
        public static List<List<Spawn>> Packs(IEnumerable<Spawn> spawns)
        {
            var packs = new List<List<Spawn>>();
            foreach (IGrouping<(string, string), Spawn> kind in spawns.GroupBy(s => (s.Name, s.SummonedBy)))
            {
                var left = kind.OrderBy(s => s.Id).ToList();
                while (left.Count > 0)
                {
                    var pack = new List<Spawn> { left[0] };
                    left.RemoveAt(0);
                    for (int i = 0; i < pack.Count; i++)
                    {
                        Spawn a = pack[i];
                        foreach (Spawn b in left.Where(b => (a.X - b.X) * (a.X - b.X) + (a.Z - b.Z) * (a.Z - b.Z) <= PackLink * PackLink).ToList())
                        {
                            pack.Add(b);
                            left.Remove(b);
                        }
                    }
                    packs.Add(pack.OrderBy(s => s.Id).ToList());
                }
            }
            return packs;
        }
    }
}
