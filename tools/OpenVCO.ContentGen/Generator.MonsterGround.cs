using System.Text.Json;
using OpenVCO.Formats.Navigation;

namespace OpenVCO.ContentGen;

/// <summary>
/// Last placement pass over the monsters of every land scene (suburbs, islands, docks, dungeons, instances; dormant boss adds
/// and treasure guardians included): each spawn must stand where the creature can stand and be reached
/// (<see cref="SpawnGround"/>: the server's walk grid with room for its size, no tree trunk, rock or wall through the body,
/// feet on the walk surface, on ground the scene's entry points reach), outside the town (20 m from NPCs and the map's npc /
/// person / building marks, 12 m from doors, exits and arrival points: the server's ContentFixes rule), not on top of another
/// monster and on the same side of every wall as the rest of its pack. A spot that fails moves to the nearest good one (a pack
/// in town moves as a whole); its Source says why. Positions are the placement heuristic [low] (no client file stores spawn
/// coordinates); the server checks them again at load (ContentFixes, MonsterGroundTests). Hand-made monsters
/// (data/game/monsters.json) are only reported.
/// </summary>
public sealed partial class Generator
{
    private const float TownRadius = 20f, GateRadius = 12f;

    /// <summary>Room (m) kept between two monsters beyond half their clearances.</summary>
    private const float MonsterSpacing = 0.3f;

    private readonly Dictionary<int, SpawnGround?> _spawnGrounds = new();
    private List<(int Scene, float X, float Z, int TargetScene, float TargetX, float TargetZ, bool Sail)>? _allLinks;

    /// <summary>A scene walked on foot: as the server's SceneFiles.IsSea reads it, the client's SEA flag without CITY (docks,
    /// islands and the Hurricane decks carry both) and not the open ocean or the Sea Battle Arena.</summary>
    private bool IsLandScene(int sceneId) => _scenes.TryGetValue(sceneId, out SceneInfo? s) && !(s.Sea && !s.City) && sceneId / 1000 != 1000 && sceneId != 1602400;

    /// <summary>Generated and hand-made scene links (the hand-made ones win at the server, both are ways in).</summary>
    private List<(int Scene, float X, float Z, int TargetScene, float TargetX, float TargetZ, bool Sail)> AllLinks()
    {
        if (_allLinks != null) return _allLinks;
        _allLinks = _links.Select(l => (l.Scene, l.X, l.Z, l.TargetScene, l.TargetX, l.TargetZ, l.Sail)).ToList();
        if (File.Exists(Path.Combine(_gameFolder, "scenelinks.json")))
            foreach (JsonElement l in ReadJson("scenelinks.json").GetProperty("Links").EnumerateArray())
                _allLinks.Add((l.GetProperty("Scene").GetInt32(), l.GetProperty("X").GetSingle(), l.GetProperty("Z").GetSingle(), l.GetProperty("TargetScene").GetInt32(),
                    l.GetProperty("TargetX").GetSingle(), l.GetProperty("TargetZ").GetSingle(), l.TryGetProperty("Sail", out JsonElement sail) && sail.GetBoolean()));
        return _allLinks;
    }

    /// <summary>The spawn ground of a land scene (cached; null for sea scenes and scenes without a walk patch).</summary>
    private SpawnGround? GroundOf(int sceneId)
    {
        if (_spawnGrounds.TryGetValue(sceneId, out SpawnGround? cached)) return cached;
        SpawnGround? ground = null;
        if (IsLandScene(sceneId))
        {
            var entries = new List<(float X, float Z)>();
            foreach (var link in AllLinks())
            {
                if (link.TargetScene == sceneId) entries.Add((link.TargetX, link.TargetZ));
                if (link.Scene == sceneId && !link.Sail) entries.Add((link.X, link.Z));
            }
            SceneInfo scene = _scenes[sceneId];
            entries.Add((scene.SpawnX, scene.SpawnZ));
            try { ground = SpawnGround.Build(_client.Resources.ResourceRoot, sceneId, entries, camps: false); }
            catch (Exception exception) when (exception is IOException or FormatException or InvalidDataException) { ground = null; }
        }
        _spawnGrounds[sceneId] = ground;
        return ground;
    }

    private float ClearanceOf(int model) => SpawnGround.Clearance(_creatures.TryGetValue(model, out CreatureOut? c) ? c.Height ?? 0f : 0f);

