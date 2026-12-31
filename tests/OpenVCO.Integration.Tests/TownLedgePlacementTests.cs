using System.Collections.Concurrent;
using System.Globalization;
using System.Numerics;
using System.Text.Json;
using OpenVCO.Formats.Navigation;
using VoyageCentury.Core.Data;
using VoyageCentury.Core.Population;
using VoyageCentury.Core.Sessions;
using Xunit;

namespace OpenVCO.Integration.Tests;

/// <summary>
/// Where people sit on the towns' own edges (data/game/seats.json "Ledges", docs/city-life.md "Ledges and pier edges"): quays, piers,
/// terraces and steps with the legs hanging, low walls and rims with the feet on the ground. The edges are read from the scene's visible
/// geometry and judged by the same rules that check them here.
/// </summary>
public sealed partial class TownSeatPlacementTests
{
    /// <summary>What one sees at an edge: how far down it goes, onto what, and where one walks up to it.</summary>
    private sealed record EdgeFound(PlacedLedge Ledge, float View, string Skin);

    private sealed partial class Town
    {
        /// <summary>Edges the pictures ruled out.</summary>
        private static readonly (int Scene, float X, float Z)[] LedgeByEye =
        [
        (1001001, -84.7f, 81.51f), // Oslo City
        (1001001, -7.85f, 147.03f), // Oslo City
        (1003002, -106.95f, -99.83f), // Hamburg Dock
        (1003002, -82.55f, -107.72f), // Hamburg Dock
        (1004001, -16.58f, 16.5f), // Reykjavik City
        (1007001, -61.12f, -51.86f), // London City
        (1007001, -9.75f, -0.81f), // London City
        (1008001, -50.6f, -9.34f), // Amsterdam City
        (1010001, 198.26f, -17.37f), // Bordeaux City
        (1010001, 230.85f, 67.44f), // Bordeaux City
        (1010001, 215.79f, 67.37f), // Bordeaux City
        (1018001, -8.89f, 28.98f), // Genoa City
        (1037001, -54.74f, 45.44f), // Las Palmas City
        (1040002, -61.53f, -6.29f), // Luanda Port
        (1050002, 31.11f, 3.17f), // Malacca Port
        (1050002, -36.1f, -21.03f), // Malacca Port
        (1053002, 21.91f, 14.33f), // Quanzhou Port
        (1054001, 203.73f, -345.41f), // Seoul Port
        (1055002, 31.63f, -14.79f), // Nagasaki Dock
        (1056002, -67.31f, 132.31f), // Edo Dock
        (1058001, -19.1f, 146.87f), // Beijing City
        (1603003, -51.86f, -86.94f), // Salinas
        (1603011, -14.94f, 39.34f), // San Francisco
        (1603004, -116.58f, 77.76f), // Magellan Supply Station
        (1603004, 145.19f, 17.18f), // Magellan Supply Station
        (1703002, 45.51f, -4.32f), // Colony 3 stage 2
        (1001001, -71.69f, 18.97f), // Oslo City
        (1003002, -110.92f, -105.9f), // Hamburg Dock
        (1010001, 204.45f, -17.34f), // Bordeaux City
        (1010001, 203.14f, 67.26f), // Bordeaux City
        (1603011, -56.94f, 71.47f), // San Francisco
        ];

        private static Vector2 Edge(PlacedLedge l, float right, float ahead)
            => SeatProps.At(new PlacedSeat { X = l.X, Z = l.Z, Heading = l.Heading }, right, ahead);

        private bool FloorAt(PlacedLedge l, float right, float ahead, float within)
        {
            Vector2 p = Edge(l, right, ahead);
            return Shape.Surface(p.X, p.Y, l.Y) is { } y && MathF.Abs(y - l.Y) <= within;
        }

