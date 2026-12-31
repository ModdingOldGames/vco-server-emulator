using System.Numerics;
using OpenVCO.Formats.Trails;

namespace OpenVCO.Trails;

/// <summary>The light of one hour on everything: the sun (or moon) with its shadows, and the sky as far as it is seen from a corner. The
/// colours are matched to the light 0.70 painted on Athens Suburb and Athens Port by five times of day ("light" prints them).</summary>
sealed class Light
{
    // hour, sky, sun: 0 .. 255, twice what multiplies the picture
    static readonly (float H, Vector3 Sky, Vector3 Sun)[] Day =
    {
        (0, new(14, 28, 48), new(26, 32, 44)), (4, new(18, 32, 52), new(22, 28, 38)), (5.5f, new(46, 58, 78), new(40, 34, 30)), (7.5f, new(56, 72, 92), new(118, 92, 66)), (10, new(58, 75, 94), new(142, 114, 88)),
        (13, new(60, 76, 94), new(148, 120, 92)), (16, new(62, 74, 90), new(150, 114, 76)), (18, new(68, 62, 74), new(142, 84, 46)), (19.2f, new(60, 50, 60), new(90, 46, 26)), (20.5f, new(28, 36, 56), new(18, 20, 26)), (24, new(14, 28, 48), new(26, 32, 44)),
    };

    public static (Vector3 Sky, Vector3 Sun) Colours(float hour, float haze)
    {
        int i = 0; while (i + 2 < Day.Length && Day[i + 1].H <= hour) i++;
        float t = Math.Clamp((hour - Day[i].H) / (Day[i + 1].H - Day[i].H), 0, 1);
        var sky = Vector3.Lerp(Day[i].Sky, Day[i + 1].Sky, t) / 255; var sun = Vector3.Lerp(Day[i].Sun, Day[i + 1].Sun, t) / 255;
        haze = Math.Min(haze, 1); // above 1 it is thick fog: nearer, not paler
        return (sky + sun * haze * 0.35f, sun * (1 - haze * 0.55f));
    }

    /// <summary>Towards the sun or, at night, the moon: the client's own arc (SceneEnvironment.KeyDirection), so that the painted light
    /// and the moving shadows come from one side.</summary>
    public static Vector3 ToSun(float hour)
    {
        const float rise = 6, peak = 0.785f;
        float phi = MathF.PI * (hour - rise) / 12; if (hour < rise || hour > rise + 12) phi += MathF.PI;
        var v = new Vector3(-MathF.Cos(phi), MathF.Sin(phi) * MathF.Sin(peak), -MathF.Sin(phi) * MathF.Cos(peak));
        float h = MathF.Sqrt(MathF.Pow(MathF.Asin(v.Y), 2) + 0.2f * 0.2f); var flat = Vector3.Normalize(new Vector3(v.X, 0, v.Z));
        return flat * MathF.Cos(h) + Vector3.UnitY * MathF.Sin(h);
    }

    // ---- what stands in the way ----------------------------------------------------------------------------------

    readonly struct Face(Vector3 a, Vector3 b, Vector3 c, float dense) { public readonly Vector3 A = a, AB = b - a, AC = c - a; public readonly float Dense = dense, Low = Math.Min(a.Y, Math.Min(b.Y, c.Y)) - 0.01f, High = Math.Max(a.Y, Math.Max(b.Y, c.Y)) + 0.01f; }
    readonly List<Face> _faces = new();
    readonly Dictionary<(int, int), List<int>> _cells = new();
    const float Cell = 2;
    readonly Func<float, float, float> _land;
    readonly float _high;
    readonly float _reach;

    public Light(Func<float, float, float> land, float high, float reach) { _land = land; _high = high; _reach = reach; }

    public void Shade(Vector3 a, Vector3 b, Vector3 c, float dense)
    {
        int n = _faces.Count; _faces.Add(new Face(a, b, c, dense));
        for (int x = (int)MathF.Floor(Math.Min(a.X, Math.Min(b.X, c.X)) / Cell); x <= (int)MathF.Floor(Math.Max(a.X, Math.Max(b.X, c.X)) / Cell); x++)
            for (int z = (int)MathF.Floor(Math.Min(a.Z, Math.Min(b.Z, c.Z)) / Cell); z <= (int)MathF.Floor(Math.Max(a.Z, Math.Max(b.Z, c.Z)) / Cell); z++)
            { if (!_cells.TryGetValue((x, z), out var l)) _cells[(x, z)] = l = new(); l.Add(n); }
    }

    // which faces this ray has met already: one list a thread, stamped with the ray's number, so that nothing is emptied
    [ThreadStatic] static int[]? _met;
    [ThreadStatic] static int _ray;

