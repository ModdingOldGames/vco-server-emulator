using System.Collections.Concurrent;
using System.Globalization;
using System.Numerics;
using System.Text.Encodings.Web;
using System.Text.Json;
using OpenVCO.Formats.Actors;
using OpenVCO.Formats.Navigation;
using OpenVCO.Formats;
using OpenVCO.Formats.Scenes;
using VoyageCentury.Core.Data;
using VoyageCentury.Core.Population;
using VoyageCentury.Core.Sessions;
using Xunit;

namespace OpenVCO.Integration.Tests;

/// <summary>
/// Where the beggars, the monks at rest and the worshippers of the towns kneel and sit (data/game/devout.json, docs/city-life.md
/// "Beggars, monks and worshippers"). The same rules place them (OPENVCO_WRITE_DEVOUT=1, or a list of scenes) and check them:
/// at the side of a way people take, back to a wall, open ground before them, clear of people, doors, seats, boards and duty ways,
/// on settled ground, no way closed.
/// </summary>
public sealed partial class TownSeatPlacementTests
{
    /// <summary>Who should sit at the roadside, by scene.</summary>
    private static readonly Dictionary<int, string> Roadside = new()
    {
        [1001001] = "europe-a europe-b",
        [1001002] = "europe-c",
        [1003001] = "europe-b europe-c",
        [1004001] = "europe-c europe-a",
        [1007001] = "europe-a europe-b",
        [1007002] = "europe-c",
        [1008001] = "europe-b europe-c",
        [1010001] = "europe-a europe-b",
        [1011001] = "europe-a europe-b",
        [1012001] = "europe-b europe-c",
        [1012002] = "europe-a",
        [1016001] = "europe-c europe-a",
        [1016002] = "europe-b",
        [1018001] = "europe-a europe-b",
        [1022001] = "europe-b europe-c",
        [1022002] = "europe-a",
        [1024001] = "europe-c europe-a",
        [1024002] = "europe-b",
        [1026001] = "levant-a levant-b",
        [1026002] = "levant-c",
        [1030001] = "levant-a levant-b",
        [1030002] = "levant-c",
        [1032001] = "levant-c",
        [1032002] = "levant-c",
        [1033001] = "levant-a",
        [1034001] = "levant-b",
        [1034002] = "levant-c",
        [1035001] = "europe-b europe-c",
        [1035002] = "europe-a",
        [1036001] = "europe-a",
        [1037001] = "europe-b",
        [1038002] = "africa-a africa-b",
        [1039002] = "africa-a",
        [1040002] = "africa-a africa-b",
        [1041002] = "africa-b",
        [1042002] = "africa-a",
        [1043002] = "africa-b",
        [1044002] = "levant-a",
        [1045002] = "levant-a",
        [1046002] = "levant-c",
        [1047002] = "levant-b",
        [1048002] = "india-a india-b sit-sadhu",
        [1049002] = "india-a sit-theravada",
        [1050002] = "southeast-a sit-chinese",
        [1051002] = "southeast-b sit-chinese-b",
        [1052002] = "southeast-c sit-chinese",
        [1053002] = "china-a sit-chinese",
        [1054001] = "korea-a",
        [1055002] = "japan-a sit-japanese",
        [1056002] = "japan-b sit-japanese sit-japanese-b",
        [1057002] = "china-b sit-chinese-b",
        [1058001] = "china-a china-b sit-chinese sit-chinese-b",
    };

    /// <summary>Worshippers in the open, before what they turn to.</summary>
    private static readonly (int Scene, string Look, float X, float Z, float From, float To)[] Before =
    [
        (1018001, "church-woman", 55.2f, 34.5f, 1.5f, 5f), (1018001, "church-man", 55.2f, 34.5f, 1.5f, 5f),
        (1039002, "chapel-woman", 39f, -51.5f, 3f, 10f),
        (1050002, "temple-woman", 32f, -63f, 4f, 12f), (1050002, "temple-man-b", 32f, -63f, 4f, 12f),
        (1053002, "temple-woman", 10.5f, -18.7f, 4f, 9f), (1053002, "temple-man", 10.5f, -18.7f, 4f, 9f),
        (1055002, "shrine-woman", 5.3f, -46f, 2.5f, 8f),
        (1048002, "india-woman", -47f, 26.5f, 4f, 19f), (1048002, "india-man", -47f, 26.5f, 4f, 19f),
    ];

