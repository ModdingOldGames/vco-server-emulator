using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Numerics;
using OpenVCO.Formats.Navigation;

namespace OpenVCO.Formats.Scenes
{
    /// <summary>A condition on a room's states, "gate=open&amp;lamp=lit|dim": every named state has one of the values. Empty = always.</summary>
    public sealed class RoomWhen
    {
        public static readonly RoomWhen Always = new RoomWhen(new List<(string, string[])>());
        private readonly List<(string State, string[] Values)> _terms;
        private RoomWhen(List<(string, string[])> terms) => _terms = terms;

        public IReadOnlyList<(string State, string[] Values)> Terms => _terms;
        public bool IsAlways => _terms.Count == 0;

        public static RoomWhen Parse(string text)
        {
            if (string.IsNullOrEmpty(text) || text == "-") return Always;
            var terms = new List<(string, string[])>();
            foreach (string term in text.Split('&'))
            {
                int eq = term.IndexOf('=');
                if (eq <= 0 || eq == term.Length - 1) throw new FormatException("condition \"" + text + "\"");
                terms.Add((term.Substring(0, eq), term.Substring(eq + 1).Split('|')));
            }
            return new RoomWhen(terms);
        }

        public bool Holds(Func<string, string?> state)
        {
            foreach ((string name, string[] values) in _terms) if (Array.IndexOf(values, state(name) ?? "") < 0) return false;
            return true;
        }

        public override string ToString() => IsAlways ? "-" : string.Join("&", _terms.Select(t => t.State + "=" + string.Join("|", t.Values)));
    }

    /// <summary>Whose a state is: one for everybody in this copy of the room, or each character's own (kept with him).</summary>
    public sealed class RoomState
    {
        public string Name = "";
        public bool Personal;
        /// <summary>The first is what a new copy, or a new character, begins with.</summary>
        public string[] Values = Array.Empty<string>();
    }

    /// <summary>Something that closes the way: a turned box on the floor, there while its condition holds.</summary>
    public sealed class RoomBlock
    {
        public string Piece = "";
        public RoomWhen When = RoomWhen.Always;
        /// <summary>Middle, half sizes along the box's own axes, degrees clockwise from north, and from where to where it stands.</summary>
        public float X, Z, HalfX, HalfZ, Turn, Bottom, Top;

        /// <summary>Metres from a point to the box seen from above; 0 inside.</summary>
        public float Distance(float x, float z)
        {
            double a = Turn * Math.PI / 180;
            float sin = (float)Math.Sin(a), cos = (float)Math.Cos(a), dx = x - X, dz = z - Z;
            float right = dx * cos - dz * sin, ahead = dx * sin + dz * cos;
            float ox = Math.Max(0, Math.Abs(right) - HalfX), oz = Math.Max(0, Math.Abs(ahead) - HalfZ);
            return (float)Math.Sqrt(ox * ox + oz * oz);
        }
    }

    public sealed class RoomPlace
    {
        public string Name = "";
        public float X, Y, Z, Facing, Radius;
        public bool IsExit => Name == "exit" || Name.StartsWith("exit_", StringComparison.Ordinal);
    }

    /// <summary>What happens when somebody uses a spot, steps into an area, or the named enemies are beaten.</summary>
    public sealed class RoomTrigger
    {
        public string Id = "";
        /// <summary>"use", "enter" or "beaten".</summary>
        public string On = "use";
        public float X, Y, Z, Radius;
        public RoomWhen When = RoomWhen.Always;
        /// <summary>Item key he must carry, and whether it is used up.</summary>
        public string Item = "";
        public bool Take;
        public string[] Enemies = Array.Empty<string>();
        /// <summary>States and their new values; "+1" is the next value of the list and stays at the last.</summary>
        public List<(string State, string Value)> Set = new List<(string, string)>();
        /// <summary>A place of the room he is moved to (a ladder), or empty.</summary>
        public string Go = "";
        /// <summary>The kind of thing, for its mouse pointer: "lever", "chest", "dig", "look", "climb", "door".</summary>
        public string Kind = "";
    }

