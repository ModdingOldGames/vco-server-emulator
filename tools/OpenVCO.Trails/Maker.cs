using System.Diagnostics;
using System.Numerics;
using OpenVCO.Formats;
using OpenVCO.Formats.Navigation;
using OpenVCO.Formats.Scenes;
using OpenVCO.Formats.Trails;

namespace OpenVCO.Trails;

/// <summary>Recipe in, map out: land, layers, bodies, things, grass, what is closed, the light. Nothing here is drawn by dice that a second
/// run would throw differently: the same recipe gives the same map.</summary>
sealed class Maker
{
    public readonly TrailFile Trail = new();
    public readonly RoomFile Room = new() { Kind = "trail" };
    public readonly List<string> Problems = new(), Notes = new();
    readonly Recipe _r; readonly ResourceLocator _game; readonly Noise _noise; readonly Bodies _bodies;
    readonly float _w, _d;
    readonly Vector2 _middle;
    readonly List<(List<Vector2> Line, float Wide, string Layer)> _paths = new();
    readonly List<(Vector2 At, float R, float Y, float Soft)> _flats = new();
    float[]? _grid; float _gx, _gz; int _gc, _gr; const float Step = 0.5f, Coarse = 4, Beyond = 56;

    /// <summary>light = false leaves out the painted light, nearly all of the time a map takes: enough for the server's room and all checks.</summary>
    public static Maker Make(string recipe, ResourceLocator game, bool light = true) { var m = new Maker(Recipe.Read(recipe), game) { _lit = light }; m.All(); return m; }
    bool _lit = true;

    Maker(Recipe r, ResourceLocator game)
    {
        _r = r; _game = game;
        var t = r.One("trail") ?? throw new FormatException("no line \"trail <number> <name>\"");
        Trail.Scene = Room.Room = (int)t.F(0); Trail.Name = Room.Name = t.S(1);
        if (!RoomFile.IsRoom(Room.Room)) throw t.Bad("no number of ours");
        Trail.Title = r.One("title")?.S(0) ?? throw new FormatException("no title");
        Trail.Climate = r.One("climate")?.S(0) ?? "temperate"; Trail.Music = r.One("music")?.S(0) ?? "";
        Trail.Hour = r.One("hour")?.F(0) ?? 12; Trail.Haze = r.One("haze")?.F(0) ?? 0;
        var size = r.One("size") ?? throw new FormatException("no size"); _w = size.F(0); _d = size.F(1);
        _noise = new Noise((int)(r.One("seed")?.F(0) ?? 1)); _bodies = new Bodies(_noise, Ground);
        _middle = Vector2.Zero;
        foreach (var p in r.All("path"))
        {
            var line = p.Points.Select(q => new Vector2(q[0], q[1])).ToList(); if (line.Count < 2) throw p.Bad("a path has two points at least");
            _paths.Add((Smooth(line), p.F(0), p.T("layer", "path")));
        }
    }

    static List<Vector2> Smooth(List<Vector2> p)
    {
        var o = new List<Vector2>();
        for (int i = 0; i + 1 < p.Count; i++)
        {
            Vector2 a = p[Math.Max(0, i - 1)], b = p[i], c = p[i + 1], d = p[Math.Min(p.Count - 1, i + 2)];
            for (int k = 0; k < 8; k++) { float t = k / 8f; o.Add(0.5f * (2 * b + (c - a) * t + (2 * a - 5 * b + 4 * c - d) * t * t + (3 * b - a - 3 * c + d) * t * t * t)); }
        }
        o.Add(p[^1]); return o;
    }

    static float Bump(float a, float b, float v) { float t = Math.Clamp((v - a) / (b - a), 0, 1); return t * t * (3 - 2 * t); }
    readonly System.Collections.Concurrent.ConcurrentDictionary<Recipe.Line, List<Vector2>> _lines = new();
    public HashSet<string> Through { get; } = new();
    public HashSet<string> Wading { get; } = new();

    List<Vector2> LineOf(Recipe.Line l) => _lines.GetOrAdd(l, k => k.Points.Select(q => new Vector2(q[0], q[1])).ToList());

    static float Along(List<Vector2> line, Vector2 p, out float t)
    {
        float best = float.MaxValue; t = 0;
        for (int i = 0; i + 1 < line.Count; i++) { var ab = line[i + 1] - line[i]; float q = Math.Clamp(Vector2.Dot(p - line[i], ab) / Math.Max(1e-6f, ab.LengthSquared()), 0, 1), d = Vector2.Distance(p, line[i] + ab * q); if (d < best) { best = d; t = i + q; } }
        return best;
    }

    // ---- the shape of the land -----------------------------------------------------------------------------------

