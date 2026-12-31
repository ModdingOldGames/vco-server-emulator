using System.IO.Compression;
using System.Numerics;
using OpenVCO.Formats;
using OpenVCO.Formats.Textures;
using OpenVCO.Formats.Trails;

namespace OpenVCO.Trails;

/// <summary>Draws a map with the processor, to look at while it is made: pictures, baked light, haze and sky, without Unity. The game adds
/// wind, people, moving shadows and weather. What it draws shows 0.70 textures: for this machine only, never into git.</summary>
sealed class Raster
{
    public readonly int W, H;
    readonly float[] _depth;
    readonly Vector3[] _c;
    public Vector3 SkyTop = new(0.36f, 0.53f, 0.78f), SkyLow = new(0.80f, 0.84f, 0.86f), Fog = new(0.78f, 0.82f, 0.84f);
    public float FogFrom = 60, FogTo = 260;
    Vector3 _eye, _right, _up, _ahead;
    float _zoom;

    public Raster(int w, int h) { W = w; H = h; _depth = new float[w * h]; _c = new Vector3[w * h]; }

    public void Look(Vector3 eye, Vector3 to, float fov = 55)
    {
        _eye = eye; _ahead = Vector3.Normalize(to - eye);
        _right = Vector3.Normalize(Vector3.Cross(Vector3.UnitY, _ahead)); _up = Vector3.Cross(_ahead, _right);
        _zoom = H / 2f / MathF.Tan(fov / 2 * MathF.PI / 180);
        for (int y = 0; y < H; y++)
            for (int x = 0; x < W; x++)
            {
                var d = Vector3.Normalize(_ahead * _zoom + _right * (x - W / 2f) + _up * (H / 2f - y));
                _c[y * W + x] = Vector3.Lerp(SkyLow, SkyTop, MathF.Sqrt(Math.Clamp(d.Y * 1.6f, 0, 1)));
                _depth[y * W + x] = 0;
            }
    }

    public sealed class Picture
    {
        public int W, H; public List<(int W, int H, byte[] Px)> Levels = new();
        public static Picture? Load(ResourceLocator game, string name, string folders)
        {
            string? path = name.Length == 0 ? null : game.FindTexture(name, folders.Split(';', StringSplitOptions.RemoveEmptyEntries));
            if (path == null) return null;
            var t = TxTexture.Load(path);
            var p = new Picture { W = t.Width, H = t.Height };
            var px = t.DecodeRgba32(); int w = t.Width, h = t.Height;
            p.Levels.Add((w, h, px));
            while (w > 1 && h > 1)
            {
                int w2 = w / 2, h2 = h / 2; var q = new byte[w2 * h2 * 4];
                for (int y = 0; y < h2; y++) for (int x = 0; x < w2; x++) for (int k = 0; k < 4; k++)
                    q[(y * w2 + x) * 4 + k] = (byte)((px[(y * 2 * w + x * 2) * 4 + k] + px[(y * 2 * w + x * 2 + 1) * 4 + k] + px[((y * 2 + 1) * w + x * 2) * 4 + k] + px[((y * 2 + 1) * w + x * 2 + 1) * 4 + k]) / 4);
                (w, h, px) = (w2, h2, q); p.Levels.Add((w, h, px));
            }
            return p;
        }
        public Vector4 At(Vector2 uv, float texels)
        {
            var (w, h, d) = Levels[Math.Clamp((int)MathF.Log2(Math.Max(1, texels)), 0, Levels.Count - 1)];
            float x = (uv.X - MathF.Floor(uv.X)) * w - 0.5f, y = (uv.Y - MathF.Floor(uv.Y)) * h - 0.5f;
            int x0 = (int)MathF.Floor(x), y0 = (int)MathF.Floor(y); float fx = x - x0, fy = y - y0;
            Vector4 P(int a, int b) { int i = ((b + h) % h * w + (a + w) % w) * 4; return new Vector4(d[i], d[i + 1], d[i + 2], d[i + 3]) / 255f; }
            return Vector4.Lerp(Vector4.Lerp(P(x0, y0), P(x0 + 1, y0), fx), Vector4.Lerp(P(x0, y0 + 1), P(x0 + 1, y0 + 1), fx), fy);
        }
    }

