using System.Globalization;
using OpenVCO.Formats;
using OpenVCO.Formats.Trails;
using OpenVCO.Trails;

CultureInfo.CurrentCulture = CultureInfo.InvariantCulture;
var words = args.ToList();
// making maps takes minutes on every core: whoever plays, builds or tests beside it comes first
try { System.Diagnostics.Process.GetCurrentProcess().PriorityClass = System.Diagnostics.ProcessPriorityClass.BelowNormal; } catch (Exception) { }
string? Take(string name) { int i = words.IndexOf(name); if (i < 0) return null; string v = words[i + 1]; words.RemoveRange(i, 2); return v; }
if (words.FirstOrDefault() == "check")
{
    string? root = Take("--root");
    for (var at = new DirectoryInfo(Directory.GetCurrentDirectory()); root == null && at != null; at = at.Parent) if (File.Exists(Path.Combine(at.FullName, "config", "emulator.json"))) root = at.FullName;
    return Texts.Check(root ?? throw new Exception("--root <server folder>"), words.Skip(1).ToList());
}
string client = Take("--client") ?? Environment.GetEnvironmentVariable("OPENVCO_CLIENT") ?? throw new Exception("--client <0.70 folder>");
var game = new ResourceLocator(Path.Combine(client, "resource"));
switch (words.FirstOrDefault())
{
    case "picture": { var p = Raster.Picture.Load(game, words[2], words.Count > 3 ? words[3] : "SCENE")!; var (w, h, px) = p.Levels[0]; var o = new byte[w * h * 4]; for (int i = 0; i < w * h; i++) { for (int k = 0; k < 3; k++) o[i * 4 + k] = (byte)(px[i * 4 + k] * px[i * 4 + 3] / 255 + 150 * (255 - px[i * 4 + 3]) / 255); o[i * 4 + 3] = 255; } Raster.Png(words[1], w, h, o); return 0; }
    case "pieces": Pieces.Run(game, words[1], words[2], words[3], float.Parse(Take("--most") ?? "14"), float.Parse(Take("--gap") ?? "0.05")); return 0;
    case "ground": Pieces.Ground(game, words.Skip(2).ToList(), words[1], float.Parse(Take("--metres") ?? "4")); return 0;
    case "tiles": { float worst = float.Parse(Take("--worst") ?? "1.5"); Pieces.Tiles(game, words.Skip(2), words[1], worst); return 0; }
    case "props": Pieces.Props(game, int.Parse(words[2]), int.Parse(words[3]), words[1]); return 0;
    case "creatures": Pieces.Creatures(game, words.Skip(2).Select(int.Parse), words[1]); return 0;
    case "models": { int none = 0; foreach (string line in VoyageCentury.Core.Data.OverlandModels.Missing(game, words[1])) { Console.WriteLine(line); none++; } Console.WriteLine(none == 0 ? "everybody has a model" : none + " without a model"); return none == 0 ? 0 : 1; }
    case "stand": return Standing.Run(game, words[1], words.Skip(2).ToList());
    // floors <recipe> ...: what one sees underfoot against what one walks on, a line for every place where they do not agree
    case "floors":
    {
        int worse = 0;
        Parallel.ForEach(words.Skip(1), new ParallelOptions { MaxDegreeOfParallelism = 3 }, recipe =>
        {
            string o = "";
            try { var m = Maker.Make(recipe, game, false); foreach (var f in m.Floors(game)) o += $"{m.Trail.Name}\t{f.What}\t{f.Area:0.0}\t{f.X:0.0}\t{f.Z:0.0}\t{f.Worst:0.00}\t{f.Picture}\t{f.When}\n"; }
            catch (Exception e) { o = recipe + "\tERROR\t" + e.Message + "\n"; }
            if (o.Length > 0) lock (words) { Console.Write(o); worse++; }
        });
        return worse == 0 ? 0 : 1;
    }
    // solids <recipe> ...: solid things one walks into, water the captain is left in, ground that is cut off; a line for every one
    case "solids":
    {
        int found = 0;
        Parallel.ForEach(words.Skip(1), new ParallelOptions { MaxDegreeOfParallelism = 1 }, recipe =>
        {
            string o = "";
            try { var m = Maker.Make(recipe, game, false); foreach (var f in Solids.Run(m, game)) o += $"{m.Trail.Name}\t{f.What}\t{f.Area:0.0}\t{f.X:0.0}\t{f.Z:0.0}\t{f.Picture}\t{f.When}\n"; }
            catch (Exception e) { o = recipe + "\tERROR\t" + e.Message + "\n"; }
            if (o.Length > 0) lock (words) { Console.Write(o); found++; }
        });
        return found == 0 ? 0 : 1;
    }
    // reach <folder of rooms> <folder of the stories>: in every state a story brings about, whether everybody, everything and every enemy's place is reached
    case "reach":
    {
        var maps = Directory.GetFiles(words[1], "*.room").Select(f => OpenVCO.Formats.Scenes.RoomFile.Parse(File.ReadAllLines(f))).ToDictionary(r => r.Room); int bad = 0, seen = 0; var asked = new HashSet<int>();
        foreach (string f in Directory.GetFiles(words[2], "*.json").Order())
        {
            using var all = System.Text.Json.JsonDocument.Parse(File.ReadAllText(f), new() { AllowTrailingCommas = true, CommentHandling = System.Text.Json.JsonCommentHandling.Skip });
            var list = all.RootElement.ValueKind == System.Text.Json.JsonValueKind.Array ? all.RootElement : all.RootElement.TryGetProperty("Stops", out var s) ? s : default;
            if (list.ValueKind != System.Text.Json.JsonValueKind.Array) continue;
            foreach (var stop in System.Text.Json.JsonSerializer.Deserialize<List<VoyageCentury.Core.Data.OverlandStop>>(list.GetRawText(), VoyageCentury.Core.Configuration.EmulatorSettings.Json)!)
            {
                seen++; asked.Add(stop.Map);
                if (!maps.TryGetValue(stop.Map, out var room)) { Console.WriteLine($"{stop.Key}: no map {stop.Map}"); bad++; continue; }
                foreach (string line in VoyageCentury.Core.Data.OverlandReach.Cut(stop, room)) { Console.WriteLine(stop.Key + ": " + line); bad++; }
            }
        }
        foreach (var r in maps.Values.Where(r => !asked.Contains(r.Room))) Console.WriteLine($"{r.Name}: no stop uses this map");
        Console.WriteLine($"{seen} stops, {maps.Count} maps, {bad} faults"); return bad == 0 ? 0 : 1;
    }
    case "light": foreach (string m in words.Skip(1)) { Console.WriteLine(m); Pieces.Light(game, m); } return 0;
    case "make":
    {
        string? views = Take("--views"), rooms = Take("--rooms"), trails = Take("--trails"), cameras = Take("--cameras"); int bad = 0;
        // --keep-light: a map whose land and things are as in its file only gets its new room, in seconds instead of minutes
        bool keep = words.Remove("--keep-light");
        foreach (string recipe in words.Skip(1))
        {
            var m = Maker.Make(recipe, game, !keep && (views != null || trails != null)); TrailFile? old = null;
            if (keep && trails != null)
            {
                string was = Path.Combine(trails, m.Trail.Name + TrailFile.Extension);
                string mine = Path.Combine(Path.GetTempPath(), $"trail-{Environment.ProcessId}.tmp"); m.Trail.Save(mine); var now = TrailFile.Load(mine); File.Delete(mine); // rounded as in a file
                if (File.Exists(was) && Same(old = TrailFile.Load(was), now)) old.Room = m.Trail.Room; else { old = null; m = Maker.Make(recipe, game); }
            }
            Console.WriteLine($"{m.Trail.Scene} {m.Trail.Name}: {(m.Problems.Count == 0 ? "good" : m.Problems.Count + " problems")}");
            foreach (string p in m.Problems) Console.WriteLine("  PROBLEM " + p);
            foreach (string n in m.Notes) Console.WriteLine("  " + n);
            if (views != null) Views.Run(m, game, views, cameras);
            bad += m.Problems.Count; if (m.Problems.Count > 0) continue;
            if (rooms != null) { Directory.CreateDirectory(rooms); File.WriteAllText(Path.Combine(rooms, m.Trail.Name + ".room"), m.Trail.Room); }
            if (trails != null) { Directory.CreateDirectory(trails); string f = Path.Combine(trails, m.Trail.Name + TrailFile.Extension); (old ?? m.Trail).Save(f); if (old != null) Console.WriteLine("  light kept"); Console.WriteLine($"  {new FileInfo(f).Length / 1024} KB, room {m.Trail.Room.Length / 1024} KB"); }
        }
        return bad == 0 ? 0 : 1;
    }
    default: Console.WriteLine("check [<city> ...] | make <recipe> ... | pieces <scene/..gm> <folders> <out.png> | ground <out.png> <texture>..."); return 2;
}

