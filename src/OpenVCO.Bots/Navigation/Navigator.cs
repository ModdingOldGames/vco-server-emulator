using System;
using System.Collections.Generic;
using System.Linq;
using OpenVCO.Bots.Knowledge;
using OpenVCO.Bots.Perception;
using OpenVCO.Client;
using OpenVCO.Client.World;
using OpenVCO.Formats.Navigation;
using OpenVCO.Protocol;

namespace OpenVCO.Bots.Navigation
{
    public enum NavStatus
    {
        Idle,
        Moving,
        Arrived,
        Failed,
    }

    /// <summary>
    /// Movement for one bot. In a scene it follows A* waypoints over the scene's <see cref="NavGrid"/> (straight lines at sea
    /// or without client data), re-issuing moves that the server dropped and re-planning when stuck. Across scenes it walks
    /// the <see cref="WorldAtlas"/> route: walk-in exits, asking a docker to sail off, sailing into sea links and coming
    /// ashore. Call <see cref="Update"/> every tick while a goal is active.
    /// </summary>
    public sealed class Navigator
    {
        private const float WaypointReach = 0.8f;
        /// <summary>Notoriety at which a captain is a pirate (server PvpRules.PirateAtNotoriety): Tortue lets him in.</summary>
        public const int MarkedPirateNotoriety = 3;
        private const double StuckSeconds = 2.5;

        private readonly GameClient _client;
        private readonly BotPerception _see;
        private readonly string? _clientPath;
        private readonly Action<string> _log;

        private List<(float X, float Z)> _path = new List<(float, float)>();
        private float _askX, _askZ;
        private int _waypoint;
        private float _goalX, _goalZ, _arrive;
        private bool _hasGoal;
        private double _lastProgressAt;
        private float _lastDistance = float.MaxValue;
        private int _retries;
        private double _issuedAt;
        private int _reissues;
        // the whole way was handed over at once: the ship is under way to its last point
        private bool _wholeWay;
        // the point last ordered: the waypoint, or a point beside a storm that lies in between
        private float _aimX, _aimZ;
        private double _stormLookAt;
        /// <summary>Distance kept from a storm's centre on the world map (it takes ships within 4.5).</summary>
        private const float StormClearance = 9f;
        private const float StormLookAhead = 22f;
        // the point beside a storm the ship is sent to on her way to a port mark
        private (float X, float Z)? _roundStorm;

        // cross-scene travel
        private int _travelScene;
        private float? _travelX, _travelZ;
        private bool _travelling;
        private int _travelSceneAtPlan;
        private AtlasLink? _link;
        private double _linkStartedAt;
        private LegClock? _coastClock;
        private int _linkStage;
        private int _sailNpc;

        public Navigator(GameClient client, BotPerception perception, string? clientPath, Action<string> log)
        {
            _client = client;
            _see = perception;
            _clientPath = clientPath;
            _log = log;
        }

        public NavStatus Status { get; private set; } = NavStatus.Idle;
        public NavStatus TravelStatus { get; private set; } = NavStatus.Idle;
        public string LastFailure { get; private set; } = "";
        public int MovesIssued { get; private set; }
        public int PathsPlanned { get; private set; }
        public int GridPaths { get; private set; }
        public int LinksTaken { get; private set; }
        public int SailOffs { get; private set; }

        /// <summary>Journeys that ended ashore because the ship could not put to sea (a wreck, a refusal, no Docker), all told. The brain
        /// and the player's trade route compare it with an earlier reading, so that nobody asks the Docker for ever.</summary>
        public int SailRefusals { get; private set; }
        public int Landings { get; private set; }

        /// <summary>The goal of the current in-scene move, if any.</summary>
        public (float X, float Z)? Goal => _hasGoal ? (_goalX, _goalZ) : ((float, float)?)null;
        public bool Travelling => _travelling;

        /// <summary>The grid moves are planned on: the sea mask at sea (the same grid the server validates ship moves
        /// against, see <see cref="SceneNavigation"/>), the scene's walk grid on land.</summary>
        public NavGrid? Grid
        {
            get
            {
                if (_see.AtSea) return SceneNavigation.ForMovement(_clientPath, _see.SceneId, atSea: true);
                NavGrid? grid = NavGridCache.Get(_clientPath, _see.SceneId);
                return grid != null && grid.IsWaterLevel ? null : grid;
            }
        }

        // ---- in-scene -----------------------------------------------------------------------------------------------------

        /// <summary>Starts walking (or sailing) to a point of the current scene.</summary>
        public void GoTo(float x, float z, float arriveRadius = 1f)
        {
            if (_hasGoal && Status == NavStatus.Moving && Math.Abs(_askX - x) < 0.5f && Math.Abs(_askZ - z) < 0.5f) return;
            _goalX = _askX = x;
            _goalZ = _askZ = z;
            _arrive = Math.Max(0.3f, arriveRadius);
            _hasGoal = true;
            _retries = 0;
            Plan(useGrid: true);
        }

