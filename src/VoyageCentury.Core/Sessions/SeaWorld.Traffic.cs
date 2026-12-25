using OpenVCO.Formats.Navigation;
using VoyageCentury.Core.Data;
using VoyageCentury.Core.Logging;
using VoyageCentury.Core.Protocol.Packets;

namespace VoyageCentury.Core.Sessions;

/// <summary>
/// Ambient NPC sea traffic on the world maps (seacombat.json "Traffic", docs/sea-combat.md 4d). "By day large numbers of
/// trade ships, patrol ships and escort frigates leave the national ports for the neighbouring ports; at night large numbers of
/// smugglers leave the pirate bases for the neighbouring ports" (17173 zt2, Snail 2004 [high]); "smuggling is rampant at
/// night, trade busy by day, the sea patrols much less active at night" (zt2-1 [high]); "the smuggling ships will not come
/// out in the day time" (IGG ac=157 aid=101 [high]). Each ship sails its lane (A* on the world map's sea mask) and vanishes
/// at the far port; a class is topped up to its day or night count, preferring origins near the captains on the map.
/// Patrols, frigates and armed merchants go for captains with notoriety or negative amity with their nation; trade ships and
/// smugglers only fight when attacked. Touching one moves the fight offshore like every world-map ship (SeaWorld.Ocean);
/// the consequences are the captain's (ClientSession.SeaTraffic).
/// </summary>
public sealed partial class SeaWorld
{
    private const int FirstTrafficId = 942_000;
    private const int LastTrafficId = 945_999;
    public const string RoleTrade = "Trade", RoleConvoy = "Convoy", RolePatrol = "Patrol", RoleEscort = "Escort", RoleSmuggler = "Smuggler";

    private int _nextTrafficId = FirstTrafficId;
    private readonly Dictionary<int, TrafficVoyage> _voyages = [];
    private readonly Dictionary<(int Map, string Class), long> _lastLaunch = [];
    private readonly Dictionary<(int Map, int FromX, int FromZ, int ToX, int ToZ), List<(float X, float Z)>?> _lanes = [];
    private long _nextTrafficTick;

    private sealed class TrafficVoyage
    {
        public List<(float X, float Z)> Path { get; set; } = [];
        /// <summary>Where the current path starts (the launch point, or where an area ship picked its next point).</summary>
        public (float X, float Z) Start { get; set; }
        public int Next { get; set; }
        public SeaTrafficClass Class { get; init; } = new();
    }

    public SeaTrafficRules TrafficRules => Combat.Traffic;

    /// <summary>Tests and GM: the game hour the traffic reads (null = the game clock).</summary>
    public int? TrafficHourOverride { get; set; }

    public static bool IsTraffic(SeaNpcDefinition definition) => definition.Traffic.Length > 0;

    public bool TrafficEnabled => _context.Settings.SeaCombat.Ai && Combat.Traffic.Enabled && Combat.Traffic.Classes.Count > 0;

    public int TrafficHour => TrafficHourOverride ?? _context.World.Time.Hour;

    /// <summary>Night for the traffic: NightFromHour (18) to NightUntilHour (5).</summary>
    public bool TrafficNight
    {
        get
        {
            int hour = TrafficHour, from = Combat.Traffic.NightFromHour, until = Combat.Traffic.NightUntilHour;
            return from <= until ? hour >= from && hour < until : hour >= from || hour < until;
        }
    }

    /// <summary>Traffic ships afloat (or fighting offshore) on a world map.</summary>
    public List<SeaNpcState> TrafficOn(int map) => _ships.Values.Where(s => IsTraffic(s.Definition) && !s.Definition.Transient && s.Definition.Scene == map).ToList();

    /// <summary>The smuggler sails of the world-map spawns are the traffic's own smugglers now (night only, sailing their lane).</summary>
    public bool ReplacedByTraffic(WorldShipSpawn spawn)
        => TrafficEnabled && spawn.Kind == "Smuggling" && spawn.Group == "Battlefield"
           && Combat.Traffic.Classes.Any(c => c.Role == RoleSmuggler && c.CountDay + c.CountNight > 0);