    /// <summary>Before paths and level places are laid in.</summary>
    float Raw(float x, float z)
    {
        var p = new Vector2(x, z) - _middle; float h = 0;
        foreach (var l in _r.Lines)
            switch (l.Word)
            {
                // hills <high> <wide>
                case "hills": h += l.F(0) * _noise.Rough(x, z, l.F(1), 3); break;
                // slope <degrees it rises to> <metres in 100>
                case "slope": { float a = l.F(0) * MathF.PI / 180; h += (p.X * MathF.Sin(a) + p.Y * MathF.Cos(a)) * l.F(1) / 100; break; }
                // quarry <radius> <depth> <benches> open=<degrees> wide=<degrees>: a floor cut into a hill, open to one side
                case "quarry":
                {
                    float dist = p.Length(), turn = MathF.Atan2(p.X, p.Y) * 180 / MathF.PI, off = MathF.Abs(((turn - l.N("open", 180)) % 360 + 540) % 360 - 180);
                    float r = l.F(0) * (1 + 0.10f * _noise.Value(p.X / Math.Max(dist, 1) * 9, p.Y / Math.Max(dist, 1) * 9, 3.1f, 11)) + 1.0f * _noise.Value(x, z, 2.2f, 12);
                    float wall = Bump(l.N("wide", 120) / 2 - 16, l.N("wide", 120) / 2 + 26, off); // 0 in the opening
                    int n = Math.Max(1, (int)l.F(2)); float each = l.F(1) / n, up = 0;
                    for (int b = 0; b < n; b++) up += each * (0.75f + 0.5f * (_noise.Value(x + b * 40, z, 7, 13 + b) * 0.5f + 0.5f)) * Bump(0, 0.9f, dist - r - b * l.N("ledge", 2.6f) * (1 + 0.4f * _noise.Value(x, z + b * 30, 6, 17)));
                    float hill = Math.Max(0, dist - r - n * 2.6f);
                    h += wall * (up + hill * 0.16f + 1.6f * _noise.Rough(x, z, 13, 19) * Bump(0, 9, hill)) - (1 - wall) * Math.Max(0, dist - r * 0.9f) * l.N("fall", 0.07f);
                    break;
                }
                // rim <high> <wide>: rises all round behind the walkable part, less where paths leave
                case "rim": { float e = Math.Min(_w / 2 - MathF.Abs(p.X), _d / 2 - MathF.Abs(p.Y)); h += l.F(0) * Bump(l.F(1), -6, e) * Bump(2, 9, Leaving(x, z)); break; }
                // far <high>: hills on the horizon
                case "far": { float e = Math.Max(MathF.Abs(p.X) - _w / 2, MathF.Abs(p.Y) - _d / 2); if (e > 0) h += l.F(0) * Bump(12, Beyond, e) * (0.6f + 0.5f * _noise.Value(x, z, 46, 23) + 0.15f * _noise.Value(x, z, 17, 24)); break; }
                // terraces <degrees they rise to> <rise> <deep> <how many> [start=]: steps across the whole land
                case "terraces":
                {
                    float a = l.F(0) * MathF.PI / 180, t = (p.X * MathF.Sin(a) + p.Y * MathF.Cos(a) - l.N("start", 0) + 0.5f * _noise.Value(x, z, 9, 31)) / l.F(2) + 1, n = MathF.Floor(t);
                    float up = t < 0 ? 0 : t >= l.F(3) + 1 ? l.F(3) : Math.Min(n, l.F(3)); if (t > 0 && t < l.F(3)) up += Bump(1 - 0.7f / l.F(2), 1, t - n);
                    h += up * l.F(1); break;
                }
                // gorge <wide> <deep> [soft=] : x z | x z: the land rises on both sides of a line
                case "gorge":
                {
                    float d = Along(LineOf(l), new(x, z), out _) + 1.3f * _noise.Value(x, z, 6, 33) + 0.5f * _noise.Value(x, z, 2.2f, 34), soft = l.N("soft", 3);
                    h += l.F(1) * (Bump(l.F(0) / 2, l.F(0) / 2 + soft, d) * (0.85f + 0.3f * _noise.Value(x, z, 11, 35)) + 0.05f * Math.Min(20, Math.Max(0, d - l.F(0) / 2 - soft))); break;
                }
                // hump x z radius high: a mound, or a hollow with a minus
                case "hump": { float q = Vector2.Distance(p, new(l.F(0), l.F(1))) / l.F(2); if (q < 1) h += l.F(3) * (1 - q * q) * (1 - q * q); break; }
            }
        return h;
    }

    float Leaving(float x, float z) => _paths.Count == 0 ? 99 : _paths.Min(p => Along(p.Line, new(x, z), out _) - p.Wide / 2);

    /// <summary>The land as it will be: path heights smoothed along the way, level places.</summary>
    float Shape(float x, float z)
    {
        float h = Raw(x, z); var p = new Vector2(x, z);
        for (int i = 0; i < _paths.Count; i++)
        {
            var (line, wide, _) = _paths[i]; float d = Along(line, p, out float t); float share = 1 - Bump(wide * 0.5f, wide * 0.5f + 2.6f, d);
            if (share <= 0) continue;
            var ys = _pathY[i]; float k = Math.Clamp(t, 0, ys.Length - 1.001f); int n = (int)k; float y = ys[n] + (ys[n + 1] - ys[n]) * (k - n);
            h += (y - 0.06f - h) * share * 0.92f;
        }
        foreach (var f in _flats) { float d = Vector2.Distance(p, f.At); h += (f.Y - h) * (1 - Bump(f.R, f.R + f.Soft, d)); }
        return h;
    }
    readonly List<float[]> _pathY = new();

    float Ground(float x, float z)
    {
        if (_grid == null) return Shape(x, z);
        float fx = (x - _gx) / Step, fz = (z - _gz) / Step; int c = (int)MathF.Floor(fx), r = (int)MathF.Floor(fz);
        if (c < 0 || r < 0 || c >= _gc - 1 || r >= _gr - 1) return Shape(x, z);
        float u = fx - c, v = fz - r, a = _grid[r * _gc + c], b = _grid[r * _gc + c + 1], d = _grid[(r + 1) * _gc + c], e = _grid[(r + 1) * _gc + c + 1];
        return u >= v ? a + (b - a) * u + (e - b) * v : a + (d - a) * v + (e - d) * u;
    }

    // ---- making --------------------------------------------------------------------------------------------------

    void All()
    {
        var clock = Stopwatch.StartNew();
        foreach (var (line, _, _) in _paths)
        {
            var y = line.Select(p => Raw(p.X, p.Y)).ToArray();
            for (int round = 0; round < 14; round++) for (int i = 1; i + 1 < y.Length; i++) y[i] = (y[i - 1] + y[i] * 2 + y[i + 1]) / 4;
            _pathY.Add(y);
        }
        // level x z radius [soft=]
        foreach (var l in _r.All("level")) _flats.Add((new(l.F(0), l.F(1)), l.F(2), Shape(l.F(0), l.F(1)) + l.N("up", 0), l.N("soft", 2.5f)));
        // state <name> <first value|next|...>
        foreach (var l in _r.All("state")) Room.States.Add(new RoomState { Name = l.S(0), Values = l.S(1).Split('|') });
        // through <state> <value>: a thing of that state one passes, as a door that opens to a push
        foreach (var l in _r.All("through")) Through.Add(l.S(0) + "=" + l.S(1));
        // wade <state> <value>: the water of that state is shallow all over, a ford or a wet meadow: one walks through it as through water that is always there
        foreach (var l in _r.All("wade")) Wading.Add(l.S(0) + "=" + l.S(1));
        Heights(); Layers(); Shapes(); Things(); Floor(); Places(); Closed(); Surface.Shut(this, _game); GrassTufts(); if (_lit) Bake(); else Dark();
        Room.Ground = new RoomGround(_gx, _gz, Step, _gc, _gr, _walk!, _closed!);
        Trail.Room = Room.Write();
        Notes.Add($"made in {clock.Elapsed.TotalSeconds:0.0} s: {Trail.Land.Meshes().Sum(m => m.Index.Count) / 3 + Trail.Around.Meshes().Sum(m => m.Index.Count) / 3} triangles of land, {Trail.Bodies.Sum(b => b.Index.Count) / 3} of bodies, {Trail.Props.Count} things, {Trail.Grass.Sum(g => g.Tufts.Count)} tufts, {Room.Blocks.Count} blocks");
        Check.Run(this, _game, _r);
    }

