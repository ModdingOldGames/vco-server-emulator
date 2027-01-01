using OpenVCO.Formats.Navigation;
using VoyageCentury.Core.Data;
using VoyageCentury.Core.Logging;
using VoyageCentury.Core.Protocol.Packets;

namespace VoyageCentury.Core.Sessions;

/// <summary>
/// NPC ships on the world map (research table sec2_sea_npcs_and_bosses, docs/sea-combat.md): the Sea Battlefields' armed
/// ships and flagships, the 14 pirate bosses lured by trade goods and the 6 sea world bosses that patrol between ports.
/// They sail the map like the captains' toy ships; when one catches a captain, or a captain clicks it, the fight moves to the
/// offshore scene of the nearest port ("it will turn into the scene in offing") against a copy of the ship, and the ship
/// leaves the map until its respawn (sunk) or until the captain got away.
/// </summary>
public sealed partial class SeaWorld
{
    private const int FirstWorldId = 940_000;
    private readonly HashSet<int> _worldSpawnsBuilt = [];
    private int _nextWorldId = FirstWorldId;

    public static bool IsOceanScene(int scene) => scene / 1000 == 1000;

    /// <summary>Creates the world-map ships of a world map the first time it is sailed (its sea mask is needed to put them on
    /// water and is built then anyway).</summary>
    public void EnsureWorldSpawns(int scene)
    {
        if (!IsOceanScene(scene) || !_context.Settings.SeaCombat.Ai || !_worldSpawnsBuilt.Add(scene)) return;
        List<MarketPort> ports = GameplayData.For(_context.Settings).Ports;
        long now = Now;
        int count = 0;
        foreach (WorldShipSpawn spawn in Combat.WorldSpawns)
        {
            if (spawn.Points.Count == 0 && spawn.RoutePorts.Count == 0) continue;
            // battlefield ring ships and flagships sail inside the battlefield copies instead (SeaWorld.Battlefields)
            if (ReplacedByBattlefield(spawn)) continue;
            // the smugglers sail as night traffic from their bases instead (SeaWorld.Traffic)
            if (ReplacedByTraffic(spawn)) continue;
            List<float[]> route = spawn.RoutePorts
                .Select(place => ports.FirstOrDefault(p => string.Equals(p.Place, place, StringComparison.OrdinalIgnoreCase)))
                .Where(port => port != null).Select(port => new[] { port!.X, port.Z }).ToList();
            int map = spawn.Scene != 0 ? spawn.Scene : MapOf(ports, route.Count > 0 ? route[0] : spawn.Points[0]);
            if (map != scene) continue;
            bool patrols = route.Count > 1;
            List<float[]> places = patrols ? [route[0]] : spawn.Points;
            for (int i = 0; i < places.Count; i++)
            {
                (float x, float z) = (places[i][0], places[i][1]);
                (x, z) = Afloat(scene, x, z);
                int rank = spawn.Ranks.Count == 0 ? 1 : spawn.Ranks[i % spawn.Ranks.Count];
                SeaNpcDefinition ship = WorldShip(spawn, _nextWorldId++, scene, x, z, rank, patrols ? route : null);
                var state = new SeaNpcState(ship);
                _ships[ship.Id] = state;
                count++;
                if (spawn.FirstSpawnMinutes > 0)
                {
                    // Not on the map before its first timer runs out (counted from server start).
                    long due = _started + spawn.FirstSpawnMinutes * 60_000L;
                    if (due > now)
                    {
                        state.Dead = state.Gone = true;
                        Later((due - now) / 1000.0, () => ReturnToMap(state));
                    }
                }
            }
        }
        Log.Info("Sea", $"world map {scene}: {count} NPC ships (battlefields, lured bosses, world bosses)");
    }

    /// <summary>The ships EnsureWorldSpawns puts on the world maps, also of a map nobody has sailed yet: one a place, where the data
    /// says (for the Voyage Log's links; a patrol at its first port).</summary>
    public IEnumerable<SeaNpcDefinition> WorldShips()
    {
        if (!_context.Settings.SeaCombat.Ai) yield break;
        List<MarketPort> ports = GameplayData.For(_context.Settings).Ports;
        foreach (WorldShipSpawn spawn in Combat.WorldSpawns)
        {
            if (ReplacedByBattlefield(spawn) || ReplacedByTraffic(spawn)) continue;
            MarketPort? first = spawn.RoutePorts.Select(place => ports.FirstOrDefault(p => string.Equals(p.Place, place, StringComparison.OrdinalIgnoreCase))).FirstOrDefault(p => p != null);
            List<float[]> places = first != null ? [[first.X, first.Z]] : spawn.Points;
            for (int i = 0; i < places.Count; i++)
                yield return WorldShip(spawn, 0, spawn.Scene != 0 ? spawn.Scene : MapOf(ports, places[0]), places[i][0], places[i][1], spawn.Ranks.Count == 0 ? 1 : spawn.Ranks[i % spawn.Ranks.Count], null);
        }
    }