    public sealed class RoomEnemy
    {
        public string Id = "";
        /// <summary>Name of the enemy in the server's data; the place says only which and where.</summary>
        public string Monster = "";
        public float X, Y, Z, Facing;
        public RoomWhen When = RoomWhen.Always;
        /// <summary>The corners of his round, each with the seconds he waits there; empty = he stands.</summary>
        public List<(float X, float Z, float Wait)> Path = new List<(float, float, float)>();
        /// <summary>How far he sees (m); 0 = he never starts a fight, null = as his kind does.</summary>
        public float? Sight;
        /// <summary>How wide he sees, in degrees round the way he faces; 360 = all round.</summary>
        public float View = 360;
        /// <summary>He starts no fight while this holds.</summary>
        public RoomWhen? Calm;

        /// <summary>Whether he starts fights now; <paramref name="kind"/> = what his kind does.</summary>
        public bool Hostile(bool kind, Func<string, string?> state) => (Sight is float s ? s > 0 : kind) && (Calm == null || !Calm.Holds(state));

        /// <summary>With a sight of his own: whether he, at (x, z) and facing <paramref name="heading"/> degrees, sees somebody at
        /// (px, pz). What stops walking stops his look too.</summary>
        public bool Sees(float x, float z, float heading, float px, float pz, Navigation.NavGrid? grid)
        {
            float dx = px - x, dz = pz - z, d = (float)Math.Sqrt(dx * dx + dz * dz);
            if (Sight is not float far || d > far) return false;
            // right beside him nobody passes unseen
            if (View < 360 && d > 1f)
            {
                double off = Math.Abs(Math.Atan2(dx, dz) * 180 / Math.PI - heading) % 360;
                if (Math.Min(off, 360 - off) > View / 2) return false;
            }
            return grid == null || grid.LineOfSight(x, z, px, pz);
        }
    }

    /// <summary>
    /// One of our own rooms as the server and the walking code need it: ground, obstacles, places, states. The check tool of the
    /// client makes it (&lt;name&gt;.room) from the hall's places.json and models, so nobody else has to read a model. Text, one thing a
    /// line, words separated by a space; metres, x east, y up, z north, degrees clockwise from north.
    /// </summary>
    public sealed class RoomFile
    {
        /// <summary>The numbers rooms may have (no 0.70 scene does).</summary>
        public const int First = 1990001, Last = 1998999;
        public static bool IsRoom(int scene) => scene >= First && scene <= Last;

        public const string Extension = ".room";
        public int Room;
        public string Name = "";
        /// <summary>"hall", "dungeon", "scene", "trail" (outdoors, on a ground of its own), or "camp": things of ours on a 0.70 map, everything in that map's coordinates.</summary>
        public string Kind = "hall";
        public bool IsCamp => Kind == "camp";
        /// <summary>A camp's 0.70 scene, its middle and how far it reaches.</summary>
        public int Map;
        public float MapX, MapZ, Radius;
        /// <summary>The scene one is in when one is here.</summary>
        public int Scene => IsCamp ? Map : Room;
        public readonly List<(Vector3 A, Vector3 B, Vector3 C)> Walk = new List<(Vector3, Vector3, Vector3)>();
        /// <summary>Of a trail, instead of the triangles.</summary>
        public RoomGround? Ground;
        public bool IsTrail => Kind == "trail";
        /// <summary>Everything one can stand on.</summary>
        public IEnumerable<(Vector3 A, Vector3 B, Vector3 C)> Floor => Ground == null ? Walk : Walk.Concat(Ground.Triangles());
        /// <summary>Walls and pillars: closed bodies, each with the triangles of its surface.</summary>
        public readonly List<List<(Vector3 A, Vector3 B, Vector3 C)>> Solids = new List<List<(Vector3, Vector3, Vector3)>>();
        public readonly List<RoomBlock> Blocks = new List<RoomBlock>();
        public readonly List<RoomPlace> Places = new List<RoomPlace>();
        public readonly List<RoomState> States = new List<RoomState>();
        public readonly List<RoomTrigger> Triggers = new List<RoomTrigger>();
        public readonly List<RoomEnemy> Enemies = new List<RoomEnemy>();

