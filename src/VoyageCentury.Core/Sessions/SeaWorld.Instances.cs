using OpenVCO.Formats.Navigation;
using VoyageCentury.Core.Data;
using VoyageCentury.Core.Logging;

namespace VoyageCentury.Core.Sessions;

/// <summary>A sea instance as it runs: where its waters are and which ships belong to it.</summary>
public sealed class SeaInstanceState
{
    public required SeaInstance Definition { get; init; }
    public float X { get; set; }
    public float Z { get; set; }
    public List<int> Ships { get; } = [];
    public int BossId { get; set; }
    public long LastReset { get; set; } = GameClock.TickCount64;
    public int Resets { get; set; }
}

/// <summary>
/// Sea instances (docs/sea-combat.md): pirate waters with fleets by rank, elite ships and a boss, hosted in client 1.21 sea
/// scenes (the beta has no scene of its own for them). Ships respawn on their timers; an instance is restored whole every
/// ResetMinutes once nobody is inside; captains below the instance's Sea Battle level are turned back at its edge.
/// </summary>
public sealed partial class SeaWorld
{
    private const int FirstInstanceId = 950_000;
    private readonly List<SeaInstanceState> _instances = [];
    private readonly Dictionary<ClientSession, string> _insideInstance = [];

    public IReadOnlyList<SeaInstanceState> Instances => _instances;

    private void BuildInstances()
    {
        int nextId = FirstInstanceId;
        foreach (SeaInstance instance in Combat.Instances)
        {
            if (!_context.Data.Scenes.Exists(instance.Scene) || !_context.Data.Scenes.IsSea(instance.Scene))
            {
                Log.Warn("Sea", $"sea instance {instance.Name}: scene {instance.Scene} is not a sea scene of this client");
                continue;
            }
            (float cx, float cz) = float.IsNaN(instance.X) || float.IsNaN(instance.Z) ? AutoCenter(instance.Scene, instance.Radius) : (instance.X, instance.Z);
            var state = new SeaInstanceState { Definition = instance, X = cx, Z = cz };
            string prefix = instance.ShipPrefix.Length > 0 ? instance.ShipPrefix : Combat.RegionOf(instance.Region)?.ShipPrefix ?? "";
            int total = Math.Max(1, instance.Fleets.Sum(fleet => fleet.Count));
            int index = 0;
            foreach (SeaInstanceFleet fleet in instance.Fleets)
            {
                for (int i = 0; i < fleet.Count; i++, index++)
                {
                    double angle = 2 * Math.PI * index / total;
                    float ring = instance.Radius * (fleet.Elite ? 0.35f : 0.6f);
                    float x = cx + (float)Math.Sin(angle) * ring, z = cz + (float)Math.Cos(angle) * ring;
                    SeaNpcDefinition ship = SeaContent.Pirate(Combat, nextId++, instance.Scene, prefix, fleet.Rank, fleet.Kind, x, z, fleet.Name,
                        fleet.Elite ? Combat.Elite : null);
                    Dress(ship, SeaShipLooks.Pirate, prefix, instance.Scene, x, z);
                    ship.Ai = "Hunter";
                    ship.Instance = instance.Key;
                    ship.Elite = fleet.Elite;
                    ship.Loot = fleet.Loot;
                    ship.RespawnSeconds = fleet.RespawnSeconds;
                    ship.AggroRadius = Math.Min(AggroRadiusOf(ship), instance.Radius * 0.9f);
                    ship.LeashRadius = instance.Radius * 1.6f;
                    ship.WanderRadius = Math.Min(35f, instance.Radius * 0.3f);
                    ship.Heading = (int)(angle * 1800.0 / Math.PI) % 3600;
                    _ships[ship.Id] = new SeaNpcState(ship);
                    state.Ships.Add(ship.Id);
                }
            }
            if (instance.Boss is { } boss)
            {
                SeaNpcDefinition ship = SeaContent.Pirate(Combat, nextId++, instance.Scene, prefix, boss.Rank, boss.Kind, cx, cz, boss.Name, Combat.Boss);
                ship.Ai = "Hunter";
                ship.Instance = instance.Key;
                ship.Boss = true;
                ship.Loot = boss.Loot;
                ship.FleePercent = 0;
                ship.RespawnSeconds = boss.RespawnSeconds;
                if (boss.Model > 0) ship.Model = boss.Model;
                Dress(ship, SeaShipLooks.Pirate, prefix, instance.Scene, cx, cz);
                if (boss.Cannon.Length > 0) ship.Cannon = boss.Cannon;
                ship.AggroRadius = instance.Radius * 0.8f;
                ship.LeashRadius = instance.Radius * 1.4f;
                ship.WanderRadius = Math.Min(20f, instance.Radius * 0.2f);
                _ships[ship.Id] = new SeaNpcState(ship);
                state.Ships.Add(ship.Id);
                state.BossId = ship.Id;
            }
            _instances.Add(state);
            Log.Info("Sea", $"sea instance {instance.Name}: scene {instance.Scene} at ({cx:F0}, {cz:F0}), {state.Ships.Count} ships{(state.BossId != 0 ? ", boss " + instance.Boss!.Name : "")}");
        }
    }

