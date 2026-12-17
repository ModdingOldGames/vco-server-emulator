using System.Diagnostics;
using System.Text.Json.Nodes;
using OpenVCO.Dump;
using OpenVCO.Formats;
using OpenVCO.Formats.Animation;
using OpenVCO.Formats.Models;
using OpenVCO.Formats.Scenes;
using OpenVCO.Formats.Textures;

const string DefaultClient = @"C:\Games\Voyage Century Online\voyage";

if (args.Length == 0)
{
    PrintUsage();
    return 1;
}

var options = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
var positional = new List<string>();
for (int i = 1; i < args.Length; i++)
{
    if (args[i].StartsWith("--"))
    {
        string key = args[i][2..];
        string value = i + 1 < args.Length && !args[i + 1].StartsWith("--") ? args[++i] : "true";
        options[key] = value;
    }
    else positional.Add(args[i]);
}
string client = options.GetValueOrDefault("client") ?? Environment.GetEnvironmentVariable("VCO_CLIENT_PATH") ?? DefaultClient;
var locator = new ResourceLocator(client);
var watch = Stopwatch.StartNew();

try
{
    switch (args[0].ToLowerInvariant())
    {
        case "tx2png":
            Require(2);
            TxToPng(positional[0], positional[1], options);
            break;
        case "gm2gltf":
            Require(2);
            GmToGltf(positional[0], positional[1], options);
            break;
        case "actor2gltf":
            Require(2);
            return ActorExport.Run(locator, int.Parse(positional[0]), positional[1], options);
        case "scene2gltf":
            Require(2);
            SceneToGltf(int.Parse(positional[0]), positional[1], options);
            break;
        case "survey":
            return new Survey(locator, options).Run();
        case "ui2png":
            Require(2);
            return UiCommands.ToPng(locator, positional[0], positional[1], options);
        case "ui-tree":
            Require(1);
            return UiCommands.Tree(locator, positional[0], options);
        case "ui-list":
            return UiCommands.List(locator, options);
        case "seats":
            Require(1);
            foreach (string id in positional)
            {
                if (options.ContainsKey("surfaces"))
                {
                    foreach (var s in OpenVCO.Formats.Navigation.SeatFinder.Surfaces(System.IO.Path.Combine(client, "resource"), int.Parse(id)))
                        if (float.IsNaN(s.Rise) || s.Rise > 0.05f && s.Rise < 1.3f) Console.WriteLine($"  ({s.X:F2}, {s.Z:F2}) y {s.Y:F2} rise {s.Rise:F2} {s.Length:F2} x {s.Depth:F2}");
                    continue;
                }
                var seats = OpenVCO.Formats.Navigation.SeatFinder.Find(System.IO.Path.Combine(client, "resource"), int.Parse(id));
                Console.WriteLine($"{id}: {seats.Count} seats");
                foreach (var seat in seats) Console.WriteLine($"  {seat} rise {seat.Rise:F2} table {seat.AtTable} stand ({seat.StandX:F2}, {seat.StandZ:F2})");
            }
            break;
        case "tx2png-batch":
            Require(1);
            return TxToPngBatch(positional[0], options);
        default:
            PrintUsage();
            return 1;
    }
}
catch (Exception e) when (e is IOException or FormatException or ArgumentException or InvalidOperationException)
{
    Console.Error.WriteLine("error: " + e.Message);
    return 2;
}
Console.Error.WriteLine($"done in {watch.Elapsed.TotalSeconds:F1}s");
return 0;

void Require(int count)
{
    if (positional.Count < count) throw new ArgumentException("missing arguments; run without arguments for usage");
}

