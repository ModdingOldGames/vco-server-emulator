using OpenVCO.Formats.Navigation;
using VoyageCentury.Core.Data;
using VoyageCentury.Core.Logging;
using VoyageCentury.Core.Protocol;
using VoyageCentury.Core.Protocol.Packets;

namespace VoyageCentury.Core.Sessions;

/// <summary>
/// Land collision. Every move (client clicks, native paths, server-driven approaches) is checked against the scene's mask
/// (<see cref="SceneNavigation"/>: the sea walk patch at sea, the walk patch on land): a straight move that stays on open
/// cells goes through unchanged; otherwise the ship or walker is routed around with A* over the mask (several legs, sent one
/// at a time as each ends), its goal snapped to the nearest open cell when the click was on land (ships stop at the coast);
/// when no route exists it stops where the straight line first leaves the mask.
/// </summary>
public sealed partial class ClientSession
{
    private const int RouteSearchBudget = 200000;
    private const int GoalSnapCells = 24;
    private const int LinkGapCells = 48;
    private const int EscapeCells = 96;

    /// <summary>Seconds before a chord ends that the next one is sent.</summary>
    private const float ChordLead = 0.1f;

    private readonly Queue<(float X, float Z)> _route = new();
    /// <summary>Chords of the ship manoeuvre being sailed (ShipManeuver), sent one at a time as each ends.</summary>
    private readonly Queue<ManeuverLeg> _chords = new();
    private int _routeSerial;
    private static readonly Dictionary<int, float> LinkGaps = [];

    /// <summary>The grid bounding this session's movement in its scene now, or null when it is not constrained.</summary>
    public NavGrid? MovementGrid => InWorld ? MovementGridOf(Scene, AtSea) : null;

    private NavGrid? MovementGridOf(int scene, bool atSea)
        => !Context.Settings.World.Collision ? null
            : OpenVCO.Formats.Scenes.RoomFile.IsRoom(scene) ? RoomStates.Grid(scene, scene == Scene ? Copy : 0)
            : SceneNavigation.ForMovement(Context.Settings.ResourcePath, scene, atSea, camps: ShowsCamps);

    /// <summary>Where the current move ends: the last leg of a route, else the mover's destination.</summary>
    public (float X, float Z) RouteEnd
        => _chords.Count > 0 ? (_chords.Last().ToX, _chords.Last().ToZ)
            : _route.Count > 0 ? _route.Last() : Mover == null ? (0f, 0f) : (Mover.DestinationX, Mover.DestinationZ);

    /// <summary>Legs still queued after the current one (route legs and manoeuvre chords).</summary>
    public int RouteLegsLeft => _route.Count + _chords.Count;

    /// <summary>Ships sail manoeuvres (arcs at the rate of turn, gathering and losing way); off = the old straight legs
    /// (config World.ShipManoeuvres, GM /helm).</summary>
    public bool ShipManoeuvres
    {
        get => !OnOcean && (_shipManoeuvres ?? WorldSettings.ShipManoeuvres);
        set => _shipManoeuvres = value;
    }

    private bool? _shipManoeuvres;

    private long _unreachableNoticeAt = long.MinValue / 2;

    public void MoveTo(float x, float z)
    {
        if (Mover == null || AwaitingReturn) return;
        // a ram charge or a grapple holds the helm: the order is sailed once it is free (ClientSession.SeaRam.cs)
        if (HoldsOrder(x, z)) return;
        ClearRoute();
        List<(float X, float Z)> legs = PlanRoute(x, z);
        (float fromX, float fromZ) = Mover.Now();
        float asked = MathF.Sqrt((x - fromX) * (x - fromX) + (z - fromZ) * (z - fromZ));
        if (asked > 2f && legs.All(leg => MathF.Abs(leg.X - fromX) < 0.5f && MathF.Abs(leg.Z - fromZ) < 0.5f))
        {
            // Never a silent no-op: the order went nowhere because land is in the way (once in 3 s: an automatic walker
            // asking again must not fill the chat).
            long now = GameClock.TickCount64;
            if (now - _unreachableNoticeAt > 3000)
            {
                _unreachableNoticeAt = now;
                SystemMessage(AtSea ? "Land blocks the way: there is no sea route to that point." : "You cannot get there from here.", SystemMessageKind.Prompt);
            }
            return;
        }
        StartRoute(legs);
    }