    /// <summary>Open water for an instance whose centre is not given: a main-water point with room for the instance's radius
    /// around it, a short sail (radius + 80 to radius + 300 units) from the scene's links (berth, way to the high seas) and as
    /// far as possible from the straight routes between them, so captains passing through are not caught.</summary>
    private (float X, float Z) AutoCenter(int scene, float radius)
    {
        NavGrid? grid = GridOf(scene) ?? SceneNavigation.ForMovement(_context.Settings.ResourcePath, scene, atSea: true);
        System.Numerics.Vector3 spawn = _context.Data.Scenes.SpawnPoint(scene);
        if (grid == null) return (spawn.X + 150f, spawn.Z);
        var avoid = SceneLinks.Load(_context.Settings).InScene(scene).Select(link => (link.X, link.Z)).ToList();
        if (avoid.Count == 0) avoid.Add((spawn.X, spawn.Z));
        float near = radius + 80f, far = radius + 300f;
        int step = Math.Max(1, (int)(6f / grid.CellSize));
        float room = radius * 0.6f;
        (float X, float Z) best = (spawn.X, spawn.Z);
        float bestScore = float.MinValue;
        for (int cz = 0; cz < grid.Height; cz += step)
        {
            for (int cx = 0; cx < grid.Width; cx += step)
            {
                (float x, float z) = grid.Center(cx, cz);
                if (!ClientSession.InMainWater(grid, x, z)) continue;
                bool open = true;
                for (int k = 0; k < 12 && open; k++)
                {
                    double a = Math.PI * 2 * k / 12;
                    open = grid.IsWalkable(x + (float)Math.Sin(a) * room, z + (float)Math.Cos(a) * room);
                }
                if (!open) continue;
                float nearest = avoid.Min(p => Distance(x, z, p.X, p.Z));
                float score = nearest < near ? nearest - 10000f : nearest > far ? -nearest : RouteClearance(x, z, avoid);
                if (score > bestScore) (best, bestScore) = ((x, z), score);
            }
        }
        return best;
    }

    /// <summary>Distance from a point to the nearest straight route between two of the scene's links.</summary>
    private static float RouteClearance(float x, float z, List<(float X, float Z)> links)
    {
        float best = float.MaxValue;
        for (int a = 0; a < links.Count; a++)
        {
            best = Math.Min(best, Distance(x, z, links[a].X, links[a].Z));
            for (int b = a + 1; b < links.Count; b++)
            {
                (float ax, float az) = links[a];
                (float bx, float bz) = links[b];
                float dx = bx - ax, dz = bz - az;
                float length = dx * dx + dz * dz;
                float t = length < 1e-3f ? 0f : Math.Clamp(((x - ax) * dx + (z - az) * dz) / length, 0f, 1f);
                best = Math.Min(best, Distance(x, z, ax + t * dx, az + t * dz));
            }
        }
        return best;
    }

    private readonly HashSet<int> _afloatChecked = [];

    /// <summary>Instance ships are put on water when their scene is first sailed (building a scene's sea mask takes a while,
    /// so it is not done for every instance scene at start-up).</summary>
    public void EnsureAfloat(int scene)
    {
        if (!_afloatChecked.Add(scene)) return;
        foreach (SeaNpcState ship in _ships.Values.Where(s => s.Definition.Scene == scene && s.Definition.Instance.Length > 0))
        {
            SeaNpcDefinition definition = ship.Definition;
            (float x, float z) = (definition.X, definition.Z);
            KeepAfloat(_context, definition);
            if (definition.X == x && definition.Z == z) continue;
            ship.HomeX = definition.X;
            ship.HomeZ = definition.Z;
            if (!ship.Moving) ship.PlaceAt(definition.X, definition.Z, definition.Heading);
        }
    }