    /// <summary>The side their front looks to: worshippers kneel there, not round the corner.</summary>
    private static readonly Dictionary<int, Vector2> Fronts = new()
    {
        [1018001] = Vector2.Normalize(new Vector2(-0.67f, -0.74f)), [1039002] = Vector2.Normalize(new Vector2(-0.8f, 0.6f)), [1050002] = Vector2.Normalize(new Vector2(-0.7f, -0.7f)),
        [1053002] = new Vector2(-1, 0), [1055002] = new Vector2(0, 1), [1048002] = new Vector2(-1, 0),
    };

    /// <summary>Places chosen by hand: on the church steps of Genoa, at both ends, the way to the door between them free.</summary>
    private static readonly Dictionary<(int Scene, string Look), (float X, float Z)> Given = new()
    {
        [(1018001, "church-woman")] = (52.7f, 35.1f), [(1018001, "church-man")] = (56.6f, 31.1f),
    };

    private const float DevoutHalf = 0.36f, DevoutFromSeats = 2.5f, DevoutApart = 10f, DevoutFromPeople = 2.4f;

    private sealed partial class Town
    {
        /// <summary>Spots the pictures ruled out: before a painted door or window, in a passage.</summary>
        private static readonly (int Scene, float X, float Z)[] DevoutByEye =
        [
            (1001001, -112.57f, 51.7f), (1001001, -104.99f, 44f), (1003001, -28.23f, -5.9f), (1003002, -29.43f, 47.07f), (1004001, -31.66f, 29.1f),
            (1007002, -9.08f, -112.88f), (1010001, 46.6f, 48.3f), (1011002, -57.69f, -29.46f), (1012001, 92.29f, -8.46f), (1012001, 23.01f, 68.26f),
            (1016001, 74.37f, 34.06f), (1016002, 163.85f, -42.61f), (1018001, 59.75f, 5.14f), (1033002, 49.72f, -68.1f), (1034001, 81.32f, 37.19f),
            (1035001, -21.08f, -25.94f), (1037002, 1.56f, -50.16f), (1040002, -102.88f, 0.59f), (1041002, 1.65f, -30.49f), (1043002, -12.69f, -42.17f),
            (1046002, 15.82f, 21.19f), (1048002, -23.11f, 51.85f), (1050002, -65.59f, -36.76f), (1051002, 156.08f, -33.79f), (1055002, -19.5f, -38.19f),
            (1057002, -27.91f, 161.48f), (1058001, 17.81f, 37.86f), (1058001, 3.18f, 34.85f), (1011002, -54.44f, -34.31f), (1012001, 86.36f, -30.25f),
            (1035001, -83.44f, -82.87f), (1046002, -24.77f, 11.44f), (1057002, -7.62f, 161.98f), (1058001, 15.51f, 14.09f), (1055002, -2.5f, -43.36f),
            (1010001, 63.4f, 81.25f), (1026002, -32.8f, 73.24f),
        ];

        private static readonly ConcurrentDictionary<int, List<Vector3>> Grown = new();

        /// <summary>The roots of the tufts that would hide the knees or the bowl of somebody on the ground (MODELS/grass).</summary>
        private static List<Vector3> TallGrass(int scene) => Grown.GetOrAdd(scene, s =>
        {
            var locator = new ResourceLocator(Path.Combine(TestEnvironment.ClientPath, "resource"));
            GrassIni ini = GrassIni.Load(locator.Find(GrassIni.RelativePath)!);
            var tall = new List<Vector3>();
            foreach (SceneModelEntry entry in SceneDefinition.Load(locator.FindScene(s)!).Models.Where(m => string.Equals(m.Technique, "Grass", StringComparison.OrdinalIgnoreCase)))
            {
                if (locator.Find(GrassFile.RelativePathFor(entry.FileName)) is not { } path) continue;
                GrassType type = ini.Get(int.TryParse(entry.Section?.Get("grass"), out int kind) ? kind : 0);
                tall.AddRange(GrassFile.Load(path).Positions(type.BlockDist).Where(t => t.Tuft.Height(type) > 0.25f).Select(t => t.Position));
            }
            return tall;
        });

