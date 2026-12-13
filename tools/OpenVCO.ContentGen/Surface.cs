using System.Numerics;
using OpenVCO.Formats.Models;

namespace OpenVCO.ContentGen;

/// <summary>Walkable surface of a scene (its walk_patch GM): ground height lookup and random ground points.</summary>
public sealed class Surface
{
    private const float Cell = 8f;
    private readonly List<(Vector3 A, Vector3 B, Vector3 C)> _triangles = new();
    private readonly Dictionary<(int, int), List<int>> _grid = new();
    private readonly List<Vector3> _vertices = new();

    public Surface(GmModel model)
    {
        foreach (GmObject obj in model.Objects)
        {
            if (obj.BufferIndex < 0 || obj.BufferIndex >= model.Buffers.Length) continue;
            Vector3[] positions = model.Buffers[obj.BufferIndex].Positions;
            foreach ((int a, int b, int c) in model.ObjectTriangles(obj))
            {
                if (a >= positions.Length || b >= positions.Length || c >= positions.Length) continue;
                Add(positions[a], positions[b], positions[c]);
            }
        }
        foreach (GmVertexBuffer buffer in model.Buffers) _vertices.AddRange(buffer.Positions);
    }

    public int TriangleCount => _triangles.Count;

    private void Add(Vector3 a, Vector3 b, Vector3 c)
    {
        int index = _triangles.Count;
        _triangles.Add((a, b, c));
        int x0 = (int)MathF.Floor(MathF.Min(a.X, MathF.Min(b.X, c.X)) / Cell), x1 = (int)MathF.Floor(MathF.Max(a.X, MathF.Max(b.X, c.X)) / Cell);
        int z0 = (int)MathF.Floor(MathF.Min(a.Z, MathF.Min(b.Z, c.Z)) / Cell), z1 = (int)MathF.Floor(MathF.Max(a.Z, MathF.Max(b.Z, c.Z)) / Cell);
        if ((x1 - x0) * (z1 - z0) > 4096) return;
        for (int x = x0; x <= x1; x++)
            for (int z = z0; z <= z1; z++)
            {
                if (!_grid.TryGetValue((x, z), out List<int>? list)) _grid[(x, z)] = list = new List<int>();
                list.Add(index);
            }
    }

    /// <summary>Highest walkable height at (x, z), or null when (x, z) is off the walk patch.</summary>
    public float? HeightAt(float x, float z)
    {
        if (!_grid.TryGetValue(((int)MathF.Floor(x / Cell), (int)MathF.Floor(z / Cell)), out List<int>? list)) return null;
        float? best = null;
        foreach (int index in list)
        {
            (Vector3 a, Vector3 b, Vector3 c) = _triangles[index];
            float? y = Intersect(a, b, c, x, z);
            if (y != null && (best == null || y > best)) best = y;
        }
        return best;
    }

    /// <summary>Ground point at (x, z); off the patch, the nearest point on it within maxDistance (null when none).</summary>
    public Vector3? Snap(float x, float z, float maxDistance = 12f)
    {
        if (HeightAt(x, z) is float y) return new Vector3(x, y, z);
        for (float radius = 1f; radius <= maxDistance; radius += 1f)
            for (int step = 0; step < 16; step++)
            {
                float angle = step * MathF.PI / 8f;
                float px = x + radius * MathF.Cos(angle), pz = z + radius * MathF.Sin(angle);
                if (HeightAt(px, pz) is float h) return new Vector3(px, h, pz);
            }
        return null;
    }

    /// <summary>The walk-patch vertex nearest the median X/Z (the same rule the server uses for a scene's default spawn).</summary>
    public Vector3 Center()
    {
        if (_vertices.Count == 0) return Vector3.Zero;
        float mx = _vertices.Select(v => v.X).OrderBy(v => v).ElementAt(_vertices.Count / 2);
        float mz = _vertices.Select(v => v.Z).OrderBy(v => v).ElementAt(_vertices.Count / 2);
        return _vertices.OrderBy(v => (v.X - mx) * (v.X - mx) + (v.Z - mz) * (v.Z - mz)).First();
    }

    /// <summary>Uniform random ground point on gently sloped triangles.</summary>
    public Vector3? Sample(Random random, Func<Vector3, bool> accept, int tries = 400)
    {
        if (_triangles.Count == 0) return null;
        for (int i = 0; i < tries; i++)
        {
            (Vector3 a, Vector3 b, Vector3 c) = _triangles[random.Next(_triangles.Count)];
            Vector3 normal = Vector3.Cross(b - a, c - a);
            float length = normal.Length();
            if (length < 0.5f || MathF.Abs(normal.Y) / length < 0.8f) continue;
            float r1 = (float)random.NextDouble(), r2 = (float)random.NextDouble();
            if (r1 + r2 > 1f) (r1, r2) = (1f - r1, 1f - r2);
            Vector3 point = a + r1 * (b - a) + r2 * (c - a);
            if (HeightAt(point.X, point.Z) is float top && top > point.Y + 0.5f) continue;
            if (accept(point)) return point;
        }
        return null;
    }

    private static float? Intersect(Vector3 a, Vector3 b, Vector3 c, float x, float z)
    {
        float d = (b.Z - c.Z) * (a.X - c.X) + (c.X - b.X) * (a.Z - c.Z);
        if (MathF.Abs(d) < 1e-6f) return null;
        float u = ((b.Z - c.Z) * (x - c.X) + (c.X - b.X) * (z - c.Z)) / d;
        float v = ((c.Z - a.Z) * (x - c.X) + (a.X - c.X) * (z - c.Z)) / d;
        float w = 1f - u - v;
        const float e = -1e-4f;
        if (u < e || v < e || w < e) return null;
        return u * a.Y + v * b.Y + w * c.Y;
    }
}