    /// <summary>A native path (the client's own A* when its "findpath" option is on): the client's waypoints are kept
    /// where they are clear, and every leg is validated like a single move.</summary>
    public void FollowPath(IReadOnlyList<(float X, float Z)> points)
    {
        if (Mover == null || points.Count == 0) return;
        if (HoldsOrder(points[^1].X, points[^1].Z)) return;
        ClearRoute();
        Refloat(points[^1].X, points[^1].Z);
        NavGrid? grid = MovementGrid;
        if (grid == null)
        {
            StartRoute(points.ToList());
            return;
        }
        var legs = new List<(float X, float Z)>();
        (float x, float z) = Mover.Now();
        foreach ((float px, float pz) in points)
        {
            List<(float X, float Z)> part = PlanRoute(px, pz, x, z, grid);
            legs.AddRange(part);
            if (part.Count == 0) break;
            (x, z) = part[^1];
            if (MathF.Abs(x - px) > 0.01f || MathF.Abs(z - pz) > 0.01f) break; // stopped short (coast): the rest is beyond it
        }
        StartRoute(legs);
    }

    private void StartRoute(List<(float X, float Z)> legs, bool automatic = false)
    {
        if (Mover == null) return;
        if (legs.Count == 0)
        {
            (float x, float z) = Mover.Now();
            legs.Add((x, z));
        }
        // A click and a client-supplied path both arrive here after checking navigability.
        // An empty route or a stop at the current position leaves the party searching.
        if (_discoveryExpedition is { } party && legs.Any(leg => SeaDistance(leg.X, leg.Z, party.X, party.Z) > 0.001f))
            RecallDiscoveryParty(SearchInterrupted);
        if (AtSea && ShipManoeuvres && StartManoeuvre(legs, automatic)) return;
        // RouteEnd still reflects the last click. Replanning invalidates the
        // old follower by serial without restarting the bench animation.
        if (RiseRemaining > 0)
        {
            foreach (var leg in legs) _route.Enqueue(leg);
            FollowRoute(_routeSerial, Mover);
            return;
        }
        foreach ((float X, float Z) leg in legs.Skip(1)) _route.Enqueue(leg);
        MoveLeg(legs[0].X, legs[0].Z);
        if (_route.Count > 0)
        {
            Log.Debug(Tag, $"ROUTE {legs.Count} legs to ({legs[^1].X:F1}, {legs[^1].Z:F1})");
            FollowRoute(_routeSerial);
        }
    }

    private List<(float X, float Z)> PlanRoute(float x, float z)
    {
        Refloat(x, z);
        (float fromX, float fromZ) = Mover!.Now();
        NavGrid? grid = MovementGrid;
        return grid == null ? [(x, z)] : PlanRoute(x, z, fromX, fromZ, grid);
    }

    /// <summary>The point itself, or the nearest one of the open sea when it lies ashore or in a pocket of water cut off from it.</summary>
    internal static (float X, float Z) OnMainWater(NavGrid grid, float x, float z)
        => InMainWater(grid, x, z) ? (x, z) : NearestMainWater(grid, x, z, EscapeCells) ?? (x, z);