    /// <summary>The enemy whose amity a kill raises (zt2-1): the pirates for a nation's ship (BBO EBookInfo, Tristan's Tortuga
    /// amity), the nation of the port a smuggler was bound for.</summary>
    public string TrafficEnemyOf(SeaNpcDefinition definition)
        => definition.TrafficRole == RoleSmuggler
            ? Combat.Traffic.Nations.TryGetValue(definition.Destination, out string? nation) ? nation : ""
            : Combat.Traffic.PirateForces.TryGetValue(definition.Nation, out string? force) ? force : Combat.Traffic.PirateNation;

    /// <summary>Hostile traffic (patrols, frigates, armed merchants) goes for captains with notoriety (0.70 Suspend.ini: "when
    /// Notoriety is greater than 0, you will be attacked by ... Fleets of Maritime Cities") or negative amity with its nation
    /// (zt2: "all national NPCs attack red names and players with negative amity").</summary>
    public static bool TrafficHostileTo(SeaNpcDefinition definition, ClientSession session)
        => definition.TrafficHostile && (session.Notoriety > 0 || session.NationAmity(definition.Nation) < 0);

    /// <summary>A command-weapon drawing of a captain's level (woniu captain tables: trade, navy and smuggler captains drop the
    /// drawing of their rank; client IDName_XDJ0010xx: sword 09-18, falchion 19-28, battle-axe 29-38, gun 39-48).</summary>
    public static string? CaptainDrawing(int level, Random random)
    {
        string[] drawings = CaptainDrawings(level);
        return drawings[random.Next(drawings.Length)];
    }

    /// <summary>The four drawings (sword, falchion, axe, gun) of a captain's level.</summary>
    public static string[] CaptainDrawings(int level)
        => new[] { 1008, 1018, 1028, 1038 }.Select(first => $"IDName_XDJ00{first + Math.Clamp(level, 1, 10)}").ToArray();

    private void TickTraffic(Dictionary<int, List<ClientSession>> byScene, long now)
    {
        if (!TrafficEnabled || now < _nextTrafficTick) return;
        _nextTrafficTick = now + Math.Max(1, Combat.Traffic.TickSeconds) * 1000L;
        bool night = TrafficNight;
        foreach ((int map, List<ClientSession> sailors) in byScene)
        {
            if (!IsOceanScene(map) || sailors.Count == 0) continue;
            if (!night) SweepTrafficAtDawn(map);
            TopUpTraffic(map, sailors, now);
        }
    }

    /// <summary>The smugglers do not come out by day: those still at sea at dawn (not in a fight) are gone. Returns how many.</summary>
    public int SweepTrafficAtDawn(int map)
    {
        if (TrafficNight) return 0;
        List<SeaNpcState> gone = TrafficOn(map).Where(s => s.Definition.TrafficRole == RoleSmuggler && !s.Engaged && s.Target == null).ToList();
        foreach (SeaNpcState ship in gone) RemoveTraffic(ship, "sails off with the dawn");
        return gone.Count;
    }

    /// <summary>Launches ships of every class short of its day/night count on a map (one per class per LaunchSeconds unless
    /// forced); returns how many were launched.</summary>
    public int TopUpTraffic(int map, IReadOnlyList<ClientSession> sailors, long now, bool force = false)
    {
        SeaTrafficRules rules = Combat.Traffic;
        bool night = TrafficNight;
        List<SeaNpcState> afloat = TrafficOn(map);
        var near = sailors.Where(s => s.Scene == map && s.Mover != null).Select(s => s.Mover!.Now()).ToList();
        int launched = 0;
        foreach (SeaTrafficClass type in rules.Classes)
        {
            int want = night ? type.CountNight : type.CountDay;
            int have = afloat.Count(s => s.Definition.Traffic == type.Key);
            while (have < want && afloat.Count + launched < Math.Max(0, rules.MaxPerMap))
            {
                if (!force && _lastLaunch.TryGetValue((map, type.Key), out long last) && now - last < Math.Max(1, rules.LaunchSeconds) * 1000L) break;
                _lastLaunch[(map, type.Key)] = now;
                if (LaunchTraffic(type, map, near) == null) break;
                launched++;
                have++;
                if (!force) break;
            }
        }
        return launched;
    }