        /// <summary>What is wrong with sitting there ("" = nothing).</summary>
        public string LedgeFault(PlacedLedge l)
        {
            var at = new PlacedSeat { X = l.X, Y = l.Y, Z = l.Z, Heading = l.Heading };
            const float hw = 0.35f, hd = 0.6f;
            SeatPlace place = PlacedLedge.Place(l);
            if (!Ground.Grid.IsWalkable(place.StandX, place.StandZ) || !Ground.Reachable(place.StandX, place.StandZ)) return "no way to it";
            float stood = l.Low ? l.Y - l.Drop : l.Y;
            if (Shape.Walk(place.StandX, place.StandZ, stood) is not { } walk) return "stands on nothing";
            if (MathF.Abs(walk - stood) > 0.12f) return "stands " + (walk > stood ? "higher" : "lower");
            if (LedgeByEye.Any(b => b.Scene == Scene && Distance(b.X, b.Z, l.X, l.Z) < 5f)) return "ruled out by eye";
            // the flat top, and the straight edge
            float back = l.Low ? 0.34f : 1.15f, side = l.Low ? 0.3f : 0.36f;
            for (float right = -side; right <= side + 0.01f; right += side / 2)
            {
                for (float z = 0.04f; z <= back; z += 0.12f) if (!FloorAt(l, right, -z, 0.05f)) return "not level";
                for (float z = 0.06f; z <= 0.55f; z += 0.07f) if (FloorAt(l, right, z, 0.25f)) return "no edge";
            }
            // the feet come along the edge before they go over it
            if (!l.Low) for (float right = 0.36f; right <= 0.85f; right += 0.12f) for (float z = 0.12f; z <= 0.7f; z += 0.14f) if (!FloorAt(l, l.Way * right, -z, 0.05f)) return "no room beside";
            // under the edge: what one falls onto, all along
            for (float right = -side; right <= side + 0.01f; right += side)
            {
                Vector2 p = Edge(l, right, 0.25f);
                float under = Shape.Under(p.X, p.Y, l.Y - 0.1f, 12f) ?? float.MinValue, water = Shape.Water(p.X, p.Y, l.Y) ?? float.MinValue;
                if (water > l.Y - 0.05f) return "under water";
                float ground = MathF.Max(under, water);
                if (ground == float.MinValue) return "over nothing";
                if (MathF.Abs(l.Y - ground - l.Drop) > (l.Low ? 0.07f : 0.4f)) return "uneven below";
                if (l.Low && water > under) return "feet in the water";
                if (l.Water != water > under) return "water elsewhere";
            }
            if (l.Low ? l.Drop is < 0.36f or > 0.58f : l.Drop < 0.8f || l.Drop > (l.Water ? 5f : 2.6f)) return "wrong height";
            // nothing through the legs, the seated body, or the one who gets up
            if (Shape.Crosses(at, -0.3f, 0.3f, l.Low ? 0.1f : 0.03f, 0.5f, l.Low ? -l.Drop + 0.1f : -0.72f, -0.04f)) return "no room for the legs";
            if (Shape.Crosses(at, -0.36f, 0.36f, l.Low ? -0.28f : -0.9f, 0.6f, 0.08f, 1.75f)) return "no room to sit";
            if (!l.Low && Shape.Crosses(at, l.Way > 0 ? 0f : -0.95f, l.Way > 0 ? 0.95f : 0f, -1.2f, 0.1f, 0.1f, 1.85f)) return "no room to stand";
            if (l.Low && Shape.Crosses(at, -0.35f, 0.35f, 0.1f, 1.1f, -l.Drop + 0.12f, 1.4f)) return "no room to stand";
            // no hull, wall or roof before the face
            if (Shape.Sight(l.X, l.Y + 0.75f, l.Z, l.Heading, 6f) < 6f || !l.Low && Shape.Sight(l.X, l.Y - 0.2f, l.Z, l.Heading, 3f) < 3f) return "faces something";
            var body = new PlacedSeat { X = l.X, Y = l.Y, Z = l.Z, Heading = l.Heading };
            if (Near(Ways, body, hw, hd, 0.7f) || Near(BoardWays, body, hw, hd, 0.7f)) return "way";
            if (Near(Duty, body, hw, hd, 2.2f)) return "duty way";
            foreach (NpcDefinition n in People)
            {
                if (ToBox(body, hw, hd, n.X, n.Z) < (n.Board.Length > 0 ? FromBoards : FromPeople)) return "people";
                if (n.Name.Contains("Docker", StringComparison.Ordinal) && Distance(n.X, n.Z, l.X, l.Z) < 5f) return "goods come here";
            }
            if (Doors.Any(d => ToBox(body, hw, hd, d.X, d.Z) < FromDoors + (d.Sail ? 3 : 0))) return "door";
            if (Arrivals.Any(d => ToBox(body, hw, hd, d.X, d.Z) < FromDoors)) return "arrival";
            if (Nodes.Any(d => ToBox(body, hw, hd, d.X, d.Z) < FromNodes)) return "gathering spot";
            return MonsterZones.Covers(Zones, l.X, l.Z) ? "monsters" : "";
        }