    /// <summary>The town of a scene: NPCs and npc / person / building marks (20 m), doors, exits and arrival points (12 m).</summary>
    private List<(float X, float Z, float Radius)> TownOf(int sceneId)
    {
        var town = new List<(float, float, float)>();
        foreach (NpcOut npc in _npcs.Where(n => n.Scene == sceneId)) town.Add((npc.X, npc.Z, TownRadius));
        foreach (HandNpc npc in HandNpcs().Where(n => n.Scene == sceneId)) town.Add((npc.X, npc.Z, TownRadius));
        if (_scenes.TryGetValue(sceneId, out SceneInfo? scene))
            foreach (Mark mark in scene.Marks.Where(m => m.Kind is "npc" or "person" or "building")) town.Add((mark.X, mark.Z, TownRadius));
        foreach (var link in AllLinks())
        {
            if (link.Scene == sceneId && !link.Sail) town.Add((link.X, link.Z, GateRadius));
            if (link.TargetScene == sceneId && link.Scene != sceneId) town.Add((link.TargetX, link.TargetZ, GateRadius));
        }
        return town;
    }

    private static bool InTown(List<(float X, float Z, float Radius)> town, float x, float z, float margin = 0f)
        => town.Any(t => (t.X - x) * (t.X - x) + (t.Z - z) * (t.Z - z) < (t.Radius + margin) * (t.Radius + margin));

    /// <summary>A good spot for a monster of the given clearance near (x, z) on a land scene, with its floor height, or null
    /// (no ground data: the caller keeps its point). For treasure guardians and dig spots placed before the last pass.</summary>
    private (float X, float Z, float Y)? MonsterSpot(int sceneId, float x, float z, float clearance, Func<float, float, bool>? accept = null, float maxDistance = 40f)
        => GroundOf(sceneId)?.Nearest(x, z, clearance, accept, maxDistance);

    private List<SpawnAudit.Spawn> AuditSpawns(int sceneId)
    {
        var spawns = _monsters.Where(m => m.Scene == sceneId).Select(m => new SpawnAudit.Spawn
        {
            Id = m.Id, Name = m.Name, X = m.X, Y = m.Y, Z = m.Z, Clearance = ClearanceOf(m.Model), SummonedBy = m.SummonedBy ?? "",
        }).ToList();
        foreach (JsonElement m in _handMonsters.EnumerateArray().Where(m => m.GetProperty("Scene").GetInt32() == sceneId))
            spawns.Add(new SpawnAudit.Spawn
            {
                Id = m.GetProperty("Id").GetInt32(), Name = m.GetProperty("Name").GetString() ?? "", X = m.GetProperty("X").GetSingle(), Y = m.GetProperty("Y").GetSingle(),
                Z = m.GetProperty("Z").GetSingle(), Clearance = ClearanceOf(m.GetProperty("Model").GetInt32()),
                SummonedBy = m.TryGetProperty("SummonedBy", out JsonElement s) && s.ValueKind == JsonValueKind.String ? s.GetString() ?? "" : "",
            });
        return spawns.OrderBy(s => s.Id).ToList();
    }

