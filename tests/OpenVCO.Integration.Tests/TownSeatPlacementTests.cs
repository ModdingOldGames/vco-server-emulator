using System.Collections.Concurrent;
using System.Numerics;
using System.Text.Json;
using OpenVCO.Formats;
using OpenVCO.Formats.Models;
using OpenVCO.Formats.Navigation;
using OpenVCO.Formats.Scenes;
using VoyageCentury.Core.Configuration;
using VoyageCentury.Core.Data;
using VoyageCentury.Core.Population;
using VoyageCentury.Core.Sessions;
using Xunit;
using Xunit.Abstractions;

namespace OpenVCO.Integration.Tests;

/// <summary>
/// Where the benches, stools, stumps, logs and crates of the towns stand (data/game/seats.json, docs/city-life.md "Seats in the
/// open"). The same rules place them (run with OPENVCO_WRITE_SEATS=1 after a change of the towns) and check them: level ground
/// the arrivals reach, nothing of the scene through the seat or the sitter, a free floor in front, clear of people and what they
/// look at, doors, arrivals, boards, gathering spots, guard loops, carriers' ways and the ways Auto Navigate takes, and no way
/// round a seat closed by it.
/// </summary>
[Collection("server")]
public sealed partial class TownSeatPlacementTests
{
    private const float FromPeople = 1.7f, FromBoards = 3.2f, FromDoors = 4.5f, FromNodes = 4f, FromWays = 1.1f, FromWaysFree = 2f, FromDuty = 1.7f, Front = 3f, Apart = 9f;
    private const int LeastSeats = 6, MostSeats = 12;
    private readonly ServerFixture _fixture;
    private readonly ITestOutputHelper _output;

    public TownSeatPlacementTests(ServerFixture fixture, ITestOutputHelper output)
    {
        _fixture = fixture;
        _output = output;
    }

    private ServerContext Context => _fixture.Server!.Context;
    private EmulatorSettings Settings => _fixture.Server!.Settings;

    /// <summary>The visible triangles of a scene and its walk patch, in one-metre buckets.</summary>
    internal sealed class Geometry
    {
        private readonly List<(Vector3 A, Vector3 B, Vector3 C, bool Tree, string Skin)> _shown = [];
        private readonly List<(Vector3 A, Vector3 B, Vector3 C, bool Tree, string Skin)> _walk = [];
        private readonly Dictionary<(int, int), List<int>> _shownAt = [], _walkAt = [];

        public Geometry(string resourcePath, int scene)
        {
            var locator = new ResourceLocator(resourcePath);
            SceneDefinition definition = SceneDefinition.Load(locator.FindScene(scene)!);
            _sea = definition.IsSea;
            foreach (SceneModelEntry entry in definition.Models)
            {
                bool walk = ReferenceEquals(entry, definition.WalkPatch);
                if (!walk && !entry.Visible) continue;
                string technique = (entry.Technique ?? "").ToLowerInvariant(), file = (entry.FileName ?? "").ToLowerInvariant();
                if (!walk && (technique.Contains("water") || technique.Contains("sea") || technique.Contains("sky") || file.StartsWith("water") || file.StartsWith("sky") || file == "locator"))
                {
                    if (!technique.Contains("sky") && !file.StartsWith("sky", StringComparison.Ordinal) && file != "locator" && locator.FindSceneModel(entry) is { } wet) Wet(GmModel.Load(wet.Path));
                    continue;
                }
                if (locator.FindSceneModel(entry) is not { } found) continue;
                GmModel model = GmModel.Load(found.Path);
                bool tree = file.StartsWith("tree", StringComparison.Ordinal) || file.StartsWith("shu", StringComparison.Ordinal);
                foreach (GmObject obj in model.Objects)
                {
                    if (obj.BufferIndex < 0 || obj.BufferIndex >= model.Buffers.Length || !walk && !obj.IsVisible) continue;
                    Vector3[] p = model.Buffers[obj.BufferIndex].Positions;
                    int layer = obj.MaterialIndex >= 0 && obj.MaterialIndex < model.Materials.Length ? model.Materials[obj.MaterialIndex].DiffuseTexture : -1;
                    string skin = layer >= 0 && layer < model.Textures.Length ? Path.GetFileNameWithoutExtension(model.Textures[layer].Replace('\\', '/')).ToLowerInvariant() : "";
                    foreach ((int a, int b, int c) in model.ObjectTriangles(obj))
                        if (a < p.Length && b < p.Length && c < p.Length) Add(walk ? _walk : _shown, walk ? _walkAt : _shownAt, p[a], p[b], p[c], tree, skin);
                }
            }
        }

        private readonly List<(Vector3 A, Vector3 B, Vector3 C)> _water = [];
        /// <summary>A port by the sea: its level is 0 everywhere.</summary>
        private readonly bool _sea;

        private void Wet(GmModel model)
        {
            foreach (GmObject obj in model.Objects)
            {
                if (obj.BufferIndex < 0 || obj.BufferIndex >= model.Buffers.Length || !obj.IsVisible) continue;
                Vector3[] p = model.Buffers[obj.BufferIndex].Positions;
                foreach ((int a, int b, int c) in model.ObjectTriangles(obj))
                    if (a < p.Length && b < p.Length && c < p.Length) _water.Add((p[a], p[b], p[c]));
            }
        }

        /// <summary>The highest water under the point, not above the height.</summary>
        public float? Water(float x, float z, float below)
        {
            float? best = _sea && below >= 0 ? 0f : null;
            foreach ((Vector3 a, Vector3 b, Vector3 c) in _water)
                if (Height(a, b, c, x, z) is { } y && y <= below && (best == null || y > best)) best = y;
            return best;
        }

        /// <summary>The first thing of the scene under the point, within a drop.</summary>
        public float? Under(float x, float z, float below, float drop) => Top(_shown, _shownAt, x, z, below - drop, below);

        private static void Add(List<(Vector3, Vector3, Vector3, bool, string)> list, Dictionary<(int, int), List<int>> at, Vector3 a, Vector3 b, Vector3 c, bool tree, string skin)
        {
            int index = list.Count;
            list.Add((a, b, c, tree, skin));
            Vector3 lo = Vector3.Min(a, Vector3.Min(b, c)), hi = Vector3.Max(a, Vector3.Max(b, c));
            if ((hi.X - lo.X) * (hi.Z - lo.Z) > 40000f) return;
            for (int x = (int)MathF.Floor(lo.X); x <= (int)MathF.Floor(hi.X); x++)
                for (int z = (int)MathF.Floor(lo.Z); z <= (int)MathF.Floor(hi.Z); z++)
                {
                    if (!at.TryGetValue((x, z), out List<int>? cell)) at[(x, z)] = cell = [];
                    cell.Add(index);
                }
        }