    readonly Dictionary<string, Picture?> _pictures = new();
    public readonly HashSet<string> Missing = new();

    public void Draw(TrailMesh m, ResourceLocator game, Func<Vector3, Vector3>? place = null, bool lit = true)
    {
        string key = m.Texture + "|" + m.Folders;
        if (!_pictures.TryGetValue(key, out var pic)) { pic = _pictures[key] = Picture.Load(game, m.Texture, m.Folders); if (pic == null) Missing.Add(m.Texture + " in " + m.Folders); }
        var world = place == null ? m.Pos : m.Pos.ConvertAll(p => place(p));
        var cam = world.ConvertAll(v => { var d = v - _eye; return new Vector3(Vector3.Dot(d, _right), Vector3.Dot(d, _up), Vector3.Dot(d, _ahead)); });
        Vector4 Colour(int i) => lit && m.Rgba.Count > i ? TrailMesh.Unpack(m.Rgba[i]) : new Vector4(0.5f, 0.5f, 0.5f, 1);
        var poly = new List<(Vector3 P, Vector2 Uv, Vector4 C)>();
        for (int i = 0; i + 2 < m.Index.Count; i += 3)
        {
            poly.Clear();
            for (int k = 0; k < 3; k++)
            {
                int a = m.Index[i + k], b = m.Index[i + (k + 1) % 3];
                var (pa, pb) = (cam[a], cam[b]); const float near = 0.15f;
                if (pa.Z >= near) poly.Add((pa, m.Uv[a], Colour(a)));
                if (pa.Z >= near != pb.Z >= near) { float q = (near - pa.Z) / (pb.Z - pa.Z); poly.Add((Vector3.Lerp(pa, pb, q), Vector2.Lerp(m.Uv[a], m.Uv[b], q), Vector4.Lerp(Colour(a), Colour(b), q))); }
            }
            float shade = 1;
            if (!lit) { var n = Vector3.Normalize(Vector3.Cross(world[m.Index[i + 1]] - world[m.Index[i]], world[m.Index[i + 2]] - world[m.Index[i]])); shade = 0.6f + 0.4f * MathF.Abs(Vector3.Dot(n, Vector3.Normalize(new Vector3(0.4f, 0.8f, -0.4f)))); }
            for (int k = 2; k < poly.Count; k++) Fill(poly[0], poly[k - 1], poly[k], pic, m, shade);
        }
    }

