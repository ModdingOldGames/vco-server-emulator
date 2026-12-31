using System.Globalization;
using System.Numerics;
using OpenVCO.Formats;
using OpenVCO.Formats.Trails;

namespace OpenVCO.Trails;

/// <summary>"pieces": what stands in a 0.70 scene model, each thing with the box to cut it out with, and a sheet of pictures.</summary>
static class Pieces
{
    public static void Run(ResourceLocator game, string model, string folders, string output, float most, float gap)
    {
        var all = new TrailThing { Model = model, Folders = folders }.Load(game);
        // triangles belong together when they share a corner's place; then boxes that touch are joined
        var parent = new List<int>(); int Find(int i) { while (parent[i] != i) i = parent[i] = parent[parent[i]]; return i; }
        var at = new Dictionary<(int, int, int), int>(); var tris = new List<(int Id, Vector3 A, Vector3 B, Vector3 C, string T)>();
        int Node(Vector3 p) { var k = ((int)MathF.Round(p.X * 50), (int)MathF.Round(p.Y * 50), (int)MathF.Round(p.Z * 50)); if (!at.TryGetValue(k, out int n)) { n = at[k] = parent.Count; parent.Add(n); } return n; }
        foreach (var m in all) for (int i = 0; i < m.Index.Count; i += 3)
        {
            var (a, b, c) = (m.Pos[m.Index[i]], m.Pos[m.Index[i + 1]], m.Pos[m.Index[i + 2]]);
            int x = Find(Node(a)), y = Find(Node(b)); parent[x] = y; int z = Find(Node(c)); parent[Find(y)] = z; tris.Add((z, a, b, c, m.Texture));
        }
        var boxes = tris.GroupBy(t => Find(t.Id)).Select(g => (Lo: g.Aggregate(new Vector3(1e9f), (l, t) => Vector3.Min(l, Vector3.Min(t.A, Vector3.Min(t.B, t.C)))), Hi: g.Aggregate(new Vector3(-1e9f), (l, t) => Vector3.Max(l, Vector3.Max(t.A, Vector3.Max(t.B, t.C)))), N: g.Count(), T: string.Join(",", g.Select(t => t.T).Distinct()))).Where(b => (b.Hi - b.Lo).X < most && (b.Hi - b.Lo).Z < most).ToList();
        for (bool any = true; any;)
        {
            any = false;
            for (int i = 0; i < boxes.Count && !any; i++) for (int j = i + 1; j < boxes.Count; j++)
            {
                var (p, q) = (boxes[i], boxes[j]);
                if (p.Lo.X > q.Hi.X + gap || q.Lo.X > p.Hi.X + gap || p.Lo.Z > q.Hi.Z + gap || q.Lo.Z > p.Hi.Z + gap || p.Lo.Y > q.Hi.Y + 0.3f || q.Lo.Y > p.Hi.Y + 0.3f) continue;
                var lo = Vector3.Min(p.Lo, q.Lo); var hi = Vector3.Max(p.Hi, q.Hi);
                if ((hi - lo).X > most || (hi - lo).Z > most) continue;
                boxes[i] = (lo, hi, p.N + q.N, string.Join(",", (p.T + "," + q.T).Split(',').Distinct())); boxes.RemoveAt(j); any = true; break;
            }
        }
        // one of each look
        var kinds = boxes.Where(b => b.N >= 4).GroupBy(b => (b.N, b.T)).Select(g => (g.First(), Count: g.Count())).OrderByDescending(b => (b.Item1.Hi - b.Item1.Lo).Y).Take(40).ToList();
        const int cell = 240, cols = 6; int rows = (kinds.Count + cols - 1) / cols;
        var sheet = new byte[cols * cell * rows * cell * 4];
        for (int i = 0; i < kinds.Count; i++)
        {
            var b = kinds[i].Item1; var thing = new TrailThing { Model = model, Folders = folders, Center = (b.Lo + b.Hi) / 2, Size = b.Hi - b.Lo };
            var s = thing.Size;
            Console.WriteLine(string.Create(CultureInfo.InvariantCulture, $"{i,2}: cut {model} {thing.Center.X:0.##} {thing.Center.Y:0.##} {thing.Center.Z:0.##} {s.X:0.##} {s.Y:0.##} {s.Z:0.##}  | {b.N} triangles, {kinds[i].Count} like it, {b.T}"));
            var r = new Raster(cell, cell); float d = Math.Max(s.Y, Math.Max(s.X, s.Z)) * 1.25f + 0.3f;
            r.Look(new Vector3(d * 0.6f, s.Y / 2 + d * 0.45f, -d), new Vector3(0, s.Y / 2, 0), 48);
            foreach (var m in thing.Load(game)) r.Draw(m, game, null, false);
            Blit(sheet, cols * cell, r, i % cols * cell, i / cols * cell);
            foreach (string t in r.Missing) Console.WriteLine("    no picture " + t);
        }
        Raster.Png(output, cols * cell, rows * cell, sheet);
    }