        public RoomPlace? Place(string name) => Places.Find(p => p.Name == name);
        public RoomState? State(string name) => States.Find(s => s.Name == name);

        // ---- text ------------------------------------------------------------------------------------------------

        public static RoomFile Parse(IEnumerable<string> lines)
        {
            var room = new RoomFile();
            int number = 0;
            foreach (string raw in lines)
            {
                number++;
                string line = raw.Trim();
                if (line.Length == 0 || line[0] == '#') continue;
                string[] w = line.Split(' ');
                try
                {
                    float F(int i) => float.Parse(w[i], CultureInfo.InvariantCulture);
                    Vector3 V(int i) => new Vector3(F(i), F(i + 1), F(i + 2));
                    string S(int i) => w[i] == "-" ? "" : w[i];
                    switch (w[0])
                    {
                        case "room":
                            if (w[1] != "1") throw new FormatException("version " + w[1]);
                            room.Room = int.Parse(w[2], CultureInfo.InvariantCulture); room.Name = w[3]; room.Kind = w[4];
                            break;
                        case "map": room.Map = int.Parse(w[1], CultureInfo.InvariantCulture); room.MapX = F(2); room.MapZ = F(3); room.Radius = F(4); break;
                        case "ground": room.Ground = RoomGround.Unpack(F(1), F(2), F(3), int.Parse(w[4], CultureInfo.InvariantCulture), int.Parse(w[5], CultureInfo.InvariantCulture), w[6]); break;
                        case "walk": room.Walk.Add((V(1), V(4), V(7))); break;
                        case "solid": room.Solids.Add(new List<(Vector3, Vector3, Vector3)>()); break;
                        case "tri": room.Solids[room.Solids.Count - 1].Add((V(1), V(4), V(7))); break;
                        case "block": room.Blocks.Add(new RoomBlock { Piece = w[1], X = F(2), Z = F(3), HalfX = F(4), HalfZ = F(5), Turn = F(6), Bottom = F(7), Top = F(8), When = RoomWhen.Parse(w[9]) }); break;
                        case "place": room.Places.Add(new RoomPlace { Name = w[1], X = F(2), Y = F(3), Z = F(4), Facing = F(5), Radius = F(6) }); break;
                        case "state": room.States.Add(new RoomState { Name = w[1], Personal = w[2] == "player", Values = w[3].Split('|') }); break;
                        case "trigger":
                        {
                            var t = new RoomTrigger { Id = w[1], On = w[2], X = F(3), Y = F(4), Z = F(5), Radius = F(6), When = RoomWhen.Parse(w[7]), Item = S(8), Take = w[9] == "take", Go = S(11), Kind = S(12) };
                            if (S(10).Length > 0) foreach (string set in w[10].Split('&')) { int eq = set.IndexOf('='); t.Set.Add((set.Substring(0, eq), set.Substring(eq + 1))); }
                            if (S(13).Length > 0) t.Enemies = w[13].Split('|');
                            room.Triggers.Add(t);
                            break;
                        }
                        case "enemy":
                        {
                            var e = new RoomEnemy { Id = w[1], Monster = w[2], X = F(3), Y = F(4), Z = F(5), Facing = F(6), When = RoomWhen.Parse(w[7]) };
                            for (int i = 8; i + 2 < w.Length; i += 3) e.Path.Add((F(i), F(i + 1), F(i + 2)));
                            room.Enemies.Add(e);
                            break;
                        }
                        case "sight": // of the enemy above it
                        {
                            RoomEnemy e = room.Enemies[room.Enemies.Count - 1];
                            if (w[1] != "-") e.Sight = F(1);
                            e.View = F(2);
                            if (w[3] != "-") e.Calm = RoomWhen.Parse(w[3]);
                            break;
                        }
                        default: throw new FormatException("unknown word \"" + w[0] + "\"");
                    }
                }
                catch (Exception e) when (e is FormatException || e is IndexOutOfRangeException || e is ArgumentException || e is OverflowException)
                {
                    throw new FormatException("line " + number + ": " + e.Message);
                }
            }
            if (!IsRoom(room.Room)) throw new FormatException("room number " + room.Room);
            if (room.IsCamp) return room.Map > 0 && !IsRoom(room.Map) && room.Radius > 0 ? room : throw new FormatException("a camp needs its map");
            if (room.Walk.Count == 0 && room.Ground == null) throw new FormatException("no ground to walk on");
            if (room.Place("entrance") == null) throw new FormatException("no place \"entrance\"");
            return room;
        }