        /// <summary>Every edge of the reachable ground that passes the rules, roughly one per metre.</summary>
        public List<EdgeFound> Edges(Dictionary<string, int> why)
        {
            var found = new List<EdgeFound>();
            NavGrid grid = Ground.Grid;
            var tried = new HashSet<(int, int, int)>();
            for (int cz = 0; cz < grid.Height; cz++)
                for (int cx = 0; cx < grid.Width; cx++)
                {
                    if (!grid.IsOpen(cx, cz)) continue;
                    bool rim = false;
                    for (int dz = -1; dz <= 1; dz++) for (int dx = -1; dx <= 1; dx++) rim |= !grid.IsOpen(cx + dx, cz + dz);
                    if (!rim) continue;
                    (float x, float z) = grid.Center(cx, cz);
                    if (!Ground.Reachable(x, z) || Ground.FloorAt(x, z) is not { } rough || Shape.Surface(x, z, rough) is not { } floor) continue;
                    for (int k = 0; k < 24; k++)
                        foreach (bool low in new[] { false, true })
                        {
                            if (March(x, z, floor, k * 150, low) is not { } edge) continue;
                            var key = ((int)MathF.Round(edge.X * 2), (int)MathF.Round(edge.Z * 2), low ? 1 : 0);
                            if (!tried.Add(key)) continue;
                            string fault = "no edge";
                            foreach (float behind in low ? new[] { 0.95f } : [0.95f, 1.1f, 1.25f])
                            {
                                edge.Behind = behind;
                                foreach (int way in low ? new[] { 1 } : [1, -1]) { edge.Way = way; fault = LedgeFault(edge); if (fault.Length == 0) break; }
                                if (fault != "no way to it") break;
                            }
                            string name = (low ? "low: " : "high: ") + fault;
                            why[name] = why.GetValueOrDefault(name) + 1;
                            if (fault.Length > 0) continue;
                            float view = 0;
                            for (int i = -2; i <= 2; i++) view += Shape.Sight(edge.X, edge.Y + 0.8f, edge.Z, edge.Heading + i * 180, 45f) / 5;
                            found.Add(new EdgeFound(edge, view, Shape.Skin(Edge(edge, 0, -0.3f).X, Edge(edge, 0, -0.3f).Y, edge.Y)));
                        }
                }
            return found;
        }

        /// <summary>The edge in this direction from a point one can walk to, turned square to it.</summary>
        private PlacedLedge? March(float x, float z, float floor, int heading, bool low)
        {
            float Far(float right, int turn, float from, out float top)
            {
                double a = turn * Math.PI / 1800; float sin = (float)Math.Sin(a), cos = (float)Math.Cos(a), last = floor; top = floor;
                for (float d = from; d <= 2.2f; d += 0.03f)
                {
                    float px = x + right * cos + d * sin, pz = z - right * sin + d * cos;
                    float? y = Shape.Under(px, pz, floor + 0.7f, 1.5f);
                    if (low) { if (y is { } up && up - floor is > 0.34f and < 0.6f) { top = up; return d; } if (y == null || MathF.Abs(y.Value - floor) > 0.15f) return -1; }
                    else { if (y == null || y < last - 0.5f) { top = last; return d - 0.03f; } if (MathF.Abs(y.Value - last) > 0.12f) return -1; last = y.Value; }
                }
                return -1;
            }
            float l = Far(-0.3f, heading, 0, out _), r = Far(0.3f, heading, 0, out _);
            if (l < 0 || r < 0 || MathF.Abs(l - r) > 0.35f) return null;
            // to the right it is farther: the edge turns away to the right, so does the one who sits square to it
            int square = heading - (int)MathF.Round(MathF.Atan2(r - l, 0.6f) * 1800 / MathF.PI);
            if (Far(0, square, 0, out float top) is not (> 0 and var d)) return null;
            double b = square * Math.PI / 1800;
            float ex = x + d * (float)Math.Sin(b), ez = z + d * (float)Math.Cos(b);
            var edge = new PlacedLedge { X = MathF.Round(ex, 2), Z = MathF.Round(ez, 2), Y = MathF.Round(top, 2), Low = low, Heading = ((square + (low ? 1800 : 0)) % 3600 + 3600) % 3600, Way = 1 };
            Vector2 over = Edge(edge, 0, 0.25f);
            float under = Shape.Under(over.X, over.Y, edge.Y - 0.1f, 12f) ?? float.MinValue, water = Shape.Water(over.X, over.Y, edge.Y) ?? float.MinValue;
            if (MathF.Max(under, water) == float.MinValue) return null;
            edge.Water = water > under; edge.Drop = MathF.Round(edge.Y - MathF.Max(under, water), 2);
            return edge;
        }
    }