        private static float? Height(Vector3 a, Vector3 b, Vector3 c, float x, float z)
        {
            float d = (b.Z - c.Z) * (a.X - c.X) + (c.X - b.X) * (a.Z - c.Z);
            if (MathF.Abs(d) < 1e-7f) return null;
            float u = ((b.Z - c.Z) * (x - c.X) + (c.X - b.X) * (z - c.Z)) / d, v = ((c.Z - a.Z) * (x - c.X) + (a.X - c.X) * (z - c.Z)) / d;
            return u < -1e-4f || v < -1e-4f || u + v > 1.0001f ? null : u * a.Y + v * b.Y + (1 - u - v) * c.Y;
        }

        private float? Top(List<(Vector3 A, Vector3 B, Vector3 C, bool Tree, string Skin)> list, Dictionary<(int, int), List<int>> at, float x, float z, float low, float high)
        {
            float? best = null;
            if (at.TryGetValue(((int)MathF.Floor(x), (int)MathF.Floor(z)), out List<int>? cell))
                foreach (int i in cell)
                    if (Height(list[i].A, list[i].B, list[i].C, x, z) is { } y && y >= low && y <= high && (best == null || y > best)) best = y;
            return best;
        }

        /// <summary>The highest walk patch at the point, at any height (where the client sets an object down).</summary>
        public float? Floor(float x, float z) => Top(_walk, _walkAt, x, z, float.MinValue, float.MaxValue);

        /// <summary>The walk patch under the point (what people stand on).</summary>
        public float? Walk(float x, float z, float near) => Top(_walk, _walkAt, x, z, near - 1.5f, near + 1.5f);

        /// <summary>The floor by the nearer of the two boards.</summary>
        public float Near(float x, float z, BountyBoardSpot[] boards)
        {
            BountyBoardSpot board = boards.MinBy(b => Distance(b.X, b.Z, x, z))!;
            double a = board.Facing * Math.PI / 1800;
            for (float ahead = 0.6f; ahead <= 3; ahead += 0.3f)
                if (Walk(board.X + ahead * (float)Math.Sin(a), board.Z + ahead * (float)Math.Cos(a), board.Y - (board.Wall ? 0.6f : 0)) is { } floor) return floor;
            return board.Y;
        }

        /// <summary>The ground one sees at the point.</summary>
        public float? Surface(float x, float z, float near) => Top(_shown, _shownAt, x, z, near - 0.5f, near + 0.3f);

        /// <summary>The texture of the ground one sees at the point (file name without extension), "" without any.</summary>
        public string Skin(float x, float z, float near)
        {
            (float Y, string Skin) best = (float.MinValue, "");
            if (_shownAt.TryGetValue(((int)MathF.Floor(x), (int)MathF.Floor(z)), out List<int>? cell))
                foreach (int i in cell)
                    if (Height(_shown[i].A, _shown[i].B, _shown[i].C, x, z) is { } y && y >= near - 0.5f && y <= near + 0.3f && y > best.Y) best = (y, _shown[i].Skin);
            return best.Skin;
        }

        /// <summary>Whether anything of the scene comes into a box standing at the point, turned by the heading (local x right, z ahead).</summary>
        public bool Crosses(PlacedSeat at, float x0, float x1, float z0, float z1, float y0, float y1)
        {
            float reach = MathF.Max(MathF.Max(MathF.Abs(x0), MathF.Abs(x1)), MathF.Max(MathF.Abs(z0), MathF.Abs(z1))) * 1.42f;
            double a = at.Heading * Math.PI / 1800;
            float sin = (float)Math.Sin(a), cos = (float)Math.Cos(a);
            Vector3 local(Vector3 p) { float dx = p.X - at.X, dz = p.Z - at.Z; return new Vector3(dx * cos - dz * sin, p.Y - at.Y, dx * sin + dz * cos); }
            var seen = new HashSet<int>();
            for (int x = (int)MathF.Floor(at.X - reach); x <= (int)MathF.Floor(at.X + reach); x++)
                for (int z = (int)MathF.Floor(at.Z - reach); z <= (int)MathF.Floor(at.Z + reach); z++)
                {
                    if (!_shownAt.TryGetValue((x, z), out List<int>? cell)) continue;
                    foreach (int i in cell)
                    {
                        if (!seen.Add(i)) continue;
                        var poly = new List<Vector3> { local(_shown[i].A), local(_shown[i].B), local(_shown[i].C) };
                        poly = Clip(poly, Vector3.UnitX, x0); poly = Clip(poly, -Vector3.UnitX, -x1);
                        poly = Clip(poly, Vector3.UnitZ, z0); poly = Clip(poly, -Vector3.UnitZ, -z1);
                        poly = Clip(poly, Vector3.UnitY, y0); poly = Clip(poly, -Vector3.UnitY, -y1);
                        if (poly.Count > 0) return true;
                    }
                }
            return false;
        }

        private static List<Vector3> Clip(List<Vector3> poly, Vector3 normal, float at)
        {
            var kept = new List<Vector3>();
            for (int i = 0; i < poly.Count; i++)
            {
                Vector3 p = poly[i], q = poly[(i + 1) % poly.Count];
                float dp = Vector3.Dot(p, normal) - at, dq = Vector3.Dot(q, normal) - at;
                if (dp >= 0) kept.Add(p);
                if (dp >= 0 != dq >= 0) kept.Add(p + (q - p) * (dp / (dp - dq)));
            }
            return kept;
        }

        /// <summary>How far one sees from the point along the heading (m, at most max).</summary>
        public float Sight(float x, float y, float z, float heading, float max)
        {
            double a = heading * Math.PI / 1800;
            var dir = new Vector3((float)Math.Sin(a), 0, (float)Math.Cos(a));
            var from = new Vector3(x, y, z);
            var seen = new HashSet<int>();
            float best = max;
            for (float d = 0; d <= best + 0.5f; d += 0.45f)
                if (_shownAt.TryGetValue(((int)MathF.Floor(x + dir.X * d), (int)MathF.Floor(z + dir.Z * d)), out List<int>? cell))
                    foreach (int i in cell)
                        if (seen.Add(i) && Hit(from, dir, _shown[i].A, _shown[i].B, _shown[i].C) is { } t && t < best) best = t;
            return best;
        }

