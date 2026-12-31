using System.Numerics;
using OpenVCO.Formats.Trails;

namespace OpenVCO.Trails;

/// <summary>Our own shapes: walls, kilns, blocks, rocks, reliefs. Every line of a "set" makes one; it stands in the set's own frame
/// (x to the right, y up, z ahead) and is then turned and moved with the set.</summary>
sealed class Bodies
{
    public readonly List<TrailMesh> Meshes = new();
    /// <summary>What closes the way: middle, half sizes, turn, from and to (world).</summary>
    public readonly List<(string Name, Vector3 At, float HalfX, float HalfZ, float Turn, float Bottom, float Top, string When)> Blocks = new();
    /// <summary>The condition of what is being made, from its line or its set.</summary>
    public string When = "";
    /// <summary>How much a corner shines by itself, beside its light.</summary>
    public readonly Dictionary<TrailMesh, List<(Vector3 Tint, float Glow)>> Shine = new();
    readonly Noise _noise;
    readonly Func<float, float, float> _land;
    public Bodies(Noise noise, Func<float, float, float> land) { _noise = noise; _land = land; }

    public readonly struct Frame(Vector3 at, float turn, float lean = 0)
    {
        public readonly Vector3 At = at; public readonly float Turn = turn, Lean = lean;
        public Vector3 Dir(Vector3 v)
        {
            float l = Lean * MathF.PI / 180, a = Turn * MathF.PI / 180;
            v = new Vector3(v.X, v.Y * MathF.Cos(l) - v.Z * MathF.Sin(l), v.Y * MathF.Sin(l) + v.Z * MathF.Cos(l)); // leans forward
            return new Vector3(v.X * MathF.Cos(a) + v.Z * MathF.Sin(a), v.Y, v.Z * MathF.Cos(a) - v.X * MathF.Sin(a));
        }
        public Vector3 Of(Vector3 v) => At + Dir(v);
    }

    sealed class Pen
    {
        public TrailMesh Mesh = null!; public Frame F; public float Metres; public Vector3 Tint; public Vector2 From; public float Glow; public List<(Vector3, float)> Shine = null!;
        public int Point(Vector3 p, Vector3 n, Vector2 uv) { Shine.Add((Tint, Glow)); return Mesh.Add(F.Of(p), Vector3.Normalize(F.Dir(n)), From + uv / Metres); }
        /// <summary>A flat face, cut into pieces of a metre at most, for the light. Corners clockwise from the front.</summary>
        public void Quad(Vector3 a, Vector3 b, Vector3 c, Vector3 d, Vector2 ua, Vector2 ub, Vector2 uc, Vector2 ud, float fine = 1.0f)
        {
            var n = Vector3.Normalize(Vector3.Cross(b - a, c - a)); if (float.IsNaN(n.X)) n = Vector3.Normalize(Vector3.Cross(c - a, d - a));
            int i = Math.Clamp((int)MathF.Ceiling(Math.Max((b - a).Length(), (c - d).Length()) / fine), 1, 40), j = Math.Clamp((int)MathF.Ceiling(Math.Max((d - a).Length(), (c - b).Length()) / fine), 1, 40);
            var at = new int[i + 1, j + 1];
            for (int x = 0; x <= i; x++) for (int y = 0; y <= j; y++)
            {
                float u = (float)x / i, v = (float)y / j;
                at[x, y] = Point(Vector3.Lerp(Vector3.Lerp(a, b, u), Vector3.Lerp(d, c, u), v), n, Vector2.Lerp(Vector2.Lerp(ua, ub, u), Vector2.Lerp(ud, uc, u), v));
            }
            for (int x = 0; x < i; x++) for (int y = 0; y < j; y++) { Mesh.Tri(at[x, y], at[x + 1, y], at[x + 1, y + 1]); Mesh.Tri(at[x, y], at[x + 1, y + 1], at[x, y + 1]); }
        }
    }