    private static List<(float X, float Z)> PlanRoute(float x, float z, float fromX, float fromZ, NavGrid grid)
    {
        // A destination off the scene's water (past the edge of the walk patch, where the original scene ends) is brought
        // back inside it first; the snap to the coast below then picks the nearest reachable water.
        if (grid.IsWaterLevel) (x, z) = ClampToSea(grid, x, z);
        bool startOpen = grid.IsWalkable(fromX, fromZ);
        // (at sea the straight course must also keep the clearance off rocks; else FindPath routes round them)
        if (startOpen && grid.LineOfSightClear(fromX, fromZ, x, z)) return [(x, z)];
        // At sea, a ship on land (an arrival point or an old position) or stranded in a pocket of water cut off from the sea
        // (the Unity playthrough: off Lisbon at (300, -290) the route ran into a dead end at (190.4, -248.7) and every later
        // order started from there and went nowhere) is first worked out to the nearest cell of the main water, then routed
        // on from there. A route inside its own pocket is still taken when one exists.
        if (grid.IsWaterLevel && !InMainWater(grid, fromX, fromZ))
        {
            if (startOpen && grid.FindPath(fromX, fromZ, x, z, RouteSearchBudget, 0) is { Count: > 0 } inside) return inside;
            if (NearestMainWater(grid, fromX, fromZ, EscapeCells) is { } sea)
            {
                List<(float X, float Z)> onward = PlanRoute(x, z, sea.X, sea.Z, grid);
                return [sea, .. onward];
            }
        }
        // A goal on land or in a pocket of water the start cannot reach (a river or lagoon cut off from the sea, as behind the
        // Hamburg mark on the ocean) is moved to the nearest cell of the start's body of water: the ship stops at that coast.
        bool snapped = false;
        if (startOpen && InMainWater(grid, fromX, fromZ) && !InMainWater(grid, x, z) && NearestMainWater(grid, x, z, GoalSnapCells) is { } shore)
        {
            (x, z) = shore;
            snapped = true;
            if (grid.LineOfSightClear(fromX, fromZ, x, z)) return [StandOff(grid, (x, z), (fromX, fromZ))];
        }
        List<(float X, float Z)>? path = grid.FindPath(fromX, fromZ, x, z, RouteSearchBudget, GoalSnapCells);
        if (path is { Count: > 0 })
        {
            if (snapped) path[^1] = StandOff(grid, path[^1], path.Count > 1 ? path[^2] : (fromX, fromZ));
            return path;
        }
        // Started off the mask (an old position, a GM teleport) with no open cell near: do not trap the player.
        if (!startOpen) return [(x, z)];
        // No route (the click is deep inland, or behind land the search cannot get around): stop at the coast.
        return [StandOff(grid, grid.ClipToOpen(fromX, fromZ, x, z), (fromX, fromZ))];
    }

    /// <summary>A ship whose goal was moved off the land (a click on a beach or inland) stops this far from the coast, so the
    /// drawn hull (half a beam to half a length either side of the track point) does not lie on the sand. [server]</summary>
    internal const float CoastStandOff = 4f;

    /// <summary>Moves a goal at the water's edge to the nearest point (rings of 0.5 m out to 3 x &lt;see cref="CoastStandOff"/&gt;)
    /// with open water all round within CoastStandOff that the last leg's start (&lt;paramref name="from"/&gt;) still sees in a
    /// straight line; unchanged when there is none (a narrow channel).</summary>
    internal static (float X, float Z) StandOff(NavGrid grid, (float X, float Z) goal, (float X, float Z) from)
    {
        if (!grid.IsWaterLevel) return goal;
        if (OpenAround(grid, goal.X, goal.Z, CoastStandOff)) return goal;
        for (float r = 0.5f; r <= CoastStandOff * 3f + 1e-3f; r += 0.5f)
        {
            (float X, float Z)? best = null;
            float bestToFrom = float.MaxValue;
            for (int k = 0; k < 24; k++)
            {
                float a = k * MathF.PI / 12f;
                float x = goal.X + r * MathF.Cos(a), z = goal.Z + r * MathF.Sin(a);
                if (!OpenAround(grid, x, z, CoastStandOff) || !grid.LineOfSight(from.X, from.Z, x, z)) continue;
                float d = (x - from.X) * (x - from.X) + (z - from.Z) * (z - from.Z);
                if (d < bestToFrom) { bestToFrom = d; best = (x, z); }
            }
            if (best != null) return best.Value;
        }
        return goal;
    }

    private static bool OpenAround(NavGrid grid, float x, float z, float radius)
    {
        if (!grid.IsWalkable(x, z)) return false;
        for (int ring = 1; ring <= 2; ring++)
        {
            float r = radius * ring / 2f;
            for (int k = 0; k < 12; k++)
            {
                float a = k * MathF.PI / 6f;
                if (!grid.IsWalkable(x + r * MathF.Cos(a), z + r * MathF.Sin(a))) return false;
            }
        }
        return true;
    }