    private readonly long _started = GameClock.TickCount64;

    /// <summary>One world-map ship of a spawn entry at (x, z).</summary>
    private SeaNpcDefinition WorldShip(WorldShipSpawn spawn, int id, int scene, float x, float z, int rank, List<float[]>? route)
    {
        ShipGrade? grade = spawn.Boss ? Combat.Boss : spawn.Elite ? Combat.Elite : null;
        SeaNpcDefinition ship = SeaContent.Pirate(Combat, id, scene, spawn.Prefix, rank, spawn.Kind, x, z, spawn.Name, grade);
        // a documented boss hull (Fandom / 17173 lists) is not the ladder's: its experience is the plain rate
        if (spawn.Hull > 0) { ship.Hull = spawn.Hull; ship.HitExperiencePercent = 100; }
        if (spawn.Sail > 0) ship.Sail = spawn.Sail;
        if (spawn.Sailors > 0) ship.Sailors = spawn.Sailors;
        if (spawn.Model > 0) ship.Model = spawn.Model;
        Dress(ship, SeaShipLooks.Pirate, spawn.Prefix, scene, x, z);
        if (spawn.Cannon.Length > 0) ship.Cannon = spawn.Cannon;
        ship.Ai = spawn.Aggressive ? "Hunter" : "Patrol";
        ship.Boss = spawn.Boss;
        ship.Elite = spawn.Elite;
        ship.LuredByCargo = spawn.LuredByCargo;
        ship.Loot = spawn.Loot;
        ship.RespawnSeconds = Math.Max(10, spawn.RespawnSeconds);
        ship.RespawnMaxSeconds = spawn.RespawnMaxSeconds;
        ship.AggroRadius = Combat.OceanAggroRadius;
        ship.WanderRadius = Combat.OceanWanderRadius;
        ship.FleePercent = 0;
        if (route != null) ship.Route = route;
        return ship;
    }

    /// <summary>GM / tests: puts the ship of one point of a world spawn on its map now, also one a battlefield replaces.</summary>
    public SeaNpcState PlaceWorldShip(string key, int point = 0)
    {
        WorldShipSpawn spawn = Combat.WorldSpawns.First(s => string.Equals(s.Key, key, StringComparison.OrdinalIgnoreCase));
        List<MarketPort> ports = GameplayData.For(_context.Settings).Ports;
        float[] at = spawn.Points[Math.Clamp(point, 0, spawn.Points.Count - 1)];
        int scene = spawn.Scene != 0 ? spawn.Scene : MapOf(ports, at);
        (float x, float z) = Afloat(scene, at[0], at[1]);
        int rank = spawn.Ranks.Count == 0 ? 1 : spawn.Ranks[point % spawn.Ranks.Count];
        SeaNpcState state = Spawn(WorldShip(spawn, _nextWorldId++, scene, x, z, rank, null));
        return state;
    }

    private static int MapOf(List<MarketPort> ports, float[] point)
        => ports.Where(p => p.Map != 0).OrderBy(p => Distance(p.X, p.Z, point[0], point[1])).Select(p => p.Map).FirstOrDefault(1000001);

    /// <summary>The fight with a world-map ship moves offshore: the captain is taken to the nearest port's offshore scene and a
    /// copy of the ship comes for him there; the ship leaves the map meanwhile.</summary>
    public bool Engage(SeaNpcState ship, ClientSession captain, bool byHand = false)
    {
        SeaNpcDefinition definition = ship.Definition;
        // he ordered the attack or was sailing after her by his own order when she closed in
        byHand |= captain.OceanPursuitShip == definition.Id;
        captain = captain.EscortCaptain ?? captain;
        if (ship.Dead || ship.Gone || ship.Engaged || !captain.OnOcean || captain.SeaSunk || !MaySee(captain, definition)) return false;
        string? place = captain.EnterSeaBattle();
        if (place == null) return false;
        if (definition.Bounty != null) definition.Bounty.Engaged = true;
        ship.Engaged = true;
        ship.Gone = true;
        ship.Target = null;
        foreach (ClientSession session in Sailors(definition))
            session.Send(ScenePackets.RemoveObject(definition.Id), $"({definition.Name} engages)");
        captain.SystemMessage($"The {definition.Name} engages you: {ClientSession.BattleMovedText(place)}.", SystemMessageKind.System);

        (float x, float z) = captain.Mover!.Now();
        double angle = StartBearing(captain);
        float sx = x + (float)Math.Sin(angle) * Combat.Encounters.SpawnDistance, sz = z + (float)Math.Cos(angle) * Combat.Encounters.SpawnDistance;
        (sx, sz) = Afloat(captain.Scene, sx, sz);
        SeaNpcDefinition copy = definition.Clone();
        copy.Id = NextTransientId();
        copy.Scene = captain.Scene;
        copy.Copy = captain.Copy;
        copy.X = sx;
        copy.Z = sz;
        copy.Heading = (int)(Math.Atan2(x - sx, z - sz) * 1800.0 / Math.PI + 3600) % 3600;
        copy.Ai = "Hunter";
        copy.Transient = true;
        copy.OriginId = definition.Id;
        copy.RespawnSeconds = 0;
        copy.Route = [];
        copy.AggroRadius = Combat.Encounters.EscapeDistance;
        copy.Speed = SeaContent.Pirate(Combat, 0, 0, "", Math.Max(1, definition.Rank), definition.Kind.Length > 0 ? definition.Kind : "Armed", 0, 0).Speed;
        copy.LeashRadius = 0;
        copy.WanderRadius = 0;
        // a pirate with a price on his head fights to the end; the others by their rank (a world-map ship itself never runs)
        copy.FleePercent = definition.Boss || definition.Bounty != null ? 0
            : IsTraffic(definition) ? definition.FleePercent : Combat.RankOf(definition.Rank).FleePercent;
        SeaNpcState fighter = Spawn(copy);
        fighter.Hull = Math.Max(1, ship.Hull);
        fighter.Sailors = Math.Max(1, ship.Sailors);
        fighter.Owner = captain;
        fighter.Target = captain;
        fighter.Mode = SeaNpcMode.Chase;
        fighter.AggroUntil = Now + Data.Rules.AggroSeconds * 1000L;
        fighter.NextShotAt = Now + 2500;
        if (byHand) captain.ChooseByHand(fighter);
        captain.SeaEvent(copy.Id, "Engaged", captain.Scene, place, definition.Level, definition.Name);
        captain.TellToBoard(copy);
        captain.MarkAttacked();
        Log.Info("Sea", $"{captain.Name} engages world-map ship {definition.Name} ({definition.Id}); fought offshore in {captain.Scene} as {copy.Id}");
        return true;
    }