    /// <summary>One ship of a class on a map: its lane, tier, nation and hold; null when the class has no lane there.</summary>
    public SeaNpcState? LaunchTraffic(SeaTrafficClass type, int map, IReadOnlyList<(float X, float Z)> near, string? from = null)
    {
        SeaTrafficRules rules = Combat.Traffic;
        List<MarketPort> ports = GameplayData.For(_context.Settings).Ports.Where(p => p.Map == map).ToList();
        if (ports.Count == 0 && type.Area.Length < 3) return null;
        float radius = rules.NearCaptainsRadius;
        bool Near(float x, float z) => near.Count == 0 || near.Any(p => Distance(p.X, p.Z, x, z) <= radius);
        T? Pick<T>(List<T> options, Func<T, (float X, float Z)> at) where T : class
        {
            if (options.Count == 0) return null;
            List<T> close = options.Where(o => Near(at(o).X, at(o).Z)).ToList();
            List<T> pool = close.Count > 0 ? close : options;
            return pool[Random.Next(pool.Count)];
        }

        (float X, float Z) start, end;
        string nation, destination = "", origin = "", prefix = "";
        List<string> cargo = [];
        SeaTrafficTier? tier;
        int rank;
        if (type.Role == RoleSmuggler)
        {
            SeaTrafficBase? home = Pick(type.Bases.Where(b => b.Map == map).ToList(), b => (b.X, b.Z));
            if (home == null) return null;
            List<MarketPort> next = ports.OrderBy(p => Distance(p.X, p.Z, home.X, home.Z)).Take(Math.Max(1, type.Neighbours)).ToList();
            MarketPort to = next[Random.Next(next.Count)];
            start = (home.X, home.Z);
            end = (to.X, to.Z);
            destination = to.Place;
            origin = home.Faction;
            nation = home.Faction;
            prefix = home.Prefix;
            rank = Random.Next(Math.Max(1, home.MinRank), Math.Max(home.MinRank, home.MaxRank) + 1);
            tier = null;
            // "carrying goods produced by the nearby cities" (zt2)
            cargo = next.SelectMany(p => p.Produces.Keys).Distinct().ToList();
        }
        else if (type.Area.Length >= 3)
        {
            // cruising near Tortuga ("Armed Merchant Ships that sail the seas in the vicinity of Tortuga City", BBO NewTask 378)
            float cx = type.Area[0], cz = type.Area[1], r = type.Area[2];
            if (map != MapOf(GameplayData.For(_context.Settings).Ports, [cx, cz])) return null;
            start = AreaPoint(map, cx, cz, r);
            end = AreaPoint(map, cx, cz, r);
            nation = type.AreaNation;
            tier = PickTier(type, "", nation);
            if (tier == null) return null;
            rank = tier.Rank;
        }
        else
        {
            (MarketPort From, MarketPort To)? lane;
            if (type.Lanes.Count > 0)
            {
                var lanes = type.Lanes.Where(l => l.Count >= 2)
                    .Select(l => (From: ports.FirstOrDefault(p => p.Place == l[0]), To: ports.FirstOrDefault(p => p.Place == l[1])))
                    .Where(l => l.From != null && l.To != null)
                    .SelectMany(l => new[] { (From: l.From!, To: l.To!), (From: l.To!, To: l.From!) })
                    .Where(l => from == null || l.From.Place == from)
                    .Select(l => new Tuple<MarketPort, MarketPort>(l.From, l.To)).ToList();
                // a convoy is "of" the nation of its home end (the capital, not the trade centre)
                Tuple<MarketPort, MarketPort>? chosen = Pick(lanes, l => (l.Item1.X, l.Item1.Z));
                lane = chosen == null ? null : (chosen.Item1, chosen.Item2);
            }
            else
            {
                List<MarketPort> origins = ports.Where(p => rules.Nations.ContainsKey(p.Place) && (type.Ports.Count == 0 || type.Ports.Contains(p.Place))
                    && (from == null || p.Place == from)).ToList();
                MarketPort? start0 = Pick(origins, p => (p.X, p.Z));
                if (start0 == null) return null;
                List<MarketPort> next = ports.Where(p => p != start0).OrderBy(p => Distance(p.X, p.Z, start0.X, start0.Z)).Take(Math.Max(1, type.Neighbours)).ToList();
                lane = next.Count == 0 ? null : (start0, next[Random.Next(next.Count)]);
            }
            if (lane is not { } chosenLane) return null;
            MarketPort home = rules.Nations.ContainsKey(chosenLane.From.Place) || !rules.Nations.ContainsKey(chosenLane.To.Place) ? chosenLane.From : chosenLane.To;
            nation = rules.Nations.TryGetValue(home.Place, out string? n) ? n : "";
            if (nation.Length == 0) return null;
            start = (chosenLane.From.X, chosenLane.From.Z);
            end = (chosenLane.To.X, chosenLane.To.Z);
            origin = chosenLane.From.Place;
            destination = chosenLane.To.Place;
            tier = PickTier(type, chosenLane.From.Place, nation);
            if (tier == null) return null;
            rank = tier.Rank;
            if (type.Cargo) cargo = chosenLane.From.Produces.Keys.ToList();
        }

        (float sx, float sz) = Afloat(map, start.X, start.Z);
        (float ex, float ez) = Afloat(map, end.X, end.Z);
        List<(float X, float Z)>? path = LanePath(map, sx, sz, ex, ez);
        if (path == null || path.Count == 0) return null;
        int id = NextTrafficId();
        if (id == 0) return null;

        SeaNpcDefinition ship = TrafficShip(type, tier, rank, prefix, nation, cargo, destination, map, sx, sz, id);
        if (path.Count > 0)
        {
            (float fx, float fz) = path[0];
            ship.Heading = (int)(Math.Atan2(fx - sx, fz - sz) * 1800.0 / Math.PI + 3600) % 3600;
        }
        SeaNpcState state = Spawn(ship);
        _voyages[id] = new TrafficVoyage { Path = path, Start = (sx, sz), Class = type };
        Log.Debug("Sea", $"traffic: {ship.Name} of {nation} sails from {(origin.Length > 0 ? origin : "the open sea")} for {(destination.Length > 0 ? destination : "the open sea")} ({path.Count} legs) on {map}");
        return state;
    }