        private static float? Hit(Vector3 from, Vector3 dir, Vector3 a, Vector3 b, Vector3 c)
        {
            Vector3 e1 = b - a, e2 = c - a, p = Vector3.Cross(dir, e2);
            float det = Vector3.Dot(e1, p);
            if (MathF.Abs(det) < 1e-8f) return null;
            Vector3 s = from - a, q = Vector3.Cross(s, e1);
            float u = Vector3.Dot(s, p) / det, v = Vector3.Dot(dir, q) / det, t = Vector3.Dot(e2, q) / det;
            return u < 0 || v < 0 || u + v > 1 || t < 0.01f ? null : t;
        }

        /// <summary>A tree stands within the distance: wood at breast height with leaves above it.</summary>
        public bool TreeNear(float x, float z, float floor, float within)
        {
            for (int cx = (int)MathF.Floor(x - within); cx <= (int)MathF.Floor(x + within); cx++)
                for (int cz = (int)MathF.Floor(z - within); cz <= (int)MathF.Floor(z + within); cz++)
                {
                    if (!_shownAt.TryGetValue((cx, cz), out List<int>? cell)) continue;
                    bool trunk = false, crown = false;
                    foreach (int i in cell)
                    {
                        if (!_shown[i].Tree) continue;
                        float lo = MathF.Min(_shown[i].A.Y, MathF.Min(_shown[i].B.Y, _shown[i].C.Y)) - floor, hi = MathF.Max(_shown[i].A.Y, MathF.Max(_shown[i].B.Y, _shown[i].C.Y)) - floor;
                        trunk |= lo < 1.2f && hi > 1.5f;
                        crown |= hi > 3f;
                    }
                    if (trunk && crown) return true;
                }
            return false;
        }
    }

    private static float Distance(float ax, float az, float bx, float bz) => MathF.Sqrt((ax - bx) * (ax - bx) + (az - bz) * (az - bz));

    /// <summary>A town as the placement sees it.</summary>
    private sealed partial class Town
    {
        public required int Scene { get; init; }
        public required string Place { get; init; }
        public required string Culture { get; init; }
        public required SpawnGround Ground { get; init; }
        public required Geometry Shape { get; init; }
        public required List<NpcDefinition> People { get; init; }
        /// <summary>Guards who hold a post (they are monsters to the server, not NPCs).</summary>
        public List<(float X, float Z)> Guards { get; init; } = [];
        public required List<SceneLink> Doors { get; init; }
        public required List<(float X, float Z)> Arrivals { get; init; }
        public required List<(float X, float Z)> Nodes { get; init; }
        public required IReadOnlyList<MonsterZones.Zone> Zones { get; init; }
        /// <summary>Points along the ways Auto Navigate takes, and along the guard loops and carriers' ways.</summary>
        public required HashSet<(int, int)> Ways { get; init; }
        public required HashSet<(int, int)> Duty { get; init; }
        /// <summary>The last stretch of these goes to the notice boards, past what stands beside them.</summary>
        public required HashSet<(int, int)> BoardWays { get; init; }

        /// <summary>Points per metre the ways are kept at.</summary>
        public const float Step = 0.25f;

        private static bool Near(HashSet<(int, int)> points, PlacedSeat at, float halfWidth, float halfDepth, float within)
        {
            float reach = MathF.Sqrt(halfWidth * halfWidth + halfDepth * halfDepth) + within;
            int r = (int)MathF.Ceiling(reach / Step);
            int cx = (int)MathF.Round(at.X / Step), cz = (int)MathF.Round(at.Z / Step);
            for (int dz = -r; dz <= r; dz++)
                for (int dx = -r; dx <= r; dx++)
                    if (points.Contains((cx + dx, cz + dz)) && ToBox(at, halfWidth, halfDepth, (cx + dx) * Step, (cz + dz) * Step) < within) return true;
            return false;
        }

        /// <summary>Distance (m) from a point to the seat's footprint.</summary>
        public static float ToBox(PlacedSeat at, float halfWidth, float halfDepth, float x, float z)
        {
            double a = at.Heading * Math.PI / 1800;
            float sin = (float)Math.Sin(a), cos = (float)Math.Cos(a), dx = x - at.X, dz = z - at.Z;
            float right = MathF.Max(0, MathF.Abs(dx * cos - dz * sin) - halfWidth), ahead = MathF.Max(0, MathF.Abs(dx * sin + dz * cos) - halfDepth);
            return MathF.Sqrt(right * right + ahead * ahead);
        }

        /// <summary>What is wrong with a seat put down there ("" = nothing).</summary>
        public string Fault(PlacedSeat at, bool byBoard = false) => QuickFault(at, byBoard) is { Length: > 0 } quick ? quick : ShapeFault(at, byBoard);

        /// <summary>Spots the pictures of every seat ruled out: before a door or window that is only painted on the wall, on a landing.</summary>
        private static readonly (int Scene, float X, float Z)[] ByEye =
        {
            (1001002, -37.58f, -58.9f), (1001002, 16.77f, -197f),
            (1003001, -15f, -56.1f), (1004001, 60f, -98.1f), (1007001, -9.35f, -105.1f), (1007001, 27.27f, -138.24f),
            (1012001, 58.6f, 96.8f), (1012002, 106.78f, -74.76f), (1016001, 15.45f, -12.84f),
            (1022001, -21.6f, -30.9f), (1022002, -12.24f, 57.16f), (1022002, -88.66f, 88.16f), (1022002, -12.24f, 48.16f), (1022002, -12.24f, 52.16f), (1022002, -9.59f, 63.25f),
            (1007001, -27.4f, -101.7f), (1012001, 53.4f, 116.5f), (1049002, 88.17f, -413.14f), (1051002, 69.48f, -100.79f), (1058001, 26.06f, 64.93f), (1007001, -29.25f, -99.15f), (1012001, 44.97f, 104f), (1022002, -60.06f, 48.16f),
            (1022002, -51.13f, 47.12f), (1034002, -50.74f, -153.9f), (1049002, 99.17f, -405.14f), (1051002, 61.48f, -93.79f), (1058001, 16.46f, 13.92f), (1007001, -16.48f, -106.27f), (1034002, -60.74f, -154.9f),
            (1010001, 29.27f, 87.72f), (1010001, 18.43f, 12.82f), (1010001, -3.57f, 51.21f),
            (1016001, 19.86f, -17.17f), (1016001, 9.5f, -6.79f), (1016001, 12.45f, -9.84f),
            (1016002, 32.64f, 12.03f),
            (1033001, -20.13f, 28.44f), (1033001, 26.6f, 51.12f),
            (1033002, 56.75f, -72.06f),
            (1038002, -5.74f, 41.5f),
            (1050002, 5.35f, 6.13f),
            (1051002, 58.48f, -58.05f),
            (1053002, -3.1f, 28.63f), (1053002, -9.25f, 26.7f), (1053002, -8.9f, 21.7f),
            (1054001, -11.24f, -39.64f),
            (1055002, 31.67f, -15.19f),
            (1056002, -75.6f, 83.62f), (1056002, -76.63f, 89.62f), (1056002, -76.63f, 93.62f), (1056002, -22.44f, 158.13f),
            (1603001, 3.86f, 37.56f), (1603001, 7.86f, 37.56f), (1603001, 30.01f, 5.65f),
            (1603012, -29.25f, -47.74f),
        };