    void Heights()
    {
        _gx = -_w / 2; _gz = -_d / 2; _gc = (int)(_w / Step) + 1; _gr = (int)(_d / Step) + 1;
        var g = new float[_gc * _gr];
        Parallel.For(0, _gr, r => { for (int c = 0; c < _gc; c++) g[r * _gc + c] = Shape(_gx + c * Step, _gz + r * Step); });
        // the edge runs straight from one coarse corner to the next, so that no gap opens to the land around
        int k = (int)(Coarse / Step); float Edge(int c, int r) => g[r * _gc + c];
        for (int c = 0; c < _gc; c++) foreach (int r in new[] { 0, _gr - 1 }) { int a = Math.Min(c / k * k, _gc - 1 - k); g[r * _gc + c] = Edge(a, r) + (Edge(a + k, r) - Edge(a, r)) * (c - a) / k; }
        for (int r = 0; r < _gr; r++) foreach (int c in new[] { 0, _gc - 1 }) { int a = Math.Min(r / k * k, _gr - 1 - k); g[r * _gc + c] = Edge(c, a) + (Edge(c, a + k) - Edge(c, a)) * (r - a) / k; }
        for (int i = 0; i < g.Length; i++) g[i] = MathF.Round(g[i] * 100) / 100;
        _grid = g;
        Fill(Trail.Land, _gx, _gz, Step, _gc, _gr);
        int n = (int)(Beyond / Coarse); var around = Trail.Around;
        Fill(around, _gx - n * Coarse, _gz - n * Coarse, Coarse, (int)(_w / Coarse) + 2 * n + 1, (int)(_d / Coarse) + 2 * n + 1);
        around.Hole = new bool[(around.Columns - 1) * (around.Rows - 1)];
        for (int r = 0; r < around.Rows - 1; r++) for (int c = 0; c < around.Columns - 1; c++) around.Hole[r * (around.Columns - 1) + c] = c >= n && r >= n && c < around.Columns - 1 - n && r < around.Rows - 1 - n;
        void Fill(TrailLand l, float x, float z, float step, int cols, int rows)
        {
            (l.X, l.Z, l.Step, l.Columns, l.Rows) = (x, z, step, cols, rows); l.Height = new short[cols * rows];
            for (int r = 0; r < rows; r++) for (int c = 0; c < cols; c++)
            {
                float px = x + c * step, pz = z + r * step; bool on = px >= _gx - 0.01f && pz >= _gz - 0.01f && px <= -_gx + 0.01f && pz <= -_gz + 0.01f;
                l.Height[r * cols + c] = (short)MathF.Round((on ? g[Math.Clamp((int)MathF.Round((pz - _gz) / Step), 0, _gr - 1) * _gc + Math.Clamp((int)MathF.Round((px - _gx) / Step), 0, _gc - 1)] : Shape(px, pz)) * 100);
            }
        }
    }

    static float SlopeOf(TrailLand l, int c, int r) { var n = l.Normal(c, r); return MathF.Sqrt(Math.Max(0, 1 - n.Y * n.Y)) / Math.Max(n.Y, 0.01f); }

    /// <summary>layer &lt;name&gt; &lt;picture&gt; metres= [slope=from,to] [near=path name] [patch=size,share]; the first covers everything.</summary>
    void Layers()
    {
        var lines = _r.All("layer").ToList(); if (lines.Count == 0) throw new FormatException("no layer");
        foreach (var land in new[] { Trail.Land, Trail.Around })
            foreach (var l in lines)
            {
                string picture = l.S(1); int slash = picture.LastIndexOf('/');
                var layer = new TrailLayer { Texture = picture[(slash + 1)..], Folders = picture[..slash], Metres = l.N("metres", 4) * (land == Trail.Around ? 1.7f : 1), Side = l.T("side") == "yes" };
                if (land.Layers.Count > 0)
                {
                    layer.Share = new byte[land.Columns * land.Rows]; int salt = l.S(0).Sum(c => c) + 100;
                    var slope = l.T("slope").Split(',', StringSplitOptions.RemoveEmptyEntries).Select(float.Parse).ToArray(); var patch = l.T("patch").Split(',', StringSplitOptions.RemoveEmptyEntries).Select(float.Parse).ToArray();
                    var spots = _r.All("spot").Where(s => s.S(0) == l.S(0)).ToList(); var ways = _paths.Where(p => p.Layer == l.S(0)).ToList();
                    Parallel.For(0, land.Rows, r =>
                    {
                        for (int c = 0; c < land.Columns; c++)
                        {
                            var p = land.At(c, r); float s = 0; var q = new Vector2(p.X, p.Z); float ragged = _noise.Rough(p.X, p.Z, 2.4f, salt);
                            foreach (var w in ways) s = Math.Max(s, 1 - Bump(w.Wide * 0.22f, w.Wide * 0.5f + 0.7f, Along(w.Line, q, out _) + ragged * 0.9f));
                            if (slope.Length == 2) s = Math.Max(s, Bump(slope[0], slope[1], SlopeOf(land, c, r) + ragged * 0.12f));
                            if (patch.Length == 2) s = Math.Max(s, Bump(1 - patch[1] * 2, 1.25f - patch[1] * 2, _noise.Rough(p.X, p.Z, patch[0], salt + 9)) * 0.9f);
                            // spot <layer> x z radius [share=]
                            foreach (var o in spots) s = Math.Max(s, (1 - Bump(o.F(3) * 0.45f, o.F(3), Vector2.Distance(q, new(o.F(1), o.F(2))) + ragged * o.F(3) * 0.35f)) * o.N("share", 1));
                            layer.Share[r * land.Columns + c] = (byte)(Math.Clamp(s, 0, 1) * 255);
                        }
                    });
                    if (land == Trail.Around && layer.Share.All(s => s == 0)) continue;
                }
                land.Layers.Add(layer);
            }
    }

    /// <summary>when=state=value on a line or its set, checked against the map's "state" lines.</summary>
    string Condition(Recipe.Line l, string otherwise = "")
    {
        string when = l.T("when", otherwise);
        foreach (var (state, values) in RoomWhen.Parse(when).Terms) if (Room.State(state) is not { } s || values.Any(v => !s.Values.Contains(v))) throw l.Bad($"no such state: {when}");
        return when;
    }