    private void FollowRoute(int serial, Mover? standing = null)
    {
        _ = Task.Run(async () =>
        {
            while (true)
            {
                TimeSpan delay;
                lock (Context.World.Sync)
                {
                    if (serial != _routeSerial || Mover == null) return;
                    try
                    {
                        if (standing != null && (standing != Mover || !InWorld || AwaitingReturn || Hp <= 0 || StallOpen || Resting))
                        {
                            ClearRoute();
                            return;
                        }
                        long wait = standing == null ? 0 : RiseRemaining;
                        if (wait > 0) delay = TimeSpan.FromMilliseconds(wait);
                        else if (_chords.Count > 0)
                        {
                            // a fight began while she was being brought round beside land: on at her own rate of turn
                            if (Math.Abs(_chords.Peek().Turn) > ShipTurnRate && AtSeaWar && ResumeManoeuvre()) return;
                            // the next chord goes out a little before this one ends, so neither client stops the ship
                            // between two chords while the packet is on its way (the original client stands at a leg's end)
                            float left = Mover.SecondsLeft;
                            if (left <= ChordLead + 0.02f)
                            {
                                SailChord(_chords.Dequeue(), chained: true);
                                if (_chords.Count == 0) return;
                                left = Mover.SecondsLeft;
                            }
                            delay = TimeSpan.FromSeconds(Math.Clamp(left - ChordLead, 0.02f, 1f));
                        }
                        else
                        {
                            (float x, float z) = Mover.Now();
                            if (MathF.Abs(x - Mover.DestinationX) < 0.01f && MathF.Abs(z - Mover.DestinationZ) < 0.01f)
                            {
                                if (_route.Count == 0) return;
                                (float nx, float nz) = _route.Dequeue();
                                MoveLeg(nx, nz, automatic: standing == null);
                                standing = null;
                                if (_route.Count == 0) return;
                            }
                            // the next leg goes out as this one ends, not 0.15 s later (TimeToDestination's arrival pad): the
                            // walker stood still at every corner of a route for that long (Soldier96 rc8 MOVE-01, measured in
                            // MovementLatencyTests: 150 ms a corner before, a few ms after)
                            delay = LegTimeLeft();
                        }
                    }
                    catch (Exception exception)
                    {
                        Log.Error(Tag, exception);
                        return;
                    }
                }
                await GameClock.Delay(delay);
            }
        });
    }

    /// <summary>Time until the mover reaches the end of its leg: at least 2 ms (the wake-up after the end), at most 1 s.</summary>
    private TimeSpan LegTimeLeft()
    {
        if (Mover == null) return TimeSpan.FromMilliseconds(200);
        (float x, float z) = Mover.Now();
        float dx = Mover.DestinationX - x, dz = Mover.DestinationZ - z;
        float seconds = MathF.Sqrt(dx * dx + dz * dz) / MathF.Max(0.5f, Mover.Speed);
        return TimeSpan.FromSeconds(Math.Clamp(seconds, 0.002f, 1f));
    }

    private void ClearRoute()
    {
        StopSmoking();
        EndHandHelm();
        _atAnchor = false;
        _routeSerial++;
        _route.Clear();
        _chords.Clear();
    }

    /// <summary>Handling of the own ship during offshore manoeuvres.</summary>
    public ManeuverSettings ManoeuvreSettings()
        => new()
        {
            CruiseSpeed = ShipSpeed,
            TurnRate = Math.Clamp(ShipTurnRate, 30, 3600),
            StartSpeed = Mover?.SpeedNow ?? 0f,
            StartTurn = Mover is { Manoeuvring: true } m && m.HeadingNow() != m.Heading ? m.Turn : 0,
            AccelerationSeconds = WorldSettings.ShipAccelerationSeconds,
            DecelerationSeconds = WorldSettings.ShipDecelerationSeconds,
            TurnAccelerationSeconds = WorldSettings.ShipTurnAccelerationSeconds,
            TurnDecelerationSeconds = WorldSettings.ShipTurnDecelerationSeconds,
            Wind = AtSea ? heading => WindSpeed(1f, heading) : null,
        };

    /// <summary>In a fight at sea, or in waters made for one: hunted, shot at, firing, in a battle copy or an arena round. There
    /// the bow turns at the ship's own rate only.</summary>
    private bool AtSeaWar => SeaFighting || InSeaBattle || InSeaCopyBattle || ArenaDirectory.Of(Context).RoundOn(this);

