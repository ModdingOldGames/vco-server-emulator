using System.Text.Json;

namespace OpenVCO.ContentGen;

/// <summary>Reborn's own order of tasks (data/game/research-070/quest-order-reborn.json): what a task waits for, what starts after it and
/// from which level it is offered, where the 0.70 order repeats itself. Runs after every other quest pass.</summary>
public sealed partial class Generator
{
    private sealed class QuestOrderTable
    {
        public List<QuestOrder> Order { get; set; } = new();
        public List<QuestFoe> Foes { get; set; } = new();
    }

    private sealed class QuestOrder
    {
        public int Id { get; set; }
        public string Why { get; set; } = "";
        public int? Next { get; set; }
        public List<int>? Prerequisites { get; set; }
        public int? MinLevel { get; set; }
    }

    private sealed class QuestFoe
    {
        public int Quest { get; set; }
        /// <summary>Tells entries of one name apart (docs/values).</summary>
        public string Id { get; set; } = "";
        public string Name { get; set; } = "";
        public int Attack { get; set; }
        /// <summary>Metres the whole group moves from where it was measured or placed; the ground gives the height.</summary>
        public float MoveX { get; set; }
        public float MoveZ { get; set; }
        /// <summary>At least so many metres between any two of them, and from anything else that attacks: beyond sight and stroll, one sees him at a time.</summary>
        public float Apart { get; set; }
        /// <summary>Where they stand, one each ([x, z] in Scene): the first take over the monsters of that name there, the others are new.</summary>
        public int Scene { get; set; }
        public List<float[]> Places { get; set; } = new();
        /// <summary>All of them are new and count for this quest alone: others of the name keep their place and their quests.</summary>
        public bool OnlyFor { get; set; }
        public string? Loot { get; set; }
        public int Model { get; set; }
        public int Level { get; set; }
        public int Hp { get; set; }
        public int Defence { get; set; }
        public int Hit { get; set; }
        public int Dodge { get; set; }
        public int KillExp { get; set; }
        public int Gold { get; set; }
        public int GoldMax { get; set; }
        public int RespawnSeconds { get; set; }
        /// <summary>They stand on an instance floor and come back in its copy, for the quest wants more than stand there.</summary>
        public bool RespawnInCopies { get; set; }
        public string Why { get; set; } = "";
    }

    private QuestOrderTable ReadQuestOrder()
    {
        string path = Path.Combine(_gameFolder, "research-070", "quest-order-reborn.json");
        return File.Exists(path) ? JsonSerializer.Deserialize<QuestOrderTable>(File.ReadAllText(path), new JsonSerializerOptions { PropertyNameCaseInsensitive = true }) ?? new() : new();
    }

    /// <summary>The attack and the place of monsters that stand only for one quest; after the last pass that places monsters.</summary>
    private void ApplyQuestFoes070()
    {
        foreach (QuestFoe foe in ReadQuestOrder().Foes)
        {
            var stand = foe.Places.Count > 0 ? PlaceFoes(foe) : _monsters.Where(m => m.Name == foe.Name && m.OnlyFor == null).ToList();
            if (stand.Count == 0) _notes.Add($"quest order: no monster {foe.Name}");
            foreach (MonsterOut m in stand)
            {
                if (foe.Attack > 0 && m.Attack != foe.Attack)
                {
                    m.Source += $"; attack {m.Attack} -> {foe.Attack}: {foe.Why} (quest {foe.Quest}, quest-order-reborn.json)";
                    m.Attack = foe.Attack;
                }
                if (foe.MoveX == 0 && foe.MoveZ == 0) continue;
                (float x, float z) = (R2(m.X + foe.MoveX), R2(m.Z + foe.MoveZ));
                if (GroundOf(m.Scene)?.FloorAt(x, z) is not float floor) { _notes.Add($"quest order: no ground for {foe.Name} at {x}, {z}"); continue; }
                m.Source += $"; moved from {m.X}, {m.Z}: {foe.Why} (quest {foe.Quest}, quest-order-reborn.json)";
                (m.X, m.Y, m.Z) = (x, R2(floor), z);
            }
            if (foe.Apart > 0) StandApart(foe, stand);
        }
    }