    /// <summary>What a new copy of the map begins with is there.</summary>
    public bool AtFirst(string when) => RoomWhen.Parse(when).Holds(Room.Start);

    void Shapes()
    {
        foreach (var l in _r.Lines)
            if (l.Word == "set")
            {
                float x = l.F(1), z = l.F(2), y = Ground(x, z) + l.N("up", 0);
                var f = new Bodies.Frame(new(x, y, z), l.N("turn", 0));
                foreach (var part in l.Inside)
                {
                    _bodies.When = Condition(part, l.T("when"));
                    if (part.Word == "lamp") Trail.Lamps.Add(new TrailLamp { When = _bodies.When, Kind = part.S(0), At = f.Of(new(part.F(1), part.F(2), part.F(3))), Range = part.F(4), Strength = part.F(5) });
                    else if (part.Word == "prop") Prop(part, f.Of(new(part.F(1), 0, part.F(2))), f.Turn);
                    else _bodies.Add(part, f);
                }
                _bodies.When = "";
            }
            else if (l.Word is "wall" or "rock") { _bodies.When = Condition(l); _bodies.Add(l, new Bodies.Frame(Vector3.Zero, 0)); _bodies.When = ""; }
            // rocks <picture> <how many> <smallest> <biggest> x z radius [keep=]
            else if (l.Word == "rocks")
                Scatter(l, (int)l.F(1), new(l.F(4), l.F(5)), l.F(6), l.N("keep", 1.4f), p => _bodies.Rock(l, l.S(0), new(p.X, 0, p.Y), l.F(2) + (l.F(3) - l.F(2)) * MathF.Pow(_noise.Next(), 2.2f), l.N("flat", 0.7f)));
        foreach (var b in _bodies.Blocks) Room.Blocks.Add(new RoomBlock { Piece = b.Name, X = b.At.X, Z = b.At.Z, HalfX = b.HalfX, HalfZ = b.HalfZ, Turn = b.Turn, Bottom = b.Bottom, Top = b.Top, When = RoomWhen.Parse(b.When) });
        foreach (var m in _bodies.Meshes) if (m.Index.Count > 0) { m.Camera &= AtFirst(m.When); Trail.Bodies.Add(m); } // the camera isn't stopped by what isn't there yet
        foreach (var l in _r.All("lamp")) Trail.Lamps.Add(new TrailLamp { When = Condition(l), Kind = l.S(0), At = new(l.F(1), Ground(l.F(1), l.F(3)) + l.F(2), l.F(3)), Range = l.F(4), Strength = l.F(5) });
        // weather travels as a lamp without light: the game's own rain or mist over the whole map, as strong as its strength
        foreach (var l in _r.All("weather"))
        {
            if (l.S(0) is not ("rain" or "mist") || l.F(1) is <= 0 or > 1) throw l.Bad("weather <rain or mist> <strength 0 to 1>");
            Trail.Lamps.Add(new TrailLamp { When = Condition(l), Kind = l.S(0), Range = 1, Strength = l.F(1) });
        }
        foreach (var l in _r.All("sound")) Trail.Sounds.Add(new TrailSound { Sound = l.S(0), At = new(l.F(1), Ground(l.F(1), l.F(2)) + 1, l.F(2)), Radius = l.F(3) });
    }

    readonly List<(Vector2 At, float R)> _taken = new();

    /// <summary>Throws places into a circle: off the paths, off what stands, apart from each other.</summary>
    void Scatter(Recipe.Line l, int count, Vector2 at, float radius, float keep, Action<Vector2> put, float leaves = 0)
    {
        float apart = l.N("apart", 1), inner = l.N("beyond", 0), steepest = l.N("steep", 9), ledge = l.N("least", 0); int done = 0;
        for (int tries = 0; tries < count * 60 && done < count; tries++)
        {
            float a = _noise.Next(0, 2 * MathF.PI), d = MathF.Sqrt(_noise.Next(inner * inner / (radius * radius), 1)) * radius; var p = at + new Vector2(MathF.Sin(a), MathF.Cos(a)) * d;
            if (Leaving(p.X, p.Y) < keep) continue;
            if (Spots().Any(s => Vector2.Distance(s, p) < Math.Max(keep + 0.6f, leaves > 0 ? leaves + FreeOfLeaves : 0))) continue;
            if (_taken.Any(t => Vector2.Distance(t.At, p) < apart)) continue;
            if (_bodies.Blocks.Any(b => new RoomBlock { X = b.At.X, Z = b.At.Z, HalfX = b.HalfX, HalfZ = b.HalfZ, Turn = b.Turn }.Distance(p.X, p.Y) < 0.5f)) continue;
            float slope = Math.Max(MathF.Abs(Ground(p.X + 0.5f, p.Y) - Ground(p.X - 0.5f, p.Y)), MathF.Abs(Ground(p.X, p.Y + 0.5f) - Ground(p.X, p.Y - 0.5f)));
            if (slope > steepest || slope < ledge) continue;
            _taken.Add((p, apart)); put(p); done++;
        }
        if (done < count) Notes.Add($"line {l.Number}: room for {done} of {count}");
    }

    /// <summary>So many metres round everybody's place no bush grows, measured from its outermost leaves.</summary>
    public const float FreeOfLeaves = 2;
    public readonly List<(Vector2 At, float R, int Line, string When)> Bushes = new();

    /// <summary>Half the width of a cut piece that has no trunk: a bush, in the way of the eye down to the ground. 0 = a tree or a thing.</summary>
    float LeavesOf(string name) => int.TryParse(name, out _) || _r.All("piece").LastOrDefault(p => p.S(0) == name) is not { } piece || piece.N("trunk", 0) > 0 ? 0 : Math.Max(piece.F(5), piece.F(7)) / 2;

    IEnumerable<Vector2> Spots() => _r.All("place").Select(l => new Vector2(l.F(1), l.F(2))).Concat(_r.All("thing").Select(l => new Vector2(l.F(1), l.F(2)))).Concat(_r.All("foe").Select(l => new Vector2(l.F(1), l.F(2))));

    TrailThing Named(Recipe.Line l, string name, out Recipe.Line? piece)
    {
        piece = null;
        if (int.TryParse(name, out int id)) return new TrailThing { Model = $"object/{id}.gm", Folders = "object;SCENE;SCENE/024/001;SCENE/001/001;object/actor/misc" };
        // piece <name> <model> cx cy cz sx sy sz folders=.. [trunk=] [sink=]
        piece = _r.All("piece").LastOrDefault(p => p.S(0) == name) ?? throw l.Bad($"no piece \"{name}\"");
        return new TrailThing { Model = piece.S(1), Folders = piece.T("folders", "SCENE"), Center = new(piece.F(2), piece.F(3), piece.F(4)), Size = new(piece.F(5), piece.F(6), piece.F(7)) };
    }