    /// <summary>
    /// Sails a route as a manoeuvre (ShipManeuver): arcs at the ship's rate of turn, way gathered and lost, sent as short
    /// straight chords. Every chord must stay on the sea mask (a wide arc near a coast is tried again slower, i.e. a tighter
    /// circle at the same rate); false when none fits, and the route is sailed as straight legs.
    /// </summary>
    private bool StartManoeuvre(List<(float X, float Z)> legs, bool automatic)
    {
        if (Mover == null) return false;
        (float x, float z) = Mover.Now();
        int heading = Mover.HeadingNow();
        if (!automatic && (MathF.Abs(legs[0].X - x) > 1e-3f || MathF.Abs(legs[0].Z - z) > 1e-3f))
            OnCourseChanged(Mover.Heading, ShipManeuver.Tenths(Math.Atan2(legs[0].X - x, legs[0].Z - z)));
        ManeuverSettings settings = ManoeuvreSettings();
        if (!AtSeaWar) settings.HarbourTurn = WorldSettings.ShipHarbourTurn;
        List<ManeuverLeg>? plan = PlanManoeuvre(MovementGrid, x, z, heading, legs, settings);
        if (plan == null || plan.Count == 0) return false;
        foreach (ManeuverLeg chord in plan.Skip(1)) _chords.Enqueue(chord);
        SailChord(plan[0], chained: false);
        Log.Debug(Tag, $"MANOEUVRE {plan.Count} chords over {plan.Sum(c => c.Seconds):F1} s to ({legs[^1].X:F1}, {legs[^1].Z:F1})");
        if (_chords.Count > 0) FollowRoute(_routeSerial);
        return true;
    }

    /// <summary>The chords a ship at (x, z) with her bow on heading sails along the route legs: every chord stays on the
    /// mask (a wide arc near a coast is tried again slower: <see cref="ShipManeuver.PlanInside"/>); null when none fits (the
    /// legs are then sailed straight). Unchecked when the ship is off the mask.</summary>
    public static List<ManeuverLeg>? PlanManoeuvre(NavGrid? grid, float x, float z, int heading, List<(float X, float Z)> legs, ManeuverSettings settings)
    {
        Func<float, float, float, float, bool>? clear = grid != null && grid.IsWalkable(x, z) ? grid.LineOfSight : null;
        return ShipManeuver.PlanInside(x, z, heading, legs, settings, clear);
    }

    /// <summary>The legs of a move from (fromX, fromZ) to (x, z) on a mask, as MoveTo plans them (straight, routed round
    /// land, snapped to the coast or clipped).</summary>
    public static List<(float X, float Z)> PlanRoute(NavGrid grid, float fromX, float fromZ, float x, float z) => PlanRoute(x, z, fromX, fromZ, grid);

    /// <summary>One chord of a manoeuvre: dead reckoning on, a 0x2a to the captain and the others.</summary>
    private void SailChord(ManeuverLeg chord, bool chained)
    {
        if (Mover == null) return;
        // (the wind is in the chord's speed already: ManeuverSettings.Wind. Put on here, a fair wind shortened the arc's time
        // but not its angle, so the ship turned up to 23 % faster than her rate and the bow jumped at every chord's end)
        (float fromX, float fromZ) = Mover.Begin(chord, chained);
        int heading = Mover.HeadingNow();
        Send(ScenePackets.PlaceObject(ProtocolConstants.SelfObjectId, fromX, Height, fromZ, chord.ToX, chord.ToZ, chord.Speed, 0, heading, chord.EndHeading, chord.Turn), "(sail)");
        ToOthers(ScenePackets.PlaceObject(ObjectId, fromX, Height, fromZ, chord.ToX, chord.ToZ, chord.Speed, 0, heading, chord.EndHeading, chord.Turn), $"({Name} sails)");
    }

    /// <summary>The manoeuvre is sailed again from where the ship is (new speed after a sail or stance change).</summary>
    private bool ResumeManoeuvre()
    {
        if (Mover == null || !AtSea || !ShipManoeuvres || (_chords.Count == 0 && !(Mover.Manoeuvring && Mover.SpeedNow > 0f))) return false;
        (float x, float z) = RouteEnd;
        int serial = _routeSerial;
        bool anchored = _atAnchor;
        ClearRoute();
        _atAnchor = anchored;
        List<(float X, float Z)> legs = PlanRoute(x, z);
        StartRoute(legs, automatic: true);
        return serial != _routeSerial;
    }

