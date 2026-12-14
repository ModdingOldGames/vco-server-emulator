using OpenVCO.Formats.Navigation;
using VoyageCentury.Core.Data;
using VoyageCentury.Core.Logging;

namespace VoyageCentury.Core.Sessions;

/// <summary>
/// Drifters (0.70 namelist IDName00000324 "Drifters", IDName00000325 "Wreckage Drifters"): floating wreckage at sea, the
/// treasure guide's best source of map pieces ("Drifters, especially Wreckage Drifters have TONS (Recommended)",
/// treasure guide 2008-02-17 line 13; RU forum 2007-04-04 and FR wikibook 2009-02-11 say the same; BBO 1.9 EBookInfo
/// "Gained from Sea Drifters"). They hold their spot, never fire or answer fire, and break up under a broadside or a boarding
/// party: the captain who breaks one gets its pieces (ClientSession.Treasure SalvageDrifter). treasures.json Rules.Drifters
/// gives the kinds; how many float where, their hull, yield and return time are [estimate] (no source gives them).
///
/// Where: every offshore scene (xxxx003) floats PerScene of each kind; each world map (1000001 / 1000003) floats PerMap of
/// each kind along its sea lanes, the straight runs between every port and its two nearest neighbours on that map (the BBO
/// 1.9 screenshot of 2026-12-13 shows a "Drifters" cluster on the Atlantic world map). On the world map a drifter is not
/// fought offshore like the NPC ships: a click sails the ship alongside and the crew breaks it up there
/// (ClientSession.WorldPorts).
///
/// Look: the 0.70 cargo wreck, not a ship hull. Offshore object 4000198 ("沉船货物", sunken-ship cargo: crates and barrels,
/// main model hidden), on the world map its 1/22-scale twin 4000276 ("货物", cargo, TECHNIC 10 motive), which both world
/// maps preload (scene ini premodel91) and no 0.70 server placement is recorded for.
/// </summary>
public sealed partial class SeaWorld
{
    public const string DrifterKind = "Drifter";
    private const int FirstDrifterId = 946_000;
    private const int LastDrifterId = 949_999;
    /// <summary>World-map lanes longer than this (map units) are not sailed port to port and float no drifters.</summary>
    private const float MaxLaneLength = 700f;
    private readonly HashSet<int> _driftersBuilt = [];
    private int _nextDrifterId = FirstDrifterId;

    public static bool IsDrifter(SeaNpcDefinition definition) => definition.Kind == DrifterKind;

    /// <summary>Puts the drifters of an offshore scene (xxxx003, not a sea instance) or of a world map on its water the first
    /// time it is sailed: at stable places drawn from the scene's sea mask (offshore) or along its sea lanes (world map).</summary>
    public void EnsureDrifters(int scene)
    {
        bool ocean = IsOceanScene(scene);
        if (!ocean && scene % 1000 != 3 || !_driftersBuilt.Add(scene)) return;
        if (!_context.Data.Scenes.IsSea(scene) || Combat.Instances.Any(instance => instance.Scene == scene)) return;
        List<TreasureDrifter> kinds = TreasureBook.For(_context.Settings).Rules.Drifters;
        if (kinds.Count == 0) return;
        NavGrid? grid = GridOf(scene);
        List<(float AX, float AZ, float BX, float BZ)> lanes = ocean ? SeaLanes(scene) : [];
        var dice = new Random(scene);
        int count = 0;
        foreach (TreasureDrifter kind in kinds)
        {
            int wanted = ocean ? kind.PerMap : kind.PerScene;
            for (int i = 0; i < wanted && _nextDrifterId <= LastDrifterId; i++)
            {
                if ((ocean ? LanePlace(grid, lanes, dice) : DrifterPlace(grid, dice)) is not { } place) break;
                var definition = new SeaNpcDefinition
                {
                    Id = _nextDrifterId++,
                    Scene = scene,
                    Model = ocean && kind.OceanModel > 0 ? kind.OceanModel : kind.Model,
                    Name = _context.Data.NameOf(kind.Name) is { Length: > 0 } name && name != kind.Name ? name : kind.Name,
                    Level = 1,
                    Hull = Math.Max(1, kind.Hull),
                    Sail = 1,
                    Sailors = 1,
                    Cannons = 0,
                    Gold = 0,
                    Kind = DrifterKind,
                    Loot = kind.Name,
                    Ai = "",
                    X = place.X,
                    Z = place.Z,
                    Heading = dice.Next(3600),
                    RespawnSeconds = Math.Max(60, kind.RespawnSeconds),
                    RespawnMaxSeconds = Math.Max(kind.RespawnSeconds, kind.RespawnMaxSeconds),
                    ExperiencePercent = 0,
                };
                _ships[definition.Id] = new SeaNpcState(definition);
                count++;
            }
        }
        if (count > 0) Log.Info("Sea", $"scene {scene}: {count} drifter(s) afloat{(ocean ? $" along {lanes.Count} sea lane(s)" : "")}");
    }