        /// <summary>The ground textures of the towns that are grass, earth, sand or snow (looked at one by one); all others are paving or boards.</summary>
        private static readonly HashSet<string> SoftGround =
        [
            "qingmeidi", "hlfdi01", "dqdimian01", "dimianmzl", "mjddi", "xlg00001", "105200230001", "qingice003", "groud", "zzzzzssss", "dny00003", "sbl0001", "asapy",
            "sand_l_256", "assd001", "assd002", "assd003", "assd004", "assd006", "assd007", "lkywk001", "lkywk002", "lkywk003", "lkywkmt007", "lkywkmt008", "lkywkmt009", "lkywkmt011",
            "brmap", "bsl", "lspms00005", "qingmeizhou002", "1037002001", "adm", "1045002", "1046002", "wl027", "wl028", "wl042", "13006o", "satan1", "132", "edwf", "aljl0007",
            "di01", "di02", "di03", "ays004", "ays009", "ays023", "aysyd01", "qingao052", "qingao053", "qingao054", "mahsd6", "ffh2", "yd024", "yd037", "343", "floor4442", "230", "qingma004",
            "mt", "tj005", "tj006", "sd017", "sert", "dimian", "grass_path1", "023s",
        ];

        /// <summary>Tree stumps and logs lie where trees grow.</summary>
        private static bool Natural(string prop) => prop.StartsWith("stump", StringComparison.Ordinal) || prop == "log";

        /// <summary>Soft ground under the whole seat.</summary>
        public bool Soft(PlacedSeat at)
        {
            SeatProp prop = SeatProps.Of(at.Prop)!;
            float hw = prop.Width / 2 + 0.15f, hd = prop.Depth / 2 + 0.15f;
            return new[] { (0f, 0f), (-hw, -hd), (hw, -hd), (-hw, hd), (hw, hd) }.All(c =>
            {
                Vector2 p = SeatProps.At(at, c.Item1, c.Item2);
                return SoftGround.Contains(Shape.Skin(p.X, p.Y, at.Y));
            });
        }

        /// <summary>A wall, fence or trunk close behind the seat.</summary>
        private bool Leans(PlacedSeat at)
            => new[] { 1800, 1500, 2100 }.Any(turn => Shape.Sight(at.X, at.Y + 0.4f, at.Z, at.Heading + turn, 2f) < SeatProps.Of(at.Prop)!.Depth / 2 + 0.6f);

        /// <summary>Whether a seat of its kind belongs on this ground: stumps and logs on grass or earth, never on paving; on paving everything else
        /// stands against something or right beside a seat that does; what stands free keeps well off the ways.</summary>
        public string GroundFault(PlacedSeat at, IEnumerable<PlacedSeat> others)
        {
            SeatProp prop = SeatProps.Of(at.Prop)!;
            bool soft = Soft(at);
            if (Natural(at.Prop) && !soft) return "stump or log on paving (" + Shape.Skin(at.X, at.Z, at.Y) + ")";
            if (!Natural(at.Prop) && (Leans(at) || others.Any(o => o != at && !Natural(o.Prop) && Distance(o.X, o.Z, at.X, at.Z) < (prop.Width + SeatProps.Of(o.Prop)!.Width) / 2 + 1.4f && Leans(o)))) return "";
            if (!soft) return "stands free on paving";
            return Near(Ways, at, prop.Width / 2, prop.Depth / 2, FromWaysFree) ? "stands free by a way" : "";
        }

        /// <summary>The cheap half: ways, people, doors. What was put beside a notice board by hand may stand close to that board.</summary>
        public string QuickFault(PlacedSeat at, bool byBoard = false)
        {
            SeatProp prop = SeatProps.Of(at.Prop)!;
            float hw = prop.Width / 2, hd = prop.Depth / 2;
            // set against the wall under a board it may stand where nobody can walk anyway
            if (!byBoard && (!Ground.Grid.IsWalkable(at.X, at.Z) || !Ground.Reachable(at.X, at.Z))) return "unreachable";
            if (ByEye.Any(b => b.Scene == Scene && Distance(b.X, b.Z, at.X, at.Z) < 3f)) return "ruled out by eye";
            if (Near(Ways, at, hw, hd, byBoard ? 0.45f : FromWays)) return "way";
            if (!byBoard && Near(BoardWays, at, hw, hd, FromWays)) return "way to a board";
            if (Near(Duty, at, hw, hd, FromDuty)) return "duty way";
            foreach (NpcDefinition n in People)
            {
                if (byBoard && n.Board.Length > 0) continue;
                if (ToBox(at, hw, hd, n.X, n.Z) < (n.Board.Length > 0 ? FromBoards : FromPeople)) return "people";
                double f = n.Facing * Math.PI / 1800;
                for (float d = 1; d <= 3; d++)
                    if (ToBox(at, hw, hd, n.X + d * (float)Math.Sin(f), n.Z + d * (float)Math.Cos(f)) < 1.2f) return "before people";
            }
            if (Doors.Any(d => ToBox(at, hw, hd, d.X, d.Z) < FromDoors + (d.Sail ? 2 : 0))) return "door";
            if (Arrivals.Any(d => ToBox(at, hw, hd, d.X, d.Z) < FromDoors)) return "arrival";
            if (Nodes.Any(d => ToBox(at, hw, hd, d.X, d.Z) < FromNodes)) return "gathering spot";
            return MonsterZones.Covers(Zones, at.X, at.Z) ? "monsters" : "";
        }