        public float FromWay(PlacedSeat at, float most)
        {
            for (float r = 0.5f; r < most; r += 0.5f) if (Near(Ways, at, 0, 0, r)) return r;
            return most;
        }

        /// <summary>What is wrong with somebody on the ground there ("" = nothing): the figure and what lies before it.</summary>
        public string DevoutFault(PlacedSeat at, bool roadside, IEnumerable<SeatPlace> seats, bool shape)
        {
            if (!Ground.Grid.IsWalkable(at.X, at.Z) && !roadside || !Ground.Reachable(at.X, at.Z)) return "unreachable";
            if (DevoutByEye.Any(b => b.Scene == Scene && Distance(b.X, b.Z, at.X, at.Z) < 3f) || ByEye.Any(b => b.Scene == Scene && Distance(b.X, b.Z, at.X, at.Z) < 2f)) return "ruled out by eye";
            if (Near(Ways, at, DevoutHalf, 0.7f, 0.9f) || Near(BoardWays, at, DevoutHalf, 0.7f, 0.9f)) return "way";
            if (roadside && FromWay(at, 7f) >= 7f) return "far from the road";
            if (Near(Duty, at, DevoutHalf, 0.7f, FromDuty)) return "duty way";
            foreach (NpcDefinition n in People)
            {
                if (Distance(n.X, n.Z, at.X, at.Z) < (n.Board.Length > 0 ? FromBoards + 0.4f : DevoutFromPeople)) return "people";
                double f = n.Facing * Math.PI / 1800;
                for (float d = 1; d <= 3.5f; d += 0.5f)
                    if (Distance(n.X + d * (float)Math.Sin(f), n.Z + d * (float)Math.Cos(f), at.X, at.Z) < 1.6f) return "before people";
            }
            if (Guards.Any(g => Distance(g.X, g.Z, at.X, at.Z) < 2.6f)) return "a guard's post";
            if (Doors.Any(d => Distance(d.X, d.Z, at.X, at.Z) < FromDoors + (d.Sail ? 2 : 0))) return "door";
            if (Arrivals.Any(d => Distance(d.X, d.Z, at.X, at.Z) < FromDoors)) return "arrival";
            if (Nodes.Any(d => Distance(d.X, d.Z, at.X, at.Z) < FromNodes)) return "gathering spot";
            if (seats.Any(s => Distance(s.X, s.Z, at.X, at.Z) < DevoutFromSeats || Distance(s.StandX, s.StandZ, at.X, at.Z) < 1.6f)) return "seat";
            if (MonsterZones.Covers(Zones, at.X, at.Z)) return "monsters";
            if (!shape) return "";
            foreach ((float right, float ahead) in new[] { (0f, 0f), (-0.3f, -0.2f), (0.3f, -0.2f), (-0.3f, 0.45f), (0.3f, 0.45f), (0f, 0.75f) })
            {
                Vector2 p = SeatProps.At(at, right, ahead);
                if (Shape.Surface(p.X, p.Y, at.Y) is not { } seen || MathF.Abs(seen - at.Y) > 0.05f) return "not level";
                if (ahead >= 0 && (Shape.Walk(p.X, p.Y, at.Y) is not { } walk || MathF.Abs(walk - at.Y) > 0.09f)) return "floor";
            }
            if (Shape.Crosses(at, -0.42f, 0.42f, -0.32f, 0.85f, 0.09f, 1.6f)) return "inside something";
            if (TallGrass(Scene).Count(t => MathF.Abs(t.Y - at.Y) < 0.6f && ToBox(at, 0.4f, 0.7f, t.X, t.Z) < 0.15f) > 1) return "in tall grass";
            if (roadside)
            {
                (float X, float Z) front = (at.X + 0.8f * MathF.Sin(at.Heading * MathF.PI / 1800), at.Z + 0.8f * MathF.Cos(at.Heading * MathF.PI / 1800));
                if (Ground.Body.ClearAhead(front.X, front.Z, at.Heading) < 3.4f) return "narrow";
                foreach (float right in new[] { -0.35f, 0f, 0.35f })
                {
                    Vector2 p = SeatProps.At(at, right, 0);
                    if (Shape.Sight(p.X, at.Y + 0.5f, p.Y, at.Heading + 1800, 1.4f) >= 1.4f) return "no wall behind";
                }
            }
            return Closes(at, DevoutHalf + 0.25f, 0.75f) ? "closes a way" : "";
        }
    }

