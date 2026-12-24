using System.Collections.Concurrent;
using System.Globalization;
using System.Numerics;
using System.Text.Encodings.Web;
using System.Text.Json;
using OpenVCO.Formats.Actors;
using OpenVCO.Formats.Navigation;
using VoyageCentury.Core.Data;
using VoyageCentury.Core.Population;
using VoyageCentury.Core.Sessions;
using Xunit;

namespace OpenVCO.Integration.Tests;

/// <summary>
/// Where the carpets with the water pipes lie in the Ottoman and Arab towns (data/game/devout.json Carpets, docs/city-life.md "Pipes and
/// water pipes"). The same rules place them (OPENVCO_WRITE_CARPETS=1, or a list of scenes) and check them: level ground, a wall behind,
/// near a tavern or shop and away from mosques, clear of ways, doors, people, boards, seats and beggars, on settled ground, no way closed.
/// </summary>
public sealed partial class TownSeatPlacementTests
{
    /// <summary>The men of each carpet, by scene; the variant of carpet and pipe is the number before them.</summary>
    private static readonly Dictionary<int, string> CarpetMen = new()
    {
        [1026001] = "0 carpet-old carpet-red carpet-brown", [1026002] = "1 carpet-striped carpet-red carpet-old",
        [1030001] = "1 carpet-striped carpet-red carpet-old", [1030002] = "0 carpet-old carpet-red carpet-brown",
        [1032001] = "0 carpet-elder carpet-hooded carpet-dark", [1032002] = "1 carpet-dark carpet-sand carpet-elder",
        [1033001] = "1 carpet-elder carpet-sand carpet-dark",
        [1034001] = "0 carpet-dark carpet-sand carpet-elder", [1034002] = "1 carpet-elder carpet-hooded carpet-dark",
        [1044002] = "0 carpet-elder carpet-sand carpet-dark", [1045002] = "1 carpet-elder carpet-hooded carpet-dark",
        [1046002] = "0 carpet-dark carpet-sand carpet-elder", [1047002] = "1 carpet-elder carpet-sand carpet-dark",
    };

    private const float FromMosque = 14f;

    private sealed partial class Town
    {
        private static readonly (int Scene, float X, float Z)[] CarpetByEye =
        [
            // passages, steps, and walls with a low window or a door right behind
            (1026001, 11.72f, 44.2f), (1026001, 13.82f, 61.28f), (1026002, -69.57f, 23.98f), (1026002, -76.57f, 16.61f), (1032001, -39.87f, 22.3f), (1033001, 18.65f, 58.18f),
            (1033001, 5.73f, 57.69f), (1034001, 106.44f, 10.06f), (1034001, 62.86f, 44.64f), (1034001, 67.79f, 21.66f), (1034001, 58.86f, 40.64f),
        ];

        private bool Mosque(SceneLink d) => d.TargetScene % 1000 == 6 || d.Name.Contains("Mosque", StringComparison.OrdinalIgnoreCase);

        public IEnumerable<(float X, float Z)> Taverns() => Doors.Where(d => d.TargetScene % 1000 == 4 || d.Name.Contains("Tavern", StringComparison.OrdinalIgnoreCase)).Select(d => (d.X, d.Z))
            .Concat(People.Where(n => n.Hidden.Length == 0 && (n.Name.Contains("Tavern", StringComparison.OrdinalIgnoreCase) || n.Name.Contains("Inn", StringComparison.Ordinal))).Select(n => (n.X, n.Z)));

        /// <summary>A roof or arch over the whole carpet.</summary>
        public bool Roofed(PlacedSeat at) => new[] { (-1f, -.6f), (1f, -.6f), (0f, 0f), (-1f, .6f), (1f, .6f) }.All(p => Shape.Crosses(at, p.Item1 - .1f, p.Item1 + .1f, p.Item2 - .1f, p.Item2 + .1f, 2.1f, 9f));