        /// <summary>The dear half: level ground, nothing through it, room for the sitter, no way closed.</summary>
        public string ShapeFault(PlacedSeat at, bool byBoard = false)
        {
            SeatProp prop = SeatProps.Of(at.Prop)!;
            float hw = prop.Width / 2, hd = prop.Depth / 2;
            // level: what one sees and what one stands on agree under the whole seat and the sitter's feet
            foreach ((float right, float ahead) in new[] { (0f, 0f), (-hw, -hd), (hw, -hd), (-hw, hd), (hw, hd), (0f, prop.Forward + 0.5f), (0f, prop.Forward + SeatProps.StandAhead) })
            {
                Vector2 p = SeatProps.At(at, right, ahead);
                if (Shape.Surface(p.X, p.Y, at.Y) is not { } seen || MathF.Abs(seen - at.Y) > 0.06f) return "not level";
                if (!byBoard && ahead >= 0 && (Shape.Walk(p.X, p.Y, at.Y) is not { } walk || MathF.Abs(walk - at.Y) > 0.08f)) return "floor";
            }
            if (Shape.Crosses(at, -hw - 0.03f, hw + 0.03f, -hd - 0.02f, hd + 0.03f, 0.09f, prop.Height)) return "inside something";
            foreach (float right in prop.Places)
                if (Shape.Crosses(at, right - 0.3f, right + 0.3f, prop.Forward - 0.22f, prop.Forward + 0.95f, prop.Rise + 0.05f, 1.75f)
                    || Shape.Crosses(at, right - 0.3f, right + 0.3f, hd + 0.04f, prop.Forward + 0.95f, 0.12f, 1.75f)) return "no room to sit";
            foreach (SeatPlace place in SeatProps.Places(at))
            {
                if (byBoard) continue;
                if (!Ground.Grid.IsWalkable(place.StandX, place.StandZ) || !Ground.Reachable(place.StandX, place.StandZ)) return "no way to it";
                if (Ground.Body.ClearAhead(place.StandX, place.StandZ, at.Heading) < Front) return "narrow";
            }
            return Closes(at, hw + 0.3f, hd + 0.3f) ? "closes a way" : "";
        }

        /// <summary>Whether the ground round the seat falls apart when nobody walks where it stands.</summary>
        private bool Closes(PlacedSeat at, float halfWidth, float halfDepth)
        {
            NavGrid grid = Ground.Grid;
            var (cx, cz) = grid.Cell(at.X, at.Z);
            int r = (int)MathF.Ceiling(6 / grid.CellSize);
            bool open(int x, int z)
            {
                if (Math.Abs(x - cx) > r || Math.Abs(z - cz) > r || !grid.IsOpen(x, z)) return false;
                (float px, float pz) = grid.Center(x, z);
                return ToBox(at, halfWidth, halfDepth, px, pz) > 0;
            }
            int regions(Func<int, int, bool> free)
            {
                var seen = new HashSet<(int, int)>();
                int count = 0;
                for (int z = cz - r; z <= cz + r; z++)
                    for (int x = cx - r; x <= cx + r; x++)
                    {
                        if (!free(x, z) || !seen.Add((x, z))) continue;
                        int size = 0;
                        var queue = new Queue<(int X, int Z)>([(x, z)]);
                        while (queue.Count > 0)
                        {
                            var (qx, qz) = queue.Dequeue();
                            size++;
                            foreach ((int nx, int nz) in new[] { (qx - 1, qz), (qx + 1, qz), (qx, qz - 1), (qx, qz + 1) })
                                if (free(nx, nz) && seen.Add((nx, nz))) queue.Enqueue((nx, nz));
                        }
                        if (size * grid.CellSize * grid.CellSize >= 3f) count++;
                    }
                return count;
            }
            return regions(open) > regions((x, z) => Math.Abs(x - cx) <= r && Math.Abs(z - cz) <= r && grid.IsOpen(x, z));
        }
    }

    private List<int> Towns()
        => GeneratedContent.SceneSummaries(Settings).Keys.Where(s => TownLife.PlaceOf(Context, s, atSea: false) is "city" or "dock").Order().ToList();

    private Town? Of(int scene)
    {
        SpawnGround? ground = MonsterGround.Of(Settings, scene);
        if (ground == null) return null;
        string place = TownLife.PlaceOf(Context, scene, atSea: false);
        List<NpcDefinition> people = Context.Data.Npcs.Values.Where(n => n.Scene == scene).OrderBy(n => n.Id).ToList();
        List<SceneLink> doors = SceneLinks.Load(Settings).InScene(scene).ToList();
        List<(float X, float Z)> arrivals = MonsterGround.Entries(Settings, scene);
        HashSet<(int, int)> ways = [], duty = [], boardWays = [];
        void along(HashSet<(int, int)> into, float ax, float az, float bx, float bz)
        {
            float length = MathF.Max(0.01f, Distance(ax, az, bx, bz));
            for (float s = 0; s <= length; s += Town.Step) into.Add(((int)MathF.Round((ax + (bx - ax) * s / length) / Town.Step), (int)MathF.Round((az + (bz - az) * s / length) / Town.Step)));
        }
        void walk(HashSet<(int, int)> into, float ax, float az, float bx, float bz)
        {
            if (ground.Grid.FindPath(ax, az, bx, bz) is not { } path) return;
            (float X, float Z) last = (ax, az);
            foreach ((float X, float Z) next in path) { along(into, last.X, last.Z, next.X, next.Z); last = next; }
        }
        // Auto Navigate: from where one comes in to everybody and to every way out
        var starts = new List<(float X, float Z)>();
        foreach ((float X, float Z) at in arrivals) if (starts.All(s => Distance(s.X, s.Z, at.X, at.Z) > 8)) starts.Add(at);
        foreach ((float X, float Z) from in starts.Take(5))
        {
            foreach (NpcDefinition n in people) walk(n.Board.Length > 0 ? boardWays : ways, from.X, from.Z, n.X, n.Z);
            foreach (SceneLink d in doors) walk(ways, from.X, from.Z, d.X, d.Z);
        }
        foreach (PatrolRoute route in Context.Data.Monsters.Values.Where(m => m.Scene == scene && m.Patrol != null).Select(m => m.Patrol!).Distinct())
            for (float s = 0; s < route.Length; s += Town.Step) { (float x, float z) = route.Position(s); duty.Add(((int)MathF.Round(x / Town.Step), (int)MathF.Round(z / Town.Step))); }
        foreach (NpcDefinition from in people.Where(n => n.Name.Contains("Docker") || n.Name.Contains("Warehouse") || n.Name == "Trader"))
            foreach (SceneLink gate in doors.Where(d => TownCarrierRouteTests.GateRank(d.Name, place == "city") > 0)) walk(duty, from.X, from.Z, gate.X, gate.Z);
        return new Town
        {
            Scene = scene, Place = place, Culture = TownLife.CultureOf(Context, scene), Ground = ground, Shape = new Geometry(Settings.ResourcePath!, scene),
            Guards = Context.Data.Monsters.Values.Where(m => m.Scene == scene && m.Guard && m.Patrol == null).Select(m => (m.X, m.Z)).ToList(),
            People = people, Doors = doors, Arrivals = arrivals, Ways = ways, Duty = duty, BoardWays = boardWays,
            Nodes = GameplayData.For(Settings).Nodes.Where(n => n.Scene == scene).Select(n => (n.X, n.Z)).ToList(), Zones = MonsterZones.Of(Context.Data, scene),
        };
    }