    /// <summary>"ground": pictures laid out as ground, 8 x 8 m each.</summary>
    public static void Ground(ResourceLocator game, IReadOnlyList<string> textures, string output, float metres)
    {
        const int cell = 300, cols = 5; int rows = (textures.Count + cols - 1) / cols;
        var sheet = new byte[cols * cell * rows * cell * 4];
        for (int i = 0; i < textures.Count; i++)
        {
            string name = textures[i]; int slash = name.LastIndexOf('/');
            var m = new TrailMesh { Texture = name[(slash + 1)..], Folders = slash > 0 ? name[..slash] : "SCENE", TwoSided = true };
            for (int k = 0; k < 4; k++) m.Add(new Vector3(k % 2 * 8 - 4, 0, k / 2 * 8 - 4), Vector3.UnitY, new Vector2(k % 2, k / 2) * 8 / metres);
            m.Tri(0, 2, 1); m.Tri(1, 2, 3);
            var r = new Raster(cell, cell); r.Look(new Vector3(0, 6.5f, -6.5f), new Vector3(0, 0, -0.4f), 50); r.Draw(m, game, null, false);
            Console.WriteLine(i + ": " + name + (r.Missing.Count > 0 ? " MISSING" : ""));
            Blit(sheet, cols * cell, r, i % cols * cell, i / cols * cell);
        }
        Raster.Png(output, cols * cell, rows * cell, sheet);
    }

    /// <summary>"tiles": every picture of these texture folders that can be laid out without a seam, small, 14 in a row, in the order printed.</summary>
    public static void Tiles(ResourceLocator game, IEnumerable<string> folders, string output, float worst)
    {
        const int cell = 104, cols = 14;
        var seen = new HashSet<string>(); var found = new List<(string Name, Raster.Picture P)>();
        foreach (string folder in folders)
            foreach (string file in Directory.GetFiles(game.Find("TEXTURES/" + folder)!, "*.tx").OrderBy(f => f, StringComparer.OrdinalIgnoreCase))
            {
                if (!seen.Add(Convert.ToHexString(System.Security.Cryptography.MD5.HashData(File.ReadAllBytes(file))))) continue;
                Raster.Picture? p; string name = Path.GetFileNameWithoutExtension(file);
                try { p = Raster.Picture.Load(game, name, folder); } catch (Exception) { continue; }
                if (p == null || p.W < 128 || p.H < 128 || p.Levels.Count < 3) continue;
                var (w, h, px) = p.Levels[1];
                double seam = 0, inside = 0, clear = 0;
                double D(int a, int b) { double s = 0; for (int k = 0; k < 3; k++) s += Math.Abs(px[a * 4 + k] - px[b * 4 + k]); return s; }
                for (int y = 0; y < h; y++) { seam += D(y * w, y * w + w - 1) / h; inside += D(y * w + w / 3, y * w + w / 3 + 1) / h / 2 + D(y * w + w / 4, y * w + w / 4 + 1) / h / 2; }
                for (int x = 0; x < w; x++) { seam += D(x, (h - 1) * w + x) / w; inside += D(h / 3 * w + x, (h / 3 + 1) * w + x) / w / 2 + D(h / 4 * w + x, (h / 4 + 1) * w + x) / w / 2; }
                for (int i = 0; i < w * h; i++) if (px[i * 4 + 3] < 200) clear++;
                if (clear > w * h * 0.02 || inside < 3 || seam > inside * worst) continue;
                found.Add((folder + "/" + name, p));
            }
        int rows = (found.Count + cols - 1) / cols; var sheet = new byte[cols * cell * rows * cell * 4];
        for (int i = 0; i < found.Count; i++)
        {
            for (int y = 0; y < cell - 4; y++) for (int x = 0; x < cell - 4; x++)
            {
                var c = found[i].P.At(new Vector2(x, y) / (cell - 4), found[i].P.W / (float)cell); int at = ((i / cols * cell + y) * cols * cell + i % cols * cell + x) * 4;
                sheet[at] = (byte)(c.X * 255); sheet[at + 1] = (byte)(c.Y * 255); sheet[at + 2] = (byte)(c.Z * 255); sheet[at + 3] = 255;
            }
            if (i % cols == 0) Console.Write($"\n{i / cols + 1}: ");
            Console.Write(found[i].Name + (found[i].P.W != 256 ? "(" + found[i].P.W + ")" : "") + " ");
        }
        Console.WriteLine();
        Raster.Png(output, cols * cell, rows * cell, sheet);
    }

