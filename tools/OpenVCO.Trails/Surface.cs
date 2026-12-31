using System.Numerics;
using OpenVCO.Formats;
using OpenVCO.Formats.Navigation;
using OpenVCO.Formats.Scenes;
using OpenVCO.Formats.Trails;

namespace OpenVCO.Trails;

/// <summary>What one sees underfoot against what one walks on: planks, rafts, hulls and ice one would sink through, and water one would
/// walk into over the knees. Everything is looked at from above at the points of a square lattice.</summary>
sealed class Surface
{
    /// <summary>Deepest water people wade through. From SinkFrom to SinkTo above the ground (or the water on it) something seen is a floor;
    /// higher it is a table, an awning or a roof. SinkSome: from there what comes and goes closes its spot. Least: the smallest fault that counts, in square metres.
    /// Dry: water that comes and goes closes from this depth, so that nobody whom it moves aside is left standing in it.</summary>
    public const float Wade = 0.6f, SinkFrom = 0.22f, SinkTo = 1.05f, Least = 0.75f, OverWater = 0.07f, SinkSome = 0.45f, Dry = 0.3f;

    public sealed record Fault(string What, float Area, float X, float Z, float Worst, string Picture, string When);

    public static bool IsWater(TrailMesh m) => m.Texture.StartsWith("water", StringComparison.OrdinalIgnoreCase);

    public readonly float X, Z, Step; public readonly int Wide, High;
    readonly float[] _water; // the highest that is always there
    public readonly List<(string Picture, string When, bool Water, float[] Top)> Seen = new();
    static readonly System.Collections.Concurrent.ConcurrentDictionary<string, List<TrailMesh>> Things = new();

    /// <param name="x">The first point; the others lie <paramref name="step"/> metres apart.</param>
    public Surface(Maker m, ResourceLocator game, float x, float z, float step, int wide, int high)
    {
        (X, Z, Step, Wide, High) = (x, z, step, wide, high);
        _water = new float[wide * high]; Array.Fill(_water, float.NaN);
        foreach (var b in m.Trail.Bodies) if (IsWater(b)) Lay(b, b.When, p => p, null);
        foreach (var s in Seen) if (s.When.Length == 0) for (int i = 0; i < _water.Length; i++) if (!float.IsNaN(s.Top[i]) && !(s.Top[i] <= _water[i])) _water[i] = s.Top[i];
        var most = new float[wide * high];
        for (int i = 0; i < most.Length; i++) { var (px, pz) = At(i); float g = m.Room.Ground!.LandAt(px, pz) ?? 0; most[i] = (_water[i] > g ? _water[i] : g) + SinkTo; }
        foreach (var b in m.Trail.Bodies) if (!b.Cutout && !IsWater(b)) Lay(b, b.When, p => p, most);
        foreach (var p in m.Trail.Props)
            foreach (var k in Load(p.Thing, game)) Lay(k, p.When, p.Place, most);
    }

    public (float X, float Z) At(int i) => (X + i % Wide * Step, Z + i / Wide * Step);
    public float WaterAt(int i) => _water[i];

    public static List<TrailMesh> Load(TrailThing thing, ResourceLocator game)
    {
        lock (Things) return Things.GetOrAdd(thing.Key, _ => thing.Load(game).Where(t => !Leaves(t)).ToList());
    }

    // cut-out leaves and grass are no floor
    static bool Leaves(TrailMesh k) => k.Texture.EndsWith(".tga", StringComparison.OrdinalIgnoreCase);

    void Lay(TrailMesh b, string when, Func<Vector3, Vector3> at, float[]? most)
    {
        bool water = most == null; string name = b.Texture;
        var e = Seen.Find(s => s.Picture == name && s.When == when);
        if (e.Top == null) { e = (name, when, water, new float[Wide * High]); Array.Fill(e.Top, float.NaN); Seen.Add(e); }
        for (int i = 0; i + 2 < b.Index.Count; i += 3)
        {
            Vector3 p = at(b.Pos[b.Index[i]]), q = at(b.Pos[b.Index[i + 1]]), r = at(b.Pos[b.Index[i + 2]]);
            var n = Vector3.Cross(q - p, r - p); float l = n.Length(); if (l < 1e-6f || MathF.Abs(n.Y) / l < 0.55f) continue;
            float d = (q.Z - r.Z) * (p.X - r.X) + (r.X - q.X) * (p.Z - r.Z); if (MathF.Abs(d) < 1e-7f) continue;
            int x0 = Math.Max(0, (int)MathF.Ceiling((MathF.Min(p.X, MathF.Min(q.X, r.X)) - X) / Step - 0.01f)), x1 = Math.Min(Wide - 1, (int)MathF.Floor((MathF.Max(p.X, MathF.Max(q.X, r.X)) - X) / Step + 0.01f));
            int z0 = Math.Max(0, (int)MathF.Ceiling((MathF.Min(p.Z, MathF.Min(q.Z, r.Z)) - Z) / Step - 0.01f)), z1 = Math.Min(High - 1, (int)MathF.Floor((MathF.Max(p.Z, MathF.Max(q.Z, r.Z)) - Z) / Step + 0.01f));
            for (int z = z0; z <= z1; z++) for (int x = x0; x <= x1; x++)
            {
                float cx = X + x * Step, cz = Z + z * Step;
                float u = ((q.Z - r.Z) * (cx - r.X) + (r.X - q.X) * (cz - r.Z)) / d, v = ((r.Z - p.Z) * (cx - r.X) + (p.X - r.X) * (cz - r.Z)) / d;
                if (u < -1e-3f || v < -1e-3f || u + v > 1.001f) continue;
                float y = u * p.Y + v * q.Y + (1 - u - v) * r.Y; int c = z * Wide + x;
                if (most != null && y > most[c]) continue; // an awning says nothing about the floor
                if (!(y <= e.Top[c])) e.Top[c] = y;
            }
        }
    }