        /// <summary>Picks the current goal up again after something else steered (a sea fight): re-plans from here.</summary>
        public void Resume()
        {
            if (!_hasGoal) return;
            _retries = 0;
            Plan(useGrid: true);
        }

        /// <summary>While set, <see cref="Stop"/> gives up the goal without stopping the ship: the player has taken the helm of a
        /// ship under way and she keeps her way.</summary>
        public static bool KeepWay { get; set; }

        public void Stop()
        {
            // at sea the server sails a chain of short chords: between two of them the ship may look at rest for a moment,
            // so a stop is always sent there
            if (!KeepWay && (_see.IsMoving || !_see.OnLand)) _client.Stop();
            _hasGoal = false;
            _travelling = false;
            Status = NavStatus.Idle;
            TravelStatus = NavStatus.Idle;
        }

        /// <summary>The way of a captain with a pink or red name: round the guarded towns and suburb gates, but out of a city he stands in
        /// through its own dock.</summary>
        public static List<RouteStep>? MarkedRoute(WorldAtlas atlas, int from, int to, bool pirate)
            => atlas.Route(from, to, true, s => atlas.GuardedGate(s) || WorldAtlas.GuardedTown(s, pirate)
                && !(WorldAtlas.GuardedTown(from, pirate) && WorldAtlas.PortOf(s) == WorldAtlas.PortOf(from)));

        private void Plan(bool useGrid)
        {
            PathsPlanned++;
            (float x, float z) = _see.Position;
            NavGrid? grid = useGrid ? Grid : null;
            List<(float X, float Z)>? path = null;
            if (grid != null)
            {
                path = grid.FindPath(x, z, _goalX, _goalZ);
                if (path != null)
                {
                    GridPaths++;
                    // The grid snaps a blocked goal to the nearest open cell. Where the server bounds movement by the same
                    // grid (walk patches, the sea mask) that is where the bot will stop, so it becomes the goal (a port
                    // mark on the coast is reached at the water's edge); elsewhere finish on the real goal.
                    if (path.Count > 0)
                    {
                        (float lx, float lz) = path[path.Count - 1];
                        bool bounded = grid.Source.StartsWith("walk_patch", StringComparison.Ordinal);
                        if (bounded && !grid.IsWalkable(_goalX, _goalZ))
                        {
                            _goalX = lx;
                            _goalZ = lz;
                        }
                        else if (Distance(lx, lz, _goalX, _goalZ) < 3f) path[path.Count - 1] = (_goalX, _goalZ);
                        else path.Add((_goalX, _goalZ));
                    }
                }
            }
            // On a bounded walk grid (the server checks moves against the same grid) a goal no path reaches is not
            // reachable at all: fail at once instead of sending moves the server refuses ("You cannot get there from here").
            if (path == null && grid != null && grid.Source.StartsWith("walk_patch", StringComparison.Ordinal) && grid.IsWalkable(x, z)
                && grid.NearestWalkable(_goalX, _goalZ, 16) == null)
            {
                _hasGoal = false;
                Status = NavStatus.Failed;
                LastFailure = $"({_goalX:F1}, {_goalZ:F1}) is not on open ground of this scene";
                return;
            }
            _path = path ?? new List<(float, float)> { (_goalX, _goalZ) };
            ClearOfForeignExits(_path, grid);
            _waypoint = 0;
            Status = NavStatus.Moving;
            _lastProgressAt = _see.Now;
            _lastDistance = float.MaxValue;
            Issue();
        }

        /// <summary>
        /// Intermediate waypoints inside the reach of a walk-in exit that is not the one being taken are moved just outside
        /// it: the server takes a sea exit a ship is bound for or stopped in, so a corner of the path near another port mark
        /// (the high-seas route from Athens to Istanbul turns by the Thassos mark) sailed the ship into that island and back.
        /// The last point (the goal) stays.
        /// </summary>
        private void ClearOfForeignExits(List<(float X, float Z)> path, NavGrid? grid)
        {
            if (path.Count < 2) return;
            var foreign = new List<(AtlasLink Link, float Clear)>();
            foreach (AtlasLink link in _see.Atlas.LinksFrom(_see.SceneId))
                if (!link.Sail && link.Radius > 0f && link != _link) foreign.Add((link, ExitReach(link, grid) + 3f));
            if (foreign.Count == 0) return;
            bool Clear(float x, float z) => foreign.All(f => Distance(x, z, f.Link.X, f.Link.Z) >= f.Clear);
            for (int i = 0; i < path.Count - 1; i++)
            {
                (float px, float pz) = path[i];
                if (Clear(px, pz)) continue;
                // the nearest open point clear of every foreign exit (marks lie close together: Lemnos and Thassos)
                bool found = false;
                for (float r = 3f; r <= 45f && !found; r += 3f)
                    for (int k = 0; k < 16 && !found; k++)
                    {
                        double angle = k * Math.PI / 8;
                        float nx = px + (float)Math.Cos(angle) * r, nz = pz + (float)Math.Sin(angle) * r;
                        if (!Clear(nx, nz) || (grid != null && !grid.IsWalkable(nx, nz))) continue;
                        path[i] = (nx, nz);
                        found = true;
                    }
            }
        }