    Pen Draw(Recipe.Line l, Frame f, string picture, bool cutout = false)
    {
        int slash = picture.LastIndexOf('/');
        if (slash < 0) throw l.Bad("a picture is written with its folder, SCENE/JQ005.bmp");
        string name = picture[(slash + 1)..], folders = picture[..slash];
        // one mesh a picture, but never too many corners in one
        var mesh = Meshes.FirstOrDefault(m => m.Texture == name && m.Folders == folders && m.Cutout == cutout && m.When == When && m.Pos.Count < 40000);
        if (mesh == null) { Meshes.Add(mesh = new TrailMesh { Texture = name, Folders = folders, Camera = true, Cutout = cutout, TwoSided = cutout, When = When }); Shine[mesh] = new(); }
        return new Pen { Mesh = mesh, F = f, Metres = l.N("metres", 2), Tint = l.Tint, From = l.T("from") is { Length: > 0 } from ? new Vector2(float.Parse(from.Split(',')[0]), float.Parse(from.Split(',')[1])) : default, Glow = l.N("glow", 0), Shine = Shine[mesh] };
    }

    public void Add(Recipe.Line l, Frame set)
    {
        switch (l.Word)
        {
            // box <picture> x y z  width height depth [turn= lean= metres= tint= glow= block=no]
            case "box":
            {
                var f = new Frame(set.Of(new(l.F(1), l.F(2), l.F(3))), set.Turn + l.N("turn", 0), l.N("lean", 0));
                Box(Draw(l, f, l.S(0)), new Vector3(l.F(4), l.F(5), l.F(6)), l.N("rough", 0)); Block(l, f, l.F(4), l.F(5), l.F(6));
                break;
            }
            // lathe <picture> x y z [sides= turn= lie=yes from=u,v (where on the picture it begins: a creature's skin)] : radius height | radius height ...
            case "lathe":
            {
                bool lie = l.T("lie") == "yes"; float most = l.Points.Max(p => p[0]), high = l.Points.Max(p => p[1]);
                var f = new Frame(set.Of(new(l.F(1), l.F(2) + (lie ? most : 0), l.F(3))), set.Turn + l.N("turn", 0), lie ? 90 : l.N("lean", 0));
                Lathe(Draw(l, f, l.S(0)), l, (int)l.N("sides", 14));
                if (lie) Block(l, new Frame(f.Of(new(0, high / 2, 0)) - new Vector3(0, most, 0), f.Turn), most * 2, most * 2, high);
                else for (int i = 0; i < 3; i++) Block(l, new Frame(f.At, f.Turn + i * 30), most * 1.75f, high, most * 1.75f);
                break;
            }
            // arch <stone> <inside> x y z  width height depth [turn= glow=]: an opening with a round head, stones round it
            case "arch": Arch(l, set); break;
            // wall <picture> thick high : x z | x z ...   follows the ground
            case "wall": Wall(l, set); break;
            // rock <picture> x z size [flat= turn=]
            case "rock": Rock(l, l.S(0), set.Of(new(l.F(1), 0, l.F(2))), l.F(3), l.N("flat", 0.75f)); break;
            // relief <picture> x y z  width height [thick= turn= lean= words= at=x,y high=] : x y half  x y half  high | ...
            case "relief": Relief(l, set); break;
            // disc <picture> x y z radius
            case "disc":
            {
                var f = new Frame(set.Of(new(l.F(1), l.F(2), l.F(3))), set.Turn); var pen = Draw(l, f, l.S(0)); float r = l.F(4);
                int mid = pen.Point(Vector3.Zero, Vector3.UnitY, Vector2.Zero), first = pen.Mesh.Pos.Count;
                for (int i = 0; i <= 16; i++) { var p = new Vector3(MathF.Sin(i * MathF.PI / 8), 0, MathF.Cos(i * MathF.PI / 8)) * r; pen.Point(p, Vector3.UnitY, new Vector2(p.X, p.Z)); }
                for (int i = 0; i < 16; i++) pen.Mesh.Tri(mid, first + i, first + i + 1);
                break;
            }
            // block x z width depth high [turn=]: closes the way, not seen
            case "block": Block(l, new Frame(set.Of(new(l.F(0), 0, l.F(1))), set.Turn + l.N("turn", 0)), l.F(2), l.F(4), l.F(3)); break;
            default: throw l.Bad("no such shape");
        }
    }

    void Block(Recipe.Line l, Frame f, float w, float h, float d)
    {
        if (l.T("block") == "no" || h + f.At.Y - _land(f.At.X, f.At.Z) < 0.35f) return;
        Blocks.Add((l.Word, f.At, w / 2, d / 2, ((f.Turn % 360) + 360) % 360, f.At.Y - 0.5f, f.At.Y + h, When));
    }