    /// <summary>A free water cell well inside the sea mask (all four neighbours a few cells away open too).</summary>
    private static (float X, float Z)? DrifterPlace(NavGrid? grid, Random dice)
    {
        if (grid == null || grid.Width < 8 || grid.Height < 8) return null;
        const int Margin = 6;
        for (int attempt = 0; attempt < 400; attempt++)
        {
            int cx = dice.Next(Margin, grid.Width - Margin), cz = dice.Next(Margin, grid.Height - Margin);
            if (!grid.IsOpen(cx, cz) || !grid.IsOpen(cx + Margin, cz) || !grid.IsOpen(cx - Margin, cz) || !grid.IsOpen(cx, cz + Margin) || !grid.IsOpen(cx, cz - Margin)) continue;
            (float x, float z) = grid.Center(cx, cz);
            if (grid.IsWaterLevel && !ClientSession.InMainWater(grid, x, z)) continue; // not in a lagoon cut off from the sea
            return (x, z);
        }
        return null;
    }

    /// <summary>The sea lanes of a world map: each port of the map (economy.json Ports, world-map marks) to its two nearest
    /// neighbours on the same map, each pair once, none longer than MaxLaneLength.</summary>
    public List<(float AX, float AZ, float BX, float BZ)> SeaLanes(int scene)
    {
        List<MarketPort> ports = GameplayData.For(_context.Settings).Ports.Where(port => port.Map == scene).OrderBy(port => port.Place, StringComparer.Ordinal).ToList();
        var pairs = new HashSet<(int, int)>();
        foreach ((MarketPort port, int a) in ports.Select((port, index) => (port, index)))
        {
            foreach (int b in Enumerable.Range(0, ports.Count).Where(b => b != a)
                         .OrderBy(b => Distance(port.X, port.Z, ports[b].X, ports[b].Z)).Take(2))
            {
                if (Distance(port.X, port.Z, ports[b].X, ports[b].Z) <= MaxLaneLength) pairs.Add((Math.Min(a, b), Math.Max(a, b)));
            }
        }
        return pairs.OrderBy(pair => pair).Select(pair => (ports[pair.Item1].X, ports[pair.Item1].Z, ports[pair.Item2].X, ports[pair.Item2].Z)).ToList();
    }

    /// <summary>Open water on a sea lane: a point along its middle (20-80 %), a little to one side, that lies in the main water
    /// with open water around it (not in a harbour mouth or against the coast).</summary>
    private static (float X, float Z)? LanePlace(NavGrid? grid, List<(float AX, float AZ, float BX, float BZ)> lanes, Random dice)
    {
        if (grid == null || lanes.Count == 0) return null;
        const int Margin = 2;
        for (int attempt = 0; attempt < 200; attempt++)
        {
            (float ax, float az, float bx, float bz) = lanes[dice.Next(lanes.Count)];
            float t = 0.2f + (float)dice.NextDouble() * 0.6f;
            float length = MathF.Max(1f, Distance(ax, az, bx, bz));
            float side = ((float)dice.NextDouble() * 2f - 1f) * MathF.Min(20f, length * 0.1f);
            float x = ax + (bx - ax) * t + (az - bz) / length * side, z = az + (bz - az) * t + (bx - ax) / length * side;
            if (ClientSession.Afloat(grid, x, z) is not { } water) continue;
            (int cx, int cz) = grid.Cell(water.X, water.Z);
            if (!grid.IsOpen(cx + Margin, cz) || !grid.IsOpen(cx - Margin, cz) || !grid.IsOpen(cx, cz + Margin) || !grid.IsOpen(cx, cz - Margin)) continue;
            return water;
        }
        return null;
    }

    /// <summary>The kind a drifter was made from (its Loot holds the kind's name key).</summary>
    public TreasureDrifter? DrifterKindOf(SeaNpcDefinition definition)
        => IsDrifter(definition) ? TreasureBook.For(_context.Settings).Rules.Drifters.FirstOrDefault(kind => kind.Name == definition.Loot) : null;
}