    /// <summary>Where the trunks meet the ground, seen from the piece's middle: a palm that leans, or a tree with more leaves on one side,
    /// stands metres beside it, and a group has several. What is seen in the lowest 80 cm, in heaps two metres apart; when a heap is wider
    /// than a trunk (leaves down to the ground, a hut) the piece blocks in its middle, as before. feet=x,z/x,z in pieces.txt says it by hand.</summary>
    public static List<Vector3> Stems(List<TrailMesh> meshes, float trunk, string feet = "")
    {
        if (feet != "") return feet.Split('/').Select(f => { var a = f.Split(',').Select(float.Parse).ToArray(); return new Vector3(a[0], 0, a[1]); }).ToList();
        var middle = new List<Vector3> { Vector3.Zero };
        if (trunk is < 0.1f or > 1) return middle;
        float low = meshes.SelectMany(m => m.Pos).Min(v => v.Y);
        var left = meshes.SelectMany(m => m.Pos).Where(v => v.Y < low + 0.8f).ToList(); var stems = new List<Vector3>();
        while (left.Count > 0)
        {
            var heap = new List<Vector3> { left[0] }; left.RemoveAt(0);
            for (int i = 0; i < heap.Count; i++) { var c = heap[i]; heap.AddRange(left.Where(v => Flat(v, c) < 1.9f)); left.RemoveAll(v => Flat(v, c) < 1.9f); }
            float x0 = heap.Min(v => v.X), x1 = heap.Max(v => v.X), z0 = heap.Min(v => v.Z), z1 = heap.Max(v => v.Z);
            if (x1 - x0 > 2.6f || z1 - z0 > 2.6f) return middle;
            stems.Add(new((x0 + x1) / 2, 0, (z0 + z1) / 2));
        }
        var all = stems.Aggregate(Vector3.Zero, (a, b) => a + b) / stems.Count; // crossed pictures whose corners alone reach the ground
        return stems.Count > 4 || stems.Count > 2 && Flat(all, Vector3.Zero) < 0.5f ? middle : stems;
        static float Flat(Vector3 a, Vector3 b) => MathF.Sqrt((a.X - b.X) * (a.X - b.X) + (a.Z - b.Z) * (a.Z - b.Z));
    }

    readonly Dictionary<string, List<TrailMesh>?> _things = new();
    readonly Dictionary<TrailProp, Vector3> _tints = new();

    /// <summary>prop &lt;number or piece&gt; x z [turn=] [scale=] [up=] [block=no] [id=]</summary>
    void Prop(Recipe.Line l, Vector3 at, float turn = 0, float? scale = null, float? ownTurn = null)
    {
        var thing = Named(l, l.S(0), out var piece);
        if (!_things.TryGetValue(thing.Key, out var meshes))
        {
            try { meshes = thing.Load(_game); } catch (FormatException e) { meshes = null; Problems.Add($"line {l.Number}: {e.Message}"); }
            _things[thing.Key] = meshes;
            foreach (var m in meshes ?? new()) if (m.Texture.Length > 0 && _game.FindTexture(m.Texture, m.Folders.Split(';')) == null) Problems.Add($"line {l.Number}: {l.S(0)} has no picture {m.Texture}");
        }
        if (meshes == null) return;
        var lo = meshes.SelectMany(m => m.Pos).Aggregate(Vector3.Min); var hi = meshes.SelectMany(m => m.Pos).Aggregate(Vector3.Max);
        float s = scale ?? l.N("scale", 1);
        string when = Condition(l, _bodies.When);
        var p = new TrailProp { Id = l.T("id"), When = when, Thing = thing, Turn = turn + (ownTurn ?? l.N("turn", 0)), Scale = s, Camera = piece == null && l.T("camera", hi.Y - lo.Y > 1.6f ? "yes" : "no") == "yes" };
        p.At = new(at.X, 0, at.Z);
        if (piece == null) p.At -= p.Direction(new Vector3((lo.X + hi.X) / 2, 0, (lo.Z + hi.Z) / 2)) * s; // round its own middle
        // it stands on the lowest ground under it, a hand deep
        float foot = piece != null ? 0.5f : Math.Min(1.2f, Math.Max(hi.X - lo.X, hi.Z - lo.Z) * s * 0.35f);
        float y = new[] { (0f, 0f), (foot, 0f), (-foot, 0f), (0f, foot), (0f, -foot) }.Min(o => Ground(at.X + o.Item1, at.Z + o.Item2));
        p.At.Y = (l.T("on") == "" ? y : at.Y) + l.N("up", 0) - lo.Y * (piece == null ? s : 0) - (piece?.N("sink", 0) ?? 0) * s;
        if (l.Named.ContainsKey("tint")) _tints[p] = l.Tint;
        if (l.T("id") != "") Trail.Clicked[l.T("id")] = Trail.Props.Count;
        if (piece != null && LeavesOf(l.S(0)) is > 0 and var leaves) Bushes.Add((new(at.X, at.Z), leaves * s, l.Number, when));
        Trail.Props.Add(p); _taken.Add((new(at.X, at.Z), 0.6f));
        if (l.T("block") == "no") return;
        if (piece != null) { float t = piece.N("trunk", 0) * s; if (t > 0) foreach (var stem in Stems(meshes, piece.N("trunk", 0), piece.T("feet")).Select(v => at + p.Direction(v) * s)) Room.Blocks.Add(new RoomBlock { Piece = l.S(0), When = RoomWhen.Parse(when), X = stem.X, Z = stem.Z, HalfX = t, HalfZ = t, Bottom = y - 0.5f, Top = y + 3 }); return; }
        if ((hi.Y - lo.Y) * s < 0.4f) return;
        Room.Blocks.Add(new RoomBlock { Piece = l.S(0), When = RoomWhen.Parse(when), X = at.X, Z = at.Z, HalfX = (hi.X - lo.X) / 2 * s, HalfZ = (hi.Z - lo.Z) / 2 * s, Turn = ((p.Turn % 360) + 360) % 360, Bottom = p.At.Y + lo.Y * s, Top = p.At.Y + hi.Y * s });
    }