    void Box(Pen p, Vector3 s, float rough)
    {
        float x = s.X / 2, z = s.Z / 2, y = s.Y;
        Vector3 J(float a, float b, float c) => new Vector3(a, b, c) + (rough == 0 ? Vector3.Zero : new Vector3(_noise.Value(a * 9 + p.F.At.X * 7, c * 9 + b * 5, 1, 41), _noise.Value(a * 7 + p.F.At.Z * 7, c * 8 + b * 6, 1, 42), _noise.Value(b * 9 + p.F.At.X * 5, a * 8 + c * 7, 1, 43)) * rough);
        Vector3 a = J(-x, 0, -z), b = J(-x, y, -z), c = J(x, y, -z), d = J(x, 0, -z), e = J(-x, 0, z), f = J(-x, y, z), g = J(x, y, z), h = J(x, 0, z);
        // the picture goes on round the corner; where it begins differs from box to box
        float o = MathF.Abs(p.F.At.X * 3.7f + p.F.At.Z * 1.9f) % 5;
        void Side(Vector3 q, Vector3 r, Vector3 t, Vector3 u, float from, float wide) => p.Quad(q, r, t, u, new(o + from, 0), new(o + from, -y), new(o + from + wide, -y), new(o + from + wide, 0));
        Side(a, b, c, d, 0, s.X); Side(d, c, g, h, s.X, s.Z); Side(h, g, f, e, s.X + s.Z, s.X); Side(e, f, b, a, 2 * s.X + s.Z, s.Z);
        p.Quad(b, f, g, c, new(o, 0), new(o, -s.Z), new(o + s.X, -s.Z), new(o + s.X, 0));
        p.Quad(a, d, h, e, new(o, 0), new(o + s.X, 0), new(o + s.X, s.Z), new(o, s.Z));
    }

    static void Lathe(Pen p, Recipe.Line l, int sides)
    {
        var line = l.Points.Select(q => new Vector2(q[0], q[1])).ToList();
        float round = 2 * MathF.PI * line.Max(q => q.X); float along = 0;
        for (int i = 0; i + 1 < line.Count; i++)
        {
            var (a, b) = (line[i], line[i + 1]); float len = (b - a).Length(); if (len < 1e-4f) continue;
            var slope = new Vector2(b.Y - a.Y, a.X - b.X) / len; // outwards
            int cut = Math.Max(1, (int)MathF.Ceiling(len));
            for (int k = 0; k < cut; k++)
            {
                var (q, r) = (Vector2.Lerp(a, b, (float)k / cut), Vector2.Lerp(a, b, (k + 1f) / cut)); int first = p.Mesh.Pos.Count;
                for (int s = 0; s <= sides; s++)
                {
                    float w = s * 2 * MathF.PI / sides; var o = new Vector3(MathF.Sin(w), 0, MathF.Cos(w)); var n = o * slope.X + Vector3.UnitY * slope.Y;
                    p.Point(o * q.X + Vector3.UnitY * q.Y, n, new Vector2(round * s / sides, -(along + len * k / cut)));
                    p.Point(o * r.X + Vector3.UnitY * r.Y, n, new Vector2(round * s / sides, -(along + len * (k + 1) / cut)));
                }
                for (int s = 0; s < sides; s++) { int m = first + s * 2; p.Mesh.Tri(m, m + 1, m + 3); p.Mesh.Tri(m, m + 3, m + 2); }
            }
            along += len;
        }
        // Tri goes the other way round for a wall seen from outside
        Flip(p);
    }

    static void Flip(Pen p)
    {
        for (int i = p.Mesh.Index.Count - 3; i >= 0; i -= 3)
        {
            int a = p.Mesh.Index[i], b = p.Mesh.Index[i + 1], c = p.Mesh.Index[i + 2];
            var n = Vector3.Cross(p.Mesh.Pos[b] - p.Mesh.Pos[a], p.Mesh.Pos[c] - p.Mesh.Pos[a]);
            if (Vector3.Dot(n, p.Mesh.Nrm[a] + p.Mesh.Nrm[b] + p.Mesh.Nrm[c]) < 0) (p.Mesh.Index[i + 1], p.Mesh.Index[i + 2]) = (c, b);
        }
    }