    private static List<TownDevout.Person> PlaceDevout(Town town, IReadOnlyList<SeatPlace> seats)
    {
        var placed = new List<TownDevout.Person>();
        var cells = new List<(float X, float Z)>();
        for (int z = 0; z < town.Ground.Grid.Height; z++)
            for (int x = 0; x < town.Ground.Grid.Width; x++)
                if (town.Ground.Grid.IsOpen(x, z) && town.Ground.Grid.Center(x, z) is var c && town.Ground.Reachable(c.X, c.Z)) cells.Add(c);
        TownDevout.Person person(string look, PlacedSeat at) => new() { Look = look, X = at.X, Y = at.Y, Z = at.Z, Heading = at.Heading };
        foreach ((int _, string look, float tx, float tz, float from, float to) in Before.Where(b => b.Scene == town.Scene))
        {
            (float Score, PlacedSeat At)? best = null;
            bool given = Given.TryGetValue((town.Scene, look), out var spot);
            foreach ((float cx, float cz) in given ? [spot] : cells)
            {
                float d = Distance(cx, cz, tx, tz);
                if (d < from || d > to || !given && Vector2.Dot(new Vector2(cx - tx, cz - tz) / d, Fronts[town.Scene]) < 0.75f || placed.Any(p => Distance(p.X, p.Z, cx, cz) < 1.5f)) continue;
                if (town.Ground.FloorAt(cx, cz) is not { } rough || town.Shape.Surface(cx, cz, rough) is not { } y) continue;
                int heading = ((int)MathF.Round(MathF.Atan2(tx - cx, tz - cz) * 1800 / MathF.PI) + 3600) % 3600;
                var at = new PlacedSeat { X = MathF.Round(cx, 2), Y = MathF.Round(y, 2), Z = MathF.Round(cz, 2), Heading = heading };
                float score = -d - (placed.Count > 0 ? MathF.Abs(Distance(placed[^1].X, placed[^1].Z, cx, cz) - 2f) : 0);
                if (best != null && score <= best.Value.Score) continue;
                if (town.DevoutFault(at, false, seats, true).Length == 0) best = (score, at);
            }
            if (best != null) placed.Add(person(look, best.Value.At));
        }
        // what draws beggars and begging monks: churches and temples, gates, markets
        var draws = Before.Where(b => b.Scene == town.Scene).Select(b => (b.X, b.Z)).ToList();
        draws.AddRange(town.Doors.Where(d => !d.Sail).Select(d => (d.X, d.Z)));
        string[] shops = ["Item", "Tailor", "Merchant", "Trader", "Grocer", "Shop", "Bank", "Tavern", "Innkeeper", "Priest", "Missionary"];
        draws.AddRange(town.People.Where(n => n.Hidden.Length == 0 && shops.Any(s => n.Name.Contains(s, StringComparison.OrdinalIgnoreCase))).Select(n => (n.X, n.Z)));
        foreach (string look in (Roadside.GetValueOrDefault(town.Scene) ?? "").Split(' ', StringSplitOptions.RemoveEmptyEntries))
        {
            (float Score, PlacedSeat At)? best = null;
            foreach ((float cx, float cz) in cells)
            {
                if (placed.Any(p => Distance(p.X, p.Z, cx, cz) < DevoutApart)) continue;
                float draw = draws.Count == 0 ? 0 : draws.Min(d => Distance(d.X, d.Z, cx, cz));
                if (draw > 45 || town.Ground.FloorAt(cx, cz) is not { } rough || town.Shape.Walk(cx, cz, rough) is not { } floor) continue;
                for (int k = 0; k < 24; k++)
                {
                    int heading = k * 150;
                    float behind = heading + 1800, back = town.Shape.Sight(cx, floor + 0.5f, cz, behind, 1.6f);
                    if (back >= 1.6f) continue;
                    var at = new PlacedSeat { X = cx, Z = cz, Y = floor, Heading = heading };
                    Vector2 l = SeatProps.At(at, -0.4f, 0), r = SeatProps.At(at, 0.4f, 0);
                    float bl = town.Shape.Sight(l.X, floor + 0.5f, l.Y, behind, 1.8f), br = town.Shape.Sight(r.X, floor + 0.5f, r.Y, behind, 1.8f);
                    if (bl >= 1.8f || br >= 1.8f || MathF.Abs(bl - br) > 0.12f || MathF.Abs(town.Shape.Sight(cx, floor + 1.3f, cz, behind, 2f) - back) > 0.25f) continue;
                    Vector2 moved = SeatProps.At(at, 0, -(MathF.Min(back, MathF.Min(bl, br)) - 0.42f));
                    at.X = MathF.Round(moved.X, 2); at.Z = MathF.Round(moved.Y, 2);
                    if (town.Shape.Surface(at.X, at.Z, floor) is not { } seen) continue;
                    at.Y = MathF.Round(seen, 2);
                    float way = town.FromWay(at, 7f);
                    if (way >= 7f) continue;
                    float view = 0;
                    for (int i = -2; i <= 2; i++) view += town.Shape.Sight(at.X, at.Y + 1.2f, at.Z, heading + i * 180, 20f) / 5;
                    float score = view * 0.3f - way * 0.8f - draw * 0.15f;
                    if (best != null && score <= best.Value.Score) continue;
                    if (town.DevoutFault(at, true, seats, true).Length == 0) best = (score, at);
                }
            }
            if (best != null) placed.Add(person(look, best.Value.At));
        }
        return placed;
    }

