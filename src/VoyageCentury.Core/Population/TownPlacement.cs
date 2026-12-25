using System.Numerics;
using System.Runtime.CompilerServices;
using OpenVCO.Formats.Navigation;
using VoyageCentury.Core.Data;
using VoyageCentury.Core.Sessions;

namespace VoyageCentury.Core.Population;

/// <summary>A place in town a bot can go to and stand at: in front of an NPC (a shop, a trainer) or a map mark.</summary>
public sealed record TownPlace(float X, float Y, float Z, string What);

/// <summary>
/// Where bots appear in a town (city, dock or suburb scene) so they do not pile up where a player arrives. Built per scene
/// from data the server already has: the movement grid (walkable ground; buildings and water are closed cells), the open
/// ground map (headroom: not under a roof), the NPCs and the map marks of generated scenes.json (shops, trainers,
/// buildings), and every arrival point into the scene (link targets, the scene's spawn point, the world start). Spawn
/// candidates are walkable open-air cells reachable from the arrivals, at least <see cref="ArrivalClearance"/> from every
/// arrival point and every real player, out of their line of sight where the grid finds such a cell, and spread apart
/// from the bots already there (<see cref="Spacing"/>). Bots sailing in still come ashore at the harbour (callers skip
/// arrivals from the sea).
/// </summary>
public sealed class TownPlacement
{
    /// <summary>Least distance (m) of a placed bot from an arrival point into the scene and from a real player.</summary>
    public const float ArrivalClearance = 30f;

    /// <summary>Least distance (m) between two bots placed in the same town, where the town has room.</summary>
    public const float Spacing = 10f;

    /// <summary>Grid stride (m) of the open-air cells sampled as spawn candidates.</summary>
    private const float Stride = 4f;

    private static readonly ConditionalWeakTable<ServerContext, TownPlacement> Placements = new();

    public static TownPlacement Of(ServerContext context) => Placements.GetValue(context, key => new TownPlacement(key));

    private readonly ServerContext _context;
    private readonly Dictionary<int, Town?> _towns = [];
    private Dictionary<int, GeneratedContent.SceneSummary>? _summaries;
    private SceneLinkData? _links;

    private TownPlacement(ServerContext context) => _context = context;

    private sealed class Town
    {
        public required NavGrid Grid { get; init; }
        public required OpenGroundMap? Ground { get; init; }
        public required List<(float X, float Z)> Arrivals { get; init; }
        public required List<TownPlace> Places { get; init; }
        public required List<(float X, float Z)> Open { get; init; }
        /// <summary>Open spots of the town away from the gates (squares, streets), spread apart: somewhere to walk to
        /// besides the NPCs, which in a small dock all stand by the landing.</summary>
        public required List<TownPlace> Squares { get; init; }
    }

    /// <summary>City, dock and suburb scenes (generated scenes.json kinds).</summary>
    public bool IsTown(int scene)
    {
        lock (_towns)
        {
            _summaries ??= GeneratedContent.SceneSummaries(_context.Settings);
            return _summaries.TryGetValue(scene, out GeneratedContent.SceneSummary? summary) && summary.Kind is "city" or "dock" or "suburb";
        }
    }

    /// <summary>The points players (and link-travelling bots) arrive at in a scene.</summary>
    public IReadOnlyList<(float X, float Z)> Arrivals(int scene) => TownOf(scene)?.Arrivals ?? [];

    /// <summary>Places to stand at in a town (NPCs, shops, marks), on walkable ground reachable from the arrivals.</summary>
    public IReadOnlyList<TownPlace> Places(int scene) => TownOf(scene)?.Places ?? [];

    /// <summary>The walkable open-air cells (Stride apart) spawns are chosen from.</summary>
    public int Candidates(int scene) => TownOf(scene)?.Open.Count ?? 0;

    /// <summary>The walk surface height at a point (null where the map has none).</summary>
    public float? GroundAt(int scene, float x, float z)
    {
        if (TownOf(scene)?.Ground is not { } ground) return null;
        (int cx, int cz) = ground.Cell(x, z);
        float y = ground.Ground(cx, cz);
        return float.IsNaN(y) ? null : y;
    }