    void Arch(Recipe.Line l, Frame set)
    {
        var f = new Frame(set.Of(new(l.F(2), l.F(3), l.F(4))), set.Turn + l.N("turn", 0));
        float w = l.F(5), h = l.F(6), d = l.F(7), r = w / 2; const int n = 8;
        // the dark inside: the hole's back, filled as a fan from its foot, and its walls
        var inside = Draw(l, f, l.S(1));
        var rim = new List<Vector3> { new(-r, 0, 0) }; for (int i = 0; i <= n; i++) { float a = MathF.PI * i / n; rim.Add(new(-r * MathF.Cos(a), h - r + r * MathF.Sin(a), 0)); } rim.Add(new(r, 0, 0));
        var back = new Vector3(0, 0, d * 0.45f);
        int mid = inside.Point(new Vector3(0, h * 0.35f, 0) + back, Vector3.UnitZ, new(0, -h * 0.35f)), first = inside.Mesh.Pos.Count;
        // a fire's glow is strongest at the foot and dies towards the crown
        float fade = l.N("fade", 1); var full = inside.Tint;
        foreach (var q in rim) { inside.Tint = full * (1 + (fade - 1) * MathF.Pow(Math.Clamp(q.Y / h, 0, 1), 0.7f)); inside.Point(q + back, Vector3.UnitZ, new(q.X, -q.Y)); }
        inside.Tint = full;
        for (int i = 0; i + 1 < rim.Count; i++) inside.Mesh.Tri(mid, first + i, first + i + 1);
        inside.Mesh.Tri(mid, first + rim.Count - 1, first);
        Flip(inside);
        // the stones round it
        var stone = Draw(l, f, l.S(0)); stone.Glow = 0; stone.Tint = Vector3.One; float t = l.N("stones", 0.28f);
        for (int i = 0; i + 1 < rim.Count; i++)
        {
            Vector3 Out(int k) { var q = rim[k]; var o = q.Y <= h - r ? new Vector3(MathF.Sign(q.X), 0, 0) : Vector3.Normalize(q - new Vector3(0, h - r, 0)); return q + o * t; }
            var (a, b, oa, ob) = (rim[i], rim[i + 1], Out(i), Out(i + 1)); var z = new Vector3(0, 0, d);
            Vector2 U(Vector3 q) => new(q.X + i * 0.37f, -q.Y);
            stone.Quad(ob + z, oa + z, a + z, b + z, U(ob), U(oa), U(a), U(b));
            stone.Quad(a, b, b + z, a + z, new(0, i), new(0, i + 1), new(d, i + 1), new(d, i));
            stone.Quad(ob, oa, oa + z, ob + z, new(0, i + 1), new(0, i), new(d, i), new(d, i + 1));
        }
        Flip(stone);
    }