    [Client070InstallFact]
    public void Worshippers_indoors_kneel_on_the_floor_and_face_altar_or_niche()
    {
        TownDevout.Book book = TownDevout.Load(TownDevout.FileOf(Settings));
        foreach (int scene in new[] { 1007006, 1016006, 1022006, 1024006, 1026006, 1030006 })
        {
            Assert.True(TownLife.Settled(Context, scene) || TownLife.PlaceOf(Context, scene, atSea: false) == "interior", scene + " " + TownLife.PlaceOf(Context, scene, atSea: false));
            var shape = new Geometry(Settings.ResourcePath!, scene);
            TownDevout.Town town = book.In(scene)!;
            Assert.InRange(town.People.Count, 2, 6);
            bool mosque = scene is 1026006 or 1030006;
            foreach (TownDevout.Person p in town.People)
            {
                Assert.Equal(900, p.Heading); // altar and prayer niche are both to the east (+X) in these halls
                string who = $"{scene} {p.Look} at {p.X},{p.Z}";
                Assert.True(shape.Surface(p.X, p.Z, p.Y) is { } floor && MathF.Abs(floor - p.Y) < 0.03f, $"{who}: floor {shape.Surface(p.X, p.Z, p.Y + 0.2f)}");
                Assert.True(MathF.Abs(p.Z) > 2.3f, who + ": in the middle way");
                Assert.False(shape.Crosses(new PlacedSeat { X = p.X, Y = p.Y, Z = p.Z, Heading = p.Heading }, -0.4f, 0.4f, -0.7f, 0.5f, 0.09f, 1.5f), who + ": in a pew");
                Assert.Equal("worshipper", book.Looks[p.Look].Kind);
                Assert.Equal(mosque, p.Look.StartsWith("mosque-", StringComparison.Ordinal));
                Assert.DoesNotContain(town.People, o => o != p && Distance(o.X, o.Z, p.X, p.Z) < 1.3f);
                Assert.DoesNotContain(Context.Data.Npcs.Values, n => n.Scene == scene && Distance(n.X, n.Z, p.X, p.Z) < 2.5f);
            }
        }
    }