    public SeaInstanceState? InstanceAt(int scene, float x, float z, float margin = 0f)
        => _instances.FirstOrDefault(i => i.Definition.Scene == scene && Distance(x, z, i.X, i.Z) <= i.Definition.Radius + margin);

    private void TickInstances(Dictionary<int, List<ClientSession>> byScene, long now)
    {
        if (_instances.Count == 0) return;
        foreach (ClientSession session in _insideInstance.Keys.Where(s => !s.InWorld || !s.AtSea).ToList()) _insideInstance.Remove(session);
        foreach (SeaInstanceState instance in _instances)
        {
            SeaInstance definition = instance.Definition;
            byScene.TryGetValue(definition.Scene, out List<ClientSession>? here);
            bool occupied = false;
            foreach (ClientSession session in here ?? [])
            {
                if (session.Mover == null || session.SeaSunk) continue;
                (float x, float z) = session.Mover.Now();
                float distance = Distance(x, z, instance.X, instance.Z);
                if (distance <= definition.Radius * 2f) occupied = true;
                bool inside = distance <= definition.Radius + 25f;
                bool known = _insideInstance.TryGetValue(session, out string? key) && key == definition.Key;
                if (inside && !known) EnterInstance(session, instance, x, z);
                else if (!inside && known) _insideInstance.Remove(session);
            }
            if (!occupied && now - instance.LastReset > Math.Max(1, definition.ResetMinutes) * 60_000L) ResetInstance(instance, now);
        }
    }

    private void EnterInstance(ClientSession session, SeaInstanceState instance, float x, float z)
    {
        SeaInstance definition = instance.Definition;
        int level = session.SkillLevel("SKILL_SEABATTLE");
        if (_context.Settings.SeaCombat.EnforceInstanceLevels && level < definition.MinSeaBattleLevel)
        {
            float dx = x - instance.X, dz = z - instance.Z;
            float length = Math.Max(0.1f, MathF.Sqrt(dx * dx + dz * dz));
            float back = definition.Radius + 60f;
            session.SystemMessage($"{definition.Name}: these pirate waters need Sea Battle level {definition.MinSeaBattleLevel} (yours is {level}). You turn back.",
                SystemMessageKind.System);
            session.SeaEvent(0, "InstanceRefused", definition.Key, definition.MinSeaBattleLevel, level, definition.Name);
            session.MoveTo(instance.X + dx / length * back, instance.Z + dz / length * back);
            return;
        }
        _insideInstance[session] = definition.Key;
        SeaNpcState? boss = instance.BossId != 0 ? _ships.GetValueOrDefault(instance.BossId) : null;
        session.SystemMessage($"You enter {definition.Name}: pirate waters (Sea Battle {definition.MinSeaBattleLevel}+"
            + (definition.RecommendedTeam > 1 ? $", a team of {definition.RecommendedTeam} recommended" : "")
            + (boss is { Dead: false } ? $"). The {boss.Definition.Name} is here." : ")."), SystemMessageKind.System);
        session.SeaEvent(0, "InstanceEnter", definition.Key, definition.MinSeaBattleLevel, definition.RecommendedTeam, definition.Name);
    }

    /// <summary>Restores every ship of an instance (afloat, full, at home) and shows the change to whoever is in the scene.</summary>
    public void ResetInstance(SeaInstanceState instance, long now = 0)
    {
        instance.LastReset = now == 0 ? Now : now;
        instance.Resets++;
        List<ClientSession> sailors = Sailors(instance.Definition.Scene, 0).ToList();
        foreach (int id in instance.Ships)
        {
            if (!_ships.TryGetValue(id, out SeaNpcState? ship)) continue;
            bool changed = ship.Dead || ship.Gone || ship.Hull < ship.Definition.Hull || ship.Sailors < ship.Definition.Sailors;
            if (!changed) continue;
            Restore(ship);
            foreach (ClientSession session in sailors) session.SendSeaNpc(ship);
        }
        Log.Debug("Sea", $"sea instance {instance.Definition.Name} reset");
    }
}