        /// <summary>How far from its centre the server takes a walk-in exit: the radius, at sea widened for marks on land to the
        /// nearest water + one cell + 12 (the server's LinkReach / SeaExitReach), so an ocean port mark on a coast catches a
        /// ship bound for a point up to ~25 units off it.</summary>
        private float ExitReach(AtlasLink link, NavGrid? grid)
        {
            if (!_see.AtSea || grid == null || grid.IsWalkable(link.X, link.Z)) return link.Radius;
            if (!(grid.NearestWalkable(link.X, link.Z, 16) is { } open)) return link.Radius;
            float gap = Distance(open.X, open.Z, link.X, link.Z) + grid.CellSize;
            return Math.Max(link.Radius, gap + 12f);
        }

        /// <summary>The current waypoint, or a point beside the nearest storm that lies on the way to it.</summary>
        private (float X, float Z) AimRoundStorms()
        {
            (float wx, float wz) = _path[_waypoint];
            if (!PortDirectory.IsHighSeas(_see.SceneId)) return (wx, wz);
            (float x, float z) = _see.Position;
            List<(float X, float Z)> storms = StormsNear();
            if (storms.Count == 0) return (wx, wz);
            // a corner of the route inside a storm is cut
            while (_waypoint < _path.Count - 1 && storms.Any(s => Distance(wx, wz, s.X, s.Z) < StormClearance)) (wx, wz) = _path[++_waypoint];
            return RoundStorm(storms, wx, wz, 0f) ?? (wx, wz);
        }

        private List<(float X, float Z)> StormsNear()
        {
            (float x, float z) = _see.Position;
            return _see.Storms.Select(s => s.PositionAt(GameClient.Now)).Where(s => Distance(x, z, s.X, s.Z) < 45f)
                .Select(s => (X: (float)s.X, Z: (float)s.Z)).OrderBy(s => Distance(x, z, s.X, s.Z)).ToList();
        }

        /// <summary>A point beside the first storm on the way to a point (looking at least so far ahead); null when the way is clear.</summary>
        private (float X, float Z)? RoundStorm(List<(float X, float Z)> storms, float toX, float toZ, float lookAhead)
        {
            (float x, float z) = _see.Position;
            float dx = toX - x, dz = toZ - z, length = (float)Math.Sqrt(dx * dx + dz * dz);
            if (length < 0.5f) return null;
            dx /= length;
            dz /= length;
            NavGrid? grid = Grid;
            foreach ((float sx, float sz) in storms)
            {
                float ahead = (sx - x) * dx + (sz - z) * dz, across = (sx - x) * dz - (sz - z) * dx;
                if (ahead < -1f || ahead > Math.Max(length + StormClearance, lookAhead) || Math.Abs(across) >= StormClearance) continue;
                // pass on the side the course already lies on; the other one when land is in the way
                float side = across > 0f ? -1f : 1f;
                foreach (float way in new[] { side, -side })
                {
                    float px = sx + dz * way * (StormClearance + 4f), pz = sz - dx * way * (StormClearance + 4f);
                    if (grid == null || grid.IsWalkable(px, pz) && grid.LineOfSight(x, z, px, pz)) return (px, pz);
                }
            }
            return null;
        }

        /// <summary>On the chart the server steers the ship to the port mark, straight through storms: with one ahead she is sent
        /// to a point beside it, and to the mark again from there.</summary>
        private void SailToMark(AtlasLink link, double now)
        {
            bool resume = _linkStage == 0 || now - _issuedAt > 6 && !_see.IsMoving;
            if (_roundStorm is { } beside && (_see.DistanceTo(beside.X, beside.Z) <= 3f || now - _issuedAt > 2 && !_see.IsMoving)) resume = true;
            if (!resume && now >= _stormLookAt)
            {
                _stormLookAt = now + 1.0;
                Entity self = _see.Self;
                if (_see.IsMoving && RoundStorm(StormsNear(), self.DestX, self.DestZ, StormLookAhead) is { } round
                    && (_roundStorm is not { } before || Distance(round.X, round.Z, before.X, before.Z) > 2.5f))
                {
                    _roundStorm = round;
                    _client.MoveTo(round.X, round.Z);
                    _issuedAt = now;
                    MovesIssued++;
                }
            }
            if (!resume) return;
            _roundStorm = null;
            _client.Interact(link.Id);
            _issuedAt = now;
            _linkStage = 1;
        }