    /// <summary>The ship of a traffic class and tier (or a smuggler of a rank) as it puts to sea at (sx, sz): its name, stats,
    /// looks, nation and hold (LaunchTraffic, and the handbook's roster SeaWorld.Roster).</summary>
    private SeaNpcDefinition TrafficShip(SeaTrafficClass type, SeaTrafficTier? tier, int rank, string prefix, string nation, List<string> cargo,
        string destination, int map, float sx, float sz, int id)
    {
        string name = tier?.Name ?? "";
        if (tier != null && tier.NameKey.Length > 0 && _context.Data.NameOf(tier.NameKey) is { Length: > 0 } client && client != tier.NameKey) name = client.Trim();
        if (type.Role == RoleSmuggler) name = $"{prefix} {Combat.RankOf(rank).Name} Smuggling Ship";
        if (name.Length == 0) name = type.Key;
        name = string.Join(' ', name.Split(' ', StringSplitOptions.RemoveEmptyEntries));
        // A tier's rank is its captain's level (woniu: trading chief mates Lv 3-5, patrol captains Lv 6 / 10, the frigate
        // captain Lv 10), not a rung of the pirate ladder (rank 3 = Golden Eye, sea battle 25): the ship takes the stats of the
        // highest pirate rung at or below that level, scaled down to the level below the first rung [server]. Smugglers keep
        // their rung (Peg Leg .. Hades are pirate ranks).
        int statRank = rank;
        float scale = 1f;
        if (tier != null)
        {
            statRank = 1;
            while (statRank < Combat.Ranks.Count && Combat.RankOf(statRank + 1).Level <= rank) statRank++;
            scale = Math.Clamp(rank / (float)Math.Max(1, Combat.RankOf(statRank).Level), 0.4f, 1f);
        }
        SeaNpcDefinition ship = SeaContent.Pirate(Combat, id, map, "", statRank, type.Kind, sx, sz, name);
        if (tier != null)
        {
            ship.Level = rank;
            ship.Hull = Math.Max(10, (int)(ship.Hull * scale));
            ship.Sail = Math.Max(10, (int)(ship.Sail * scale));
            ship.Sailors = Math.Max(5, (int)(ship.Sailors * scale));
            ship.Cannons = Math.Max(1, (int)(ship.Cannons * scale));
            ship.Gold = Math.Max(1, (int)(ship.Gold * scale));
        }
        if (tier is { Model: > 0 }) ship.Model = tier.Model;
        ship.SailCloth = type.SailCloth > 0 ? type.SailCloth
            : type.Role == RoleSmuggler ? SeaNpcDefinition.PirateBlackSailCloth : SeaNpcDefinition.PearlWhiteSailCloth;
        ship.Traffic = type.Key;
        ship.TrafficRole = type.Role;
        ship.Nation = nation;
        Dress(ship, type.Role == RoleSmuggler ? SeaShipLooks.Pirate : type.Role, prefix, map, sx, sz, name: tier?.Name ?? "");
        ship.Importance = Math.Max(1, tier?.Importance ?? rank);
        ship.Reputation = ship.Importance;   // zt2-1: a kill adds reputation equal to the importance
        ship.CityFleet = type.CityFleet;
        ship.TrafficHostile = type.Hostile;
        ship.Ai = type.Hostile ? "Hunter" : "Patrol";
        ship.AggroRadius = type.ChaseRadius > 0 ? type.ChaseRadius : Combat.OceanAggroRadius;
        ship.WanderRadius = Combat.OceanWanderRadius;
        ship.LeashRadius = 100_000f;
        // a smuggler keeps his pirate rank's rule (rank 1 stands); the nations' ships run as ever
        if (type.Role != RoleSmuggler) ship.FleePercent = -1;
        ship.Rams = type.Kind == "Armed";
        ship.Boards = false;
        ship.CarriesCargo = false;
        ship.CargoGoods = cargo;
        ship.CargoAmount = type.Cargo || type.Role == RoleSmuggler ? Math.Max(1, rank * Math.Max(1, type.CargoPerRank)) : 0;
        ship.Destination = destination;
        ship.RespawnSeconds = 0;
        ship.Speed *= Math.Max(10, type.SpeedPercent) / 100f;
        return ship;
    }