    /// <summary>Whether a point is too close to an arrival point or a watcher (closer than ArrivalClearance) for a bot to appear.</summary>
    public bool NearArrival(int scene, float x, float z, IEnumerable<(float X, float Z)> watchers)
        => Arrivals(scene).Concat(watchers).Any(a => Distance(a, (x, z)) < ArrivalClearance);

    /// <summary>
    /// A spawn spot in a town: walkable, open air, reachable, ArrivalClearance from every arrival point and
    /// <paramref name="watcherClearance"/> from every watcher (real player), Spacing from the bots in <paramref name="taken"/>,
    /// hidden from all arrivals and watchers when possible. Null when the scene is no town or has no grid.
    /// </summary>
    public Vector3? Spot(int scene, IReadOnlyList<(float X, float Z)> watchers, IReadOnlyList<(float X, float Z)> taken, Random random,
        float watcherClearance = ArrivalClearance)
    {
        if (!IsTown(scene) || TownOf(scene) is not { } town || town.Open.Count == 0) return null;
        var eyes = town.Arrivals.Concat(watchers).ToList();
        (float X, float Z)? best = null;
        double bestScore = double.MinValue;
        // A random sample of the candidates: the full set of a big city is thousands of cells.
        int tries = Math.Min(town.Open.Count, 400);
        for (int i = 0; i < tries; i++)
        {
            (float x, float z) = town.Open[random.Next(town.Open.Count)];
            double nearestArrival = town.Arrivals.Count == 0 ? 1000 : town.Arrivals.Min(a => Distance(a, (x, z)));
            double nearestWatcher = watchers.Count == 0 ? 1000 : watchers.Min(w => Distance(w, (x, z)));
            double nearestTaken = taken.Count == 0 ? 60 : Math.Min(60, taken.Min(t => Distance(t, (x, z))));
            bool hidden = eyes.All(e => !town.Grid.LineOfSight(e.X, e.Z, x, z));
            // Clear of the arrivals and the players first (a small town where no cell is: the clearest ones), then apart
            // from the other bots (no heap of bots, even out of sight), then out of sight, then the emptier part of town.
            double clear = Math.Min(nearestArrival / ArrivalClearance, nearestWatcher / Math.Max(1f, watcherClearance));
            double score = (clear >= 1 ? 0 : -10_000 + clear * 1000)
                           + (nearestTaken >= Spacing ? 2000 : 0) + (hidden ? 1000 : 0) + nearestTaken + random.NextDouble() * 15;
            if (score > bestScore)
            {
                bestScore = score;
                best = (x, z);
            }
        }
        if (best is not { } spot) return null;
        return new Vector3(spot.X, GroundAt(scene, spot.X, spot.Z) ?? 0f, spot.Z);
    }

    /// <summary>
    /// Somewhere for a bot to go in town: a place (shop, NPC, mark) not at a gate (12 m from the arrivals), the least visited
    /// one of <paramref name="claimed"/> (other bots' destinations), preferring ones within 15-90 m of
    /// <paramref name="near"/> (the player, so the town around them looks lived in) without crowding them.
    /// </summary>
    public TownPlace? Destination(int scene, (float X, float Z)? near, IReadOnlyList<(float X, float Z)> claimed, Random random)
    {
        if (TownOf(scene) is not { } town) return null;
        List<TownPlace> places = town.Places.Concat(town.Squares).Where(p => town.Arrivals.All(a => Distance(a, (p.X, p.Z)) >= ContentFixes.GateRadius)).ToList();
        if (places.Count == 0) places = town.Places.Concat(town.Squares).ToList();
        if (places.Count == 0) return null;
        return places.OrderBy(p => claimed.Count(c => Distance(c, (p.X, p.Z)) < 8))
            .ThenBy(p => near is { } n && Distance(n, (p.X, p.Z)) is >= 15 and <= 90 ? 0 : 1)
            .ThenBy(_ => random.Next())
            .First();
    }