        private void Issue()
        {
            if (_waypoint >= _path.Count) return;
            _wholeWay = false;
            int left = _path.Count - _waypoint;
            if (left > 1 && left <= 31 && _see.AtSea && !PortDirectory.IsHighSeas(_see.SceneId))
            {
                // off a coast the whole way at once: sent from corner to corner she came to rest at each, and brought her bow round
                // for the next at a crawl; off Genoa, where eight corners lie close together, that took her more than four minutes
                _client.FollowPath(_path.GetRange(_waypoint, left));
                _waypoint = _path.Count - 1;
                (_aimX, _aimZ) = _path[_waypoint];
                _wholeWay = true;
            }
            else
            {
                (_aimX, _aimZ) = AimRoundStorms();
                _client.MoveTo(_aimX, _aimZ);
            }
            _issuedAt = _see.Now;
            _reissues = 0;
            MovesIssued++;
        }

        /// <summary>Advances the current goal. Returns the status (Arrived once, then Idle on the next call without a goal).</summary>
        public NavStatus Update()
        {
            if (_travelling) UpdateTravel();
            return UpdateMove();
        }

        private NavStatus UpdateMove()
        {
            if (!_hasGoal) return Status;
            double now = _see.Now;
            (float x, float z) = _see.Position;
            if (Distance(x, z, _goalX, _goalZ) <= _arrive && (!_see.IsMoving || Distance(x, z, _goalX, _goalZ) <= _arrive * 0.5f))
            {
                _hasGoal = false;
                Status = NavStatus.Arrived;
                return Status;
            }
            if (_waypoint < _path.Count)
            {
                (float wx, float wz) = _path[_waypoint];
                if (now >= _stormLookAt && PortDirectory.IsHighSeas(_see.SceneId))
                {
                    _stormLookAt = now + 1.0;
                    (float ax, float az) = AimRoundStorms();
                    if (Distance(ax, az, _aimX, _aimZ) > 2.5f)
                    {
                        _lastProgressAt = now;
                        _lastDistance = float.MaxValue;
                        Issue();
                        return Status;
                    }
                }
                float left = Distance(x, z, wx, wz);
                if (left <= WaypointReach && _waypoint < _path.Count - 1)
                {
                    _waypoint++;
                    Issue();
                    return Status;
                }
                // The server echoes every move as our own placement; if the destination differs, the move was dropped.
                // A dropped final leg near the goal is as close as the ground lets us come (the NPC stands on a blocked
                // cell, a stall, a wall): arrive instead of asking again (each refusal printed "You cannot get there from
                // here"). Other dropped moves are asked again at most twice, then the stuck logic re-plans.
                Entity self = _see.Self;
                bool dropped = Math.Abs(self.DestX - _aimX) > 0.3f || Math.Abs(self.DestZ - _aimZ) > 0.3f;
                if (dropped && now - _issuedAt > 1.0 && !_see.IsMoving && _waypoint >= _path.Count - 1
                    && Distance(x, z, _goalX, _goalZ) <= Math.Max(_arrive * 2f, 4f))
                {
                    _hasGoal = false;
                    Status = NavStatus.Arrived;
                    return Status;
                }
                if (dropped && !_wholeWay && now - _issuedAt > 1.0 + _reissues && _reissues < 2)
                {
                    int again = _reissues + 1;
                    Issue();
                    _reissues = again;
                }
                // on the whole way the last point may lie farther off for a while (round a cape): under way is progress
                if (_wholeWay && _see.IsMoving) _lastProgressAt = now;
                if (left < _lastDistance - 0.2f)
                {
                    _lastDistance = left;
                    _lastProgressAt = now;
                }
                else if (now - _lastProgressAt > StuckSeconds && !_see.IsMoving)
                {
                    _retries++;
                    if (_retries > 4)
                    {
                        _hasGoal = false;
                        Status = NavStatus.Failed;
                        LastFailure = $"stuck at ({x:F1}, {z:F1}) going to ({_goalX:F1}, {_goalZ:F1})";
                        return Status;
                    }
                    // broken off on the whole way (stopped, or steered elsewhere by hand): round the land again from here first
                    Plan(useGrid: _retries % 2 == 0 || _wholeWay && _retries == 1);
                }
            }
            return Status;
        }

        // ---- across scenes ------------------------------------------------------------------------------------------------