    /// <summary>A sea arrival point on land (several ocean arrivals of the generated links lie up to 25 units inland) is
    /// moved to the nearest water, so the ship does not start aground.</summary>
    private (float X, float Z) OntoWater(int scene, float x, float z)
    {
        NavGrid? grid = MovementGridOf(scene, atSea: true);
        if (grid == null || !grid.IsWaterLevel || InMainWater(grid, x, z)) return (x, z);
        // The main water first: an arrival in a pocket cut off from the sea would leave the ship stranded.
        (float X, float Z)? water = Afloat(grid, x, z);
        if (water == null) return (x, z);
        Log.Debug(Tag, $"arrival ({x:F1}, {z:F1}) in scene {scene} is on land: moved to ({water.Value.X:F1}, {water.Value.Z:F1})");
        return water.Value;
    }

    /// <summary>
    /// A ship that is not on the scene's main water (a GM teleport or an old position on an island, a pocket of water cut off
    /// from the sea) is put afloat on the nearest main water before its next move is planned, unless the goal lies in its own
    /// pocket. Before, the route worked her out to the sea in a straight line over the land: in the recorded Athens Offshore
    /// battle a ship put down at (450, -150) sailed some 250 m through the island before reaching water.
    /// </summary>
    private void Refloat(float goalX, float goalZ)
    {
        if (!AtSea || Mover == null || MovementGrid is not { IsWaterLevel: true } grid) return;
        (float x, float z) = Mover.Now();
        if (InMainWater(grid, x, z)) return;
        if (grid.IsWalkable(x, z) && grid.FindPath(x, z, goalX, goalZ, RouteSearchBudget, 0) is { Count: > 0 }) return;
        if (Afloat(grid, x, z) is not { } water) return;
        Log.Debug(Tag, $"ship off the water at ({x:F1}, {z:F1}) in scene {Scene}: put afloat at ({water.X:F1}, {water.Z:F1})");
        TeleportTo(water.X, water.Z);
    }

    private static readonly Dictionary<(int Scene, float X, float Z), float> ShoreGaps = [];

    /// <summary>How far a point of this sea scene lies from its main water (0 on it): a discovery spot on a coast or inland
    /// (many world-map spots, [low] positions) is explored from the nearest water a ship can reach, so its reach widens by this
    /// much. Before, such spots were only found by GM teleports that put the ship down on the land.</summary>
    private float ShoreGap(float x, float z)
    {
        if (!AtSea || MovementGrid is not { IsWaterLevel: true } grid) return 0f;
        lock (ShoreGaps)
        {
            if (ShoreGaps.TryGetValue((Scene, x, z), out float gap)) return gap;
            gap = InMainWater(grid, x, z) || Afloat(grid, x, z) is not { } water ? 0f
                : MathF.Sqrt((water.X - x) * (water.X - x) + (water.Z - z) * (water.Z - z)) + grid.CellSize;
            return ShoreGaps[(Scene, x, z)] = gap;
        }
    }

    private static readonly System.Runtime.CompilerServices.ConditionalWeakTable<NavGrid, float[]> SeaBoxes = new();

    /// <summary>The rectangle of the scene's main water (minX, maxX, minZ, maxZ, cell centres): the playable sea of an offshore
    /// scene or the world map. The 0.70 walk patch is the sailable water and ends at the scene's edge; the island and camera
    /// patch models cover only part of it (1505003: none of the instance waters), so they are not the bound.</summary>
    public static (float MinX, float MaxX, float MinZ, float MaxZ) SeaBounds(NavGrid grid)
    {
        float[] box = SeaBoxes.GetValue(grid, g =>
        {
            bool[] main = MainWater(g);
            int x0 = int.MaxValue, x1 = -1, z0 = int.MaxValue, z1 = -1;
            for (int i = 0; i < main.Length; i++)
            {
                if (!main[i]) continue;
                int cx = i % g.Width, cz = i / g.Width;
                x0 = Math.Min(x0, cx); x1 = Math.Max(x1, cx); z0 = Math.Min(z0, cz); z1 = Math.Max(z1, cz);
            }
            if (x1 < 0) return [g.MinX, g.MinX + g.Width * g.CellSize, g.MinZ, g.MinZ + g.Height * g.CellSize];
            (float ax, float az) = g.Center(x0, z0);
            (float bx, float bz) = g.Center(x1, z1);
            return [ax, bx, az, bz];
        });
        return (box[0], box[1], box[2], box[3]);
    }