    // ---- placing --------------------------------------------------------------------------------------------------------------

    private sealed record Style(string[] Benches, string[] Stools);

    private static Style StyleOf(string culture) => culture switch
    {
        "ottoman" or "maghreb" or "arabia" => new(["bench-pine", "bench-dark"], ["stool-turned", "stone-plinth"]),
        "africa" => new(["bench-dark", "log"], ["stool-turned"]),
        "india" => new(["bench-dark", "bench-pine"], ["stool-turned"]),
        "southeast" => new(["bench-low", "bench-plank"], ["stool-turned"]),
        "china" => new(["bench-red", "bench-low"], ["stool-red"]),
        "korea" => new(["bench-plank", "bench-low"], ["stool-red"]),
        "japan" => new(["bench-low", "bench-plank"], ["stool-red"]),
        _ => new(["bench-back", "bench-trestle"], ["chair", "stone-plinth"]),
    };

    private enum Spot { Wall, Open, Tree }

    /// <summary>One thing the town should get: which seats, by whom, how.</summary>
    private sealed record Wish(string[] Props, string[] Names, Spot Spot, float From, float To, string Second = "");

    private static List<Wish> Wishes(Town town)
    {
        Style style = StyleOf(town.Culture);
        string[] shops = ["Item", "Weapon", "Armor", "Armour", "Jewel", "Tailor", "Merchant", "Trader", "Grocer", "Shop"];
        string[] works = ["Blacksmith", "Carpenter", "Tutor", "Shipyard", "Craft"];
        string[] square = ["Bank", "Guild", "Governor", "Warehouse", "Trader", "Auction", ""];
        return town.Place == "dock"
            ?
            [
                new([ "crate-long" ], ["Docker", "Warehouse"], Spot.Wall, 3, 26, "crate"),
                new([ style.Benches[0] ], [""], Spot.Wall, 3, 40),
                new([ "log" ], ["Shipyard", "Docker"], Spot.Open, 4, 30, "stump-a"),
                new([ "barrel" ], ["Docker", "Shipyard", "Warehouse"], Spot.Wall, 3, 30, "crate-small"),
                new([ "stump-b", "stump-a" ], [""], Spot.Tree, 2, 60),
                new([ style.Benches[1] ], [""], Spot.Open, 3, 45),
                new([ "crate" ], [""], Spot.Wall, 3, 60, "barrel"),
                new([ "crate-long" ], [""], Spot.Wall, 3, 80),
                new([ "crate-small" ], [""], Spot.Open, 3, 80, "crate"),
                new([ style.Benches[1] ], [""], Spot.Wall, 3, 80),
                new([ "crate" ], [""], Spot.Wall, 3, 80, "crate-small"),
            ]
            :
            [
                new([ style.Benches[0] ], square, Spot.Wall, 3, 30),
                new([ style.Stools[0] ], ["Tavern", "Innkeeper", "Bartender", .. shops], Spot.Wall, 2, 14, style.Stools[0]),
                new([ style.Benches[1] ], ["Guild", "Bank", "Tutor", ""], Spot.Wall, 3, 36),
                new([ "stump-a", "stump-b" ], [""], Spot.Tree, 2, 70),
                new([ style.Stools[^1] ], [.. works, .. shops], Spot.Wall, 2, 16),
                new([ style.Benches[0] ], [""], Spot.Open, 4, 70),
                new([ "log" ], [""], Spot.Tree, 2, 80),
                new([ "crate" ], ["Warehouse", .. shops], Spot.Wall, 2, 24, "barrel"),
                new([ style.Benches[1] ], [""], Spot.Wall, 3, 90),
                new([ style.Stools[0] ], [""], Spot.Wall, 3, 90, style.Stools[^1]),
                new([ style.Benches[1] ], [""], Spot.Wall, 3, 90),
                new([ style.Stools[0] ], [""], Spot.Wall, 3, 90, style.Stools[0]),
            ];
    }

    /// <summary>What was put beside the notice boards by hand (bounty-boards.json "Beside"), on the ground one sees there.</summary>
    private static List<PlacedSeat> BesideBoards(Town town, BountyBoardCity? city)
        => (city?.Beside ?? []).Select(b =>
        {
            float rough = town.Shape.Near(b.X, b.Z, [city!.Combat, city.Crafting]);
            return new PlacedSeat { Prop = b.Prop, X = b.X, Z = b.Z, Y = MathF.Round(town.Shape.Surface(b.X, b.Z, rough) ?? rough, 2), Heading = b.Facing };
        }).ToList();

    private static List<PlacedSeat> Place(Town town, BountyBoardCity? city, List<PlacedSeat> keep)
    {
        List<PlacedSeat> placed = BesideBoards(town, city);
        // what stands well stays where it is
        placed.AddRange(keep.Where(k => placed.All(b => Distance(b.X, b.Z, k.X, k.Z) > 0.05f)).ToList());
        var kept = keep.Select(k => k.Prop).ToList();
        int seats = placed.Sum(p => SeatProps.Of(p.Prop)!.Places.Length);
        // by size: six seats in a small place, twelve in one with a hectare of streets
        int target = Math.Clamp((int)MathF.Round(LeastSeats + town.Ground.ReachableCells * town.Ground.Grid.CellSize * town.Ground.Grid.CellSize / 1500f), LeastSeats, MostSeats);
        var cells = new List<(float X, float Z)>();
        for (int z = 0; z < town.Ground.Grid.Height; z++)
            for (int x = 0; x < town.Ground.Grid.Width; x++)
                if (town.Ground.Grid.IsOpen(x, z)) cells.Add(town.Ground.Grid.Center(x, z));
        for (int round = 0; round < 2 && seats < target; round++)
            foreach (Wish wish in Wishes(town))
            {
                if (seats >= target) break;
                if (kept.Remove(wish.Props[(town.Scene / 1000 + round) % wish.Props.Length])) continue;
                if (Best(town, wish, placed, cells, round) is not { } best) continue;
                placed.Add(best);
                seats += SeatProps.Of(best.Prop)!.Places.Length;
                if (wish.Second.Length > 0 && seats < target && Beside(town, wish.Second, best, placed) is { } second)
                {
                    placed.Add(second);
                    seats += SeatProps.Of(second.Prop)!.Places.Length;
                }
            }
        return placed;
    }