    /// <summary>What comes through from far away in this direction, 0 .. 1.</summary>
    public float Through(Vector3 p, Vector3 d, float far)
    {
        float left = 1;
        // land
        for (float t = 0.4f; t < far; t += 0.35f + t * 0.06f) { var q = p + d * t; if (q.Y > _high) break; if (_land(q.X, q.Z) > q.Y + 0.05f) return 0; }
        // things, cell by cell
        var faces = System.Runtime.InteropServices.CollectionsMarshal.AsSpan(_faces);
        float run = new Vector2(d.X, d.Z).Length(); int last = int.MinValue, lastZ = 0;
        if (_met == null || _met.Length < _faces.Count) { _met = new int[_faces.Count]; _ray = 0; }
        var met = _met; int ray = ++_ray; // two billion rays a thread: enough for any map
        float step = run < 1e-3f ? far : Cell * 0.45f / run, slack = run < 1e-3f ? far : Cell / run;
        for (float t = 0; t < Math.Min(far, _reach); t += step)
        {
            var q = p + d * t; if (q.Y > _high + 14) break;
            int x = (int)MathF.Floor(q.X / Cell), z = (int)MathF.Floor(q.Z / Cell);
            if (x == last && z == lastZ) continue; last = x; lastZ = z;
            if (!_cells.TryGetValue((x, z), out var list)) continue;
            // the heights the ray has in and around this cell; a face above or below them is left for its other cells
            float y0 = p.Y + d.Y * Math.Max(0, t - step - slack), y1 = p.Y + d.Y * (t + 2.5f * slack), low = Math.Min(y0, y1), top = Math.Max(y0, y1);
            foreach (int i in list)
            {
                if (met[i] == ray) continue;
                ref readonly var f = ref faces[i]; if (f.High < low || f.Low > top) continue;
                met[i] = ray; var h = Vector3.Cross(d, f.AC); float det = Vector3.Dot(f.AB, h); if (MathF.Abs(det) < 1e-8f) continue;
                var s = p - f.A; float u = Vector3.Dot(s, h) / det; if (u < 0 || u > 1) continue;
                var k = Vector3.Cross(s, f.AB); float v = Vector3.Dot(d, k) / det; if (v < 0 || u + v > 1) continue;
                float at = Vector3.Dot(f.AC, k) / det; if (at < 0.06f || at > far) continue;
                left *= 1 - f.Dense; if (left < 0.03f) return 0;
            }
        }
        return left;
    }

    static readonly Vector3[] Sky = Enumerable.Range(0, 20).Select(i => { float y = 0.12f + 0.86f * (i + 0.5f) / 20, r = MathF.Sqrt(1 - y * y), a = i * 2.39996f; return new Vector3(MathF.Cos(a) * r, y, MathF.Sin(a) * r); }).ToArray();

    /// <summary>The colour of one corner. leaf: lit from both sides and through.</summary>
    public Vector3 At(Vector3 p, Vector3 n, bool leaf, Vector3 toSun, (Vector3 Sky, Vector3 Sun) c, IReadOnlyList<TrailLamp> lamps, float dark)
    {
        var from = p + n * (leaf ? 0.02f : 0.07f) + new Vector3(0, 0.03f, 0);
        float open = 0, of = 0;
        foreach (var d in Sky) { float w = leaf ? 1 : Math.Max(0, 0.25f + 0.75f * Vector3.Dot(n, d)); of += leaf ? 1 : 0.25f + 0.75f * d.Y; if (w > 0) open += w * Through(from, d, 24); }
        open = Math.Min(1.15f, open / of);
        float facing = Vector3.Dot(n, toSun); facing = leaf ? 0.45f + 0.45f * MathF.Abs(facing) : Math.Max(0, facing);
        float sun = 0;
        if (facing > 0) { var side = Vector3.Normalize(Vector3.Cross(toSun, Vector3.UnitY)); var up = Vector3.Cross(side, toSun); foreach (var (a, b) in new[] { (0f, 0f), (1f, 0f), (-1f, 0f), (0f, 1f), (0f, -1f) }) sun += Through(from, Vector3.Normalize(toSun + (side * a + up * b) * 0.03f), 90) / 5; }
        // where the game draws moving shadows too, the painted one must leave them something to do
        var light = c.Sky * (0.32f + 0.68f * open) + c.Sun * facing * (dark + (1 - dark) * sun);
        // sunlit ground around throws light back
        light += c.Sun * 0.10f * (1 - 0.5f * n.Y) * open;
        foreach (var l in lamps)
        {
            var to = l.At - p; float dist = to.Length(); if (dist >= l.Range) continue;
            float fall = 1 - dist / l.Range * (dist / l.Range); fall *= fall;
            float turned = leaf ? 0.7f : Math.Max(0, 0.25f + 0.75f * Vector3.Dot(n, to / Math.Max(dist, 0.01f)));
            if (turned > 0) light += new Vector3(1f, 0.6f, 0.28f) * (0.5f * l.Strength * fall * turned * (dist < 0.4f ? 1 : Through(from, to / dist, dist - 0.3f)));
        }
        return light;
    }
}