        public string Write()
        {
            var o = new System.Text.StringBuilder();
            static string N(float v) => (Math.Abs(v) < 0.0005f ? 0f : v).ToString("0.###", CultureInfo.InvariantCulture);
            static string V(Vector3 v) => N(v.X) + " " + N(v.Y) + " " + N(v.Z);
            static string S(string s) => s.Length == 0 ? "-" : s;
            o.Append(IsTrail ? "# made by OpenVCO.Trails; do not edit\n" : "# made by ItemModelCheck room; do not edit\n").Append("room 1 " + Room + " " + Name + " " + Kind + "\n");
            if (IsCamp) o.Append("map " + Map + " " + N(MapX) + " " + N(MapZ) + " " + N(Radius) + "\n");
            foreach (RoomState s in States) o.Append("state " + s.Name + (s.Personal ? " player " : " copy ") + string.Join("|", s.Values) + "\n");
            foreach (RoomPlace p in Places) o.Append("place " + p.Name + " " + N(p.X) + " " + N(p.Y) + " " + N(p.Z) + " " + N(p.Facing) + " " + N(p.Radius) + "\n");
            foreach (RoomTrigger t in Triggers)
                o.Append("trigger " + t.Id + " " + t.On + " " + N(t.X) + " " + N(t.Y) + " " + N(t.Z) + " " + N(t.Radius) + " " + t.When + " " + S(t.Item) + " " + (t.Take ? "take" : "keep") + " "
                    + S(string.Join("&", t.Set.Select(x => x.State + "=" + x.Value))) + " " + S(t.Go) + " " + S(t.Kind) + " " + S(string.Join("|", t.Enemies)) + "\n");
            foreach (RoomEnemy e in Enemies)
            {
                o.Append("enemy " + e.Id + " " + e.Monster + " " + N(e.X) + " " + N(e.Y) + " " + N(e.Z) + " " + N(e.Facing) + " " + e.When + string.Concat(e.Path.Select(p => " " + N(p.X) + " " + N(p.Z) + " " + N(p.Wait))) + "\n");
                if (e.Sight != null || e.Calm != null || e.View < 360) o.Append("sight " + (e.Sight is float far ? N(far) : "-") + " " + N(e.View) + " " + (e.Calm == null ? "-" : e.Calm.ToString()) + "\n");
            }
            foreach (RoomBlock b in Blocks) o.Append("block " + b.Piece + " " + N(b.X) + " " + N(b.Z) + " " + N(b.HalfX) + " " + N(b.HalfZ) + " " + N(b.Turn) + " " + N(b.Bottom) + " " + N(b.Top) + " " + b.When + "\n");
            if (Ground is RoomGround g) o.Append("ground " + N(g.X) + " " + N(g.Z) + " " + N(g.Step) + " " + g.Columns + " " + g.Rows + " " + g.Pack() + "\n");
            foreach (var t in Walk) o.Append("walk " + V(t.A) + " " + V(t.B) + " " + V(t.C) + "\n");
            foreach (var body in Solids) { o.Append("solid\n"); foreach (var t in body) o.Append("tri " + V(t.A) + " " + V(t.B) + " " + V(t.C) + "\n"); }
            return o.ToString();
        }

        // ---- ground ----------------------------------------------------------------------------------------------

        /// <summary>A walker keeps this far from walls and furniture, and passes under what hangs higher than he is.</summary>
        public const float Shoulder = 0.3f, StepUp = 0.35f, Headroom = 1.9f;

        /// <summary>The ground's height at a point, or null beside it.</summary>
        public float? HeightAt(float x, float z)
        {
            float? floor = Walk.Count > 0 ? HeightOn(Walk, x, z) : null, land = Ground?.HeightAt(x, z);
            return floor == null || land > floor ? land : floor;
        }