void PrintUsage()
{
    Console.WriteLine("""
        OpenVCO.Dump - inspect Voyage Century Online client resources
          tx2png <in.tx | folder> <out.png | folder> [--level N] [--face N]
          seats <sceneId>...                     seats SeatFinder finds in the scenes' geometry (docs/city-life.md)
          tx2png-batch <list.tsv> [--force]      one "in.tx<TAB>outBase" per line: writes outBase.png (opaque RGB) and,
                                                 when the texture has alpha, outBase.alpha.png (grey); one JSON line each
          gm2gltf <in.GM> <out.glb> [--tex folder;folder] [--col file.COL] [--object objectIniId] [--anim name.ani] [--bone name] [--clips N]
          actor2gltf <objectId> <out.glb> [--set Face=3102002,BodyType=3402002,TexColor=0,...]
                                                 assembled actor in bind pose (female player defaults)
          scene2gltf <sceneId> <out.glb> [--all] [--col 0..4] [--nocol]
          ui2png <window | screen | file.xml> <out.png> [--screen] [--outline] [--state default|mousein|mousedown|disable]
          ui-tree <window | screen | file.xml>     print the resolved control tree
          ui-list [--md]                           catalogue of windows (dlgload.xml dialogs, screens, INI layouts)
          survey [--only tx|gm|an|bon|ani|ini|scene|ui|col|sha|effects|path|grs|folderinfo] [--failures N]
        Options: --client <install folder containing resource/> (default: $VCO_CLIENT_PATH or the dev path)
        """);
}

void TxToPng(string input, string output, Dictionary<string, string> opts)
{
    int level = int.Parse(opts.GetValueOrDefault("level") ?? "0");
    int face = int.Parse(opts.GetValueOrDefault("face") ?? "0");
    if (Directory.Exists(input))
    {
        Directory.CreateDirectory(output);
        int count = 0;
        foreach (string file in Directory.EnumerateFiles(input, "*.tx"))
        {
            var tx = TxTexture.Load(file);
            File.WriteAllBytes(Path.Combine(output, Path.GetFileNameWithoutExtension(file) + ".png"), Png.Encode(tx.LevelWidth(level), tx.LevelHeight(level), tx.DecodeRgba32(level, face)));
            count++;
        }
        Console.WriteLine($"{count} textures written to {output}");
        return;
    }
    var texture = TxTexture.Load(input);
    Console.WriteLine($"{Path.GetFileName(input)}: {texture.Width}x{texture.Height} {texture.Format} levels={texture.LevelCount} faces={texture.FaceCount} flags=0x{texture.Flags:X}");
    File.WriteAllBytes(output, Png.Encode(texture.LevelWidth(level), texture.LevelHeight(level), texture.DecodeRgba32(level, face)));
}

// Batch export for the HD upscale pipeline (VCO/hd-pipeline): RGB and alpha as separate images so an upscaler that
// only knows RGB can process them; skips outputs that already exist (resumable) unless --force.
int TxToPngBatch(string listFile, Dictionary<string, string> opts)
{
    bool force = opts.ContainsKey("force");
    int done = 0, skipped = 0, failed = 0;
    foreach (string raw in File.ReadLines(listFile))
    {
        string line = raw.TrimEnd('\r');
        if (line.Length == 0) continue;
        int tab = line.IndexOf('\t');
        if (tab <= 0) continue;
        string input = line[..tab], outBase = line[(tab + 1)..];
        string rgbPath = outBase + ".png", alphaPath = outBase + ".alpha.png";
        var info = new JsonObject { ["in"] = input, ["out"] = outBase };
        try
        {
            if (!force && File.Exists(rgbPath)) { info["skipped"] = true; skipped++; Console.WriteLine(info.ToJsonString()); continue; }
            var tx = TxTexture.Load(input);
            int w = tx.LevelWidth(0), h = tx.LevelHeight(0);
            var rgba = tx.DecodeRgba32(0, 0);
            bool hasAlpha = false;
            for (int i = 3; i < rgba.Length; i += 4) if (rgba[i] != 255) { hasAlpha = true; break; }
            Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(rgbPath))!);
            if (hasAlpha)
            {
                var alpha = new byte[rgba.Length];
                for (int i = 0; i < rgba.Length; i += 4)
                {
                    alpha[i] = alpha[i + 1] = alpha[i + 2] = rgba[i + 3];
                    alpha[i + 3] = 255;
                    rgba[i + 3] = 255;
                }
                File.WriteAllBytes(alphaPath, Png.Encode(w, h, alpha));
            }
            else if (File.Exists(alphaPath)) File.Delete(alphaPath);
            File.WriteAllBytes(rgbPath, Png.Encode(w, h, rgba));
            info["w"] = w; info["h"] = h; info["format"] = tx.Format.ToString(); info["levels"] = tx.LevelCount;
            info["faces"] = tx.FaceCount; info["alpha"] = hasAlpha;
            done++;
        }
        catch (Exception e) when (e is IOException or FormatException or ArgumentException or InvalidOperationException or IndexOutOfRangeException or UnauthorizedAccessException)
        {
            info["error"] = e.Message;
            failed++;
        }
        Console.WriteLine(info.ToJsonString());
    }
    Console.Error.WriteLine($"tx2png-batch: {done} written, {skipped} skipped, {failed} failed");
    return failed > 0 && done == 0 && skipped == 0 ? 2 : 0;
}