    /// <summary>How far what is seen lies over what is walked on, where that is wrong; else 0. The squares are the lattice.</summary>
    float[] Off((string Picture, string When, bool Water, float[] Top) s, NavGrid grid, RoomFile room, bool wade)
    {
        var off = new float[s.Top.Length]; var also = s.When.Length == 0 ? null : room.Blocks.Where(b => Covers(b.When, RoomWhen.Parse(s.When))).ToList();
        for (int i = 0; i < off.Length; i++)
        {
            if (float.IsNaN(s.Top[i]) || !grid.IsOpen(i % grid.Width, i / grid.Width)) continue;
            var (x, z) = At(i); float up = s.Top[i] - (room.HeightAt(x, z) ?? 0);
            if (!(s.Water ? up > (also == null || wade ? Wade : Dry) : up > (also == null ? SinkFrom : SinkSome) && !(s.Top[i] < _water[i] + OverWater))) continue;
            if (wade && !s.Water && Seen.Any(o => o.Water && o.When == s.When && s.Top[i] < o.Top[i] + OverWater)) continue; // foam on the water one wades through
            if (also != null && also.Any(b => b.Distance(x, z) < RoomFile.Shoulder)) continue;
            off[i] = up;
        }
        return off;
    }

    // what an enemy's trick leaves for a second or two
    public static bool Trick(Maker m, string when) => RoomWhen.Parse(when).Terms.Any(t => m.Room.State(t.State)!.Values.Contains("warn"));

    // whether the first always holds when the second does
    public static bool Covers(RoomWhen wide, RoomWhen narrow) => wide.Terms.All(w => narrow.Terms.Any(n => n.State == w.State && n.Values.All(v => w.Values.Contains(v))));

    public const string Closing = "closed";

    /// <summary>Closes what one would sink into and cannot step on; what comes and goes in its own states only: a tide, a stack, a fallen tent. The spots of the last enemy's
    /// tricks stay open: one is to walk out of them.</summary>
    public static void Shut(Maker m, ResourceLocator game)
    {
        var room = m.Room; var open = room.Blocks.Where(b => b.When.IsAlways).ToList(); var grid = NavGrid.FromRoom(room, open); float cell = grid.CellSize;
        var on = new Surface(m, game, grid.MinX + cell / 2, grid.MinZ + cell / 2, cell, grid.Width, grid.Height);
        foreach (var s in on.Seen.ToList())
        {
            if (Trick(m, s.When)) continue;
            var when = RoomWhen.Parse(s.When);
            // what the half-metre squares of the land are too coarse for: a rail, a trunk, a ledge
            var off = on.Off(s, grid, room, m.Wading.Contains(s.When)); int w = grid.Width; if (s.When.Length == 0) for (int i = 0; i < off.Length; i++) if (off[i] <= RoomFile.StepUp) off[i] = 0;
            foreach (var group in Groups(off.Select(o => o > 0).ToArray(), w)) if (group.Count * cell * cell < Least) foreach (int i in group) off[i] = 0;
            Close(room, grid, off, when);
        }
        // and what one's body would stand in, though its top is too high or too round for a floor: logs beside each other, leaning rock, a wall made without a block
        foreach (string state in m.Trail.Bodies.Where(b => !b.Cutout && !IsWater(b)).Select(b => b.When).Distinct().OrderBy(s => s.Length).ToList())
        {
            if (Trick(m, state) || m.Through.Contains(state)) continue;
            var when = RoomWhen.Parse(state); var now = NavGrid.FromRoom(room, room.Blocks.Where(b => Covers(b.When, when)).ToList());
            var hit = new int[now.Width * now.Height]; var open2 = new int[hit.Length]; for (int i = 0; i < hit.Length; i++) open2[i] = now.IsOpen(i % now.Width, i / now.Width) ? 0 : -1;
            foreach (var b in m.Trail.Bodies) if (b.When == state && !b.Cutout && !IsWater(b) && !Solids.Soft(b.Texture)) Solids.Mark(b, p => p, now, room, open2, hit);
            var off = new float[hit.Length];
            foreach (var group in Groups(hit.Select(h => h >= Solids.Enough).ToArray(), now.Width)) if (group.Count * cell * cell >= Solids.Small) foreach (int i in group) off[i] = 1;
            // where somebody stands or sits (on his cart, under a dragon) stays as the story has it
            for (int i = 0; i < off.Length; i++) if (off[i] > 0) { var (x, z) = now.Center(i % now.Width, i / now.Width); if (room.Places.Any(p => (p.X - x) * (p.X - x) + (p.Z - z) * (p.Z - z) < 0.75f * 0.75f)) off[i] = 0; }
            Close(room, now, off, when);
        }
        // land behind walls that are walls now
        if (room.Place("entrance") is not { } way) return;
        var land = NavGrid.FromRoom(room, room.Blocks.Where(b => b.When.IsAlways).ToList()); var from = land.Cell(way.X, way.Z); if (!land.IsOpen(from.X, from.Z)) return;
        var steps = Check.Flood(land, from); var lost = new float[steps.Length]; for (int i = 0; i < lost.Length; i++) if (land.IsOpen(i % land.Width, i / land.Width) && steps[i] < 0) lost[i] = 1;
        foreach (var group in Groups(lost.Select(v => v > 0).ToArray(), land.Width))
            if (group.Count * cell * cell < 3 || group.Any(i => { var (x, z) = land.Center(i % land.Width, i / land.Width); return room.Places.Any(p => MathF.Abs(p.X - x) + MathF.Abs(p.Z - z) < 1.5f) || room.Triggers.Any(t => MathF.Abs(t.X - x) + MathF.Abs(t.Z - z) < 2); })) foreach (int i in group) lost[i] = 0;
        Close(room, land, lost, RoomWhen.Parse(""));
    }