        /// <summary>What is wrong with a carpet there ("" = nothing).</summary>
        public string CarpetFault(PlacedSeat at, IEnumerable<SeatPlace> seats, IEnumerable<TownDevout.Person> others, bool shape)
        {
            const float hw = CoffeeRound.Aside, hd = CoffeeRound.Deep;
            if (!Ground.Reachable(at.X, at.Z)) return "unreachable";
            if (CarpetByEye.Any(b => b.Scene == Scene && Distance(at.X, at.Z, b.X, b.Z) < 4f) || DevoutByEye.Any(b => b.Scene == Scene && ToBox(at, hw, hd, b.X, b.Z) < 1f) || ByEye.Any(b => b.Scene == Scene && ToBox(at, hw, hd, b.X, b.Z) < 1f)) return "ruled out by eye";
            if (Near(Ways, at, hw, hd, 0.55f) || Near(BoardWays, at, hw, hd, 0.55f)) return "way";
            if (Near(Duty, at, hw, hd, 1f)) return "duty way";
            if (Guards.Any(g => ToBox(at, hw, hd, g.X, g.Z) < 1.7f)) return "a guard's post";
            foreach (NpcDefinition n in People)
            {
                if (ToBox(at, hw, hd, n.X, n.Z) < (n.Board.Length > 0 ? FromBoards : 2f)) return "people";
                double f = n.Facing * Math.PI / 1800;
                for (float d = 1; d <= 3; d += 0.5f)
                    if (ToBox(at, hw, hd, n.X + d * (float)Math.Sin(f), n.Z + d * (float)Math.Cos(f)) < 1f) return "before people";
            }
            if (Doors.Any(d => ToBox(at, hw, hd, d.X, d.Z) < (Mosque(d) ? FromMosque : 3.6f + (d.Sail ? 2 : 0)))) return "door";
            if (Arrivals.Any(d => ToBox(at, hw, hd, d.X, d.Z) < 4f)) return "arrival";
            if (Nodes.Any(d => ToBox(at, hw, hd, d.X, d.Z) < 3f)) return "gathering spot";
            if (seats.Any(s => ToBox(at, hw, hd, s.X, s.Z) < 1.4f || ToBox(at, hw, hd, s.StandX, s.StandZ) < 0.9f)) return "seat";
            if (others.Any(p => ToBox(at, hw, hd, p.X, p.Z) < 5f)) return "beggar or monk";
            if (MonsterZones.Covers(Zones, at.X, at.Z)) return "monsters";
            if (!shape) return "";
            for (int i = -4; i <= 4; i++)
                for (int j = -3; j <= 3; j++)
                {
                    Vector2 p = SeatProps.At(at, i * hw / 4, j * hd / 3);
                    if (Shape.Surface(p.X, p.Y, at.Y) is not { } seen || seen > at.Y + 0.012f || seen < at.Y - 0.045f) return "not level";
                    if (j >= 0 && Math.Abs(i) < 4 && !(Shape.Walk(p.X, p.Y, at.Y) is { } walk && MathF.Abs(walk - at.Y) <= 0.13f)) return "floor";
                }
            if (Shape.Crosses(at, -hw - 0.05f, hw + 0.05f, -hd, hd + 0.05f, 0.09f, 1.6f)) return "inside something";
            foreach (float right in new[] { -0.9f, 0f, 0.9f })
            {
                Vector2 p = SeatProps.At(at, right, 0);
                if (Shape.Sight(p.X, at.Y + 0.6f, p.Y, at.Heading + 1800, 2f) >= 2f) return "no wall behind";
            }
            Vector2 front = SeatProps.At(at, 0, hd + 0.4f);
            if (!Ground.Grid.IsWalkable(front.X, front.Y) || Ground.Body.ClearAhead(front.X, front.Y, at.Heading) < 2.2f) return "narrow";
            return Closes(at, hw + 0.25f, hd + 0.25f) ? "closes a way" : "";
        }
    }

    private static List<(float Score, PlacedSeat At, bool Roof)> CarpetPlaces(Town town, IReadOnlyList<SeatPlace> seats, List<TownDevout.Person> others, Dictionary<string, int>? why = null)
    {
        var found = new List<(float, PlacedSeat, bool)>();
        var taverns = town.Taverns().ToList();
        string[] shops = ["Item", "Tailor", "Merchant", "Trader", "Grocer", "Shop"];
        var draws = town.People.Where(n => n.Hidden.Length == 0 && shops.Any(s => n.Name.Contains(s, StringComparison.OrdinalIgnoreCase))).Select(n => (n.X, n.Z)).ToList();
        for (int gz = 0; gz < town.Ground.Grid.Height; gz++)
            for (int gx = 0; gx < town.Ground.Grid.Width; gx++)
            {
                if (!town.Ground.Grid.IsOpen(gx, gz)) continue;
                (float cx, float cz) = town.Ground.Grid.Center(gx, gz);
                float tavern = taverns.Count == 0 ? 60f : taverns.Min(d => Distance(d.X, d.Z, cx, cz)), shop = draws.Count == 0 ? 60f : draws.Min(d => Distance(d.X, d.Z, cx, cz));
                if (MathF.Min(tavern, shop) > 60f || !town.Ground.Reachable(cx, cz) || town.Ground.FloorAt(cx, cz) is not { } rough || town.Shape.Walk(cx, cz, rough) is not { } floor) continue;
                for (int k = 0; k < 24; k++)
                {
                    int heading = k * 150;
                    float back = town.Shape.Sight(cx, floor + 0.6f, cz, heading + 1800, 1.8f);
                    if (back >= 1.8f || back < 0.3f) continue;
                    var at = new PlacedSeat { X = cx, Z = cz, Y = floor, Heading = heading };
                    Vector2 l = SeatProps.At(at, -1f, 0), r = SeatProps.At(at, 1f, 0);
                    float bl = town.Shape.Sight(l.X, floor + 0.6f, l.Y, heading + 1800, 2f), br = town.Shape.Sight(r.X, floor + 0.6f, r.Y, heading + 1800, 2f);
                    if (bl >= 2f || br >= 2f || MathF.Abs(bl - br) > 0.2f) continue;
                    Vector2 moved = SeatProps.At(at, 0, CoffeeRound.Deep + 0.10f - MathF.Min(back, MathF.Min(bl, br)));
                    at.X = MathF.Round(moved.X, 2); at.Z = MathF.Round(moved.Y, 2);
                    if (town.Shape.Surface(at.X, at.Z, floor) is not { } seen) continue;
                    // it lies on the highest stone under it
                    float top = seen;
                    for (int i = -4; i <= 4; i++)
                        for (int j = -3; j <= 3; j++)
                        {
                            Vector2 p = SeatProps.At(at, i * CoffeeRound.Aside / 4, j * CoffeeRound.Deep / 3);
                            if (town.Shape.Surface(p.X, p.Y, seen) is { } stone && stone < seen + 0.05f) top = MathF.Max(top, stone);
                        }
                    at.Y = MathF.Round(top, 2);
                    string fault = town.CarpetFault(at, seats, others, false);
                    if (fault.Length == 0) fault = town.CarpetFault(at, seats, others, true);
                    if (why != null) why[fault] = why.GetValueOrDefault(fault) + 1;
                    if (fault.Length > 0) continue;
                    bool roof = town.Roofed(at);
                    float view = 0;
                    for (int i = -2; i <= 2; i++) view += town.Shape.Sight(at.X, at.Y + 1.2f, at.Z, heading + i * 180, 14f) / 5;
                    found.Add((view * 0.4f - tavern * 0.25f - shop * 0.08f + (roof ? 6f : 0f), at, roof));
                }
            }
        found.Sort((a, b) => b.Item1.CompareTo(a.Item1));
        return found;
    }