    /// <summary>Beggars, monks, worshippers and the carpets with the water pipes keep their places.</summary>
    private static bool OnTheirGround(PlacedLedge l, TownDevout.Town? devout)
        => devout != null && (devout.People.Any(p => Distance(p.X, p.Z, l.X, l.Z) < 3f) || devout.Carpets.Any(c => Distance(c.X, c.Z, l.X, l.Z) < 5f));

    /// <summary>Two next to each other, each turning away from the other to sit down.</summary>
    private static List<PlacedLedge>? Pair(Town town, PlacedLedge edge)
    {
        var two = new List<PlacedLedge>();
        foreach (int side in new[] { -1, 1 })
        {
            Vector2 at = SeatProps.At(new PlacedSeat { X = edge.X, Z = edge.Z, Heading = edge.Heading }, side * (edge.Low ? 0.42f : 0.5f), 0);
            var one = new PlacedLedge { X = MathF.Round(at.X, 2), Y = edge.Y, Z = MathF.Round(at.Y, 2), Heading = edge.Heading, Way = side, Low = edge.Low, Drop = edge.Drop, Water = edge.Water, Behind = edge.Behind };
            if (town.LedgeFault(one).Length > 0) return null;
            two.Add(one);
        }
        return two;
    }

    /// <summary>Two to six places: with a view, best over the water, near where people are, spread over the town.</summary>
    private static List<PlacedLedge> ChooseLedges(Town town, List<EdgeFound> found, SeatBoard.AuthoredScene? own, TownDevout.Town? devout)
    {
        const int most = 6;
        const float apart = 9f;
        var chosen = new List<PlacedLedge>();
        float Score(EdgeFound f, int highs)
        {
            float near = town.People.Where(n => n.Hidden.Length == 0).Select(n => Distance(n.X, n.Z, f.Ledge.X, f.Ledge.Z)).Append(200f).Min();
            return f.View * 0.6f - MathF.Max(0, near - 8f) * 0.6f + (f.Ledge.Water ? 22f : 0f) + (f.Ledge.Low ? 0f : 9f - highs * 6f) + (f.Ledge.ForChildren() ? 4f : 0f);
        }
        bool pair = true;
        while (chosen.Count < most)
        {
            int highs = chosen.Count(c => !c.Low);
            bool placed = false;
            foreach (EdgeFound f in found.OrderByDescending(f => Score(f, highs)))
            {
                PlacedLedge l = f.Ledge;
                if (Score(f, highs) < -12f) break;
                if (chosen.Any(c => Distance(c.X, c.Z, l.X, l.Z) < apart)) continue;
                if (own != null && own.Props.Any(p => Distance(p.X, p.Z, l.X, l.Z) < 3f)) continue;
                if (OnTheirGround(l, devout)) continue;
                if (pair && chosen.Count + 2 <= most && Pair(town, l) is { } two) { chosen.AddRange(two); placed = true; break; }
                if (pair) continue;
                chosen.Add(l); placed = true; break;
            }
            if (!placed && !pair) break;
            pair = !pair;
        }
        return chosen;
    }