    private SeaTrafficTier? PickTier(SeaTrafficClass type, string port, string nation)
    {
        var tiers = type.Tiers.Where(t => (t.Ports.Count == 0 || t.Ports.Contains(port)) && (t.Nations.Count == 0 || t.Nations.Contains(nation))).ToList();
        int total = tiers.Sum(t => Math.Max(0, t.Weight));
        if (total <= 0) return null;
        int roll = Random.Next(total);
        foreach (SeaTrafficTier tier in tiers)
        {
            roll -= Math.Max(0, tier.Weight);
            if (roll < 0) return tier;
        }
        return tiers[^1];
    }

    private (float X, float Z) AreaPoint(int map, float cx, float cz, float radius)
    {
        NavGrid? grid = GridOf(map);
        for (int attempt = 0; attempt < 30; attempt++)
        {
            double angle = Random.NextDouble() * Math.PI * 2;
            float reach = radius * MathF.Sqrt((float)Random.NextDouble());
            float x = cx + (float)Math.Sin(angle) * reach, z = cz + (float)Math.Cos(angle) * reach;
            if (grid == null || (grid.IsWalkable(x, z) && (!grid.IsWaterLevel || ClientSession.InMainWater(grid, x, z)))) return (x, z);
        }
        return Afloat(map, cx, cz);
    }

    /// <summary>The waypoints from one water point to another on the world map's sea mask (A*, cached per lane).</summary>
    private List<(float X, float Z)>? LanePath(int map, float sx, float sz, float ex, float ez)
    {
        var key = (map, (int)sx, (int)sz, (int)ex, (int)ez);
        if (_lanes.TryGetValue(key, out List<(float X, float Z)>? known)) return known;
        NavGrid? grid = GridOf(map);
        List<(float X, float Z)>? path = grid == null ? [(ex, ez)]
            : grid.LineOfSightClear(sx, sz, ex, ez) ? [(ex, ez)]
            : grid.FindPath(sx, sz, ex, ez, 1_500_000, 24);
        _lanes[key] = path;
        return path;
    }