    void Things()
    {
        foreach (var l in _r.All("prop")) Prop(l, new(l.F(1), Ground(l.F(1), l.F(2)), l.F(2)));
        // scatter <number or piece,...> <how many> x z radius [size=from,to] [keep=] [apart=] [beyond=] [steep=]
        foreach (var l in _r.All("scatter"))
        {
            var kinds = l.S(0).Split(','); var size = l.T("size", "1,1").Split(',').Select(float.Parse).ToArray();
            Scatter(l, (int)l.F(1), new(l.F(2), l.F(3)), l.F(4), l.N("keep", 1.6f), p =>
            {
                var one = new Recipe.Line { Number = l.Number, File = l.File, Word = l.Word, Args = new() { kinds[(int)(_noise.Next() * kinds.Length * 0.9999f)] } };
                foreach (var n in l.Named) one.Named[n.Key] = n.Value;
                Prop(one, new(p.X, Ground(p.X, p.Y), p.Y), 0, _noise.Next(size[0], size[1]), _noise.Next(0, 360));
            }, kinds.Max(LeavesOf) * size[1]);
        }
    }

    internal const string Animal = "animal";

    /// <summary>Places with in=yes: somebody lies in his bed, sits in the pool or on the wall; one talks to him from beside it.</summary>
    public readonly HashSet<string> Inside = new();

    void Places()
    {
        foreach (var l in _r.Lines.Where(l => l.Word is "place" or "foe")) if (l.T("in") == "yes") Inside.Add(l.S(0));
        // place <name> x z facing [radius=]; foe <name> x z facing; thing <name> x z radius [kind=look|chest|dig|...]
        // body=length,width[,height]: a big animal stands (or lies) there, and nobody walks through it; it looks along its length
        foreach (var l in _r.Lines.Where(l => l.Word is "place" or "foe"))
        {
            if (l.T("body") is { Length: > 0 } body)
            {
                float[] size = body.Split(',').Select(float.Parse).ToArray(); if (size.Length < 2) throw l.Bad("body=length,width");
                float y = Walk(l.F(1), l.F(2));
                Room.Blocks.Add(new RoomBlock { Piece = Animal, X = l.F(1), Z = l.F(2), HalfX = size[1] / 2, HalfZ = size[0] / 2, Turn = ((l.F(3) % 360) + 360) % 360, Bottom = y - 0.5f, Top = y + (size.Length > 2 ? size[2] : 1.4f), When = RoomWhen.Parse(Condition(l)) });
            }
            Room.Places.Add(new RoomPlace { Name = l.S(0), X = l.F(1), Y = Walk(l.F(1), l.F(2)), Z = l.F(2), Facing = l.F(3), Radius = l.N("radius", 0) });
        }
        foreach (var l in _r.All("thing"))
            Room.Triggers.Add(new RoomTrigger { Id = l.S(0), On = "use", X = l.F(1), Y = Walk(l.F(1), l.F(2)), Z = l.F(2), Radius = l.F(3), Kind = l.T("kind", "look"), When = RoomWhen.Parse(Condition(l)) });
    }

    bool[]? _closed;

    /// <summary>Closed is what is too steep, the land's edge, and every spot one cannot reach from the way in.</summary>
    void Closed()
    {
        const float steepest = 0.77f, margin = 1.5f;
        int cols = _gc - 1, rows = _gr - 1; var closed = new bool[cols * rows];
        for (int r = 0; r < rows; r++) for (int c = 0; c < cols; c++)
        {
            int at = r * _gc + c; float a = _walk![at], b = _walk[at + 1], d = _walk[at + _gc], e = _walk[at + _gc + 1];
            float slope = MathF.Max(MathF.Sqrt((b - a) * (b - a) + (e - b) * (e - b)), MathF.Sqrt((e - d) * (e - d) + (d - a) * (d - a))) / Step;
            float x = _gx + (c + 0.5f) * Step, z = _gz + (r + 0.5f) * Step;
            closed[r * cols + c] = slope > steepest || _deep![at] || _deep[at + 1] || _deep[at + _gc] || _deep[at + _gc + 1] || MathF.Abs(x) > _w / 2 - margin || MathF.Abs(z) > _d / 2 - margin;
        }
        // bounds <radius> or a line of points: nobody walks beyond
        if (_r.One("bounds") is { } bound)
            for (int r = 0; r < rows; r++) for (int c = 0; c < cols; c++)
            {
                float x = _gx + (c + 0.5f) * Step, z = _gz + (r + 0.5f) * Step; bool inside = false; var p = bound.Points;
                for (int i = 0, j = p.Count - 1; i < p.Count; j = i++) if (p[i][1] > z != p[j][1] > z && x < (p[j][0] - p[i][0]) * (z - p[i][1]) / (p[j][1] - p[i][1]) + p[i][0]) inside = !inside;
                if (!inside) closed[r * cols + c] = true;
            }
        // a single steep square in the open is no wall, a single open one in the steep no room
        for (int round = 0; round < 3; round++)
        {
            var was = (bool[])closed.Clone();
            for (int r = 1; r < rows - 1; r++) for (int c = 1; c < cols - 1; c++)
            {
                int n = 0; for (int k = 0; k < 9; k++) if (k != 4 && was[(r + k / 3 - 1) * cols + c + k % 3 - 1]) n++;
                if (!was[r * cols + c] && n >= 6) closed[r * cols + c] = true;
            }
        }
        _closed = closed;
        var way = Room.Place("entrance"); if (way == null) { Problems.Add("no place \"entrance\""); return; }
        // what one reaches, on the grid people walk on
        Room.Ground = new RoomGround(_gx, _gz, Step, _gc, _gr, _walk!, closed);
        var grid = NavGrid.FromRoom(Room, Room.Blocks); var start = grid.Cell(way.X, way.Z);
        if (!grid.IsOpen(start.X, start.Z)) { Problems.Add("the way in stands in something"); return; }
        var seen = new bool[grid.Width * grid.Height]; var todo = new Queue<(int X, int Z)>(); todo.Enqueue(start); seen[start.Z * grid.Width + start.X] = true;
        while (todo.Count > 0) { var (x, z) = todo.Dequeue(); foreach (var (a, b) in new[] { (x + 1, z), (x - 1, z), (x, z + 1), (x, z - 1) }) if (grid.IsOpen(a, b) && !seen[b * grid.Width + a]) { seen[b * grid.Width + a] = true; todo.Enqueue((a, b)); } }
        Reached = seen.Count(s => s) * grid.CellSize * grid.CellSize;
        for (int r = 0; r < rows; r++) for (int c = 0; c < cols; c++)
        {
            if (closed[r * cols + c]) continue;
            bool any = false; float x = _gx + (c + 0.5f) * Step, z = _gz + (r + 0.5f) * Step;
            for (int k = 0; k < 9 && !any; k++) { var (a, b) = grid.Cell(x + (k % 3 - 1) * 0.5f, z + (k / 3 - 1) * 0.5f); any = a >= 0 && b >= 0 && a < grid.Width && b < grid.Height && seen[b * grid.Width + a]; }
            if (!any) closed[r * cols + c] = true;
        }
    }
    public float Reached;