    private static PlacedSeat? Best(Town town, Wish wish, List<PlacedSeat> placed, List<(float X, float Z)> cells, int round)
    {
        foreach (string name in wish.Names)
        {
            var by = town.People.Where(n => n.Hidden.Length == 0 && n.Board.Length == 0 && n.Name.Contains(name, StringComparison.OrdinalIgnoreCase)).Select(n => (n.X, n.Z)).ToList();
            if (by.Count == 0) continue;
            (float Score, PlacedSeat Seat)? best = null;
            string propId = wish.Props[(town.Scene / 1000 + round) % wish.Props.Length];
            SeatProp prop = SeatProps.Of(propId)!;
            foreach ((float cx, float cz) in cells)
            {
                float near = by.Min(p => Distance(p.X, p.Z, cx, cz));
                if (near < wish.From || near > wish.To * (1 + round * 0.5f)) continue;
                if (placed.Any(p => Distance(p.X, p.Z, cx, cz) < Apart)) continue;
                if (!town.Ground.Reachable(cx, cz) || town.Ground.FloorAt(cx, cz) is not { } rough || town.Shape.Walk(cx, cz, rough) is not { } floor) continue;
                if (wish.Spot == Spot.Tree && !town.Shape.TreeNear(cx, cz, floor, 2.6f)) continue;
                for (int k = 0; k < 24; k++)
                {
                    int heading = k * 150;
                    var seat = new PlacedSeat { Prop = propId, X = cx, Z = cz, Y = floor, Heading = heading };
                    float back = 0;
                    if (wish.Spot == Spot.Wall)
                    {
                        // back to a wall, along it
                        float side = prop.Width * 0.45f;
                        Vector2 l = SeatProps.At(seat, -side, 0), r = SeatProps.At(seat, side, 0);
                        float behind = heading + 1800;
                        back = town.Shape.Sight(cx, floor + 0.4f, cz, behind, 2.5f);
                        if (back >= 2.5f) continue;
                        float bl = town.Shape.Sight(l.X, floor + 0.4f, l.Y, behind, 2.5f), br = town.Shape.Sight(r.X, floor + 0.4f, r.Y, behind, 2.5f);
                        if (MathF.Abs(bl - br) > 0.12f || town.Shape.Sight(cx, floor + 1.1f, cz, behind, 3f) >= 3f) continue;
                        Vector2 moved = SeatProps.At(seat, 0, -(MathF.Min(back, MathF.Min(bl, br)) - prop.Depth / 2 - 0.06f));
                        seat.X = moved.X; seat.Z = moved.Y;
                    }
                    seat.X = MathF.Round(seat.X, 2); seat.Z = MathF.Round(seat.Z, 2);
                    if (town.Shape.Surface(seat.X, seat.Z, floor) is not { } seen) continue;
                    seat.Y = MathF.Round(seen, 2);
                    if (wish.Spot != Spot.Wall && !town.Soft(seat)) continue;
                    if (town.QuickFault(seat).Length > 0) continue;
                    // something worth looking at: open ground, best the open sea
                    float view = 0;
                    for (int i = -2; i <= 2; i++) view += town.Shape.Sight(seat.X, seat.Y + 1.2f, seat.Z, heading + i * 180, 45f) / 5;
                    float score = view * 0.35f - near * 0.25f;
                    if (best != null && score <= best.Value.Score) continue;
                    if (town.GroundFault(seat, placed).Length > 0 || town.ShapeFault(seat).Length > 0) continue;
                    best = (score, seat);
                }
            }
            if (best != null) return best.Value.Seat;
        }
        return null;
    }

    /// <summary>A second seat next to the first, turned a little towards it, or across from it.</summary>
    private static PlacedSeat? Beside(Town town, string propId, PlacedSeat first, List<PlacedSeat> placed)
    {
        SeatProp one = SeatProps.Of(first.Prop)!, two = SeatProps.Of(propId)!;
        float gap = (one.Width + two.Width) / 2;
        foreach (float extra in new[] { 0.35f, 0.6f, 0.9f, 1.3f })
            foreach (int side in new[] { 1, -1 })
                foreach (int turn in new[] { 200, 0, 400 })
                    foreach (float ahead in new[] { 0f, 0.25f, 0.5f })
                    {
                        Vector2 at = SeatProps.At(first, side * (gap + extra), ahead);
                        if (town.Shape.Surface(at.X, at.Y, first.Y) is not { } y) continue;
                        var seat = new PlacedSeat { Prop = propId, X = MathF.Round(at.X, 2), Z = MathF.Round(at.Y, 2), Y = MathF.Round(y, 2), Heading = ((first.Heading - side * turn) % 3600 + 3600) % 3600 };
                        if (town.GroundFault(seat, placed).Length == 0 && town.Fault(seat).Length == 0) return seat;
                    }
        return null;
    }