    /// <summary>
    /// ClientSession.EnterScene: a bot (playerbot or population bot) arriving in a town a real player is in, at a point within
    /// ArrivalClearance of an arrival point or of a player (it came through the same gate, or logged in at the world start),
    /// appears at a spread town spot instead (<see cref="Spot"/>). Left alone: bots coming ashore from the sea (they dock at
    /// the harbour), bots in a real player's party (they follow the leader), and arrivals the population places itself
    /// (BotPopulation.PlacesItself: logins it promoted, GM errands, party invitations). Null: keep the arrival.
    /// </summary>
    public Vector3? BotArrival(ClientSession bot, int scene, Vector3 at)
    {
        if (!bot.IsBot || !IsTown(scene)) return null;
        if (bot.InWorld && _context.Data.Scenes.IsSea(bot.Scene)) return null;
        if (bot.Team?.Members.Any(member => member != bot && !member.IsBot) == true) return null;
        if (BotPopulation.Find(_context)?.PlacesItself(bot) == true) return null;
        List<(float X, float Z)> watchers = _context.World.Sessions
            .Where(s => s != bot && s.InWorld && !s.IsBot && s.Scene == scene && s.Mover != null).Select(s => s.Mover!.Now()).ToList();
        if (watchers.Count == 0 || !NearArrival(scene, at.X, at.Z, watchers)) return null;
        List<(float X, float Z)> taken = _context.World.Sessions
            .Where(s => s != bot && s.InWorld && s.IsBot && s.Scene == scene && s.Mover != null).Select(s => s.Mover!.Now()).ToList();
        return Spot(scene, watchers, taken, new Random(unchecked(bot.Name.GetHashCode() ^ (int)GameClock.TickCount64)));
    }

    private static double Distance((float X, float Z) a, (float X, float Z) b)
        => Math.Sqrt((a.X - b.X) * (a.X - b.X) + (a.Z - b.Z) * (a.Z - b.Z));

    private Town? TownOf(int scene)
    {
        lock (_towns)
        {
            if (_towns.TryGetValue(scene, out Town? known)) return known;
            Town? town = null;
            try
            {
                town = Build(scene);
            }
            catch (Exception exception) when (exception is IOException or FormatException or ArgumentException or IndexOutOfRangeException or UnauthorizedAccessException or InvalidDataException)
            {
                Logging.Log.Warn("Population", $"town placement of scene {scene}: {exception.Message}");
            }
            _towns[scene] = town;
            return town;
        }
    }