    private int NextTrafficId()
    {
        for (int i = 0; i <= LastTrafficId - FirstTrafficId; i++)
        {
            int id = _nextTrafficId++;
            if (_nextTrafficId > LastTrafficId) _nextTrafficId = FirstTrafficId;
            if (!_ships.ContainsKey(id)) return id;
        }
        return 0;
    }

    /// <summary>Sails a traffic ship on along its lane; at the far end it is gone (a cruiser near Tortuga takes a new course).</summary>
    private void TrafficSail(SeaNpcState ship, long now)
    {
        if (!_voyages.TryGetValue(ship.Definition.Id, out TrafficVoyage? voyage))
        {
            RemoveTraffic(ship, "lost its lane");
            return;
        }
        if (ship.Moving || now < ship.NextDecisionAt) return;
        if (voyage.Next >= voyage.Path.Count)
        {
            if (voyage.Class.Area.Length >= 3)
            {
                (float x, float z) = ship.Position;
                (float tx, float tz) = AreaPoint(ship.Definition.Scene, voyage.Class.Area[0], voyage.Class.Area[1], voyage.Class.Area[2]);
                voyage.Path = LanePath(ship.Definition.Scene, x, z, tx, tz) ?? [];
                voyage.Start = (x, z);
                voyage.Next = 0;
                ship.NextDecisionAt = now + Random.Next(3000, 10000);
                return;
            }
            RemoveTraffic(ship, $"reaches {(ship.Definition.Destination.Length > 0 ? ship.Definition.Destination : "port")}");
            return;
        }
        (float px, float pz) = voyage.Path[voyage.Next++];
        MoveShip(ship, px, pz, SpeedOf(ship.Definition));
    }

    /// <summary>A traffic ship leaves the map for good (arrived, dawn, sunk offshore).</summary>
    private void RemoveTraffic(SeaNpcState ship, string why)
    {
        SeaNpcDefinition definition = ship.Definition;
        if (!_ships.TryGetValue(definition.Id, out SeaNpcState? current) || current != ship) return;
        _ships.Remove(definition.Id);
        _voyages.Remove(definition.Id);
        ship.Gone = true;
        ship.ChordSerial++;
        foreach (ClientSession session in Sailors(definition))
            session.Send(ScenePackets.RemoveObject(definition.Id), $"({definition.Name} {why})");
        Log.Debug("Sea", $"traffic: {definition.Name} {why}");
    }

    /// <summary>The battle copy of a traffic ship is gone: sunk -> the ship is gone for good (the flow sends others);
    /// escaped -> after OceanReturnSeconds it sails on from where it was.</summary>
    private void ReleaseTraffic(SeaNpcState origin, SeaNpcDefinition copy, bool sunk)
    {
        if (sunk)
        {
            _released.Remove(copy);
            RemoveTraffic(origin, "was sunk");
            return;
        }
        Later(Math.Max(1, Combat.OceanReturnSeconds), () =>
        {
            _released.Remove(copy);
            if (!_ships.TryGetValue(origin.Definition.Id, out SeaNpcState? current) || current != origin) return;
            origin.Engaged = false;
            (origin.HomeX, origin.HomeZ) = origin.Position;
            if (_voyages.TryGetValue(origin.Definition.Id, out TrafficVoyage? voyage)) voyage.Next = Math.Max(0, voyage.Next - 1);
            ReturnToMap(origin);
        });
    }

    /// <summary>Tests: a traffic ship's current lane, its start first (empty when it has none).</summary>
    public List<(float X, float Z)> TrafficLane(int id) => _voyages.TryGetValue(id, out TrafficVoyage? voyage) ? [voyage.Start, .. voyage.Path] : [];

    /// <summary>GM / QA "/traffic": the traffic of this world map, or launch [class] [port] now.</summary>
    public string TrafficReport(int map)
    {
        List<SeaNpcState> ships = TrafficOn(map);
        string clock = $"game hour {TrafficHour} ({(TrafficNight ? "night" : "day")})";
        if (ships.Count == 0) return $"No traffic on this map ({clock}).";
        return $"{ships.Count} traffic ships, {clock}: " + string.Join("; ", ships.GroupBy(s => s.Definition.Traffic)
            .Select(g => $"{g.Key} {g.Count()}"));
    }
}