    /// <summary>A point brought inside <see cref="SeaBounds"/> (unchanged when it already is).</summary>
    public static (float X, float Z) ClampToSea(NavGrid grid, float x, float z)
    {
        (float minX, float maxX, float minZ, float maxZ) = SeaBounds(grid);
        return (Math.Clamp(x, minX, Math.Max(minX, maxX)), Math.Clamp(z, minZ, Math.Max(minZ, maxZ)));
    }

    /// <summary>Where a ship put down at (x, z) floats: the point itself on the main water, else the nearest main water cell
    /// (searched out to the whole scene), after clamping into the scene's bounds; null when the scene has no water.</summary>
    public static (float X, float Z)? Afloat(NavGrid grid, float x, float z)
    {
        (x, z) = ClampToSea(grid, x, z);
        if (InMainWater(grid, x, z)) return (x, z);
        return NearestMainWater(grid, x, z, EscapeCells) ?? NearestMainWater(grid, x, z, Math.Max(grid.Width, grid.Height));
    }

    /// <summary>
    /// How close a move has to end to a scene link to take it. Links whose centre lies off the mask (ocean port marks sit on
    /// the coast, up to 13 units inland) are widened by the distance to the nearest open cell, since ships stop at the coast.
    /// </summary>
    private float LinkReach(SceneLink link, float slack = 0f)
    {
        float reach = MathF.Max(link.Radius, slack);
        NavGrid? grid = MovementGrid;
        // our own rooms place their exits on open ground; a shut gate may cut them off, which must not widen them
        if (grid == null || link.Scene != Scene || OpenVCO.Formats.Scenes.RoomFile.IsRoom(Scene)) return reach;
        return MathF.Max(reach, Widened(link, LinkGap(grid, link)));
    }

    /// <summary>Reach of a link whose centre is off the main water: the coast nearest the centre plus a margin for ships that
    /// stop a little aside of it (the course is clipped where it meets the coast), never less than the radius. Not radius +
    /// gap: Athens Offshore's "Go ashore" (radius 45) would have pulled in every ship stopping within ~90 units of the quay.</summary>
    private const float CoastMargin = 12f;

    private static float Widened(SceneLink link, float gap) => gap <= 0f ? link.Radius : MathF.Max(link.Radius, gap + CoastMargin);

    /// <summary>Distance from a link's centre to the nearest cell of the scene's main body of water (plus one cell), 0 when the
    /// centre lies in it. A centre on land or in a cut-off pocket of water is widened to the coast ships can reach.</summary>
    private static float LinkGap(NavGrid grid, SceneLink link)
    {
        lock (LinkGaps)
        {
            if (LinkGaps.TryGetValue(link.Id, out float gap)) return gap;
            gap = 0f;
            if (!InMainWater(grid, link.X, link.Z) && NearestMainWater(grid, link.X, link.Z, LinkGapCells) is { } open)
                gap = MathF.Sqrt((open.X - link.X) * (open.X - link.X) + (open.Z - link.Z) * (open.Z - link.Z)) + grid.CellSize;
            LinkGaps[link.Id] = gap;
            return gap;
        }
    }

    private static readonly System.Runtime.CompilerServices.ConditionalWeakTable<NavGrid, bool[]> MainWaters = new();
    private static readonly (int X, int Z)[] Neighbours4 = [(1, 0), (-1, 0), (0, 1), (0, -1)];

    /// <summary>The largest 4-connected region of open cells (the sea in sea scenes, the walkable town on land); A* moves
    /// diagonally only without cutting corners, which is the same connectivity.</summary>
    private static bool[] MainWater(NavGrid grid) => MainWaters.GetValue(grid, LabelMainWater);