    void Wall(Recipe.Line l, Frame set)
    {
        float thick = l.F(1), high = l.F(2); float along = 0;
        var pen = Draw(l, new Frame(Vector3.Zero, 0), l.S(0));
        var line = new List<Vector2>();
        for (int i = 0; i + 1 < l.Points.Count; i++)
        {
            Vector3 P(int k) => set.Of(new(l.Points[k][0], 0, l.Points[k][1])); var (a, b) = (P(i), P(i + 1));
            int n = Math.Max(1, (int)MathF.Round((b - a).Length() / 0.8f));
            for (int k = i == 0 ? 0 : 1; k <= n; k++) line.Add(new(a.X + (b.X - a.X) * k / n, a.Z + (b.Z - a.Z) * k / n));
            var m = (a + b) / 2; float g = new[] { a, m, b }.Min(q => _land(q.X, q.Z)), top = new[] { a, m, b }.Max(q => _land(q.X, q.Z)) + high;
            if (l.T("block") != "no") Blocks.Add(("wall", new(m.X, g, m.Z), thick / 2, (b - a).Length() / 2, (MathF.Atan2(b.X - a.X, b.Z - a.Z) * 180 / MathF.PI + 360) % 360, g - 0.5f, top, When));
        }
        var ring = new List<(Vector3 L, Vector3 R, Vector3 Lt, Vector3 Rt, float U)>();
        for (int i = 0; i < line.Count; i++)
        {
            var dir = Vector2.Normalize(line[Math.Min(i + 1, line.Count - 1)] - line[Math.Max(i - 1, 0)]); var side = new Vector2(dir.Y, -dir.X) * (thick / 2);
            float up = high * (1 + 0.16f * _noise.Value(line[i].X, line[i].Y, 1.3f, 61)) * (i == 0 || i == line.Count - 1 ? 0.75f : 1);
            Vector3 V(Vector2 q, float y) => new(q.X, y, q.Y); float g = _land(line[i].X, line[i].Y);
            if (i > 0) along += (line[i] - line[i - 1]).Length();
            ring.Add((V(line[i] - side, g - 0.3f), V(line[i] + side, g - 0.3f), V(line[i] - side * 0.7f, g + up), V(line[i] + side * 0.7f, g + up), along));
        }
        for (int i = 0; i + 1 < ring.Count; i++)
        {
            var (p, q) = (ring[i], ring[i + 1]); float h1 = p.Lt.Y - p.L.Y, h2 = q.Lt.Y - q.L.Y;
            pen.Quad(q.L, q.Lt, p.Lt, p.L, new(q.U, 0), new(q.U, -h2), new(p.U, -h1), new(p.U, 0));
            pen.Quad(p.R, p.Rt, q.Rt, q.R, new(p.U, 0), new(p.U, -h1), new(q.U, -h2), new(q.U, 0));
            pen.Quad(p.Lt, q.Lt, q.Rt, p.Rt, new(p.U, 0), new(q.U, 0), new(q.U, thick), new(p.U, thick));
        }
        foreach (var (e, turn) in new[] { (ring[0], false), (ring[^1], true) })
        {
            float h = e.Lt.Y - e.L.Y;
            if (turn) pen.Quad(e.R, e.Rt, e.Lt, e.L, new(0, 0), new(0, -h), new(thick, -h), new(thick, 0)); else pen.Quad(e.L, e.Lt, e.Rt, e.R, new(0, 0), new(0, -h), new(thick, -h), new(thick, 0));
        }
    }

    public void Rock(Recipe.Line l, string picture, Vector3 at, float size, float flat, bool sink = true)
    {
        int salt = (int)(at.X * 97 + at.Z * 31);
        float g = _land(at.X, at.Z);
        var pen = Draw(l, new Frame(new(at.X, g - size * flat * 0.25f, at.Z), _noise.Next(0, 360)), picture);
        // a cube blown up to a ball and dented, drawn with hard edges
        int n = size > 1.5f ? 4 : 3;
        Vector3 Ball(Vector3 c)
        {
            var d = Vector3.Normalize(c);
            float r = 1 + 0.42f * _noise.Value(d.X * 2 + salt, d.Z * 2 + d.Y * 3, 1.4f, 71) + 0.16f * _noise.Value(d.X * 4 - salt, d.Z * 4 + d.Y * 5, 1.1f, 72);
            return new Vector3(d.X * r, d.Y * r * flat, d.Z * r) * (size / 2);
        }
        foreach (var (o, u, v) in new[] { (Vector3.UnitX, Vector3.UnitY, Vector3.UnitZ), (-Vector3.UnitX, Vector3.UnitZ, Vector3.UnitY), (Vector3.UnitY, Vector3.UnitZ, Vector3.UnitX), (Vector3.UnitZ, Vector3.UnitX, Vector3.UnitY), (-Vector3.UnitZ, Vector3.UnitY, Vector3.UnitX) })
            for (int i = 0; i < n; i++) for (int j = 0; j < n; j++)
            {
                Vector3 C(int a, int b) => Ball(o + u * (a * 2f / n - 1) + v * (b * 2f / n - 1));
                var (a, b, c, d) = (C(i, j), C(i + 1, j), C(i + 1, j + 1), C(i, j + 1));
                void Face(Vector3 p, Vector3 q, Vector3 r)
                {
                    var m = Vector3.Normalize(Vector3.Cross(q - p, r - p)); if (Vector3.Dot(m, p + q + r) < 0) { (q, r) = (r, q); m = -m; }
                    // the picture is laid on from the side the face looks to; the corners' normals lie between the face's and the ball's
                    Vector2 U(Vector3 w) => MathF.Abs(m.Y) > 0.6f ? new(w.X + salt, w.Z) : MathF.Abs(m.X) > MathF.Abs(m.Z) ? new(w.Z + salt, -w.Y) : new(w.X + salt, -w.Y);
                    int k = pen.Mesh.Pos.Count;
                    foreach (var w in new[] { p, q, r }) pen.Point(w, m + Vector3.Normalize(w) * 0.8f, U(w));
                    pen.Mesh.Tri(k, k + 1, k + 2);
                }
                Face(a, b, c); Face(a, c, d);
            }
        if (size * flat * 0.8f > 0.45f) Blocks.Add(("rock", new(at.X, g, at.Z), size * 0.45f, size * 0.45f, 0, g - 0.5f, g + size * flat * 0.75f, When));
    }