        public static float? HeightOn(List<(Vector3 A, Vector3 B, Vector3 C)> ground, float x, float z)
        {
            float? best = null;
            foreach ((Vector3 a, Vector3 b, Vector3 c) in ground)
            {
                float d = (b.Z - c.Z) * (a.X - c.X) + (c.X - b.X) * (a.Z - c.Z);
                if (Math.Abs(d) < 1e-7f) continue;
                float u = ((b.Z - c.Z) * (x - c.X) + (c.X - b.X) * (z - c.Z)) / d, v = ((c.Z - a.Z) * (x - c.X) + (a.X - c.X) * (z - c.Z)) / d;
                if (u < -1e-4f || v < -1e-4f || u + v > 1.0001f) continue;
                float y = u * a.Y + v * b.Y + (1 - u - v) * c.Y;
                if (best == null || y > best) best = y;
            }
            return best;
        }

        private readonly ConcurrentDictionary<string, NavGrid> _grids = new ConcurrentDictionary<string, NavGrid>();

        /// <summary>The walk grid while the states are these (null: as the room begins). Grids are kept, one for every set of
        /// blocks that stand.</summary>
        public NavGrid Grid(Func<string, string?>? state = null)
        {
            Func<string, string?> of = state ?? Start;
            var standing = Blocks.Select(b => b.When.Holds(of)).ToArray();
            string key = string.Concat(standing.Select(b => b ? '1' : '0'));
            return _grids.GetOrAdd(key, _ => NavGrid.FromRoom(this, Blocks.Where((b, i) => standing[i]).ToList()));
        }

        /// <summary>What a state is in a new copy.</summary>
        public string? Start(string state) => State(state) is RoomState s && s.Values.Length > 0 ? s.Values[0] : null;

        /// <summary>A body of the walls stands in the way of somebody on ground of this height here.</summary>
        public bool InWall(float x, float z, float ground, float shoulder = Shoulder)
        {
            foreach (var body in Solids)
            {
                float lo = float.MaxValue, hi = float.MinValue;
                foreach (var t in body) { lo = Math.Min(lo, Math.Min(t.A.Y, Math.Min(t.B.Y, t.C.Y))); hi = Math.Max(hi, Math.Max(t.A.Y, Math.Max(t.B.Y, t.C.Y))); }
                if (hi <= ground + StepUp || lo >= ground + Headroom) continue;
                foreach (var t in body) if (Near(x, z, t.A, t.B, t.C, shoulder)) return true;
            }
            return false;
        }

        private static bool Near(float x, float z, Vector3 a, Vector3 b, Vector3 c, float shoulder)
        {
            float Side(Vector3 p, Vector3 q) => (x - q.X) * (p.Z - q.Z) - (p.X - q.X) * (z - q.Z);
            float s1 = Side(a, b), s2 = Side(b, c), s3 = Side(c, a);
            float area = (b.X - a.X) * (c.Z - a.Z) - (c.X - a.X) * (b.Z - a.Z);
            if (Math.Abs(area) > 1e-6f && !((s1 < 0 || s2 < 0 || s3 < 0) && (s1 > 0 || s2 > 0 || s3 > 0))) return true;
            float Edge(Vector3 p, Vector3 q)
            {
                float dx = q.X - p.X, dz = q.Z - p.Z, l = dx * dx + dz * dz;
                float t = l < 1e-9f ? 0 : Math.Max(0, Math.Min(1, ((x - p.X) * dx + (z - p.Z) * dz) / l));
                float ex = p.X + t * dx - x, ez = p.Z + t * dz - z;
                return ex * ex + ez * ez;
            }
            float near = shoulder * shoulder;
            return Edge(a, b) < near || Edge(b, c) < near || Edge(c, a) < near;
        }
    }