        /// <summary>
        /// Travels to a scene (and optionally a point in it) over the atlas route. Watch <see cref="TravelStatus"/>: Moving
        /// until Arrived or Failed. Calling again with the same target keeps the journey going.
        /// </summary>
        public void TravelTo(int scene, float? x = null, float? z = null)
        {
            if (_travelling && _travelScene == scene && _travelX == x && _travelZ == z) return;
            _travelScene = scene;
            _travelX = x;
            _travelZ = z;
            _travelling = true;
            _travelSceneAtPlan = -1;
            TravelStatus = NavStatus.Moving;
            _link = null;
            _finalLeg = false;
        }

        /// <summary>
        /// A travel goal inside a walk-in exit of its own scene is moved just outside it: the server takes every exit a ship
        /// stops in, so a goal there bounced the bot back through the link it came by (soak: the trader went "Birthplace
        /// sea" / "Back: Birthplace sea" every 2 s for 15 minutes). A ship needs way to stop, a walker does not: on land only
        /// a goal within the exit itself is moved. The wide berth of the sea took people, crosses and boards beside a gate out
        /// of reach (the First Plate in the Genoa cave: the walk ended 6 m from a cross that is dug from 3 m).
        /// </summary>
        public static (float X, float Z) OutsideExits(WorldAtlas atlas, int scene, float x, float z)
        {
            bool sea = WorldAtlas.IsSeaKind(atlas.KindOf(scene));
            foreach (AtlasLink link in atlas.LinksFrom(scene))
            {
                if (link.Sail || link.Radius <= 0f) continue;
                float dx = x - link.X, dz = z - link.Z;
                float distance = (float)Math.Sqrt(dx * dx + dz * dz);
                float clear = sea ? link.Radius * 1.5f + 6f : link.Radius + 0.3f;
                if (distance >= clear) continue;
                if (distance < 0.05f) { dx = 1f; dz = 0f; distance = 1f; }
                x = link.X + dx / distance * clear;
                z = link.Z + dz / distance * clear;
            }
            return (x, z);
        }

        /// <summary>
        /// Where to stand for somebody no way leads to: the nearest spot within <paramref name="most"/> of him that the walker
        /// reaches. A tavern keeper stands in a pocket of open floor behind the bar, closed on every side; one talks to him
        /// across it. The goal itself when a way leads there or nothing better is found.
        /// </summary>
        public static (float X, float Z) Beside(NavGrid grid, float fromX, float fromZ, float x, float z, float most = 5f)
        {
            if (grid.FindPath(fromX, fromZ, x, z) != null) return (x, z);
            int tries = 0;
            for (float r = 0.8f; r <= most; r += 0.4f)
                for (int k = 0; k < 16; k++)
                {
                    double angle = k * Math.PI / 8;
                    float px = x + (float)Math.Cos(angle) * r, pz = z + (float)Math.Sin(angle) * r;
                    // a spot in the same closed pocket is no better, and quickly told
                    if (!grid.IsWalkable(px, pz) || grid.FindPath(x, z, px, pz, 2000) != null) continue;
                    if (grid.FindPath(fromX, fromZ, px, pz) != null) return (px, pz);
                    if (++tries >= 8) return (x, z);
                }
            return (x, z);
        }

        private void FailSailing(string why)
        {
            SailRefusals++;
            FailTravel(why);
        }

        private void FailTravel(string why)
        {
            _travelling = false;
            TravelStatus = NavStatus.Failed;
            LastFailure = why;
            _log("travel failed: " + why);
        }