static bool Same(TrailFile a, TrailFile b) =>
    a.Title == b.Title && a.Land.Height.AsSpan().SequenceEqual(b.Land.Height) && a.Around.Height.AsSpan().SequenceEqual(b.Around.Height)
    && a.Land.Layers.Count == b.Land.Layers.Count && a.Land.Layers.Zip(b.Land.Layers).All(l => l.First.Texture == l.Second.Texture && l.First.Share.AsSpan().SequenceEqual(l.Second.Share))
    && a.Bodies.Count == b.Bodies.Count && a.Bodies.Zip(b.Bodies).All(x => x.First.Texture == x.Second.Texture && x.First.When == x.Second.When && x.First.Pos.SequenceEqual(x.Second.Pos))
    && a.Props.Count == b.Props.Count && a.Props.Zip(b.Props).All(x => x.First.Thing.Key == x.Second.Thing.Key && x.First.At == x.Second.At && x.First.Turn == x.Second.Turn && x.First.Scale == x.Second.Scale)
    && a.Lamps.Count == b.Lamps.Count && a.Lamps.Zip(b.Lamps).All(x => x.First.Kind == x.Second.Kind && x.First.At == x.Second.At && x.First.Range == x.Second.Range && x.First.Strength == x.Second.Strength)
    && a.Grass.Sum(g => g.Tufts.Count) == b.Grass.Sum(g => g.Tufts.Count);