    /// <summary>
    /// The camps this process knows: groups of our own things on 0.70 maps (docs/models.md section 12). What of them stands in the
    /// way never comes and goes, so it is simply cut out of the map's walk grid (NavGridCache): people, bots and monsters all
    /// walk round it. Rooms.Load finds them; the server does that before it reads any grid.
    /// </summary>
    public static class Camps
    {
        private static readonly ConcurrentDictionary<int, RoomFile> Known = new ConcurrentDictionary<int, RoomFile>();
        private static readonly ConcurrentDictionary<int, IReadOnlyList<RoomFile>> ByMap = new ConcurrentDictionary<int, IReadOnlyList<RoomFile>>();
        private static readonly ConcurrentDictionary<int, (NavGrid Raw, IReadOnlyList<RoomFile> Camps, NavGrid Closed)> Grids = new ConcurrentDictionary<int, (NavGrid, IReadOnlyList<RoomFile>, NavGrid)>();

        public static RoomFile? Get(int number) => Known.TryGetValue(number, out RoomFile? camp) ? camp : null;
        public static IEnumerable<RoomFile> All => Known.Values;
        public static IReadOnlyList<RoomFile> On(int scene) => ByMap.TryGetValue(scene, out IReadOnlyList<RoomFile>? camps) ? camps : Array.Empty<RoomFile>();

        public static void Add(RoomFile camp)
        {
            RoomFile? had = Get(camp.Room);
            Known[camp.Room] = camp;
            foreach (int map in new[] { camp.Map, had?.Map ?? camp.Map }.Distinct()) ByMap[map] = Known.Values.Where(c => c.Map == map).OrderBy(c => c.Room).ToList();
        }

        /// <summary>The point lies in a camp: nobody without business there stands about in it.</summary>
        public static bool Inside(int scene, float x, float z, float margin = 1f)
        {
            foreach (RoomFile c in On(scene)) if ((x - c.MapX) * (x - c.MapX) + (z - c.MapZ) * (z - c.MapZ) < (c.Radius + margin) * (c.Radius + margin)) return true;
            return false;
        }

        /// <summary>The map's grid without the ground the camps stand on; the same object as long as nothing changes.</summary>
        public static NavGrid Close(NavGrid raw)
        {
            IReadOnlyList<RoomFile> camps = On(raw.SceneId);
            if (camps.Count == 0) return raw;
            if (Grids.TryGetValue(raw.SceneId, out var had) && had.Raw == raw && had.Camps == camps) return had.Closed;
            NavGrid closed = Close(raw, camps);
            Grids[raw.SceneId] = (raw, camps, closed);
            return closed;
        }

        /// <summary>The grid without the ground these camps stand on.</summary>
        public static NavGrid Close(NavGrid raw, IReadOnlyList<RoomFile> camps)
            => raw.WithSmallThings(camps.Select(c => (c.MapX, c.MapZ, c.Radius + 1)), (x, z) =>
            {
                foreach (RoomFile c in camps)
                    foreach (RoomBlock b in c.Blocks) if (b.Distance(x, z) < RoomFile.Shoulder) return true;
                return false;
            });
    }

    /// <summary>The rooms this process knows, by number. Both the server and the client fill it when they start.</summary>
    public static class Rooms
    {
        private static readonly ConcurrentDictionary<int, RoomFile> Known = new ConcurrentDictionary<int, RoomFile>();

        public static RoomFile? Get(int scene) => Known.TryGetValue(scene, out RoomFile? room) ? room : null;
        public static IEnumerable<RoomFile> All => Known.Values;
        public static void Add(RoomFile room) => Known[room.Room] = room;

        /// <summary>Reads every .room file of a folder and the folders in it; what is wrong with one goes to <paramref name="bad"/>.</summary>
        public static int Load(string folder, List<string> bad)
        {
            int n = 0;
            if (!Directory.Exists(folder)) return 0;
            foreach (string file in Directory.GetFiles(folder, "*" + RoomFile.Extension, SearchOption.AllDirectories).OrderBy(f => f, StringComparer.Ordinal))
            {
                try { RoomFile room = RoomFile.Parse(File.ReadAllLines(file)); if (room.IsCamp) Camps.Add(room); else Add(room); n++; }
                catch (Exception e) when (e is FormatException || e is IOException || e is UnauthorizedAccessException) { bad.Add(Path.GetFileName(file) + ": " + e.Message); }
            }
            return n;
        }
    }
}