    /// <summary>The battle copy of a world-map ship is gone: sunk -> the ship comes back after its respawn time; escaped ->
    /// after OceanReturnSeconds.</summary>
    private readonly HashSet<SeaNpcDefinition> _released = [];

    private void ReleaseOrigin(SeaNpcDefinition copy, bool sunk)
    {
        if (!_released.Add(copy)) return;
        if (!_ships.TryGetValue(copy.OriginId, out SeaNpcState? origin) || !origin.Engaged)
        {
            _released.Remove(copy);
            return;
        }
        if (IsTraffic(origin.Definition))
        {
            ReleaseTraffic(origin, copy, sunk);
            return;
        }
        SeaNpcDefinition definition = origin.Definition;
        int seconds = !sunk ? Combat.OceanReturnSeconds
            : definition.RespawnMaxSeconds > definition.RespawnSeconds ? Random.Next(definition.RespawnSeconds, definition.RespawnMaxSeconds + 1)
            : definition.RespawnSeconds;
        origin.Dead = sunk;
        Log.Debug("Sea", $"{definition.Name} back on the world map in {seconds} s ({(sunk ? "sunk" : "escaped")})");
        Later(Math.Max(1, seconds), () =>
        {
            _released.Remove(copy);
            origin.Engaged = false;
            ReturnToMap(origin);
        });
    }

    private void ReturnToMap(SeaNpcState ship)
    {
        if (!_ships.TryGetValue(ship.Definition.Id, out SeaNpcState? current) || current != ship) return;
        Restore(ship);
        ship.Path.Clear();
        foreach (ClientSession session in Sailors(ship.Definition)) session.SendSeaNpc(ship);
    }

    /// <summary>Patrol along a route of waypoints (world bosses between ports), back and forth, routed around land.</summary>
    private bool FollowRoute(SeaNpcState ship, float x, float z, long now)
    {
        List<float[]> route = ship.Definition.Route;
        if (route.Count < 2) return false;
        if (ship.Moving) return true;
        if (ship.Path.Count == 0)
        {
            float[] goal = route[ship.RouteIndex];
            if (Distance(x, z, goal[0], goal[1]) < 6f)
            {
                if (ship.RouteIndex + ship.RouteStep is < 0 || ship.RouteIndex + ship.RouteStep >= route.Count) ship.RouteStep = -ship.RouteStep;
                ship.RouteIndex += ship.RouteStep;
                goal = route[ship.RouteIndex];
            }
            NavGrid? grid = GridOf(ship.Definition.Scene);
            List<(float X, float Z)>? path = grid == null ? [(goal[0], goal[1])] : grid.FindPath(x, z, goal[0], goal[1], 400_000, 24);
            if (path is not { Count: > 0 })
            {
                // No way there: try the next waypoint later.
                ship.RouteIndex = (ship.RouteIndex + 1) % route.Count;
                ship.NextDecisionAt = now + 5000;
                return true;
            }
            foreach ((float X, float Z) point in path) ship.Path.Enqueue(point);
        }
        (float px, float pz) = ship.Path.Dequeue();
        MoveShip(ship, px, pz, SpeedOf(ship.Definition));
        return true;
    }
}