    /// <summary>The foes that stand at places of their own, with the values of the table.</summary>
    private List<MonsterOut> PlaceFoes(QuestFoe foe)
    {
        var known = foe.OnlyFor ? new List<MonsterOut>() : _monsters.Where(m => m.Name == foe.Name && m.SummonedBy == null && m.Boss == null && m.OnlyFor == null).OrderBy(m => m.Id).ToList();
        if (known.Exists(m => m.Scene == foe.Scene)) known.RemoveAll(m => m.Scene != foe.Scene);
        var stand = new List<MonsterOut>();
        foreach (float[] place in foe.Places)
        {
            if (GroundOf(foe.Scene)?.FloorAt(place[0], place[1]) is not float floor) { _notes.Add($"quest order: no ground for {foe.Name} at {place[0]}, {place[1]}"); continue; }
            MonsterOut m;
            if (stand.Count < known.Count) m = known[stand.Count];
            else
            {
                int last = Math.Max(_monsters.Max(o => o.Id), _handMonsters.EnumerateArray().Select(o => o.GetProperty("Id").GetInt32()).DefaultIfEmpty(0).Max());
                // without values of its own it is another of those that stand there
                m = foe.Level == 0 && known.Count > 0 ? JsonSerializer.Deserialize<MonsterOut>(JsonSerializer.Serialize(known[0]))! : new MonsterOut { Name = foe.Name, Aggressive = true, Source = "0.70 name; placed for a quest" };
                if (foe.Level == 0 && known.Count > 0) (m.Tier, m.Source) = (known[0].Tier, $"another {foe.Name} as {known[0].Id}");
                m.Id = last + 1;
                _monsters.Add(m);
            }
            m.Source += $"; {(foe.Level > 0 ? "place, level and values" : $"place (was {m.Scene}: {m.X}, {m.Z})")} of ours: {foe.Why} (quest {foe.Quest}, quest-order-reborn.json)";
            (m.Scene, m.X, m.Y, m.Z) = (foe.Scene, R2(place[0]), R2(floor), R2(place[1]));
            stand.Add(m);
            if (foe.Level == 0) continue; // he keeps his own values
            (m.Model, m.Level, m.Hp, m.Attack, m.Defence, m.Hit, m.Dodge) = (foe.Model, foe.Level, foe.Hp, foe.Attack, foe.Defence, foe.Hit, foe.Dodge);
            (m.KillExp, m.Gold, m.GoldMax, m.RespawnSeconds, m.RespawnMaxSeconds, m.Tier) = (foe.KillExp, foe.Gold, foe.GoldMax, foe.RespawnSeconds > 0 ? foe.RespawnSeconds : null, null, 0);
            if (foe.Loot != null) m.Loot = foe.Loot;
            // what the first pass worked out for him no longer holds
            m.Source = System.Text.RegularExpressions.Regex.Replace(m.Source, @"; HP fit \(2005 17173 open-world table[^;]*", $"; HP {foe.Hp} of ours");
            if (foe.RespawnInCopies) m.RespawnInCopies = true;
            if (foe.OnlyFor) m.OnlyFor = new() { foe.Quest };
        }
        return stand;
    }

    /// <summary>Each keeps its place if it can; the next ones step to the nearest open ground clear of those before and of everything else that attacks.</summary>
    private void StandApart(QuestFoe foe, List<MonsterOut> stand)
    {
        static float Far(float ax, float az, float bx, float bz) => MathF.Sqrt((ax - bx) * (ax - bx) + (az - bz) * (az - bz));
        foreach (IGrouping<int, MonsterOut> scene in stand.GroupBy(m => m.Scene))
        {
            var others = _monsters.Where(m => m.Scene == scene.Key && m.Aggressive && m.SummonedBy == null && !stand.Contains(m)).Select(m => (m.X, m.Z))
                .Concat(_handMonsters.EnumerateArray().Where(m => m.GetProperty("Scene").GetInt32() == scene.Key).Select(m => (X: m.GetProperty("X").GetSingle(), Z: m.GetProperty("Z").GetSingle()))).ToList();
            var gates = AllLinks().SelectMany(l => new[] { (Scene: l.Scene, l.X, l.Z), (Scene: l.TargetScene, X: l.TargetX, Z: l.TargetZ) }).Where(l => l.Scene == scene.Key).ToList();
            var placed = new List<(float X, float Z)>();
            foreach (MonsterOut m in scene.OrderBy(m => m.Id))
            {
                bool Clear(float x, float z) => placed.TrueForAll(p => Far(p.X, p.Z, x, z) >= foe.Apart) && others.TrueForAll(p => Far(p.X, p.Z, x, z) >= foe.Apart) && gates.TrueForAll(p => Far(p.X, p.Z, x, z) >= foe.Apart);
                if (MonsterSpot(m.Scene, m.X, m.Z, ClearanceOf(m.Model), Clear, 60f) is not { } spot) { _notes.Add($"quest order: {foe.Name} {m.Id} finds no place {foe.Apart} m apart"); placed.Add((m.X, m.Z)); continue; }
                placed.Add((spot.X, spot.Z));
                if (Far(spot.X, spot.Z, m.X, m.Z) < 0.1f) continue;
                m.Source += $"; {foe.Apart} m apart, was at {m.X}, {m.Z}: one attacks at a time (quest {foe.Quest}, quest-order-reborn.json)";
                (m.X, m.Y, m.Z) = (R2(spot.X), R2(spot.Y), R2(spot.Z));
            }
        }
    }

    private void ApplyQuestOrder070()
    {
        foreach (QuestOrder o in ReadQuestOrder().Order)
        {
            if (_quests.FirstOrDefault(q => q.Id == o.Id) is not { } q) { _notes.Add($"quest order: no quest {o.Id}"); continue; }
            var was = new List<string>();
            if (o.Next is { } next) { was.Add($"next {q.Next}"); q.Next = next > 0 ? next : null; }
            if (o.Prerequisites is { } before) { was.Add($"after {string.Join(", ", q.Prerequisites ?? new())}"); q.Prerequisites = before; }
            if (o.MinLevel is { } level) { was.Add($"level {q.MinLevel}"); q.MinLevel = level; }
            q.Source += $"; Reborn order (was {string.Join("; ", was)}): {o.Why} (quest-order-reborn.json)";
        }
    }
}