void GmToGltf(string input, string output, Dictionary<string, string> opts)
{
    var model = GmModel.Load(input);
    string modelFolder = Path.GetDirectoryName(Path.GetFullPath(input)) ?? ".";
    var textureFolders = new List<string>();
    string? animName = opts.GetValueOrDefault("anim");
    string? boneName = opts.GetValueOrDefault("bone");
    if (opts.TryGetValue("object", out string? objectId))
    {
        string? ini = locator.Find($"ini/objects/{objectId}.ini") ?? throw new FileNotFoundException("object ini " + objectId);
        var definition = ObjectDefinition.Load(ini);
        textureFolders.AddRange(definition.Main.TexturePaths);
        animName ??= definition.Main.Animation;
        boneName ??= definition.Main.Bone;
    }
    if (opts.TryGetValue("tex", out string? tex)) textureFolders.AddRange(tex.Split(';', StringSplitOptions.RemoveEmptyEntries));
    textureFolders.AddRange(GuessTextureFolders(input));
    if (opts.TryGetValue("col", out string? col)) model.ApplyVertexColors(ColFile.Load(col));

    var glb = new Glb();
    var exporter = new GltfExporter(glb) { Verbose = true };
    string name = Path.GetFileNameWithoutExtension(input);
    Skeleton? skeleton = null;
    AniFile? ani = null;
    if (model.IsSkinned)
    {
        boneName ??= name;
        string? bonPath = locator.Find($"animation/{boneName}.BON");
        string? aniPath = animName != null ? locator.Find($"animation/{animName}.ani") ?? locator.Find($"animation/{animName}") : locator.Find($"animation/{name}.ani");
        if (aniPath != null)
        {
            ani = AniFile.Load(aniPath);
            string? anPath = locator.Find("animation/" + ani.AnimationFile);
            if (anPath != null)
            {
                var an = AnFile.Load(anPath);
                var bon = bonPath != null ? BonFile.Load(bonPath) : null;
                if (bon != null && bon.BoneCount != an.BoneCount) bon = null;
                skeleton = new Skeleton(an, bon);
            }
        }
        Console.WriteLine(skeleton != null ? $"skinned: {skeleton.BoneCount} bones, {ani!.Clips.Count} clips" : "skinned model but no animation found (use --object/--anim/--bone); exporting bind pose without skin");
    }
    exporter.Skinned = skeleton != null;
    int mesh = exporter.AddMesh(model, name, t => locator.FindTexture(t, textureFolders, null) ?? FindNear(modelFolder, t), vertexColors: opts.ContainsKey("col"), doubleSided: true);
    var node = new JsonObject { ["name"] = name, ["mesh"] = mesh };
    if (skeleton != null)
    {
        var (skin, root) = exporter.AddSkeleton(skeleton, name, ani, int.Parse(opts.GetValueOrDefault("clips") ?? "8"));
        node["skin"] = skin;
        glb.SceneNodes.Add(root);
    }
    glb.AddNode(node, root: true);
    File.WriteAllBytes(output, glb.ToBytes());
    Console.WriteLine($"{name}: {model.Objects.Length} objects, {model.VertexCount} vertices, {model.TriangleCount} triangles, {model.Materials.Length} materials, {model.Labels.Length} labels, missing textures {exporter.MissingTextures} -> {output}");
}