    [Client070InstallFact]
    public void Beggars_monks_and_worshippers_keep_to_the_side_of_the_road()
    {
        string file = Path.Combine(TestEnvironment.RepositoryRoot, "data", "game", "devout.json");
        TownDevout.Book book = TownDevout.Load(file);
        SeatBoard board = SeatBoard.Of(Context);
        List<int> scenes = Roadside.Keys.Union(Before.Select(b => b.Scene)).Order().ToList();
        var known = new ConcurrentDictionary<int, Town>();
        if (Environment.GetEnvironmentVariable("OPENVCO_WRITE_DEVOUT") is { Length: > 0 } wanted)
        {
            var found = new ConcurrentDictionary<int, List<TownDevout.Person>>();
            Parallel.ForEach(wanted == "1" ? scenes : wanted.Split(',').Select(s => int.Parse(s, CultureInfo.InvariantCulture)).ToList(), new ParallelOptions { MaxDegreeOfParallelism = 6 }, scene =>
            {
                known[scene] = Of(scene)!;
                found[scene] = PlaceDevout(known[scene], board.Seats(scene));
            });
            foreach ((int scene, List<TownDevout.Person> people) in found) book.In(scene)!.People = people;
            foreach ((string scene, TownDevout.Town inside) in book.Scenes.Where(s => s.Key.EndsWith("006", StringComparison.Ordinal)))
            {
                var shape = new Geometry(Settings.ResourcePath!, int.Parse(scene, CultureInfo.InvariantCulture));
                foreach (TownDevout.Person p in inside.People) p.Y = MathF.Round(shape.Surface(p.X, p.Z, 0) ?? p.Y, 2);
            }
            File.WriteAllText(file, JsonSerializer.Serialize(book, new JsonSerializerOptions { WriteIndented = true, Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping }) + "\n");
        }
        var faults = new ConcurrentBag<string>();
        Parallel.ForEach(scenes, new ParallelOptions { MaxDegreeOfParallelism = 6 }, scene =>
        {
            TownDevout.Town own = book.In(scene)!;
            Town town = known.TryGetValue(scene, out Town? t) ? t : Of(scene)!;
            string missing = string.Join(' ', (Roadside.GetValueOrDefault(scene) ?? "").Split(' ', StringSplitOptions.RemoveEmptyEntries)
                .Concat(Before.Where(b => b.Scene == scene).Select(b => b.Look)).Where(l => own.People.All(p => p.Look != l)));
            if (missing.Length > 0) faults.Add($"{scene} {own.Name}: missing {missing}");
            foreach (TownDevout.Person p in own.People)
            {
                bool roadside = book.Looks[p.Look].Kind != "worshipper";
                var at = new PlacedSeat { X = p.X, Y = p.Y, Z = p.Z, Heading = p.Heading };
                if (town.DevoutFault(at, roadside, board.Seats(scene), true) is { Length: > 0 } fault) faults.Add($"{scene} {own.Name} {p.Look} at {p.X},{p.Z}: {fault}");
                if (own.People.Any(o => o != p && Distance(o.X, o.Z, p.X, p.Z) < (roadside && book.Looks[o.Look].Kind != "worshipper" ? DevoutApart - 1.5f : 1.4f))) faults.Add($"{scene} {own.Name} {p.Look}: too close to another");
            }
        });
        Assert.True(faults.IsEmpty, string.Join("\n", faults.Order()));
    }
}