    private void KeepMonstersOnGround()
    {
        var handIds = _handMonsters.EnumerateArray().Select(m => m.GetProperty("Id").GetInt32()).ToHashSet();
        var before = new Dictionary<string, int>();
        var after = new Dictionary<string, int>();
        int moved = 0, lifted = 0, packsOutOfTown = 0, stuck = 0, scenesChecked = 0;
        var perScene = new List<string>();
        foreach (int sceneId in _monsters.Select(m => m.Scene).Concat(_handMonsters.EnumerateArray().Select(m => m.GetProperty("Scene").GetInt32())).Distinct().OrderBy(s => s))
        {
            SpawnGround? ground = GroundOf(sceneId);
            if (ground == null) continue;
            scenesChecked++;
            List<SpawnAudit.Problem> found = SpawnAudit.Check(ground, AuditSpawns(sceneId));
            foreach (var g in found.GroupBy(p => p.Kind)) before[g.Key] = before.GetValueOrDefault(g.Key) + g.Count();
            List<(float X, float Z, float Radius)> sceneTown = TownOf(sceneId);
            var byId = _monsters.Where(m => m.Scene == sceneId).ToDictionary(m => m.Id);
            // Placed so far (hand-made monsters stay where they are): the spacing test of the next ones.
            var placed = AuditSpawns(sceneId).Where(s => handIds.Contains(s.Id)).Select(s => (s.X, s.Z, s.Clearance, Key: s.SummonedBy)).ToList();
            bool Free(float x, float z, float clearance, string key)
                => placed.All(p => p.Key != key || (p.X - x) * (p.X - x) + (p.Z - z) * (p.Z - z) >= Sq(0.5f * (p.Clearance + clearance) + MonsterSpacing));
            int movedHere = 0;
            foreach (List<SpawnAudit.Spawn> pack in SpawnAudit.Packs(AuditSpawns(sceneId).Where(s => byId.ContainsKey(s.Id))).OrderBy(p => p[0].Id))
            {
                MonsterOut anchor = byId[pack[0].Id];
                string key = anchor.SummonedBy ?? "";
                // Treasure guardians rise around their dig spot when it is dug, wherever it lies: no town rule for them.
                List<(float X, float Z, float Radius)> town = key.StartsWith("treasure:", StringComparison.Ordinal) ? new() : sceneTown;
                float clearance = pack.Max(s => s.Clearance);
                // A pack in town moves as a whole: its centre to the nearest open ground outside (ContentFixes.KeepOutOfTowns).
                float offsetX = 0f, offsetZ = 0f;
                if (pack.Any(s => InTown(town, s.X, s.Z)))
                {
                    float cx = pack.Average(s => s.X), cz = pack.Average(s => s.Z);
                    float spread = pack.Max(s => MathF.Sqrt(Sq(s.X - cx) + Sq(s.Z - cz)));
                    if (ground.Nearest(cx, cz, clearance, (x, z) => !InTown(town, x, z, spread + 2f), 200f) is { } centre)
                    {
                        (offsetX, offsetZ) = (centre.X - cx, centre.Z - cz);
                        packsOutOfTown++;
                    }
                }
                var anchorAt = (X: anchor.X + offsetX, Z: anchor.Z + offsetZ);
                foreach (SpawnAudit.Spawn member in pack)
                {
                    MonsterOut monster = byId[member.Id];
                    bool isAnchor = ReferenceEquals(monster, anchor);
                    float wantX = monster.X + offsetX, wantZ = monster.Z + offsetZ;
                    bool Cohesive(float x, float z)
                    {
                        if (isAnchor) return true;
                        float straight = MathF.Sqrt(Sq(anchorAt.X - x) + Sq(anchorAt.Z - z));
                        return ground.WalkDistance(anchorAt.X, anchorAt.Z, x, z, SpawnAudit.PackReach) is float d && d <= straight * 1.5f + 4f;
                    }
                    bool Good(float x, float z) => !InTown(town, x, z) && Free(x, z, member.Clearance, key) && Cohesive(x, z);
                    SpawnGround.Fault fault = ground.Check(wantX, wantZ, offsetX == 0f && offsetZ == 0f ? monster.Y : float.NaN, member.Clearance);
                    string why = fault != SpawnGround.Fault.None ? Why(fault)
                        : InTown(town, wantX, wantZ) ? "in town"
                        : !Free(wantX, wantZ, member.Clearance, key) ? "on top of another monster"
                        : !Cohesive(wantX, wantZ) ? "cut off from its pack by a wall or a cliff"
                        : offsetX != 0f || offsetZ != 0f ? "in town (its pack moved out)" : "";
                    if (why.Length == 0)
                    {
                        placed.Add((monster.X, monster.Z, member.Clearance, key));
                        continue;
                    }
                    if (fault is SpawnGround.Fault.Floating or SpawnGround.Fault.Buried && offsetX == 0f && offsetZ == 0f
                        && ground.FloorAt(wantX, wantZ) is float floorHere && ground.Check(wantX, wantZ, floorHere, member.Clearance) == SpawnGround.Fault.None
                        && Good(wantX, wantZ))
                    {
                        // Only the height is wrong: feet onto the walk surface.
                        AddSource(monster, $"; height {monster.Y:0.##} was {(fault == SpawnGround.Fault.Floating ? "above" : "under")} the ground ({floorHere:0.##}): set on it [server, 0.70 walk patch]");
                        monster.Y = R2(floorHere + 0.05f);
                        lifted++;
                        placed.Add((monster.X, monster.Z, member.Clearance, key));
                        continue;
                    }
                    (float X, float Z, float Y)? spot = ground.Nearest(wantX, wantZ, member.Clearance, Good, 30f)
                        ?? (isAnchor ? null : ground.Nearest(anchorAt.X, anchorAt.Z, member.Clearance, Good, 30f))
                        ?? ground.Nearest(wantX, wantZ, member.Clearance, (x, z) => !InTown(town, x, z) && Free(x, z, member.Clearance, key), 80f)
                        ?? ground.Nearest(wantX, wantZ, member.Clearance, null, 80f);
                    if (spot is not { } to)
                    {
                        stuck++;
                        _notes.Add($"monster {monster.Id} {monster.Name} ({sceneId}) at ({monster.X}, {monster.Z}): {why}, no good spot within 80 m");
                        placed.Add((monster.X, monster.Z, member.Clearance, key));
                        continue;
                    }
                    float distance = MathF.Sqrt(Sq(to.X - monster.X) + Sq(to.Z - monster.Z));
                    AddSource(monster, $"; the spot ({monster.X:0.##}, {monster.Z:0.##}) was {why}: moved {distance:0.0} m to open ground [server, 0.70 walk patch and scene models]");
                    monster.X = R2(to.X);
                    monster.Z = R2(to.Z);
                    monster.Y = R2(to.Y + 0.05f);
                    if (isAnchor) anchorAt = (monster.X, monster.Z);
                    placed.Add((monster.X, monster.Z, member.Clearance, key));
                    moved++;
                    movedHere++;
                }
            }
            List<SpawnAudit.Problem> left = SpawnAudit.Check(ground, AuditSpawns(sceneId));
            foreach (var g in left.GroupBy(p => p.Kind)) after[g.Key] = after.GetValueOrDefault(g.Key) + g.Count();
            foreach (SpawnAudit.Problem problem in left.Where(p => handIds.Contains(p.Spawn.Id)))
                _notes.Add($"hand-made monster in {sceneId}: {problem} (edit data/game/monsters.json)");
            if (found.Count + left.Count > 0)
                perScene.Add($"{sceneId} {_scenes[sceneId].Name}: {found.Count} problems before ({string.Join(", ", found.GroupBy(p => p.Kind).Select(g => g.Count() + " " + g.Key))}), {movedHere} moved, {left.Count} left");
        }
        string Counts(Dictionary<string, int> counts) => counts.Count == 0 ? "none" : string.Join(", ", counts.OrderBy(kv => kv.Key, StringComparer.Ordinal).Select(kv => $"{kv.Value} {kv.Key}"));
        _notes.Add($"monster ground: {scenesChecked} land scenes; before: {Counts(before)}; {moved} monsters moved ({packsOutOfTown} packs out of town), {lifted} set onto the ground, {stuck} without a spot; after: {Counts(after)}");
        _notes.AddRange(perScene.Select(s => "monster ground " + s));
        Console.WriteLine($"Monster ground: {scenesChecked} land scenes; before {Counts(before)}; {moved} moved ({packsOutOfTown} packs out of town), {lifted} grounded, {stuck} stuck; after {Counts(after)}");
    }

    private static string Why(SpawnGround.Fault fault) => fault switch
    {
        SpawnGround.Fault.OffGrid => "off the walk patch (inside a rock, a wall, a building or on water)",
        SpawnGround.Fault.Unreachable => "on walk patch no way in reaches (a ledge or a closed pocket)",
        SpawnGround.Fault.Floating => "above the ground",
        SpawnGround.Fault.Buried => "under the ground",
        SpawnGround.Fault.InsideGeometry => "inside scene geometry (a trunk, a rock, a post)",
        _ => "pressed against a wall or a cliff (no room for its size)",
    };

    private static float Sq(float value) => value * value;

    /// <summary>Appends a note to a monster's Source, before the closing "the leader" mark of a treasure guardian (which ends it).</summary>
    private static void AddSource(MonsterOut monster, string note)
    {
        const string leader = "; the leader: elite stats of its level [estimate]";
        monster.Source = monster.Source.EndsWith(leader, StringComparison.Ordinal)
            ? monster.Source[..^leader.Length] + note + leader
            : monster.Source + note;
    }
}