    /// <summary>A slab with a figure standing out of it, drawn with strokes: from one point to another, half as wide as each end says, round on
    /// top; metres from the middle of the slab's foot, the last number how far it stands out in centimetres (below 0: a groove). What lies
    /// lower than its surroundings is darker, as dirt makes it. "words=" are cut in capitals, lines divided by "/", at "at=x,y" (the first
    /// line's left foot), "high=" metres tall.</summary>
    void Relief(Recipe.Line l, Frame set)
    {
        var f = new Frame(set.Of(new(l.F(1), l.F(2), l.F(3))), set.Turn + l.N("turn", 0), l.N("lean", 0));
        float w = l.F(4), h = l.F(5), thick = l.N("thick", 0.14f); var pen = Draw(l, f, l.S(0)); var tint = pen.Tint;
        float fine = l.N("fine", 1) / 100; int nx = (int)MathF.Ceiling(w / fine), ny = (int)MathF.Ceiling(h / fine);
        foreach (var p in l.Points) if (p.Length != 7) throw l.Bad("a stroke has 7 numbers: x y half, x y half, high");
        float High(float x, float y)
        {
            float best = 0, cut = 0; x = -x; // one looks at it: right is where x falls
            foreach (var p in l.Points)
            {
                var a = new Vector2(p[0], p[1]); var ab = new Vector2(p[3], p[4]) - a; var q = new Vector2(x, y);
                float t = Math.Clamp(Vector2.Dot(q - a, ab) / Math.Max(1e-6f, ab.LengthSquared()), 0, 1), r = p[2] + (p[5] - p[2]) * t, d = (q - a - ab * t).Length() / r;
                if (p[6] < 0) { if (d < 1) cut = Math.Min(cut, p[6] / 100 * (1 - d * d)); continue; }
                // rounded, and worn away towards its foot instead of standing on the ground like something laid on
                float foot = 1 + Math.Min(0.6f, 0.011f / r);
                if (d < foot) { float s = Math.Clamp((foot - d) / (foot - 0.62f), 0, 1); best = Math.Max(best, p[6] / 100 * (0.45f + 0.55f * MathF.Sqrt(Math.Max(0, 1 - d * d))) * s * s * (3 - 2 * s)); }
            }
            float edge = Math.Min(Math.Min(x + w / 2, w / 2 - x), Math.Min(y, h - y)); // a frame
            best = Math.Max(best, 0.03f * Math.Clamp((0.056f - edge) / 0.02f, 0, 1));
            best += 0.0016f * _noise.Rough(x * 6 + 31, y * 6 + 7, 1, 3); // weather
            return Math.Max(0, best + cut);
        }
        // broken=<along the top>,<down the side>: the upper right corner is gone (with a minus the left one)
        var gone = l.T("broken", "0,0").Split(',').Select(float.Parse).ToArray(); bool broken = gone[0] != 0; float side = gone[0] > 0 ? -1 : 1;
        var one = new Vector2(side * (w / 2 - Math.Abs(gone[0])), h); var two = new Vector2(side * w / 2, h - gone[1]);
        var outward = broken ? Vector2.Normalize(new Vector2(side * gone[1], Math.Abs(gone[0]))) : Vector2.Zero;
        float Beyond(float x, float y) => broken ? Vector2.Dot(new Vector2(x, y) - one, outward) + 0.02f * _noise.Rough(x * 9, y * 9, 1, 41) : -1;
        const float fall = 0.2f; // how far the break runs out towards the back
        var high = new float[nx + 1, ny + 1]; for (int i = 0; i <= nx; i++) for (int j = 0; j <= ny; j++) high[i, j] = High(w * i / nx - w / 2, h * j / ny);
        var at = new int[nx + 1, ny + 1];
        for (int i = 0; i <= nx; i++) for (int j = 0; j <= ny; j++)
        {
            float x = w * i / nx - w / 2, y = h * j / ny; const float e = 0.008f;
            var n = new Vector3(High(x - e, y) - High(x + e, y), High(x, y - e) - High(x, y + e), 2 * e);
            float round = 0; int near = 0; for (int a = -3; a <= 3; a++) for (int c = -3; c <= 3; c++) if (i + a >= 0 && j + c >= 0 && i + a <= nx && j + c <= ny) { round += high[i + a, j + c]; near++; }
            pen.Tint = tint * Math.Clamp(1 - (round / near - high[i, j]) * 26, 0.38f, 1.25f);
            float over = Beyond(x, y);
            if (over > 0)
            {
                float down = Math.Min(over * 1.6f, thick), back = over - down * fall; // the face of the break, rough and fresher than the rest
                pen.Tint = tint * (1.12f + 0.25f * _noise.Rough(x * 14, y * 14, 1, 43));
                float rough = 0.006f * _noise.Rough(x * 11, y * 11, 1, 47) * (down < thick ? 1 : 0);
                at[i, j] = pen.Point(new(x - outward.X * back, y - outward.Y * back, thick / 2 - down + rough), Vector3.Normalize(new Vector3(outward * (1 + 0.5f * _noise.Rough(x * 14, y * 14, 1, 53)), 0.45f)), new(x, -y));
            }
            else at[i, j] = pen.Point(new(x, y, thick / 2 + high[i, j]), n, new(x, -y));
        }
        for (int i = 0; i < nx; i++) for (int j = 0; j < ny; j++) { pen.Mesh.Tri(at[i, j], at[i + 1, j], at[i + 1, j + 1]); pen.Mesh.Tri(at[i, j], at[i + 1, j + 1], at[i, j + 1]); }
        if (l.Named.TryGetValue("words", out var words))
        {
            var from = l.T("at", "0,0.2").Split(',').Select(float.Parse).ToArray(); float tall = l.N("high", 0.03f), y = from[1];
            pen.Tint = tint * 0.22f;
            foreach (string line in words.Split('/')) { Letters.Cut(line, from[0], y, tall, (a, b) => Groove(pen, new(-b.X, b.Y), new(-a.X, a.Y), tall * 0.085f, thick / 2 + 0.0015f)); y -= tall * 1.55f; }
        }
        pen.Tint = tint;
        Flip(pen);
        if (!broken) Box(pen, new Vector3(w, h, thick - 0.004f), 0);
        else
        {
            // the slab behind the picture without its corner: a side for every edge but the broken one, and the back
            var reach = outward * thick * fall; var round = new List<Vector2> { new(-w / 2, 0), new(w / 2, 0), new(w / 2, h), new(-w / 2, h) };
            int corner = side > 0 ? 2 : 3; round.RemoveAt(corner); round.InsertRange(corner, side > 0 ? new[] { two + reach, one + reach } : new[] { one + reach, two + reach });
            for (int i = 0; i < round.Count; i++)
            {
                Vector2 a = round[i], b = round[(i + 1) % round.Count]; if (i == corner) continue;
                var n = Vector3.Normalize(new Vector3(b.Y - a.Y, a.X - b.X, 0)); float far = Vector2.Distance(a, b);
                int k = pen.Point(new(a, thick / 2), n, new(0, 0)); pen.Point(new(b, thick / 2), n, new(far, 0)); pen.Point(new(b, -thick / 2), n, new(far, thick)); pen.Point(new(a, -thick / 2), n, new(0, thick));
                pen.Mesh.Tri(k, k + 1, k + 2); pen.Mesh.Tri(k, k + 2, k + 3); pen.Mesh.Tri(k, k + 2, k + 1); pen.Mesh.Tri(k, k + 3, k + 2);
            }
            int mid = pen.Point(new(0, h / 2, -thick / 2), -Vector3.UnitZ, new(0, 0)), first = pen.Mesh.Pos.Count;
            foreach (var q in round) pen.Point(new(q, -thick / 2), -Vector3.UnitZ, new(q.X, -q.Y));
            for (int i = 0; i < round.Count; i++) { int a = first + i, b = first + (i + 1) % round.Count; pen.Mesh.Tri(mid, a, b); pen.Mesh.Tri(mid, b, a); }
        }
        Block(l, f, w, h, thick);
    }