    /// <summary>Where the floor one sees is not the one people walk on (Surface).</summary>
    public List<Surface.Fault> Floors(ResourceLocator game) => Surface.Faults(this, game, RoomFile.Parse(Room.Write().Split('\n')));

    float[]? _walk; bool[]? _deep;

    /// <summary>The height one walks at: the land, and over it the planks, rafts, hulls and heaps one sees there; the land itself is drawn as
    /// it was. A step up of more than the walker takes closes itself, as steep land does (Closed). Water over the knees is closed.</summary>
    void Floor()
    {
        _walk = (float[])_grid!.Clone(); _deep = new bool[_walk.Length];
        Room.Ground = new RoomGround(_gx, _gz, Step, _gc, _gr, _grid, new bool[(_gc - 1) * (_gr - 1)]);
        var seen = new Surface(this, _game, _gx, _gz, Step, _gc, _gr); var up = new float[_walk.Length];
        var always = Room.Blocks.Where(b => b.When.Terms.Count == 0).ToList();
        var shut = new float[up.Length];
        for (int i = 0; i < up.Length; i++)
        {
            float top = float.NaN; foreach (var s in seen.Seen) if (!s.Water && s.When.Length == 0 && !(s.Top[i] <= top) && !float.IsNaN(s.Top[i])) top = s.Top[i];
            if (float.IsNaN(top) || top - _grid[i] < 0.12f || top < seen.WaterAt(i) + Surface.OverWater) continue;
            var (x, z) = seen.At(i); foreach (var b in always) if (b.Top > _grid[i] + RoomFile.StepUp && b.Bottom < _grid[i] + RoomFile.Headroom && b.Distance(x, z) <= 0) shut[i] = shut[i] == 0 ? b.Top : Math.Max(shut[i], b.Top);
            if (shut[i] != 0) continue;
            up[i] = top;
        }
        // a stone or a bucket is no floor
        foreach (var group in Surface.Groups(up.Select(u => u != 0).ToArray(), _gc)) if (group.Count >= 4) foreach (int i in group) _walk[i] = MathF.Round(up[i] * 100) / 100;
        // round trunks side by side are one floor: the dips between them are filled
        var high = new float[_walk.Length];
        for (int i = 0; i < high.Length; i++) { high[i] = _walk[i]; Around(i, k => { if (_walk[k] != _grid[k]) high[i] = Math.Max(high[i], _walk[k]); }); }
        for (int i = 0; i < high.Length; i++) { float least = high[i]; Around(i, k => least = Math.Min(least, high[k])); if (least - _walk[i] is > 0.05f and < 0.6f && shut[i] == 0) up[i] = least; else up[i] = _walk[i]; }
        for (int i = 0; i < high.Length; i++) _walk[i] = up[i];
        void Around(int i, Action<int> act) { for (int k = 0; k < 9; k++) { int c = i % _gc + k % 3 - 1, r = i / _gc + k / 3 - 1; if (c >= 0 && r >= 0 && c < _gc && r < _gr) act(r * _gc + c); } }
        // a floor goes on under the wall that stands on it
        var floor = (float[])_walk.Clone();
        for (int i = 0; i < shut.Length; i++)
            if (shut[i] != 0)
                for (int k = 0; k < 9; k++) { int c = i % _gc + k % 3 - 1, r = i / _gc + k / 3 - 1; if (c >= 0 && r >= 0 && c < _gc && r < _gr && shut[r * _gc + c] == 0 && floor[r * _gc + c] != _grid[r * _gc + c] && floor[r * _gc + c] + RoomFile.StepUp + 0.05f < shut[i]) _walk[i] = Math.Max(_walk[i], floor[r * _gc + c]); }
        for (int i = 0; i < _deep.Length; i++) _deep[i] = seen.WaterAt(i) - _walk[i] > Surface.Wade;
    }

    /// <summary>The height people stand at.</summary>
    float Walk(float x, float z)
    {
        if (_walk == null) return Ground(x, z);
        var keep = _grid; _grid = _walk; float y = Ground(x, z); _grid = keep; return y;
    }

    /// <summary>grass &lt;type&gt; &lt;tufts a square metre&gt; [keep=] [layer=name it does not grow on] [tint=] [patch=size,share]</summary>
    void GrassTufts()
    {
        foreach (var l in _r.All("grass"))
        {
            var g = new TrailGrass { Type = (int)l.F(0) }; if (l.Named.ContainsKey("tint")) g.Colour = l.Tint;
            var bare = l.T("bare").Split(',', StringSplitOptions.RemoveEmptyEntries).Select(n => _r.All("layer").ToList().FindIndex(x => x.S(0) == n)).ToArray(); if (bare.Any(b => b < 0)) throw l.Bad("no such layer");
            var patch = l.T("patch", "7,0.6").Split(',').Select(float.Parse).ToArray(); var frames = l.T("frames").Split(',', StringSplitOptions.RemoveEmptyEntries).Select(int.Parse).ToArray(); float per = 1 / MathF.Sqrt(l.F(1)), reach = l.N("reach", 14); int salt = 300 + l.Number;
            for (float z = -_d / 2 - reach; z < _d / 2 + reach; z += per) for (float x = -_w / 2 - reach; x < _w / 2 + reach; x += per)
            {
                float px = x + _noise.Next() * per, pz = z + _noise.Next() * per, dice = _noise.Next(), turn = _noise.Next(), size = _noise.Next(), frame = _noise.Next();
                float want = Bump(1 - patch[1] * 2, 1.5f - patch[1] * 2, _noise.Rough(px, pz, patch[0], salt)); if (dice > want || Leaving(px, pz) < l.N("keep", 0.3f)) continue;
                float slope = MathF.Abs(Ground(px + 0.4f, pz) - Ground(px - 0.4f, pz)) + MathF.Abs(Ground(px, pz + 0.4f) - Ground(px, pz - 0.4f)); if (slope > 0.8f) continue;
                bool on = false; int c = (int)MathF.Round((px - _gx) / Step), r = (int)MathF.Round((pz - _gz) / Step);
                if (c >= 0 && r >= 0 && c < _gc && r < _gr) foreach (int b in bare) if (Trail.Land.Layers[b].Share[r * _gc + c] > 110) on = true;
                if (on || Room.Blocks.Any(b => b.Distance(px, pz) < 0.1f)) continue;
                if (g.Tufts.Count < 60000) g.Tufts.Add((new(px, Ground(px, pz) - 0.03f, pz), turn, size, frames.Length == 0 ? (int)(frame * 255) : frames[(int)(frame * 0.999f * frames.Length)]));
            }
            Trail.Grass.Add(g);
        }
    }