    /// <summary>"props": whole models by number, small, 14 in a row, in the order printed.</summary>
    public static void Props(ResourceLocator game, int first, int last, string output)
    {
        const int cell = 104, cols = 14; var shown = new List<(string Text, Raster R)>(); var looks = new HashSet<string>();
        foreach (string file in Directory.GetFiles(game.Find("MODELS/object")!, first.ToString()[..1] + "*.gm").OrderBy(f => f, StringComparer.OrdinalIgnoreCase))
        {
            if (!int.TryParse(Path.GetFileNameWithoutExtension(file), out int id) || id < first || id > last) continue;
            List<TrailMesh> meshes; try { meshes = new TrailThing { Model = "object/" + id + ".gm", Folders = "object;object/actor/misc;object/actor/body;object/actor/head;object/actor/hand" }.Load(game); } catch (Exception) { continue; }
            var lo = meshes.SelectMany(m => m.Pos).Aggregate(Vector3.Min); var hi = meshes.SelectMany(m => m.Pos).Aggregate(Vector3.Max); var s = hi - lo;
            if (!looks.Add(meshes.Sum(m => m.Index.Count) + string.Join(",", meshes.Select(m => m.Texture)) + s.ToString("0.0"))) continue;
            var r = new Raster(cell - 4, cell - 4); float d = Math.Max(s.Y, Math.Max(s.X, s.Z)) * 1.2f + 0.05f; var mid = (lo + hi) / 2;
            r.Look(mid + new Vector3(d * 0.7f, d * 0.55f, -d), mid, 50);
            foreach (var m in meshes) r.Draw(m, game, null, false);
            shown.Add(($"{id}({s.X:0.#}x{s.Y:0.#}x{s.Z:0.#}{(r.Missing.Count > 0 ? "!" : "")})", r));
        }
        int rows = (shown.Count + cols - 1) / cols; var sheet = new byte[cols * cell * rows * cell * 4];
        for (int i = 0; i < shown.Count; i++) { if (i % cols == 0) Console.Write($"\n{i / cols + 1}: "); Console.Write(shown[i].Text + " "); Blit(sheet, cols * cell, shown[i].R, i % cols * cell, i / cols * cell); }
        Console.WriteLine();
        Raster.Png(output, cols * cell, rows * cell, sheet);
    }