    static void Groove(Pen pen, Vector2 a, Vector2 b, float half, float z)
    {
        var d = Vector2.Normalize(b - a); var s = new Vector2(-d.Y, d.X) * half; a -= d * half * 0.6f; b += d * half * 0.6f;
        int k = pen.Mesh.Pos.Count; foreach (var q in new[] { a - s, b - s, b + s, a + s }) pen.Point(new(q.X, q.Y, z), Vector3.UnitZ, new(q.X, -q.Y));
        pen.Mesh.Tri(k, k + 1, k + 2); pen.Mesh.Tri(k, k + 2, k + 3);
    }
}

/// <summary>Capitals of straight strokes for inscriptions, Greek and Latin. Each stroke is four digits: from x y to x y on a grid 4 wide
/// and 6 high; the number before the ":" is the letter's width.</summary>
static class Letters
{
    static readonly Dictionary<char, (int Wide, string Strokes)> Of = new()
    {
        ['A'] = (4, "0026 2640 1232"), ['B'] = (3, "0006 0626 2635 3534 3423 0323 2332 3231 3120 2000"), ['C'] = (4, "4526 2605 0501 0120 2041"),
        ['D'] = (4, "0006 0626 2644 4442 4220 2000"), ['E'] = (3, "0006 0636 0323 0030"), ['F'] = (3, "0006 0636 0323"), ['G'] = (4, "4526 2605 0501 0120 2041 4143 4323"),
        ['H'] = (4, "0006 4046 0343"), ['I'] = (0, "0006"), ['K'] = (3, "0006 0236 1330"), ['L'] = (3, "0006 0030"), ['M'] = (4, "0006 0623 2346 4640"),
        ['N'] = (4, "0006 0640 4046"), ['O'] = (4, "2604 0402 0220 2042 4244 4426"), ['P'] = (3, "0006 0626 2635 3534 3423 2303"), ['Q'] = (4, "2604 0402 0220 2042 4244 4426 3140"),
        ['R'] = (3, "0006 0626 2635 3534 3423 2303 1330"), ['S'] = (3, "3526 2605 0504 0432 3231 3110 1001"), ['T'] = (4, "0646 2620"), ['V'] = (4, "0620 2046"), ['X'] = (4, "0046 0640"), ['Z'] = (4, "0646 4600 0040"),
        ['Γ'] = (3, "0006 0636"), ['Δ'] = (4, "0026 2640 0040"), ['Θ'] = (4, "2604 0402 0220 2042 4244 4426 1333"), ['Λ'] = (4, "0026 2640"), ['Ξ'] = (3, "0636 1323 0030"), ['Π'] = (4, "0006 0646 4640"),
        ['Σ'] = (3, "3606 0623 2300 0030"), ['Φ'] = (4, "2026 2504 0402 0221 2142 4244 4425"), ['Ψ'] = (4, "2026 0604 0422 2244 4446"), ['Ω'] = (4, "0010 1002 0204 0426 2644 4442 4230 3040"), ['Υ'] = (4, "0623 4623 2320"),
    };
    const string Same = "ΑAΒBΕEΖZΗHΙIΚKΜMΝNΟOΡPΤTΧX"; // Greek letters that look like Latin ones, in pairs

    public static void Cut(string line, float x, float y, float tall, Action<Vector2, Vector2> stroke)
    {
        float unit = tall / 6;
        foreach (char written in line)
        {
            if (written is ' ' or '_') { x += unit * 3; continue; }
            int k = Same.IndexOf(written); char c = k >= 0 && k % 2 == 0 ? Same[k + 1] : written;
            if (!Of.TryGetValue(c, out var letter)) throw new FormatException("no letter \"" + written + "\" for a stone");
            foreach (string s in letter.Strokes.Split(' ')) stroke(new Vector2(x + (s[0] - '0') * unit * 0.95f, y + (s[1] - '0') * unit), new Vector2(x + (s[2] - '0') * unit * 0.95f, y + (s[3] - '0') * unit));
            x += (letter.Wide + 1.7f) * unit;
        }
    }
}