    // ---- light ---------------------------------------------------------------------------------------------------

    void Dark()
    {
        foreach (var land in new[] { Trail.Land, Trail.Around }) land.Light = new uint[land.Height.Length];
        foreach (var m in Trail.Bodies) m.Rgba.AddRange(new uint[m.Pos.Count]);
        foreach (var p in Trail.Props) p.Light = new uint[1];
    }

    void Bake()
    {
        var toSun = Light.ToSun(Trail.Hour); var c = Light.Colours(Trail.Hour, Trail.Haze);
        var light = new Light(Ground, Trail.Land.Height.Max() / 100f + 6, Math.Max(_w, _d) * 1.5f);
        foreach (var m in Trail.Bodies.Where(m => AtFirst(m.When))) for (int i = 0; i < m.Index.Count; i += 3) light.Shade(m.Pos[m.Index[i]], m.Pos[m.Index[i + 1]], m.Pos[m.Index[i + 2]], 1);
        foreach (var p in Trail.Props.Where(p => AtFirst(p.When)))
            foreach (var m in _things[p.Thing.Key]!) { float dense = Dense(m); for (int i = 0; i < m.Index.Count; i += 3) light.Shade(p.Place(m.Pos[m.Index[i]]), p.Place(m.Pos[m.Index[i + 1]]), p.Place(m.Pos[m.Index[i + 2]]), dense); }
        // only fire gives light, and what is not there at first must not show on the ground before its time
        var lamps = Trail.Lamps.Where(l => l.Kind is "fire" or "flames" && AtFirst(l.When)).ToList();
        float dark = _r.One("shadow")?.F(0) is float s ? 1 - s : 0.45f;
        var tint = _r.One("tint")?.Whole ?? Vector3.One;
        // soil <r,g,b>: the colour of the ground alone, all its pictures together
        var soil = tint * (_r.One("soil")?.Whole ?? Vector3.One);
        foreach (var land in new[] { Trail.Land, Trail.Around })
        {
            land.Light = new uint[land.Height.Length];
            Parallel.For(0, land.Rows, r => { for (int k = 0; k < land.Columns; k++) land.Light[r * land.Columns + k] = TrailMesh.Pack(Soft(light.At(land.At(k, r), land.Normal(k, r), false, toSun, c, lamps, dark)) * soil * (1 + 0.07f * _noise.Rough(land.At(k, r).X, land.At(k, r).Z, 5, 90))); });
        }
        foreach (var m in Trail.Bodies)
        {
            var shine = _bodies.Shine[m]; var o = new uint[m.Pos.Count];
            Parallel.For(0, o.Length, i => { var q = Soft(light.At(m.Pos[i], m.Nrm[i], false, toSun, c, lamps, dark)) * shine[i].Tint; o[i] = TrailMesh.Pack(Vector3.Lerp(q, shine[i].Tint * 0.95f, Math.Min(1, shine[i].Glow))); });
            m.Rgba.AddRange(o);
        }
        foreach (var p in Trail.Props)
        {
            var all = new List<uint>();
            foreach (var m in _things[p.Thing.Key]!)
            {
                var o = new uint[m.Pos.Count]; bool leaf = Dense(m) < 1; var own = _tints.GetValueOrDefault(p, Vector3.One);
                Parallel.For(0, o.Length, i => o[i] = TrailMesh.Pack(Soft(light.At(p.Place(m.Pos[i]), p.Direction(m.Nrm[i]), leaf, toSun, c, lamps, dark)) * own));
                all.AddRange(o);
            }
            // beyond the walkable land nobody sees one leaf darker than the next
            float past = Math.Max(MathF.Abs(p.At.X) - _w / 2, MathF.Abs(p.At.Z) - _d / 2);
            p.Light = past < 5 ? all.ToArray() : new[] { TrailMesh.Pack(all.Select(TrailMesh.Unpack).Aggregate(Vector4.Zero, (a, b) => a + b) is var sum ? new Vector3(sum.X, sum.Y, sum.Z) / all.Count : default) };
        }
        // people: the mean of what lies on the ground, against a street at noon
        var ground = Enumerable.Range(0, Trail.Land.Light.Length).Where(i => i % _gc < _gc - 1 && i / _gc < _gr - 1 && !_closed![i / _gc * (_gc - 1) + i % _gc]).Select(i => TrailMesh.Unpack(Trail.Land.Light[i])).ToList();
        if (ground.Count > 0) { var sum = ground.Aggregate(Vector4.Zero, (a, b) => a + b) / ground.Count; Trail.People = Vector3.Clamp(new Vector3(sum.X, sum.Y, sum.Z) / new Vector3(0.62f, 0.62f, 0.62f), new(0.3f), new(1.15f)); }
    }

    static Vector3 Soft(Vector3 v) { static float S(float x) => x <= 0.8f ? x : 0.8f + (x - 0.8f) / (1 + (x - 0.8f) * 2.5f); return new(S(v.X), S(v.Y), S(v.Z)); }

    readonly Dictionary<string, float> _dense = new();
    /// <summary>How much light a picture stops: leaves let some through.</summary>
    float Dense(TrailMesh m)
    {
        if (_dense.TryGetValue(m.Texture, out float d)) return d;
        var p = Raster.Picture.Load(_game, m.Texture, m.Folders); if (p == null) return _dense[m.Texture] = 1;
        var (w, h, px) = p.Levels[0]; int solid = 0; for (int i = 0; i < w * h; i++) if (px[i * 4 + 3] > 115) solid++;
        float s = (float)solid / (w * h); return _dense[m.Texture] = s > 0.93f ? 1 : Math.Clamp(s, 0.25f, 0.85f);
    }
}