IEnumerable<string> GuessTextureFolders(string modelPath)
{
    // MODELS/<rel>/x.GM usually has textures in TEXTURES/<rel>/ (scene parts, ships) or TEXTURES/object/...
    string full = Path.GetFullPath(modelPath).Replace('\\', '/');
    int at = full.IndexOf("/MODELS/", StringComparison.OrdinalIgnoreCase);
    if (at >= 0)
    {
        string rel = Path.GetDirectoryName(full[(at + 8)..])?.Replace('\\', '/') ?? "";
        yield return rel;
        if (rel.StartsWith("object/actor", StringComparison.OrdinalIgnoreCase)) yield return "object/actor/misc";
        if (rel.StartsWith("object/ship", StringComparison.OrdinalIgnoreCase)) { yield return "object/ship/0"; yield return "object/ship"; }
        yield return "object";
        yield return "object/actor/misc";
    }
}

string? FindNear(string folder, string texture)
{
    string candidate = Path.Combine(folder, texture + ".tx");
    return File.Exists(candidate) ? candidate : null;
}

void SceneToGltf(int sceneId, string output, Dictionary<string, string> opts)
{
    string path = locator.FindScene(sceneId) ?? throw new FileNotFoundException($"scene {sceneId} ini not found");
    var scene = SceneDefinition.Load(path);
    int colIndex = int.Parse(opts.GetValueOrDefault("col") ?? "0");
    bool all = opts.ContainsKey("all");
    var glb = new Glb();
    var exporter = new GltfExporter(glb);
    int placed = 0;
    foreach (var entry in scene.Models)
    {
        if (!entry.Visible && !all) continue;
        var resolved = locator.FindSceneModel(entry);
        if (resolved == null)
        {
            Console.Error.WriteLine($"  [{entry.SectionName}] missing {entry.ModelFile}");
            continue;
        }
        string file = resolved.Value.Path;
        GmModel model;
        try { model = GmModel.Load(file); }
        catch (FormatException e)
        {
            Console.Error.WriteLine($"  [{entry.SectionName}] {entry.ModelFile}: {e.Message}");
            continue;
        }
        bool colored = false;
        if (!opts.ContainsKey("nocol") && entry.LightPath != null)
        {
            string lightFolder = resolved.Value.Folder == entry.ModelPath ? entry.LightPath : resolved.Value.Folder;
            string? colPath = locator.Find(ScenePaths.Combine("MODELS", lightFolder, $"{entry.FileName}_{colIndex}.COL"));
            if (colPath != null)
            {
                var colors = ColFile.Load(colPath);
                if (colors.Length == model.VertexCount)
                {
                    model.ApplyVertexColors(colors);
                    colored = true;
                }
                else Console.Error.WriteLine($"  [{entry.SectionName}] {Path.GetFileName(colPath)} has {colors.Length} colours for {model.VertexCount} vertices");
            }
        }
        string modelFolder = Path.GetDirectoryName(file)!;
        int mesh = exporter.AddMesh(model, entry.FileName, t => locator.FindTexture(t, entry.TexturePaths, entry.ModelPath) ?? FindNear(modelFolder, t), vertexColors: colored, doubleSided: true);
        glb.AddNode(new JsonObject { ["name"] = entry.SectionName + ":" + entry.FileName, ["mesh"] = mesh }, root: true);
        placed++;
        Console.WriteLine($"  [{entry.SectionName}] {entry.ModelFile}: {model.VertexCount} verts, {model.TriangleCount} tris{(colored ? ", baked light" : "")}{(entry.Visible ? "" : " (invisible)")}");
    }
    File.WriteAllBytes(output, glb.ToBytes());
    Console.WriteLine($"scene {sceneId}: {placed} models, missing textures {exporter.MissingTextures} -> {output}");
}