    /// <summary>"creatures": one picture of 480 x 400 for each model number, for choosing animals; 0.70 pictures, so never into git.</summary>
    public static void Creatures(ResourceLocator game, IEnumerable<int> ids, string folder)
    {
        Directory.CreateDirectory(folder);
        foreach (int id in ids)
        {
            // the look stands in the ini: which model (often another number) and which folder of pictures; "01" behind the number is the body when the first is only a block
            string ini = game.Find($"ini/objects/{id}.ini") is { } path ? File.ReadAllText(path, System.Text.Encoding.Latin1) : "";
            string Of(string key) => System.Text.RegularExpressions.Regex.Match(ini, "^" + key + @"\s*=\s*(\S+)", System.Text.RegularExpressions.RegexOptions.Multiline).Groups[1].Value.Replace('\\', '/').Trim('/');
            string model = Of("MODEL").Length > 0 ? Of("MODEL") : "object/" + id, folders = (Of("TEX1").Length > 0 ? Of("TEX1") + ";" : "") + "object;object/actor/misc;object/actor/body;object/actor/head;object/actor/hand";
            if (game.Find("MODELS/" + model + "01.gm") != null) model += "01";
            List<TrailMesh> meshes; try { meshes = new TrailThing { Model = model + ".gm", Folders = folders }.Load(game); } catch (Exception e) { Console.WriteLine($"{id}: {e.Message}"); continue; }
            foreach (var m in meshes) { m.Cutout = false; m.Soft = false; }
            var lo = meshes.SelectMany(m => m.Pos).Aggregate(Vector3.Min); var hi = meshes.SelectMany(m => m.Pos).Aggregate(Vector3.Max); var s = hi - lo;
            var r = new Raster(480, 400); float d = Math.Max(s.Y, Math.Max(s.X, s.Z)) * 1.15f + 0.05f; var mid = (lo + hi) / 2;
            r.Look(mid + new Vector3(d * 0.75f, d * 0.35f, d * 0.75f), mid, 50);
            foreach (var m in meshes) r.Draw(m, game, null, false);
            r.Save(Path.Combine(folder, id + ".png"));
            Console.WriteLine($"{id}: {s.X:0.#} x {s.Y:0.#} x {s.Z:0.#} m{(r.Missing.Count > 0 ? ", a texture is missing" : "")}");
        }
    }

    /// <summary>"light": the baked colours of a 0.70 scene model by hour set and by which way the surface looks: what our own light is matched to.</summary>
    public static void Light(ResourceLocator game, string model)
    {
        var gm = OpenVCO.Formats.Models.GmModel.Load(game.FindModel(model + ".gm")!);
        for (int phase = 0; phase < 5; phase++)
        {
            string? path = game.Find($"MODELS/{model}_{phase}.COL"); if (path == null) continue;
            var c = OpenVCO.Formats.Scenes.ColFile.Load(path); int at = 0;
            var by = new Dictionary<string, List<Vector3>>();
            foreach (var b in gm.Buffers) for (int v = 0; v < b.Positions.Length; v++, at++)
            {
                if (at >= c.Length) break;
                var n = b.Normals[v]; uint u = c[at];
                string k = n.Y > 0.95f ? "flat" : n.Y > 0.6f ? "slope" : MathF.Abs(n.X) > MathF.Abs(n.Z) ? (n.X > 0 ? "east" : "west") : n.Z > 0 ? "north" : "south";
                if (!by.TryGetValue(k, out var l)) by[k] = l = new(); l.Add(new Vector3(u >> 16 & 255, u >> 8 & 255, u & 255));
            }
            foreach (var (k, l) in by.OrderBy(x => x.Key)) { l.Sort((a, b) => (a.X + a.Y + a.Z).CompareTo(b.X + b.Y + b.Z)); Console.WriteLine($"set {phase} {k,-6} {l.Count,6}: dark {l[l.Count / 10]:0} middle {l[l.Count / 2]:0} light {l[l.Count * 9 / 10]:0}"); }
        }
    }

    static void Blit(byte[] to, int width, Raster r, int x, int y)
    {
        var px = r.Rgba();
        for (int row = 0; row < r.H; row++) Array.Copy(px, row * r.W * 4, to, ((y + row) * width + x) * 4, r.W * 4);
    }
}