        private void UpdateTravel()
        {
            int scene = _see.SceneId;
            if (scene == 0) return;
            double now = _see.Now;
            if (scene == PortDirectory.StormScene && _travelScene != scene)
            {
                // the server takes the ship back to her place on the chart; the journey is planned anew from there
                _hasGoal = false;
                _link = null;
                _finalLeg = false;
                _travelSceneAtPlan = -1;
                return;
            }
            if (scene == _travelScene)
            {
                if (_travelX == null || _travelZ == null)
                {
                    _travelling = false;
                    TravelStatus = NavStatus.Arrived;
                    return;
                }
                if (!_finalLeg)
                {
                    _link = null;
                    _finalLeg = true;
                    (float goalX, float goalZ) = OutsideExits(_see.Atlas, scene, _travelX.Value, _travelZ.Value);
                    if (_see.OnLand && Grid is { } ground) (goalX, goalZ) = Beside(ground, _see.Position.X, _see.Position.Z, goalX, goalZ);
                    _travelX = goalX;
                    _travelZ = goalZ;
                    GoTo(goalX, goalZ, 2f);
                }
                if (Status == NavStatus.Arrived || _see.DistanceTo(_travelX.Value, _travelZ.Value) <= 2.5f)
                {
                    _travelling = false;
                    TravelStatus = NavStatus.Arrived;
                }
                else if (Status == NavStatus.Failed)
                {
                    FailTravel(LastFailure);
                }
                return;
            }

            if (_travelSceneAtPlan != scene || _link == null)
            {
                // a marked captain (pink or red name) keeps out of the guarded towns: the guards would set on him (server
                // CityGuards / CheckGuards); he may still walk out of the one he stands in
                int notoriety = _see.Self.Int("Notoriety");
                bool pirate = notoriety >= MarkedPirateNotoriety;
                if (notoriety > 0 && WorldAtlas.GuardedTown(_travelScene, pirate))
                {
                    FailTravel($"marked name: the guards of {_see.Atlas.NameOf(_travelScene)} would arrest");
                    return;
                }
                List<RouteStep>? route = notoriety > 0 ? MarkedRoute(_see.Atlas, scene, _travelScene, pirate) : _see.Atlas.Route(scene, _travelScene);
                if (route == null || route.Count < 2 || route[0].Link == null)
                {
                    FailTravel($"no route from {scene} to {_travelScene}");
                    return;
                }
                if (_travelSceneAtPlan > 0 && _travelSceneAtPlan != scene) LinksTaken++;
                _travelSceneAtPlan = scene;
                _finalLeg = false;
                _link = route[0].Link;
                _linkStage = 0;
                _linkStartedAt = now;
                _coastClock = null;
                _sailNpc = 0;
                _sailRefusals = 0;
                _doorTries = 0;
                _hasGoal = false;
                _log($"route {string.Join(" > ", route.Select(step => _see.Atlas.NameOf(step.Scene)))}; next: {_link}");
            }
            // A high-seas leg can take many minutes. Only count the time since it last made way.
            bool sailingToMark = _link!.Id > 0 && _see.AtSea && scene / 1000 == 1000;
            if (sailingToMark && _linkStage != 0 && _see.IsMoving) _linkStartedAt = now;
            // off a coast she may be slow (torn sails, few hands): time runs anew as long as she comes nearer
            if (!sailingToMark && _link.Id > 0 && _linkStage == 2 && _see.AtSea)
            {
                float distance = _see.DistanceTo(_link.X, _link.Z);
                _coastClock ??= new LegClock(now, distance);
                if (!_coastClock.Over(now, distance)) _linkStartedAt = Math.Max(_linkStartedAt, now - 200);
            }
            if (now - _linkStartedAt > 240)
            {
                FailTravel($"gave up on {_link} after 240 s");
                return;
            }
            AtlasLink link = _link!;
            if (link.Id < 0) ComeAshore(link, now);
            else if (link.Sail && !_see.AtSea && _see.ShipWrecked) FailSailing(WreckFailure);
            else if (link.Sail && !_see.AtSea) SailOff(link, now);
            else if (sailingToMark) SailToMark(link, now);
            else WalkInto(link, now);
        }