    // squares to close, put together to boxes as wide and as long as they go
    static void Close(RoomFile room, NavGrid grid, float[] off, RoomWhen when)
    {
        int w = grid.Width; float cell = grid.CellSize;
        for (int i = 0; i < off.Length; i++)
        {
            if (off[i] == 0) continue;
            int wide = 1, high = 1; while (i % w + wide < w && off[i + wide] > 0) wide++;
            while ((i / w + high) < grid.Height && Enumerable.Range(i + high * w, wide).All(k => off[k] > 0)) high++;
            for (int r = 0; r < high; r++) for (int c = 0; c < wide; c++) off[i + r * w + c] = 0;
            var (x, z) = grid.Center(i % w, i / w); float low = 999, y = -999;
            for (int r = 0; r < high; r++) for (int c = 0; c < wide; c++) { float g = room.HeightAt(x + c * cell, z + r * cell) ?? 0; low = Math.Min(low, g); y = Math.Max(y, g); }
            room.Blocks.Add(new RoomBlock { Piece = Closing, When = when, X = x + (wide - 1) * cell / 2, Z = z + (high - 1) * cell / 2, HalfX = (wide - 1) * cell / 2, HalfZ = (high - 1) * cell / 2, Bottom = low - 1, Top = y + 0.6f });
        }
    }

    /// <summary>Points that hang together, each group with all its points.</summary>
    public static IEnumerable<List<int>> Groups(bool[] on, int wide)
    {
        var done = new bool[on.Length]; var todo = new Queue<int>();
        for (int i = 0; i < on.Length; i++)
        {
            if (!on[i] || done[i]) continue;
            var all = new List<int>(); todo.Enqueue(i); done[i] = true;
            while (todo.Count > 0)
            {
                int c = todo.Dequeue(); all.Add(c); int x = c % wide;
                foreach (int k in new[] { x > 0 ? c - 1 : -1, x < wide - 1 ? c + 1 : -1, c - wide, c + wide }) if (k >= 0 && k < on.Length && on[k] && !done[k]) { done[k] = true; todo.Enqueue(k); }
            }
            yield return all;
        }
    }

    /// <summary>Open squares one gets to where the picture and the walk do not agree. Something that is there only in some states counts too,
    /// except where a block closes the spot in the same states.</summary>
    public static List<Fault> Faults(Maker m, ResourceLocator game, RoomFile room)
    {
        var grid = room.Grid(); var way = room.Place("entrance"); var faults = new List<Fault>(); if (way == null) return faults;
        var steps = Check.Flood(grid, grid.Cell(way.X, way.Z)); float cell = grid.CellSize;
        var on = new Surface(m, game, grid.MinX + cell / 2, grid.MinZ + cell / 2, cell, grid.Width, grid.Height);
        foreach (var s in on.Seen)
        {
            if (Trick(m, s.When)) continue;
            var off = on.Off(s, grid, room, m.Wading.Contains(s.When)); for (int i = 0; i < off.Length; i++) if (steps[i] < 0) off[i] = 0;
            foreach (var group in Groups(off.Select(o => o > 0).ToArray(), grid.Width))
            {
                float area = group.Count * cell * cell; if (area < Least) continue;
                int at = group.MaxBy(i => off[i]); var (x, z) = on.At(at);
                faults.Add(new(s.Water ? "deep" : "sinks", area, x, z, off[at], s.Picture, s.When));
            }
        }
        return faults;
    }
}