    [Client070InstallFact]
    public void Seats_stand_in_every_town_in_nobodys_way()
    {
        var names = GeneratedContent.SceneSummaries(Settings);
        string file = Path.Combine(TestEnvironment.RepositoryRoot, "data", "game", "seats.json");
        List<int> towns = Towns();
        var known = new ConcurrentDictionary<int, Town>();
        Dictionary<int, BountyBoardCity> boards = BountyBoards.Load(Settings).ToDictionary(b => b.Scene);
        // OPENVCO_WRITE_SEATS=1 places all towns anew, a list of scenes only those, "fix" only what breaks a rule, "prune" takes that out and puts nothing in its place
        if (Environment.GetEnvironmentVariable("OPENVCO_WRITE_SEATS") is { Length: > 0 } wanted)
        {
            var written = new ConcurrentDictionary<int, SeatBoard.AuthoredScene>();
            Dictionary<string, SeatBoard.AuthoredScene> before = SeatBoard.LoadAuthored(Settings);
            if (wanted is not ("1" or "fix" or "prune"))
                foreach ((string scene, SeatBoard.AuthoredScene own) in before) written[int.Parse(scene, System.Globalization.CultureInfo.InvariantCulture)] = own;
            Parallel.ForEach(wanted is "1" or "fix" or "prune" ? towns : wanted.Split(',').Select(s => int.Parse(s, System.Globalization.CultureInfo.InvariantCulture)).ToList(), new ParallelOptions { MaxDegreeOfParallelism = 6 }, scene =>
            {
                if (Of(scene) is not { } town) return;
                known[scene] = town;
                List<PlacedSeat> Keep(Town t)
                {
                    if (wanted is not ("fix" or "prune") || !before.TryGetValue(scene.ToString(System.Globalization.CultureInfo.InvariantCulture), out SeatBoard.AuthoredScene? old)) return [];
                    List<PlacedSeat> good = old.Props.Where(s => t.Fault(s, byBoard: wanted == "prune" && boards.GetValueOrDefault(scene)?.Beside.Any(b => b.Prop == s.Prop && Distance(b.X, b.Z, s.X, s.Z) < 0.05f) == true).Length == 0).ToList();
                    return good.Where(s => t.GroundFault(s, good).Length == 0).ToList();
                }
                SeatBoard.AuthoredScene old = before.GetValueOrDefault(scene.ToString(System.Globalization.CultureInfo.InvariantCulture)) ?? new();
                written[scene] = new SeatBoard.AuthoredScene { Name = names[scene].Name, Ledges = old.Ledges, Add = old.Add, Real = old.Real, Remove = old.Remove, NoFound = old.NoFound, Props = wanted == "prune" ? Keep(town) : Place(town, boards.GetValueOrDefault(scene), Keep(town)) };
            });
            WriteSeats(file, written.Select(w => KeyValuePair.Create(w.Key.ToString(System.Globalization.CultureInfo.InvariantCulture), w.Value)));
        }
        Dictionary<string, SeatBoard.AuthoredScene> seats = SeatBoard.LoadAuthored(Settings);
        var faults = new ConcurrentBag<string>();
        var lines = new ConcurrentDictionary<int, string>();
        Parallel.ForEach(towns, new ParallelOptions { MaxDegreeOfParallelism = 6 }, scene =>
        {
            if (!seats.TryGetValue(scene.ToString(System.Globalization.CultureInfo.InvariantCulture), out SeatBoard.AuthoredScene? own) || own.Props.Count == 0) { faults.Add($"{scene} {names[scene].Name}: no seats"); return; }
            Town town = known.TryGetValue(scene, out Town? t) ? t : Of(scene)!;
            // the kegs of somebody who sits down to eat in the street belong to that person: beside him, whoever walks there walks to him
            bool Theirs(PlacedSeat seat) => seat.Prop is "barrel" or "crate-meal" && CompanyBook.For(Settings).Companies.SelectMany(c => c.People).Any(p => p.Scene == scene && Distance(p.X, p.Z, seat.X, seat.Z) < 1.7f);
            foreach (PlacedSeat seat in own.Props.Where(Theirs))
                if (town.ShapeFault(seat, byBoard: true) is { Length: > 0 } wrong) faults.Add($"{scene} {names[scene].Name} {seat.Prop} at {seat.X},{seat.Z}: {wrong}");
            foreach (PlacedSeat seat in own.Props.Where(s => !Theirs(s)))
                if (town.GroundFault(seat, own.Props) is { Length: > 0 } wrong) faults.Add($"{scene} {names[scene].Name} {seat.Prop} at {seat.X},{seat.Z}: {wrong}");
            foreach (PlacedSeat seat in own.Props.Where(s => !Theirs(s)))
                if (town.Fault(seat, byBoard: boards.GetValueOrDefault(scene)?.Beside.Any(b => b.Prop == seat.Prop && Distance(b.X, b.Z, seat.X, seat.Z) < 0.05f) == true) is { Length: > 0 } fault) faults.Add($"{scene} {names[scene].Name} {seat.Prop} at {seat.X},{seat.Z}: {fault}");
            int count = own.Props.Sum(p => SeatProps.Of(p.Prop)!.Places.Length);
            if (count is < 4 or > MostSeats + 1) faults.Add($"{scene} {names[scene].Name}: {count} seats");
            lines[scene] = $"{scene} {names[scene].Name} ({town.Place}, {town.Culture}): {count} seats, {string.Join(", ", own.Props.Select(p => p.Prop))}";
        });
        foreach (string line in lines.OrderBy(l => l.Key).Select(l => l.Value)) _output.WriteLine(line);
        Assert.True(faults.IsEmpty, string.Join("\n", faults.Order()));
    }

    [Client070InstallFact]
    public void Every_kind_of_seat_is_cut_from_the_install_with_its_seat_at_the_right_height()
    {
        var locator = new ResourceLocator(Settings.ResourcePath!);
        foreach (SeatProp prop in SeatProps.All)
        {
            GmModel piece = SeatProps.Cut(GmModel.Load(locator.FindModel(prop.Model)!), prop)!;
            Assert.NotNull(piece);
            Vector3[] p = piece.Buffers[0].Positions;
            Vector3 lo = p.Aggregate(Vector3.Min), hi = p.Aggregate(Vector3.Max);
            Assert.True(MathF.Abs(lo.Y) < 0.02f, $"{prop.Id} floats {lo.Y}");
            Assert.InRange(hi.X - lo.X, prop.Width - 0.03f, prop.Width + 0.03f);
            Assert.InRange(hi.Z - lo.Z, prop.Depth - 0.03f, prop.Depth + 0.03f);
            Assert.InRange(prop.Rise, 0.38f, 0.56f);
            foreach (GmObject obj in piece.Objects)
                Assert.NotNull(locator.FindTexture(piece.Textures[piece.Materials[obj.MaterialIndex].DiffuseTexture], prop.TextureFolders, Path.GetDirectoryName(prop.Model)));
            // something to sit on under every place, at the height the pose uses
            foreach (float right in prop.Places)
            {
                float top = float.MinValue;
                foreach (GmObject obj in piece.Objects)
                    foreach ((int a, int b, int c) in piece.ObjectTriangles(obj))
                    {
                        float d = (p[b].Z - p[c].Z) * (p[a].X - p[c].X) + (p[c].X - p[b].X) * (p[a].Z - p[c].Z);
                        if (MathF.Abs(d) < 1e-7f) continue;
                        for (float z = prop.Forward - 0.08f; z <= prop.Forward + 0.08f; z += 0.04f)
                        {
                            float u = ((p[b].Z - p[c].Z) * (right - p[c].X) + (p[c].X - p[b].X) * (z - p[c].Z)) / d, v = ((p[c].Z - p[a].Z) * (right - p[c].X) + (p[a].X - p[c].X) * (z - p[c].Z)) / d;
                            if (u >= 0 && v >= 0 && u + v <= 1) top = MathF.Max(top, u * p[a].Y + v * p[b].Y + (1 - u - v) * p[c].Y);
                        }
                    }
                _output.WriteLine($"{prop.Id}: seat {top:F3}, pose {prop.Rise:F3}, {prop.Width:F2} x {prop.Depth:F2} m, {piece.TriangleCount} triangles");
                Assert.InRange(top, prop.Rise - 0.03f, prop.Rise + 0.03f);
            }
        }
    }
}