    private static bool[] LabelMainWater(NavGrid grid)
    {
        int width = grid.Width, height = grid.Height;
        var label = new int[width * height];
        var queue = new Queue<int>();
        int next = 0, best = 0, bestSize = 0;
        for (int start = 0; start < label.Length; start++)
        {
            if (label[start] != 0 || !grid.IsOpen(start % width, start / width)) continue;
            int id = ++next, size = 0;
            label[start] = id;
            queue.Enqueue(start);
            while (queue.Count > 0)
            {
                int cell = queue.Dequeue();
                size++;
                int cx = cell % width, cz = cell / width;
                foreach ((int dx, int dz) in Neighbours4)
                {
                    int nx = cx + dx, nz = cz + dz;
                    if (!grid.IsOpen(nx, nz)) continue;
                    int neighbour = nz * width + nx;
                    if (label[neighbour] != 0) continue;
                    label[neighbour] = id;
                    queue.Enqueue(neighbour);
                }
            }
            if (size > bestSize) (best, bestSize) = (id, size);
        }
        var main = new bool[label.Length];
        for (int i = 0; i < label.Length; i++) main[i] = best != 0 && label[i] == best;
        return main;
    }

    /// <summary>Whether a point lies in the scene's main body of water (the largest connected region of the mask).</summary>
    public static bool InMainWater(NavGrid grid, float x, float z)
    {
        (int cx, int cz) = grid.Cell(x, z);
        return cx >= 0 && cz >= 0 && cx < grid.Width && cz < grid.Height && MainWater(grid)[cz * grid.Width + cx];
    }

    /// <summary>Centre of the nearest main-water cell within maxCells (ring search), or null.</summary>
    private static (float X, float Z)? NearestMainWater(NavGrid grid, float x, float z, int maxCells)
    {
        bool[] main = MainWater(grid);
        (int cx, int cz) = grid.Cell(x, z);
        (float X, float Z)? best = null;
        float bestDistance = float.MaxValue;
        for (int ring = 0; ring <= maxCells; ring++)
        {
            for (int dz = -ring; dz <= ring; dz++)
                for (int dx = -ring; dx <= ring; dx++)
                {
                    if (Math.Max(Math.Abs(dx), Math.Abs(dz)) != ring) continue;
                    int nx = cx + dx, nz = cz + dz;
                    if (nx < 0 || nz < 0 || nx >= grid.Width || nz >= grid.Height || !main[nz * grid.Width + nx]) continue;
                    (float px, float pz) = grid.Center(nx, nz);
                    float distance = (px - x) * (px - x) + (pz - z) * (pz - z);
                    if (distance < bestDistance) (best, bestDistance) = ((px, pz), distance);
                }
            // A cell of a later ring can still be nearer than a corner cell of this one: stop one ring after the first hit.
            if (best != null && ring * grid.CellSize > MathF.Sqrt(bestDistance) + grid.CellSize) break;
        }
        return best;
    }

    /// <summary>
    /// Reach of a walk-in link for a ship in the link's sea scene: the radius, widened like LinkReach when the centre lies on
    /// land. Used by the offshore exit check so the prompt can open while the ship is still afloat.
    /// </summary>
    public static float SeaExitReach(ServerContext context, SceneLink link)
    {
        NavGrid? grid = context.Settings.World.Collision ? SceneNavigation.ForMovement(context.Settings.ResourcePath, link.Scene, atSea: true) : null;
        return grid == null ? link.Radius : Widened(link, LinkGap(grid, link));
    }

    /// <summary>Where a move from (fromX, fromZ) to (x, z) ends on a mask (straight, routed, snapped to the coast or clipped).</summary>
    public static (float X, float Z) MoveEnd(NavGrid grid, float fromX, float fromZ, float x, float z)
    {
        List<(float X, float Z)> legs = PlanRoute(x, z, fromX, fromZ, grid);
        return legs.Count == 0 ? (fromX, fromZ) : legs[^1];
    }

    private SceneLink? LinkEnteredBy(float fromX, float fromZ, float toX, float toZ)
        => Links.InScene(Scene).FirstOrDefault(link =>
        {
            if (link.Radius <= 0f) return false;
            float reach = LinkReach(link);
            return link.DistanceTo(toX, toZ) <= reach && link.DistanceTo(fromX, fromZ) > reach;
        });
}