    [Client070InstallFact]
    public void Carpets_with_water_pipes_lie_level_and_in_nobodys_way()
    {
        string file = Path.Combine(TestEnvironment.RepositoryRoot, "data", "game", "devout.json");
        TownDevout.Book book = TownDevout.Load(file);
        SeatBoard board = SeatBoard.Of(Context);
        var known = new ConcurrentDictionary<int, Town>();
        var options = new ParallelOptions { MaxDegreeOfParallelism = 6 };
        if (Environment.GetEnvironmentVariable("OPENVCO_WRITE_CARPETS") is { Length: > 0 } wanted)
        {
            var found = new ConcurrentDictionary<int, List<(float Score, PlacedSeat At, bool Roof)>>();
            var reasons = new ConcurrentDictionary<int, string>();
            Parallel.ForEach(wanted == "1" ? [.. CarpetMen.Keys] : wanted.Split(',').Select(s => int.Parse(s, CultureInfo.InvariantCulture)).ToList(), options, scene =>
            {
                known[scene] = Of(scene)!;
                var why = new Dictionary<string, int>();
                found[scene] = CarpetPlaces(known[scene], board.Seats(scene), book.In(scene)?.People ?? [], why);
                reasons[scene] = string.Join(", ", why.OrderByDescending(w => w.Value).Select(w => w.Key + " " + w.Value));
            });
            foreach ((int scene, var places) in found.OrderBy(f => f.Key))
            {
                TownDevout.Town town = book.In(scene)!;
                town.Carpets = [];
                var shown = new List<PlacedSeat>();
                foreach (var p in places)
                {
                    if (shown.Count >= 5) break;
                    if (shown.Any(o => Distance(o.X, o.Z, p.At.X, p.At.Z) < 5)) continue;
                    shown.Add(p.At);
                    _output.WriteLine(FormattableString.Invariant($"{scene} {town.Name} {p.At.X} {p.At.Y} {p.At.Z} {p.At.Heading} score {p.Score:0.0}{(p.Roof ? " roof" : "")}"));
                }
                if (shown.Count == 0) { _output.WriteLine($"{scene} {town.Name}: no place; {reasons[scene]}"); continue; }
                string[] men = CarpetMen[scene].Split(' ');
                town.Carpets.Add(new TownDevout.Carpet { Variant = int.Parse(men[0], CultureInfo.InvariantCulture), X = shown[0].X, Y = shown[0].Y, Z = shown[0].Z, Heading = shown[0].Heading, Men = [.. men[1..]] });
            }
            File.WriteAllText(file, JsonSerializer.Serialize(book, new JsonSerializerOptions { WriteIndented = true, Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping }) + "\n");
        }
        var faults = new ConcurrentBag<string>();
        Parallel.ForEach(book.Scenes.Where(s => s.Value.Carpets.Count > 0).Select(s => int.Parse(s.Key, CultureInfo.InvariantCulture)), options, scene =>
        {
            TownDevout.Town own = book.In(scene)!;
            Town town = known.TryGetValue(scene, out Town? t) ? t : Of(scene)!;
            if (!TownLife.Settled(Context, scene)) faults.Add(scene + ": no settled town");
            if (own.Carpets.Count > 1) faults.Add(scene + ": more than one carpet");
            foreach (TownDevout.Carpet c in own.Carpets)
                if (town.CarpetFault(new PlacedSeat { X = c.X, Y = c.Y, Z = c.Z, Heading = c.Heading }, board.Seats(scene), own.People, true) is { Length: > 0 } fault) faults.Add($"{scene} {own.Name} at {c.X},{c.Z}: {fault}");
        });
        Assert.True(faults.IsEmpty, string.Join("\n", faults.Order()));
    }
}
