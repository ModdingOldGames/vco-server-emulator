using System.Numerics;
using OpenVCO.Formats;
using OpenVCO.Formats.Navigation;
using OpenVCO.Formats.Scenes;
using OpenVCO.Formats.Trails;

namespace OpenVCO.Trails;

/// <summary>Whether somebody can get stuck, and whether everything a story needs is there and can be reached (docs/design/expeditions.md 9.6).</summary>
static class Check
{
    public static void Run(Maker m, ResourceLocator game, Recipe r)
    {
        void Bad(string s) => m.Problems.Add(s);
        var room = RoomFile.Parse(m.Room.Write().Split('\n')); var grid = room.Grid(); var way = room.Place("entrance"); if (way == null) return;
        bool Open((int X, int Z) c) => grid.IsOpen(c.X, c.Z);
        var start = grid.Cell(way.X, way.Z); if (!Open(start)) { Bad("the way in stands in something"); return; }
        // 1, 2: one reaches everything, and walking goes both ways on this grid, so everybody gets back
        var steps = Flood(grid, start); int open = 0, lost = 0;
        // a high tide may cut the land in two
        var dry = NavGrid.FromRoom(room, room.Blocks.Where(b => (b.Piece != Surface.Closing || b.When.IsAlways) && b.When.Holds(room.Start)).ToList()); var all = Flood(dry, start);
        for (int z = 0; z < dry.Height; z++) for (int x = 0; x < dry.Width; x++) if (dry.IsOpen(x, z)) { open++; if (all[z * dry.Width + x] < 0) lost++; }
        if (lost > open / 50) Bad($"{lost * 0.25f:0} square metres are open but not reached");
        // 3: the main ways are wide enough for a party with a pack animal
        foreach (var p in r.All("path")) if (p.F(0) < 2.5f) Bad($"line {p.Number}: a path is at least 2.5 m wide");
        // 5: people, enemies and things are reached to within two metres, and nobody stands in something
        foreach (var p in room.Places)
        {
            var c = grid.Cell(p.X, p.Z); bool near = false;
            for (int a = -4; a <= 4; a++) for (int b = -4; b <= 4; b++) if (a * a + b * b <= 16 && c.X + a >= 0 && c.Z + b >= 0 && c.X + a < grid.Width && c.Z + b < grid.Height && steps[(c.Z + b) * grid.Width + c.X + a] >= 0) near = true;
            string spot = "";
            if (!near || !Open(c)) { int best = -1; float gap = 999; for (int i = 0; i < steps.Length; i++) if (steps[i] >= 0) { var (sx, sz) = grid.Center(i % grid.Width, i / grid.Width); float d = Vector2.Distance(new(sx, sz), new(p.X, p.Z)); if (d < gap) { gap = d; best = i; } } if (best >= 0) { var (sx, sz) = grid.Center(best % grid.Width, best / grid.Width); spot = $", the nearest free spot is {sx:0.0} {sz:0.0}, {gap:0.0} m away"; near |= m.Inside.Contains(p.Name) && gap < 2.4f; } }
            if (!near) Bad($"place {p.Name} cannot be reached{spot}");
            else if (!m.Inside.Contains(p.Name) && !Open(c) && !room.Blocks.Any(b => b.Piece == Maker.Animal && b.Distance(p.X, p.Z) < 0.05f)) Bad($"place {p.Name} stands in something{spot}");
        }
        foreach (var t in room.Triggers)
        {
            bool near = false;
            for (float a = 0; a < 6.3f && !near; a += 0.4f) for (float d = 0; d <= Math.Min(2, t.Radius); d += 0.5f) { var c = grid.Cell(t.X + MathF.Sin(a) * d, t.Z + MathF.Cos(a) * d); if (Open(c) && steps[c.Z * grid.Width + c.X] >= 0) near = true; }
            if (!near) Bad($"thing {t.Id} cannot be reached");
        }
        if (room.Place("packmaster") == null) Bad("no place \"packmaster\"");
        // nobody stands behind or in a bush
        foreach (var p in room.Places) foreach (var b in m.Bushes)
            if (Vector2.Distance(new(p.X, p.Z), b.At) - b.R is < Maker.FreeOfLeaves - 0.01f and var left) Bad($"line {b.Line}: a bush at {b.At.X:0.0} {b.At.Y:0.0} grows {Math.Max(0, left):0.0} m from {p.Name}, {Maker.FreeOfLeaves} m are kept free");
        // what one sees underfoot is what one walks on, and nobody walks into deep water
        foreach (var f in Surface.Faults(m, game, room))
        {
            string what = f.What == "deep" ? $"water {f.Worst:0.0} m deep on {f.Area:0} square metres" : $"one sinks {f.Worst:0.00} m into {f.Picture} on {f.Area:0.0} square metres";
            what += $" at {f.X:0.0} {f.Z:0.0}{(f.When == "" ? "" : " when " + f.When)}";
            if (f.What == "deep" || f.Area >= 3 && f.Worst > RoomFile.StepUp) Bad(what); else m.Notes.Add(what);
        }
        // nobody walks into walls, logs and beams, and no tide leaves anybody in the water; what a prop's boughs or a small thing do is told only
        foreach (var f in Solids.Run(m, game))
        {
            string what = $"{f.What}: {f.Picture} on {f.Area:0.0} square metres at {f.X:0.0} {f.Z:0.0}{(f.When == "" ? "" : " when " + f.When)}";
            if (f.What.StartsWith("left") || f.What == "solid" && f.Picture.StartsWith("built") && f.Area >= 2) Bad(what); else if (f.What != "solid") m.Notes.Add(what);
        }
        // 6: room to fight in; fight x z radius
        foreach (var f in r.All("fight"))
        {
            int free = 0; for (int z = 0; z < grid.Height; z++) for (int x = 0; x < grid.Width; x++) { var (cx, cz) = grid.Center(x, z); if (grid.IsOpen(x, z) && Vector2.Distance(new(cx, cz), new(f.F(0), f.F(1))) < f.F(2)) free++; }
            if (free * 0.25f < 100) Bad($"line {f.Number}: only {free * 0.25f:0} square metres to fight in, 100 are needed");
        }
        // 7: a thousand walks between any two spots with the walker's own rules: straight on, sliding, and by the found way
        var spots = new List<(float X, float Z)>(); for (int z = 0; z < grid.Height; z++) for (int x = 0; x < grid.Width; x++) if (steps[z * grid.Width + x] >= 0) spots.Add(grid.Center(x, z));
        var dice = new Noise(77); int stuck = 0; (float X, float Z) where = default;
        for (int i = 0; i < 1000; i++)
        {
            var a = spots[(int)(dice.Next() * spots.Count * 0.9999f)]; var b = spots[(int)(dice.Next() * spots.Count * 0.9999f)];
            var stop = grid.ClipToOpen(a.X, a.Z, b.X, b.Z); // as far as one gets by running straight on
            var path = grid.FindPath(stop.X, stop.Z, way.X, way.Z); // and from there home
            if (path == null || path.Count == 0 || Vector2.Distance(new(path[^1].X, path[^1].Z), new(way.X, way.Z)) > 1.5f) { stuck++; where = stop; }
        }
        if (stuck > 0) Bad($"{stuck} of 1000 walks ended where nobody gets home from, one at {where.X:0.0} {where.Z:0.0}");
        // 8: pictures
        foreach (var (t, f) in m.Trail.Bodies.Select(b => (b.Texture, b.Folders)).Concat(m.Trail.Land.Layers.Select(l => (l.Texture, l.Folders))).Distinct()) if (game.FindTexture(t, f.Split(';')) == null) Bad($"no picture {t} in {f}");
        // 9: the camera, five metres behind and three above, sees the walker from most spots and most sides
        int free9 = 0, all9 = 0;
        for (int i = 0; i < 200; i++)
        {
            var p = spots[(int)(dice.Next() * spots.Count * 0.9999f)]; float y = room.HeightAt(p.X, p.Z) ?? 0;
            for (int k = 0; k < 8; k++)
            {
                all9++; float a = k * MathF.PI / 4; bool ok = true;
                for (float d = 0.5f; d <= 3.5f && ok; d += 0.5f) { float x = p.X + MathF.Sin(a) * d, z = p.Z + MathF.Cos(a) * d, eye = y + 1.6f + d * 0.5f; if ((room.Ground!.LandAt(x, z) ?? 99) > eye || room.Blocks.Any(b => b.Top > eye && b.Bottom < eye && b.Distance(x, z) <= 0)) ok = false; }
                if (ok) free9++;
            }
        }
        if (free9 < all9 * 0.75f) Bad($"the camera is free from only {100 * free9 / all9} % of the sides");
        int built = m.Trail.Bodies.Sum(b => b.Index.Count) / 3;
        if (built >= 60000) Bad($"{built} triangles of built things, less than 60000 are allowed: fewer sides, pieces and carved points");
        m.Notes.Add($"{open * 0.25f:0} square metres to walk on, farthest way {steps.Max() * 0.5f:0} m, camera free from {100 * free9 / all9} % of the sides");
    }

    public static int[] Flood(NavGrid g, (int X, int Z) start)
    {
        var s = new int[g.Width * g.Height]; Array.Fill(s, -1); s[start.Z * g.Width + start.X] = 0; var q = new Queue<(int X, int Z)>(); q.Enqueue(start);
        while (q.Count > 0) { var (x, z) = q.Dequeue(); foreach (var (a, b) in new[] { (x + 1, z), (x - 1, z), (x, z + 1), (x, z - 1) }) if (g.IsOpen(a, b) && s[b * g.Width + a] < 0) { s[b * g.Width + a] = s[z * g.Width + x] + 1; q.Enqueue((a, b)); } }
        return s;
    }
}