        private void WalkInto(AtlasLink link, double now)
        {
            float radius = Math.Max(link.Radius, 0.5f);
            float inside = _see.DistanceTo(link.X, link.Z);
            // The door has its price: the player answers himself, no route pays for him.
            if (_linkStage >= 2 && _see.PriceAsked is { } price && price.Time >= _doorAskedAt)
            {
                FailTravel($"{link.Name}: {price.Text}");
                return;
            }
            switch (_linkStage)
            {
                case 0:
                    // Already standing in the exit: use it as a click on it would (the server takes a link in reach at
                    // once). Stepping out first failed where the outside of an exit is off the walk grid (Athens Port's
                    // way to the suburb), which left the bot standing in the exit until the 240 s give-up.
                    if (inside <= radius + 0.3f && link.Id > 0)
                    {
                        _client.Interact(link.Id);
                        _issuedAt = _doorAskedAt = now;
                        _linkStage = 4;
                    }
                    // The server only fires a link when a move ends inside it from outside: step out first if needed.
                    else if (inside <= radius + 0.3f)
                    {
                        (float x, float z) = _see.Position;
                        float dx = x - link.X, dz = z - link.Z;
                        float length = Math.Max(0.01f, (float)Math.Sqrt(dx * dx + dz * dz));
                        if (length < 0.05f) { dx = 1; dz = 0; length = 1; }
                        GoTo(link.X + dx / length * (radius + 2.5f), link.Z + dz / length * (radius + 2.5f), 0.8f);
                        _linkStage = 1;
                    }
                    else
                    {
                        GoTo(link.X, link.Z, Math.Min(radius * 0.5f, 1.5f));
                        _doorAskedAt = now;
                        _linkStage = 2;
                    }
                    break;
                case 1:
                    if (Status == NavStatus.Arrived || Status == NavStatus.Failed) _linkStage = 0;
                    break;
                case 2:
                    if (Status == NavStatus.Arrived)
                    {
                        // Inside the exit; the server moves us within a moment. Nudge to the centre once more if not.
                        _linkStage = 3;
                        _linkStartedAt = Math.Max(_linkStartedAt, now - 230);
                        _issuedAt = now;
                    }
                    else if (Status == NavStatus.Failed)
                    {
                        _linkStage = 0;
                    }
                    break;
                case 3:
                    // Still here: use the exit as a click on it would (the server takes a link in reach at once; a move
                    // that ended inside it can be missed when a re-issued move cancelled the arrival watch)
                    if (now - _issuedAt > 1.5 && _linkStage == 3 && link.Id > 0)
                    {
                        _client.Interact(link.Id);
                        _issuedAt = now;
                        _linkStage = 4;
                    }
                    break;
                case 4:
                    // The server answers a door it will not open with a line ("The tavern is closed.", "You need the ...",
                    // "Passing costs ..."): stop at once with its reason instead of trying the door until the 240 s give-up.
                    // A door that neither opens nor answers (a server older than the client's data) is given up after a
                    // few tries.
                    // The answer can come at the step into the door already: the server does not repeat it to the click.
                    if (_see.LastSystemTextAt >= _doorAskedAt && _see.RecentSystemText.Count > 0)
                    {
                        string answer = _see.RecentSystemText[_see.RecentSystemText.Count - 1];
                        // the 30-second lock after an attack (ClientSession.SceneLocked): stand still on the sill without a
                        // walk order (each one stops the player's auto-attack, MoveHandler) and ask the door again once the
                        // seconds the server named are over; a blow in between only makes the next answer name more seconds.
                        // The server's own line is the one notice: it is not asked again before the lock can be over.
                        if (FightLockSeconds(answer) is double locked)
                        {
                            _lockedUntil = now + locked + 0.5;
                            _linkStage = 5;
                            _log($"{link.Name}: waiting {locked:F0} s for the fight lock");
                            break;
                        }
                        if (IsDoorRefusal(answer))
                        {
                            FailTravel($"{link.Name}: {answer}");
                            return;
                        }
                    }
                    if (now - _issuedAt > 3)
                    {
                        if (++_doorTries >= DoorTries)
                        {
                            FailTravel($"{link} does not open (tried {_doorTries} times)");
                            return;
                        }
                        _linkStage = 0;
                    }
                    break;
                case 5:
                    // held at the door by the fight lock: no order of any kind until it can be over, then the door again
                    // (a click on it, as from inside; the server took the player no further than the sill)
                    if (now < _lockedUntil) break;
                    _linkStartedAt = Math.Max(_linkStartedAt, now - 200);
                    if (link.Id > 0)
                    {
                        _client.Interact(link.Id);
                        _issuedAt = _doorAskedAt = now;
                        _linkStage = 4;
                    }
                    else _linkStage = 0;
                    break;
            }
        }

        /// <summary>When the bot, held at a door by the fight lock, asks the door again (<see cref="NavStatus"/> unaffected).</summary>
        private double _lockedUntil;

        /// <summary>True while a door held shut by the fight lock is waited out on its sill, without walk orders.</summary>
        public bool WaitingForFightLock => _travelling && _linkStage == 5;

        /// <summary>The seconds still to go in the server's fight-lock line ("You are allowed to leave if you can keep 30 seconds
        /// without being attacked (10 to go)."), or null for any other line.</summary>
        public static double? FightLockSeconds(string text)
        {
            if (!text.StartsWith(FightLockLine, StringComparison.Ordinal)) return null;
            int open = text.LastIndexOf('(');
            int end = open < 0 ? -1 : text.IndexOf(" to go", open, StringComparison.Ordinal);
            if (end > open && int.TryParse(text.Substring(open + 1, end - open - 1), out int left)) return Math.Max(1, left);
            return 30;
        }

        private const string FightLockLine = "You are allowed to leave if you can keep ";

        private const int DoorTries = 4;
        private int _doorTries;

        /// <summary>When this try of the door began (the walk into it, or the click from inside).</summary>
        private double _doorAskedAt;