    private Town? Build(int scene)
    {
        if (_context.Data.Scenes.IsSea(scene) || !_context.Settings.World.Collision) return null;
        NavGrid? grid = SceneNavigation.ForMovement(_context.Settings.ResourcePath, scene, atSea: false);
        if (grid == null || grid.OpenCells == 0) return null;
        OpenGroundMap? ground = OpenGroundCache.Get(_context.Settings.ResourcePath, scene);
        _links ??= SceneLinks.Load(_context.Settings);

        var arrivals = new List<(float X, float Z)>();
        foreach (SceneLink link in _links.Links.Where(l => l.TargetScene == scene && (l.TargetX != 0f || l.TargetZ != 0f)))
            arrivals.Add((link.TargetX, link.TargetZ));
        Vector3 spawn = _context.Data.Scenes.SpawnPoint(scene);
        arrivals.Add((spawn.X, spawn.Z));
        if (scene == _context.Settings.World.StartScene) arrivals.Add((_context.Settings.World.StartX, _context.Settings.World.StartZ));
        // arrivals off the grid count where a traveller is moved to (ClientSession.GoTo / OnOpenGround)
        for (int i = 0; i < arrivals.Count; i++)
            if (!grid.IsWalkable(arrivals[i].X, arrivals[i].Z) && grid.NearestWalkable(arrivals[i].X, arrivals[i].Z, 40) is { } moved)
                arrivals.Add(moved);

        // The part of the walk grid a traveller can reach: flood fill from the arrivals (no isolated roofs or islands).
        bool[] reach = new bool[grid.Width * grid.Height];
        var queue = new Queue<(int X, int Z)>();
        foreach ((float ax, float az) in arrivals)
        {
            (int cx, int cz) = grid.Cell(ax, az);
            if (grid.IsOpen(cx, cz) && !reach[cz * grid.Width + cx])
            {
                reach[cz * grid.Width + cx] = true;
                queue.Enqueue((cx, cz));
            }
        }
        while (queue.Count > 0)
        {
            (int cx, int cz) = queue.Dequeue();
            foreach ((int dx, int dz) in new[] { (1, 0), (-1, 0), (0, 1), (0, -1) })
            {
                int nx = cx + dx, nz = cz + dz;
                if (!grid.IsOpen(nx, nz) || reach[nz * grid.Width + nx]) continue;
                reach[nz * grid.Width + nx] = true;
                queue.Enqueue((nx, nz));
            }
        }
        bool anyReach = Array.IndexOf(reach, true) >= 0;
        bool Reachable(float x, float z)
        {
            (int cx, int cz) = grid.Cell(x, z);
            return grid.IsOpen(cx, cz) && (!anyReach || reach[cz * grid.Width + cx]) && !OpenVCO.Formats.Scenes.Camps.Inside(scene, x, z);
        }
        // Open air: nothing within 2 m rises more than 3 m above the feet (not under a roof, an arcade or a tree crown).
        bool OpenAir(float x, float z)
        {
            if (ground == null) return true;
            (int cx, int cz) = ground.Cell(x, z);
            return !float.IsNaN(ground.Ground(cx, cz)) && ground.Overhead(cx, cz, 2f) <= 3f;
        }

        var open = new List<(float X, float Z)>();
        int step = Math.Max(1, (int)Math.Round(Stride / grid.CellSize));
        for (int cz = 0; cz < grid.Height; cz += step)
        for (int cx = 0; cx < grid.Width; cx += step)
        {
            if (!grid.IsOpen(cx, cz)) continue;
            (float x, float z) = grid.Center(cx, cz);
            // a little margin from walls: the cells around are open too
            if (!grid.IsOpen(cx + 1, cz) || !grid.IsOpen(cx - 1, cz) || !grid.IsOpen(cx, cz + 1) || !grid.IsOpen(cx, cz - 1)) continue;
            if (Reachable(x, z) && OpenAir(x, z)) open.Add((x, z));
        }

        var places = new List<TownPlace>();
        void AddPlace(float x, float z, string what)
        {
            // stand a couple of metres in front of it, on open reachable ground
            for (int ring = 2; ring <= 6; ring += 2)
            for (int k = 0; k < 8; k++)
            {
                double angle = k * Math.PI / 4;
                float px = x + (float)(Math.Cos(angle) * ring), pz = z + (float)(Math.Sin(angle) * ring);
                if (!Reachable(px, pz)) continue;
                places.Add(new TownPlace(px, GroundAt(ground, px, pz), pz, what));
                return;
            }
        }
        foreach (NpcDefinition npc in _context.Data.Npcs.Values.Where(n => n.Scene == scene && n.Event.Length == 0))
            AddPlace(npc.X, npc.Z, (npc.Shop != null ? "shop " : "NPC ") + npc.Name);
        _summaries ??= GeneratedContent.SceneSummaries(_context.Settings);
        if (_summaries.TryGetValue(scene, out GeneratedContent.SceneSummary? summary))
            foreach (GeneratedContent.SceneMark mark in summary.Marks.Where(m => m.Kind is "npc" or "person" or "building"))
                if (places.All(p => Distance((p.X, p.Z), (mark.X, mark.Z)) > 6)) AddPlace(mark.X, mark.Z, $"{mark.Kind} {mark.Text}");
        // farthest-point sample of the open cells at least two gate radii from every arrival
        var squares = new List<TownPlace>();
        List<(float X, float Z)> away = open.Where(c => arrivals.All(a => Distance(a, c) >= 2 * ContentFixes.GateRadius)).ToList();
        if (away.Count > 0)
        {
            (float X, float Z) next = away[away.Count / 2];
            for (int i = 0; i < 12 && away.Count > 0; i++)
            {
                squares.Add(new TownPlace(next.X, GroundAt(ground, next.X, next.Z), next.Z, "a spot in town"));
                (float X, float Z) pick = next;
                double far = -1;
                foreach ((float X, float Z) c in away)
                {
                    double d = squares.Min(q => Distance((q.X, q.Z), c));
                    if (d > far) { far = d; pick = c; }
                }
                if (far < Spacing) break;
                next = pick;
            }
        }
        return new Town { Grid = grid, Ground = ground, Arrivals = arrivals, Places = places, Open = open, Squares = squares };
    }

    private static float GroundAt(OpenGroundMap? ground, float x, float z)
    {
        if (ground == null) return 0f;
        (int cx, int cz) = ground.Cell(x, z);
        float y = ground.Ground(cx, cz);
        return float.IsNaN(y) ? 0f : y;
    }
}