    /// <summary>OPENVCO_WRITE_LEDGES=1 chooses the places of all towns anew, a list of scenes only those.</summary>
    [Client070InstallFact]
    public void Ledges_are_safe_and_in_nobodys_way()
    {
        string file = Path.Combine(TestEnvironment.RepositoryRoot, "data", "game", "seats.json");
        Dictionary<string, SeatBoard.AuthoredScene> seats = SeatBoard.LoadAuthored(Settings);
        TownDevout.Book devout = TownDevout.Of(Context);
        if (Environment.GetEnvironmentVariable("OPENVCO_WRITE_LEDGES") is { Length: > 0 } wanted)
        {
            var anew = new ConcurrentDictionary<int, List<PlacedLedge>>();
            Parallel.ForEach(wanted == "1" ? Towns() : wanted.Split(',').Select(s => int.Parse(s, CultureInfo.InvariantCulture)).ToList(), new ParallelOptions { MaxDegreeOfParallelism = 6 }, scene =>
            {
                if (Of(scene) is { } town) anew[scene] = ChooseLedges(town, town.Edges([]), seats.GetValueOrDefault(scene.ToString(CultureInfo.InvariantCulture)), devout.In(scene));
            });
            foreach ((int scene, List<PlacedLedge> list) in anew) if (seats.TryGetValue(scene.ToString(CultureInfo.InvariantCulture), out SeatBoard.AuthoredScene? own)) own.Ledges = list;
            WriteSeats(Environment.GetEnvironmentVariable("OPENVCO_LEDGES_TO") is { Length: > 0 } other ? other : file, seats);
        }
        var faults = new ConcurrentBag<string>();
        Parallel.ForEach(seats.Where(s => s.Value.Ledges.Count > 0), new ParallelOptions { MaxDegreeOfParallelism = 6 }, s =>
        {
            Town town = Of(int.Parse(s.Key, CultureInfo.InvariantCulture))!;
            foreach (PlacedLedge l in s.Value.Ledges)
            {
                if (OnTheirGround(l, devout.Scenes.GetValueOrDefault(s.Key))) faults.Add($"{s.Key} {s.Value.Name} at {l.X},{l.Z}: beggar, monk or carpet");
                if (town.LedgeFault(l) is { Length: > 0 } fault) faults.Add($"{s.Key} {s.Value.Name} at {l.X},{l.Z}: {fault}");
                // the two of a pair turn away from each other; anybody else is well off
                foreach (PlacedLedge o in s.Value.Ledges)
                    if (o != l && Distance(o.X, o.Z, l.X, l.Z) is < 5f and var gap && (gap < 0.8f || o.Heading != l.Heading || !l.Low && o.Way == l.Way)) faults.Add($"{s.Key} {s.Value.Name} at {l.X},{l.Z}: too close to the next");
            }
            if (s.Value.Ledges.Count > 6) faults.Add($"{s.Key} {s.Value.Name}: {s.Value.Ledges.Count} places");
        });
        Assert.True(faults.IsEmpty, string.Join("\n", faults.Order()));
        Assert.NotEmpty(seats.SelectMany(s => s.Value.Ledges));
    }

    /// <summary>What is written for a scene: the lists put in by hand are kept as they are.</summary>
    private static Dictionary<string, object> Written(SeatBoard.AuthoredScene s)
    {
        var parts = new Dictionary<string, object> { ["Name"] = s.Name };
        if (s.NoFound) parts["NoFound"] = true;
        if (s.Real.Count > 0) parts["Real"] = s.Real;
        if (s.Remove.Count > 0) parts["Remove"] = s.Remove;
        if (s.Add.Count > 0) parts["Add"] = s.Add;
        parts["Props"] = s.Props;
        if (s.Ledges.Count > 0) parts["Ledges"] = s.Ledges;
        return parts;
    }

    private static void WriteSeats(string file, IEnumerable<KeyValuePair<string, SeatBoard.AuthoredScene>> seats)
        => File.WriteAllText(file, JsonSerializer.Serialize(new { Scenes = seats.OrderBy(w => int.Parse(w.Key, CultureInfo.InvariantCulture)).ToDictionary(w => w.Key, w => (object)Written(w.Value)) }, new JsonSerializerOptions { WriteIndented = true }) + "\n");

    [Client070InstallFact]
    public void Edges_to_sit_on_are_listed()
    {
        if (Environment.GetEnvironmentVariable("OPENVCO_LIST_LEDGES") is not { Length: > 0 } wanted) return;
        var names = GeneratedContent.SceneSummaries(Settings);
        List<int> towns = wanted == "1" ? Towns() : wanted.Split(',').Select(s => int.Parse(s, CultureInfo.InvariantCulture)).ToList();
        var all = new ConcurrentDictionary<int, object>();
        Parallel.ForEach(towns, new ParallelOptions { MaxDegreeOfParallelism = 6 }, scene =>
        {
            if (Of(scene) is not { } town) return;
            var why = new Dictionary<string, int>();
            List<EdgeFound> found = town.Edges(why);
            all[scene] = new { names[scene].Name, town.Place, Why = why, Found = found.Select(f => new { f.Ledge.X, f.Ledge.Y, f.Ledge.Z, f.Ledge.Heading, f.Ledge.Way, f.Ledge.Low, f.Ledge.Drop, f.Ledge.Water, f.Ledge.Behind, f.View, f.Skin }) };
        });
        string dir = Path.Combine(TestEnvironment.RepositoryRoot, "TestResults");
        Directory.CreateDirectory(dir);
        File.WriteAllText(Path.Combine(dir, "ledges.json"), JsonSerializer.Serialize(all.OrderBy(a => a.Key).ToDictionary(a => a.Key.ToString(CultureInfo.InvariantCulture), a => a.Value)));
    }
}