        /// <summary>The server's answers to a door or exit it does not let the player through (ClientSession.UseLink, SceneLocked).</summary>
        public static bool IsDoorRefusal(string text)
            => text.IndexOf("is closed", StringComparison.OrdinalIgnoreCase) >= 0
               || text.IndexOf("way is closed", StringComparison.OrdinalIgnoreCase) >= 0
               // "You need the Grave Key." is "You need Grave Key." once it was German, Spanish or Turkish
               || text.StartsWith("You need ", StringComparison.Ordinal)
               || text.StartsWith("Passing costs ", StringComparison.Ordinal)
               || text.StartsWith("The guard asks ", StringComparison.Ordinal)
               || text.StartsWith("Colonies are reached", StringComparison.Ordinal);
        // The 30-second lock after an attack is not a refusal: it is waited out at the door (FightLockSeconds, stage 5).
        // Walking out and back into the door every few seconds had stopped the player's auto-attack each time while the
        // monster struck on (Athens Suburb, 2026-12-26).

        private void SailOff(AtlasLink link, double now)
        {
            switch (_linkStage)
            {
                case 0:
                {
                    Entity? docker = _see.NpcOffering("Sail");
                    if (docker == null)
                    {
                        // Walk to the link spot and look again (the docker stands next to the berth).
                        if (Status != NavStatus.Moving) GoTo(link.X, link.Z, 3f);
                        if (Status == NavStatus.Arrived) FailSailing("no docker to sail off with in " + _see.SceneId);
                        return;
                    }
                    _sailNpc = docker.Id;
                    (float dx, float dz) = docker.PositionAt(GameClient.Now);
                    GoTo(dx, dz, 2.2f);
                    _linkStage = 1;
                    break;
                }
                case 1:
                {
                    Entity? docker = _see.World.Find(_sailNpc);
                    if (docker == null) { _linkStage = 0; return; }
                    if (Status == NavStatus.Arrived || _see.DistanceTo(docker) <= 2.8f)
                    {
                        _client.Stop();
                        _hasGoal = false;
                        _dialogueBefore = _see.LastDialogueAt;
                        // No talk: it would hand in the tasks that end with him, and his menu may stand behind other pages. The shipyard's
                        // "Sail off" is the same departure, so one number does for everyone the atlas lists with "Sail".
                        _client.ChooseOption(_sailNpc, (int)DialogueAction.Sail);
                        SailOffs++;
                        if (_sailRefusals == 0)
                        {
                            _sailAskedAt = now;
                            _sailAnswered = false;
                        }
                        _issuedAt = now;
                        _linkStage = 3;
                    }
                    else if (Status == NavStatus.Failed) _linkStage = 0;
                    break;
                }
                case 3:
                    if (_see.LastDialogueAt > _dialogueBefore && _see.World.Dialogue is { } choices
                        && choices.ObjectId == _sailNpc)
                    {
                        _dialogueBefore = _see.LastDialogueAt;
                        int destination = PortDirectory.IsHighSeas(link.TargetScene)
                            ? (int)DialogueAction.SailHighSea : (int)DialogueAction.SailOffshore;
                        if (choices.Entries.Any(line => line.Type == DialogueEntry.Option && line.Number == destination))
                        {
                            _sailAnswered = true;
                            _client.ChooseOption(_sailNpc, destination);
                            _issuedAt = now;
                        }
                    }
                    if (_see.ShipWrecked)
                    {
                        FailSailing(WreckFailure);
                        return;
                    }
                    if (now - _issuedAt > 6)
                    {
                        // Still ashore: the server refused (wreck, scene lock, ...). Retry a little, then give up instead of
                        // asking the docker every few seconds until the 240 s link timeout.
                        if (++_sailRefusals >= 3)
                        {
                            _sailRefusals = 0;
                            if (!_sailAnswered && _see.LastSystemTextAt < _sailAskedAt)
                            {
                                FailSailing(NoAnswer); // a server that wants a talk first, or a person out of reach
                                return;
                            }
                            string last = _see.RecentSystemText.Count > 0 ? _see.RecentSystemText[_see.RecentSystemText.Count - 1] : "";
                            FailSailing("could not sail off: " + last);
                            return;
                        }
                        _linkStage = 0;
                    }
                    break;
            }
        }

        /// <summary>LastFailure when the server refused to sail because the ship is a wreck.</summary>
        public const string WreckFailure = "the ship is a wreck";

        /// <summary>LastFailure when nobody answered the wish to sail, three times.</summary>
        public const string NoAnswer = "the Docker does not answer";

        private int _sailRefusals;
        private double _sailAskedAt;
        private bool _sailAnswered;
        private double _dialogueBefore;
        private bool _finalLeg;

        private void ComeAshore(AtlasLink link, double now)
        {
            if (_linkStage == 0 || now - _issuedAt > 6)
            {
                if (_see.IsMoving) _client.Stop();
                _hasGoal = false;
                _client.Command("/land");
                Landings++;
                _issuedAt = now;
                _linkStage = 1;
            }
        }

        private static float Distance(float ax, float az, float bx, float bz)
            => (float)Math.Sqrt((ax - bx) * (ax - bx) + (az - bz) * (az - bz));
    }
}