    void Fill((Vector3 P, Vector2 Uv, Vector4 C) a, (Vector3 P, Vector2 Uv, Vector4 C) b, (Vector3 P, Vector2 Uv, Vector4 C) c, Picture? pic, TrailMesh m, float shade)
    {
        Vector2 S(Vector3 v) => new(W / 2f + v.X / v.Z * _zoom, H / 2f - v.Y / v.Z * _zoom);
        var (pa, pb, pc) = (S(a.P), S(b.P), S(c.P));
        float area = (pb.X - pa.X) * (pc.Y - pa.Y) - (pb.Y - pa.Y) * (pc.X - pa.X);
        if (MathF.Abs(area) < 1e-6f || !m.TwoSided && area < 0) return;
        int x0 = Math.Max(0, (int)Math.Min(pa.X, Math.Min(pb.X, pc.X))), x1 = Math.Min(W - 1, (int)Math.Min(1e6f, Math.Max(pa.X, Math.Max(pb.X, pc.X))) + 1);
        int y0 = Math.Max(0, (int)Math.Min(pa.Y, Math.Min(pb.Y, pc.Y))), y1 = Math.Min(H - 1, (int)Math.Min(1e6f, Math.Max(pa.Y, Math.Max(pb.Y, pc.Y))) + 1);
        float uvArea = pic == null ? 0 : MathF.Abs((b.Uv.X - a.Uv.X) * (c.Uv.Y - a.Uv.Y) - (b.Uv.Y - a.Uv.Y) * (c.Uv.X - a.Uv.X)) * pic.W * pic.H;
        float texels = MathF.Sqrt(uvArea / MathF.Abs(area));
        for (int y = y0; y <= y1; y++)
            for (int x = x0; x <= x1; x++)
            {
                float px = x + 0.5f, py = y + 0.5f;
                float wa = ((pb.X - px) * (pc.Y - py) - (pb.Y - py) * (pc.X - px)) / area, wb = ((pc.X - px) * (pa.Y - py) - (pc.Y - py) * (pa.X - px)) / area, wc = 1 - wa - wb;
                if (wa < 0 || wb < 0 || wc < 0) continue;
                float za = wa / a.P.Z, zb = wb / b.P.Z, zc = wc / c.P.Z, inv = za + zb + zc;
                int at = y * W + x;
                if (m.Soft ? inv < _depth[at] * 0.9999f : inv <= _depth[at]) continue;
                var uv = (a.Uv * za + b.Uv * zb + c.Uv * zc) / inv;
                var t = pic?.At(uv, texels) ?? new Vector4(1, 0, 1, 1);
                if (m.Cutout && t.W < 0.45f) continue;
                var l = (a.C * za + b.C * zb + c.C * zc) / inv;
                var col = new Vector3(Math.Min(1, t.X * l.X * 2 * shade), Math.Min(1, t.Y * l.Y * 2 * shade), Math.Min(1, t.Z * l.Z * 2 * shade));
                col = Vector3.Lerp(col, Fog, Math.Clamp((1 / inv - FogFrom) / (FogTo - FogFrom), 0, 1));
                if (m.Soft) _c[at] = Vector3.Lerp(_c[at], col, l.W * (m.Cutout ? 1 : t.W)); else { _depth[at] = inv; _c[at] = col; }
            }
    }

    public byte[] Rgba()
    {
        var r = new byte[W * H * 4];
        for (int i = 0; i < W * H; i++) { r[i * 4] = (byte)(_c[i].X * 255); r[i * 4 + 1] = (byte)(_c[i].Y * 255); r[i * 4 + 2] = (byte)(_c[i].Z * 255); r[i * 4 + 3] = 255; }
        return r;
    }

    public void Save(string file) => Png(file, W, H, Rgba());

    public static void Png(string file, int w, int h, byte[] rgba)
    {
        using var f = File.Create(file);
        f.Write(new byte[] { 137, 80, 78, 71, 13, 10, 26, 10 });
        void Chunk(string name, byte[] d)
        {
            var all = System.Text.Encoding.ASCII.GetBytes(name).Concat(d).ToArray();
            uint crc = 0xffffffff;
            foreach (byte b in all) { crc ^= b; for (int k = 0; k < 8; k++) crc = (crc & 1) != 0 ? crc >> 1 ^ 0xEDB88320 : crc >> 1; }
            crc ^= 0xffffffff;
            f.Write(Big((uint)d.Length)); f.Write(all); f.Write(Big(crc));
        }
        static byte[] Big(uint v) => new[] { (byte)(v >> 24), (byte)(v >> 16), (byte)(v >> 8), (byte)v };
        Chunk("IHDR", Big((uint)w).Concat(Big((uint)h)).Concat(new byte[] { 8, 6, 0, 0, 0 }).ToArray());
        using var ms = new MemoryStream();
        using (var z = new ZLibStream(ms, CompressionLevel.Fastest, true)) for (int y = 0; y < h; y++) { z.WriteByte(0); z.Write(rgba, y * w * 4, w * 4); }
        Chunk("IDAT", ms.ToArray()); Chunk("IEND", Array.Empty<byte>());
    }
}
